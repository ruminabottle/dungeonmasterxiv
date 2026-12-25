using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DungeonMasterXIV.Campaigns;

/// <summary>A saved campaign: identifier, name, preferred session code, display-name alias, participants, fight and scene.</summary>
public sealed class Campaign
{
    public Guid CampaignId { get; set; }

    public string? PreferredCode { get; set; }

    public string? Name { get; set; }

    public string? DisplayNameAlias { get; set; }

    public bool LetReturningPlayersIn { get; set; }

    public List<CampaignParticipant> Participants { get; set; } = new();

    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>When a session was last started with this campaign; null when it was last hosted by an older build.</summary>
    public DateTimeOffset? LastHostedUtc { get; set; }

    /// <summary>The fight as last saved, kept as raw JSON so that one this build cannot read is not lost.</summary>
    [JsonConverter(typeof(RawJsonConverter))]
    public JsonElement? Fight { get; set; }

    /// <summary>The NPCs placed in the world as last saved, kept as raw JSON for the same reason.</summary>
    [JsonConverter(typeof(RawJsonConverter))]
    public JsonElement? Scene { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    [JsonIgnore]
    public Dictionary<string, JsonElement>? FileUnknownProperties { get; set; }
}
