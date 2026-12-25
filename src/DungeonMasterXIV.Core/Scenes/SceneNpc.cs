using System;
using System.Numerics;
using System.Text.Json.Serialization;

namespace DungeonMasterXIV.Scenes;

/// <summary>One NPC the DM has put in the world. Facing is in radians, as the game has it.</summary>
/// <remarks>Combatant is the one in the fight that this is the body of. Down means that it is defeated, and so out of
/// the world for now.</remarks>
public sealed record SceneNpc(
    Guid Id,
    string Name,
    MonsterLook Look,
    Place Place,
    float X,
    float Y,
    float Z,
    float Facing,
    float Size,
    bool Hidden,
    Guid? Combatant = null,
    bool Down = false)
{
    [JsonIgnore]
    public Vector3 Position => new(X, Y, Z);

    public SceneNpc At(Vector3 position) => this with { X = position.X, Y = position.Y, Z = position.Z };
}
