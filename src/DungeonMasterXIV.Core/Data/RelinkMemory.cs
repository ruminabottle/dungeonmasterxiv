using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Data;

/// <summary>A participant identifier this client was admitted with, stored under its session code.</summary>
public sealed class RememberedParticipant
{
    public string SessionCode { get; set; } = string.Empty;

    public Guid ParticipantId { get; set; }

    public DateTimeOffset? StoredUtc { get; set; }
}

/// <summary>Keeps every participant identifier this client was admitted with, each under the last code it was used on, for rejoining.</summary>
public sealed class RelinkMemory
{
    public List<RememberedParticipant> Remembered { get; set; } = new();

    public IReadOnlyList<RememberedParticipant> All() => Remembered;

    /// <summary>The ids to prove when joining: the one stored under this code first, then the most recently stored, as many as a request carries.</summary>
    public IReadOnlyList<Guid> IdsToProve(SessionCode code) =>
        Remembered
            .AsEnumerable()
            .Reverse()
            .OrderByDescending(entry => Matches(entry, code))
            .ThenByDescending(entry => entry.StoredUtc ?? DateTimeOffset.MinValue)
            .Select(entry => entry.ParticipantId)
            .Distinct()
            .Take(ParticipantProof.ListLength)
            .ToList();

    /// <summary>Stores the id under this code only, replacing what either was stored with before; false when nothing changed.</summary>
    public bool Remember(SessionCode code, Guid participantId)
    {
        var replaced = Remembered.Where(entry => Matches(entry, code) || entry.ParticipantId == participantId).ToList();
        if (replaced is [var only] && Matches(only, code) && only.ParticipantId == participantId)
        {
            return false;
        }

        Remembered.RemoveAll(replaced.Contains);
        Remembered.Add(new RememberedParticipant
        {
            SessionCode = code.Value,
            ParticipantId = participantId,
            StoredUtc = DateTimeOffset.UtcNow,
        });

        return true;
    }

    /// <summary>Removes the id stored under this code, and every other entry with the same id.</summary>
    public bool Forget(SessionCode code)
    {
        var ids = Remembered.Where(entry => Matches(entry, code)).Select(entry => entry.ParticipantId).ToHashSet();
        return Remembered.RemoveAll(entry => ids.Contains(entry.ParticipantId)) > 0;
    }

    private static bool Matches(RememberedParticipant entry, SessionCode code) =>
        string.Equals(entry.SessionCode, code.Value, StringComparison.Ordinal);
}
