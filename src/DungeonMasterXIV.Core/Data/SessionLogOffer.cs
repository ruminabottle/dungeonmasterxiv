using System;
using System.Collections.Generic;

namespace DungeonMasterXIV.Data;

/// <summary>Where a session-log offer stands: still open, kept, or declined (also when its time runs out).</summary>
public enum SessionLogOfferOutcome
{
    Pending,

    Kept,

    Declined,
}

/// <summary>Holds a session's log for a one-time keep-or-discard choice, dropping it if declined or out of time.</summary>
public sealed class SessionLogOffer
{
    private readonly TimeSpan _window;

    private long? _closesAtUtcTicks;

    private RetainedLog? _log;

    public SessionLogOffer(RetainedLog log, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(log);

        _log = log;
        _window = window;
    }

    public SessionLogOfferOutcome Outcome { get; private set; } = SessionLogOfferOutcome.Pending;

    public bool IsOpen => Outcome == SessionLogOfferOutcome.Pending;

    public int LineCount => RetainedLogFormat.LineCount(Held);

    public bool HasAnything => RetainedLogFormat.HasAnything(Held);

    public IReadOnlyList<string> Participants => RetainedLogFormat.Participants(Held);

    /// <summary>Starts the offer's time the first time a person can see it; later calls change nothing.</summary>
    public void Shown(long nowUtcTicks) => _closesAtUtcTicks ??= nowUtcTicks + _window.Ticks;

    public TimeSpan RemainingAt(long nowUtcTicks)
    {
        if (_closesAtUtcTicks is not { } closesAt)
        {
            return _window;
        }

        return nowUtcTicks >= closesAt ? TimeSpan.Zero : TimeSpan.FromTicks(closesAt - nowUtcTicks);
    }

    public RetainedLog Keep()
    {
        EnsureUnanswered();

        var kept = Held;
        Outcome = SessionLogOfferOutcome.Kept;

        return kept;
    }

    public void Decline()
    {
        EnsureUnanswered();

        _ = Held;
        Resolve();
    }

    public bool ElapseTo(long nowUtcTicks)
    {
        if (!IsOpen || _closesAtUtcTicks is not { } closesAt || nowUtcTicks < closesAt)
        {
            return false;
        }

        Resolve();

        return true;
    }

    private void EnsureUnanswered()
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException(
                "The offer has already been answered. A keep-or-lose choice is made once.");
        }
    }

    private RetainedLog Held =>
        _log ?? throw new InvalidOperationException(
            "The offer has resolved and the log is gone. A declined log is dropped, not retained.");

    private void Resolve()
    {
        Outcome = SessionLogOfferOutcome.Declined;
        _log = null;
    }
}
