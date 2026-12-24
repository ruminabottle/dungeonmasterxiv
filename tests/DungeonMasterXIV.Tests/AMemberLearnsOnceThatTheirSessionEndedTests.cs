using System;
using System.Linq;
using DungeonMasterXIV.Net;
using Xunit;
using static DungeonMasterXIV.Tests.BaseChatFixture;

namespace DungeonMasterXIV.Tests;

/// <summary>A member's client signals the end of its session once, never for a drop that may still reconnect, and an old countdown stays with its session.</summary>
public sealed class AMemberLearnsOnceThatTheirSessionEndedTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void TheEndIsSignalledOnceWhenTheCountdownRunsOut()
    {
        var member = AdmittedMember(out var host, out var exchange);

        host.StopHosting(Now);
        exchange();
        member.Tick(Second, Now + SessionClosing.Window - Second);
        Assert.NotNull(member.Membership.Closing);
        Assert.False(member.MembershipJustEnded);

        member.Tick(Second, Now + SessionClosing.Window);
        Assert.True(member.MembershipJustEnded);
        Assert.NotEmpty(member.Received);

        member.Tick(Second, Now + SessionClosing.Window + Second);
        Assert.False(member.MembershipJustEnded);
    }

    [Fact]
    public void ADropIsNotAnEndUntilTheSeatIsLost()
    {
        var member = AdmittedMember(out _, out _);

        member.Fail(SessionFailure.ConnectionLost);
        member.Tick(Second, Now);
        Assert.True(member.Join.Resuming);
        Assert.False(member.MembershipJustEnded);

        member.Tick(GraceWindow.Default, Now);
        Assert.Equal(SessionFailure.SeatExpired, member.Join.Failure);
        Assert.True(member.MembershipJustEnded);
    }

    [Fact]
    public void AnOldCountdownDoesNotEndTheNextSession()
    {
        var member = AdmittedMember(out var host, out var exchange);
        var code = host.Host.Code!.Value;

        host.StopHosting(Now);
        exchange();
        member.Fail(SessionFailure.ConnectionLost);
        member.Tick(GraceWindow.Default, Now);
        Assert.Equal(SessionFailure.SeatExpired, member.Join.Failure);
        Assert.NotNull(member.Membership.Closing);

        member.RequestJoin(code);
        member.Tick(Second, Now + SessionClosing.Window);
        Assert.Equal(JoinPhase.Contacting, member.Join.Phase);
    }

    private static SessionCoordinator AdmittedMember(out SessionCoordinator host, out Action exchange)
    {
        var hosting = Hosting(out var hostSide);
        var memberSide = new CapturingTransport();
        var member = new SessionCoordinator(
            memberSide, () => RelayEndpoint.Default, GraceWindow.Default, log: SilentLog.Instance, capabilities: SessionCapabilities.Default);

        void Exchange()
        {
            Pass(memberSide, hostSide);
            hosting.Tick(TimeSpan.Zero, Now);
            Pass(hostSide, memberSide);
            member.Tick(TimeSpan.Zero, Now);
        }

        member.RequestJoin(hosting.Host.Code!.Value);
        for (var round = 0; round < 10 && hosting.Admissions.Pending.Count == 0; round++)
        {
            Exchange();
        }

        hosting.Admit(Assert.Single(hosting.Admissions.Pending).PeerCode);
        Exchange();
        Assert.Equal(JoinPhase.Admitted, member.Join.Phase);

        host = hosting;
        exchange = Exchange;
        return member;
    }

    private static void Pass(CapturingTransport from, CapturingTransport to)
    {
        var frames = from.Sent.ToList();
        from.Sent.Clear();
        foreach (var frame in frames)
        {
            Assert.True(EnvelopeCodec.TryDecode(frame, out var envelope));
            to.Deliver(envelope!);
        }
    }
}
