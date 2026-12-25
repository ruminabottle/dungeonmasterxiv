using System;
using System.Collections.Generic;

namespace DungeonMasterXIV.Encounters;

/// <summary>The DM's fight for reading only, so that every change has to go through the host.</summary>
public interface IReadOnlyFight
{
    FightPhase Phase { get; }

    int Round { get; }

    IReadOnlyList<Combatant> Combatants { get; }

    Guid? ActingId { get; }

    Guid? NextId { get; }

    Guid TurnId { get; }

    ShownTurn? Shown { get; }

    IReadOnlyList<Guid> ComingIn { get; }

    bool CanGoBack { get; }

    Guid? BackToId { get; }

    bool PlaysACharacter(string seat);
}
