using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Net;

/// <summary>The list of peers the host has admitted to the session.</summary>
public sealed class SessionAudience
{
    private readonly List<AdmittedPeer> _admitted = new();
    private readonly HashSet<PeerCode> _addressable = new();
    private readonly HashSet<PeerCode> _fighting = new();
    private readonly HashSet<PeerCode> _seeingNpcs = new();

    public IReadOnlyList<AdmittedPeer> Recipients => _admitted.AsReadOnly();

    public int Count => _admitted.Count;

    public AdmittedPeer Admit(
        PeerCode peerCode,
        SessionRole role = SessionRole.Player,
        byte[]? publicKey = null,
        DisplayName displayName = default,
        Guid? participantId = null)
    {
        var existing = _admitted.FirstOrDefault(peer => peer.PeerCode == peerCode);
        if (existing is not null)
        {
            return existing;
        }

        var peer = new AdmittedPeer(peerCode, role, publicKey, displayName, participantId);
        _admitted.Add(peer);
        return peer;
    }

    public bool Remove(PeerCode peerCode)
    {
        _addressable.Remove(peerCode);
        _fighting.Remove(peerCode);
        _seeingNpcs.Remove(peerCode);
        var peer = _admitted.FirstOrDefault(candidate => candidate.PeerCode == peerCode);
        return peer is not null && _admitted.Remove(peer);
    }

    public bool IsAdmitted(PeerCode peerCode) => _admitted.Any(peer => peer.PeerCode == peerCode);

    public AdmittedPeer? HolderOf(Guid participantId) =>
        _admitted.FirstOrDefault(peer => peer.ParticipantId == participantId);

    public AdmittedPeer? Find(PeerCode peerCode) =>
        _admitted.FirstOrDefault(peer => peer.PeerCode == peerCode);

    public void NoteAudiences(PeerCode peerCode, bool supported) => Note(_addressable, peerCode, supported);

    public void NoteFights(PeerCode peerCode, bool supported) => Note(_fighting, peerCode, supported);

    public void NoteNpcs(PeerCode peerCode, bool supported) => Note(_seeingNpcs, peerCode, supported);

    public bool SupportsAudiences(PeerCode peerCode) => _addressable.Contains(peerCode);

    /// <summary>Whether this member's plugin can show a fight; one that cannot is sent no view.</summary>
    public bool SupportsFights(PeerCode peerCode) => _fighting.Contains(peerCode);

    /// <summary>Whether this member's plugin can show NPCs; one that cannot is sent none and needs updating.</summary>
    public bool SupportsNpcs(PeerCode peerCode) => _seeingNpcs.Contains(peerCode);

    public void Clear()
    {
        _admitted.Clear();
        _addressable.Clear();
        _fighting.Clear();
        _seeingNpcs.Clear();
    }

    private static void Note(HashSet<PeerCode> supporting, PeerCode peerCode, bool supported)
    {
        if (supported)
        {
            supporting.Add(peerCode);
        }
        else
        {
            supporting.Remove(peerCode);
        }
    }
}
