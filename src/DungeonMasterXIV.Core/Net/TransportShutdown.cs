using System;
using System.Threading;
using System.Threading.Tasks;

namespace DungeonMasterXIV.Net;

/// <summary>Sends a connection's close within a time limit and returns any failure; disposing it is left to the caller.</summary>
public static class TransportShutdown
{
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>How long a closed connection may wait in the background for the relay to finish with it.</summary>
    public static readonly TimeSpan LingerTimeout = TimeSpan.FromSeconds(10);

    public static Exception? Close(Func<CancellationToken, Task> closeAsync, TimeSpan bound)
    {
        ArgumentNullException.ThrowIfNull(closeAsync);

        try
        {
            using var bounded = new CancellationTokenSource(bound);

            return closeAsync(bounded.Token).Wait(bound)
                ? null
                : new TimeoutException($"The close handshake did not complete within {bound}.");
        }
        catch (Exception exception)
        {
            return exception is AggregateException { InnerException: { } inner } ? inner : exception;
        }
    }
}
