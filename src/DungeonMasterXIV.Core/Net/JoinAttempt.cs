using System;
using System.Security.Cryptography;

namespace DungeonMasterXIV.Net;

/// <summary>Tracks a joiner's request to join a session from first contact through the host's decision.</summary>
public sealed class JoinAttempt
{
    public static readonly TimeSpan ContactTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The host's own window and a little longer, so its answer comes first when it is still there to give one.</summary>
    public static readonly TimeSpan DecisionTimeout = AdmissionDeadline.Window + TimeSpan.FromSeconds(10);

    /// <summary>How far short of the host's window a lapse must fall to mean the session ended.</summary>
    private static readonly TimeSpan EarlyBy = TimeSpan.FromSeconds(10);

    private TimeSpan _waitedForDecision;

    public JoinPhase Phase { get; private set; } = JoinPhase.Idle;

    public SessionCode? Code { get; private set; }

    public SessionFailure Failure { get; private set; } = SessionFailure.None;

    public AdmissionDeadline? Deadline { get; private set; }

    public bool MayReceiveSessionState => Phase == JoinPhase.Admitted;

    public Guid? ParticipantId { get; private set; }

    public byte[]? HostPublicKey { get; private set; }

    public bool Resuming { get; private set; }

    public void StartResuming()
    {
        if (Phase == JoinPhase.Admitted)
        {
            Resuming = true;
        }
    }

    public const int ChallengeBytes = 16;

    private byte[]? _challenge;
    private bool _hostProvesResumes;

    /// <summary>The bytes the host must send back. The same for every try until one is answered, as a late answer may be the only one.</summary>
    public byte[] ChallengeTheHost() => _challenge ??= RandomNumberGenerator.GetBytes(ChallengeBytes);

    public void HostWillProveResumes() => _hostProvesResumes = true;

    /// <summary>True from the first resume sent until its answer proves that the host is at the other end.</summary>
    public bool AwaitingProof => Resuming && _hostProvesResumes && _challenge is not null;

    /// <summary>Ends the resume if the answer proves the host, or if the host is too old to prove itself.</summary>
    public bool TryConfirmResume(byte[]? answered)
    {
        if (_hostProvesResumes && (_challenge is null || !CryptographicOperations.FixedTimeEquals(_challenge, answered)))
        {
            return false;
        }

        Resuming = false;
        _challenge = null;
        return true;
    }

    private void ForgetTheHost()
    {
        HostPublicKey = null;
        ParticipantId = null;
        Resuming = false;
        _challenge = null;
        _hostProvesResumes = false;
    }

    public void SeatExpired()
    {
        if (Phase != JoinPhase.Admitted)
        {
            return;
        }

        Resuming = false;
        Fail(SessionFailure.SeatExpired);
    }

    public void Request(SessionCode code)
    {
        Phase = JoinPhase.Contacting;
        Code = code;
        Failure = SessionFailure.None;
        Deadline = null;
        ForgetTheHost();
    }

    public void Left()
    {
        Phase = JoinPhase.Idle;
        Code = null;
        Failure = SessionFailure.None;
        Deadline = null;
        ForgetTheHost();
    }

    public void HostKeyOffered(byte[] hostPublicKey)
    {
        ArgumentNullException.ThrowIfNull(hostPublicKey);

        // The first key stands: the request is sealed to it, and a later one must not pass for the host that was asked.
        if (Phase != JoinPhase.Contacting || HostPublicKey is not null)
        {
            return;
        }

        HostPublicKey = (byte[])hostPublicKey.Clone();
    }

    /// <summary>True when this is the key of the host this client asked to join, so another host under the same code is not taken for it.</summary>
    public bool JoinedWith(byte[] hostPublicKey) => HostPublicKey.AsSpan().SequenceEqual(hostPublicKey);

    public void AwaitDecision(AdmissionDeadline? deadline = null)
    {
        if (Phase != JoinPhase.Contacting)
        {
            return;
        }

        Phase = JoinPhase.AwaitingDecision;
        Deadline = deadline;
        _waitedForDecision = TimeSpan.Zero;
    }

    /// <summary>True when the request lapsed before the DM's time was up, which happens only when they end the session.</summary>
    public bool SessionEndedUnanswered { get; private set; }

    public void Lapsed()
    {
        SessionEndedUnanswered = _waitedForDecision < AdmissionDeadline.Window - EarlyBy;
        Phase = JoinPhase.Lapsed;
        Failure = SessionFailure.None;
    }

    public bool MayRequestAgain => Phase is JoinPhase.Lapsed or JoinPhase.Failed or JoinPhase.Idle;

    public TimeSpan RemainingAt(DateTimeOffset now) =>
        Deadline?.RemainingAt(now) ?? TimeSpan.Zero;

    public void Admitted()
    {
        if (Phase != JoinPhase.AwaitingDecision)
        {
            return;
        }

        Phase = JoinPhase.Admitted;
    }

    public void ToldItIsParticipant(Guid participantId)
    {
        if (Phase != JoinPhase.Admitted)
        {
            return;
        }

        ParticipantId = participantId;
    }

    public void Denied()
    {
        Phase = JoinPhase.Denied;
        Failure = SessionFailure.None;
    }

    public void Fail(SessionFailure failure)
    {
        Phase = JoinPhase.Failed;
        Failure = failure;
    }

    public bool ExpireIfContactTimedOut(TimeSpan elapsedSinceRequest)
    {
        if (Phase != JoinPhase.Contacting || elapsedSinceRequest < ContactTimeout)
        {
            return false;
        }

        Fail(HostPublicKey is not null ? SessionFailure.HostDidNotTakeRequest : SessionFailure.RelayUnreachable);
        return true;
    }

    /// <summary>Timed from the pending notice, not the deadline's clock time, so a wrong clock cannot end the wait early.</summary>
    public bool ExpireIfDecisionOverdue(TimeSpan elapsedSinceAsked)
    {
        if (Phase != JoinPhase.AwaitingDecision)
        {
            return false;
        }

        _waitedForDecision = elapsedSinceAsked;
        if (elapsedSinceAsked < DecisionTimeout)
        {
            return false;
        }

        Lapsed();
        return true;
    }
}
