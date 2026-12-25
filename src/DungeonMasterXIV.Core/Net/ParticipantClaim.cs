using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace DungeonMasterXIV.Net;

/// <summary>Which stored participant a join request says it is: proofs, or the bare id an older plugin sends.</summary>
public sealed class ParticipantClaim
{
    private readonly IReadOnlyList<byte[]> _proofs;
    private readonly string? _bareId;
    private readonly Func<Guid, byte[]> _expected;

    public ParticipantClaim(JoinDetails details, SessionCode code, byte[] joinerPublicKey, byte[] hostPublicKey)
    {
        ArgumentNullException.ThrowIfNull(details);

        _proofs = details.Proofs?.Take(ParticipantProof.ListLength).ToArray() ?? [];
        _bareId = details.ParticipantId;
        _expected = id => ParticipantProof.For(id, code, joinerPublicKey, hostPublicKey);
    }

    /// <summary>The known id the earliest proof belongs to (the player lists the likeliest first), or the bare id when it is known; null when nothing matches.</summary>
    public Guid? FindIn(IEnumerable<Guid> knownIds)
    {
        var known = knownIds.Select(id => (Id: id, Proof: _expected(id))).ToList();
        foreach (var proof in _proofs)
        {
            foreach (var candidate in known)
            {
                if (CryptographicOperations.FixedTimeEquals(proof, candidate.Proof))
                {
                    return candidate.Id;
                }
            }
        }

        return Guid.TryParseExact(_bareId, "D", out var bare) && known.Exists(candidate => candidate.Id == bare) ? bare : null;
    }
}
