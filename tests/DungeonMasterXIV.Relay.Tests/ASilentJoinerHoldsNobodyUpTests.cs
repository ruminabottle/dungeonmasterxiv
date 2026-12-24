using System.Net.WebSockets;
using DungeonMasterXIV.Net;
using Xunit;

namespace DungeonMasterXIV.Relay.Tests;

/// <summary>A denied joiner that never answers the relay's close still hears the denial, and the host is served meanwhile.</summary>
public sealed class ASilentJoinerHoldsNobodyUpTests
{
    private static readonly SessionCode Code = SessionCode.FromValid("BCDFGH");
    private static readonly byte[] JoinerKey = [1, 2, 3];

    [Fact]
    public async Task TheHostIsServedWhileADeniedJoinerIgnoresItsClose()
    {
        using var giveUp = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var relay = RelayApp.Build(new RelayOptions { Port = 0, UseTls = false });
        await relay.StartAsync(giveUp.Token);
        var address = ProtocolVersion.AppendTo(
            new Uri($"ws://127.0.0.1:{RelayApp.BoundPort(relay)}{RelayEndpoint.SessionPath}"));

        using var host = new ClientWebSocket();
        using var joiner = new ClientWebSocket();
        await host.ConnectAsync(address, giveUp.Token);
        await joiner.ConnectAsync(address, giveUp.Token);

        await SendAsync(host, WireEnvelope.ForCodeRequest(Code), giveUp.Token);
        Assert.Equal(WireMessageType.CodeAccepted, await ReceiveAsync(host, giveUp.Token));
        await SendAsync(joiner, WireEnvelope.ForJoinHello(Code, JoinerKey), giveUp.Token);
        Assert.Equal(WireMessageType.JoinHello, await ReceiveAsync(host, giveUp.Token));

        await SendAsync(host, WireEnvelope.ForJoinDenied(Code, JoinerKey), giveUp.Token);
        Assert.Equal(WireMessageType.JoinDenied, await ReceiveAsync(joiner, giveUp.Token));
        Assert.Null(await ReceiveAsync(joiner, giveUp.Token));

        await SendAsync(host, WireEnvelope.ForCodeRequest(Code), giveUp.Token);
        Assert.Equal(WireMessageType.CodeRefused, await ReceiveAsync(host, giveUp.Token));
    }

    private static Task SendAsync(ClientWebSocket socket, WireEnvelope envelope, CancellationToken cancellationToken) =>
        socket.SendAsync(
            EnvelopeCodec.Encode(envelope), WebSocketMessageType.Binary, endOfMessage: true, cancellationToken);

    // Null means a close frame, which ClientWebSocket leaves unanswered.
    private static async Task<WireMessageType?> ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var result = await socket.ReceiveAsync(buffer, cancellationToken);
        if (result.MessageType == WebSocketMessageType.Close)
        {
            return null;
        }

        Assert.True(EnvelopeCodec.TryDecode(buffer[..result.Count], out var envelope));
        return envelope!.Type;
    }
}
