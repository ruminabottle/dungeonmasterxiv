using System;
using System.Collections.Generic;

namespace DungeonMasterXIV.Encounters;

/// <summary>Everything needed to rebuild a fight, except the turns Back can return to.</summary>
/// <remarks>Combatants holds the order, then those deferring, each in their own order. ComingIn is first come
/// first. RemovedSeats are players the DM took out during setup.</remarks>
internal sealed record FightState(
    FightPhase Phase,
    int Round,
    IReadOnlyList<Combatant> Combatants,
    Guid? ActingId,
    Guid TurnId,
    ShownTurn? Shown,
    IReadOnlyList<Guid> ComingIn,
    IReadOnlyList<string> RemovedSeats);
