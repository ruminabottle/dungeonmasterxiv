using System;

namespace DungeonMasterXIV.Net;

/// <summary>What a player asks of the DM's fight. A kind this plugin does not know is ignored.</summary>
public enum FightRequestKind
{
    Roll = 1,

    EndTurn = 2,

    Defer = 3,

    TakeTurnNext = 4,
}

/// <summary>A player's request about a combatant they own; EndTurn and Defer name the turn they mean, TakeTurnNext the one shown.</summary>
public sealed record FightRequest(
    FightRequestKind Kind,
    Guid CombatantId,
    Guid? TurnId = null,
    SharedRoll? Roll = null);
