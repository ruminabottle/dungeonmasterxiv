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
        var host = BaseChatFixture.Hosting(out var transport);
        using var player = new SessionKeyExchange();
        var code = PeerCodes.Of(BaseChatFixture.Listener);
        host.ReceiveJoinRequest(code, player.PublicKey, BaseChatFixture.Now, supportsFights: true, supportsNpcs: true);
        host.Admit(code);

        Assert.True(host.Scene.AddToFight([Beak, Beak], bonus: 2));
        Assert.True(host.Fight.AddMonsters("Lurker", 1, 0, hidden: true));
        Settle();
        Assert.Equal(["Beak 1", "Beak 2"], Bodies());

        var first = Id("Beak 1");
        var second = Id("Beak 2");
        host.Fight.SetNumber(first, 30);
        host.Fight.SetNumber(Id("Lurker"), 20);
        host.Fight.SetNumber(second, 10);
        host.Fight.SetNumber(host.Fight.Current!.Combatants.Single(c => c.CharacterOf is not null).Id, 5);
        host.Fight.Start();
        host.Fight.Next();
        Assert.Equal(Id("Lurker"), host.Fight.Current.ActingId);
        Settle();
        var sent = Scenes();

        // Players still see Beak 1's turn, so nothing may happen to its body.
        host.Fight.SetDefeated(first, true);
        Settle();
        Assert.True(Body(first)!.Down);
        host.Fight.Remove(first);
        Settle();
        Assert.Equal(sent, Scenes());

        host.Fight.Next();
        Settle();
        Assert.Equal(["Beak 2"], Bodies());
        Assert.Null(Body(first));

        host.Fight.SetHidden(second, true);
        host.Fight.End();
        Settle();
        Assert.Empty(Bodies());
        Assert.True(Assert.Single(host.Scene.Npcs) is { Combatant: null, Hidden: true });

        Guid Id(string name) => host.Fight.Current!.Combatants.Single(c => c.Name == name).Id;
        SceneNpc? Body(Guid combatant) => host.Scene.Npcs.SingleOrDefault(npc => npc.Combatant == combatant);
        void Settle() => host.Tick(TimeSpan.FromSeconds(1), BaseChatFixture.Now);
        int Scenes() => BaseChatFixture.ContentFor(player, host, transport).Count(content => content.Scene is not null);
        string[] Bodies() =>
        [
            .. BaseChatFixture.ContentFor(player, host, transport)
                .Last(content => content.Scene is not null).Scene!.Npcs.Select(npc => npc.Name).Order(),
        ];
    }

    private static SceneNpc Beak => new(
        Guid.Empty, "Beak", new MonsterLook(431, 282, 156, 0.8f), new Place(73, 134, 0, null, null), 1f, 2f, 3f, 0f, 1f, false);
}
