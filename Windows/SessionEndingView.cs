using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>Shows a joiner the closing countdown and a Leave button, and offers the log to whoever left, ended or lost the session.</summary>
internal sealed class SessionEndingView
{
    private readonly SessionCoordinator _coordinator;

    private readonly UiFonts _fonts;

    private readonly KeepOrLose _keepOrLose;

    private readonly DangerAction _leave = new();

    private SessionLogOffer? _offer;

    /// <summary>Why the session ended without this player leaving; null when they left or ended it themselves.</summary>
    private SessionFailure? _endedBy;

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
    public void OpenOffer()
    {
        _offer = _keepOrLose.Open();
        _endedBy = null;
    }

    /// <summary>Offers a player the lines they received, with why the session ended; no offer when they received none.</summary>
    public void OpenOfferAfterTheSessionEnded()
    {
        var offer = _keepOrLose.Open();
        if (offer.HasAnything)
        {
            _offer = offer;
            _endedBy = _coordinator.Join.Failure;
        }
    }

    /// <summary>The closing countdown in words, or null while the session goes on.</summary>
    public string? ClosingLine => _coordinator.Membership.Closing is { } closing
        ? $"The DM has ended this session. It closes in {closing.RemainingAt(DateTimeOffset.UtcNow):mm\\:ss}"
        : null;

    /// <summary>The closing countdown, shown wherever a person mid-conversation needs to see it.</summary>
    public void DrawClosingNotice()
    {
        if (ClosingLine is { } line)
        {
            Banner.Draw(_fonts, BannerKind.Warning, line);
        }
    }

    /// <summary>True while the offer is open; also lets it lapse, so it closes even when the stream does not draw it.</summary>
    public bool OfferIsOpen => _offer is { IsOpen: true } offer && !offer.ElapseTo(DateTimeOffset.UtcNow.UtcTicks);

    /// <summary>Draws the offer while it is open, below why the session ended; returns true when it drew one.</summary>
    public bool DrawOffer()
    {
        if (_offer is not { IsOpen: true } offer)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow.UtcTicks;
        if (offer.ElapseTo(now))
        {
            return false;
        }

        if (_endedBy is { } endedBy)
        {
            if (endedBy == SessionFailure.None)
            {
                Banner.Draw(_fonts, BannerKind.Info, "The DM ended this session.");
            }
            else
            {
                Banner.Draw(_fonts, BannerKind.Danger, SessionFailureMessage.For(endedBy));
            }
        }

        // Scrolled out of view in the stream does not count as shown.
        if (ImGui.IsRectVisible(new Vector2(1f, ImGui.GetTextLineHeight())))
        {
            offer.Shown(now);
        }

        var remaining = offer.RemainingAt(now);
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
