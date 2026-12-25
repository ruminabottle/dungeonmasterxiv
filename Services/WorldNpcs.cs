using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Services;

/// <summary>Puts NPCs in the world on this client only, by making it match a wanted list. All unsafe code for them lives here.</summary>
public sealed class WorldNpcs : IDisposable
{
    public WorldNpcs(IFramework framework, IGameGui gui, IPluginLog log)
    {
    }

    /// <summary>What to tell the user when this game version cannot show NPCs, or null while it can.</summary>
    public string? Problem => throw new NotImplementedException();

    /// <summary>Makes the world match. Pass a null place to take every NPC away. Call it every tick, on the framework thread.</summary>
    public void Show(IReadOnlyList<SceneNpc> wanted, Place? here, TimeSpan elapsed) => throw new NotImplementedException();

    /// <summary>Draws the names over the NPCs that are out. Call it while drawing the UI.</summary>
    public void DrawNames() => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
