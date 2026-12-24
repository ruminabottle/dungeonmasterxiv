using DungeonMasterXIV.Campaigns;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>A campaign started for hosting stops being current as soon as hosting is not running.</summary>
public sealed class AFailedStartClosesItsCampaignTests
{
    [Fact]
    public void HostingThatStopsAfterAFailureLeavesNoCampaignCurrent()
    {
        var hosting = new HostingCampaign(new CampaignStore(new MemoryArchive(), new SilentStoreLog()));
        hosting.StartFor();

        hosting.Follow(hosting: false);

        Assert.Null(hosting.Current);
    }
}
