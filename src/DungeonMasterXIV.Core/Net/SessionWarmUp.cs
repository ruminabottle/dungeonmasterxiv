using System;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Encounters;

namespace DungeonMasterXIV.Net;

/// <summary>Runs the slow first use of what starting and ending a session needs, in the background, on throwaway objects and without connecting.</summary>
public sealed class SessionWarmUp
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    private static readonly Action[] Steps = [Keys, Saves, Messages, LogOffer, Closing];

    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _running;

    // On its own thread, so that a busy thread pool can't keep Stop waiting.
    private SessionWarmUp(ISessionTransportLog log) => _running = Task.Factory.StartNew(
        () => Run(log, _stopping.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    public static SessionWarmUp Start(ISessionTransportLog log) => new(log);

    /// <summary>Stops after the step under way and waits for it, but not for long.</summary>
    public void Stop()
    {
        _stopping.Cancel();
        Task.WaitAny([_running], StopTimeout);
    }

    private static void Run(ISessionTransportLog log, CancellationToken stopping)
    {
        try
        {
            foreach (var step in Steps)
            {
                if (stopping.IsCancellationRequested)
                {
                    return;
                }

                step();
            }
        }
        catch (Exception exception)
        {
            log.Warning(exception, "Preparing for the first session failed; starting one may pause the game briefly.");
        }
    }

    private static void Keys()
    {
        using var keys = new SessionKeyExchange();
        _ = keys.PublicKey;
    }

    private static void Saves()
    {
        var fight = new Fight();
        fight.AddMonsters("Monster", 1, 0, hidden: false);
        var saved = FightFile.Save(fight);
        FightFile.TryLoad(saved, out _);
        CampaignFileCodec.Serialize(new Campaign { Fight = saved });
    }

    private static void Messages()
    {
        SessionContentCodec.Encode(new SessionContent { ClosingAtUtcTicks = 0 });
        EnvelopeCodec.TryDecode(
            EnvelopeCodec.Encode(WireEnvelope.ForCodeRequest(SessionCodeGenerator.Next(), new byte[32])), out _);
    }

    private static void LogOffer()
    {
        var entry = new StreamEntry(new StreamStamp(1, 0), StreamEventKind.Message, PeerCode.FromGenerated(SessionCodeGenerator.Next().Value), "-");
        var log = new RetainedLog(Guid.Empty, 0, StreamLogProjection.From([entry]));
        var offer = new SessionLogOffer(log, TimeSpan.Zero);
        _ = offer.HasAnything && offer.Participants.Count > 0;
    }

    /// <summary>Closes a WebSocket that writes to memory, so nothing is connected.</summary>
    private static void Closing()
    {
        using var client = new ClientWebSocket();
        using var socket = WebSocket.CreateFromStream(new MemoryStream(), isServer: false, null, Timeout.InfiniteTimeSpan);
        TransportShutdown.Close(
            token => socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token), TransportShutdown.CloseTimeout);
    }
}
