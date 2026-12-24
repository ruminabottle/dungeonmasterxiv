using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Encounters;

/// <summary>Works out what one player may see of the DM's fight.</summary>
public static class PlayerFightView
{
    public static FightView For(Fight? fight, string seat)
    {
        if (fight is null)
        {
            return new FightView(FightViewPhase.None, 0, null, null, null, []);
        }

        if (fight.Phase == FightPhase.Setup)
        {
            return new FightView(FightViewPhase.Setup, 0, null, null, null, Rows(InSight(fight), seat));
        }

        // Hidden enemies can open the fight, for several rounds even, and players still see round 1.
        if (fight.Shown is not { } shown)
        {
            var waiting = InSight(fight);
            var first = NextOf(waiting.Select(combatant => combatant with { HasGone = false }), fight.ComingIn);
            return new FightView(FightViewPhase.Running, 1, null, null, first, Rows(waiting, seat));
        }

        var next = NextOf(shown.Combatants, fight.ComingIn.Where(id => id != shown.ActingId));
        return new FightView(
            FightViewPhase.Running, shown.Round, shown.TurnId, shown.ActingId, next, Rows(shown.Combatants, seat));
    }

    private static List<Combatant> InSight(Fight fight) =>
        [.. fight.Combatants.Where(combatant => !combatant.Hidden)];

    private static Guid? NextOf(IEnumerable<Combatant> combatants, IEnumerable<Guid> comingIn)
    {
        var order = new TurnOrder(combatants, comingIn);
        if (order.UpNext() is { } next)
        {
            return next.Id;
        }

        order.StartRound();
        return order.UpNext()?.Id;
    }

    private static List<FightViewRow> Rows(IEnumerable<Combatant> combatants, string seat) =>
        [.. combatants.Select(combatant => new FightViewRow(
            combatant.Id,
            combatant.Name,
            combatant.Number,
            combatant.SetByDm,
            combatant.Defeated,
            combatant.Deferring,
            combatant.OwnerSeat == seat))];
}
