using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>The DM's scene while hosting: every change goes through here, then out to the players it shows for.</summary>
public sealed class HostScene
{
    private readonly SessionAudience _audience;
    private readonly SceneBroadcast _broadcast;
    private readonly HostFight _fight;
    private readonly Func<bool> _hosting;

    /// <summary>What players last saw of a body that has since been hidden or defeated, and the turn they were shown.</summary>
    private readonly Dictionary<Guid, (SceneNpc Body, Guid? Turn)> _held = [];

    /// <summary>The combatant each body was last tied to in this fight, and its name without a number.</summary>
    private readonly Dictionary<Guid, (Guid Combatant, string BaseName)> _tied = [];

    private Scene _scene = new();

    /// <summary>True while the campaign's fight could not be read. Its bodies keep their ties, but act as ordinary NPCs.</summary>
    private bool _fightUnread;

    internal HostScene(SessionAudience audience, SceneBroadcast broadcast, HostFight fight, Func<bool> hosting)
    {
        _fight = fight;
        _fight.HasChanged += FollowTheFight;
        _audience = audience;
        _broadcast = broadcast;
        _hosting = hosting;
    }

    public IReadOnlyList<SceneNpc> Npcs => _scene.Npcs;

    public bool IsFull => _scene.IsFull;

    internal Scene ToSave => _scene;

    /// <summary>True while the campaign holds NPCs that could not be read, which the first change here replaces.</summary>
    public bool ReplacesUnreadable { get; private set; }

    internal void SavedOneIsUnreadable() => ReplacesUnreadable = true;

    /// <summary>Rises with every change to the scene, but not when the session ends and it is let go.</summary>
    public int Revision { get; private set; }

    /// <summary>Adds an NPC and returns it, or null when it cannot be added.</summary>
    public SceneNpc? Add(SceneNpc npc)
    {
        var added = _hosting() ? _scene.Add(npc) : null;
        Changed(added is not null);
        return added;
    }

    /// <summary>Adds bodies for monsters and puts those in the fight, setting one up if there is none. All or nothing.</summary>
    public bool AddToFight(IReadOnlyList<SceneNpc> bodies, int bonus)
    {
        ArgumentNullException.ThrowIfNull(bodies);

        if (bodies.Count == 0 || !_scene.CanAdd(bodies) || bonus is < -Fight.MaxBonus or > Fight.MaxBonus)
        {
            return false;
        }

        _fight.New();
        var before = (_fight.Current?.Combatants ?? []).Select(combatant => combatant.Id).ToHashSet();
        if (!_fight.AddMonsters(Scene.NameInFight(bodies[0].Name), bodies.Count, bonus, bodies[0].Hidden))
        {
            return false;
        }

        var added = _fight.Current!.Combatants.Where(c => !before.Contains(c.Id)).OrderBy(c => c.AddedAs);
        foreach (var (body, combatant) in bodies.Zip(added))
        {
            _scene.Add(body with { Combatant = combatant.Id, Name = combatant.Name, Hidden = combatant.Hidden });
        }

        Changed(true);
        FollowTheFight();
        return true;
    }

    /// <summary>Puts an NPC already placed in the fight, setting one up if there is none.</summary>
    public bool AddToFight(Guid id, int bonus)
    {
        if (!CanJoinTheFight(id) || bonus is < -Fight.MaxBonus or > Fight.MaxBonus)
        {
            return false;
        }

        // First, because a new fight lets go of bodies tied to one that could not be read.
        _fight.New();
        var before = (_fight.Current?.Combatants ?? []).Select(combatant => combatant.Id).ToHashSet();
        if (_scene.Npcs.FirstOrDefault(npc => npc.Id == id) is not { } body
            || !_fight.AddMonsters(Scene.NameInFight(body.Name), 1, bonus, body.Hidden))
        {
            return false;
        }

        var combatant = _fight.Current!.Combatants.First(c => !before.Contains(c.Id));
        Changed(Edit(id, npc => Following(npc, combatant)));
        FollowTheFight();
        return true;
    }

    /// <summary>Whether this NPC is standing in the scene and has no combatant in the fight.</summary>
    public bool CanJoinTheFight(Guid id) =>
        _scene.Npcs.FirstOrDefault(npc => npc.Id == id) is { Down: false } npc
        && _fight.Current?.Combatants.Any(c => c.Id == npc.Combatant) != true;

    /// <summary>Adds a body for a monster already in the fight, unless it has one.</summary>
    public bool AddBodyFor(Guid combatantId, SceneNpc body)
    {
        ArgumentNullException.ThrowIfNull(body);

        if (!CanHaveBody(combatantId)
            || _fight.Current?.Combatants.FirstOrDefault(c => c.Id == combatantId) is not { } combatant
            || Add(Following(body, combatant)) is null)
        {
            return false;
        }

        FollowTheFight();
        return true;
    }

    /// <summary>Whether this is a monster in the fight without a body. Players' own characters are already there.</summary>
    public bool CanHaveBody(Guid combatantId) =>
        _fight.Current?.Combatants.FirstOrDefault(c => c.Id == combatantId) is { CharacterOf: null }
        && !_scene.Npcs.Any(npc => npc.Combatant == combatantId);

    public bool Change(Guid id, Func<SceneNpc, SceneNpc> change) => Changed(Edit(id, change));

    /// <summary>Hides or reveals an NPC, through the fight while its combatant is in it.</summary>
    public bool SetHidden(Guid id, bool hidden) =>
        _scene.Npcs.FirstOrDefault(npc => npc.Id == id)?.Combatant is { } combatant
        && _fight.Current?.Combatants.Any(c => c.Id == combatant) == true
            ? _fight.SetHidden(combatant, hidden)
            : Change(id, npc => npc with { Hidden = hidden });

    public bool Remove(Guid id) => Changed(_scene.Remove(id));

    /// <summary>Puts a saved scene back. Call it once hosting has started, which clears any earlier one.</summary>
    /// <param name="scene">The saved scene.</param>
    /// <param name="fightUnread">Whether the fight saved with it could not be read, and so may be back another time.</param>
    public bool Restore(Scene scene, bool fightUnread = false)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!_hosting())
        {
            return false;
        }

        _scene = scene;
        _fightUnread = fightUnread;

        // Players may still have been shown it standing.
        foreach (var body in scene.Npcs.Where(npc => npc is { Down: true, Hidden: false }))
        {
            _held[body.Id] = (body with { Down = false }, ShownTurn);
        }

        Changed(true);
        FollowTheFight();
        return true;
    }

    /// <summary>Sends what was held back to keep to a few updates a second.</summary>
    internal void Tick(TimeSpan sinceLastTick) => _broadcast.Tick(sinceLastTick, Seen);

    internal void Joined(AdmittedPeer peer) => _broadcast.PublishTo(peer, Seen);

    internal void Resumed(PeerCode peer)
    {
        if (_audience.Find(peer) is { } member)
        {
            _broadcast.PublishTo(member, Seen);
        }
    }

    /// <summary>Sends every view again, because those sent as the host's link dropped may be lost.</summary>
    internal void LinkRestored() => _broadcast.PublishAgain(Seen);

    /// <summary>Lets the scene go because the session is over. The fight goes first, which saves both.</summary>
    internal void Clear()
    {
        ReplacesUnreadable = false;
        _broadcast.Clear();
        _held.Clear();
        _tied.Clear();
        _fightUnread = false;
        if (_scene.Npcs.Count > 0)
        {
            _scene = new Scene();
        }
    }

    private Guid? ShownTurn => _fight.Current?.Shown?.TurnId;

    /// <summary>Copies what has changed in the fight to its bodies, and lets go of those whose combatant has left it.</summary>
    /// <remarks>Players may still be shown one that has left, and then its body waits until they are not.</remarks>
    private void FollowTheFight()
    {
        if (_fight.Current is not null)
        {
            _fightUnread = false;
        }
        else if (_fightUnread)
        {
            return;
        }

        var combatants = (_fight.Current?.Combatants ?? []).ToDictionary(combatant => combatant.Id);
        var shown = _fight.AsPlayersSee.Rows.ToDictionary(row => row.Id);
        var changed = false;
        foreach (var npc in _scene.Npcs.ToList())
        {
            if ((npc.Combatant ?? Returning(npc.Id)) is not { } id)
            {
                continue;
            }

            if (combatants.TryGetValue(id, out var combatant))
            {
                _tied[npc.Id] = (id, combatant.BaseName);
                changed |= Edit(npc.Id, body => Following(body, combatant));
            }
            else if (npc.Combatant is not null && !shown.ContainsKey(id))
            {
                changed |= npc.Down ? _scene.Remove(npc.Id) : Edit(npc.Id, Untied);
            }
        }

        foreach (var (id, (body, turn)) in _held.ToList())
        {
            // One back in play is shown as it is now, or not at all if its body has been removed.
            if (turn != ShownTurn
                || combatants.GetValueOrDefault(body.Combatant!.Value) is { Hidden: false, Defeated: false }
                || shown.GetValueOrDefault(body.Combatant.Value) is not { Defeated: false })
            {
                _held.Remove(id);
            }
        }

        if (_fight.Current is null)
        {
            _tied.Clear();
        }

        // Even with no change here, players' view of the fight may have caught up with what the DM's bodies already show.
        if (!Changed(changed))
        {
            _broadcast.Publish(Seen);
        }

        // Back can return a combatant that had left.
        Guid? Returning(Guid body) =>
            _tied.TryGetValue(body, out var was) && !_scene.Npcs.Any(npc => npc.Combatant == was.Combatant)
                ? was.Combatant
                : null;
    }

    private static SceneNpc Following(SceneNpc body, Combatant combatant) => body with
    {
        Combatant = combatant.Id, Name = combatant.Name, Hidden = combatant.Hidden, Down = combatant.Defeated,
    };

    /// <summary>A hidden one loses its number, which would tell players how many more there are.</summary>
    private SceneNpc Untied(SceneNpc body) => body with
    {
        Combatant = null,
        Name = body.Hidden && _tied.TryGetValue(body.Id, out var was) ? was.BaseName : body.Name,
    };

    /// <summary>Changes an NPC, keeping what players last saw of a body that leaves the DM's sight before theirs.</summary>
    private bool Edit(Guid id, Func<SceneNpc, SceneNpc> change)
    {
        var before = _scene.Npcs.FirstOrDefault(npc => npc.Id == id);
        if (before is null || !_scene.Change(id, change))
        {
            return false;
        }

        var after = _scene.Npcs.First(npc => npc.Id == id);
        if (after.Combatant is null || IsOut(after))
        {
            _held.Remove(id);
        }
        else if (IsOut(before) && before.Combatant is not null)
        {
            _held[id] = (before, ShownTurn);
        }

        return true;
    }

    private static bool IsOut(SceneNpc npc) => npc is { Hidden: false, Down: false };

    /// <summary>The NPCs as players may see them.</summary>
    /// <remarks>A combatant's body follows the turn order they are shown. The DM's own fight can be ahead of that, and
    /// a body that changed first would give away a hidden enemy's turn.</remarks>
    private List<SceneNpc> Seen()
    {
        var rows = _fight.AsPlayersSee.Rows.Where(row => !row.Defeated).ToDictionary(row => row.Id);
        var seen = new List<SceneNpc>();
        foreach (var npc in _scene.Npcs.Where(IsOut))
        {
            if (npc.Combatant is not { } combatant)
            {
                seen.Add(npc);
            }
            else if (_fightUnread)
            {
                seen.Add(npc with { Combatant = null });
            }
            else if (rows.TryGetValue(combatant, out var row))
            {
                seen.Add(npc with { Name = row.Name });
            }
        }

        foreach (var (body, _) in _held.Values)
        {
            if (rows.TryGetValue(body.Combatant!.Value, out var row) && !seen.Any(npc => npc.Combatant == body.Combatant))
            {
                seen.Add(body with { Name = row.Name });
            }
        }

        return seen;
    }

    private bool Changed(bool changed)
    {
        if (changed)
        {
            Revision++;
            ReplacesUnreadable = false;
            _broadcast.Publish(Seen);
        }

        return changed;
    }
}
