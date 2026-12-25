using System;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Chat;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Net;

/// <summary>The entry point for session networking: hosting, joining, admission, and the per-frame tick.</summary>
public sealed class SessionCoordinator
{
    private readonly RelayLink _link;

    public SessionCoordinator(
        ISessionTransport transport,
        Func<string> relayAddress,
        TimeSpan window,
        ISessionTransportLog log,
        SessionCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(capabilities);

        _parts = new SessionWiring(transport, relayAddress, window, log, capabilities, () => _stream.LastSequence);

        _log = log;
        _link = _parts.Link;
        _resolveRelink = _parts.ResolveRelink;
        _admissions = _parts.Admissions;
        _handshake = _parts.Handshake;
        _roster = _parts.Roster;
        _resources = _parts.Resources;
        _interruption = _parts.Interruption;
        _joiner = _parts.Joiner;
        _hosting = _parts.Hosting;
        Membership = _parts.Membership;
    }

    private readonly Func<ParticipantClaim, RelinkClaim> _resolveRelink;
    private readonly ISessionTransportLog _log;
    private readonly AdmissionControl _admissions;
    private readonly SessionWiring _parts;
    private readonly OutboundHandshake _handshake;
    private readonly RosterBroadcast _roster;
    private readonly SessionResources _resources;
    private readonly SessionInterruption _interruption;
    private readonly JoinRequester _joiner;
    private readonly HostRunner _hosting;
    private readonly ReceivedRoster _received = new();
    private readonly ReceivedStream _stream = new();
    private readonly PhaseTimeouts _timeouts = new();
    private readonly ReconnectSchedule _reconnect = new();
    private static readonly TimeSpan ResumeRetryInterval = TimeSpan.FromSeconds(5);
    private TimeSpan _sinceResumeSent;
    private bool _hostAnnouncedAudiences;
    private FightView _fightView = FightView.None;
    private bool? _hostSendsFights;
    private SceneView _sceneView = SceneView.None;

    public IReadOnlyList<RosterEntry> Roster => _received.Entries;

    public IReadOnlyList<StreamLine> Received => _stream.Lines;

    public MemberContentReceipts MemberContent => _resources.MemberContent;
    public IReadOnlyList<StreamEntry> Recorded => _resources.Recording.Entries;

    /// <summary>How many entries this client's session stream holds.</summary>
    public int StreamCount => InAHostedSession ? Recorded.Count : _stream.Count;

    /// <summary>The newest <paramref name="count"/> entries of this client's stream, oldest first, without copying the rest.</summary>
    public IReadOnlyList<StreamLine> LatestStreamLines(int count) =>
        InAHostedSession
            ? Recorded.Skip(Math.Max(0, Recorded.Count - count)).Select(StreamLine.From).ToList()
            : _stream.Latest(count);

    /// <summary>Who is in the session now: the host's own list, or the roster a member was sent.</summary>
    public IReadOnlyList<RosterEntry> CurrentRoster => InAHostedSession ? _roster.Current() : Roster;

    /// <summary>True while this client can send to a session, as its host or as an admitted member.</summary>
    public bool InASession => InAHostedSession || Join.Phase == JoinPhase.Admitted;

    /// <summary>True when sends can carry an audience: always when hosting, otherwise once the host has announced it.</summary>
    public bool CanAddress => InAHostedSession || (Join.Phase == JoinPhase.Admitted && _hostAnnouncedAudiences);

    /// <summary>Sends a message to the session: stamped directly when hosting, sealed to the host otherwise.</summary>
    public MessageDraft Say(string? text, DateTimeOffset now, MessageAudience? audience = null)
    {
        var addressed = audience?.ForSending(isRoll: false);
        if (!InAHostedSession)
        {
            return addressed is not null && !CanAddress
                ? new MessageDraft(null, MessageFault.AudienceUnavailable, HostNeedsUpdating)
                : Membership.Say(text, audience: addressed);
        }

        var draft = MessageDraft.Compose(text, MessageLimits.Default);
        if (!draft.IsAccepted)
        {
            return draft;
        }

        if (_parts.HostIdentity.OwnPeerCode() is not { } own)
        {
            return new MessageDraft(null, MessageFault.NotInASession, MemberMessage.NotInASession);
        }

        if (!AudienceRules.TryResolve(addressed, isRoll: false, null, Audience, out var privacy))
        {
            return new MessageDraft(null, MessageFault.AudienceUnavailable, AudienceRefusal(addressed));
        }

        _parts.Stream.Announce(StreamEventKind.Message, own, draft.Text!, now, privacy: privacy);
        return draft;
    }

    /// <summary>Shares a roll this client made; returns why it was not shared, or null.</summary>
    public string? ShareRoll(SharedRoll roll, DateTimeOffset now, MessageAudience? audience = null)
    {
        ArgumentNullException.ThrowIfNull(roll);

        var addressed = audience?.ForSending(isRoll: true);
        if (!InAHostedSession)
        {
            return addressed is not null && !CanAddress ? HostNeedsUpdating : Membership.ShareRoll(roll, addressed);
        }

        if (roll.RefusalToShare() is { } refusal)
        {
            return refusal;
        }

        if (_parts.HostIdentity.OwnPeerCode() is not { } own)
        {
            return MemberMessage.NotInASession;
        }

        if (!AudienceRules.TryResolve(addressed, isRoll: true, null, Audience, out var privacy))
        {
            return AudienceRefusal(addressed);
        }

        _parts.Stream.Announce(StreamEventKind.Roll, own, roll.Summary(), now, roll, privacy);
        return null;
    }

    /// <summary>Reveals a private or blind roll to everyone; only the host can, and only once.</summary>
    public bool Reveal(long sequence, DateTimeOffset now) =>
        InAHostedSession
        && _parts.HostIdentity.OwnPeerCode() is { } own
        && _parts.Stream.Reveal(sequence, own, now);

    /// <summary>The DM's fight and everything they can do to it; empty unless hosting.</summary>
    public HostFight Fight => _parts.Fight;

    /// <summary>The NPCs the DM has put in the world and everything they can do to them; empty unless hosting.</summary>
    public HostScene Scene => _parts.Scene;

    /// <summary>The fight as the host last showed it to this player, or none when hosting or in no session.</summary>
    public FightView CurrentFightView => InAJoinedSessionAsPlayer ? _fightView : FightView.None;

    /// <summary>The NPCs the host last showed this player: none when hosting, in no session, or once the DM has ended it.</summary>
    public SceneView CurrentSceneView =>
        InAJoinedSessionAsPlayer && Membership.Closing is null ? _sceneView : SceneView.None;

    /// <summary>Asks the host to act for this player, waiting out a dropped connection; false when it cannot be sent.</summary>
    public bool RequestFight(FightRequest request) => CanRequestFight && Membership.RequestFight(request);

    /// <summary>Whether there is a DM to ask: not once they have ended the session, though it takes a minute to close.</summary>
    public bool CanRequestFight => InAJoinedSessionAsPlayer && Membership.Closing is null;

    /// <summary>True once the host has sent this player something without the fight view that a newer plugin sends first.</summary>
    public bool HostLacksFights => InAJoinedSessionAsPlayer && _hostSendsFights == false;

    private const string HostNeedsUpdating = "Your DM's plugin needs updating for private messages.";

    private string AudienceRefusal(MessageAudience? audience) =>
        audience?.To is { } to && PeerCode.TryParse(to, out var code) && Audience.Find(code) is { } target
            ? $"{target.DisplayName.Value}'s plugin needs updating for private messages."
            : "That player is no longer in the session.";

    public HostSession Host => _parts.Host;

    public JoinAttempt Join => _parts.Join;

    public SessionKeyExchange? HostKeys => _hosting.Keys;

    public SessionMembership Membership { get; }

    public SessionAudience Audience => _admissions.Audience;

    public AdmissionDesk Admissions => _admissions.Desk;

    public MemberDrops Drops => _admissions.Drops;

    public IReadOnlyList<PendingAdmission> JustLapsed => _admissions.JustLapsed;

    /// <summary>Every speaker's name and role seen in this client's rosters, learned each tick.</summary>
    public SpeakerBook Speakers { get; } = new();

    /// <summary>True for the one tick in which an admitted member's session ended without them leaving; a drop that may still reconnect is not an end.</summary>
    public bool MembershipJustEnded { get; private set; }

    /// <summary>How many sessions this client has started hosting or asked to join; changes once per start.</summary>
    public int SessionStarts { get; private set; }

    /// <summary>Starts a session under the campaign's usual code, or a random one when it has none.</summary>
    public void StartHosting(SessionCode? usualCode = null)
    {
        SessionStarts++;
        _hostAnnouncedAudiences = false;
        _fightView = FightView.None;
        _sceneView = SceneView.None;
        _hostSendsFights = null;
        _stream.Clear();
        _received.Clear();
        Membership.Undelivered = 0;
        Membership.ForgetClosing();
        Fight.Clear();
        Scene.Clear();
        _hosting.Start(usualCode);
    }

    public void StopHosting(DateTimeOffset endedAt)
    {
        // First, so that the fight and scene are saved whatever happens to the connection.
        Fight.Clear();
        Scene.Clear();
        _roster.PublishClosing(SessionClosing.DecidedByHost(endedAt));

        // After the farewell: the relay may stall on a joiner it closes, and members must hear it before that.
        _admissions.LapsePending();
        _hosting.Stop();
    }

    public void RequestJoin(SessionCode code) => RequestJoin(code, DisplayName.None);

    public void RequestJoin(SessionCode code, DisplayName name) => RequestJoin(code, name, null);

    public void RequestJoin(SessionCode code, DisplayName name, IReadOnlyList<Guid>? claimedParticipantIds)
    {
        SessionStarts++;
        _hostAnnouncedAudiences = false;
        _fightView = FightView.None;
        _sceneView = SceneView.None;
        _hostSendsFights = null;
        _stream.Clear();
        _received.Clear();
        Membership.Undelivered = 0;
        Membership.ForgetClosing();
        _resources.Release();
        _joiner.Request(code, name, claimedParticipantIds ?? []);
    }

    public void ReceiveJoinRequest(PendingAdmission request) => _admissions.Receive(request);

    public PendingAdmission? ReceiveJoinRequest(
        PeerCode peerCode,
        byte[] joinerPublicKey,
        DateTimeOffset now,
        RelinkClaim relink = default,
        DisplayName displayName = default,
        bool supportsAudiences = false,
        bool supportsFights = false,
        bool supportsNpcs = false) =>
        _admissions.Receive(
            peerCode,
            joinerPublicKey,
            now,
            relink,
            displayName,
            supportsAudiences,
            supportsFights,
            supportsNpcs);

    public AdmittedPeer Admit(PeerCode peerCode, SessionRole role = SessionRole.Player, bool asClaimed = false)
    {
        var peer = _admissions.Admit(peerCode, role, asClaimed);

        _roster.Publish();
        Fight.Joined(peer);
        Scene.Joined(peer);
        _parts.Stream.Announce(StreamEventKind.Joined, peerCode, string.Empty, DateTimeOffset.UtcNow);
        return peer;
    }

    public void Deny(PeerCode peerCode) => _admissions.Deny(peerCode);

    public bool CanAdmitAsClaimed(PendingAdmission request) => _admissions.CanAdmitAsClaimed(request);

    public void SynchroniseTransport() => _parts.SynchroniseTransport();

    public void Tick(TimeSpan sinceLastTick, DateTimeOffset now)
    {
        var before = Join.Phase;
        TickSession(sinceLastTick, now);
        if (!InAHostedSession)
        {
            Fight.Clear();
            Scene.Clear();
        }
        else
        {
            Scene.Tick(sinceLastTick);
        }

        MembershipJustEnded = before == JoinPhase.Admitted && Join.Phase != JoinPhase.Admitted;
        if (Join.Phase != before && !_parts.Liveness.JoinRequiresRelayConnection)
        {
            SynchroniseTransport();
        }

        Speakers.Learn(CurrentRoster);
    }

    private void TickSession(TimeSpan sinceLastTick, DateTimeOffset now)
    {
        _interruption.ApplyReportedFailure();
        Membership.SessionKey = _parts.Inbox.Drain(
            Join,
            Membership.Keys,
            Host,
            new InboundWiring(_admissions, _resources, _resolveRelink, _roster, _parts.Stream, Fight, Scene, _log, Reclaimed, ReclaimRefused, HostWentAway, HostCameBack)
                .For(now, Membership.SessionKey, content => HeardFromTheHost(content)),
            _log)
            ?? Membership.SessionKey;
        RetryAStrandedResume(sinceLastTick);
        _handshake.SendWhatIsDue();
        Membership.FlushWaiting();
        if (Join.Phase is JoinPhase.Failed or JoinPhase.Idle)
        {
            Membership.AbandonWaiting();
        }

        _admissions.ExpireLapsed(now);
        AnnounceLastingDrops(now);
        Membership.ExpireIfTheSessionHasClosed(now);

        if (_interruption.Tick(sinceLastTick))
        {
            if (InAHostedSession)
            {
                StopHosting(now);
            }
            else if (Join.Phase == JoinPhase.Admitted)
            {
                Join.Fail(SessionFailure.HostGone);
                SynchroniseTransport();
            }

            return;
        }

        if (_interruption.Reconnecting && !_link.IsReadyToSend)
        {
            if (_reconnect.Due(sinceLastTick))
            {
                SynchroniseTransport();
            }
        }
        else
        {
            _reconnect.Reset();
        }

        if (_timeouts.Advance(sinceLastTick, Host, Join, _handshake.RegistrationWasSent))
        {
            SynchroniseTransport();
        }
    }

    private void AnnounceLastingDrops(DateTimeOffset now)
    {
        if (!InAHostedSession)
        {
            return;
        }

        foreach (var peer in _admissions.DropLines.DueAt(now))
        {
            _parts.Stream.Announce(StreamEventKind.Dropped, peer, string.Empty, now);
        }
    }

    private void RetryAStrandedResume(TimeSpan sinceLastTick)
    {
        if (Join.Phase != JoinPhase.Admitted
            || !Join.Resuming
            || !_link.IsReadyToSend)
        {
            _sinceResumeSent = TimeSpan.Zero;
            return;
        }

        _sinceResumeSent += sinceLastTick;
        if (_sinceResumeSent >= ResumeRetryInterval)
        {
            _sinceResumeSent = TimeSpan.Zero;
            _handshake.ResendResume();
        }
    }

    private void Reclaimed()
    {
        _interruption.HostReconnected();
        _admissions.ForgetPending();
        _roster.Publish();
        Fight.LinkRestored();
        Scene.LinkRestored();
    }

    private void ReclaimRefused()
    {
        _hosting.Stop();
        _parts.Host.Fail(SessionFailure.ConnectionLost);
    }

    private bool InAJoinedSessionAsPlayer => !InAHostedSession && Join.Phase == JoinPhase.Admitted;

    private void HostWentAway()
    {
        if (InAJoinedSessionAsPlayer)
        {
            _interruption.HostWentAway();
        }
    }

    private void HostCameBack()
    {
        if (!InAJoinedSessionAsPlayer)
        {
            return;
        }

        // Until the host proves itself, whoever holds the code could come and go forever and so stop both clocks.
        if (!Join.AwaitingProof)
        {
            _interruption.HostCameBack();
        }

        _handshake.ResendResume();
    }

    public GraceWindow Grace => _interruption.Grace;

    /// <summary>Rises each time the path to the host breaks. What this player sent just before may be lost.</summary>
    public int Breaks => _interruption.Breaks;

    public string? ReconnectingLine =>
        ReconnectNotice.For(InAHostedSession, _interruption.Grace, _interruption.Seat);

    public bool InAJoinedSession => _interruption.InAJoinedSession;

    public bool InAHostedSession => _parts.Liveness.InAHostedSession;

    public void Fail(SessionFailure failure) => _interruption.Fail(failure);

    public void HostReconnected() => _interruption.HostReconnected();

    public void Detach() => _link.Detach();

    private void HeardFromTheHost(SessionContent content)
    {
        if (content.Roster is not null)
        {
            _hostAnnouncedAudiences = content.Audiences == true;
        }

        _received.Replace(content.Roster);
        _stream.Add(content.Entries);
        _fightView = content.Fight ?? _fightView;
        _sceneView = content.Scene ?? _sceneView;
        if (content.Fight is not null)
        {
            _hostSendsFights = true;
        }
        else if (content.Entries is not null)
        {
            _hostSendsFights ??= false;
        }

        Membership.HeardFromTheHost(content.ClosingAtUtcTicks);
        if (!InAHostedSession)
        {
            _interruption.Grace.HostReturned();
        }
    }

}
