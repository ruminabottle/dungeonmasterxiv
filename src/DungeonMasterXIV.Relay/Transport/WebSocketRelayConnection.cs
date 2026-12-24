using System.Net.WebSockets;
using System.Threading.Channels;

namespace DungeonMasterXIV.Relay.Transport;

/// <summary>A relay connection over a WebSocket that queues outbound messages and its close, and aborts if the queue fills or the close goes unanswered.</summary>
public sealed class WebSocketRelayConnection : IRelayConnection, IAsyncDisposable
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

    private readonly WebSocket _socket;
    private readonly Channel<byte[]> _outbound;
    private readonly CancellationTokenSource _aborting = new();
    private readonly CancellationTokenSource _closeDeadline = new();
    private readonly CancellationTokenRegistration _abortAtDeadline;
    private readonly Task _pump;

    private volatile bool _closing;

    public WebSocketRelayConnection(string id, WebSocket socket, int queueCapacity)
    {
        Id = id;
        _socket = socket;
        _outbound = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(queueCapacity)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        _abortAtDeadline = _closeDeadline.Token.Register(_socket.Abort);
        _pump = Task.Run(DrainAsync);
    }

    public string Id { get; }

    public bool FellBehind { get; private set; }

    public bool Closing => _closing;

    public ValueTask SendAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        if (_outbound.Writer.TryWrite(bytes) || _closing)
        {
            return ValueTask.CompletedTask;
        }

        FellBehind = true;
        _outbound.Writer.TryComplete();
        _socket.Abort();
        return ValueTask.CompletedTask;
    }

    // Callers act for other connections, so this only queues the close; the deadline covers sending it and the answer.
    public ValueTask CloseAsync(CancellationToken cancellationToken)
    {
        if (_closing)
        {
            return ValueTask.CompletedTask;
        }

        _closing = true;
        _outbound.Writer.TryComplete();

        try
        {
            _closeDeadline.CancelAfter(CloseTimeout);
        }
        catch (ObjectDisposedException)
        {
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _closing = true;
        _outbound.Writer.TryComplete();
        await _aborting.CancelAsync().ConfigureAwait(false);
        await _pump.ConfigureAwait(false);
        await _abortAtDeadline.DisposeAsync().ConfigureAwait(false);
        _closeDeadline.Dispose();
        _aborting.Dispose();
    }

    private async Task DrainAsync()
    {
        try
        {
            await foreach (var bytes in _outbound.Reader.ReadAllAsync(_aborting.Token).ConfigureAwait(false))
            {
                if (_socket.State != WebSocketState.Open)
                {
                    return;
                }

                await _socket
                    .SendAsync(bytes, WebSocketMessageType.Binary, endOfMessage: true, _aborting.Token)
                    .ConfigureAwait(false);
            }

            if (_socket.State == WebSocketState.Open)
            {
                await _socket
                    .CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, _aborting.Token)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
