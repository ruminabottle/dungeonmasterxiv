using System;
using System.Linq;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>Nothing at all goes out while an NPC is hidden, and revealing it sends players all of it.</summary>
public sealed class AHiddenNpcSendsPlayersNothingTests
{
    [Fact]
    public void OnlyRevealingItSendsAnything()
    {
        var host = BaseChatFixture.Hosting(out var transport);
        using var player = new SessionKeyExchange();
        var code = PeerCodes.Of(BaseChatFixture.Listener);
        host.ReceiveJoinRequest(code, player.PublicKey, BaseChatFixture.Now, supportsNpcs: true);
        host.Admit(code);
        Assert.Equal(SceneView.None, LastView());
        var sent = transport.Sent.Count;

        var beak = Placed("Old Grey");
        var removed = Placed("Never Seen");
        Assert.True(host.Scene.Change(beak.Id, npc => npc with { X = 40f, Size = 2f }));
        Assert.True(host.Scene.Remove(removed.Id));
        host.Tick(TimeSpan.FromSeconds(1), BaseChatFixture.Now);
        Assert.Equal(sent, transport.Sent.Count);

        Assert.True(host.Scene.Change(beak.Id, npc => npc with { Hidden = false }));
        Assert.Equal(sent + 1, transport.Sent.Count);
        var first = Assert.Single(LastView().Npcs);
        Assert.Equal(beak with { Id = first.Id, X = 40f, Size = 2f, Hidden = false }, first);

        // Under a new id, or players could tell that it is the one they saw before.
        Hide(true);
        Assert.Empty(LastView().Npcs);
        Hide(false);
        Assert.NotEqual(first.Id, Assert.Single(LastView().Npcs).Id);

        void Hide(bool hidden)
        {
            Assert.True(host.Scene.Change(beak.Id, npc => npc with { Hidden = hidden }));
            host.Tick(TimeSpan.FromSeconds(1), BaseChatFixture.Now);
        }

        SceneNpc Placed(string name) => host.Scene.Add(new SceneNpc(
            Guid.Empty,
            name,
            new MonsterLook(431, 282, 156, 0.8f),
            new Place(73, 134, 0, null, null),
            12.5f,
            -3f,
            80.25f,
            1.5f,
            1f,
            Hidden: true))!;

        SceneView LastView() =>
            BaseChatFixture.ContentFor(player, host, transport).Last(content => content.Scene is not null).Scene!;
    }
}
