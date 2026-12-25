using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Services;

/// <summary>A monster the DM can pick: its name in the game's language and how it looks.</summary>
public sealed record MonsterEntry(string Name, MonsterLook Look);

/// <summary>The monsters a DM can pick from, by name.</summary>
public sealed class MonsterCatalog
{
    public MonsterCatalog(IDataManager data, string listPath, IReadOnlyList<KnownMonster> known, IPluginLog log)
    {
    }

    /// <summary>False until the list has been read, which happens in the background.</summary>
    public bool IsReady => throw new NotImplementedException();

    /// <summary>Every match, best first; the whole list in name order when nothing is typed.</summary>
    public IReadOnlyList<MonsterEntry> Search(string typed) => throw new NotImplementedException();

    /// <summary>The entry for a monster by the game's ids, or null when this game has no such monster to draw.</summary>
    public MonsterEntry? Find(uint baseId, uint nameId) => throw new NotImplementedException();

    /// <summary>Adds a monster the DM has just used by targeting it.</summary>
    public void Add(MonsterEntry entry) => throw new NotImplementedException();
}
