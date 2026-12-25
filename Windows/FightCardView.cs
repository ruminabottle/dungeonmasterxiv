using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Rolls;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The spotlight card: who is acting and who is next, with the buttons that move the fight on.</summary>
internal sealed class FightCardView
{
    private const string NotSent = "Couldn't send that. You're not in the session.";

    private readonly SessionCoordinator _coordinator;

    private readonly UiFonts _fonts;

    private readonly IDieRoller _dice;

    private readonly InitiativeBonus _bonus;

    private readonly PressGuard<(Guid Turn, int MenuChoices)> _nextGuard = new();

    private readonly PressGuard<(int TimesBack, int MenuChoices)> _backGuard = new();

    private readonly PressGuard<(Guid? Turn, Guid? ComeIn, int CanComeIn, int ComeInChoices)> _playerGuard = new();

    private readonly PressGuard<Guid?> _rollGuard = new();

    /// <summary>During the fight the DM's roll buttons come and go, so one can turn up under a double click on another.</summary>
    private readonly PressGuard<(FightPhase? Phase, bool Monsters, bool Anyone, int MenuChoices)> _dmRollGuard = new();

    private TimeSpan _now;

    private int _timesBack;

    /// <summary>Rises each time the list of who comes in closes on a choice, uncovering the buttons under it.</summary>
    private int _comeInChoices;

    private AskedOfFight? _asked;

    private int _breaks;

    /// <summary>The view a request could not be sent from; the reason shows until the view changes.</summary>
    private FightView? _notSentFrom;

    public FightCardView(SessionCoordinator coordinator, UiFonts fonts, IDieRoller dice, InitiativeBonus bonus)
    {
        _coordinator = coordinator;
        _fonts = fonts;
        _dice = dice;
        _bonus = bonus;
    }

    /// <summary>Notes when turns begin, and drops what this player asked for once their view shows it. Runs even when the tab is not shown.</summary>
    public void Follow(IReadOnlyFight? fight, FightView view, int menuChoices, TimeSpan now)
    {
        _now = now;
        _nextGuard.Watch((fight?.TurnId ?? Guid.Empty, menuChoices), now);
        _backGuard.Watch((_timesBack, menuChoices), now);
        _dmRollGuard.Watch(
            (fight?.Phase,
                fight is not null && FightText.AnyoneToRollFor(fight, monstersOnly: true),
                fight is not null && FightText.AnyPlayerToRollFor(fight),
                menuChoices),
            now);
        var canComeIn = FightText.CanComeIn(view);
        _playerGuard.Watch((view.TurnId, canComeIn.FirstOrDefault()?.Id, canComeIn.Count, _comeInChoices), now);
        _rollGuard.Watch(FightText.ToRoll(view)?.Id, now);

        // What was asked just before a break may be lost, so the player is not left waiting for it.
        if (_breaks != _coordinator.Breaks || (_asked is { } asked && !FightText.IsPending(asked, view)))
        {
            _breaks = _coordinator.Breaks;
            _asked = null;
        }

        if (_notSentFrom is { } from && from != view)
        {
            _notSentFrom = null;
        }
    }

    public void DrawForDm(IReadOnlyFight fight)
    {
        using var card = Card.Begin(Palette.SurfaceRaised, Palette.Gold);
        DrawStatus(FightText.DmStatus(fight));
        DrawHeadline(FightText.DmHeadline(fight));

        var host = _coordinator.Fight;
        var row = WrappingRow.Within(Card.InnerWidth());
        if (fight.Phase == FightPhase.Setup)
        {
            DrawRolls(ref row, fight);
            if (row.Button("Start fight", primary: true, unavailable: fight.Combatants.Count > 0 ? null : "Add someone first"))
            {
                host.Start();
            }

            return;
        }

        var back = row.Button("‹ Back", unavailable: fight.CanGoBack ? null : "No earlier turn to go back to");
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(FightText.BackTo(fight));
        }

        if (back && _backGuard.Allows(_now))
        {
            host.Back();
            _timesBack++;
        }

        if (row.Button("Next turn ›", primary: true, unavailable: fight.NextId is null ? "Nobody can act" : null)
            && _nextGuard.Allows(_now))
        {
            host.Next();
        }

        DrawRolls(ref row, fight);
        DrawNext(row, FightText.DmNext(fight));
        if (host.JustRestored)
        {
            using var meta = _fonts.Meta.Push();
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Warning);
            ImGui.TextWrapped("Check whose turn it is. After a crash, the last couple of seconds may be missing.");
            ImGui.PopStyleColor();
        }
    }

    /// <summary>The DM's roll buttons: always there in setup, and during the fight only while each has something of its own to do.</summary>
    private void DrawRolls(ref WrappingRow row, IReadOnlyFight fight)
    {
        var monsters = FightText.AnyoneToRollFor(fight, monstersOnly: true);
        var anyone = FightText.AnyoneToRollFor(fight, monstersOnly: false);
        var setup = fight.Phase == FightPhase.Setup;
        if ((setup || monsters)
            && row.Button("Roll monsters", unavailable: monsters ? null : "No monsters left to roll for")
            && (setup || _dmRollGuard.Allows(_now)))
        {
            _coordinator.Fight.RollMonsters();
        }

        if ((setup || FightText.AnyPlayerToRollFor(fight))
            && row.Button("Roll everyone left", unavailable: anyone ? null : "Everyone has a number")
            && (setup || _dmRollGuard.Allows(_now)))
        {
            _coordinator.Fight.RollEveryoneLeft();
        }
    }

    public void DrawForPlayer(FightView view)
    {
        using var card = Card.Begin(Palette.SurfaceRaised, Palette.Gold);
        var canAsk = _coordinator.CanRequestFight;
        DrawStatus(FightText.PlayerStatus(view, canAsk ? _asked : null));
        DrawHeadline(FightText.PlayerHeadline(view));
        if (!canAsk)
        {
            return;
        }

        var toRoll = FightText.ToRoll(view);
        if (view.Phase == FightViewPhase.Running)
        {
            DrawTurnButtons(view);
            if (toRoll is not null)
            {
                DrawRoll(toRoll, new NamedLine(string.Empty, toRoll.Name, " hasn't rolled. Your bonus"));
            }
        }
        else if (toRoll is not null)
        {
            DrawRoll(toRoll, "Your bonus");
        }

        if (_notSentFrom is not null)
        {
            using var meta = _fonts.Meta.Push();
            FittedText.Draw(NotSent, Card.InnerWidth(), Palette.Danger);
        }
    }

    private void DrawTurnButtons(FightView view)
    {
        var acting = FightText.Find(view, view.ActingId) is { Yours: true } yours ? yours : null;
        var deferring = FightText.CanComeIn(view);
        var row = WrappingRow.Within(Card.InnerWidth());

        if (acting is not null)
        {
            if (row.Button("Defer") && _playerGuard.Allows(_now))
            {
                Ask(view, FightRequestKind.Defer, acting.Id);
            }

            if (row.Button("End my turn", primary: true) && _playerGuard.Allows(_now))
            {
                Ask(view, FightRequestKind.EndTurn, acting.Id);
            }
        }

        if (deferring.Count > 0)
        {
            DrawComeIn(ref row, view, deferring);
        }

        var next = FightText.PlayerNext(view);
        if (acting is null && deferring.Count == 0)
        {
            if (next != string.Empty)
            {
                DrawMuted(next, Card.InnerWidth());
            }

            return;
        }

        DrawNext(row, next);
        if (acting is null)
        {
            DrawMuted("If you wait, you go at the end of the round", Card.InnerWidth());
        }
    }

    /// <summary>One button however many are deferring, so the card stays the same height.</summary>
    private void DrawComeIn(ref WrappingRow row, FightView view, List<FightViewRow> deferring)
    {
        if (deferring.Count == 1)
        {
            var padding = 2f * ImGui.GetStyle().FramePadding.X;
            var label = FightText.OwnsSeveral(view)
                ? FittedText.Fit(new NamedLine("Take ", deferring[0].Name, "'s turn next"), Card.InnerWidth() - padding)
                : "Take my turn next";
            if (row.Button($"{label}###come-in", primary: true) && _playerGuard.Allows(_now))
            {
                Ask(view, FightRequestKind.TakeTurnNext, deferring[0].Id);
            }

            return;
        }

        if (row.Button("Take a turn next", primary: true) && _playerGuard.Allows(_now))
        {
            ImGui.OpenPopup("##come-in-who");
        }

        using var popup = ImRaii.Popup("##come-in-who");
        if (!popup.Success)
        {
            return;
        }

        foreach (var combatant in deferring)
        {
            if (ImGui.Selectable($"{combatant.Name}##{combatant.Id}"))
            {
                _comeInChoices++;
                Ask(view, FightRequestKind.TakeTurnNext, combatant.Id);
            }
        }
    }

    private void DrawRoll(FightViewRow combatant, NamedLine label)
    {
        using (_fonts.Meta.Push())
        {
            FittedText.Draw(label, Card.InnerWidth(), Palette.TextMuted);
        }

        _bonus.Draw();
        ImGui.SameLine();
        if (_bonus.Value is not { } bonus)
        {
            ActionRow.Unavailable("Roll###roll", FightText.BonusRange);
        }
        else if (ActionRow.Primary($"Roll {InitiativeRoll.Expression(bonus)}###roll") && _rollGuard.Allows(_now))
        {
            Ask(_coordinator.CurrentFightView, FightRequestKind.Roll, combatant.Id, InitiativeRoll.Make(_dice, bonus));
        }
    }

    private void Ask(FightView view, FightRequestKind kind, Guid combatant, SharedRoll? roll = null)
    {
        var turn = kind == FightRequestKind.Roll ? null : view.TurnId;
        var sent = _coordinator.RequestFight(new FightRequest(kind, combatant, turn, roll));
        _asked = sent ? new AskedOfFight(kind, combatant, view.TurnId) : null;
        _notSentFrom = sent ? null : view;
    }

    private void DrawStatus(string status) => DrawMuted(status, Card.InnerWidth());

    private void DrawMuted(NamedLine line, float width)
    {
        using var meta = _fonts.Meta.Push();
        FittedText.Draw(line, width, Palette.TextMuted);
    }

    /// <summary>Who is next, beside the buttons when a useful part of the name fits there, otherwise below them.</summary>
    private void DrawNext(WrappingRow row, NamedLine next)
    {
        var text = next.ToString();
        if (text.Length == 0)
        {
            return;
        }

        using var meta = _fonts.Meta.Push();
        var needs = ImGui.CalcTextSize(text).X;
        var beside = row.Beside;
        if (beside < MathF.Min(needs, 30f * Metrics.Step))
        {
            FittedText.Draw(next, Card.InnerWidth(), Palette.TextMuted);
            return;
        }

        ImGui.SameLine();
        FittedText.Draw(next, beside, Palette.TextMuted);
    }

    /// <summary>The big line. It steps down a size before it cuts a name, and uses Axis for letters Cinzel lacks.</summary>
    private void DrawHeadline(NamedLine line)
    {
        var text = line.ToString();
        var width = Card.InnerWidth();
        using (_fonts.ForHeading(_fonts.Code, text).Push())
        {
            if (ImGui.CalcTextSize(text).X <= width)
            {
                FittedText.Draw(line, width, Palette.GoldBright);
                return;
            }
        }

        using var smaller = _fonts.ForHeading(_fonts.Title, text).Push();
        FittedText.Draw(line, width, Palette.GoldBright);
    }
}
