using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The one source of a player's initiative bonus: today what they typed, kept until the session ends.</summary>
internal sealed class InitiativeBonus
{
    private readonly BonusField _field = new();

    private int _lastSeenStarts;

    /// <summary>The bonus to roll with, or null while there is no usable one.</summary>
    public int? Value => _field.Value;

    /// <summary>Forgets the bonus when a new session has started since the last call.</summary>
    public void Sync(int sessionStarts)
    {
        if (sessionStarts != _lastSeenStarts)
        {
            _field.Reset();
        }

        _lastSeenStarts = sessionStarts;
    }

    public void Draw() => _field.Draw("##initiative-bonus");
}
