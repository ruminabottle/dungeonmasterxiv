using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;

namespace DungeonMasterXIV.Net;

/// <summary>Sends each member their own view of the fight, but only when it differs from the last one sent.</summary>
internal sealed class FightBroadcast(RosterBroadcast roster, SessionAudience audience)
{
    private readonly Dictionary<PeerCode, FightView> _sent = new();

    public void Publish(Fight? fight)
    {
        foreach (var departed in _sent.Keys.Where(code => !audience.IsAdmitted(code)).ToList())
        {
            Forget(departed);
        }

        foreach (var peer in audience.Recipients)
        {
            if (!audience.SupportsFights(peer.PeerCode))
            {
                continue;
            }

            var view = PlayerFightView.For(fight, SeatKey.For(peer));
            if (_sent.TryGetValue(peer.PeerCode, out var last) && view == last)
            {
                continue;
            }

            if (roster.PublishFightTo(peer, view))
            {
                _sent[peer.PeerCode] = view;
            }
        }
    }

    /// <summary>Makes the next publish send to this member even if nothing has changed.</summary>
    public void Forget(PeerCode peer) => _sent.Remove(peer);

    public void ForgetAll() => _sent.Clear();
}
