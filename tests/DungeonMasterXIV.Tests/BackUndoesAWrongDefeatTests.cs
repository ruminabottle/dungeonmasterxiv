using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>Back after a wrong defeat gives the turn back, and nobody loses a turn or gets two.</summary>
public sealed class BackUndoesAWrongDefeatTests
{
    [Fact]
    public void BackAfterAWrongDefeatCostsNobodyATurn()
    {
        var fight = new Fight();
        fight.AddPlayer("seat-mara", "Mara");
        fight.AddPlayer("seat-eli", "Eli");
        fight.AddMonsters("Goblin", count: 1, bonus: 2, hidden: false);
        fight.RecordRoll(IdOf(fight, "Mara"), 21);
        fight.RecordRoll(IdOf(fight, "Goblin"), 15);
        fight.RecordRoll(IdOf(fight, "Eli"), 14);
        Assert.True(fight.Start());
        fight.Next();
        var goblin = IdOf(fight, "Goblin");
        var goblinsTurn = fight.TurnId;

        Assert.True(fight.SetDefeated(goblin, true));
        Assert.Equal("Eli", Acting(fight));

        // Edits made before the mistake is noticed must not change who has gone.
        fight.SetNumber(IdOf(fight, "Mara"), 10);
        fight.AddMonsters("Wolf", count: 1, bonus: 0, hidden: false);
        fight.SetNumber(IdOf(fight, "Wolf"), 18);

        Assert.True(fight.Back());
        Assert.Equal(goblinsTurn, fight.TurnId);
        Assert.DoesNotContain(fight.Combatants, combatant => combatant.Defeated);

        Assert.Equal(
            [(1, "Goblin"), (1, "Wolf"), (1, "Eli"), (2, "Wolf"), (2, "Goblin"), (2, "Eli"), (2, "Mara")],
            Turns(fight, 7));

        // A defeat already undone by hand is not the click that Back undoes.
        Assert.Equal("Wolf", Acting(fight));
        var wolf = IdOf(fight, "Wolf");
        fight.SetDefeated(wolf, true);
        fight.SetDefeated(wolf, false);
        fight.SetDefeated(wolf, true);
        Assert.True(fight.Back());
        Assert.Equal((2, "Mara"), (fight.Round, Acting(fight)));

        // Wolf comes back after their place has passed and waits. Eli's defeat is undone in time.
        fight.Next();
        fight.SetDefeated(wolf, false);
        fight.SetDefeated(IdOf(fight, "Eli"), true);
        fight.SetDefeated(IdOf(fight, "Eli"), false);
        Assert.Equal([(3, "Goblin"), (3, "Eli"), (3, "Mara"), (4, "Wolf")], Turns(fight, 4));
    }

    private static List<(int Round, string Acting)> Turns(Fight fight, int count)
    {
        List<(int Round, string Acting)> turns = [];
        for (var turn = 0; turn < count; turn++)
        {
            turns.Add((fight.Round, Acting(fight)));
            fight.Next();
        }

        return turns;
    }

    private static Guid IdOf(Fight fight, string name) =>
        fight.Combatants.Single(combatant => combatant.Name == name).Id;

    private static string Acting(Fight fight) =>
        fight.Combatants.Single(combatant => combatant.Id == fight.ActingId).Name;
}
