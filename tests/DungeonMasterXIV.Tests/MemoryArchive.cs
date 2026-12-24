using System.Collections.Generic;
using DungeonMasterXIV.Campaigns;

namespace DungeonMasterXIV.Tests;

/// <summary>Keeps campaign files in memory.</summary>
internal sealed class MemoryArchive : ICampaignArchive
{
    private readonly Dictionary<string, string> _files = new();

    public IReadOnlyList<string> CampaignFiles() => new List<string>(_files.Keys);

    public string? ReadCampaign(string name) => _files.TryGetValue(name, out var contents) ? contents : null;

    public void WriteCampaign(string name, string contents) => _files[name] = contents;

    public bool Delete(string name) => _files.Remove(name);

    public string? ReadLegacy() => null;

    public IReadOnlyList<string> OtherOwnedFiles() => new List<string>();
}

/// <summary>Discards everything the campaign store logs.</summary>
internal sealed class SilentStoreLog : ICampaignStoreLog
{
    public void Information(string message)
    {
    }

    public void Warning(string message)
    {
    }
}
