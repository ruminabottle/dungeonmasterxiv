using System;

namespace DungeonMasterXIV.Net;

/// <summary>Constructs and connects the parts a session coordinator uses.</summary>
internal sealed class SessionWiring
{
    internal SessionWiring(
        ISessionTransport transport,
        Func<string> relayAddress,
        TimeSpan window,
        ISessionTransportLog log,
        SessionCapabilities capabilities,
        Func<long> lastSequence)
    {
        ResolveRelink = capabilities.RelinkSource;
        var newKeys = capabilities.KeySource;

        Link = new RelayLink(transport, relayAddress, Inbox.Receive);
        Admissions = new AdmissionControl(
            new AdmissionAnnouncer(transport),
            () => Host.Code,
            () => HostKeys,
            capabilities.ParticipantSource,
            capabilities.ReturningPlayersSource,
            log);
        Handshake = new OutboundHandshake(
            Link,
            Host,
            Join,
            () => Joiner?.Keys,
            () => Hosting?.ReclaimSecret,
            () => Interruption?.Grace.IsRunning == true,
            () => Joiner?.SessionKey,
            lastSequence);
        HostIdentity = HostIdentity.ForHost(
            () => HostKeys, () => Host.Code, capabilities.HostNameSource, Admissions.PeerCodeFor);
        Roster = new RosterBroadcast(Link, Admissions.Audience, HostIdentity, log);
        Resources = new SessionResources(
            Admissions,
            Inbox,
            () => Grace,
            new MemberContentKeys(Admissions.Audience, () => HostKeys, () => Host.Code, log),
            new MemberContentReceipts());
        Interruption = new SessionInterruption(Link, Host, Join, SynchroniseTransport, window);
        Joiner = new JoinRequester(Handshake, Interruption, Join, newKeys, SynchroniseTransport);
        Membership = new SessionMembership(
            Link, Joiner, () => Join.Code, () => !Link.IsReadyToSend || Interruption.Reconnecting);
        Hosting = new HostRunner(Host, Resources, Handshake, newKeys, SynchroniseTransport);
        Stream = new HostStream(Resources.Recording, Roster, Admissions.Audience);
        Fight = new HostFight(
            Admissions.Audience,
            Stream,
            new FightBroadcast(Roster, Admissions.Audience),
            capabilities.DiceSource,
            () => Liveness.InAHostedSession);
        Scene = new HostScene(
            Admissions.Audience,
            new SceneBroadcast(Roster, Admissions.Audience, () => Fight.AsPlayersSee),
            Fight,
            () => Liveness.InAHostedSession);
    }

    internal HostSession Host { get; } = new();

    internal JoinAttempt Join { get; } = new();

    internal AdmissionInbox Inbox { get; } = new();

    internal SessionLiveness Liveness => new(Host, Join);

    internal void SynchroniseTransport()
    {
        var failure = Link.Synchronise(Liveness.RequiresRelayConnection);

        if (failure != SessionFailure.None)
        {
            Interruption.Fail(failure);
        }
    }

    internal RelayLink Link { get; }

    internal Func<ParticipantClaim, RelinkClaim> ResolveRelink { get; }

    internal AdmissionControl Admissions { get; }

    internal OutboundHandshake Handshake { get; }

    internal HostIdentity HostIdentity { get; }

    internal RosterBroadcast Roster { get; }

    internal HostStream Stream { get; }

    internal HostFight Fight { get; }

    internal HostScene Scene { get; }

    internal SessionResources Resources { get; }

    internal SessionInterruption Interruption { get; }

    internal JoinRequester Joiner { get; }

    internal SessionMembership Membership { get; }

    internal HostRunner Hosting { get; }

    private GraceWindow Grace => Interruption.Grace;

    private SessionKeyExchange? HostKeys => Hosting.Keys;
}
