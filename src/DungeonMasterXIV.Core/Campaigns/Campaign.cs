using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DungeonMasterXIV.Campaigns;

/// <summary>A saved campaign: identifier, name, preferred session code, display-name alias and participants.</summary>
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

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    [JsonIgnore]
    public Dictionary<string, JsonElement>? FileUnknownProperties { get; set; }
}
