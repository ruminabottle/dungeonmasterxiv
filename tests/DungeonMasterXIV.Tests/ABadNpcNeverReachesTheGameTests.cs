using System;
using System.Linq;
using System.Text;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>Whatever a scene arrives with, only NPCs a DM could have placed come out of decoding it.</summary>
public sealed class ABadNpcNeverReachesTheGameTests
{
    private static readonly SceneNpc Beak = new(
        Guid.NewGuid(),
        "Old Grey",
        new MonsterLook(431, 282, 156, 0.8f),
        new Place(73, 134, 0, null, null),
        12.5f,
        -3f,
        80.25f,
        1.5f,
        2f,
        Hidden: false);

    [Fact]
    public void BadEntriesAreDroppedAndTheRestKept()
    {
        var good = Json(Beak);
        var seen = Decoded(
            "null",
            "{}",
            With("\"ModelId\":156", "\"ModelId\":0"),
            With("\"X\":12.5", "\"X\":1e999"),
            With("\"Z\":80.25", "\"Z\":-900000"),
            With("\"Size\":2", "\"Size\":1000"),
            With("\"Zone\":134", "\"Zone\":0"),
            With("\"Hidden\":false", "\"Hidden\":true"),
            good,
            good);
        Assert.Equal(Beak, Assert.Single(seen));

        var unnamed = Decoded(With("\"Old Grey\"", "\"Old\\u202EGrey\""));
        Assert.DoesNotContain('\u202E', Assert.Single(unnamed).Name);

        var crowd = Enumerable.Range(0, 50).Select(_ => Json(Beak with { Id = Guid.NewGuid() }));
        Assert.Equal(SceneView.MaxNpcs, Decoded(crowd.ToArray()).Length);

        string With(string part, string bad)
        {
            Assert.Contains(part, good, StringComparison.Ordinal);
            return good.Replace(part, bad, StringComparison.Ordinal);
        }
    }

    private static string Json(SceneNpc npc) => System.Text.Json.JsonSerializer.Serialize(npc);

    private static SceneNpc[] Decoded(params string[] npcs)
    {
        var sent = Encoding.UTF8.GetBytes($"{{\"Scene\":{{\"Npcs\":[{string.Join(',', npcs)}]}}}}");
        Assert.True(SessionContentCodec.TryDecode(sent, out var content));
        return content!.Scene!.Npcs.ToArray();
    }
}
