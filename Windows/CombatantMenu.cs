using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The DM's ⋯ menu for one combatant. It offers only what applies to them at this moment.</summary>
internal sealed class CombatantMenu(
    HostFight host, HostScene scene, UiFonts fonts, Action<Guid> remove, Action<Guid> giveBody)
{
    private const string PopupId = "##combatant";

    private Guid _combatant;

    private string _number = string.Empty;

    private bool _opening;

    /// <summary>Rises each time something is chosen, which closes the menu and uncovers what lay under it.</summary>
    public int Choices { get; private set; }

    /// <summary>Opens the menu the next time it is drawn. It stays with this combatant wherever their row moves.</summary>
    public void Open(Combatant combatant)
    {
        _combatant = combatant.Id;
        _number = combatant.Number?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _opening = true;
    }

    public void Draw(IReadOnlyFight fight, IReadOnlyList<TablePlayer> table)
    {
        if (_opening)
        {
            ImGui.OpenPopup(PopupId);
            _opening = false;
        }

        using var popup = ImRaii.Popup(PopupId);
        if (!popup.Success)
        {
            return;
        }

        if (FightText.Find(fight, _combatant) is not { } combatant)
        {
            ImGui.CloseCurrentPopup();
            return;
        }

        using (fonts.ForHeading(fonts.Title, combatant.Name).Push())
        {
            FittedText.Draw(new NamedLine(string.Empty, combatant.Name, string.Empty), 60f * Metrics.Step, Palette.GoldLabel);
        }

        var revision = host.Revision;
        DrawNumber(combatant);
        ImGui.Separator();
        DrawTurn(fight, combatant);
        DrawState(fight, combatant);
        DrawOwner(combatant, table);
        if (scene.CanHaveBody(combatant.Id) && ImGui.MenuItem("Give it a body"))
        {
            giveBody(combatant.Id);
            Choices++;
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Remove"))
        {
            remove(combatant.Id);
            Choices++;
        }
        else if (host.Revision != revision)
        {
            Choices++;
        }
    }

    private void DrawNumber(Combatant combatant)
    {
        FieldLabel.Draw(fonts, "Number");
        ImGui.SetNextItemWidth(20f * Metrics.Step);
        ImGui.InputText("##number", ref _number, 12, ImGuiInputTextFlags.CharsDecimal | ImGuiInputTextFlags.AutoSelectAll);
        var entered = ImGui.IsItemDeactivated()
            && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));

        ImGui.SameLine();
        if (!int.TryParse(_number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            ActionRow.Unavailable("Set", "Type a whole number");
        }
        else if (ActionRow.Primary("Set") || entered)
        {
            host.SetNumber(combatant.Id, number);
            Choices++;
            ImGui.CloseCurrentPopup();
        }

        if (combatant.Number is not null)
        {
            ImGui.SameLine();
            if (ActionRow.Secondary("Clear"))
            {
                host.SetNumber(combatant.Id, null);
                ImGui.CloseCurrentPopup();
            }
        }
    }

    private void DrawTurn(IReadOnlyFight fight, Combatant combatant)
    {
        var (up, down) = FightText.TieMoves(fight.Combatants, combatant.Id);
        if (up && ImGui.MenuItem("Move up in the tie"))
        {
            host.MoveWithinTie(combatant.Id, up: true);
        }

        if (down && ImGui.MenuItem("Move down in the tie"))
        {
            host.MoveWithinTie(combatant.Id, up: false);
        }

        if (fight.Phase != FightPhase.Running)
        {
            return;
        }

        var acting = fight.ActingId == combatant.Id;
        if (!acting && !combatant.Defeated && ImGui.MenuItem("Jump to their turn"))
        {
            host.JumpTo(combatant.Id);
        }

        if (acting && ImGui.MenuItem("Defer their turn"))
        {
            host.Defer(combatant.Id);
        }

        if (combatant is { Deferring: true, Defeated: false } && !fight.ComingIn.Contains(combatant.Id)
            && ImGui.MenuItem("Bring back in next"))
        {
            host.TakeTurnNext(combatant.Id);
        }
    }

    private void DrawState(IReadOnlyFight fight, Combatant combatant)
    {
        if (combatant.Hidden)
        {
            if (ImGui.MenuItem("Reveal"))
            {
                host.SetHidden(combatant.Id, false);
            }
        }
        else if (combatant.OwnerSeat is null && ImGui.MenuItem("Hide"))
        {
            host.SetHidden(combatant.Id, true);
        }

        if (combatant.Defeated)
        {
            if (ImGui.MenuItem("Undo defeated"))
            {
                host.SetDefeated(combatant.Id, false);
            }
        }
        else if (fight.Phase == FightPhase.Running && ImGui.MenuItem("Mark defeated"))
        {
            host.SetDefeated(combatant.Id, true);
        }
    }

    private void DrawOwner(Combatant combatant, IReadOnlyList<TablePlayer> table)
    {
        if (table.Any(player => player.Seat != combatant.OwnerSeat))
        {
            using var menu = ImRaii.Menu(combatant.Hidden ? "Hand to… (reveals it)###hand" : "Hand to…###hand");
            if (menu.Success)
            {
                foreach (var player in table.Where(player => player.Seat != combatant.OwnerSeat))
                {
                    if (ImGui.MenuItem($"{player.Name}##{player.Seat}"))
                    {
                        host.HandTo(combatant.Id, player.Seat);
                    }
                }
            }
        }

        if (combatant.OwnerSeat is not null && ImGui.MenuItem("Take back"))
        {
            host.HandTo(combatant.Id, null);
        }
    }
}
