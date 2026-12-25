using System;
using System.Numerics;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Services;

/// <summary>Reads from the game where this player is, what they are targeting, and whether NPCs may be out.</summary>
public sealed class GamePlace
{
    public GamePlace(
        IObjectTable objects, ITargetManager targets, IClientState client, ICondition condition, IDataManager data, IPluginLog log)
    {
    }

    /// <summary>Why no NPC may be out now, as the end of "NPCs can't be placed …", or null when they may.</summary>
    public string? Blocked => throw new NotImplementedException();

    /// <summary>The exact copy of the zone this player is in, or null when any part of it cannot be read.</summary>
    public Place? Current => throw new NotImplementedException();

    /// <summary>Where this player stands and faces, or null when they are not in the world.</summary>
    public (Vector3 Position, float Facing)? Standing => throw new NotImplementedException();

    /// <summary>A zone's name in the game's language.</summary>
    public string ZoneName(uint zone) => throw new NotImplementedException();

    /// <summary>The monster this player is targeting, or null with the reason to show them.</summary>
    public (uint BaseId, uint NameId)? TargetedMonster(out string? refusal) => throw new NotImplementedException();
}
