using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using DungeonMasterXIV.Services;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The panel's Scene tab, for the DM: the NPCs in the world, the controls for one, and the form for adding more.</summary>
internal sealed class SceneTab
{
    private const float NudgeStep = 0.1f;

    private const float RowGap = 2f;

    private readonly SessionCoordinator _coordinator;

    private readonly HostScene _scene;

    private readonly GamePlace _place;

    private readonly WorldNpcs _world;

    private readonly NpcGrab _grab;

    private readonly UiFonts _fonts;

    private readonly MonsterPicker _picker;

    /// <summary>Holds back a second press where the first one changed what the button under it does.</summary>
    private readonly PressGuard<(Guid? Open, bool Hidden, bool Removing, int Placed)> _guard = new();

    private TimeSpan _now;

    private Guid? _open;

    private string _name = string.Empty;

    private string? _nameRefusal;

    /// <summary>Whether the open NPC's name came from the fight when last drawn, so the box may hold an old one.</summary>
    private bool _nameFollowed;

    private bool _removing;

    /// <summary>Whether the add form stays open. It is always open while there are no NPCs.</summary>
    private bool _adding;

    private bool _wasHosting;

    private bool _addHidden;

    private string? _addRefusal;

    private int _count = 1;

    private bool _toFight;

    private readonly BonusField _bonus = new();

    /// <summary>The bonus for the open NPC, should it join the fight.</summary>
    private readonly BonusField _joinBonus = new();

    private readonly Action _showInitiative;

    /// <summary>The combatant that the next NPC placed is the body of, or null.</summary>
    private Guid? _bodyFor;

    public SceneTab(
        SessionCoordinator coordinator,
        UiFonts fonts,
        ConfigurationStore configuration,
        MonsterCatalog catalog,
        GamePlace place,
        WorldNpcs world,
        NpcGrab grab,
        Action showInitiative)
    {
        _showInitiative = showInitiative;
        _grab = grab;
        _coordinator = coordinator;
        _scene = coordinator.Scene;
        _fonts = fonts;
        _place = place;
        _world = world;
        _picker = new MonsterPicker(catalog, place, configuration, fonts);
    }

    /// <summary>Drops what belonged to a session that is over. Runs every tick, shown or not.</summary>
    public void Follow(bool hosting)
    {
        if (_wasHosting && !hosting)
        {
            Close();
            _adding = false;
            _addHidden = false;
            _addRefusal = null;
            _count = 1;
            _toFight = false;
            _bonus.Reset();
            _bodyFor = null;
            _picker.Reset();
        }

        _wasHosting = hosting;
    }

    /// <summary>Opens the form to pick a body for a monster in the fight.</summary>
    public void GiveBodyTo(Guid combatant)
    {
        Close();
        _adding = true;
        _addRefusal = null;
        _bodyFor = combatant;
    }

    public void Draw()
    {
        var blocked = _place.Blocked;
        var here = blocked is null ? _place.Current : null;
        var open = _scene.Npcs.FirstOrDefault(npc => npc.Id == _open);
        if (open is null)
        {
            Close();
        }

        _now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _guard.Watch((_open, open?.Hidden == true, _removing, _scene.Npcs.Count), _now);

        var unavailable = _world.Problem
            ?? (blocked is not null ? $"NPCs can't be placed {blocked}."
                : here is null ? "NPCs can't be placed here, because the game doesn't say exactly where you are."
                : null);
        DrawNotices(unavailable);

        // Above the list, so that placing one does not move the buttons from under the mouse.
        DrawAdding(here, unavailable);
        ImGui.Dummy(new Vector2(0f, Metrics.Step));

        if (_scene.Npcs.Count == 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.TextMuted);
            ImGui.TextWrapped("No NPCs yet. Pick a monster, stand where you want it, and place it.");
            ImGui.PopStyleColor();
        }

        // A copy, because the controls below change the list.
        foreach (var npc in _scene.Npcs.ToList())
        {
            using var id = ImRaii.PushId(npc.Id.GetHashCode());
            DrawRow(npc, here);
            if (npc.Id == _open)
            {
                DrawEditor(npc, unavailable);
            }
        }
    }

    private void DrawNotices(string? unavailable)
    {
        using var meta = _fonts.Meta.Push();
        if (unavailable is not null)
        {
            using (_fonts.Icon.Push())
            {
                ImGui.TextColored(Palette.Warning, FontAwesomeIcon.ExclamationTriangle.ToIconString());
            }

            ImGui.SameLine();
            FittedText.Draw(unavailable, ImGui.GetContentRegionAvail().X, Palette.Text);
        }

        if (_scene.ReplacesUnreadable)
        {
            Banner.Draw(
                _fonts,
                BannerKind.Warning,
                "This campaign's saved NPCs couldn't be read. A newer version of the plugin may have saved them. "
                + "Placing one here replaces them.");
        }

        ImGui.PushStyleColor(ImGuiCol.Text, Palette.TextMuted);
        ImGui.TextWrapped("Players see these when they're in the same place. Everyone in the session is sent where each one is, except hidden ones.");
        ImGui.PopStyleColor();

        var outdated = _coordinator.Audience.Recipients
            .Where(player => !_coordinator.Audience.SupportsNpcs(player.PeerCode))
            .Select(player => player.DisplayName.Value)
            .ToList();
        if (outdated.Count > 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Warning);
            ImGui.TextWrapped($"Can't see NPCs until they update the plugin: {string.Join(", ", outdated)}");
            ImGui.PopStyleColor();
        }
    }

    /// <summary>One NPC, which opens or closes its controls when pressed.</summary>
    private void DrawRow(SceneNpc npc, Place? here)
    {
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        var isOpen = npc.Id == _open;
        if (ImGui.InvisibleButton("##row", size))
        {
            Close();
            if (!isOpen)
            {
                _open = npc.Id;
                _name = npc.Name;
                _adding = false;
                _bodyFor = null;
            }
        }

        var after = ImGui.GetCursorScreenPos();
        var hovered = ImGui.IsItemHovered();
        if (npc.Hidden || isOpen || hovered)
        {
            var list = ImGui.GetWindowDrawList();
            list.AddRectFilled(
                start,
                start + size,
                ImGui.GetColorU32(npc.Hidden ? Palette.PrivateSurface : Palette.SurfaceHover),
                Metrics.ControlRounding);
            list.AddRect(
                start,
                start + size,
                ImGui.GetColorU32(isOpen || hovered ? Palette.Gold : Palette.PrivateRule),
                Metrics.ControlRounding);
        }

        var padding = 2f * Metrics.Step;
        var room = size.X - (2f * padding);
        var note = Note(npc, here);
        float noteWidth;
        using (_fonts.Meta.Push())
        {
            noteWidth = MathF.Min(ImGui.CalcTextSize(note).X, room / 2f);
            if (note.Length > 0)
            {
                ImGui.SetCursorScreenPos(new Vector2(start.X + padding + room - noteWidth, Centred(start.Y, size.Y)));
                FittedText.Draw(note, noteWidth + 1f, npc.Hidden ? Palette.PrivateText : Palette.TextMuted);
            }
        }

        ImGui.SetCursorScreenPos(new Vector2(start.X + padding, Centred(start.Y, size.Y)));
        FittedText.Draw(
            npc.Name.Length > 0 ? new NamedLine(string.Empty, npc.Name, string.Empty) : "No name",
            room - (noteWidth > 0f ? noteWidth + padding : 0f),
            npc.Name.Length == 0 ? Palette.TextMuted : npc.Hidden ? Palette.PrivateText : Palette.Text);
        ImGui.SetCursorScreenPos(after);
        ImGui.Dummy(Vector2.Zero);
    }

    private string Note(SceneNpc npc, Place? here)
    {
        var where = npc.Place == here ? null
            : npc.Place.Zone == here?.Zone ? $"another copy of {_place.ZoneName(npc.Place.Zone)}"
            : _place.ZoneName(npc.Place.Zone);
        var missing = _world.LeftOut(npc.Id) ? "couldn't be shown" : null;
        return string.Join(" · ", new[] { npc.Down ? "defeated" : null, npc.Hidden ? "hidden" : null, missing, where }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private void DrawEditor(SceneNpc npc, string? unavailable)
    {
        using var indent = ImRaii.PushIndent(2f * Metrics.Step, false);

        if (_removing)
        {
            ImGui.TextWrapped(npc.Name.Length > 0 ? $"Remove {npc.Name}?" : "Remove this NPC?");
            var yes = ActionRow.Danger("Yes, remove") && _guard.Allows(_now);
            ImGui.SameLine();
            if (ActionRow.Secondary("Cancel") || yes)
            {
                _removing = false;
            }

            if (yes)
            {
                _scene.Remove(npc.Id);
            }

            return;
        }

        var row = WrappingRow.Within(ImGui.GetContentRegionAvail().X);
        var cannotGrab = unavailable ?? (npc.Down ? "It's defeated, so it isn't in the world." : null) ?? (npc.Place != _place.Current ? "It's somewhere else. Use Move here first." : null);
        if (row.Button("Grab", primary: true, unavailable: cannotGrab))
        {
            _grab.PickUp(npc);
        }

        if (row.Button("Move here", unavailable: unavailable)
            && _place.Current is { } here
            && _place.Standing is { } standing)
        {
            _scene.Change(npc.Id, moved => moved.At(standing.Position) with
            {
                Place = here,
                Facing = Scene.Turned(standing.Facing),
            });
        }

        var cannotHide = !npc.Hidden && Combatant(npc.Combatant) is { OwnerSeat: not null } ? "A player has it. Take it back first." : null;
        if (row.Button(npc.Hidden ? "Reveal###hidden" : "Hide###hidden", unavailable: cannotHide) && _guard.Allows(_now))
        {
            _scene.SetHidden(npc.Id, !npc.Hidden);
        }

        row.Place(WrappingRow.ButtonWidth("Remove"));
        if (ActionRow.Danger("Remove"))
        {
            _removing = true;
        }

        DrawName(npc);
        DrawFacingAndSize(npc);
        DrawNudges(npc);
        ImGui.Dummy(new Vector2(0f, Metrics.Step));
    }

    private Combatant? Combatant(Guid? id) =>
        id is { } wanted ? _coordinator.Fight.Current?.Combatants.FirstOrDefault(combatant => combatant.Id == wanted) : null;

    private void DrawName(SceneNpc npc)
    {
        if (Combatant(npc.Combatant) is not null)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.TextMuted);
            ImGui.TextWrapped("In initiative. Its name, and whether it's hidden or defeated, follow the turn order.");
            ImGui.PopStyleColor();
            _nameFollowed = true;
            return;
        }

        if (_nameFollowed)
        {
            _nameFollowed = false;
            _name = npc.Name;
        }

        FieldLabel.Draw(_fonts, "Name shown above it");
        if (ImGui.InputTextWithHint("##name", "No name", ref _name, DisplayName.MaxUtf8Bytes))
        {
            var clean = Scene.CleanName(_name);
            _nameRefusal = clean is null ? FightText.NameRefusal(_name.Trim(), "That name has a character that can't be used.") : null;
            if (clean is not null)
            {
                _scene.Change(npc.Id, changed => changed with { Name = clean });
            }
        }

        if (_nameRefusal is { } refusal)
        {
            Banner.Refusal(refusal);
        }
    }

    private void DrawFacingAndSize(SceneNpc npc)
    {
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = (ImGui.GetContentRegionAvail().X - gap) / 2f;
        var next = ImGui.GetCursorScreenPos();

        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "Facing");
            var degrees = float.RadiansToDegrees(npc.Facing);
            ImGui.SetNextItemWidth(width);
            if (ImGui.SliderFloat("##facing", ref degrees, -180f, 180f, "%.0f°", ImGuiSliderFlags.AlwaysClamp))
            {
                _scene.Change(npc.Id, changed => changed with { Facing = Scene.Turned(float.DegreesToRadians(degrees)) });
            }
        }

        next.X += width + gap;
        ImGui.SetCursorScreenPos(next);
        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "Size");
            var size = npc.Size;
            ImGui.SetNextItemWidth(width);
            if (ImGui.SliderFloat(
                "##size", ref size, Scene.MinSize, Scene.MaxSize, "%.2f×", ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.Logarithmic))
            {
                _scene.Change(npc.Id, changed => changed with { Size = size });
            }
        }
    }

    /// <summary>Small moves as the camera sees them, laid out like a controller's pad, with height beside it.</summary>
    private void DrawNudges(SceneNpc npc)
    {
        using (_fonts.Meta.Push())
        {
            ImGui.TextColored(Palette.TextMuted, "Move it (hold to keep going)");
        }

        var away = _place.Looking ?? new Vector3(MathF.Sin(npc.Facing), 0f, MathF.Cos(npc.Facing));
        var right = new Vector3(-away.Z, 0f, away.X);
        var step = ImGui.GetFrameHeight() + Metrics.Step;
        var start = ImGui.GetCursorPos();

        ImGui.PushButtonRepeat(true);
        Arrow(1, 0, FontAwesomeIcon.ArrowUp, "Away from you", away);
        Arrow(0, 1, FontAwesomeIcon.ArrowLeft, "Left", -right);
        Arrow(2, 1, FontAwesomeIcon.ArrowRight, "Right", right);
        Arrow(1, 2, FontAwesomeIcon.ArrowDown, "Towards you", -away);
        Arrow(4, 0, FontAwesomeIcon.AngleDoubleUp, "Raise", Vector3.UnitY);
        Arrow(4, 2, FontAwesomeIcon.AngleDoubleDown, "Lower", -Vector3.UnitY);
        ImGui.PopButtonRepeat();

        ImGui.SetCursorPos(start + new Vector2(4f * step, step));
        ImGui.AlignTextToFramePadding();
        using (_fonts.Meta.Push())
        {
            ImGui.TextColored(Palette.TextMuted, "Height");
        }

        var below = start + new Vector2(0f, 3f * step);
        if (_scene.CanJoinTheFight(npc.Id))
        {
            below.Y = MathF.Max(below.Y, DrawJoining(npc, start, 5f * step, below.Y));
        }

        ImGui.SetCursorPos(below);
        ImGui.Dummy(Vector2.Zero);

        void Arrow(int column, int line, FontAwesomeIcon icon, string label, Vector3 direction)
        {
            ImGui.SetCursorPos(start + (new Vector2(column, line) * step));
            var pressed = ImGui.Button($"##{label}", new Vector2(ImGui.GetFrameHeight()));

            // Drawn apart from the button, whose padding leaves too little room to centre an icon in a square this small.
            using (_fonts.Icon.Push())
            {
                var glyph = icon.ToIconString();
                var middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f;
                ImGui.GetWindowDrawList().AddText(
                    middle - (ImGui.CalcTextSize(glyph) / 2f), ImGui.GetColorU32(ImGuiCol.Text), glyph);
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(label);
            }

            if (pressed)
            {
                _scene.Change(npc.Id, moved => moved.At(moved.Position + (direction * NudgeStep)));
            }
        }
    }

    /// <summary>Puts the NPC in the fight. Beside the arrows, or under them when there is no room; returns where it ends.</summary>
    private float DrawJoining(SceneNpc npc, Vector2 pad, float padWidth, float underPad)
    {
        const string Label = "Add to initiative";
        var gap = 4f * Metrics.Step;
        ImGui.SetCursorPos(pad);
        var beside = padWidth + gap + BonusField.Width + ImGui.GetStyle().ItemSpacing.X + WrappingRow.ButtonWidth(Label)
            <= ImGui.GetContentRegionAvail().X;
        ImGui.SetCursorPos(beside ? pad + new Vector2(padWidth + gap, 0f) : new Vector2(pad.X, underPad));

        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "Bonus");
            _joinBonus.Draw("##join-bonus");
            ImGui.SameLine();
            var problem = _joinBonus.Value is null ? FightText.BonusRange : FightText.FullRefusal(1, InTheFight);
            if (problem is not null)
            {
                ActionRow.Unavailable(Label, problem);
            }
            else if (ActionRow.Secondary(Label) && _guard.Allows(_now))
            {
                _scene.AddToFight(npc.Id, _joinBonus.Value ?? 0);
            }

            if (_coordinator.Fight.Current is null)
            {
                DrawStartsAFight();
            }
        }

        return ImGui.GetCursorPosY();
    }

    /// <summary>How many are in the fight, or would be once one is set up.</summary>
    private int InTheFight => _coordinator.Fight.Current?.Combatants.Count ?? _coordinator.Audience.Recipients.Count;

    private void DrawStartsAFight()
    {
        using var meta = _fonts.Meta.Push();
        using var colour = ImRaii.PushColor(ImGuiCol.Text, Palette.Warning);
        ImGui.TextWrapped(FightText.StartsAFight);
    }

    /// <summary>How tall what follows the monster picker is, so that its list can leave room.</summary>
    private float HeightBelowPicker(bool withHowMany, bool startsAFight)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        using var meta = _fonts.Meta.Push();
        var label = ImGui.GetTextLineHeight() + spacing;
        var warning = startsAFight
            ? ImGui.CalcTextSize(FightText.StartsAFight, false, ImGui.GetContentRegionAvail().X).Y + spacing
            : 0f;
        return (withHowMany ? label : 0f) + warning;
    }

    private void DrawAdding(Place? here, string? unavailable)
    {
        if (!_adding && _scene.Npcs.Count > 0)
        {
            if (ActionRow.Secondary("+ Add"))
            {
                Close();
                _adding = true;
                _addRefusal = null;
                _picker.ForgetRefusal();
            }

            return;
        }

        if (_bodyFor is { } waiting && !_scene.CanHaveBody(waiting))
        {
            _bodyFor = null;
        }

        var bodyFor = Combatant(_bodyFor);
        if (bodyFor is not null)
        {
            FittedText.Draw(
                new NamedLine("Pick a body for ", bodyFor.Name, string.Empty), ImGui.GetContentRegionAvail().X, Palette.GoldLabel);
        }

        var startsAFight = bodyFor is null && _toFight && _coordinator.Fight.Current is null;
        _picker.Draw(
            ((bodyFor is null ? 2f : 1f) * ImGui.GetFrameHeightWithSpacing())
            + HeightBelowPicker(bodyFor is null, startsAFight));
        if (bodyFor is null)
        {
            DrawHowMany();
        }

        if (startsAFight)
        {
            DrawStartsAFight();
        }

        var count = bodyFor is null ? _count : 1;
        var room = Scene.MaxNpcs - _scene.Npcs.Count;
        var problem = unavailable
            ?? (_scene.IsFull ? $"All {Scene.MaxNpcs} NPCs are placed. Remove one to add another."
                : _picker.Picked is null ? "Pick a monster first"
                : count > room ? $"Only {room} more will fit. {Scene.MaxNpcs} can be placed."
                : bodyFor is null && _toFight
                    ? _bonus.Value is null ? FightText.BonusRange
                        : FightText.FullRefusal(count, InTheFight)
                : null);
        var row = WrappingRow.Within(ImGui.GetContentRegionAvail().X);
        if (row.Button("Place here", primary: true, unavailable: problem) && _guard.Allows(_now))
        {
            Place(here);
        }

        if (bodyFor is null)
        {
            row.Place(CheckboxWidth("Hidden"));
            ImGui.Checkbox("Hidden", ref _addHidden);
        }
        else if (row.Button("Cancel"))
        {
            BackToInitiative();
        }

        if (_scene.Npcs.Count > 0 && row.Button("Done adding"))
        {
            _adding = false;
            _bodyFor = null;
        }

        if (_addRefusal is { } refusal)
        {
            Banner.Refusal(refusal);
        }
    }

    private void Place(Place? here)
    {
        // Placing the first one would otherwise close the form.
        _adding = true;
        _addRefusal = here is not null && _place.Standing is { } standing && _picker.Picked is { } picked && PlaceAll()
            ? null
            : "That couldn't be placed. Try another monster or another spot.";

        bool PlaceAll()
        {
            var one = new SceneNpc(
                Guid.Empty,
                Scene.NameFrom(picked.Name),
                picked.Look,
                here,
                standing.Position.X,
                standing.Position.Y,
                standing.Position.Z,
                Scene.Turned(standing.Facing),
                1f,
                _addHidden);
            if (_bodyFor is { } combatant)
            {
                if (!_scene.AddBodyFor(combatant, one))
                {
                    return false;
                }

                BackToInitiative();
                return true;
            }

            // A row across the way the DM faces, with the DM in the middle.
            var across = new Vector3(MathF.Cos(standing.Facing), 0f, -MathF.Sin(standing.Facing)) * RowGap;
            var all = Enumerable.Range(0, _count)
                .Select(i => one.At(one.Position + (across * (i - ((_count - 1) / 2f)))))
                .ToList();
            return _toFight ? _scene.AddToFight(all, _bonus.Value ?? 0) : all.TrueForAll(npc => _scene.Add(npc) is not null);
        }
    }

    /// <summary>Returns to the fight, which is where giving a monster a body began.</summary>
    private void BackToInitiative()
    {
        _bodyFor = null;
        _adding = false;
        _showInitiative();
    }

    private void DrawHowMany()
    {
        var gap = 2f * Metrics.Step;
        var next = ImGui.GetCursorScreenPos();
        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "How many");
            ImGui.SetNextItemWidth(CountWidth);
            if (ImGui.InputInt("##npc-count", ref _count))
            {
                _count = Math.Clamp(_count, 1, Scene.MaxNpcs);
            }
        }

        // Placed by hand: SameLine would carry an input's text baseline over and push the next label down.
        next.X += CountWidth + gap;
        ImGui.SetCursorScreenPos(next);
        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "Initiative");
            ImGui.Checkbox("Add to initiative", ref _toFight);
        }

        if (!_toFight)
        {
            return;
        }

        next.X += CheckboxWidth("Add to initiative") + gap;
        ImGui.SetCursorScreenPos(next);
        using (ImRaii.Group())
        {
            FieldLabel.Draw(_fonts, "Bonus");
            _bonus.Draw("##npc-bonus");
        }
    }

    private static float CountWidth => 24f * Metrics.Step;

    private static float CheckboxWidth(string label) =>
        ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(label).X;

    private void Close()
    {
        _open = null;
        _joinBonus.Reset();
        _name = string.Empty;
        _nameRefusal = null;
        _nameFollowed = false;
        _removing = false;
    }

    private static float Centred(float top, float height) => top + ((height - ImGui.GetTextLineHeight()) / 2f);
}
