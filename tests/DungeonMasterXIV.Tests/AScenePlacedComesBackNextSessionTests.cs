using System;
using System.Text.Json;
using DungeonMasterXIV.Scenes;
using Xunit;

namespace DungeonMasterXIV.Tests;

/// <summary>A scene is saved whole, and one that could never have been placed is refused before it reaches the game.</summary>
public sealed class AScenePlacedComesBackNextSessionTests
{
    private static readonly SceneNpc Beak = new(
        Guid.Empty,
        "Old Grey",
        new MonsterLook(431, 282, 156, 0.8f),
        new Place(73, 134, 0, null, null),
        12.5f,
        -3f,
        80.25f,
        1.5f,
        2f,
        Hidden: true);

    [Fact]
    public void ASavedSceneIsTheSameWhenItComesBack()
    {
        var scene = new Scene();
        Assert.NotNull(scene.Add(Beak));
        Assert.NotNull(scene.Add(Beak with { Name = string.Empty, Place = Beak.Place with { Ward = 4, House = 99 } }));

        Assert.True(SceneFile.TryLoad(JsonDocument.Parse(SceneFile.Save(scene).GetRawText()).RootElement, out var back));
        Assert.Equal(scene.Npcs, back!.Npcs);
    }

    [Fact]
    public void WhatCouldNotHaveBeenPlacedIsRefused()
    {
        var scene = new Scene();
        Assert.Null(scene.Add(Beak with { X = float.NaN }));
        Assert.Null(scene.Add(Beak with { Size = 40f }));
        Assert.Null(scene.Add(Beak with { Look = Beak.Look with { ModelId = 0 } }));

        for (var i = 0; i < Scene.MaxNpcs; i++)
        {
            Assert.NotNull(scene.Add(Beak));
        }

        Assert.Null(scene.Add(Beak));

        var saved = SceneFile.Save(scene).GetRawText();
        Assert.False(Loads(saved.Replace("\"Size\":2", "\"Size\":1000", StringComparison.Ordinal)));
        Assert.False(Loads(saved.Replace("\"Version\":1", "\"Version\":2", StringComparison.Ordinal)));
        Assert.False(Loads(saved.Replace("\"Size\":2", "\"Size\":2,\"Pose\":1", StringComparison.Ordinal)));
        Assert.True(Loads(saved));

        static bool Loads(string json) => SceneFile.TryLoad(JsonDocument.Parse(json).RootElement, out _);
    }

    [Fact]
    public void AnNpcCanCarryTheNamesTheGameUses()
    {
        Assert.Equal("アンテロープ・ドゥ", Scene.CleanName("アンテロープ・ドゥ"));
        Assert.Equal(new string('a', 32), Scene.NameFrom(new string('a', 40)));
        Assert.Null(Scene.CleanName("Dungeon Master"));
        Assert.Null(Scene.CleanName("Old\u202eGrey"));
    }
}
