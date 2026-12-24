using System;
using System.Linq;
using DungeonMasterXIV.Encounters;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>A deferred combatant comes back in where they asked, and nobody is skipped or goes twice.</summary>
public sealed class ADeferredTurnComesBackInPlaceTests
{
    [Fact]
    public void DeferringAndCorrectingANumberCostNobodyATurn()
    {
        var fight = new Fight();
        fight.AddPlayer("seat-mara", "Mara");
        fight.AddPlayer("seat-eli", "Eli");
        fight.AddMonsters("Goblin", count: 1, bonus: 2, hidden: false);
        var mara = IdOf(fight, "Mara");
        var goblin = IdOf(fight, "Goblin");
        var eli = IdOf(fight, "Eli");
        fight.RecordRoll(eli, 14);
        fight.RecordRoll(mara, 21);
        fight.RecordRoll(goblin, 15);
        Assert.True(fight.Start());
        Assert.Equal(mara, fight.ActingId);

        Assert.True(fight.Defer(mara, fight.TurnId));
        Assert.Equal(goblin, fight.ActingId);
        Assert.True(fight.TakeTurnNext(mara));

        var goblinsTurn = fight.TurnId;
        Assert.True(fight.EndTurn(goblin, goblinsTurn));
        Assert.False(fight.EndTurn(goblin, goblinsTurn));
        Assert.Equal(mara, fight.ActingId);

        Assert.True(fight.EndTurn(mara, fight.TurnId));
        Assert.Equal(eli, fight.ActingId);
        Assert.Equal(1, fight.Round);

        Assert.True(fight.EndTurn(eli, fight.TurnId));
        Assert.Equal(2, fight.Round);
        Assert.Equal(goblin, fight.ActingId);
        Assert.Equal([goblin, mara, eli], fight.Combatants.Select(combatant => combatant.Id));
        Assert.Equal(21, fight.Combatants.Single(combatant => combatant.Id == mara).Number);

        Assert.True(fight.SetNumber(goblin, 10));
        Assert.Equal(goblin, fight.ActingId);
        fight.Next();
        Assert.Equal(mara, fight.ActingId);
        fight.Next();
        Assert.Equal(eli, fight.ActingId);
        Assert.Equal(2, fight.Round);
        fight.Next();
        Assert.Equal(3, fight.Round);
    }

    private static Guid IdOf(Fight fight, string name) =>
        fight.Combatants.Single(combatant => combatant.Name == name).Id;
}
