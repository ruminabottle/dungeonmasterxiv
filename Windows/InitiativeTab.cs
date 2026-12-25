using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Rolls;
using DungeonMasterXIV.Windows.Ui;
using DungeonMasterXIV.Windows.Ui.Components;

namespace DungeonMasterXIV.Windows;

/// <summary>The panel's Initiative tab: the spotlight card, the turn order below it, and the DM's controls under that.</summary>
internal sealed class InitiativeTab
{
    private readonly SessionCoordinator _coordinator;

    private readonly UiFonts _fonts;

    private readonly JoinFlowView _joinFlow;

    private readonly Action _showSession;

    private readonly InitiativeBonus _bonus = new();

    private readonly FightCardView _card;

    private readonly FightSetupView _setup;

    private readonly CombatantMenu _menu;

    /// <summary>Holds back Reveal and "Yes, remove", which can turn up under a menu that has just closed or a row that has moved.</summary>
    private readonly PressGuard<(int MenuChoices, Guid? Revealing)> _uncoveredGuard = new();

    /// <summary>How long Reveal waits for its second press.</summary>
    private static readonly TimeSpan RevealWait = TimeSpan.FromSeconds(3);

    private TimeSpan _now;

    /// <summary>The combatant whose Reveal was pressed once, and when.</summary>
    private (Guid Id, TimeSpan At)? _revealing;

    /// <summary>The combatant last marked defeated or not from its row, so that a double click does not undo itself.</summary>
    private (Guid Id, TimeSpan At)? _defeated;

    /// <summary>The turn that the list last scrolled to.</summary>
    private Guid? _scrolledTo;

    private IReadOnlyFight? _fight;

    private FightPhase? _phase;

    /// <summary>Whether the add form is open, or null while nobody has chosen: open in setup, closed after.</summary>
    private bool? _adding;

    private bool _confirmingEnd;

    private Guid? _confirmingRemoval;

    /// <summary>How tall the DM's controls were last frame; the list takes the rest.</summary>
    private float _controlsHeight;

    public InitiativeTab(SessionCoordinator coordinator, UiFonts fonts, JoinFlowView joinFlow, Action showSession, Action<Guid> giveBody)
    {
        _coordinator = coordinator;
        _fonts = fonts;
        _joinFlow = joinFlow;
        _showSession = showSession;
        _card = new FightCardView(coordinator, fonts, new SystemDieRoller(), _bonus);
        _setup = new FightSetupView(coordinator.Fight, fonts);
        _menu = new CombatantMenu(coordinator.Fight, coordinator.Scene, fonts, Remove, giveBody);
    }

    /// <summary>Drops what belonged to an earlier fight, turn or session. Runs every tick, shown or not.</summary>
    public void Follow()
    {
        _bonus.Sync(_coordinator.SessionStarts);

        var fight = _coordinator.Fight.Current;
        _now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _card.Follow(fight, _coordinator.CurrentFightView, _menu.Choices, _now);
        if (_revealing is { } asked
            && (_now - asked.At >= RevealWait || fight is null || FightText.Find(fight, asked.Id) is not { Hidden: true }))
        {
            _revealing = null;
        }

        _uncoveredGuard.Watch((_menu.Choices, _revealing?.Id), _now);

        if (!ReferenceEquals(fight, _fight))
        {
            _fight = fight;
            _phase = null;
            _setup.Reset();
        }

        if (fight?.Phase != _phase)
        {
            _phase = fight?.Phase;
            _adding = null;
            _setup.ForgetRefusal();
            CancelConfirmation();
        }

        if (_confirmingRemoval is { } id && (fight is null || FightText.Find(fight, id) is null))
        {
            _confirmingRemoval = null;
        }
    }

    public void Draw()
    {
        Follow();
        DrawSessionLine();

        if (_coordinator.InAHostedSession)
        {
            if (_coordinator.Fight.Current is { } fight)
            {
                DrawForDm(fight);
            }
            else if (EmptyState.Draw(_fonts, "No fight yet", "Everyone at the table is added when you start one.", "New fight"))
            {
                _coordinator.Fight.New();
            }

            return;
        }

        if (!_coordinator.InASession)
        {
            if (EmptyState.Draw(_fonts, "No session yet", "Host or join a session to run a fight.", "Go to Session"))
            {
                _showSession();
            }

            return;
        }

        var view = _coordinator.CurrentFightView;
        if (view.Phase == FightViewPhase.None)
        {
            EmptyState.Draw(
                _fonts,
                "No fight right now",
                _coordinator.HostLacksFights
                    ? "Your DM's plugin needs updating for initiative."
                    : "When your DM starts one, you'll see it here.");
            return;
        }

        _card.DrawForPlayer(view);
        DrawPlayerList(view);
    }

    /// <summary>One line, because a full banner would push the turn order out of a small panel.</summary>
    private void DrawSessionLine()
    {
        if (_joinFlow.SessionLine is not { } line)
        {
            return;
        }

        using var meta = _fonts.Meta.Push();
        using (_fonts.Icon.Push())
        {
            ImGui.TextColored(Palette.Warning, FontAwesomeIcon.ExclamationTriangle.ToIconString());
        }

        ImGui.SameLine();
        FittedText.Draw(line, ImGui.GetContentRegionAvail().X, Palette.Text);
    }

    private void DrawPlayerList(FightView view)
    {
        using var list = ImRaii.Child("##turn-order", Vector2.Zero, false);
        if (!list.Success)
        {
            return;
        }

        using var spacing = RowSpacing();
        var numberWidth = NumberWidth(view.Rows.Select(row => FightText.Number(row.Number, row.Deferring)));
        foreach (var row in view.Rows)
        {
            InitiativeRow.Draw(
                _fonts,
                new InitiativeRowContent(
                    FightText.Number(row.Number, row.Deferring),
                    row.Name,
                    FightText.PlayerNote(row),
                    Current: row.Id == view.ActingId,
                    Defeated: row.Defeated,
                    Deferring: row.Deferring),
                numberWidth,
                withActions: false);
            if (row.Id == view.ActingId)
            {
                KeepInView(view.TurnId);
            }
        }
    }

    private void DrawForDm(IReadOnlyFight fight)
    {
        _card.DrawForDm(fight);

        var table = PlayersAtTheTable();
        DrawDmList(fight, table);

        var top = ImGui.GetCursorPosY();
        DrawControls(fight, table);
        _controlsHeight = ImGui.GetCursorPosY() - top;

        _menu.Draw(fight, table);
    }

    private void DrawDmList(IReadOnlyFight fight, IReadOnlyList<TablePlayer> table)
    {
        var height = MathF.Max(ImGui.GetContentRegionAvail().Y - _controlsHeight, InitiativeRow.Height);
        using var list = ImRaii.Child("##turn-order", new Vector2(0f, height), false);
        if (!list.Success)
        {
            return;
        }

        using var spacing = RowSpacing();
        var numberWidth = NumberWidth(fight.Combatants.Select(c => FightText.Number(c.Number, c.Deferring)));
        foreach (var combatant in fight.Combatants)
        {
            using var id = ImRaii.PushId(combatant.Id.GetHashCode());
            var pressed = InitiativeRow.Draw(
                _fonts,
                new InitiativeRowContent(
                    FightText.Number(combatant.Number, combatant.Deferring),
                    combatant.Name,
                    FightText.DmNote(fight, combatant, table),
                    FightText.NeedsUpdating(combatant, table),
                    combatant.Id == fight.ActingId,
                    combatant.Hidden,
                    combatant.Defeated,
                    combatant.Deferring,
                    Revealing: _revealing?.Id == combatant.Id,
                    CanDefeat: fight.Phase == FightPhase.Running),
                numberWidth,
                withActions: true);
            if (combatant.Id == fight.ActingId)
            {
                KeepInView(fight.TurnId);
            }

            if (pressed == InitiativeRowPress.Reveal)
            {
                Reveal(combatant.Id);
            }
            else if (pressed == InitiativeRowPress.Defeated)
            {
                ToggleDefeated(combatant);
            }
            else if (pressed == InitiativeRowPress.Menu)
            {
                _menu.Open(combatant);
            }
        }
    }

    /// <summary>Scrolls to the row just drawn when its turn begins, but never moves rows from under the mouse.</summary>
    private void KeepInView(Guid? turn)
    {
        if (turn == _scrolledTo || ImGui.IsWindowHovered() || ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopup))
        {
            return;
        }

        ImGui.SetScrollHereY(0.35f);
        _scrolledTo = turn;
    }

    /// <summary>Asks on the first press and reveals on the second, because players cannot unsee it.</summary>
    private void Reveal(Guid id)
    {
        if (_revealing?.Id != id)
        {
            _revealing = (id, _now);
        }
        else if (_uncoveredGuard.Allows(_now))
        {
            _revealing = null;
            _coordinator.Fight.SetHidden(id, false);
        }
    }

    private void ToggleDefeated(Combatant combatant)
    {
        if (_defeated is { } last && last.Id == combatant.Id && _now - last.At < PressGuard<Guid>.Quiet)
        {
            return;
        }

        _defeated = (combatant.Id, _now);
        _coordinator.Fight.SetDefeated(combatant.Id, !combatant.Defeated);
    }

    private void DrawControls(IReadOnlyFight fight, IReadOnlyList<TablePlayer> table)
    {
        if (_confirmingEnd)
        {
            if (Confirm("Ends the fight for everyone. This can't be undone.", "Yes, end fight"))
            {
                _coordinator.Fight.End();
            }

            return;
        }

        if (_confirmingRemoval is { } id && FightText.Find(fight, id) is { } leaving)
        {
            if (Confirm($"Remove {leaving.Name} from the fight?", "Yes, remove"))
            {
                _coordinator.Fight.Remove(id);
            }

            return;
        }

        var adding = _adding ?? fight.Phase == FightPhase.Setup;
        if (adding)
        {
            _setup.DrawForm(fight);
        }

        var row = WrappingRow.Within(ImGui.GetContentRegionAvail().X);
        if (row.Button(adding ? "Done adding###add" : "+ Add###add"))
        {
            _adding = !adding;
            _setup.ForgetRefusal();
        }

        if (adding)
        {
            _setup.DrawAddPlayer(fight, table, ref row);
        }

        var endWidth = WrappingRow.ButtonWidth("End fight");
        row.Place(endWidth);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - endWidth);
        if (ActionRow.Danger("End fight"))
        {
            _confirmingEnd = true;
        }
    }

    /// <summary>Asks in place of the other controls; true the frame the person says yes.</summary>
    private bool Confirm(string question, string yes)
    {
        ImGui.TextWrapped(question);
        var confirmed = ActionRow.Danger(yes) && _uncoveredGuard.Allows(_now);
        ImGui.SameLine();
        if (ActionRow.Secondary("Cancel") || confirmed)
        {
            CancelConfirmation();
        }

        return confirmed;
    }

    private void CancelConfirmation()
    {
        _confirmingEnd = false;
        _confirmingRemoval = null;
    }

    private void Remove(Guid id)
    {
        if (_coordinator.Fight.Current is { Phase: FightPhase.Running })
        {
            _confirmingEnd = false;
            _confirmingRemoval = id;
            return;
        }

        _coordinator.Fight.Remove(id);
    }

    private List<TablePlayer> PlayersAtTheTable() =>
    [
        .. _coordinator.Audience.Recipients.Select(peer => new TablePlayer(
            SeatKey.For(peer),
            peer.DisplayName.Value,
            _coordinator.Drops.WhenDropped(peer.PeerCode) is null,
            _coordinator.Audience.SupportsFights(peer.PeerCode))),
    ];

    private float NumberWidth(IEnumerable<string> numbers)
    {
        using var title = _fonts.Title.Push();
        return numbers.Aggregate(InitiativeRow.NumberWidth, (widest, number) => MathF.Max(widest, ImGui.CalcTextSize(number).X));
    }

    private static ImRaii.StyleDisposable RowSpacing() =>
        ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, Metrics.Step));
}
