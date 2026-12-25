using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>Sends members the NPCs they may see when those change, a few times a second at most.</summary>
internal sealed class SceneBroadcast(RosterBroadcast roster, SessionAudience audience, Func<FightView> fight)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<PeerCode, SceneView> _sent = new();

    /// <summary>The id players know each visible NPC by.</summary>
    private readonly Dictionary<Guid, Guid> _shownAs = new();

    private TimeSpan _sinceSent = Interval;
    private bool _due;

    /// <summary>Sends the scene to everyone whose view of it changed, now or once enough time has passed.</summary>
    public void Publish(Scene scene)
    {
        _due = true;
        SendWhenDue(scene);
    }

    public void Tick(TimeSpan sinceLastTick, Scene scene)
    {
        if (_sinceSent < Interval)
        {
            _sinceSent += sinceLastTick;
        }

        SendWhenDue(scene);
    }

    /// <summary>Sends one member their view at once, even if nothing has changed.</summary>
    public void PublishTo(AdmittedPeer peer, Scene scene)
    {
        _sent.Remove(peer.PeerCode);
        SendIfChanged(peer, SceneView.For(scene, fight(), _shownAs));
    }

    /// <summary>Sends every member their view at once, even if nothing has changed.</summary>
    public void PublishAgain(Scene scene)
    {
        _sent.Clear();
        SendToAll(scene);
    }

    public void Clear()
    {
        _sent.Clear();
        _shownAs.Clear();
        _sinceSent = Interval;
        _due = false;
    }

    private void SendWhenDue(Scene scene)
    {
        if (_due && _sinceSent >= Interval)
        {
            SendToAll(scene);
        }
    }

    private void SendToAll(Scene scene)
    {
        _due = false;
        foreach (var departed in _sent.Keys.Where(code => !audience.IsAdmitted(code)).ToList())
        {
            _sent.Remove(departed);
        }

        var view = SceneView.For(scene, fight(), _shownAs);
        foreach (var peer in audience.Recipients)
        {
            // Only a real send starts the wait, so a hidden NPC's changes never delay a visible one's.
            if (SendIfChanged(peer, view))
            {
                _sinceSent = TimeSpan.Zero;
            }
        }
    }

    private bool SendIfChanged(AdmittedPeer peer, SceneView view)
    {
        if (!audience.SupportsNpcs(peer.PeerCode)
            || (_sent.TryGetValue(peer.PeerCode, out var last) && view == last)
            || !roster.PublishSceneTo(peer, view))
        {
            return false;
        }

        _sent[peer.PeerCode] = view;
        return true;
    }
}
