using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Encounters;

/// <summary>Converts a fight to and from the JSON kept in its campaign, refusing any that could not have been saved.</summary>
public static class FightFile
{
    public const int CurrentVersion = 1;

    // Far beyond any real fight, and far from overflowing.
    private const int MaxCount = 1_000_000;

    private static readonly JsonSerializerOptions Options = new()
    {
        IgnoreReadOnlyProperties = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static JsonElement Save(Fight fight)
    {
        ArgumentNullException.ThrowIfNull(fight);

        return JsonSerializer.SerializeToElement(new SavedFight(CurrentVersion, fight.State), Options);
    }

    /// <summary>Rebuilds a saved fight, or returns false if any part of it is wrong or from a newer version.</summary>
    public static bool TryLoad(JsonElement saved, out Fight? fight)
    {
        fight = null;

        try
        {
            if (saved.Deserialize<SavedFight>(Options) is not { Version: CurrentVersion } read || !IsSound(read.State))
            {
                return false;
            }

            fight = new Fight(read.State);
            return true;
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool IsSound(FightState state)
    {
        var all = state.Combatants;
        var characters = all.Select(combatant => combatant?.CharacterOf).OfType<string>().ToList();

        if (!AreSound(all, Fight.MaxCombatants)
            || characters.Distinct().Count() != characters.Count
            || !state.RemovedSeats.All(IsSeat))
        {
            return false;
        }

        return state.Phase switch
        {
            FightPhase.Setup => state is { Round: 0, ActingId: null, Shown: null, ComingIn.Count: 0 }
                && state.TurnId == Guid.Empty
                && !all.Any(combatant => combatant.Deferring || combatant.HasGone || combatant.JustAdded),
            FightPhase.Running => IsCount(state.Round)
                && AreComingIn(state.ComingIn, all)
                && IsTurnSound(state),
            _ => false,
        };
    }

    private static bool AreComingIn(IReadOnlyList<Guid> comingIn, IReadOnlyList<Combatant> all) =>
        comingIn.Distinct().Count() == comingIn.Count
        && comingIn.All(id => all.Any(combatant => combatant.Id == id && combatant.Deferring));

    private static bool IsTurnSound(FightState state)
    {
        if (state.ActingId is null)
        {
            return state.TurnId == Guid.Empty && (state.Shown is null || IsSound(state.Shown, state.Combatants));
        }

        if (state.TurnId == Guid.Empty
            || state.Combatants.FirstOrDefault(combatant => combatant.Id == state.ActingId)
                is not { Deferring: false } acting)
        {
            return false;
        }

        if (acting.Hidden)
        {
            return state.Shown is null || IsSound(state.Shown, state.Combatants);
        }

        return state.Shown is { } shown
            && shown.TurnId == state.TurnId
            && shown.ActingId == acting.Id
            && shown.Round == state.Round
            && shown.OrderRound == state.Round
            && shown.Combatants.SequenceEqual(state.Combatants.Where(combatant => !combatant.Hidden));
    }

    /// <summary>Whether the turn players were last shown fits the real fight. Its own combatant may be gone or hidden.</summary>
    private static bool IsSound(ShownTurn shown, IReadOnlyList<Combatant> all)
    {
        if (shown.TurnId == Guid.Empty
            || !IsCount(shown.Round)
            || !IsCount(shown.OrderRound)
            || !AreSound(shown.Combatants, FightView.MaxRows)
            || shown.Combatants.Any(seen => seen.Hidden)
            || shown.Combatants.All(seen => seen.Id != shown.ActingId))
        {
            return false;
        }

        // Only who has gone can differ from the real order.
        var others = shown.Combatants.Where(seen => seen.Id != shown.ActingId).Select(WithoutTurns);
        var real = all.Where(now => !now.Hidden && now.Id != shown.ActingId).Select(WithoutTurns);
        return others.ToHashSet().SetEquals(real);
    }

    private static Combatant WithoutTurns(Combatant combatant) =>
        combatant with { HasGone = false, JustAdded = false };

    private static bool AreSound(IReadOnlyList<Combatant> combatants, int max) =>
        combatants.Count <= max
        && combatants.All(IsSound)
        && combatants.DistinctBy(combatant => combatant.Id).Count() == combatants.Count
        && combatants.SkipWhile(combatant => !combatant.Deferring).All(combatant => combatant.Deferring);

    // The DM can set any number, so only a rolled one has a range.
    private static bool IsSound(Combatant? combatant) =>
        combatant is not null
        && combatant.Id != Guid.Empty
        && CombatantNames.TryClean(combatant.BaseName, out var clean)
        && clean == combatant.BaseName
        && (combatant.NameNumber is not { } nameNumber || IsCount(nameNumber))
        && IsCount(combatant.AddedAs)
        && combatant.Bonus is >= -Fight.MaxBonus and <= Fight.MaxBonus
        && (combatant.Number is null
            ? !combatant.SetByDm
            : combatant.HadNumber && (combatant.SetByDm || InitiativeRoll.CanTotal(combatant.Number.Value)))
        && (combatant.OwnerSeat is null || (IsSeat(combatant.OwnerSeat) && !combatant.Hidden))
        && (combatant.CharacterOf is null || IsSeat(combatant.CharacterOf));

    private static bool IsCount(int value) => value is >= 1 and <= MaxCount;

    private static bool IsSeat(string? seat) =>
        (Guid.TryParseExact(seat, "D", out var id) && id.ToString("D") == seat) || PeerCode.TryParse(seat, out _);

    /// <summary>The saved form, with a version so that a later release can change it.</summary>
    private sealed record SavedFight(int Version, FightState State);
}
