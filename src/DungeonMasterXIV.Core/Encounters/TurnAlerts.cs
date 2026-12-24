using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>One line for the player's own game chat, and whether a sound goes with it.</summary>
public sealed record TurnAlert(string Text, bool HasSound);

/// <summary>Works out from the players' view when to tell this player that a fight starts, or that they are next or up.</summary>
public sealed class TurnAlerts
{
    // Far more turns than Back can return to.
    private const int MaxTurns = 4 * FightHistory.Capacity;

    private readonly HashSet<Guid> _fight = [];

    private readonly Queue<Guid> _turns = new();

    private readonly HashSet<Standing> _told = [];

    private FightView _last = FightView.None;

    private Guid? _turn;

    private Standing? _standing;

    private bool _toldToRoll;

    /// <summary>Takes in the current view, and returns the line now due, if any. A view never calls for two.</summary>
    public TurnAlert? Hear(FightView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (ReferenceEquals(view, _last))
        {
            return null;
        }

        _last = view;
        return view.Phase switch
        {
            FightViewPhase.Setup => HearSetup(view),
            FightViewPhase.Running => HearTurn(view),

            // Also what a dropped session looks like, so nothing is forgotten.
            _ => null,
        };
    }

    private TurnAlert? HearSetup(FightView view)
    {
        // A view does not say which fight it is of, but no two fights share a combatant.
        if (view.Rows.Count > 0 && !view.Rows.Any(row => _fight.Contains(row.Id)))
        {
            _fight.Clear();
            _toldToRoll = false;
        }

        _fight.UnionWith(view.Rows.Select(row => row.Id));

        if (_toldToRoll || !view.Rows.Any(row => row is { Yours: true, Number: null, Defeated: false }))
        {
            return null;
        }

        _toldToRoll = true;
        return new TurnAlert("A fight is starting. Roll initiative.", HasSound: false);
    }

    private TurnAlert? HearTurn(FightView view)
    {
        if (view.TurnId != _turn)
        {
            _turn = view.TurnId;
            _told.Clear();

            // Back to an earlier turn: what was true until now is no news.
            if (IsEarlierTurn(_turn) && _standing is { } still)
            {
                _told.Add(still);
            }
        }

        var acting = Find(view, view.ActingId);
        var next = Find(view, view.NextId);
        _standing = CanBeTold(acting) ? new Standing(acting!.Id, IsActing: true)
            : CanBeTold(next) ? new Standing(next!.Id, IsActing: false)
            : null;

        if (_standing is not { } standing || !_told.Add(standing))
        {
            return null;
        }

        var hasSeveral = view.Rows.Count(row => row.Yours) > 1;
        return new TurnAlert(
            standing.IsActing ? TurnLine(acting!, hasSeveral) : NextLine(next!, acting, hasSeveral),
            HasSound: true);
    }

    /// <summary>Whether this turn was shown before, remembering it if not. Nobody acting yet always counts as before.</summary>
    private bool IsEarlierTurn(Guid? turn)
    {
        if (turn is not { } id || _turns.Contains(id))
        {
            return true;
        }

        _turns.Enqueue(id);
        if (_turns.Count > MaxTurns)
        {
            _turns.Dequeue();
        }

        return false;
    }

    private static string TurnLine(FightViewRow acting, bool hasSeveral) =>
        hasSeveral ? $"It's {acting.Name}'s turn." : "It's your turn.";

    private static string NextLine(FightViewRow next, FightViewRow? acting, bool hasSeveral)
    {
        var who = hasSeveral ? $"{next.Name} is next" : "You're next";
        return acting is null ? $"{who}." : $"{who}, after {acting.Name}.";
    }

    private static FightViewRow? Find(FightView view, Guid? id) =>
        id is null ? null : view.Rows.FirstOrDefault(row => row.Id == id);

    private static bool CanBeTold(FightViewRow? row) => row is { Yours: true, Defeated: false };

    /// <summary>Which of the player's combatants is acting, or else next.</summary>
    private readonly record struct Standing(Guid Combatant, bool IsActing);
}
