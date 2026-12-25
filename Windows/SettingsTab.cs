using System;
using Dalamud.Bindings.ImGui;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The panel's Settings tab: display name, window restore, game chat alerts, NPCs, relay address, the policy link, and campaign and user storage.</summary>
internal sealed class SettingsTab
{
    private readonly UiFonts _fonts;
    private readonly ConfigurationStore _configurationStore;
    private readonly Func<DisplayName> _characterName;

    /// <summary>Why NPCs cannot be shown in this game version, or null while they can.</summary>
    private readonly Func<string?> _npcProblem;

    private readonly Func<Campaign?> _currentCampaign;
    private readonly Action<Campaign> _saveCampaign;

    private readonly RelinkMemoryView _relinkMemory;
    private readonly CampaignStorageView _campaignStorage;

    private static readonly string UnusableAliasWarning =
        $"This name cannot be used, so your character name will be sent instead. Names are limited "
        + $"to {DisplayName.MaxLength} characters and cannot contain line breaks or invisible "
        + "formatting characters.";

    private const string RelayPolicyUrl =
        "https://github.com/ruminabottle/dungeonmasterxiv/blob/main/RELAY-SERVICE-POLICY.md";

    private const string NameFieldIsFull =
        "This box is full and will not take any more. If you were still typing, the rest did not go "
        + "in - use a shorter name.";

    private const string NameNeedsACampaign =
        "A name is saved with a campaign, and no campaign is open. Until you open or create one, "
        + "others see you as your character name and this box cannot be changed.";

    private const string AlertLabel =
        "Tell me in game chat when a fight starts, when I'm next, and when it's my turn";

    private const string NpcLabel = "Show the NPCs my DM places in the world";

    private const string InvalidRelayWarning =
        "This is not a usable relay address. It must start with wss:// - or ws:// for a relay "
        + "running on this machine.";

    public SettingsTab(
        ConfigurationStore configurationStore,
        Func<DisplayName> characterName,
        Func<Campaign?> currentCampaign,
        Action<Campaign> saveCampaign,
        CampaignStorageView campaignStorage,
        Func<string?> npcProblem,
        UiFonts fonts)
    {
        _npcProblem = npcProblem;
        _fonts = fonts;
        _configurationStore = configurationStore;
        _characterName = characterName;
        _currentCampaign = currentCampaign;
        _saveCampaign = saveCampaign;
        _campaignStorage = campaignStorage;

        _relinkMemory = new RelinkMemoryView(
            () => _configurationStore.Configuration.Settings.Relink,
            _configurationStore.Save);
    }

    public void Draw()
    {
        var settings = _configurationStore.Configuration.Settings;

        Section.Heading(_fonts, "You");
        DrawDisplayNameSetting(settings);

        var restore = settings.RestoreWindowState;
        if (ImGui.Checkbox("Reopen the panel where I left it", ref restore))
        {
            settings.RestoreWindowState = restore;
            _configurationStore.Save();
        }

        DrawAlertSetting(settings);
        DrawNpcSetting(settings);

        Section.Heading(_fonts, "Connection");
        DrawRelaySetting(settings);

        if (ActionRow.Secondary("Relay and privacy"))
        {
            Dalamud.Utility.Util.OpenLink(RelayPolicyUrl);
        }

        Section.Heading(_fonts, "Campaigns");
        _campaignStorage.Draw();

        Section.Heading(_fonts, "Stored data");
        _relinkMemory.Draw();
    }

    private void DrawAlertSetting(PluginSettings settings)
    {
        var alerts = settings.GameChatAlerts;
        if (WrappedCheckbox("##game-chat-alerts", AlertLabel, ref alerts))
        {
            settings.GameChatAlerts = alerts;
            _configurationStore.Save();
        }
    }

    private void DrawNpcSetting(PluginSettings settings)
    {
        var show = settings.ShowNpcs;
        if (WrappedCheckbox("##show-npcs", NpcLabel, ref show))
        {
            settings.ShowNpcs = show;
            _configurationStore.Save();
        }

        if (show && _npcProblem() is { } problem)
        {
            Banner.Draw(_fonts, BannerKind.Warning, problem);
        }
    }

    /// <summary>A checkbox never wraps its own label, and some are wider than the smallest panel.</summary>
    private static bool WrappedCheckbox(string id, string label, ref bool ticked)
    {
        var changed = ImGui.Checkbox(id, ref ticked);
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextWrapped(label);
        if (ImGui.IsItemClicked())
        {
            ticked = !ticked;
            changed = true;
        }

        return changed;
    }

    private void DrawDisplayNameSetting(PluginSettings settings)
    {
        var characterName = _characterName();

        var campaign = _currentCampaign();
        var typed = DrawNameBox(campaign, settings.DisplayNameAlias, characterName);

        if (NameInputCapacity.IsFull(typed))
        {
            Banner.Draw(_fonts, BannerKind.Warning, NameFieldIsFull);
        }

        var effective = CampaignDisplayName.Or(campaign, characterName);
        ImGui.TextUnformatted($"Others see you as: {effective.Value}");

        var stored = CampaignDisplayName.Stored(campaign);
        if (stored.Length > 0 && !DisplayName.TryParse(stored, out _))
        {
            Banner.Draw(_fonts, BannerKind.Warning, UnusableAliasWarning);
        }
    }

    private string DrawNameBox(Campaign? campaign, string? carriedOverDefault, DisplayName characterName)
    {
        var noCampaign = campaign is null;

        var typed = CampaignDisplayName.ToPreFill(campaign, carriedOverDefault, characterName);

        FieldLabel.Draw(_fonts, "Name others see");

        if (noCampaign)
        {
            ImGui.BeginDisabled();
        }

        var edited = ImGui.InputText("##display-name", ref typed, DisplayName.MaxUtf8Bytes);

        if (noCampaign)
        {
            ImGui.EndDisabled();
            Banner.Draw(_fonts, BannerKind.Info, NameNeedsACampaign);
        }

        if (edited)
        {
            if (campaign is not null && CampaignDisplayName.RecordChosen(campaign, typed, characterName))
            {
                _saveCampaign(campaign);
            }
        }

        return typed;
    }

    private void DrawRelaySetting(PluginSettings settings)
    {
        var address = settings.RelayAddress;
        FieldLabel.Draw(_fonts, "Relay address");
        if (ImGui.InputText("##relay-address", ref address, 256))
        {
            settings.RelayAddress = address;
            _configurationStore.Save();
        }

        if (!RelayEndpoint.TryParse(settings.RelayAddress, out _))
        {
            Banner.Draw(_fonts, BannerKind.Danger, InvalidRelayWarning);
        }
    }
}
