namespace DungeonMasterXIV.Scenes;

/// <summary>A monster from the game, by the game's own ids, and the size the game gives it.</summary>
public sealed record MonsterLook(uint BaseId, uint NameId, int ModelId, float Scale)
{
    internal bool IsSound => BaseId != 0 && ModelId > 0 && Scale is > 0f and <= 100f;
}
