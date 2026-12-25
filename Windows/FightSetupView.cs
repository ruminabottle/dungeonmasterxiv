using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The DM's form for adding monsters, and the list of players at the table who are not in the fight.</summary>
internal sealed class FightSetupView(HostFight host, UiFonts fonts)
{
    private readonly BonusField _bonus = new();

    private string _name = string.Empty;

    private int _count = 1;

    private bool _hidden;

    private string? _refusal;

    /// <summary>Whether to put the cursor back in the name, ready for the next monster.</summary>
    private bool _toName;

    /// <summary>Empties the form for another fight.</summary>
    public void Reset()
    {
        Clear();
        _hidden = false;
        _refusal = null;
        _toName = false;
    }

    public void ForgetRefusal() => _refusal = null;

    /// <summary>The form: one line of labelled fields, whose last part drops to a second line when the name would get too narrow.</summary>
    public void DrawForm(IReadOnlyFight fight)
    {
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var hiddenWidth = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize("Hidden").X;
        var addWidth = WrappingRow.ButtonWidth("Add");
        float countWidth;
        using (fonts.Meta.Push())
        {
            countWidth = MathF.Max(ImGui.CalcTextSize("How many").X, 12f * Metrics.Step);
        }

        var available = ImGui.GetContentRegionAvail().X;
        var fields = countWidth + BonusField.Width + (2f * gap);
        var nameOnOneLine = available - fields - hiddenWidth - addWidth - (2f * gap);
        var oneLine = nameOnOneLine >= 28f * Metrics.Step;

        // Placed by hand: SameLine would carry an input's text baseline over and push the next label down.
        var next = ImGui.GetCursorScreenPos();
        var edited = false;
        var entered = false;
        var nameWidth = oneLine ? nameOnOneLine : available - fields;
        using (ImRaii.Group())
        {
            FieldLabel.Draw(fonts, "Add a monster");
            ImGui.SetNextItemWidth(nameWidth);
            if (_toName)
            {
                ImGui.SetKeyboardFocusHere();
                _toName = false;
            }

            edited |= ImGui.InputText("##monster-name", ref _name, DisplayName.MaxUtf8Bytes);
            entered |= Entered();
        }

        next.X += nameWidth + gap;
        ImGui.SetCursorScreenPos(next);
        using (ImRaii.Group())
        {
            FieldLabel.Draw(fonts, "How many");
            ImGui.SetNextItemWidth(countWidth);
            edited |= ImGui.InputInt("##monster-count", ref _count, 0);
            entered |= Entered();
        }

        next.X += countWidth + gap;
        ImGui.SetCursorScreenPos(next);
        using (ImRaii.Group())
        {
            FieldLabel.Draw(fonts, "Bonus");
            edited |= _bonus.Draw("##monster-bonus");
            entered |= Entered();
        }

        if (edited)
        {
            _refusal = null;
        }

        if (oneLine)
        {
            next.X += BonusField.Width + gap;
            ImGui.SetCursorScreenPos(next);
            using (ImRaii.Group())
            {
                DrawNoLabel();
                DrawHiddenAndAdd(fight);
            }
        }
        else
        {
            DrawHiddenAndAdd(fight);
        }

        // Not after a mouse press: with the cursor in the name, the game's movement keys would type into it.
        if (entered && !string.IsNullOrWhiteSpace(_name))
        {
            _toName = TryAdd(fight);
        }

        if (_refusal is { } refusal)
        {
            Banner.Refusal(refusal);
        }
    }

    /// <summary>A button listing the players who can be added. Draws nothing when everyone is in.</summary>
    public void DrawAddPlayer(IReadOnlyFight fight, IReadOnlyList<TablePlayer> table, ref WrappingRow row)
    {
        var missing = FightText.NotInFight(fight, table);
        if (missing.Count == 0)
        {
            return;
        }

        if (row.Button("Add a player"))
        {
            ImGui.OpenPopup("##add-player");
        }

        using var popup = ImRaii.Popup("##add-player");
        if (!popup.Success)
        {
            return;
        }

        foreach (var player in missing)
        {
            if (ImGui.Selectable($"{player.Name}##{player.Seat}"))
            {
                Add(fight, player);
            }
        }
    }

    private void DrawHiddenAndAdd(IReadOnlyFight fight)
    {
        if (ImGui.Checkbox("Hidden", ref _hidden))
        {
            _refusal = null;
        }

        ImGui.SameLine();
        if (ActionRow.Primary("Add"))
        {
            TryAdd(fight);
        }
    }

    private bool TryAdd(IReadOnlyFight fight)
    {
        _refusal = FightText.AddRefusal(_name, _count, _bonus.Value, fight.Combatants.Count);
        if (_refusal is not null || !host.AddMonsters(_name, _count, _bonus.Value ?? 0, _hidden))
        {
            return false;
        }

        Clear();
        return true;
    }

    /// <summary>Whether Enter was just pressed in the last field drawn.</summary>
    private static bool Entered() => ImGui.IsItemDeactivated()
        && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));

    private void Add(IReadOnlyFight fight, TablePlayer player)
    {
        _refusal = FightText.FullRefusal(1, fight.Combatants.Count);
        if (_refusal is null && host.MemberIn(player.Seat) is { } peer && !host.AddPlayer(peer))
        {
            _refusal = $"{player.Name} couldn't be added.";
        }
    }

    // Hidden stays ticked, so that a second hidden monster is not shown to players by mistake.
    private void Clear()
    {
        _name = string.Empty;
        _count = 1;
        _bonus.Reset();
    }

    /// <summary>Takes the height of a field label, so what follows lines up with the fields.</summary>
    private void DrawNoLabel()
    {
        using var meta = fonts.Meta.Push();
        ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
    }
}
