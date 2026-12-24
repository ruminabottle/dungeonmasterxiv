using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>The latest turn that began in players' sight, with every combatant as players see it.</summary>
/// <remarks>It stays as if that turn were still going on until the next one that players can see. OrderRound is
/// the round its combatants have gone in: a later one once a hidden turn has ended the round shown.</remarks>
public sealed record ShownTurn(
    Guid TurnId, int Round, int OrderRound, Guid ActingId, IReadOnlyList<Combatant> Combatants)
{
    public Combatant Combatant => Combatants.First(combatant => combatant.Id == ActingId);

    /// <summary>Takes in what has changed in players' sight, but not that this turn has ended.</summary>
    internal ShownChange Refresh(
        IReadOnlyList<Combatant> all, int round, bool hiddenActs, Guid? revealed)
    {
        var seen = Combatants.ToDictionary(combatant => combatant.Id);
        var inSight = all.Where(now => !now.Hidden && now.Id != ActingId).ToList();
        var acting = ActingAsSeen(all);
        var starts = round > OrderRound
            && (acting.Number != Combatant.Number || inSight.Any(IsEdited) || IsRoundOver());
        var orderRound = starts ? round : OrderRound;

        acting = starts ? acting with { HasGone = false, JustAdded = false } : acting;
        var others = inSight.Select(AsSeen).ToList();
        var renumbered = others
            .Where(now => now.Id != revealed && (IsNew(now) || seen[now.Id].Number != now.Number))
            .ToList();

        // In the order Back places them: as they stood, then those added since.
        var toPlace = renumbered
            .Where(now => hiddenActs && !now.Deferring)
            .Concat(acting.Number != Combatant.Number ? [acting] : [])
            .OrderBy(now => IsNew(now) ? Combatants.Count + now.AddedAs : IndexOf(now.Id))
            .ToList();

        var order = new TurnOrder(others.Except(toPlace), []);
        if (!toPlace.Contains(acting))
        {
            order.Insert(PlaceOfActing(order, all, acting), acting);
        }

        toPlace.ForEach(order.Place);

        if (hiddenActs && orderRound == Round)
        {
            renumbered.ForEach(now => order.CountIfAddedAbove(
                now.Id, ActingId, firstNumber: IsNew(now) || !seen[now.Id].HadNumber));
        }

        return new ShownChange(
            this with { OrderRound = orderRound, Combatants = [.. order.All] },
            [.. toPlace.Where(now => now.Id != ActingId).Select(now => now.Id)],
            [.. renumbered.Where(now => IsNew(now) || now.JustAdded).Select(now => now.Id)]);

        bool IsNew(Combatant now) => !seen.ContainsKey(now.Id);

        bool IsEdited(Combatant now) => !seen.TryGetValue(now.Id, out var was)
            || was.Number != now.Number || (was.Defeated && !now.Defeated);

        // Who has gone is kept from this turn, because the DM can jump to a hidden one.
        Combatant AsSeen(Combatant now) => !seen.TryGetValue(now.Id, out var was)
            ? now with { JustAdded = now.JustAdded && orderRound == Round }
            : now with { HasGone = was.HasGone && !starts, JustAdded = was.JustAdded && !starts };
    }

    /// <summary>What players have seen change since an earlier turn that Back returns to.</summary>
    internal ShownChange ChangedSince(
        IReadOnlyList<Combatant> past, IReadOnlyList<Combatant> all, int round)
    {
        var before = past.ToDictionary(combatant => combatant.Id);
        var others = Combatants.Where(now => now.Id != ActingId).ToList();
        var renumbered = others
            .Where(now => !before.TryGetValue(now.Id, out var was) || was.Number != now.Number)
            .ToList();
        var revived = others
            .Where(now => !now.Defeated && before.TryGetValue(now.Id, out var was) && was.Defeated);

        var inOrder = Combatants.Where(now => !now.Deferring).Select(now => now.Id).ToList();
        var really = all.Where(now => now is { Hidden: false, Deferring: false }).Select(now => now.Id).ToList();
        var moved = !really.Intersect(inOrder).SequenceEqual(inOrder.Intersect(really));

        var judged = renumbered
            .Where(now => now.JustAdded || !before.ContainsKey(now.Id))
            .Concat(revived)
            .Select(now => now.Id)
            .ToHashSet();

        var shown = round < OrderRound && round >= Round ? ReturnedTo(round, all, judged) : this;
        if (OrderRound > Round && shown.Combatant.HasGone)
        {
            judged.Add(ActingId);
        }

        return new ShownChange(shown, moved ? inOrder : [], [.. judged]);
    }

    // Back has undone the round a hidden turn opened. It was over for whoever changed since, so they have gone.
    private ShownTurn ReturnedTo(int round, IReadOnlyList<Combatant> all, HashSet<Guid> changed)
    {
        var gone = all.Where(now => now.HasGone).Select(now => now.Id).Concat(changed).Append(ActingId).ToHashSet();
        var added = all.Where(now => now.JustAdded).Select(now => now.Id).ToHashSet();
        return this with
        {
            OrderRound = round,
            Combatants =
            [
                .. Combatants.Select(seen => seen with
                {
                    HasGone = !seen.Deferring && gone.Contains(seen.Id),
                    JustAdded = added.Contains(seen.Id),
                }),
            ],
        };
    }

    private bool IsRoundOver() => new TurnOrder(Combatants, []).UpNext() is null;

    private int IndexOf(Guid id) => Combatants.TakeWhile(combatant => combatant.Id != id).Count();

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
    IReadOnlyList<Guid> Judged);
