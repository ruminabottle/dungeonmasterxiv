using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Scenes;

/// <summary>The NPCs a DM has placed, in the order they were added, and the limits they keep to.</summary>
public sealed class Scene
{
    public const int MaxNpcs = 8;
    public const float MinSize = 0.25f;
    public const float MaxSize = 4f;

    // No zone in the game comes near this far from its middle.
    private const float MaxCoordinate = 100_000f;

    private readonly List<SceneNpc> _npcs = [];

    public IReadOnlyList<SceneNpc> Npcs => _npcs;

    public bool IsFull => _npcs.Count >= MaxNpcs;

    /// <summary>Adds an NPC, or returns null when the scene is full or a part of it could not be right.</summary>
    public SceneNpc? Add(SceneNpc npc)
    {
        ArgumentNullException.ThrowIfNull(npc);

        var added = npc with { Id = Guid.NewGuid() };
        if (IsFull || !IsSound(added))
        {
            return null;
        }

        _npcs.Add(added);
        return added;
    }

    /// <summary>Whether all of these would fit and could be placed.</summary>
    internal bool CanAdd(IReadOnlyCollection<SceneNpc> npcs) =>
        _npcs.Count + npcs.Count <= MaxNpcs && npcs.All(npc => IsSound(npc with { Id = Guid.NewGuid() }));

    /// <summary>Changes an NPC; false when it is gone, nothing changed, or the result could not be right.</summary>
    public bool Change(Guid id, Func<SceneNpc, SceneNpc> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var index = _npcs.FindIndex(npc => npc.Id == id);
        if (index < 0)
        {
            return false;
        }

        var changed = change(_npcs[index]) with { Id = id };
        if (changed == _npcs[index] || !IsSound(changed))
        {
            return false;
        }

        _npcs[index] = changed;
        return true;
    }

    public bool Remove(Guid id) => _npcs.RemoveAll(npc => npc.Id == id) > 0;

    /// <summary>A name as it may be shown, or null when it is refused. An empty one is allowed and shows nothing.</summary>
    public static string? CleanName(string? typed) =>
        string.IsNullOrWhiteSpace(typed) ? string.Empty
        : IsName(typed.Trim()) ? typed.Trim()
        : null;

    /// <summary>The game's name for a monster as an NPC can carry it: cut when too long, empty when it cannot be shown.</summary>
    public static string NameFrom(string gameName)
    {
        ArgumentNullException.ThrowIfNull(gameName);

        var parts = new StringInfo(gameName.Replace("#", string.Empty, StringComparison.Ordinal).Replace("%", string.Empty, StringComparison.Ordinal).Trim());
        var cut = parts.LengthInTextElements > DisplayName.MaxLength
            ? parts.SubstringByTextElements(0, DisplayName.MaxLength)
            : parts.String;
        return CleanName(cut) ?? string.Empty;
    }

    /// <summary>A monster's name as the fight can take it, which allows less punctuation than the game.</summary>
    public static string NameInFight(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var plain = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            plain.Append(IsPunctuation(rune) && !DisplayName.TryParse(rune.ToString(), out _) ? "-" : rune.ToString());
        }

        return DisplayName.TryParse(plain.ToString(), out var clean) ? clean.Value : "Monster";
    }

    /// <summary>Brings an angle into the half turn either side of zero, as the game keeps them.</summary>
    public static float Turned(float radians) => MathF.IEEERemainder(radians, MathF.Tau);

    /// <summary>Rebuilds a scene, or returns null when any part of it could not have been placed.</summary>
    internal static Scene? From(IReadOnlyList<SceneNpc?> npcs)
    {
        if (npcs.Count > MaxNpcs || !npcs.All(IsSound) || npcs.DistinctBy(npc => npc!.Id).Count() != npcs.Count
            || npcs.Where(npc => npc!.Combatant is not null).GroupBy(npc => npc!.Combatant).Any(tied => tied.Count() > 1))
        {
            return null;
        }

        var scene = new Scene();
        scene._npcs.AddRange(npcs!);
        return scene;
    }

    internal static bool IsSound(SceneNpc? npc) =>
        npc is { Look.IsSound: true, Place.IsSound: true }
        && npc.Id != Guid.Empty
        && (!npc.Down || npc.Combatant is not null)
        && CleanName(npc.Name) == npc.Name
        && IsCoordinate(npc.X) && IsCoordinate(npc.Y) && IsCoordinate(npc.Z)
        && float.Abs(npc.Facing) <= MathF.Tau
        && npc.Size is >= MinSize and <= MaxSize;

    /// <summary>As strict as a player's name, but with the punctuation that the game's own monster names use.</summary>
    private static bool IsName(string name)
    {
        var plain = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            plain.Append(IsPunctuation(rune) ? "-" : rune.ToString());
        }

        return DisplayName.FitsInBytes(name)
            && !DisplayName.IsReserved(name)
            && DisplayName.TryParse(plain.ToString(), out _);
    }

    // Not % or #, which mean something to the code that draws text.
    private static bool IsPunctuation(Rune rune) => rune.Value is not ('%' or '#') && Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.DashPunctuation
        or UnicodeCategory.OpenPunctuation
        or UnicodeCategory.ClosePunctuation
        or UnicodeCategory.InitialQuotePunctuation
        or UnicodeCategory.FinalQuotePunctuation
        or UnicodeCategory.OtherPunctuation
        or UnicodeCategory.LetterNumber
        or UnicodeCategory.MathSymbol;

    // Comparisons with NaN are false, so this refuses it too.
    private static bool IsCoordinate(float value) => float.Abs(value) <= MaxCoordinate;
}
