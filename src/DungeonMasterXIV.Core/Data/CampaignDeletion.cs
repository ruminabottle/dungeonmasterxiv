using System;
using DungeonMasterXIV.Campaigns;

namespace DungeonMasterXIV.Data;

/// <summary>Deletes a campaign together with its retained session log, unless it is being hosted.</summary>
public sealed class CampaignDeletion(CampaignStore campaigns, RetainedLogStore logs, HostingCampaign hosting)
{
    private readonly CampaignStore _campaigns =
        campaigns ?? throw new ArgumentNullException(nameof(campaigns));

    private readonly RetainedLogStore _logs =
        logs ?? throw new ArgumentNullException(nameof(logs));

    private readonly HostingCampaign _hosting =
        hosting ?? throw new ArgumentNullException(nameof(hosting));

    public bool IsInUse(Guid campaignId) => _hosting.Current?.CampaignId == campaignId;

    public bool Delete(Guid campaignId) =>
        !IsInUse(campaignId) && (_campaigns.Delete(campaignId) | _logs.DeleteFor(campaignId));
}
