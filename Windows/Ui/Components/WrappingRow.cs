using Dalamud.Bindings.ImGui;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>Buttons laid out left to right, starting a new line whenever the next one would not fit.</summary>
internal struct WrappingRow
{
    private readonly float _right;

    private bool _started;

    private WrappingRow(float right)
    {
        _right = right;
        _started = false;
    }

    public static WrappingRow Within(float width) => new(ImGui.GetCursorScreenPos().X + width);

    /// <summary>The width left beside the last item, after a gap.</summary>
    public readonly float Beside => _right - ImGui.GetItemRectMax().X - ImGui.GetStyle().ItemSpacing.X;

    public static float ButtonWidth(string label) =>
        ImGui.CalcTextSize(label, true).X + (2f * ImGui.GetStyle().FramePadding.X);

    /// <summary>Places the next item, which is this wide, beside the last one or below it.</summary>
    public void Place(float width)
    {
        if (_started && width <= Beside)
        {
            ImGui.SameLine();
        }

        _started = true;
    }

    /// <summary>A button that is greyed out, with a tooltip saying why, when it is unavailable.</summary>
    public bool Button(string label, bool primary = false, string? unavailable = null)
    {
        Place(ButtonWidth(label));
        if (unavailable is not null)
        {
            ActionRow.Unavailable(label, unavailable);
            return false;
        }

        return primary ? ActionRow.Primary(label) : ActionRow.Secondary(label);
    }
}
