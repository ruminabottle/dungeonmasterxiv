using System;
using Dalamud.Bindings.ImGui;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>Shows a joiner the closing countdown and a Leave button, and offers the log to whoever left or ended the session.</summary>
internal sealed class SessionEndingView
{
    private readonly SessionCoordinator _coordinator;

    private readonly UiFonts _fonts;

    private readonly KeepOrLose _keepOrLose;

    private readonly DangerAction _leave = new();

    private SessionLogOffer? _offer;

    public SessionEndingView(SessionCoordinator coordinator, UiFonts fonts, KeepOrLose keepOrLose)
    {
        _coordinator = coordinator;
        _fonts = fonts;
        _keepOrLose = keepOrLose;
    }

    public void DrawLeaving(JoinAttempt join)
    {
        ArgumentNullException.ThrowIfNull(join);

        if (join.Phase != JoinPhase.Admitted)
        {
            return;
        }

        if (_leave.Draw("Leave session", "Yes, leave"))
        {
            OpenOffer();
            _coordinator.Membership.Leave();
        }
    }

    /// <summary>Takes the log as it stands; call it before the session ends, because ending clears it.</summary>
    public void OpenOffer() => _offer = _keepOrLose.Open();

    /// <summary>The closing countdown, shown wherever a person mid-conversation needs to see it.</summary>
    public void DrawClosingNotice()
    {
        if (_coordinator.Membership.Closing is { } closing)
        {
            Banner.Draw(
                _fonts,
                BannerKind.Warning,
                $"The DM has ended this session. It closes in {closing.RemainingAt(DateTimeOffset.UtcNow):mm\\:ss}");
        }
    }

    /// <summary>True while the offer is open; also lets it lapse, so it closes even when the stream does not draw it.</summary>
    public bool OfferIsOpen => _offer is { IsOpen: true } offer && !offer.ElapseTo(DateTimeOffset.UtcNow.UtcTicks);

    /// <summary>Draws the offer while it is open; returns true when it drew one.</summary>
    public bool DrawOffer()
    {
        if (_offer is not { IsOpen: true } offer)
        {
            return false;
        }

        var remaining = offer.RemainingAt(DateTimeOffset.UtcNow.UtcTicks);
        if (offer.ElapseTo(DateTimeOffset.UtcNow.UtcTicks))
        {
            return false;
        }

        using var card = Card.Begin(Palette.SurfaceRaised, Palette.Gold);
        ImGui.TextWrapped(
            offer.HasAnything
                ? $"Keep this session's log? {offer.LineCount} lines, {offer.Participants.Count} people. {remaining:mm\\:ss}"
                : $"This session recorded nothing to keep. {remaining:mm\\:ss}");

        if (ActionRow.Primary("Keep"))
        {
            SessionExport.Produce(offer, _keepOrLose.Export);
        }

        ImGui.SameLine();
        if (ActionRow.Secondary("Discard"))
        {
            offer.Decline();
        }

        return true;
    }
}
