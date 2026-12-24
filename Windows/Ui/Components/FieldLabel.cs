using Dalamud.Bindings.ImGui;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>An input's name on its own line; the input drawn next takes the full width below it.</summary>
internal static class FieldLabel
{
    public static void Draw(UiFonts fonts, string label)
    {
        using (fonts.Meta.Push())
        {
            ImGui.TextColored(Palette.TextMuted, label);
        }

        ImGui.SetNextItemWidth(-1f);
    }
}
