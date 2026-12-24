using System;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace DungeonMasterXIV.Net;

/// <summary>Queues incoming relay frames and applies them a few at a time, dropping any that throws, and returns any session key agreed.</summary>
public sealed class AdmissionInbox
{
    private const int FramesPerDrain = 8;

    private readonly object _gate = new();
    private readonly Queue<byte[]> _frames = new();
    private readonly HashSet<(WireMessageType, Type)> _reported = new();

    public void Receive(byte[] frame)
    {
        lock (_gate)
        {
            _frames.Enqueue(frame);
        }
    }

    public byte[]? Drain(
        JoinAttempt attempt,
        SessionKeyExchange? keys,
        HostSession? host = null,
        InboundHandlers handlers = default,
        ISessionTransportLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        var arriving = new InboundFrame(attempt, keys, host, handlers, log);
        byte[]? sessionKey = null;

        foreach (var frame in TakeSlice())
        {
            var type = WireMessageType.Unknown;
            try
            {
                if (!EnvelopeCodec.TryDecode(frame, out var envelope) || envelope is null)
                {
                    continue;
                }

                type = envelope.Type;
                sessionKey = arriving.Apply(envelope, sessionKey);
            }
            catch (Exception failure)
            {
                ReportDropped(type, failure, log);
            }
        }

        return sessionKey;
    }

    /// <summary>Logs each kind of failure once a session, without the exception's message, which can quote what a player sent.</summary>
    private void ReportDropped(WireMessageType type, Exception failure, ISessionTransportLog? log)
    {
        if (_reported.Add((type, failure.GetType())))
        {
            log?.Warning(
                $"Dropped a {type} message that could not be handled ({failure.GetType().Name}). The rest were "
                + $"handled as usual, and more like it this session are not logged.\n{failure.StackTrace}");
        }
    }

    private byte[][] TakeSlice()
    {
        lock (_gate)
        {
            var taking = Math.Min(_frames.Count, FramesPerDrain);
            var frames = new byte[taking][];

            for (var i = 0; i < taking; i++)
            {
                frames[i] = _frames.Dequeue();
            }

            return frames;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _frames.Clear();
        }

        _reported.Clear();
    }
}
