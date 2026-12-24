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
    internal ShownTurn Refresh(IReadOnlyList<Combatant> all, int round)
    {
        var seen = Combatants.ToDictionary(combatant => combatant.Id);
        var others = all.Where(now => !now.Hidden && now.Id != ActingId).ToList();
        var order = new TurnOrder(others.Select(now => AsSeen(now, seen.GetValueOrDefault(now.Id), round)), []);
        PutActing(order, all);

        foreach (var now in others)
        {
            var was = seen.GetValueOrDefault(now.Id);
            if (was is null || was.Number != now.Number)
            {
                order.CountIfAddedAbove(now.Id, ActingId, firstNumber: was is not { HadNumber: true });
            }
        }

        return this with { Combatants = [.. order.All] };
    }

    // Who has gone is kept from this turn: a hidden turn can start a round, or be jumped to.
    private Combatant AsSeen(Combatant now, Combatant? was, int round) => now with
    {
        HasGone = was?.HasGone ?? (now.HasGone || (round > Round && !now.JustAdded)),
        JustAdded = was?.JustAdded ?? now.JustAdded,
    };

    private void PutActing(TurnOrder order, IReadOnlyList<Combatant> all)
    {
        var was = Combatant;
        var now = all.FirstOrDefault(combatant => combatant.Id == ActingId);
        var acting = now is null ? was : was with
        {
            Number = now.Number,
            HadNumber = now.HadNumber,
            SetByDm = now.SetByDm,
            OwnerSeat = now.OwnerSeat,
            NameNumber = now.Hidden ? was.NameNumber : now.NameNumber,
            Defeated = was.Defeated && now.Defeated,
        };

        if (now is { Hidden: false, Deferring: false })
        {
            order.Insert(all.TakeWhile(combatant => combatant.Id != ActingId).Count(other => !other.Hidden), acting);
        }
        else if (acting.Number != was.Number)
        {
            order.Place(acting);
        }
        else
        {
            order.Insert(PlaceKept(order, acting), acting);
        }
    }

    /// <summary>After those who were above it, and after anyone who has since been placed there by number.</summary>
    private int PlaceKept(TurnOrder order, Combatant acting)
    {
        var numbers = Combatants.ToDictionary(combatant => combatant.Id, combatant => combatant.Number);
        var above = Combatants.TakeWhile(combatant => combatant.Id != ActingId).Select(c => c.Id).ToHashSet();
        var inOrder = order.All.Take(order.EndOfOrder).ToList();
        var place = inOrder.FindLastIndex(other => above.Contains(other.Id) && HasStayed(other)) + 1;

        while (place < inOrder.Count && !HasStayed(inOrder[place]) && TurnOrder.IsLower(acting, inOrder[place]))
        {
            place++;
        }

        return place;

        bool HasStayed(Combatant other) => numbers.TryGetValue(other.Id, out var number) && number == other.Number;
    }
}
