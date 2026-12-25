using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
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
    private const int MostRows = 6;
    private const int FewestRows = 2;

    private string _typed = string.Empty;

    /// <summary>The matches for what is typed, or null when they have to be looked up again.</summary>
    private IReadOnlyList<MonsterEntry>? _matches;

    private string? _refusal;

    private bool _toTop;

    private string _pickedLabel = string.Empty;

    /// <summary>The monster picked, which stays picked so that several can be placed.</summary>
    public MonsterEntry? Picked { get; private set; }

    public void Reset()
    {
        _typed = string.Empty;
        _matches = null;
        _refusal = null;
        _toTop = true;
        Picked = null;
    }

    public void ForgetRefusal() => _refusal = null;

    /// <summary>Draws the picker, whose list gets shorter in a small panel to leave this much room below.</summary>
    public void Draw(float roomBelow)
    {
        FieldLabel.Draw(fonts, "Find a monster");
        if (ImGui.InputTextWithHint("##find-monster", "Type part of its name", ref _typed, DisplayName.MaxUtf8Bytes))
        {
            _matches = null;
            _refusal = null;
            _toTop = true;
        }

        DrawMatches(roomBelow + ImGui.GetFrameHeightWithSpacing());

        if (ActionRow.Secondary("Use my target"))
        {
            UseTarget();
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var width = ImGui.GetContentRegionAvail().X;
        if (Picked is not null)
        {
            FittedText.Draw(new NamedLine("Picked: ", _pickedLabel, string.Empty), width, Palette.GoldBright);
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

    private void DrawMatches(float roomBelow)
    {
        var rowHeight = ImGui.GetTextLineHeightWithSpacing();

        using var padding = ImRaii.PushStyle(
            ImGuiStyleVar.WindowPadding, new Vector2(ImGui.GetStyle().WindowPadding.X, Metrics.Step));
        var edges = 2f * ImGui.GetStyle().WindowPadding.Y;
        var room = ImGui.GetContentRegionAvail().Y - roomBelow - edges - ImGui.GetStyle().ItemSpacing.Y;
        var rows = Math.Clamp((int)(room / rowHeight), FewestRows, MostRows);
        var size = new Vector2(0f, (rows * rowHeight) + edges);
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
            var label = Label(matches, i);
            var isPicked = match.Name == Picked?.Name && match.Look.ModelId == Picked.Look.ModelId && match.Look.Scale == Picked.Look.Scale;
            if (DrawMatch($"{label}##{i}", isPicked))
            {
                Picked = match;
                _pickedLabel = label;
                _refusal = null;
            }
        }

        ImGui.SetCursorPosY(top + (matches.Count * rowHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    /// <summary>One monster. The one picked is gold with a tick, so that it stands out from the one under the mouse.</summary>
    private bool DrawMatch(string label, bool isPicked)
    {
        if (!isPicked)
        {
            return ImGui.Selectable(label);
        }

        bool pressed;
        using (ImRaii.PushColor(ImGuiCol.Header, Palette.GoldSurface)
            .Push(ImGuiCol.HeaderHovered, Palette.GoldSurfaceHover)
            .Push(ImGuiCol.HeaderActive, Palette.GoldSurfaceActive)
            .Push(ImGuiCol.Text, Palette.GoldBright))
        {
            pressed = ImGui.Selectable(label, true);
        }

        var (top, end) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        using var icon = fonts.Icon.Push();
        var tick = FontAwesomeIcon.Check.ToIconString();
        var size = ImGui.CalcTextSize(tick);
        ImGui.GetWindowDrawList().AddText(
            new Vector2(end.X - size.X - (2f * Metrics.Step), (top.Y + end.Y - size.Y) / 2f),
            ImGui.GetColorU32(Palette.GoldBright),
            tick);
        return pressed;
    }

    /// <summary>The monster's name, numbered when others share it but look different. Those are next to each other.</summary>
    private static string Label(IReadOnlyList<MonsterEntry> matches, int index)
    {
        var name = matches[index].Name;
        var first = index;
        while (first > 0 && Same(first - 1))
        {
            first--;
        }

        return first < index || (index + 1 < matches.Count && Same(index + 1))
            ? $"{name} (look {index - first + 1})"
            : name;

        bool Same(int other) => string.Equals(matches[other].Name, name, StringComparison.OrdinalIgnoreCase);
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
        _pickedLabel = entry.Name.Length > 0 ? entry.Name : "a monster with no name";
        catalog.Add(entry);
        _matches = null;
        if (configuration.Configuration.Settings.Remember(new KnownMonster(target.BaseId, target.NameId)))
        {
            configuration.Save();
        }
    }
}
