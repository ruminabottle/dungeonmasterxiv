using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Chat;

namespace DungeonMasterXIV.Net;

/// <summary>Checks a member's chat message, roll or fight request and sends it to the host sealed, holding it while the path is down.</summary>
internal sealed class MemberMessage
{
    public const string NotInASession = "You're not in a session. Start or join one first.";

    private readonly RelayLink _link;
    private readonly Func<SessionCode?> _code;
    private readonly Func<byte[]?> _sessionKey;
    private readonly Func<bool> _pathDown;
    private readonly Queue<SessionContent> _waiting = new();

    public MemberMessage(RelayLink link, Func<SessionCode?> code, Func<byte[]?> sessionKey, Func<bool> pathDown)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(sessionKey);
        ArgumentNullException.ThrowIfNull(pathDown);

        _link = link;
        _code = code;
        _sessionKey = sessionKey;
        _pathDown = pathDown;
    }

    public int Waiting => _waiting.Count;

    public MessageDraft Say(string? text, MessageLimits limits, MessageAudience? audience = null)
    {
        var draft = MessageDraft.Compose(text, limits);
        if (!draft.IsAccepted)
        {
            return draft;
        }

        if (_code() is null || _sessionKey() is null)
        {
            return new MessageDraft(null, MessageFault.NotInASession, NotInASession);
        }

        _waiting.Enqueue(new SessionContent { Saying = draft.Text!, Audience = audience?.ForSending(isRoll: false) });
        Flush();
        return draft;
    }

    /// <summary>Queues a roll for the host; returns why it cannot be shared, or null once it is queued.</summary>
    public string? ShareRoll(SharedRoll roll, MessageAudience? audience = null)
    {
        ArgumentNullException.ThrowIfNull(roll);

        if (roll.RefusalToShare() is { } refusal)
        {
            return refusal;
        }

        if (_code() is null || _sessionKey() is null)
        {
            return NotInASession;
        }

        _waiting.Enqueue(new SessionContent { Rolling = roll, Audience = audience?.ForSending(isRoll: true) });
        Flush();
        return null;
    }

    /// <summary>Queues a fight request for the host; false when there is no session to send it to.</summary>
    public bool Request(FightRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_code() is null || _sessionKey() is null)
        {
            return false;
        }

        _waiting.Enqueue(new SessionContent { FightRequest = request });
        Flush();
        return true;
    }

    public void Flush()
    {
        while (_waiting.Count > 0 && !_pathDown() && _code() is { } code && _sessionKey() is { } key)
        {
            var plaintext = SessionContentCodec.Encode(_waiting.Dequeue());
            var sealedPayload = SessionCipher.Seal(
                key, plaintext, WireEnvelope.AssociatedDataFor(code, WireMessageType.SessionPayload));
            _link.Send(EnvelopeCodec.Encode(WireEnvelope.ForSessionPayload(code, sealedPayload)));
        }
    }

    /// <summary>Drops everything waiting; returns how many were messages or rolls, which the player is told about.</summary>
    public int Abandon()
    {
        var undelivered = _waiting.Count(content => content.FightRequest is null);
        _waiting.Clear();
        return undelivered;
    }
}
