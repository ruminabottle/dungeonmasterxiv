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

    public void Insert(int place, Combatant combatant) => _all.Insert(place, combatant);

    /// <summary>Puts a combatant just before the first one with a lower number.</summary>
    /// <remarks>Hidden numbers never decide where a visible one goes among the others players see.</remarks>
    public void Place(Combatant combatant)
    {
        var end = EndOfOrder;
        var index = _all.FindIndex(
            0, end, other => (combatant.Hidden || !other.Hidden) && IsLower(other, combatant));
        PlaceBefore(index < 0 ? end : index, combatant);
    }

    /// <summary>Puts a combatant before this place, and before any lower hidden ones just above it.</summary>
    private void PlaceBefore(int place, Combatant combatant)
    {
        for (var i = place - 1; i >= 0 && _all[i].Hidden; i--)
        {
            place = IsLower(_all[i], combatant) ? i : place;
        }

        _all.Insert(place, combatant);
    }

    /// <summary>Takes over what the shown list decided: places, and who has gone.</summary>
    public void Follow(ShownChange change)
    {
        var seen = change.Shown.Combatants;
        PlaceAsSeen(seen, change.Placed);

        foreach (var was in seen.Where(was => change.Judged.Contains(was.Id) && IsInSight(was.Id)))
        {
            Replace(Find(was.Id)! with { HasGone = was.HasGone, JustAdded = was.JustAdded });
        }
    }

    /// <summary>Puts those in sight in the order players see, if they stand in another.</summary>
    public void KeepOrderOf(ShownTurn shown)
    {
        var seen = shown.Combatants.Where(now => !now.Deferring).Select(now => now.Id).ToList();
        var really = _all.Where(now => IsInSight(now.Id)).Select(now => now.Id).ToList();
        if (!really.Intersect(seen).SequenceEqual(seen.Intersect(really)))
        {
            PlaceAsSeen(shown.Combatants, seen);
        }
    }

    private void PlaceAsSeen(IReadOnlyList<Combatant> seen, IReadOnlyList<Guid> toPlace)
    {
        foreach (var id in seen.Select(combatant => combatant.Id).Reverse().Where(toPlace.Contains))
        {
            if (!IsInSight(id))
            {
                continue;
            }

            var placed = Find(id)!;
            _all.Remove(placed);
            var next = seen.SkipWhile(other => other.Id != id).Skip(1).FirstOrDefault(other => IsInSight(other.Id));
            PlaceBefore(next is null ? EndOfOrder : IndexOf(next.Id), placed);
        }
    }

    /// <summary>Where someone goes who comes in while a hidden turn follows the shown one.</summary>
    public int PlaceAfter(ShownTurn shown)
    {
        if (IsInSight(shown.ActingId))
        {
            return IndexOf(shown.ActingId) + 1;
        }

        var above = shown.Combatants.TakeWhile(other => other.Id != shown.ActingId);
        return IndexOf(above.LastOrDefault(other => IsInSight(other.Id))?.Id) + 1;
    }

    /// <summary>Where someone in sight goes who comes in when nobody was acting.</summary>
    public int PlaceAfterGoneInSight() =>
        _all.FindLastIndex(combatant => combatant is { Hidden: false, Deferring: false, HasGone: true }) + 1;

    private bool IsInSight(Guid id) => Find(id) is { Hidden: false, Deferring: false };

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
        (id is null
            ? _all.FindLastIndex(combatant => combatant is { Deferring: false, HasGone: true })
            : IndexOf(id)) + 1;

    /// <summary>Whoever goes next this round, or null when everyone who can act has gone.</summary>
    public Combatant? UpNext() =>
        _comingIn.Select(id => Find(id)).FirstOrDefault(combatant => combatant is { Defeated: false })
        ?? _all.Find(combatant => combatant is { Deferring: false, HasGone: false, Defeated: false })
        ?? _all.Find(combatant => combatant is { Deferring: true, Defeated: false });

    /// <summary>Who goes next among these, in the next round if this one is over, or null when nobody can act.</summary>
    public static Guid? NextOf(IEnumerable<Combatant> combatants, IEnumerable<Guid> comingIn)
    {
        var order = new TurnOrder(combatants, comingIn);
        var next = order.UpNext();
        if (next is null)
        {
            order.StartRound();
            next = order.UpNext();
        }

        return next?.Id;
    }

    /// <summary>Counts the defeated whose place comes before this turn as gone, so whoever is brought back waits for the next round.</summary>
    /// <remarks>A hidden turn passes over only hidden ones, because players do not see their screens move on.</remarks>
    public void PassOverDefeated(Combatant next)
    {
        var end = _comingIn.Contains(next.Id) ? 0 : next.Deferring ? EndOfOrder : IndexOf(next.Id);
        for (var i = 0; i < end; i++)
        {
            _all[i] = IsPassed(_all[i]) ? _all[i] with { HasGone = true, JustAdded = false } : _all[i];
        }

        // Requests behind the one now starting still have their moment to come.
        var ahead = _comingIn.TakeWhile(id => id != next.Id).ToList();
        _comingIn.RemoveAll(id => ahead.Contains(id) && IsPassed(Find(id)!));

        bool IsPassed(Combatant other) => other.Defeated && (other.Hidden || !next.Hidden);
    }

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
    /// <remarks>Someone deferring can go in above hidden ones that have gone, who do not go again.</remarks>
    public void JumpTo(Combatant combatant, int place)
    {
        var cameIn = combatant.Deferring;
        Begin(combatant, place);
        var target = IndexOf(combatant.Id);

        for (var i = 0; i < EndOfOrder; i++)
        {
            var goneUnseen = cameIn && _all[i] is { Hidden: true, HasGone: true };
            _all[i] = _all[i] with { HasGone = i <= target || goneUnseen };
        }
    }

    /// <summary>Someone added this round has gone if their first number puts them above the current turn.</summary>
    /// <remarks>A later correction can give that turn back, but never take one away.</remarks>
    public void CountIfAddedAbove(Guid id, Guid? actingId, bool firstNumber)
    {
        if (actingId is not null && Find(id) is { JustAdded: true } added)
        {
            var above = IndexOf(id) < IndexOf(actingId);
            Replace(added with { HasGone = above && (firstNumber || added.HasGone) });
        }
    }

    /// <summary>Puts back an earlier turn's order, deferrals and who had gone, keeping every edit made since.</summary>
    /// <returns>Those placed by number again: added since, or with a number changed since.</returns>
    public IReadOnlyCollection<Guid> Restore(PastTurn past, Combatant acting)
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

        moved.AddRange(now.Values.OrderBy(combatant => combatant.AddedAs).Select(combatant => combatant with
        {
            Deferring = false,
            HasGone = false,
            JustAdded = true,
        }));

        moved.ForEach(Place);
        foreach (var combatant in moved.Where(combatant => combatant.Hidden || !acting.Hidden))
        {
            CountIfAddedAbove(combatant.Id, acting.Id, firstNumber: false);
        }

        _comingIn.Clear();
        _comingIn.AddRange(past.ComingIn.Where(id => Find(id) is not null));
        return [.. moved.Select(combatant => combatant.Id)];
    }

    /// <summary>Whether one combatant's number is lower than another's. Having none is lowest, and lower the later added.</summary>
    public static bool IsLower(Combatant other, Combatant than) => than.Number is { } number
        ? other.Number is not { } theirs || theirs < number
        : other.Number is null && other.AddedAs > than.AddedAs;
}
