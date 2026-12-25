using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>What ended a turn, so that Back can undo it.</summary>
internal enum TurnEnd
{
    Passed,
    Defeated,
    Removed,
}

/// <summary>A turn that was taken, as the fight stood just before the click that ended it.</summary>
internal sealed record PastTurn(
    IReadOnlyList<Combatant> Combatants,
    IReadOnlyList<Guid> ComingIn,
    Guid ActingId,
    Guid TurnId,
    int Round,
    ShownTurn? Shown,
    TurnEnd EndedBy)
{
    public Combatant Acting => Combatants.First(combatant => combatant.Id == ActingId);
}

/// <summary>The last 50 turns taken, oldest first.</summary>
internal sealed class FightHistory
{
    public const int Capacity = 50;

    private readonly List<PastTurn> _turns = [];

    public void Add(PastTurn turn)
    {
        if (_turns.Count == Capacity)
        {
            _turns.RemoveAt(0);
        }

        _turns.Add(turn);
    }

    public bool Any(Func<PastTurn, bool> canReturnTo) => _turns.Any(canReturnTo);

    public PastTurn? Latest(Func<PastTurn, bool> canReturnTo) => _turns.FindLast(turn => canReturnTo(turn));

    /// <summary>Takes the latest turn that can be returned to, dropping the later ones it passes over.</summary>
    public PastTurn? TakeLatest(Func<PastTurn, bool> canReturnTo)
    {
        var index = _turns.FindLastIndex(turn => canReturnTo(turn));
        if (index < 0)
        {
            return null;
        }

        var turn = _turns[index];
        _turns.RemoveRange(index, _turns.Count - index);
        return turn;
    }

    /// <summary>The defeat that ended this combatant's turn was undone, so a later one is not that click.</summary>
    public void DefeatUndone(Guid id)
    {
        for (var i = 0; i < _turns.Count; i++)
        {
            if (_turns[i].ActingId == id && _turns[i].EndedBy == TurnEnd.Defeated)
            {
                _turns[i] = _turns[i] with { EndedBy = TurnEnd.Passed };
            }
        }
    }

    /// <summary>Whether players were shown this turn at some point since this combatant last acted.</summary>
    public bool WasShownSinceTurnOf(Guid id, Guid? shownTurn) =>
        _turns.Skip(_turns.FindLastIndex(turn => turn.ActingId == id) + 1).Any(turn => turn.Shown?.TurnId == shownTurn);
}
