using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>The latest turn that began in players' sight, with every combatant as players see it.</summary>
/// <remarks>It stays as if that turn were still going on until the next one that players can see.</remarks>
public sealed record ShownTurn(Guid TurnId, int Round, Guid ActingId, IReadOnlyList<Combatant> Combatants)
{
    public Combatant Combatant => Combatants.First(combatant => combatant.Id == ActingId);

    /// <summary>Takes in what has changed in players' sight, but not that this turn has ended.</summary>
    internal ShownChange Refresh(
        IReadOnlyList<Combatant> all, int round, bool hiddenActs, IReadOnlyCollection<Guid> revealed)
    {
        var seen = Combatants.ToDictionary(combatant => combatant.Id);
        var others = all
            .Where(now => !now.Hidden && now.Id != ActingId)
            .Select(now => AsSeen(now, seen.GetValueOrDefault(now.Id), round))
            .ToList();
        var renumbered = others.Where(now => IsNew(now) || seen[now.Id].Number != now.Number).ToList();
        var acting = ActingAsSeen(all);

        // In the order Back places them: as they stood, then those added since.
        var toPlace = renumbered
            .Where(now => hiddenActs && !now.Deferring)
            .Where(now => !IsNew(now) || (now.JustAdded && !revealed.Contains(now.Id)))
            .Concat(acting.Number != Combatant.Number ? [acting] : [])
            .OrderBy(now => IsNew(now) ? Combatants.Count + now.AddedAs : IndexOf(now.Id))
            .ToList();

        var order = new TurnOrder(others.Except(toPlace), []);
        if (!toPlace.Contains(acting))
        {
            order.Insert(PlaceOfActing(order, all, acting), acting);
        }

        toPlace.ForEach(order.Place);

        if (hiddenActs)
        {
            renumbered.ForEach(now => order.CountIfAddedAbove(
                now.Id, ActingId, firstNumber: IsNew(now) || !seen[now.Id].HadNumber));
        }

        return new ShownChange(
            this with { Combatants = [.. order.All] },
            [.. toPlace.Where(now => now.Id != ActingId).Select(now => now.Id)],
            [.. renumbered.Select(now => now.Id)],
            [.. others.Where(now => !now.Defeated && !IsNew(now) && seen[now.Id].Defeated).Select(now => now.Id)]);

        bool IsNew(Combatant now) => !seen.ContainsKey(now.Id);
    }

    /// <summary>What players have seen change since an earlier turn that Back returns to.</summary>
    internal ShownChange ChangedSince(IReadOnlyList<Combatant> past, IReadOnlyList<Combatant> all)
    {
        var before = past.ToDictionary(combatant => combatant.Id);
        var others = Combatants.Where(now => now.Id != ActingId).ToList();
        var renumbered = others
            .Where(now => !before.TryGetValue(now.Id, out var was) || was.Number != now.Number)
            .ToList();
        var revived = others.Where(now => !now.Defeated && before.TryGetValue(now.Id, out var was) && was.Defeated);

        var inOrder = Combatants.Where(now => !now.Deferring).Select(now => now.Id).ToList();
        var really = all.Where(now => now is { Hidden: false, Deferring: false }).Select(now => now.Id).ToList();
        var moved = !really.Intersect(inOrder).SequenceEqual(inOrder.Intersect(really));

        return new ShownChange(
            this,
            moved ? inOrder : [],
            [.. renumbered.Select(now => now.Id)],
            [.. revived.Select(now => now.Id)]);
    }

    private int IndexOf(Guid id) => Combatants.TakeWhile(combatant => combatant.Id != id).Count();

    // Who has gone is kept from this turn: a hidden turn can start a round, or be jumped to.
    private Combatant AsSeen(Combatant now, Combatant? was, int round) => now with
    {
        HasGone = was?.HasGone ?? (now.HasGone || (round > Round && !now.JustAdded)),
        JustAdded = was?.JustAdded ?? now.JustAdded,
    };

    private Combatant ActingAsSeen(IReadOnlyList<Combatant> all)
    {
        var was = Combatant;
        return all.FirstOrDefault(combatant => combatant.Id == ActingId) is not { } now ? was : was with
        {
            Number = now.Number,
            HadNumber = now.HadNumber,
            SetByDm = now.SetByDm,
            OwnerSeat = now.OwnerSeat,
            NameNumber = now.Hidden ? was.NameNumber : now.NameNumber,
            Defeated = was.Defeated && now.Defeated,
        };
    }

    /// <summary>Its real place while it has one. Otherwise after those who were above it.</summary>
    private int PlaceOfActing(TurnOrder order, IReadOnlyList<Combatant> all, Combatant acting)
    {
        var inOrder = order.All.Take(order.EndOfOrder).ToList();
        if (all.Any(now => now.Id == ActingId && now is { Hidden: false, Deferring: false }))
        {
            var above = all.TakeWhile(now => now.Id != ActingId).Select(now => now.Id).ToHashSet();
            return inOrder.Count(other => above.Contains(other.Id));
        }

        var numbers = Combatants.ToDictionary(combatant => combatant.Id, combatant => combatant.Number);
        var wereAbove = Combatants.Take(IndexOf(ActingId)).Select(combatant => combatant.Id).ToHashSet();
        var place = inOrder.FindLastIndex(other => wereAbove.Contains(other.Id) && HasStayed(other)) + 1;

        while (place < inOrder.Count && inOrder[place].Number is not null
            && !HasStayed(inOrder[place]) && TurnOrder.IsLower(acting, inOrder[place]))
        {
            place++;
        }

        return place;

        bool HasStayed(Combatant other) => numbers.TryGetValue(other.Id, out var number) && number == other.Number;
    }
}

/// <summary>The shown turn after a change, and whom the real order has to treat as players expect.</summary>
internal sealed record ShownChange(
    ShownTurn Shown,
    IReadOnlyList<Guid> Placed,
    IReadOnlyList<Guid> Renumbered,
    IReadOnlyList<Guid> Revived);
