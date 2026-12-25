using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Scenes;

/// <summary>All a player is told about the DM's NPCs. One that is hidden is not in it at all.</summary>
public sealed record SceneView(IReadOnlyList<SceneNpc> Npcs)
{
    /// <summary>A full scene, and one body just removed that players are still shown.</summary>
    public const int MaxNpcs = Scene.MaxNpcs + 1;

    /// <summary>What players are told when there is nothing to see.</summary>
    public static SceneView None { get; } = new([]);

    /// <summary>The NPCs players may see, each under the id kept for it in <paramref name="shownAs"/>.</summary>
    /// <remarks>An NPC gets a new id each time it comes into sight, so that nobody can tell it is one they saw before
    /// it was hidden. In order of those random ids, so that its position does not tell either.</remarks>
    internal static SceneView For(IReadOnlyList<SceneNpc> visible, Dictionary<Guid, Guid> shownAs)
    {
        foreach (var gone in shownAs.Keys.Except(visible.Select(npc => npc.Id)).ToList())
        {
            shownAs.Remove(gone);
        }

        foreach (var npc in visible)
        {
            shownAs.TryAdd(npc.Id, Guid.NewGuid());
        }

        return new SceneView(visible.Select(npc => npc with { Id = shownAs[npc.Id] }).OrderBy(npc => npc.Id).ToList());
    }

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
