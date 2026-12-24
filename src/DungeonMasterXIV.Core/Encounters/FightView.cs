using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>What players are told about a fight: that there is none, or how far it has got.</summary>
public enum FightViewPhase
{
    None,
    Setup,
    Running,
}

/// <summary>One combatant as a player sees it.</summary>
public sealed record FightViewRow(
    Guid Id,
    string Name,
    int? Number,
    bool SetByDm,
    bool Defeated,
    bool Deferring,
    bool Yours);

/// <summary>All a player is told about a fight. Two views are equal when a player could not tell them apart.</summary>
public sealed record FightView(
    FightViewPhase Phase,
    int Round,
    Guid? TurnId,
    Guid? ActingId,
    Guid? NextId,
    IReadOnlyList<FightViewRow> Rows)
{
    /// <summary>A full fight, and one just removed that players are still shown as acting.</summary>
    public const int MaxRows = Fight.MaxCombatants + 1;

    /// <summary>What players are told when there is no fight.</summary>
    public static FightView None { get; } = new(FightViewPhase.None, 0, null, null, null, []);

    public bool Equals(FightView? other) =>
        other is not null
        && Phase == other.Phase
        && Round == other.Round
        && TurnId == other.TurnId
        && ActingId == other.ActingId
        && NextId == other.NextId
        && Rows.SequenceEqual(other.Rows);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Phase);
        hash.Add(Round);
        hash.Add(TurnId);
        hash.Add(ActingId);
        hash.Add(NextId);
        foreach (var row in Rows)
        {
            hash.Add(row);
        }

        return hash.ToHashCode();
    }
}
