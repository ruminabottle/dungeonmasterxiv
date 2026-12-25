using System;
using System.Globalization;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Rolls;

namespace DungeonMasterXIV.Net;

/// <summary>Makes an initiative roll, one d20 plus a bonus, and checks one that a player sent.</summary>
public static class InitiativeRoll
{
    public const string Label = "Initiative";

    private const int Sides = 20;

    public static string Expression(int bonus) =>
        bonus == 0 ? "d20" : string.Create(CultureInfo.InvariantCulture, $"d20{bonus:+0;-0}");

    public static SharedRoll Make(IDieRoller dice, int bonus)
    {
        ArgumentNullException.ThrowIfNull(dice);

        return Of(dice.Roll(Sides), bonus);
    }

    /// <summary>Whether a roll with some allowed bonus can come to this total.</summary>
    internal static bool CanTotal(int total) => total is >= 1 - Fight.MaxBonus and <= Sides + Fight.MaxBonus;

    /// <summary>Reads a roll written exactly as <see cref="Make"/> writes it, rebuilt so that no text of the sender's is kept.</summary>
    internal static bool TryRead(SharedRoll? sent, out SharedRoll roll, out int bonus)
    {
        roll = null!;
        bonus = 0;

        if (sent?.Dice is not [{ Sides: Sides, Value: >= 1 and <= Sides, Kept: true } die]
            || sent.Total < die.Value - Fight.MaxBonus
            || sent.Total > die.Value + Fight.MaxBonus
            || sent.Expression != Expression(sent.Total - die.Value))
        {
            return false;
        }

        bonus = sent.Total - die.Value;
        roll = Of(die.Value, bonus);
        return true;
    }

    private static SharedRoll Of(int face, int bonus) =>
        new(Expression(bonus), Label, [new RolledDie(Sides, face)], face + bonus, null);
}
