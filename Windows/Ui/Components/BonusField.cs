using Dalamud.Bindings.ImGui;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>A small box for an initiative bonus, tidied to the "+3" style once the person leaves it.</summary>
internal sealed class BonusField
{
    private string _typed = FightText.Bonus(0);

    /// <summary>Room for "+99" and its padding.</summary>
    public static float Width => 16f * Metrics.Step;

    /// <summary>The bonus typed, or null while it is not a usable one.</summary>
    public int? Value => FightText.TryReadBonus(_typed, out var bonus) ? bonus : null;

    public void Reset() => _typed = FightText.Bonus(0);

    /// <summary>Draws the box; returns true the frame it is edited.</summary>
    public bool Draw(string id)
    {
        ImGui.SetNextItemWidth(Width);
        var edited = ImGui.InputText(id, ref _typed, 8, ImGuiInputTextFlags.CharsDecimal | ImGuiInputTextFlags.AutoSelectAll);
        if (ImGui.IsItemDeactivated() && Value is { } bonus)
        {
            _typed = FightText.Bonus(bonus);
        }

        return edited;
    }
}
