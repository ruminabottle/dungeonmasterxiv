using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>The combatants in turn order, with those deferring kept after them, and who goes next.</summary>
internal sealed class TurnOrder
{
    private readonly List<Combatant> _all;

    private readonly List<Guid> _comingIn;

    public TurnOrder(IEnumerable<Combatant> combatants, IEnumerable<Guid> comingIn)
    {
        _all = [.. combatants];
        _comingIn = [.. comingIn];
    }

    public IReadOnlyList<Combatant> All => _all;

    public IReadOnlyList<Guid> ComingIn => _comingIn;

    public bool AnyoneCanAct => _all.Any(combatant => !combatant.Defeated);

    /// <summary>Where the order stops and those deferring start.</summary>
    public int EndOfOrder => _all.TakeWhile(combatant => !combatant.Deferring).Count();

    public Combatant? Find(Guid? id) => id is null ? null : _all.Find(combatant => combatant.Id == id);

    public int IndexOf(Guid? id) => _all.FindIndex(combatant => combatant.Id == id);

    public void Replace(Combatant changed) => _all[IndexOf(changed.Id)] = changed;

    public void Remove(Guid id)
    {
        _all.RemoveAt(IndexOf(id));
        _comingIn.Remove(id);
    }

    /// <summary>Puts a combatant just before the first one with a lower number.</summary>
    public void Place(Combatant combatant)
    {
        var end = EndOfOrder;
        var index = _all.FindIndex(0, end, other => IsLower(other, combatant));
        _all.Insert(index < 0 ? end : index, combatant);
    }

    public bool MoveWithinTie(Guid id, bool up)
    {
        var from = IndexOf(id);
        var to = up ? from - 1 : from + 1;
        var end = EndOfOrder;

        if (from < 0 || from >= end || to < 0 || to >= end
            || _all[from].Number is null || _all[from].Number != _all[to].Number)
        {
            return false;
        }

        (_all[from], _all[to]) = (_all[to], _all[from]);
        return true;
    }

    public void Defer(Combatant combatant)
    {
        Remove(combatant.Id);
        _all.Add(combatant with { Deferring = true, HasGone = false });
    }

    public bool AskToComeIn(Guid id)
    {
        if (Find(id) is not { Deferring: true, Defeated: false } || _comingIn.Contains(id))
        {
            return false;
        }

        _comingIn.Add(id);
        return true;
    }

    /// <summary>Where someone coming in after this combatant's turn goes.</summary>
    public int PlaceAfter(Guid? id) =>
        (id is null ? _all.FindLastIndex(combatant => combatant.HasGone) : IndexOf(id)) + 1;

    /// <summary>Whoever goes next this round, or null when everyone who can act has gone.</summary>
    public Combatant? UpNext() =>
        _comingIn.Select(id => Find(id)).FirstOrDefault(combatant => combatant is { Defeated: false })
        ?? _all.Find(combatant => combatant is { Deferring: false, HasGone: false, Defeated: false })
        ?? _all.Find(combatant => combatant is { Deferring: true, Defeated: false });

    public void StartRound()
    {
        for (var i = 0; i < _all.Count; i++)
        {
            _all[i] = _all[i] with { HasGone = false, JustAdded = false };
        }
    }

    /// <summary>Marks a turn as begun, putting someone who was deferring at the place given.</summary>
    public void Begin(Combatant combatant, int place)
    {
        var begun = combatant with { Deferring = false, HasGone = true, JustAdded = false };

        if (!combatant.Deferring)
        {
            Replace(begun);
            return;
        }

        Remove(combatant.Id);
        _all.Insert(place, begun);
    }

    /// <summary>Begins any combatant's turn: everyone above then counts as having gone, and nobody below.</summary>
    public void JumpTo(Combatant combatant, int place)
    {
        Begin(combatant, place);
        var target = IndexOf(combatant.Id);

        for (var i = 0; i < EndOfOrder; i++)
        {
            _all[i] = _all[i] with { HasGone = i <= target };
        }
    }

    /// <summary>Someone added this round has gone if they stand above the current turn.</summary>
    public void CountIfAddedAbove(Guid id, Guid? actingId)
    {
        if (actingId is not null && Find(id) is { JustAdded: true } added)
        {
            Replace(added with { HasGone = IndexOf(id) < IndexOf(actingId) });
        }
    }

    /// <summary>Puts back an earlier turn's order and deferrals, keeping every edit made since.</summary>
    public void Restore(PastTurn past, Combatant acting)
    {
        var now = _all.ToDictionary(combatant => combatant.Id);
        now[acting.Id] = acting;

        _all.Clear();
        List<Combatant> moved = [];

        foreach (var was in past.Combatants)
        {
            if (!now.Remove(was.Id, out var current))
            {
                continue;
            }

            var restored = current with
            {
                Deferring = was.Deferring,
                HasGone = was.HasGone,
                JustAdded = was.JustAdded,
            };
            var target = was.Deferring || was.Number == current.Number ? _all : moved;
            target.Add(restored);
        }

        moved.ForEach(Place);

        var added = now.Values.OrderBy(combatant => combatant.AddedAs).ToList();
        foreach (var combatant in added)
        {
            Place(combatant with { Deferring = false, HasGone = false, JustAdded = true });
        }

        added.ForEach(combatant => CountIfAddedAbove(combatant.Id, acting.Id));

        _comingIn.Clear();
        _comingIn.AddRange(past.ComingIn.Where(id => Find(id) is not null));
    }

    private static bool IsLower(Combatant other, Combatant than) => than.Number is { } number
        ? other.Number is not { } theirs || theirs < number
        : other.Number is null && other.AddedAs > than.AddedAs;
}
