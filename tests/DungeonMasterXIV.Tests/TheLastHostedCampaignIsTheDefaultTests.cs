using System;
using DungeonMasterXIV.Campaigns;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>The picker defaults to the campaign hosted last, and an explicit "new" is not overridden by it.</summary>
public sealed class TheLastHostedCampaignIsTheDefaultTests
{
    [Fact]
    public void TheDefaultFollowsHostingAndYieldsToAChoice()
    {
        var archive = new MemoryArchive();
        var store = new CampaignStore(archive, new SilentStoreLog());
        var older = store.Create(null);
        older.CreatedUtc = DateTimeOffset.UtcNow.AddDays(-7);
        store.Save(older);
        var newer = store.Create(null);
        var hosting = new HostingCampaign(store);

        Assert.Same(newer, hosting.Chosen);

        hosting.Choose(older.CampaignId);
        Assert.Same(older, hosting.StartFor());
        hosting.Ended();

        var reloaded = new HostingCampaign(new CampaignStore(archive, new SilentStoreLog()));
        Assert.Equal(older.CampaignId, reloaded.Chosen?.CampaignId);

        hosting.ChooseNew();
        Assert.Null(hosting.Chosen);
        var created = hosting.StartFor();
        hosting.Ended();
        Assert.Same(created, hosting.Chosen);

        store.Delete(created.CampaignId);
        Assert.Same(older, hosting.Chosen);
    }
}
