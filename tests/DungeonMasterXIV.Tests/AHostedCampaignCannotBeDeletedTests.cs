using System;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>A campaign cannot be deleted while it is hosted, and can be once hosting ends.</summary>
public sealed class AHostedCampaignCannotBeDeletedTests
{
    [Fact]
    public void DeletionWaitsUntilHostingEnds()
    {
        var store = new CampaignStore(new MemoryArchive(), new SilentStoreLog());
        var hosting = new HostingCampaign(store);
        var deletion = new CampaignDeletion(store, new RetainedLogStore(new NoLogs()), hosting);
        var campaign = hosting.StartFor();

        Assert.False(deletion.Delete(campaign.CampaignId));
        Assert.Same(campaign, store.Find(campaign.CampaignId));

        hosting.Ended();

        Assert.True(deletion.Delete(campaign.CampaignId));
        Assert.Null(store.Find(campaign.CampaignId));
    }

    private sealed class NoLogs : IRetainedLogArchive
    {
        public bool Delete(Guid campaignId) => false;
    }
}
