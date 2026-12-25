using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>The button vocabulary: primary filled with gold, secondary with a strong rule edge, danger in red.</summary>
internal static class ActionRow
{
    public static bool Primary(string label)
    {
        using var fill = ImRaii.PushColor(ImGuiCol.Button, Palette.GoldSurface)
            .Push(ImGuiCol.ButtonHovered, Palette.GoldSurfaceHover)
            .Push(ImGuiCol.ButtonActive, Palette.GoldSurfaceActive);
        return Edged(label, Palette.Gold, Palette.GoldBright);
    }

    public static bool Secondary(string label) => Edged(label, Palette.RuleStrong, Palette.Text);

    /// <summary>A button in this colour, such as danger. It darkens under the mouse, because its text is hard to read on anything lighter.</summary>
    public static bool Warned(string label, Vector4 colour)
    {
        using var fill = ImRaii.PushColor(ImGuiCol.ButtonHovered, Palette.SurfaceSunk)
            .Push(ImGuiCol.ButtonActive, Palette.Surface);
        return Edged(label, colour, colour);
    }

    public static bool Danger(string label) => Warned(label, Palette.Danger);

    /// <summary>A disabled button with a tooltip saying why it cannot be pressed.</summary>
    public static void Unavailable(string label, string why)
    {
        using (ImRaii.Disabled())
        {
            Edged(label, Palette.RuleStrong, Palette.Text);
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(why);
        }
    }

    private static bool Edged(string label, Vector4 edge, Vector4 text)
    {
        using var colours = ImRaii.PushColor(ImGuiCol.Border, edge).Push(ImGuiCol.Text, text);
        return ImGui.Button(label);
    }
}

/// <summary>A danger button that asks for confirmation on the first press and acts on the second.</summary>
internal sealed class DangerAction
{
    private bool _armed;

    /// <summary>Returns true once the person has confirmed.</summary>
    public bool Draw(string label, string confirmLabel, string cancelLabel = "Cancel")
    {
        if (!_armed)
        {
            if (ActionRow.Danger(label))
            {
                _armed = true;
            }

            return false;
        }

        var confirmed = ActionRow.Danger(confirmLabel);
        ImGui.SameLine();
        if (ActionRow.Secondary(cancelLabel) || confirmed)
        {
            _armed = false;
        }

        return confirmed;
    }
}
