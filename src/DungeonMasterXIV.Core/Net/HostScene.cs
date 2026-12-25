using System;
using System.Collections.Generic;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>The DM's scene while hosting: every change goes through here, then out to the players it shows for.</summary>
public sealed class HostScene
{
    private readonly SessionAudience _audience;
    private readonly SceneBroadcast _broadcast;
    private readonly Func<bool> _hosting;
    private Scene _scene = new();

    internal HostScene(SessionAudience audience, SceneBroadcast broadcast, Func<bool> hosting)
    {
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
        return Changed(true);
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
