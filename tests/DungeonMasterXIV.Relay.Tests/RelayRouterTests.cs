using DungeonMasterXIV.Net;
using DungeonMasterXIV.Relay.Sessions;
using Xunit;

namespace DungeonMasterXIV.Relay.Tests;

/// <summary>The relay forwards the host's payloads to its members, and a member's to the host alone.</summary>
public sealed class RelayRouterTests
{
    private static readonly SessionCode Code = SessionCode.FromValid("BCDFGH");

    [Fact]
    public void APayloadReachesTheOtherMembersOfItsSession()
    {
        var registry = new SessionRegistry();
        var router = new RelayRouter(registry);
        router.Route(WireEnvelope.ForCodeRequest(Code), "host-1");
        router.Route(WireEnvelope.ForJoinHello(Code, [1, 2, 3]), "joiner-1");
        registry.TryAdmit(Code.Value, [1, 2, 3], out _);

        var decision = router.Route(
            WireEnvelope.ForSessionPayload(Code, SealedPayload.FromWire(new byte[12], [9, 9, 9])), "host-1");

        Assert.Equal(RelayAction.Forward, decision.Action);
        Assert.Equal(RelayOutcome.PayloadForwarded, decision.Outcome);
        Assert.Equal(["joiner-1"], decision.Recipients);
    }

    [Fact]
    public void AMembersPayloadReachesTheHostAndNobodyElse()
    {
        var registry = new SessionRegistry();
        var router = new RelayRouter(registry);
        router.Route(WireEnvelope.ForCodeRequest(Code), "host-1");
        router.Route(WireEnvelope.ForJoinHello(Code, [1, 2, 3]), "joiner-1");
        router.Route(WireEnvelope.ForJoinHello(Code, [4, 5, 6]), "joiner-2");
        registry.TryAdmit(Code.Value, [1, 2, 3], out _);
        registry.TryAdmit(Code.Value, [4, 5, 6], out _);

        var decision = router.Route(
            WireEnvelope.ForSessionPayload(Code, SealedPayload.FromWire(new byte[12], [9, 9, 9])), "joiner-1");

        Assert.Equal(["host-1"], decision.Recipients);
    }
}
