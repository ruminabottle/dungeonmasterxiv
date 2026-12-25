using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>What one row of the turn order says, and how it is marked.</summary>
/// <remarks>Revealing means that Reveal was pressed once and asks again. CanDefeat offers the button that marks it defeated.</remarks>
internal readonly record struct InitiativeRowContent(
    string Number,
    string Name,
    NamedLine Note,
    NamedLine? Detail = null,
    bool Current = false,
    bool Hidden = false,
    bool Defeated = false,
    bool Deferring = false,
    bool Revealing = false,
    bool CanDefeat = false);

/// <summary>Which of a row's own buttons was pressed.</summary>
internal enum InitiativeRowPress
{
    None,
    Reveal,
    Defeated,
    Menu,
}

/// <summary>One combatant in the turn order: a ▸ on the current one, number, name, notes, and the DM's buttons.</summary>
internal static class InitiativeRow
{
    private static float MarkerWidth => 3f * Metrics.Step;

    private static float MenuWidth => 7f * Metrics.Step;

    /// <summary>The narrowest number column, wide enough for two digits.</summary>
    public static float NumberWidth => 7f * Metrics.Step;

    public static float Height => ImGui.GetFrameHeight();

    /// <summary>Draws a row. Notes that would squeeze the name too much go on a line of their own.</summary>
    public static InitiativeRowPress Draw(UiFonts fonts, InitiativeRowContent row, float numberWidth, bool withActions)
    {
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var line = Height;
        var nameLeft = start.X + (4f * Metrics.Step) + MarkerWidth + numberWidth;
        var end = start.X + width - (withActions ? ActionInset(fonts, line) : 2f * Metrics.Step);
        var nameEnd = end - (withActions ? ActionsWidth(fonts, row) : 0f);

        float noteWidth;
        float small;
        using (fonts.Meta.Push())
        {
            noteWidth = ImGui.CalcTextSize(row.Note.ToString()).X;
            small = ImGui.GetTextLineHeight() + Metrics.Step;
        }

        var name = ImGui.CalcTextSize(row.Name).X;
        var gap = noteWidth > 0f ? 2f * Metrics.Step : 0f;
        var beside = NoteFitsBeside(nameEnd - nameLeft - gap, name, noteWidth, 24f * Metrics.Step);
        var size = new Vector2(width, line + (beside ? 0f : small) + (row.Detail is null ? 0f : small));
        if (!ImGui.IsRectVisible(size))
        {
            ImGui.Dummy(size);
            return InitiativeRowPress.None;
        }

        DrawBackground(row, start, start + size);
        DrawMarkerAndNumber(fonts, row, start, line, numberWidth);
        var pressed = withActions ? DrawActions(fonts, row, start.Y, line, end) : InitiativeRowPress.None;
        DrawName(row, nameLeft, nameEnd - nameLeft - (beside ? gap + noteWidth : 0f), start.Y, line);

        using (fonts.Meta.Push())
        {
            var noteColour = row.Hidden ? Palette.PrivateText : Palette.TextMuted;
            var below = start.Y + line;
            if (noteWidth > 0f && beside)
            {
                ImGui.SetCursorScreenPos(new Vector2(nameEnd - noteWidth, Centred(start.Y, line)));
                FittedText.Draw(row.Note, noteWidth, noteColour);
            }
            else if (!beside)
            {
                ImGui.SetCursorScreenPos(new Vector2(nameLeft, below));
                FittedText.Draw(row.Note, end - nameLeft, noteColour);
                below += small;
            }

            if (row.Detail is { } detail)
            {
                ImGui.SetCursorScreenPos(new Vector2(nameLeft, below));
                FittedText.Draw(detail, end - nameLeft, Palette.Warning);
            }
        }

        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(size);

        // On release, because ImGui closes popups at the end of the frame in which the button goes down.
        return withActions && pressed == InitiativeRowPress.None && ImGui.IsWindowHovered()
            && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.IsMouseHoveringRect(start, start + size)
                ? InitiativeRowPress.Menu
                : pressed;
    }

    /// <summary>Whether the notes fit whole beside the name, leaving it this much room or all it needs.</summary>
    internal static bool NoteFitsBeside(float available, float name, float note, float leastName) =>
        note <= 0f || MathF.Min(name, leastName) + note <= available;

    private static void DrawMarkerAndNumber(
        UiFonts fonts, InitiativeRowContent row, Vector2 start, float line, float numberWidth)
    {
        var x = start.X + (2f * Metrics.Step);
        if (row.Current)
        {
            using var icon = fonts.Icon.Push();
            DrawText(FontAwesomeIcon.CaretRight.ToIconString(), x, start.Y, line, Palette.GoldBright);
        }

        using var title = fonts.Title.Push();
        var right = x + MarkerWidth + numberWidth;
        DrawText(
            row.Number,
            right - ImGui.CalcTextSize(row.Number).X,
            start.Y,
            line,
            row.Hidden ? Palette.PrivateText : Palette.GoldLabel);
    }

    private static void DrawName(InitiativeRowContent row, float left, float width, float top, float line)
    {
        var colour = row switch
        {
            { Defeated: true } => Palette.TextMuted,
            { Current: true } => Palette.GoldBright,
            { Hidden: true } => Palette.PrivateText,
            _ => Palette.Text,
        };

        ImGui.SetCursorScreenPos(new Vector2(left, Centred(top, line)));
        var drawn = FittedText.Draw(new NamedLine(string.Empty, row.Name, string.Empty), width, colour);
        if (row.Defeated)
        {
            var middle = top + (line / 2f);
            ImGui.GetWindowDrawList().AddLine(
                new Vector2(left - 1f, middle), new Vector2(left + drawn + 1f, middle), ImGui.GetColorU32(Palette.TextMuted));
        }
    }

    private static float ActionsWidth(UiFonts fonts, InitiativeRowContent row)
    {
        using var meta = fonts.Meta.Push();
        return MenuWidth + (2f * Metrics.Step)
            + (HasDefeat(row) ? MenuWidth + Metrics.Step : 0f)
            + (row.Hidden ? WrappingRow.ButtonWidth("Reveal?") + Metrics.Step : 0f);
    }

    private static bool HasDefeat(InitiativeRowContent row) => row.CanDefeat || row.Defeated;

    /// <summary>The space above and below the buttons, so that the row's edge is as far from them on the right.</summary>
    private static float ActionInset(UiFonts fonts, float line)
    {
        using var meta = fonts.Meta.Push();
        return MathF.Max((line - ImGui.GetFrameHeight()) / 2f, 1f);
    }

    private static InitiativeRowPress DrawActions(
        UiFonts fonts, InitiativeRowContent row, float top, float line, float right)
    {
        var pressed = InitiativeRowPress.None;
        using var meta = fonts.Meta.Push();
        var size = new Vector2(MenuWidth, ImGui.GetFrameHeight());
        var y = top + ((line - size.Y) / 2f);

        var x = right - size.X;
        if (IconButton(fonts, FontAwesomeIcon.EllipsisH, new Vector2(x, y), size, tooltip: null, quiet: false))
        {
            pressed = InitiativeRowPress.Menu;
        }

        if (HasDefeat(row))
        {
            x -= size.X + Metrics.Step;
            var (icon, tooltip) = row.Defeated
                ? (FontAwesomeIcon.UndoAlt, "Undo defeated")
                : (FontAwesomeIcon.Skull, "Mark defeated");
            if (IconButton(fonts, icon, new Vector2(x, y), size, tooltip, quiet: !row.Current))
            {
                pressed = InitiativeRowPress.Defeated;
            }
        }

        if (row.Hidden)
        {
            var label = row.Revealing ? "Reveal?###reveal" : "Reveal###reveal";
            ImGui.SetCursorScreenPos(new Vector2(x - Metrics.Step - WrappingRow.ButtonWidth(label), y));
            if (row.Revealing ? ActionRow.Warned(label, Palette.Warning) : ActionRow.Secondary(label))
            {
                pressed = InitiativeRowPress.Reveal;
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(row.Revealing ? "Press again to show it to every player" : "Show it to every player");
            }
        }

        return pressed;
    }

    /// <summary>A button with only an icon. A quiet one has no edge until the mouse is over it.</summary>
    private static bool IconButton(
        UiFonts fonts, FontAwesomeIcon icon, Vector2 position, Vector2 size, string? tooltip, bool quiet)
    {
        ImGui.SetCursorScreenPos(position);
        bool pressed;

        // The icon is wider than the space between the usual paddings, which would push it to the right.
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0f, ImGui.GetStyle().FramePadding.Y)))
        using (ImRaii.PushColor(ImGuiCol.Button, Vector4.Zero, quiet)
            .Push(ImGuiCol.Border, Vector4.Zero, quiet)
            .Push(ImGuiCol.Text, Palette.TextMuted, quiet))
        using (fonts.Icon.Push())
        {
            pressed = ImGui.Button(icon.ToIconString(), size);
        }

        if (ImGui.IsItemHovered())
        {
            if (quiet)
            {
                ImGui.GetWindowDrawList().AddRect(
                    position, position + size, ImGui.GetColorU32(Palette.RuleStrong), Metrics.ControlRounding);
            }

            if (tooltip is not null)
            {
                ImGui.SetTooltip(tooltip);
            }
        }

        return pressed;
    }

    private static void DrawBackground(InitiativeRowContent row, Vector2 start, Vector2 end)
    {
        var drawList = ImGui.GetWindowDrawList();
        if (row.Hidden || row.Current)
        {
            var surface = row.Hidden ? Palette.PrivateSurface : Palette.SurfaceHover;
            var edge = row.Current ? Palette.Gold : Palette.PrivateRule;
            drawList.AddRectFilled(start, end, ImGui.GetColorU32(surface), Metrics.ControlRounding);
            drawList.AddRect(start, end, ImGui.GetColorU32(edge), Metrics.ControlRounding);
        }
        else if (row.Deferring)
        {
            var colour = ImGui.GetColorU32(Palette.Rule);
            for (var x = start.X; x < end.X; x += 2f * Metrics.Step)
            {
                var to = MathF.Min(x + Metrics.Step, end.X);
                drawList.AddLine(new Vector2(x, start.Y), new Vector2(to, start.Y), colour);
                drawList.AddLine(new Vector2(x, end.Y - 1f), new Vector2(to, end.Y - 1f), colour);
            }

            for (var y = start.Y; y < end.Y; y += 2f * Metrics.Step)
            {
                var to = MathF.Min(y + Metrics.Step, end.Y);
                drawList.AddLine(new Vector2(start.X, y), new Vector2(start.X, to), colour);
                drawList.AddLine(new Vector2(end.X - 1f, y), new Vector2(end.X - 1f, to), colour);
            }
        }
    }

    /// <summary>Where text in the current font starts, to sit in the middle of a line this tall.</summary>
    private static float Centred(float top, float line) => top + ((line - ImGui.GetTextLineHeight()) / 2f);

    private static void DrawText(string text, float x, float top, float line, Vector4 colour) =>
        ImGui.GetWindowDrawList().AddText(new Vector2(x, Centred(top, line)), ImGui.GetColorU32(colour), text);
}
