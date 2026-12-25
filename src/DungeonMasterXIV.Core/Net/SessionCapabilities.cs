using System;
using DungeonMasterXIV.Rolls;

namespace DungeonMasterXIV.Net;

/// <summary>Optional hooks a session uses for new keys, the host's name, minting participants, relinks and dice.</summary>
public sealed record SessionCapabilities(
    Func<SessionKeyExchange>? NewKeys = null,
    Func<DisplayName>? HostDisplayName = null,
    Func<DisplayName, Guid?>? MintParticipant = null,
    Func<ParticipantClaim, RelinkClaim>? ResolveRelink = null,
    Func<bool>? LetReturningPlayersIn = null,
    IDieRoller? Dice = null)
{
    public static SessionCapabilities Default { get; } = new();

    public Func<SessionKeyExchange> KeySource => NewKeys ?? (static () => new SessionKeyExchange());

    public Func<DisplayName, Guid?> ParticipantSource => MintParticipant ?? (static _ => null);

    public Func<ParticipantClaim, RelinkClaim> RelinkSource =>
        ResolveRelink ?? (static _ => RelinkClaim.None);

    public Func<DisplayName> HostNameSource => HostDisplayName ?? (static () => DisplayName.None);

    public Func<bool> ReturningPlayersSource => LetReturningPlayersIn ?? (static () => false);

    public IDieRoller DiceSource => Dice ?? new SystemDieRoller();
}
