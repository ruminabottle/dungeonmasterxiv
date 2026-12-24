using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace DungeonMasterXIV.Net;

/// <summary>A WebSocket connection to the relay that sends and receives binary envelope frames.</summary>
public sealed class WebSocketSessionTransport : ISessionTransport, IDisposable
{
    private readonly ISessionTransportLog _log;
    private volatile ClientWebSocket? _socket;
    private CancellationTokenSource? _lifetime;
    private bool _connecting;
    private Task _running = Task.CompletedTask;
    private Task _lingering = Task.CompletedTask;
    private readonly CancellationTokenSource _shutdown = new();

    private volatile ClientWebSocket? _connected;

    public WebSocketSessionTransport(ISessionTransportLog log) => _log = log;

    public event Action<SessionFailure>? Failed;

    public event Action<byte[]>? Received;

    public bool IsConnected => _connecting || _socket?.State == WebSocketState.Open;

    public bool IsReadyToSend =>
        ReferenceEquals(_connected, _socket) && _socket?.State == WebSocketState.Open;

    public void Connect(Uri relay)
    {
        ArgumentNullException.ThrowIfNull(relay);
        Disconnect();

        var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        var socket = new ClientWebSocket();
        _lifetime = lifetime;
        _socket = socket;
        _connecting = true;

        _socket.Options.KeepAliveInterval = TransportContract.KeepAliveInterval;
        _socket.Options.KeepAliveTimeout = TransportContract.KeepAliveTimeout;

        _socket.Options.CollectHttpResponseDetails = true;

        _log.Information("Connecting to the configured session relay.");

        _running = ConnectAsync(socket, ProtocolVersion.AppendTo(relay), lifetime.Token);
    }

    public void Disconnect()
    {
        _connecting = false;
        var lifetime = _lifetime;
        _lifetime = null;

        if (_socket is not { } socket)
        {
            lifetime?.Dispose();
            return;
        }

        _socket = null;
        _connected = null;

        if (lifetime is not null
            && (socket.State == WebSocketState.CloseReceived
                || (socket.State == WebSocketState.Open && SendClose(socket))))
        {
            // Left open until both sides have closed: cut off sooner, the relay takes it for a dropped host and holds the code.
            lifetime.CancelAfter(TransportShutdown.LingerTimeout);
            _lingering = Task.WhenAll(
                _lingering,
                _running.ContinueWith(
                    _ =>
                    {
                        socket.Dispose();
                        lifetime.Dispose();
                    },
                    TaskScheduler.Default));
        }
        else
        {
            socket.Dispose();
            lifetime?.Cancel();
            lifetime?.Dispose();
        }

        _log.Information("Session relay connection closed.");
    }

    public void Send(byte[] envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (_socket is not { State: WebSocketState.Open } socket || _lifetime is null)
        {
            return;
        }

        _ = socket.SendAsync(envelope, WebSocketMessageType.Binary, endOfMessage: true, _lifetime.Token);
    }

    public void Dispose()
    {
        var started = Stopwatch.GetTimestamp();
        Disconnect();
        var left = TransportShutdown.CloseTimeout - Stopwatch.GetElapsedTime(started);
        Task.WaitAny([_lingering], left > TimeSpan.Zero ? left : TimeSpan.Zero);
        _shutdown.Cancel();
    }

    /// <summary>Sends the close frame after everything already sent; false when that did not work in time.</summary>
    private bool SendClose(ClientWebSocket socket)
    {
        var failure = TransportShutdown.Close(
            token => socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, token),
            TransportShutdown.CloseTimeout);

        if (failure is not null)
        {
            _log.Warning(failure, "The session relay connection was disposed without a completed close handshake.");
        }

        return failure is null;
    }

    private static SessionFailure ClassifyRefusal(ClientWebSocket socket)
    {
        var stated = socket.HttpResponseHeaders is not null
            && socket.HttpResponseHeaders.TryGetValue(ProtocolVersion.Header, out var values)
                ? values.FirstOrDefault()
                : null;

        return ProtocolVersion.ClassifyRefusal(
            socket.HttpStatusCode == HttpStatusCode.UpgradeRequired,
            stated);
    }

    private async Task ConnectAsync(ClientWebSocket socket, Uri relay, CancellationToken token)
    {
        var opened = false;
        try
        {
            await socket.ConnectAsync(relay, token).ConfigureAwait(false);
            _connected = socket;
            opened = true;
            await ReceiveLoopAsync(socket, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception) when (!ReferenceEquals(socket, _socket))
        {
        }
        catch (Exception exception) when (exception is WebSocketException
                                              or OperationCanceledException
                                              or ObjectDisposedException
                                              or InvalidOperationException)
        {
            var failure = opened ? SessionFailure.ConnectionLost : ClassifyRefusal(socket);
            _log.Warning(
                exception,
                failure switch
                {
                    SessionFailure.ConnectionLost => "The connection to the session relay dropped.",
                    SessionFailure.RelayUnreachable => "Could not reach the session relay.",
                    _ => "The session relay refused this build's protocol version.",
                });
            Failed?.Invoke(failure);
        }
        finally
        {
            if (ReferenceEquals(socket, _socket))
            {
                _connecting = false;
            }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[8192];

        while (socket.State is WebSocketState.Open or WebSocketState.CloseSent && !token.IsCancellationRequested)
        {
            using var frame = new MemoryStream();
            ValueWebSocketReceiveResult result;

            do
            {
                result = await socket.ReceiveAsync(buffer.AsMemory(), token).ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    if (ReferenceEquals(socket, _socket))
                    {
                        _connecting = false;
                        Failed?.Invoke(SessionFailure.ConnectionLost);
                    }

                    await AnswerCloseAsync(socket, token).ConfigureAwait(false);
                    return;
                }

                frame.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (ReferenceEquals(socket, _socket))
            {
                Received?.Invoke(frame.ToArray());
            }
        }
    }

    /// <summary>Answers the relay's close, because it handles nothing more from the host until a player it closed has.</summary>
    private static async Task AnswerCloseAsync(ClientWebSocket socket, CancellationToken token)
    {
        try
        {
            if (socket.State == WebSocketState.CloseReceived)
            {
                using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
                bounded.CancelAfter(TransportShutdown.LingerTimeout);
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, bounded.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is WebSocketException
                                              or OperationCanceledException
                                              or ObjectDisposedException
                                              or InvalidOperationException)
        {
            // The drop is already reported, so a failed answer must not report it again.
        }
    }
}
