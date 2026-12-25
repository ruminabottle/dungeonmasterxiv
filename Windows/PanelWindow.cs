using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The plugin's one window: a rail on its left edge whose buttons switch the tab shown beside it.</summary>
internal sealed class PanelWindow : ThemedWindow
{
    private const string BaseTitle = "Dungeon Master XIV";

    private static readonly Vector2 MinimumSize = new(480, 360);

    private static readonly Vector2 FirstSize = new(640, 560);

    private readonly ConfigurationStore _configurationStore;
    private readonly SessionCoordinator _coordinator;
    private readonly HostingCampaign _hosting;
    private ChatTab? _chat;
    private SessionTab? _session;
    private InitiativeTab? _initiative;
    private SceneTab? _scene;
    private SettingsTab? _settings;

    private Vector2? _position;
    private Vector2? _moveTo;

    public PanelWindow(
        ConfigurationStore configurationStore, SessionCoordinator coordinator, HostingCampaign hosting, UiFonts fonts, IPluginLog log)
        : base($"{BaseTitle}###dmx-main", fonts, log)
    {
        _configurationStore = configurationStore;
        _coordinator = coordinator;
        _hosting = hosting;
        RespectCloseHotkey = false;

        IsOpen = Settings.ShouldOpenOnLoad(Settings.MainWindowOpen);
    }

    private PluginSettings Settings => _configurationStore.Configuration.Settings;

    /// <summary>The tab on show. Scene is only for a DM who is hosting.</summary>
    private PanelTab ShownTab =>
        Settings.SelectedTab == PanelTab.Scene && !_coordinator.InAHostedSession ? PanelTab.Session : Settings.SelectedTab;

    /// <summary>Supplies the tabs once they exist; the Chat tab needs this window to switch to Session.</summary>
    public void Attach(ChatTab chat, SessionTab session, InitiativeTab initiative, SceneTab scene, SettingsTab settings)
    {
        _chat = chat;
        _session = session;
        _initiative = initiative;
        _scene = scene;
        _settings = settings;
    }

    /// <summary>Opens the panel, expanded, on one tab.</summary>
    public void Show(PanelTab tab)
    {
        IsOpen = true;
        Select(tab);
        SetCollapsed(false);
    }

    public void Select(PanelTab tab)
    {
        if (Settings.RecordSelectedTab(tab))
        {
            _configurationStore.Save();
        }
    }

    public override void PreDraw()
    {
        var expandedName = _coordinator.InAHostedSession && _hosting.Current is { } campaign
            ? $"{BaseTitle} · {CampaignName.For(campaign, _hosting.Resumable)}###dmx-main"
            : $"{BaseTitle}###dmx-main";

        var baseFlags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse;
        if (Settings.PanelCollapsed)
        {
            // Its own ID, so the size Dalamud keeps for the panel is never overwritten by the rail's.
            WindowName = $"{BaseTitle}###dmx-rail";
            Flags = baseFlags | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize;
            SizeConstraints = null;
            Size = null;
        }
        else
        {
            WindowName = expandedName;
            Flags = baseFlags;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = MinimumSize, MaximumSize = new Vector2(float.MaxValue) };
            Size = FirstSize;
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        if (_moveTo is { } position)
        {
            ImGui.SetNextWindowPos(position, ImGuiCond.Always);
            _moveTo = null;
        }

        base.PreDraw();
    }

    public override void OnOpen() => Remember(true);

    public override void OnClose() => Remember(false);

    protected override void DrawContent()
    {
        _position = ImGui.GetWindowPos();

        if (Settings.PanelCollapsed)
        {
            DrawGrip();
            DrawRail(collapsed: true);
            return;
        }

        // The gap beside the buttons belongs to the rail, so a badge overhanging its button is not clipped.
        var railWidth = RailButton.Size + ImGui.GetStyle().ItemSpacing.X;
        using (var rail = ImRaii.Child(
            "##rail", new Vector2(railWidth, 0f), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (rail.Success)
            {
                DrawRail(collapsed: false);
            }
        }

        ImGui.SameLine(0f, 0f);
        using var tab = ImRaii.Child("##tab", Vector2.Zero, false);
        if (!tab.Success)
        {
            return;
        }

        // Recorded, so that starting the next session stays on Session, where its code is shown.
        Select(ShownTab);
        switch (ShownTab)
        {
            case PanelTab.Chat:
                _chat?.Draw();
                break;
            case PanelTab.Initiative:
                _initiative?.Draw();
                break;
            case PanelTab.Scene:
                _scene?.Draw();
                break;
            case PanelTab.Settings:
                _settings?.Draw();
                break;
            default:
                _session?.Draw();
                break;
        }
    }

    /// <summary>A handle to drag the collapsed panel by, as tall as the title bar it stands in for so the buttons stay put.</summary>
    private void DrawGrip()
    {
        float titleBarHeight;
        using (Fonts.Title.Push())
        {
            titleBarHeight = ImGui.GetFrameHeight();
        }

        var size = new Vector2(RailButton.Size, titleBarHeight - ImGui.GetStyle().ItemSpacing.Y);
        ImGui.InvisibleButton("##grip", size);
        var held = ImGui.IsItemActive();
        var colour = held || ImGui.IsItemHovered() ? Palette.Gold : Palette.RuleStrong;

        using (Fonts.Icon.Push())
        {
            var glyph = FontAwesomeIcon.GripLines.ToIconString();
            ImGui.GetWindowDrawList().AddText(
                ImGui.GetItemRectMin() + ((size - ImGui.CalcTextSize(glyph)) / 2f), ImGui.GetColorU32(colour), glyph);
        }

        if (held && !IsPinned)
        {
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        }
    }

    private void DrawRail(bool collapsed)
    {
        var selected = collapsed ? (PanelTab?)null : ShownTab;

        if (RailButton.Draw(Fonts, FontAwesomeIcon.Comments, "Chat", selected == PanelTab.Chat))
        {
            Show(PanelTab.Chat);
        }

        var waiting = _coordinator.InAHostedSession ? _coordinator.Admissions.Pending.Count : 0;
        if (RailButton.Draw(Fonts, FontAwesomeIcon.Users, "Session", selected == PanelTab.Session, waiting))
        {
            Show(PanelTab.Session);
        }

        // FontAwesome's free set has no crossed swords, so a fist stands for the fight.
        if (RailButton.Draw(Fonts, FontAwesomeIcon.FistRaised, "Initiative", selected == PanelTab.Initiative))
        {
            Show(PanelTab.Initiative);
        }

        if (_coordinator.InAHostedSession
            && RailButton.Draw(Fonts, FontAwesomeIcon.Dragon, "Scene", selected == PanelTab.Scene))
        {
            Show(PanelTab.Scene);
        }

        if (!collapsed)
        {
            var bottom = (2f * RailButton.Size) + (2f * ImGui.GetStyle().ItemSpacing.Y);
            var space = ImGui.GetContentRegionAvail().Y - bottom;
            if (space > 0f)
            {
                ImGui.Dummy(new Vector2(0f, space));
            }
        }

        if (RailButton.Draw(Fonts, FontAwesomeIcon.Cog, "Settings", selected == PanelTab.Settings))
        {
            Show(PanelTab.Settings);
        }

        if (collapsed)
        {
            if (RailButton.Draw(Fonts, FontAwesomeIcon.ChevronRight, "Expand", lit: false))
            {
                SetCollapsed(false);
            }
        }
        else if (RailButton.Draw(Fonts, FontAwesomeIcon.ChevronLeft, "Collapse to the rail", lit: false))
        {
            SetCollapsed(true);
        }
    }

    private void SetCollapsed(bool collapsed)
    {
        if (!Settings.RecordPanelCollapsed(collapsed))
        {
            return;
        }

        _configurationStore.Save();
        _moveTo = _position;
    }

    private void Remember(bool isOpen)
    {
        if (Settings.RecordMainWindowOpen(isOpen))
        {
            _configurationStore.Save();
        }
    }
}
