using System.Net.WebSockets;
using DungeonMasterXIV.Relay.Diagnostics;
using Microsoft.Extensions.Hosting;

namespace DungeonMasterXIV.Relay.Transport;

/// <summary>Serves one WebSocket connection, passing messages to the hub; an oversized message ends it.</summary>
public sealed class WebSocketRelayEndpoint(
    RelayHub hub,
    ConnectionDirectory directory,
    RelayLog log,
    RelayOptions options,
    IHostApplicationLifetime lifetime)
{
    private readonly RelayHub _hub = hub;
    private readonly ConnectionDirectory _directory = directory;
    private readonly RelayLog _log = log;
    private readonly RelayOptions _options = options;

    private readonly IHostApplicationLifetime _lifetime = lifetime;

    public async Task ServeAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(socket);

        var connectionId = Guid.NewGuid().ToString("n");
        await using var connection = new WebSocketRelayConnection(connectionId, socket, _options.OutboundQueueCapacity);

        _directory.Add(connection);
        _log.ConnectionOpened(connectionId);

        var reason = "closed by peer";
        var closedCleanly = false;
        try
        {
            closedCleanly = await PumpAsync(socket, connection, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException
            || (exception is WebSocketException && cancellationToken.IsCancellationRequested))
        {
            reason = _lifetime.ApplicationStopping.IsCancellationRequested
                ? "relay shutting down"
                : "closed by peer without a close frame";
        }
        catch (WebSocketException exception)
        {
            reason = $"transport error: {exception.WebSocketErrorCode}";
        }
        catch (Exception exception)
        {
            reason = "faulted";
            _log.ConnectionFaulted(connectionId, exception);
        }
        finally
        {
            await _hub
                .DisconnectAsync(
                    connection,
                    connection.FellBehind ? "dropped: outbound queue full" : reason,
                    cancellationToken,
                    closedCleanly && !connection.FellBehind)
                .ConfigureAwait(false);
        }
    }

    private static async Task CloseQuietlyAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            await socket
                .CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (WebSocketException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> PumpAsync(
        WebSocket socket,
        WebSocketRelayConnection connection,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[_options.ReceiveChunkBytes];

        while (socket.State is WebSocketState.Open or WebSocketState.CloseSent)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult result;

            do
            {
                // Not cancelled when the client disconnects, so a close frame it sent just before is still read.
                result = await socket.ReceiveAsync(buffer, CancellationToken.None).ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    // Starts the close deadline, so a client that has stopped reading can't stall the answer to its close.
                    await connection.CloseAsync(cancellationToken).ConfigureAwait(false);
                    await CloseQuietlyAsync(socket, cancellationToken).ConfigureAwait(false);
                    return true;
                }

                if (message.Length + result.Count > _options.MaxMessageBytes)
                {
                    _log.ConnectionRejected(connection.Id, "message exceeded MaxMessageBytes");
                    return false;
                }

                message.Write(buffer.AsSpan(0, result.Count));
            }
            while (!result.EndOfMessage);

            // Until a client the relay is closing answers, what it still sends is read and ignored.
            if (connection.Closing)
            {
                continue;
            }

            await _hub.ReceiveAsync(connection, message.ToArray(), cancellationToken).ConfigureAwait(false);
        }

        return false;
    }
}
