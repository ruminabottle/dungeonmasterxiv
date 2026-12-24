using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>A fight and its rules, run only by the DM's client. Each operation says whether it changed anything.</summary>
public sealed class Fight : IReadOnlyFight
{
    public const int MaxCombatants = 50;

    public const int MaxPerAdd = 20;

    public const int MaxBonus = 99;

    /// <summary>Where rounds and other counters stop: far beyond any real fight, so only an edited file gets there.</summary>
    internal const int MaxCount = 1_000_000;

    private readonly TurnOrder _order;

    private readonly FightHistory _history = new();

    private readonly HashSet<string> _removedSeats;

    public Fight()
        : this(new FightState(FightPhase.Setup, 0, [], null, Guid.Empty, null, [], []))
    {
    }

    internal Fight(FightState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        _order = new TurnOrder(state.Combatants, state.ComingIn);
        _removedSeats = new HashSet<string>(state.RemovedSeats, StringComparer.Ordinal);
        Phase = state.Phase;
        Round = state.Round;
        ActingId = state.ActingId;
        TurnId = state.TurnId;
        Shown = state.Shown;
        Combatants = [.. _order.All];
        NextId = WhoIsNext();
    }

    public FightPhase Phase { get; private set; }

    /// <summary>The current round, or 0 during setup.</summary>
    public int Round { get; private set; }

    /// <summary>The order, then those deferring. The list is replaced on each change, never altered.</summary>
    public IReadOnlyList<Combatant> Combatants { get; private set; }

    /// <summary>Whose turn it is, or null when nobody can act.</summary>
    public Guid? ActingId { get; private set; }

    /// <summary>Who acts after this turn, hidden or not, or null when nobody can. Null during setup.</summary>
    public Guid? NextId { get; private set; }

    public Guid TurnId { get; private set; }

    public ShownTurn? Shown { get; private set; }

    /// <summary>Those deferring who asked to take their turn next, first come first.</summary>
    public IReadOnlyList<Guid> ComingIn => [.. _order.ComingIn];

    public bool CanGoBack => _history.Any(CanReturnTo);

    /// <summary>Whose turn Back returns to, who may have been removed since; null when it can go nowhere.</summary>
    public Guid? BackToId => _history.Latest(CanReturnTo)?.ActingId;

    internal FightState State =>
        new(Phase, Round, Combatants, ActingId, TurnId, Shown, ComingIn, [.. _removedSeats]);

    /// <summary>Whether the DM took this player out during setup, so that rejoining does not add them again.</summary>
    public bool WasRemoved(string seat) => _removedSeats.Contains(seat);

    /// <summary>Whether this player counts as in already: with their own character, or one the DM handed them.</summary>
    public bool PlaysACharacter(string seat) => HasCharacterOf(seat)
        || _order.All.Any(combatant => combatant.CharacterOf is not null && combatant.OwnerSeat == seat);

    public bool AddPlayer(string seat, string name)
    {
        if (string.IsNullOrEmpty(seat) || PlaysACharacter(seat)
            || !HasRoomFor(1) || !CombatantNames.TryClean(name, out var clean))
        {
            return false;
        }

        _removedSeats.Remove(seat);
        return Commit([Add(clean, combatant => combatant with { OwnerSeat = seat, CharacterOf = seat })]);
    }

    public bool AddMonsters(string name, int count, int bonus, bool hidden)
    {
        if (count is < 1 or > MaxPerAdd || bonus is < -MaxBonus or > MaxBonus
            || !HasRoomFor(count) || !CombatantNames.TryClean(name, out var clean))
        {
            return false;
        }

        var added = new Guid[count];
        for (var i = 0; i < count; i++)
        {
            int? nameNumber = count > 1 ? i + 1 : null;
            added[i] = Add(clean, combatant =>
                combatant with { Bonus = bonus, Hidden = hidden, NameNumber = nameNumber });
        }

        return Commit(added);
    }

    public bool Remove(Guid id)
    {
        if (_order.Find(id) is not { } combatant)
        {
            return false;
        }

        if (Phase == FightPhase.Setup && combatant.CharacterOf is { } seat)
        {
            _removedSeats.Add(seat);
        }

        if (id != ActingId)
        {
            _order.Remove(id);
            return Commit();
        }

        Remember(TurnEnd.Removed);
        var place = _order.IndexOf(id);
        _order.Remove(id);
        Advance(place);
        return Commit();
    }

    /// <summary>Records a roll's total. Each combatant rolls once, unless the DM clears the number.</summary>
    public bool RecordRoll(Guid id, int total) =>
        _order.Find(id) is { Number: null } combatant && ChangeNumber(combatant, total, setByDm: false);

    public bool SetNumber(Guid id, int? number) =>
        _order.Find(id) is { } combatant && ChangeNumber(combatant, number, setByDm: number is not null);

    public bool MoveWithinTie(Guid id, bool up) => _order.MoveWithinTie(id, up) && Commit();

    public bool Start()
    {
        if (Phase != FightPhase.Setup || _order.All.Count == 0)
        {
            return false;
        }

        Phase = FightPhase.Running;
        Round = 1;
        Advance(place: 0);
        return Commit();
    }

    public bool Next()
    {
        if (Phase != FightPhase.Running || (ActingId is null && !_order.AnyoneCanAct))
        {
            return false;
        }

        Remember(TurnEnd.Passed);
        Advance(_order.PlaceAfter(ActingId));
        return Commit();
    }

    /// <summary>Ends the turn named, so a repeated or late request does nothing.</summary>
    public bool EndTurn(Guid id, Guid turnId) => IsCurrent(id, turnId) && Next();

    public bool Defer(Guid id, Guid turnId)
    {
        if (!IsCurrent(id, turnId) || _order.Find(id) is not { } combatant)
        {
            return false;
        }

        var ended = Ending(id, TurnEnd.Passed);
        var place = _order.IndexOf(id);
        _order.Defer(combatant);
        Advance(place);

        // The last to act gets the turn straight back, and could otherwise fill the history alone.
        if (ActingId != id)
        {
            _history.Add(ended);
        }

        return Commit();
    }

    public bool TakeTurnNext(Guid id) =>
        Phase == FightPhase.Running && _order.AskToComeIn(id) && Commit();

    /// <summary>The same for a player, who names the turn they were shown, so a request from an earlier deferral does nothing.</summary>
    public bool TakeTurnNext(Guid id, Guid? shownTurn) =>
        (shownTurn == Shown?.TurnId || _history.WasShownSinceTurnOf(id, shownTurn)) && TakeTurnNext(id);

    public bool JumpTo(Guid id)
    {
        if (Phase != FightPhase.Running || id == ActingId || _order.Find(id) is not { } combatant)
        {
            return false;
        }

        Remember(TurnEnd.Passed);
        _order.JumpTo(combatant, PlaceFor(combatant, _order.PlaceAfter(ActingId)));
        BeginTurn(id);
        return Commit();
    }

    /// <summary>Returns to the last turn taken, undoing the click that ended it but no other edit since.</summary>
    public bool Back()
    {
        if (_history.TakeLatest(CanReturnTo) is not { } past)
        {
            return false;
        }

        var returning = _order.Find(past.ActingId);
        var acting = returning ?? past.Acting;
        if (past.EndedBy == TurnEnd.Defeated)
        {
            acting = acting with { Defeated = false };
        }

        var shown = ShownOnReturnTo(past);
        var hiddenActed = HiddenActs;
        var moved = _order.Restore(past, acting);
        ActingId = past.ActingId;
        TurnId = past.TurnId;
        Round = past.Round;

        // The order on players' screens stays as it is while their turn does.
        if (shown is not null && shown == Shown && (HiddenActs || (hiddenActed && shown.TurnId == TurnId)))
        {
            _order.KeepOrderOf(shown);
        }

        if (shown is not null && HiddenActs)
        {
            var change = shown.ReturnTo(_order.All, Round, moved);
            shown = change.Shown;
            _order.Follow(change);
        }

        Shown = shown;
        return returning is null ? Commit([past.ActingId]) : Commit();
    }

    /// <summary>Hides or reveals a combatant. Only the DM's own can be hidden.</summary>
    public bool SetHidden(Guid id, bool hidden)
    {
        if (_order.Find(id) is not { } combatant || combatant.Hidden == hidden
            || (hidden && combatant.OwnerSeat is not null))
        {
            return false;
        }

        if (!hidden)
        {
            return Reveal(combatant);
        }

        _order.Replace(combatant with { Hidden = true });
        return Commit();
    }

    public bool SetDefeated(Guid id, bool defeated)
    {
        if (_order.Find(id) is not { } combatant || combatant.Defeated == defeated)
        {
            return false;
        }

        if (!defeated)
        {
            _history.DefeatUndone(id);
        }

        var endsTurn = defeated && id == ActingId;
        if (endsTurn)
        {
            Remember(TurnEnd.Defeated);
        }

        _order.Replace(combatant with { Defeated = defeated });

        if (endsTurn)
        {
            Advance(_order.PlaceAfter(id));
        }

        return Commit();
    }

    /// <summary>Gives a combatant to a player, which reveals it, or back to the DM.</summary>
    public bool HandTo(Guid id, string? seat)
    {
        if (seat is { Length: 0 } || _order.Find(id) is not { } combatant || combatant.OwnerSeat == seat)
        {
            return false;
        }

        var handed = combatant with { OwnerSeat = seat };
        if (seat is not null && combatant.Hidden)
        {
            return Reveal(handed);
        }

        _order.Replace(handed);
        return Commit();
    }

    // Its number counted other hidden ones, so it is named afresh, unless players still see its old name.
    private bool Reveal(Combatant combatant)
    {
        var seen = Shown?.Combatant is { } shown && shown.Id == combatant.Id ? shown.NameNumber : null;
        _order.Replace(combatant with { Hidden = false, NameNumber = seen });
        return Commit([combatant.Id], revealed: combatant.Id);
    }

    private bool IsCurrent(Guid id, Guid turnId) => ActingId == id && TurnId == turnId;

    private bool HiddenActs => _order.Find(ActingId) is { Hidden: true };

    private bool HasRoomFor(int count) => _order.All.Count + count <= MaxCombatants;

    private bool HasCharacterOf(string seat) => _order.All.Any(combatant => combatant.CharacterOf == seat);

    private Guid Add(string name, Func<Combatant, Combatant> describe)
    {
        // Someone removed during a hidden turn is still in players' sight, and was there first.
        var known = HiddenActs && Shown is { } shown ? _order.All.Concat(shown.Combatants) : _order.All;
        var added = describe(new Combatant
        {
            Id = Guid.NewGuid(),
            BaseName = name,
            JustAdded = Phase == FightPhase.Running,
            AddedAs = Math.Min(known.Select(combatant => combatant.AddedAs).DefaultIfEmpty().Max() + 1, MaxCount),
        });
        _order.Place(added);
        return added.Id;
    }

    private bool ChangeNumber(Combatant combatant, int? number, bool setByDm)
    {
        // A roll the DM sets to the same number is still a roll.
        if (combatant.Number == number)
        {
            return false;
        }

        var changed = combatant with
        {
            Number = number,
            HadNumber = combatant.HadNumber || number is not null,
            SetByDm = setByDm,
        };

        if (combatant.Deferring)
        {
            _order.Replace(changed);
            return Commit();
        }

        _order.Remove(combatant.Id);
        _order.Place(changed);

        if (combatant.Hidden || !HiddenActs)
        {
            _order.CountIfAddedAbove(combatant.Id, ActingId, firstNumber: !combatant.HadNumber);
        }

        return Commit();
    }

    private void Remember(TurnEnd endedBy)
    {
        if (ActingId is { } acting)
        {
            _history.Add(Ending(acting, endedBy));
        }
    }

    private PastTurn Ending(Guid acting, TurnEnd endedBy) =>
        new(Combatants, ComingIn, acting, TurnId, Round, Shown, endedBy);

    /// <summary>Starts the next turn, at this place if it is someone who asked to come in.</summary>
    private void Advance(int place)
    {
        var next = _order.UpNext();

        if (next is null && _order.AnyoneCanAct)
        {
            Round = Math.Min(Round + 1, MaxCount);
            _order.StartRound();
            next = _order.UpNext();
        }

        if (next is null)
        {
            ActingId = null;
            TurnId = Guid.Empty;
            return;
        }

        _order.PassOverDefeated(next);
        _order.Begin(next, _order.ComingIn.Contains(next.Id) ? PlaceFor(next, place) : _order.EndOfOrder);
        BeginTurn(next.Id);
    }

    private int PlaceFor(Combatant next, int place)
    {
        if (next.Hidden)
        {
            return place;
        }

        return ActingId is null ? _order.PlaceAfterGoneInSight()
            : Shown is { } shown && shown.TurnId != TurnId ? _order.PlaceAfter(shown)
            : place;
    }

    private void BeginTurn(Guid id)
    {
        ActingId = id;
        TurnId = Guid.NewGuid();
    }

    private bool CanReturnTo(PastTurn past)
    {
        if (past.EndedBy == TurnEnd.Removed)
        {
            return HasRoomFor(1) && (past.Acting.CharacterOf is not { } seat || !HasCharacterOf(seat));
        }

        return _order.Find(past.ActingId) is { } combatant
            && (!combatant.Defeated || past.EndedBy == TurnEnd.Defeated || past.Acting.Defeated);
    }

    // Someone hidden, removed or defeated since must not reappear, so players' screens then stay as they are.
    private ShownTurn? ShownOnReturnTo(PastTurn past)
    {
        if (past.Shown is not { } shown)
        {
            return null;
        }

        return shown.TurnId != Shown?.TurnId
            && _order.Find(shown.Combatant.Id) is { Hidden: false } now
            && (!now.Defeated || shown.Combatant.Defeated)
                ? shown
                : Shown;
    }

    /// <summary>Settles names and the shown turn after a change, and publishes the new list.</summary>
    private bool Commit(IReadOnlyCollection<Guid>? cameIntoSight = null, Guid? revealed = null)
    {
        UpdateShown(revealed);
        CombatantNames.Settle(_order, cameIntoSight ?? [], Shown);
        UpdateShown(revealed);
        Combatants = [.. _order.All];
        NextId = WhoIsNext();
        return true;
    }

    private Guid? WhoIsNext() =>
        Phase == FightPhase.Running ? TurnOrder.NextOf(_order.All, _order.ComingIn) : null;

    private void UpdateShown(Guid? revealed)
    {
        if (_order.Find(ActingId) is { Hidden: false } acting)
        {
            Shown = new ShownTurn(
                TurnId, Round, Round, acting.Id, [.. _order.All.Where(combatant => !combatant.Hidden)]);
        }
        else if (Shown is { } shown)
        {
            var change = shown.Refresh(_order.All, Round, HiddenActs, revealed);
            Shown = change.Shown;
            _order.Follow(change);
        }
    }
}
