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
    private Scene _scene = new();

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

        if (bodies.Count == 0 || !_scene.CanAdd(bodies))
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

        return Changed(true);
    }

    /// <summary>Adds a body for a monster already in the fight, unless it has one.</summary>
    public bool AddBodyFor(Guid combatantId, SceneNpc body)
    {
        ArgumentNullException.ThrowIfNull(body);

        return CanHaveBody(combatantId)
            && _fight.Current?.Combatants.FirstOrDefault(c => c.Id == combatantId) is { } combatant
            && Add(Following(body with { Combatant = combatantId }, combatant)) is not null;
    }

    /// <summary>Whether this is a monster in the fight without a body. Players' own characters are already there.</summary>
    public bool CanHaveBody(Guid combatantId) =>
        _fight.Current?.Combatants.FirstOrDefault(c => c.Id == combatantId) is { CharacterOf: null }
        && !_scene.Npcs.Any(npc => npc.Combatant == combatantId);

    public bool Change(Guid id, Func<SceneNpc, SceneNpc> change) => Changed(_scene.Change(id, change));

    public bool Remove(Guid id) => Changed(_scene.Remove(id));

    /// <summary>Puts a saved scene back. Call it once hosting has started, which clears any earlier one.</summary>
    public bool Restore(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!_hosting())
        {
            return false;
        }

        _scene = scene;
        Changed(true);
        FollowTheFight();
        return true;
    }

    /// <summary>Sends what was held back to keep to a few updates a second.</summary>
    internal void Tick(TimeSpan sinceLastTick) => _broadcast.Tick(sinceLastTick, _scene);

    internal void Joined(AdmittedPeer peer) => _broadcast.PublishTo(peer, _scene);

    internal void Resumed(PeerCode peer)
    {
        if (_audience.Find(peer) is { } member)
        {
            _broadcast.PublishTo(member, _scene);
        }
    }

    /// <summary>Sends every view again, because those sent as the host's link dropped may be lost.</summary>
    internal void LinkRestored() => _broadcast.PublishAgain(_scene);

    /// <summary>Lets the scene go because the session is over. The fight goes first, which saves both.</summary>
    internal void Clear()
    {
        ReplacesUnreadable = false;
        _broadcast.Clear();
        if (_scene.Npcs.Count > 0)
        {
            _scene = new Scene();
        }
    }

    /// <summary>Copies what has changed in the fight to its bodies, and lets go of those whose combatant has left it.</summary>
    /// <remarks>Players may still be shown one that has left, and then its body waits until they are not.</remarks>
    private void FollowTheFight()
    {
        var combatants = (_fight.Current?.Combatants ?? []).ToDictionary(combatant => combatant.Id);
        var shown = _fight.AsPlayersSee.Rows.Select(row => row.Id).ToHashSet();
        var changed = false;
        foreach (var npc in _scene.Npcs.Where(npc => npc.Combatant is not null).ToList())
        {
            var id = npc.Combatant!.Value;
            if (combatants.TryGetValue(id, out var combatant))
            {
                changed |= _scene.Change(npc.Id, body => Following(body, combatant));
            }
            else if (!shown.Contains(id))
            {
                changed |= npc.Down
                    ? _scene.Remove(npc.Id)
                    : _scene.Change(npc.Id, body => body with { Combatant = null });
            }
        }

        if (changed)
        {
            Changed(true);
        }
        else if (_scene.Npcs.Any(npc => npc.Combatant is not null))
        {
            // Players' view of the fight may have caught up with what the bodies already show the DM.
            _broadcast.Publish(_scene);
        }
    }

    private static SceneNpc Following(SceneNpc body, Combatant combatant) =>
        body with { Name = combatant.Name, Hidden = combatant.Hidden, Down = combatant.Defeated };

    private bool Changed(bool changed)
    {
        if (changed)
        {
            Revision++;
            ReplacesUnreadable = false;
            _broadcast.Publish(_scene);
        }

        return changed;
    }
}
