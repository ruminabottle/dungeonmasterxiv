namespace DungeonMasterXIV.Scenes;

/// <summary>One copy of one zone. Two characters can see each other only when every part is the same.</summary>
/// <remarks>Ward is null outside a housing ward. House is null outdoors, and otherwise names the exact house,
/// apartment or room.</remarks>
public sealed record Place(uint World, uint Zone, uint Instance, int? Ward, ulong? House)
{
    internal bool IsSound => World != 0 && Zone != 0 && Ward is null or (>= 0 and < 100) && House is not 0;
}
