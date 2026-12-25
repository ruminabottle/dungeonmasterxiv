using System;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>A combatant's body follows the turn order as players see it, and the DM's fight on the DM's screen.</summary>
public sealed class ABodyNeverGivesAwayAHiddenEnemyTests
{
    [Fact]
    public void PlayersSeeABodyChangeOnlyWithTheTurnOrder()
    {
        using var table = new Table();
        var (first, second) = table.LurkerActsAfterBeak1();
        var sent = table.Scenes;

        // Players still see Beak 1's turn, so nothing may happen to its body.
        table.Host.Fight.SetHidden(first, true);
        table.Host.Scene.Change(table.Body(first)!.Id, npc => npc.At(new(77, 0, 0)));
        table.Host.Fight.SetDefeated(first, true);
        table.Settle();
        Assert.True(table.Body(first)!.Down);
        table.Host.Scene.Remove(table.Body(first)!.Id);
        table.Settle();
        table.Host.Fight.Remove(first);
        table.Settle();
        Assert.Equal(sent, table.Scenes);

        table.Host.Fight.Next();
        table.Settle();
        Assert.Equal(["Beak 2"], table.Seen());

        table.Host.Fight.SetHidden(second, true);
        table.Host.Fight.End();
        table.Settle();
        Assert.Empty(table.Seen());

        // Its number would say that there are more.
        Assert.True(Assert.Single(table.Host.Scene.Npcs) is { Combatant: null, Hidden: true, Name: "Beak" });
    }

    [Fact]
    public void ARemovedBodyIsNotShownOnceItsCombatantIsRevealed()
    {
        using var table = new Table();
        var (first, _) = table.LurkerActsAfterBeak1();
        table.Host.Fight.SetHidden(first, true);
        table.Host.Scene.Remove(table.Body(first)!.Id);
        table.Settle();
        Assert.Equal(["Beak 1", "Beak 2"], table.Seen());

        table.Host.Fight.SetHidden(first, false);
        table.Settle();

        Assert.Equal(["Beak 2"], table.Seen());
    }

    [Fact]
    public void PlayersSeeAFullSceneAndTheBodyJustRemoved()
    {
        using var table = new Table();
        var (first, _) = table.LurkerActsAfterBeak1();
        while (table.Host.Scene.Add(Beak) is not null)
        {
        }

        table.Host.Fight.SetDefeated(first, true);
        table.Host.Scene.Remove(table.Body(first)!.Id);
        Assert.NotNull(table.Host.Scene.Add(Beak));
        table.Settle();

        Assert.Equal(9, table.Seen().Length);
    }

    [Fact]
    public void ABodyReturnsToItsCombatantWhenTheDmGoesBack()
    {
        using var table = new Table();
        table.LurkerActsAfterBeak1();
        table.Host.Fight.Next();
        var second = table.Id("Beak 2");
        table.Host.Fight.Remove(second);
        Assert.Null(table.Body(second));

        table.Host.Fight.Back();

        Assert.NotNull(table.Body(second));
    }

    [Fact]
    public void JoiningSendsTheSameWhetherOrNotAHiddenMonsterHasABody()
    {
        Assert.Equal(1, Received(hiddenBody: false));
        Assert.Equal(1, Received(hiddenBody: true));

        static int Received(bool hiddenBody)
        {
            using var table = new Table(join: false);
            table.Host.Scene.Add(Beak);
            table.Host.Fight.New();
            if (hiddenBody)
            {
                table.Host.Scene.AddToFight([Beak with { Hidden = true }], 0);
            }

            table.Settle();
            table.Join();
            table.Settle();
            return table.Scenes;
        }
    }

    [Fact]
    public void AFightThatCannotBeReadKeepsItsBodies()
    {
        var scene = new Scene();
        scene.Add(Beak with { Name = "Beak 1", Combatant = Guid.NewGuid() });
        scene.Add(Beak with { Name = "Beak 2", Combatant = Guid.NewGuid(), Down = true });

        using var table = new Table();
        table.Host.Scene.Restore(scene, fightUnread: true);
        table.Settle();

        Assert.Equal(2, table.Host.Scene.Npcs.Count(npc => npc.Combatant is not null));
        Assert.Equal(["Beak 1"], table.Seen());
    }

    private sealed class Table : IDisposable
    {
        private readonly SessionKeyExchange _player = new();
        private readonly BaseChatFixture.CapturingTransport _transport;

        public Table(bool join = true)
        {
            Host = BaseChatFixture.Hosting(out _transport);
            if (join)
            {
                Join();
            }
        }

        public SessionCoordinator Host { get; }

        public int Scenes =>
            BaseChatFixture.ContentFor(_player, Host, _transport).Count(content => content.Scene is not null);

        public void Join()
        {
            var code = PeerCodes.Of(BaseChatFixture.Listener);
            Host.ReceiveJoinRequest(code, _player.PublicKey, BaseChatFixture.Now, supportsFights: true, supportsNpcs: true);
            Host.Admit(code);
        }

        public (Guid First, Guid Second) LurkerActsAfterBeak1()
        {
            Assert.True(Host.Scene.AddToFight([Beak, Beak], bonus: 2));
            Assert.True(Host.Fight.AddMonsters("Lurker", 1, 0, hidden: true));
            var (first, second) = (Id("Beak 1"), Id("Beak 2"));
            Host.Fight.SetNumber(first, 30);
            Host.Fight.SetNumber(Id("Lurker"), 20);
            Host.Fight.SetNumber(second, 10);
            Host.Fight.SetNumber(Host.Fight.Current!.Combatants.Single(c => c.CharacterOf is not null).Id, 5);
            Host.Fight.Start();
            Host.Fight.Next();
            Assert.Equal(Id("Lurker"), Host.Fight.Current.ActingId);
            Settle();
            Assert.Equal(["Beak 1", "Beak 2"], Seen());
            return (first, second);
        }

        public Guid Id(string name) => Host.Fight.Current!.Combatants.Single(c => c.Name == name).Id;

        public SceneNpc? Body(Guid combatant) => Host.Scene.Npcs.SingleOrDefault(npc => npc.Combatant == combatant);

        public void Settle() => Host.Tick(TimeSpan.FromSeconds(1), BaseChatFixture.Now);

        public string[] Seen() =>
        [
            .. BaseChatFixture.ContentFor(_player, Host, _transport)
                .Last(content => content.Scene is not null).Scene!.Npcs.Select(npc => npc.Name).Order(),
        ];

        public void Dispose() => _player.Dispose();
    }

    private static SceneNpc Beak => new(
        Guid.Empty, "Beak", new MonsterLook(431, 282, 156, 0.8f), new Place(73, 134, 0, null, null), 1f, 2f, 3f, 0f, 1f, false);
}
