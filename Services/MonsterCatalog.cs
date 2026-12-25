using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Scenes;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace DungeonMasterXIV.Services;

/// <summary>A monster the DM can pick: its name in the game's language and how it looks.</summary>
public sealed record MonsterEntry(string Name, MonsterLook Look);

/// <summary>The monsters a DM can pick from, by name.</summary>
/// <remarks>The game does not say which name belongs to which monster, so a list shipped with the plugin does. The
/// names, looks and sizes themselves come from the running game.</remarks>
public sealed partial class MonsterCatalog
{
    // ModelChara.Type: 1 is a human body, and 2 and 3 are bodies the game draws from the model id alone.
    private const byte Demihuman = 2;
    private const byte Monster = 3;

    // The developers' own marks, in Japanese in every language: provisional, unused, to be deleted.
    private static readonly string[] Placeholders = ["仮", "未使用", "削除予定", "●", "【"];

    private static readonly HashSet<string> SmallWords = ["a", "an", "and", "at", "by", "for", "from", "in", "of", "on", "the", "to", "with"];

    private readonly IDataManager _data;
    private readonly Lock _changing = new();

    // Used before the list was ready; null once it is.
    private List<MonsterEntry>? _early = [];

    /// <summary>In name order, and replaced rather than changed, so that a search never sees half a change.</summary>
    private volatile MonsterEntry[]? _entries;

    public MonsterCatalog(IDataManager data, string listPath, IReadOnlyList<KnownMonster> known, IPluginLog log)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(log);

        _data = data;

        // Copied now, because the settings can change it while the list is being read.
        var remembered = known.ToArray();
        Task.Run(() => Load(listPath, remembered, log));
    }

    /// <summary>False until the list has been read, which happens in the background.</summary>
    public bool IsReady => _entries is not null;

    /// <summary>Every match, best first; the whole list in name order when nothing is typed.</summary>
    public IReadOnlyList<MonsterEntry> Search(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);

        var entries = _entries ?? [];
        var wanted = typed.Trim();
        if (wanted.Length == 0)
        {
            return entries;
        }

        var starting = new List<MonsterEntry>();
        var containing = new List<MonsterEntry>();
        foreach (var entry in entries)
        {
            var at = entry.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                (at == 0 ? starting : containing).Add(entry);
            }
        }

        starting.AddRange(containing);
        return starting;
    }

    /// <summary>The entry for a monster by the game's ids, or null when this game has no such monster to draw.</summary>
    /// <remarks>The name is empty when the game has none fit to show.</remarks>
    public MonsterEntry? Find(uint baseId, uint nameId) => Read(new Sheets(_data), baseId, nameId);

    /// <summary>This game's own version of a monster that was saved or sent, or null when it has none: an update can
    /// change or remove one, and what another player sends is never trusted.</summary>
    public MonsterLook? Known(MonsterLook look)
    {
        ArgumentNullException.ThrowIfNull(look);

        return Find(look.BaseId, look.NameId)?.Look is { } own && own.ModelId == look.ModelId ? own : null;
    }

    /// <summary>Adds a monster the DM has just used by targeting it.</summary>
    public void Add(MonsterEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (_changing)
        {
            if (_early is not null)
            {
                _early.Add(entry);
            }
            else
            {
                _entries = InOrder([.. _entries ?? [], entry]);
            }
        }
    }

    private void Load(string listPath, KnownMonster[] known, IPluginLog log)
    {
        List<MonsterEntry> read = [];
        try
        {
            var sheets = new Sheets(_data);
            foreach (var monster in ReadList(listPath).Concat(known))
            {
                if (monster is not null && Read(sheets, monster.BaseId, monster.NameId) is { } entry)
                {
                    read.Add(entry);
                }
            }
        }
        catch (Exception failure)
        {
            read.Clear();
            log.Error(failure, "The list of monsters could not be read. Targeting one still works.");
        }

        lock (_changing)
        {
            read.AddRange(_early ?? []);
            _early = null;
            _entries = InOrder(read);
        }
    }

    private static IEnumerable<KnownMonster> ReadList(string path)
    {
        foreach (var line in File.ReadLines(path))
        {
            var comma = line.IndexOf(',', StringComparison.Ordinal);
            if (comma > 0
                && uint.TryParse(line.AsSpan(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out var baseId)
                && uint.TryParse(line.AsSpan(comma + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var nameId))
            {
                yield return new KnownMonster(baseId, nameId);
            }
        }
    }

    /// <summary>One entry for each name, body and rough size, since the game repeats a monster for every place it fights in.</summary>
    private static MonsterEntry[] InOrder(IEnumerable<MonsterEntry> entries) =>
    [
        .. entries
            .Where(entry => entry.Name.Length > 0)
            .DistinctBy(entry => (entry.Look.ModelId, MathF.Round(entry.Look.Scale, 1), entry.Name.ToUpperInvariant()))
            .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => entry.Look.ModelId)
            .ThenBy(entry => entry.Look.Scale),
    ];

    private static MonsterEntry? Read(Sheets sheets, uint baseId, uint nameId)
    {
        if (baseId == 0
            || !sheets.Bodies.TryGetRow(baseId, out var body)
            || !sheets.Names.TryGetRow(nameId, out var row)
            || !sheets.Models.TryGetRow(body.ModelChara.RowId, out var model)
            || model.RowId == 0
            || model.Type is not (Demihuman or Monster))
        {
            return null;
        }

        var name = Shown(row.Singular.ExtractText(), sheets.English);
        return new MonsterEntry(name, new MonsterLook(baseId, nameId, (int)model.RowId, body.Scale > 0f ? body.Scale : 1f));
    }

    /// <summary>The game's name as the plugin shows it, or empty for a placeholder left in the data.</summary>
    private static string Shown(string raw, bool english)
    {
        // Soft hyphens and the like are invisible and would stop a search from matching.
        var visible = new StringBuilder(raw.Length);
        foreach (var letter in GrammarMark().Replace(raw, string.Empty))
        {
            if (char.GetUnicodeCategory(letter) is not (UnicodeCategory.Format or UnicodeCategory.Control))
            {
                visible.Append(letter);
            }
        }

        var name = visible.ToString().Trim();
        if (!name.Any(char.IsLetter) || Placeholders.Any(mark => name.Contains(mark, StringComparison.Ordinal)))
        {
            return string.Empty;
        }

        // Over a monster's head the English game capitalises each word, though its data does not.
        return english
            ? string.Join(' ', name.Split(' ').Select((word, at) => at > 0 && SmallWords.Contains(word) ? word : Capitalised(word)))
            : Capitalised(name);
    }

    private static string Capitalised(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];

    // German names hold marks such as "[a]" where an ending depends on the sentence.
    [GeneratedRegex(@"\[\w\]")]
    private static partial Regex GrammarMark();

    private sealed class Sheets(IDataManager data)
    {
        public bool English { get; } = data.Language == ClientLanguage.English;

        public ExcelSheet<BNpcBase> Bodies { get; } = data.GetExcelSheet<BNpcBase>();

        public ExcelSheet<BNpcName> Names { get; } = data.GetExcelSheet<BNpcName>();

        public ExcelSheet<ModelChara> Models { get; } = data.GetExcelSheet<ModelChara>();
    }
}
