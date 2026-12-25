using System;
using System.IO;
using System.Linq;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using DungeonMasterXIV.Services;
using DungeonMasterXIV.Transport;
using DungeonMasterXIV.Windows;
using DungeonMasterXIV.Windows.Ui;

namespace DungeonMasterXIV;

/// <summary>The Dalamud plugin entry point: builds services and windows, registers commands, and unwinds them.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/dmx";

    private readonly TeardownSequence _unwind = new();

    private readonly IPluginLog _log;
    private readonly ConfigurationStore _configurationStore;
    private readonly CampaignStore _campaignStore;
    private readonly WindowSystem _windowSystem;
    private readonly UiFonts _fonts;
    private readonly PanelWindow _panel;
    private readonly WebSocketSessionTransport _relayTransport;
    private readonly SessionCoordinator _sessionCoordinator;
    private readonly HostingCampaign _hostingCampaign;
    private readonly CampaignSaver _campaignSaver;
    private readonly JoinFlowView _joinFlow;
    private readonly InitiativeTab _initiativeTab;
    private readonly SceneTab _sceneTab;
    private readonly GamePlace _place;
    private readonly WorldNpcs _worldNpcs;
    private readonly NpcGrab _npcGrab;
    private readonly CommandDispatcher _commandDispatcher;
    private readonly TurnAlerts _turnAlerts = new();
    private readonly GameChatAlerts _gameChatAlerts;
    private Guid? _rememberedAs;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IPluginLog log,
        IFramework framework,
        IObjectTable objects,
        IChatGui chat,
        ITargetManager targets,
        IClientState clientState,
        ICondition condition,
        IGameGui gameGui,
        IKeyState keys,
        IDataManager data)
    {
        _log = log;
        _gameChatAlerts = new GameChatAlerts(chat, log);

        _configurationStore = new ConfigurationStore(pluginInterface, log);
        var campaignLog = new CampaignStoreLog(log);
        _campaignStore = new CampaignStore(new CampaignFileArchive(pluginInterface.ConfigDirectory), campaignLog);
        _windowSystem = new WindowSystem("DungeonMasterXIV");
        _fonts = new UiFonts(
            pluginInterface.UiBuilder,
            Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, "Data", "Fonts"),
            log);

        var characterName = new LocalCharacterName(objects).Current;

        _hostingCampaign = new HostingCampaign(_campaignStore);
        var sessionLog = new SessionTransportLog(log);
        _relayTransport = new WebSocketSessionTransport(sessionLog);
        _sessionCoordinator = new SessionCoordinator(
            _relayTransport,
            () => _configurationStore.Configuration.Settings.RelayAddress,
            _configurationStore.Configuration.Settings.InterruptionWindowOrDefault(),
            log: sessionLog,
            capabilities: new SessionCapabilities(
                HostDisplayName: NameWeSendAs(characterName),
                MintParticipant: label => _hostingCampaign.Current is { } campaign
                    ? _campaignStore.AddParticipant(campaign.CampaignId, label.Value)?.ParticipantId
                    : null,
                ResolveRelink: claimed => CampaignRelink.Resolve(_hostingCampaign.Current, claimed),
                LetReturningPlayersIn: () => _hostingCampaign.LetsReturningPlayersIn));
        _campaignSaver = new CampaignSaver(_campaignStore, _sessionCoordinator.Fight, _sessionCoordinator.Scene, campaignLog);
        _panel = new PanelWindow(_configurationStore, _sessionCoordinator, _hostingCampaign, _fonts, log);
        _joinFlow = new JoinFlowView(
            _sessionCoordinator,
            _fonts,
            NameWeSendAs(characterName),
            () => _configurationStore.Configuration.Settings.Relink,
            SessionEndChoiceFor(pluginInterface.ConfigDirectory));
        _place = new GamePlace(objects, targets, clientState, condition, data, log);
        var monsters = new MonsterCatalog(
            data,
            Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, "Data", "Monsters", "monsters.csv"),
            _configurationStore.Configuration.Settings.KnownMonsters,
            log);
        _worldNpcs = new WorldNpcs(framework, gameGui, monsters.Known, log);
        _npcGrab = new NpcGrab(_sessionCoordinator.Scene, _place, gameGui, keys, _fonts);
        _sceneTab = new SceneTab(_sessionCoordinator, _fonts, _configurationStore, monsters, _place, _worldNpcs, _npcGrab, () => _panel.Select(PanelTab.Initiative));
        var audience = new AudienceChoice();
        _initiativeTab = new InitiativeTab(
            _sessionCoordinator,
            _fonts,
            _joinFlow,
            () => _panel.Select(PanelTab.Session),
            combatant =>
            {
                _sceneTab.GiveBodyTo(combatant);
                _panel.Select(PanelTab.Scene);
            });
        _panel.Attach(
            new ChatTab(_sessionCoordinator, _fonts, NameWeSendAs(characterName), _joinFlow, () => _panel.Select(PanelTab.Session), audience),
            new SessionTab(_sessionCoordinator, _fonts, _hostingCampaign, _campaignSaver, WhyNoNpcs, _joinFlow, audience, () => _panel.Select(PanelTab.Chat)),
            _initiativeTab,
            _sceneTab,
            SettingsTabFor(characterName, pluginInterface.ConfigDirectory));
        _commandDispatcher = new CommandDispatcher(_panel.Toggle, OpenSettingsTab);

        try
        {
            Register(pluginInterface, commandManager, framework);
        }
        catch
        {
            Unwind();
            throw;
        }

        _log.Information("Dungeon Master XIV loaded.");
    }

    private Func<DisplayName> NameWeSendAs(Func<DisplayName> characterName) =>
        () => CampaignDisplayName.Or(_hostingCampaign.Current, characterName());

    private SettingsTab SettingsTabFor(Func<DisplayName> characterName, DirectoryInfo configDirectory)
    {
        var retainedLogs = new RetainedLogStore(
            new RetainedLogFileArchive(Path.Combine(configDirectory.FullName, "logs")));

        return new SettingsTab(
            _configurationStore,
            characterName,
            () => _hostingCampaign.Current,
            _campaignStore.Save,
            new CampaignStorageView(_campaignStore, new CampaignDeletion(_campaignStore, retainedLogs, _hostingCampaign)),
            () => _worldNpcs.Problem,
            _fonts);
    }

    private KeepOrLose SessionEndChoiceFor(DirectoryInfo configDirectory) =>
        new(
            KeepOrLoseTheSessionLog,
            new SessionExportFileDestination(Path.Combine(configDirectory.FullName, "exports")));

    private SessionLogOffer KeepOrLoseTheSessionLog()
    {
        var entries = _sessionCoordinator.InAHostedSession
            ? StreamLogProjection.From(_sessionCoordinator.Recorded)
            : StreamLogProjection.From(_sessionCoordinator.Received);

        return new SessionLogOffer(
            new RetainedLog(Guid.Empty, DateTimeOffset.UtcNow.UtcTicks, entries),
            TimeSpan.FromSeconds(60));
    }

    public void Dispose()
    {
        Unwind();
        _log.Information("Dungeon Master XIV unloaded.");
    }

    private void Register(IDalamudPluginInterface pluginInterface, ICommandManager commandManager, IFramework framework)
    {
        _unwind.Push("session warm-up", SessionWarmUp.Start(new SessionTransportLog(_log)).Stop);

        _unwind.Push("fonts", _fonts.Dispose);

        _windowSystem.AddWindow(_panel);
        _unwind.Push("panel window", () => _windowSystem.RemoveWindow(_panel));

        _unwind.Push("session and relay connection", () =>
        {
            _sessionCoordinator.EndSessionForTeardown(DateTimeOffset.UtcNow);
            _relayTransport.Dispose();
        });
        _unwind.Push("unsaved fight and scene", _campaignSaver.SaveNow);

        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggle the Dungeon Master XIV panel. \"/dmx settings\" opens its Settings tab.",
        });
        _unwind.Push("/dmx command", () => commandManager.RemoveHandler(CommandName));

        pluginInterface.UiBuilder.Draw += _windowSystem.Draw;
        _unwind.Push("draw handler", () => pluginInterface.UiBuilder.Draw -= _windowSystem.Draw);

        pluginInterface.UiBuilder.OpenMainUi += _panel.Toggle;
        _unwind.Push("main UI handler", () => pluginInterface.UiBuilder.OpenMainUi -= _panel.Toggle);

        pluginInterface.UiBuilder.OpenConfigUi += OpenSettingsTab;
        _unwind.Push("config UI handler", () => pluginInterface.UiBuilder.OpenConfigUi -= OpenSettingsTab);

        _unwind.Push("NPCs in the world", _worldNpcs.Dispose);

        pluginInterface.UiBuilder.Draw += _worldNpcs.DrawNames;
        _unwind.Push("NPC names", () => pluginInterface.UiBuilder.Draw -= _worldNpcs.DrawNames);

        pluginInterface.UiBuilder.Draw += _npcGrab.Draw;
        _unwind.Push("NPC grab", () => pluginInterface.UiBuilder.Draw -= _npcGrab.Draw);

        framework.Update += ShowNpcs;
        _unwind.Push("NPC update handler", () => framework.Update -= ShowNpcs);

        framework.Update += OnFrameworkUpdate;
        _unwind.Push("framework update handler", () => framework.Update -= OnFrameworkUpdate);
    }

    private void Unwind() => _unwind.UnwindAll(
        (step, exception) => _log.Error(
            exception,
            "Teardown step '{Step}' failed. The remaining steps still ran; the plugin is fully unwound.",
            step));

    private void OnCommand(string command, string arguments) => _commandDispatcher.Execute(arguments);

    private void OpenSettingsTab() => _panel.Show(PanelTab.Settings);

    private void OnFrameworkUpdate(IFramework framework)
    {
        _sessionCoordinator.Tick(framework.UpdateDelta, DateTimeOffset.UtcNow);
        if (_sessionCoordinator.MembershipJustEnded)
        {
            _joinFlow.OpenOfferAfterTheSessionEnded();
        }

        GiveAlertsDue();
        _campaignSaver.Tick(framework.UpdateDelta);
        _hostingCampaign.Follow(_sessionCoordinator.InAHostedSession);
        _initiativeTab.Follow();
        if (_sessionCoordinator.Host is { Phase: HostingPhase.Hosting, Code: { } acceptedCode })
        {
            _hostingCampaign.CodeAccepted(acceptedCode);
        }

        RememberWhoWeAre();
        _sceneTab.Follow(_sessionCoordinator.InAHostedSession);
        _npcGrab.Tick(framework.UpdateDelta);
    }

    private string? WhyNoNpcs() =>
        !_configurationStore.Configuration.Settings.ShowNpcs
            ? "Your DM has placed NPCs in the world. You have them turned off in Settings."
            : _worldNpcs.Problem;

    /// <summary>Has a tick of its own, so that a failure elsewhere in the plugin never leaves NPCs out in a duty or cutscene.</summary>
    private void ShowNpcs(IFramework framework)
    {
        var hosting = _sessionCoordinator.InAHostedSession;
        var npcs = hosting ? _sessionCoordinator.Scene.Npcs.Where(npc => !npc.Down).ToList()
            : _configurationStore.Configuration.Settings.ShowNpcs ? _sessionCoordinator.CurrentSceneView.Npcs
            : [];
        var acting = hosting
            ? _sessionCoordinator.Fight.Current is { Phase: FightPhase.Running } fight ? fight.ActingId : null
            : _sessionCoordinator.CurrentFightView.ActingId;
        Place? here = null;
        try
        {
            here = npcs.Count > 0 && _place.Blocked is null ? _place.Current : null;
        }
        finally
        {
            _worldNpcs.Show(npcs, here, acting, framework.UpdateDelta);
        }
    }

    // Heard even when switched off, so that switching it on does not bring up what has passed.
    private void GiveAlertsDue()
    {
        if (_turnAlerts.Hear(_sessionCoordinator.CurrentFightView) is { } alert
            && _configurationStore.Configuration.Settings.GameChatAlerts)
        {
            _gameChatAlerts.Give(alert);
        }
    }

    private void RememberWhoWeAre()
    {
        var join = _sessionCoordinator.Join;

        if (join.Phase != JoinPhase.Admitted
            || join.ParticipantId is not { } participantId
            || join.Code is not { } code)
        {
            _rememberedAs = null;
            return;
        }

        // Once per admission, so each one counts as one use.
        if (_rememberedAs == participantId)
        {
            return;
        }

        _rememberedAs = participantId;
        if (_configurationStore.Configuration.Settings.Relink.Remember(code, participantId))
        {
            _configurationStore.Save();
        }
    }
}
