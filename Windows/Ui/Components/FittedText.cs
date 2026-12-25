using System;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace DungeonMasterXIV.Windows.Ui.Components;

/// <summary>One line of text that never passes its width: the name in it is cut with an ellipsis and shows in full on hover.</summary>
internal static class FittedText
{
    private const string Ellipsis = "…";

    /// <summary>Draws the line in the current font and returns the width it took.</summary>
    public static float Draw(NamedLine line, float width, Vector4 colour)
    {
        var whole = line.ToString();
        var fitted = Fit(line, width);

        // A card wraps at its edge, where rounding would otherwise split a line that just fits.
        ImGui.PushTextWrapPos(-1f);
        ImGui.TextColored(colour, fitted);
        ImGui.PopTextWrapPos();

        if (fitted != whole && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(whole);
        }

        return ImGui.GetItemRectSize().X;
    }

    /// <summary>The line as it fits in the current font. A line that names nobody is cut at its end.</summary>
    public static string Fit(NamedLine line, float width)
    {
        var whole = line.ToString();
        if (ImGui.CalcTextSize(whole).X <= width)
        {
            return whole;
        }

        var roomForName = width - ImGui.CalcTextSize(line.Before + line.After).X;
        return line.Name.Length > 0 && roomForName >= 2f * ImGui.GetFontSize()
            ? line.Before + Cut(line.Name, roomForName) + line.After
            : Cut(whole, width);
    }

    private static string Cut(string text, float width)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        var fits = 0;
        var tooMany = starts.Length;
        while (fits + 1 < tooMany)
        {
            var middle = (fits + tooMany) / 2;
            if (ImGui.CalcTextSize(Shortened(middle)).X <= width)
            {
                fits = middle;
            }
            else
            {
                tooMany = middle;
            }
        }

        return Shortened(fits);

        string Shortened(int kept) => string.Concat(text.AsSpan(0, starts[kept]).TrimEnd(), Ellipsis);
    }
}
