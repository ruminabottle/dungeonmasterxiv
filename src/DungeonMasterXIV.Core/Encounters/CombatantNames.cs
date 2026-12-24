using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Encounters;

/// <summary>Cleans combatant names and numbers the ones that repeat, without giving hidden ones away.</summary>
internal static class CombatantNames
{
    public static bool TryClean(string? typed, out string name)
    {
        var valid = DisplayName.TryParse(typed, out var parsed);
        name = valid ? parsed.Value : string.Empty;
        return valid;
    }

    /// <summary>The name with its number, shortened if needed so that the whole still fits.</summary>
    public static string Numbered(string baseName, int? number)
    {
        if (number is not { } given)
        {
            return baseName;
        }

        var suffix = $" {given.ToString(CultureInfo.InvariantCulture)}";
        var text = new StringInfo(baseName);
        var room = DisplayName.MaxLength - suffix.Length;
        var kept = text.LengthInTextElements > room
            ? text.SubstringByTextElements(0, room).TrimEnd()
            : baseName;
        return kept + suffix;
    }

    /// <summary>Numbers those who just came into sight, then the hidden ones. Names already in sight stay.</summary>
    public static void Settle(TurnOrder order, IReadOnlyCollection<Guid> cameIntoSight, ShownTurn? shown)
    {
        var all = order.All.OrderBy(combatant => combatant.AddedAs).ToList();
        var inSight = all
            .Where(c => !c.Hidden && (c.CharacterOf is not null || !cameIntoSight.Contains(c.Id)))
            .ToList();
        var taken = inSight.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Players can still be looking at someone already hidden or removed.
        if (shown is not null && !all.Any(c => c.Id == shown.Combatant.Id && !c.Hidden))
        {
            taken.Add(shown.Combatant.Name);
        }

        foreach (var newcomer in all.Where(c => !c.Hidden).Except(inSight))
        {
            var needsNone = newcomer.NameNumber is null
                && !taken.Contains(newcomer.BaseName)
                && !inSight.Any(c => SameName(c, newcomer));
            var named = newcomer with
            {
                NameNumber = needsNone ? null : FirstFree(newcomer.BaseName, 1, taken),
            };
            order.Replace(named);
            inSight.Add(named);
            taken.Add(named.Name);
        }

        var hiddenGroups = all
            .Where(c => c.Hidden && c.CharacterOf is null)
            .GroupBy(c => c.BaseName, StringComparer.OrdinalIgnoreCase);

        foreach (var group in hiddenGroups)
        {
            var last = inSight.Where(c => SameName(c, group.First())).Max(c => (int?)(c.NameNumber ?? 1)) ?? 0;

            foreach (var hidden in group.OrderBy(c => c.NameNumber ?? 1))
            {
                var needsNone = hidden.NameNumber is null && last == 0 && !taken.Contains(hidden.BaseName);
                var number = needsNone ? (int?)null : FirstFree(hidden.BaseName, last + 1, taken);
                var named = hidden with { NameNumber = number };
                order.Replace(named);
                taken.Add(named.Name);
                last = number ?? 1;
            }
        }
    }

    // A name without a number counts as the first.
    private static int FirstFree(string baseName, int from, HashSet<string> taken)
    {
        var number = from;
        while (taken.Contains(Numbered(baseName, number)) || (number == 1 && taken.Contains(baseName)))
        {
            number++;
        }

        return number;
    }

    private static bool SameName(Combatant one, Combatant other) =>
        string.Equals(one.BaseName, other.BaseName, StringComparison.OrdinalIgnoreCase);
}
