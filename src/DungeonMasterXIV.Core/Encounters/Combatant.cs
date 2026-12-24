using System;

namespace DungeonMasterXIV.Encounters;

/// <summary>One entry in a fight, as the DM sees it.</summary>
public sealed record Combatant
{
    public required Guid Id { get; init; }

    public required string BaseName { get; init; }

    /// <summary>The number that tells it from others with the same name, or null when it needs none.</summary>
    public int? NameNumber { get; init; }

    public string Name => CombatantNames.Numbered(BaseName, NameNumber);

    /// <summary>The seat that owns it, or null for the DM.</summary>
    public string? OwnerSeat { get; init; }

    /// <summary>The seat whose own character this is, whoever owns it now, or null for a monster.</summary>
    public string? CharacterOf { get; init; }

    public int Bonus { get; init; }

    public int? Number { get; init; }

    /// <summary>Has been given a number at some point, even if the DM has since cleared it.</summary>
    public bool HadNumber { get; init; }

    public bool SetByDm { get; init; }

    public bool Hidden { get; init; }

    public bool Defeated { get; init; }

    public bool Deferring { get; init; }

    /// <summary>True from the moment its turn begins until the round ends.</summary>
    public bool HasGone { get; init; }

    /// <summary>Has already gone in the next round, which a hidden enemy opened too soon.</summary>
    public bool GoneEarly { get; init; }

    /// <summary>Added during the current round and yet to act, so its first place decides whether it has gone.</summary>
    public bool JustAdded { get; init; }

    /// <summary>Rises with each combatant added; it orders those without a number.</summary>
    public int AddedAs { get; init; }
}
