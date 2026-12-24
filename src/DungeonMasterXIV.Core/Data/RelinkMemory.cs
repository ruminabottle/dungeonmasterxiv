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
    private readonly HashSet<Guid> _forgottenSinceTheRequest = new();

    /// <summary>The stored entries, the most recently used last.</summary>
    public List<RememberedParticipant> Remembered { get; set; } = new();

    public IReadOnlyList<RememberedParticipant> All() => Remembered;

    /// <summary>The ids to prove when joining: the one stored under this code first, then the most recently used, as many as a request carries.</summary>
    public IReadOnlyList<Guid> IdsToProve(SessionCode code) =>
        Remembered
            .AsEnumerable()
            .Reverse()
            .OrderByDescending(entry => Matches(entry, code))
            .Select(entry => entry.ParticipantId)
            .Distinct()
            .Take(ParticipantProof.ListLength)
            .ToList();

    /// <summary>The ids to prove for a new join request, after which an id forgotten earlier may be stored again.</summary>
    public IReadOnlyList<Guid> StartRequest(SessionCode code)
    {
        _forgottenSinceTheRequest.Clear();
        return IdsToProve(code);
    }

    /// <summary>Stores the id under this code only, as the most recently used, unless it was forgotten since the request; false when nothing changed.</summary>
    public bool Remember(SessionCode code, Guid participantId)
    {
        if (_forgottenSinceTheRequest.Contains(participantId))
        {
            return false;
        }

        var replaced = Remembered.Where(entry => Matches(entry, code) || entry.ParticipantId == participantId).ToList();
        var unchanged = replaced.Find(entry => Matches(entry, code) && entry.ParticipantId == participantId);
        if (unchanged is not null && replaced.Count == 1 && ReferenceEquals(Remembered[^1], unchanged))
        {
            return false;
        }

        Remembered.RemoveAll(replaced.Contains);
        Remembered.Add(unchanged ?? new RememberedParticipant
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
        _forgottenSinceTheRequest.UnionWith(ids);
        return Remembered.RemoveAll(entry => ids.Contains(entry.ParticipantId)) > 0;
    }

    private static bool Matches(RememberedParticipant entry, SessionCode code) =>
        string.Equals(entry.SessionCode, code.Value, StringComparison.Ordinal);
}
