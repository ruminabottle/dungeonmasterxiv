using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The panel's Session tab: how to host or join, the code, who is at the table, and join requests.</summary>
internal sealed class SessionTab
{
    private const string UsualCodeTakenNotice =
        "Your usual code is in use, so this session has a new one. Your campaign is unaffected - share the new code.";

    private readonly SessionCoordinator _coordinator;

    private readonly UiFonts _fonts;

    private readonly HostingCampaign _hosting;

    private readonly CampaignSaver _campaignSaver;

    /// <summary>Why this player does not see the DM's NPCs, or null when they do.</summary>
    private readonly Func<string?> _whyNoNpcs;

    private readonly HostCampaignPicker _campaignPicker;

    private readonly AdmissionPromptView _admissionPrompts;

    private readonly JoinFlowView _joinFlow;

    private readonly AudienceChoice _audience;

    private readonly Action _showChat;

    private readonly DangerAction _endSession = new();

    /// <summary>Below this width the Host and Join paths stack instead of sitting side by side.</summary>
    private const float SideBySideWidth = 560f;

    public SessionTab(
        SessionCoordinator coordinator,
        UiFonts fonts,
        HostingCampaign hosting,
        CampaignSaver campaignSaver,
        Func<string?> whyNoNpcs,
        JoinFlowView joinFlow,
        AudienceChoice audience,
        Action showChat)
    {
        _coordinator = coordinator;
        _fonts = fonts;
        _hosting = hosting;
        _campaignSaver = campaignSaver;
        _whyNoNpcs = whyNoNpcs;
        _joinFlow = joinFlow;
        _audience = audience;
        _showChat = showChat;
        _admissionPrompts = new AdmissionPromptView(coordinator, fonts);
        _campaignPicker = new HostCampaignPicker(hosting, fonts);
    }

    public void Draw()
    {
        _joinFlow.DrawSessionBanners();

        if (_coordinator.InAHostedSession)
        {
            DrawHosting();
        }
        else if (_joinFlow.IsActive)
        {
            _joinFlow.DrawStatus();
            DrawPeople(host: false);
            if (_coordinator.CurrentSceneView.Npcs.Count > 0 && _whyNoNpcs() is { } why)
            {
                Banner.Draw(_fonts, BannerKind.Info, why);
            }
        }
        else
        {
            DrawNotInASession();
        }

        _admissionPrompts.Draw();
    }

    private void DrawNotInASession()
    {
        if (_joinFlow.OfferIsOpen)
        {
            _joinFlow.DrawOffer();
            return;
        }

        if (_coordinator.Host.Failure != SessionFailure.None)
        {
            Banner.Draw(_fonts, BannerKind.Danger, SessionFailureMessage.For(_coordinator.Host.Failure));
        }

        EmptyState.Draw(_fonts, "No session yet", "Start one as the DM, or join one with the code your DM gives you.");

        var sideBySide = ImGui.GetContentRegionAvail().X >= SideBySideWidth * ImGuiHelpers.GlobalScale;
        if (sideBySide)
        {
            DrawPathsSideBySide();
        }
        else
        {
            DrawHostPath();
            DrawJoinPath();
        }

        _joinFlow.DrawProblems();
    }

    private void DrawPathsSideBySide()
    {
        using var table = ImRaii.Table("##paths", 2, ImGuiTableFlags.SizingStretchSame);
        if (!table.Success)
        {
            DrawHostPath();
            DrawJoinPath();
            return;
        }

        ImGui.TableNextColumn();
        DrawHostPath();
        ImGui.TableNextColumn();
        DrawJoinPath();
    }

    private void DrawHostPath()
    {
        Section.Heading(_fonts, "Host");
        _campaignPicker.Draw();
        if (ActionRow.Primary("Start session"))
        {
            var campaign = _hosting.StartFor();
            _coordinator.StartHosting(_hosting.UsualCode);
            _campaignSaver.HostingStarted(campaign);
        }
    }

    private void DrawJoinPath()
    {
        Section.Heading(_fonts, "Join");
        _joinFlow.DrawForm();
    }

    private void DrawHosting()
    {
        var host = _coordinator.Host;

        if (host.Phase == HostingPhase.Registering)
        {
            Banner.Draw(_fonts, BannerKind.Info, "Hosting: registering with the relay");
            return;
        }

        if (host.UsualCodeTaken && Banner.Draw(_fonts, BannerKind.Warning, UsualCodeTakenNotice, "I have told them"))
        {
            host.AcknowledgeCodeChange();
        }

        if (host.Code is { } code)
        {
            CodeDisplay.Draw(_fonts, code);
        }

        DrawPeople(host: true);
        DrawReturningPlayers();

        ImGui.Dummy(new Vector2(0f, Metrics.Step * 4f));
        if (_endSession.Draw("End session", "Yes, end it for everyone"))
        {
            _joinFlow.OpenOffer();
            _coordinator.StopHosting(DateTimeOffset.UtcNow);
            _hosting.Ended();
        }
    }

    private void DrawPeople(bool host)
    {
        var roster = _coordinator.CurrentRoster;
        if (!Section.Collapsible(_fonts, $"At the table · {roster.Count}###table"))
        {
            return;
        }

        foreach (var entry in roster)
        {
            var away = host
                && PeerCode.TryParse(entry.PeerCode, out var peer)
                && _coordinator.Drops.WhenDropped(peer) is not null;
            RosterRow.Draw(_fonts, new SpeakerName(DisplayName.OrNone(entry.DisplayName).Value, entry.Role), away);

            if (host && entry.Role == SessionRole.Player)
            {
                var name = DisplayName.OrNone(entry.DisplayName).Value;
                var ready = PeerCode.TryParse(entry.PeerCode, out var code) && _coordinator.Audience.SupportsAudiences(code);
                ImGui.SameLine();
                using (ImRaii.Disabled(!ready))
                {
                    if (RailButton.Draw(_fonts, FontAwesomeIcon.User, $"Message {name} privately", lit: false))
                    {
                        _audience.Sync(_coordinator.SessionStarts);
                        _audience.ChoosePlayer(entry.PeerCode);
                        _showChat();
                    }
                }

                if (!ready && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    ImGui.SetTooltip(AudienceRow.NeedsUpdating(name));
                }
            }
        }
    }

    private void DrawReturningPlayers()
    {
        Section.Heading(_fonts, "Returning players");

        var letIn = _hosting.LetsReturningPlayersIn;
        if (ImGui.RadioButton("Ask me each time", !letIn))
        {
            _hosting.SetReturningPlayers(false);
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Let them straight in", letIn))
        {
            _hosting.SetReturningPlayers(true);
        }
    }
}
