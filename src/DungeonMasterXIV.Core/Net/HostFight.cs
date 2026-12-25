using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Rolls;

namespace DungeonMasterXIV.Net;

/// <summary>The DM's fight while hosting: every change goes through here, then out to the players it shows for.</summary>
public sealed class HostFight
{
    private readonly SessionAudience _audience;
    private readonly HostStream _stream;
    private readonly FightBroadcast _broadcast;
    private readonly IDieRoller _dice;
    private readonly Func<bool> _hosting;
    // By the seat whose character it was rolled for. Monsters keep the bonus the DM gave them.
    private readonly Dictionary<string, int> _lastBonuses = new(StringComparer.Ordinal);
    private Fight? _fight;
    private int? _restoredAt;

    internal HostFight(
        SessionAudience audience,
        HostStream stream,
        FightBroadcast broadcast,
        IDieRoller dice,
        Func<bool> hosting)
    {
        _audience = audience;
        _stream = stream;
        _broadcast = broadcast;
        _dice = dice;
        _hosting = hosting;
    }

    /// <summary>The fight, or null when there is none. Change it through this class.</summary>
    public IReadOnlyFight? Current => _fight;

    internal Fight? ToSave => _fight;

    /// <summary>Rises with every change to the fight, but not when the session ends and the fight is let go.</summary>
    public int Revision { get; private set; }

    /// <summary>Raised just before the fight is let go because the session is over.</summary>
    internal event Action? LettingGo;

    /// <summary>Raised after every change, once players have been sent theirs.</summary>
    internal event Action? HasChanged;

    /// <summary>Starts setting up a fight with everyone at the table, unless there already is one.</summary>
    public bool New()
    {
        if (_fight is not null || !_hosting())
        {
            return false;
        }

        var fight = new Fight();
        foreach (var peer in _audience.Recipients)
        {
            Add(fight, peer);
        }

        _fight = fight;
        return Changed();
    }

    /// <summary>Puts a saved fight back. Call it once hosting has started, which clears any earlier fight.</summary>
    public bool Restore(Fight fight)
    {
        ArgumentNullException.ThrowIfNull(fight);

        if (!_hosting())
        {
            return false;
        }

        _fight = fight;
        Changed();
        _restoredAt = Revision;
        return true;
    }

    /// <summary>True from when a running fight is put back until the first change to it.</summary>
    public bool JustRestored => _fight is { Phase: FightPhase.Running } && _restoredAt == Revision;

    public bool End()
    {
        if (_fight is null)
        {
            return false;
        }

        _fight = null;
        return Changed();
    }

    public bool AddPlayer(AdmittedPeer peer)
    {
        ArgumentNullException.ThrowIfNull(peer);

        return Change(fight => Add(fight, peer));
    }

    public bool AddMonsters(string name, int count, int bonus, bool hidden) =>
        Change(fight => fight.AddMonsters(name, count, bonus, hidden));

    /// <summary>The fight as players see it, apart from which combatants are their own.</summary>
    internal FightView AsPlayersSee => PlayerFightView.For(_fight, string.Empty);

    public bool Remove(Guid id) => Change(fight => fight.Remove(id));

    public bool SetNumber(Guid id, int? number) => Change(fight => fight.SetNumber(id, number));

    public bool MoveWithinTie(Guid id, bool up) => Change(fight => fight.MoveWithinTie(id, up));

    public bool SetHidden(Guid id, bool hidden) => Change(fight => fight.SetHidden(id, hidden));

    public bool SetDefeated(Guid id, bool defeated) => Change(fight => fight.SetDefeated(id, defeated));

    /// <summary>Gives a combatant to the player in this seat, or back to the DM when the seat is null.</summary>
    public bool HandTo(Guid id, string? seat) => Change(fight => fight.HandTo(id, seat));

    public bool Start() => Change(fight => fight.Start());

    public bool Next() => Change(fight => fight.Next());

    public bool Back() => Change(fight => fight.Back());

    public bool JumpTo(Guid id) => Change(fight => fight.JumpTo(id));

    /// <summary>Defers the combatant whose turn it is.</summary>
    public bool Defer(Guid id) => Change(fight => fight.Defer(id, fight.TurnId));

    public bool TakeTurnNext(Guid id) => Change(fight => fight.TakeTurnNext(id));

    /// <summary>Rolls for every combatant of the DM's that has no number.</summary>
    public bool RollMonsters() => Change(fight => RollFor(fight, combatant => combatant.OwnerSeat is null));

    /// <summary>Rolls for everyone without a number, using the last bonus rolled this session for a player's own character.</summary>
    public bool RollEveryoneLeft() => Change(fight => RollFor(fight, _ => true));

    /// <summary>The member in this seat, connected or not, or null once they have left.</summary>
    public AdmittedPeer? MemberIn(string seat) =>
        _audience.Recipients.FirstOrDefault(peer => SeatKey.For(peer) == seat);

    /// <summary>Adds someone just admitted while the fight is being set up, and always sends them their view.</summary>
    internal void Joined(AdmittedPeer peer)
    {
        _broadcast.Forget(peer.PeerCode);
        if (_fight is not { Phase: FightPhase.Setup } fight
            || fight.WasRemoved(SeatKey.For(peer))
            || !AddPlayer(peer))
        {
            _broadcast.Publish(_fight);
        }
    }

    internal void Resumed(PeerCode peer)
    {
        _broadcast.Forget(peer);
        _broadcast.Publish(_fight);
    }

    /// <summary>Sends every view again, because those sent as the host's link dropped may be lost.</summary>
    internal void LinkRestored()
    {
        _broadcast.ForgetAll();
        _broadcast.Publish(_fight);
    }

    /// <summary>Carries out a player's request, or does nothing at all if they may not make it.</summary>
    internal void Receive(PeerCode sender, FightRequest request, DateTimeOffset now)
    {
        if (_audience.Find(sender) is not { } peer
            || _fight?.Combatants.FirstOrDefault(c => c.Id == request.CombatantId) is not { } combatant
            || combatant.OwnerSeat != SeatKey.For(peer))
        {
            return;
        }

        switch (request.Kind)
        {
            case FightRequestKind.Roll:
                Rolled(peer, combatant, request.Roll, now);
                break;

            case FightRequestKind.EndTurn when request.TurnId is { } turn:
                Change(fight => fight.EndTurn(combatant.Id, turn));
                break;

            case FightRequestKind.Defer when request.TurnId is { } turn:
                Change(fight => fight.Defer(combatant.Id, turn));
                break;

            case FightRequestKind.TakeTurnNext:
                Change(fight => fight.TakeTurnNext(combatant.Id, request.TurnId));
                break;
        }
    }

    /// <summary>Lets the fight go because the session is over, without telling players that it ended.</summary>
    internal void Clear()
    {
        LettingGo?.Invoke();
        _fight = null;
        _lastBonuses.Clear();
        _broadcast.ForgetAll();
    }

    private void Rolled(AdmittedPeer peer, Combatant combatant, SharedRoll? sent, DateTimeOffset now) =>
        Change(fight =>
        {
            if (!InitiativeRoll.TryRead(sent, out var roll, out var bonus)
                || !fight.RecordRoll(combatant.Id, roll.Total))
            {
                return false;
            }

            if (combatant.CharacterOf is { } seat)
            {
                _lastBonuses[seat] = bonus;
            }

            _stream.Announce(StreamEventKind.Roll, peer.PeerCode, roll.Summary(), now, roll);
            return true;
        });

    private bool RollFor(Fight fight, Func<Combatant, bool> included)
    {
        var rolled = false;
        foreach (var combatant in fight.Combatants.Where(c => c.Number is null && included(c)).ToList())
        {
            var bonus = combatant.CharacterOf is { } seat ? _lastBonuses.GetValueOrDefault(seat) : combatant.Bonus;
            rolled |= fight.RecordRoll(combatant.Id, InitiativeRoll.Make(_dice, bonus).Total);
        }

        return rolled;
    }

    private static bool Add(Fight fight, AdmittedPeer peer) =>
        fight.AddPlayer(SeatKey.For(peer), peer.DisplayName.Value);

    private bool Change(Func<Fight, bool> operation) => _fight is { } fight && operation(fight) && Changed();

    private bool Changed()
    {
        Revision++;
        _broadcast.Publish(_fight);
        HasChanged?.Invoke();
        return true;
    }
}
