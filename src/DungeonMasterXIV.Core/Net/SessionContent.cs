using System.Collections.Generic;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>The decrypted body of a session payload: roster, closing time, leaving flag, message, entries, fight, or scene.</summary>
public sealed class SessionContent
{
    public IReadOnlyList<RosterEntry>? Roster { get; init; }

    public long? ClosingAtUtcTicks { get; init; }

    public bool? Leaving { get; init; }

    public string? Saying { get; init; }

    public SharedRoll? Rolling { get; init; }

    public MessageAudience? Audience { get; init; }

    public bool? Audiences { get; init; }

    public IReadOnlyList<StreamLine>? Entries { get; init; }

    /// <summary>The fight as this player may see it; missing means nothing changed.</summary>
    public FightView? Fight { get; init; }

    public FightRequest? FightRequest { get; init; }

    /// <summary>The NPCs this player may see; missing means nothing changed, and an empty view means none.</summary>
    public SceneView? Scene { get; init; }
}

/// <summary>One roster entry: a peer's code, display name and role.</summary>
public readonly record struct RosterEntry(string PeerCode, string DisplayName, SessionRole Role);
