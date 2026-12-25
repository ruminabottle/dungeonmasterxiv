using System;
using System.Collections.Generic;

namespace DungeonMasterXIV.Data;

/// <summary>The tabs the plugin's panel switches between.</summary>
public enum PanelTab
{
    Chat = 0,

    Session = 1,

    Settings = 2,

    Initiative = 3,

    Scene = 4,
}

/// <summary>A monster's body and one of its names, by the game's own ids.</summary>
public sealed record KnownMonster(uint BaseId, uint NameId);

/// <summary>The plugin's saved settings: panel state, relay address, interruption window, relink memory, alias, game chat alerts, known monsters.</summary>
public sealed class PluginSettings
{
    public const int CurrentSchemaVersion = 1;

    public const int MaxKnownMonsters = 1000;

    public bool MainWindowOpen { get; set; }

    public bool RestoreWindowState { get; set; } = true;

    public bool PanelCollapsed { get; set; }

    public PanelTab SelectedTab { get; set; } = PanelTab.Session;

    public static bool RequiresWriteOnLoad(int? versionOnDisk) => versionOnDisk is null;

    public string RelayAddress { get; set; } = Net.RelayEndpoint.Default;

    public TimeSpan InterruptionWindow { get; set; } = Net.GraceWindow.Default;

    public RelinkMemory Relink { get; set; } = new();

    public string DisplayNameAlias { get; set; } = string.Empty;

    /// <summary>Whether fights are announced to this player in their own game chat.</summary>
    public bool GameChatAlerts { get; set; } = true;

    /// <summary>Whether a player sees the NPCs their DM places. The DM always sees their own.</summary>
    public bool ShowNpcs { get; set; } = true;

    /// <summary>Monsters this player has used by targeting them, newest last, which the shipped list may lack.</summary>
    public List<KnownMonster> KnownMonsters { get; set; } = [];

    /// <summary>Remembers a monster, dropping the oldest past the limit; false when it is already known.</summary>
    public bool Remember(KnownMonster monster)
    {
        if (KnownMonsters.Contains(monster))
        {
            return false;
        }

        KnownMonsters.Add(monster);
        if (KnownMonsters.Count > MaxKnownMonsters)
        {
            KnownMonsters.RemoveRange(0, KnownMonsters.Count - MaxKnownMonsters);
        }

        return true;
    }

    public TimeSpan InterruptionWindowOrDefault() =>
        Net.TransportContract.IsKeepAliveSafeFor(InterruptionWindow)
            ? InterruptionWindow
            : Net.GraceWindow.Default;

    public bool RecordInterruptionWindow(TimeSpan window)
    {
        if (!Net.TransportContract.IsKeepAliveSafeFor(window) || InterruptionWindow == window)
        {
            return false;
        }

        InterruptionWindow = window;
        return true;
    }

    public bool ShouldOpenOnLoad(bool wasOpen) => RestoreWindowState && wasOpen;

    public bool RecordMainWindowOpen(bool isOpen)
    {
        if (MainWindowOpen == isOpen)
        {
            return false;
        }

        MainWindowOpen = isOpen;
        return true;
    }

    public bool RecordPanelCollapsed(bool collapsed)
    {
        if (PanelCollapsed == collapsed)
        {
            return false;
        }

        PanelCollapsed = collapsed;
        return true;
    }

    public bool RecordSelectedTab(PanelTab tab)
    {
        if (SelectedTab == tab)
        {
            return false;
        }

        SelectedTab = tab;
        return true;
    }
}
