using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>Sends members the NPCs they may see when those change, a few times a second at most.</summary>
internal sealed class SceneBroadcast(RosterBroadcast roster, SessionAudience audience)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<PeerCode, SceneView> _sent = new();

    /// <summary>The id players know each visible NPC by.</summary>
    private readonly Dictionary<Guid, Guid> _shownAs = new();

    /// <summary>Those sent a first view. Sending it anywhere but on joining would tell them that something had changed.</summary>
    private readonly HashSet<PeerCode> _joined = [];

    private TimeSpan _sinceSent = Interval;
    private bool _due;

    /// <summary>Sends the scene to everyone whose view of it changed, now or once enough time has passed.</summary>
    public void Publish(Func<IReadOnlyList<SceneNpc>> visible)
    {
        _due = true;
        SendWhenDue(visible);
    }

    public void Tick(TimeSpan sinceLastTick, Func<IReadOnlyList<SceneNpc>> visible)
    {
        if (_sinceSent < Interval)
        {
            _sinceSent += sinceLastTick;
        }

        SendWhenDue(visible);
    }

    /// <summary>Sends one member their view at once, even if nothing has changed.</summary>
    public void PublishTo(AdmittedPeer peer, Func<IReadOnlyList<SceneNpc>> visible)
    {
        _joined.Add(peer.PeerCode);
        _sent.Remove(peer.PeerCode);
        SendIfChanged(peer, SceneView.For(visible(), _shownAs));
    }

    /// <summary>Sends every member their view at once, even if nothing has changed.</summary>
    public void PublishAgain(Func<IReadOnlyList<SceneNpc>> visible)
    {
        _sent.Clear();
        SendToAll(visible);
    }

    public void Clear()
    {
        _sent.Clear();
        _joined.Clear();
        _shownAs.Clear();
        _sinceSent = Interval;
        _due = false;
    }

    private void SendWhenDue(Func<IReadOnlyList<SceneNpc>> visible)
    {
        if (_due && _sinceSent >= Interval)
        {
            SendToAll(visible);
        }
    }

    private void SendToAll(Func<IReadOnlyList<SceneNpc>> visible)
    {
        _due = false;
        foreach (var departed in _sent.Keys.Where(code => !audience.IsAdmitted(code)).ToList())
        {
            _sent.Remove(departed);
        }

        _joined.RemoveWhere(code => !audience.IsAdmitted(code));

        var view = SceneView.For(visible(), _shownAs);
        foreach (var peer in audience.Recipients.Where(peer => _joined.Contains(peer.PeerCode)))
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
