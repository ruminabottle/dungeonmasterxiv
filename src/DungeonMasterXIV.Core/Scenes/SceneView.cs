using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Scenes;

/// <summary>All a player is told about the DM's NPCs. One that is hidden is not in it at all.</summary>
public sealed record SceneView(IReadOnlyList<SceneNpc> Npcs)
{
    /// <summary>What players are told when there is nothing to see.</summary>
    public static SceneView None { get; } = new([]);

    /// <summary>In order of their random ids, so a revealed NPC's position does not tell how long it was hidden.</summary>
    internal static SceneView For(Scene scene) =>
        new(scene.Npcs.Where(npc => !npc.Hidden).OrderBy(npc => npc.Id).ToList());

    public bool Equals(SceneView? other) => other is not null && Npcs.SequenceEqual(other.Npcs);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var npc in Npcs)
        {
            hash.Add(npc);
        }

        return hash.ToHashCode();
    }
}
