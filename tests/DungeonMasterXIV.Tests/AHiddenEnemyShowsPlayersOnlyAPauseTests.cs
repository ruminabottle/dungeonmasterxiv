using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DungeonMasterXIV.Encounters;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>Players see the same views in the same order whether or not a hidden enemy is in the fight.</summary>
public sealed class AHiddenEnemyShowsPlayersOnlyAPauseTests
{
    [Fact]
    public void AFightLooksTheSameWithAndWithoutAHiddenEnemy()
    {
        AssertOnlyAPause(assassinNumber: 25, EliIsDefeatedBeforeTheViewMovesOn);
        AssertOnlyAPause(assassinNumber: 5, EliDefersAsTheLastToAct);
    }

    [Fact]
    public void NobodyShownAsNextIsSkippedWhenAHiddenEnemyOpensTheRound()
    {
        var table = SetUp(assassinNumber: 25);
        table.AssassinActs();
        table.Do(fight => fight.Defer(table.IdOf("Mara"), fight.TurnId));
        table.Do(fight => fight.SetDefeated(table.IdOf("Mara"), true));
        table.Do(fight => fight.Next());
        Assert.Equal("Goblin", table.Next);

        // The Assassin opens round 2 while players still see Eli's turn.
        table.Do(fight => fight.Next());
        table.Do(fight => fight.AddMonsters("Wolf", count: 1, bonus: 0, hidden: false));
        Assert.Equal(("Eli", "Goblin"), (table.Acting, table.Next));
        table.Do(fight => fight.SetDefeated(table.IdOf("Mara"), false));
        Assert.Equal(("Eli", "Goblin"), (table.Acting, table.Next));
        table.Do(fight => fight.TakeTurnNext(table.IdOf("Mara")));
        Assert.Equal(("Eli", "Mara"), (table.Acting, table.Next));

        List<string?> acted = [];
        for (var turn = 0; turn < 4; turn++)
        {
            var next = table.Next;
            table.Do(fight => fight.Next());
            Assert.Equal(next, table.Acting);
            acted.Add(table.Acting);
        }

        Assert.Equal(["Mara", "Goblin", "Eli", "Wolf"], acted);

        // Back undoes the round the Assassin opened, so whoever was added since still has a turn in this one.
        table.Do(fight => fight.Next());
        table.Do(fight => fight.AddMonsters("Bat", count: 1, bonus: 0, hidden: false));
        Assert.Equal(("Wolf", "Goblin"), (table.Acting, table.Next));
        table.Do(fight => fight.Back());
        Assert.Equal(("Wolf", "Bat"), (table.Acting, table.Next));
        table.Do(fight => fight.Next());
        Assert.Equal("Bat", table.Acting);
        Assert.DoesNotContain(table.Views, view => view.Contains("Assassin", StringComparison.Ordinal));
    }

    private static void EliIsDefeatedBeforeTheViewMovesOn(Table table)
    {
        table.AssassinActs();
        table.Do(fight => fight.Next());
        table.Do(fight => fight.Next());

        // Without the Assassin, the defeat itself is what ends Eli's turn.
        if (table.HasAssassin)
        {
            table.Do(fight => fight.Next());
        }

        table.Do(fight => fight.SetDefeated(table.IdOf("Eli"), true));
        table.AssassinActs();
        table.Do(fight => fight.Next());
    }

    private static void EliDefersAsTheLastToAct(Table table)
    {
        table.Do(fight => fight.Next());
        table.Do(fight => fight.Next());
        table.Do(fight => fight.Defer(table.IdOf("Eli"), fight.TurnId));
        table.AssassinActs();
        table.Do(fight => fight.Next());
    }

    private static void AssertOnlyAPause(int assassinNumber, Action<Table> play)
    {
        var without = Play(null, play);
        var with = Play(assassinNumber, play);

        Assert.Equal(without, with);
        Assert.DoesNotContain(with, view => view.Contains("Assassin", StringComparison.Ordinal));
    }

    private static List<string> Play(int? assassinNumber, Action<Table> play)
    {
        var table = SetUp(assassinNumber);
        play(table);
        return table.Views;
    }

    private static Table SetUp(int? assassinNumber)
    {
        var table = new Table(assassinNumber is not null);
        table.Do(fight => fight.AddPlayer("seat-mara", "Mara"));
        table.Do(fight => fight.AddPlayer("seat-eli", "Eli"));
        if (assassinNumber is { } number)
        {
            table.Do(fight => fight.AddMonsters("Assassin", count: 1, bonus: 7, hidden: true));
            table.Do(fight => fight.RecordRoll(table.IdOf("Assassin"), number));
        }

        table.Do(fight => fight.AddMonsters("Goblin", count: 1, bonus: 2, hidden: false));
        table.Do(fight => fight.RecordRoll(table.IdOf("Mara"), 21));
        table.Do(fight => fight.RecordRoll(table.IdOf("Goblin"), 15));
        table.Do(fight => fight.RecordRoll(table.IdOf("Eli"), 14));
        table.Do(fight => fight.Start());
        return table;
    }

    private sealed class Table(bool hasAssassin)
    {
        private readonly Fight _fight = new();

        private readonly List<Guid> _turns = [];

        private FightView _last = PlayerFightView.For(null, "seat-eli");

        public bool HasAssassin => hasAssassin;

        /// <summary>Each distinct view as sent, with names for ids and turns counted from one.</summary>
        public List<string> Views { get; } = [];

        public string? Acting => NameOf(_last.ActingId);

        public string? Next => NameOf(_last.NextId);

        public Guid IdOf(string name) => _fight.Combatants.Single(combatant => combatant.Name == name).Id;

        public void Do(Func<Fight, bool> change)
        {
            Assert.True(change(_fight));
            var view = PlayerFightView.For(_fight, "seat-eli");
            var isOpening = view is { Phase: FightViewPhase.Running, ActingId: null };
            if (view == _last || isOpening)
            {
                return;
            }

            _last = view;
            Views.Add(Encode(view));
        }

        public void AssassinActs()
        {
            if (hasAssassin)
            {
                Assert.Equal(IdOf("Assassin"), _fight.ActingId);
                Do(fight => fight.Next());
            }
        }

        private string? NameOf(Guid? id) => _last.Rows.SingleOrDefault(row => row.Id == id)?.Name;

        private string Encode(FightView view)
        {
            var text = JsonSerializer.Serialize(view);
            foreach (var combatant in _fight.Combatants)
            {
                text = text.Replace(combatant.Id.ToString(), combatant.Name, StringComparison.Ordinal);
            }

            if (view.TurnId is not { } turn)
            {
                return text;
            }

            if (!_turns.Contains(turn))
            {
                _turns.Add(turn);
            }

            return text.Replace(turn.ToString(), $"turn {_turns.IndexOf(turn) + 1}", StringComparison.Ordinal);
        }
    }
}
