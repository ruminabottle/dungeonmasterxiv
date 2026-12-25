using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>An NPC placed ahead of time takes its place in the turn order with the body it already has.</summary>
public sealed class APlacedNpcCanJoinTheFightTests : IDisposable
{
    private readonly SessionKeyExchange _player = new();
    private readonly SessionCoordinator _host;
    private readonly BaseChatFixture.CapturingTransport _transport;

    public APlacedNpcCanJoinTheFightTests()
    {
        _host = BaseChatFixture.Hosting(out _transport);
        var code = PeerCodes.Of(BaseChatFixture.Listener);
        _host.ReceiveJoinRequest(code, _player.PublicKey, BaseChatFixture.Now, supportsFights: true, supportsNpcs: true);
        _host.Admit(code);
    }

    public void Dispose() => _player.Dispose();

    [Fact]
    public void ItKeepsItsBodyAndFollowsItsCombatant()
    {
        var npc = _host.Scene.Add(Beak)!;

        Assert.True(_host.Scene.AddToFight(npc.Id, 3));

        var combatant = Assert.Single(_host.Fight.Current!.Combatants, c => c.CharacterOf is null);
        Assert.Equal(("Beak", 3, false), (combatant.Name, combatant.Bonus, combatant.Hidden));
        Assert.Equal(npc with { Combatant = combatant.Id }, Assert.Single(_host.Scene.Npcs));

        _host.Fight.SetDefeated(combatant.Id, true);
        Assert.True(Assert.Single(_host.Scene.Npcs).Down);
    }

    [Fact]
    public void AHiddenOneStaysHiddenFromPlayers()
    {
        _host.Fight.New();
        var npc = _host.Scene.Add(Beak with { Hidden = true })!;
        Settle();
        var sent = Received().Count(content => content.Scene is not null || content.Fight is not null);

        Assert.True(_host.Scene.AddToFight(npc.Id, 0));
        Settle();

        Assert.True(Assert.Single(_host.Fight.Current!.Combatants, c => c.CharacterOf is null).Hidden);
        Assert.Equal(sent, Received().Count(content => content.Scene is not null || content.Fight is not null));
    }

    [Fact]
    public void PlayersNeverLoseSightOfItWhileAHiddenEnemyActs()
    {
        var npc = _host.Scene.Add(Beak)!;
        _host.Fight.New();
        _host.Fight.AddMonsters("Lurker", 1, 0, hidden: true);
        _host.Fight.SetNumber(_host.Fight.Current!.Combatants.Single(c => c.CharacterOf is not null).Id, 20);
        _host.Fight.SetNumber(_host.Fight.Current.Combatants.Single(c => c.Hidden).Id, 10);
        _host.Fight.Start();
        _host.Fight.Next();
        Settle();
        var before = Received().Count;

        Assert.True(_host.Scene.AddToFight(npc.Id, 0));
        Settle();

        var scenes = Received().Skip(before).Where(content => content.Scene is not null).ToList();
        Assert.NotEmpty(scenes);
        Assert.All(scenes, content => Assert.Single(content.Scene!.Npcs));
    }

    [Fact]
    public void OneThatCannotJoinChangesNothing()
    {
        var npc = _host.Scene.Add(Beak)!;

        Assert.False(_host.Scene.AddToFight(npc.Id, Fight.MaxBonus + 1));
        Assert.False(_host.Scene.AddToFight(Guid.NewGuid(), 0));
        Assert.Null(_host.Fight.Current);

        Assert.True(_host.Scene.AddToFight(npc.Id, 0));
        var combatants = _host.Fight.Current!.Combatants.Count;
        Assert.False(_host.Scene.AddToFight(npc.Id, 0));
        Assert.Equal(combatants, _host.Fight.Current.Combatants.Count);
    }

    private void Settle() => _host.Tick(TimeSpan.FromSeconds(1), BaseChatFixture.Now);

    private List<SessionContent> Received() =>
        BaseChatFixture.ContentFor(_player, _host, _transport);

    private static SceneNpc Beak => new(
        Guid.Empty, "Beak", new MonsterLook(431, 282, 156, 0.8f), new Place(73, 134, 0, null, null), 1f, 2f, 3f, 0f, 1f, false);
}
