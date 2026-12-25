using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Services;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>A searchable list of the game's monsters, and a button that picks the one being targeted.</summary>
internal sealed class MonsterPicker(MonsterCatalog catalog, GamePlace place, ConfigurationStore configuration, UiFonts fonts)
{
    private const int RowsShown = 6;

    private string _typed = string.Empty;

    /// <summary>The matches for what is typed, or null when they have to be looked up again.</summary>
    private IReadOnlyList<MonsterEntry>? _matches;

    private string? _refusal;

    private bool _toTop;

    /// <summary>The monster picked, which stays picked so that several can be placed.</summary>
    public MonsterEntry? Picked { get; private set; }

    public void Reset()
    {
        _typed = string.Empty;
        _matches = null;
        _refusal = null;
        Picked = null;
    }

    public void Draw()
    {
        FieldLabel.Draw(fonts, "Find a monster");
        if (ImGui.InputTextWithHint("##find-monster", "Type part of its name", ref _typed, DisplayName.MaxUtf8Bytes))
        {
            _matches = null;
            _refusal = null;
            _toTop = true;
        }

        DrawMatches();

        if (ActionRow.Secondary("Use my target"))
        {
            UseTarget();
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var width = ImGui.GetContentRegionAvail().X;
        if (Picked is { } picked)
        {
            FittedText.Draw(new NamedLine("Picked: ", picked.Name, string.Empty), width, Palette.GoldBright);
        }
        else
        {
            FittedText.Draw("Nothing picked yet", width, Palette.TextMuted);
        }

        if (_refusal is { } refusal)
        {
            Banner.Refusal(refusal);
        }
    }

    private void DrawMatches()
    {
        var rowHeight = ImGui.GetTextLineHeightWithSpacing();
        var size = new Vector2(0f, (RowsShown * rowHeight) + (2f * ImGui.GetStyle().WindowPadding.Y));
        using var list = ImRaii.Child("##monsters", size, true);
        if (!list.Success)
        {
            return;
        }

        if (!catalog.IsReady)
        {
            ImGui.TextColored(Palette.TextMuted, "Loading the monster list…");
            return;
        }

        var matches = _matches ??= catalog.Search(_typed);
        if (matches.Count == 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.TextMuted);
            ImGui.TextWrapped("No monster by that name. If you can see one, target it and press Use my target.");
            ImGui.PopStyleColor();
            return;
        }

        if (_toTop)
        {
            ImGui.SetScrollY(0f);
            _toTop = false;
        }

        // Only the rows in view are drawn, because the whole list has thousands.
        var top = ImGui.GetCursorPosY();
        var first = Math.Clamp((int)(ImGui.GetScrollY() / rowHeight), 0, matches.Count - 1);
        var end = Math.Min(first + (int)(ImGui.GetWindowHeight() / rowHeight) + 2, matches.Count);
        for (var i = first; i < end; i++)
        {
            ImGui.SetCursorPosY(top + (i * rowHeight));
            var match = matches[i];
            if (ImGui.Selectable($"{match.Name}##{i}", match == Picked))
            {
                Picked = match;
                _refusal = null;
            }
        }

        ImGui.SetCursorPosY(top + (matches.Count * rowHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    private void UseTarget()
    {
        if (place.TargetedMonster(out _refusal) is not { } target)
        {
            _refusal ??= "Target a monster first.";
            return;
        }

        if (catalog.Find(target.BaseId, target.NameId) is not { } entry)
        {
            _refusal = "That one can't be used. Try an animal or a monster.";
            return;
        }

        Picked = entry;
        catalog.Add(entry);
        _matches = null;
        if (configuration.Configuration.Settings.Remember(new KnownMonster(target.BaseId, target.NameId)))
        {
            configuration.Save();
        }
    }
}
