using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonMasterXIV.Campaigns;

/// <summary>Names a campaign: its stored name, or its local creation date, with the year or time only when needed.</summary>
public static class CampaignName
{
    /// <summary>The name to show for a campaign beside <paramref name="all"/> the stored ones.</summary>
    public static string For(
        Campaign campaign, IReadOnlyList<Campaign> all, CultureInfo? culture = null, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(all);

        if (!IsUnnamed(campaign))
        {
            return campaign.Name!;
        }

        var reader = culture ?? CultureInfo.CurrentCulture;
        var created = campaign.CreatedUtc.ToLocalTime();
        var thisYear = (now ?? DateTimeOffset.UtcNow).ToLocalTime().Year;
        var name = $"{created.ToString(DatePattern(reader, withYear: created.Year != thisYear), reader)} campaign";

        var sharesItsDate = all.Any(other =>
            other.CampaignId != campaign.CampaignId
            && IsUnnamed(other)
            && other.CreatedUtc.ToLocalTime().Date == created.Date);

        return sharesItsDate ? $"{name}, {created.ToString("t", reader)}" : name;
    }

    private static bool IsUnnamed(Campaign campaign) => string.IsNullOrWhiteSpace(campaign.Name);

    private static string DatePattern(CultureInfo culture, bool withYear) =>
        (withYear ? LongDateWithoutWeekday(culture) : culture.DateTimeFormat.MonthDayPattern)
            .Replace("MMMM", "MMM", StringComparison.Ordinal);

    private static string LongDateWithoutWeekday(CultureInfo culture) =>
        culture.DateTimeFormat.LongDatePattern
            .Replace("dddd", string.Empty, StringComparison.Ordinal)
            .Replace("ddd", string.Empty, StringComparison.Ordinal)
            .Trim(' ', ',', '،', '、')
            .Replace("  ", " ", StringComparison.Ordinal);
}
