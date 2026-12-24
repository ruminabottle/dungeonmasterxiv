using System;
using System.Globalization;
using DungeonMasterXIV.Campaigns;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>An unnamed campaign is named by its short date, with the year or time only when needed.</summary>
public sealed class AnUnnamedCampaignReadsAsItsDateTests
{
    [Fact]
    public void TheYearAndTimeAppearOnlyWhenNeeded()
    {
        var british = CultureInfo.GetCultureInfo("en-GB");
        var now = At(2026, 12, 24, 20);
        var alone = CreatedAt(At(2026, 11, 3, 13));
        var lastYear = CreatedAt(At(2025, 12, 24, 13));
        var afternoon = CreatedAt(At(2026, 12, 24, 13));
        var evening = CreatedAt(At(2026, 12, 24, 19));
        Campaign[] all = [alone, lastYear, afternoon, evening];

        Assert.Equal("Nov 3 campaign", CampaignName.For(alone, all, CultureInfo.GetCultureInfo("en-US"), now));
        Assert.Equal("3 Nov campaign", CampaignName.For(alone, all, british, now));
        Assert.Equal("24 Dec 2025 campaign", CampaignName.For(lastYear, all, british, now));
        Assert.Equal("24 Dec campaign, 13:00", CampaignName.For(afternoon, all, british, now));
        Assert.Equal("24 Dec campaign, 19:00", CampaignName.For(evening, all, british, now));
    }

    private static DateTimeOffset At(int year, int month, int day, int hour) =>
        new(new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Local));

    private static Campaign CreatedAt(DateTimeOffset at) =>
        new() { CampaignId = Guid.NewGuid(), CreatedUtc = at.ToUniversalTime() };
}
