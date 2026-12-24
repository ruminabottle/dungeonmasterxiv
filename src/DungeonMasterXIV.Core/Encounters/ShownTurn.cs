using System;

namespace DungeonMasterXIV.Encounters;

/// <summary>The latest turn that began in players' sight, with its combatant as they last saw it.</summary>
public sealed record ShownTurn(Guid TurnId, int Round, Combatant Combatant);
