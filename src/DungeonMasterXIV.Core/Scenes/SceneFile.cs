using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DungeonMasterXIV.Scenes;

/// <summary>Converts a scene to and from the JSON kept in its campaign, refusing any that could not have been saved.</summary>
public static class SceneFile
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,

        // Something a newer version added is refused with the rest, and so kept, rather than dropped at the next save.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static JsonElement Save(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        return JsonSerializer.SerializeToElement(new SavedScene(CurrentVersion, scene.Npcs), Options);
    }

    /// <summary>Rebuilds a saved scene, or returns false if any part of it is wrong or from a newer version.</summary>
    public static bool TryLoad(JsonElement saved, out Scene? scene)
    {
        scene = null;

        try
        {
            scene = saved.Deserialize<SavedScene>(Options) is { Version: CurrentVersion } read
                ? Scene.From(read.Npcs)
                : null;
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException)
        {
            return false;
        }

        return scene is not null;
    }

    /// <summary>The saved form, with a version so that a later release can change it.</summary>
    private sealed record SavedScene(int Version, IReadOnlyList<SceneNpc> Npcs);
}
