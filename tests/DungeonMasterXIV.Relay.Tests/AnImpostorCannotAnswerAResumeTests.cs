using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using Xunit;

namespace DungeonMasterXIV.Relay.Tests;

/// <summary>Someone who takes a finished session's code cannot pass for its host by sending the host's old frames again.</summary>
public sealed class AnImpostorCannotAnswerAResumeTests
{
    [Fact]
    public void OldFramesChangeNothingAndTheSeatExpires()
    {
        var relay = new LoopbackRelay();
        var host = relay.Connect("host");
        var player = relay.Connect("player");

        host.StartHosting();
        relay.RunUntil(() => host.Host.Phase == HostingPhase.Hosting);
        var code = host.Host.Code!.Value;
        player.RequestJoin(code, DisplayName.OrNone("Tuka"), null);
        relay.RunUntil(() => host.Admissions.Pending.Count == 1);
        host.Admit(host.Admissions.Pending[0].PeerCode);
        host.Fight.New();
        relay.RunUntil(() => player.CurrentFightView.Phase == FightViewPhase.Setup);
        var oldFrames = relay.Seen.Where(frame => TypeOf(frame) == WireMessageType.SessionPayload).ToArray();
        host.Fight.End();
        relay.RunUntil(() => player.CurrentFightView.Phase == FightViewPhase.None);
        var hostKey = player.Join.HostPublicKey!;

        relay.Drop("player");
        host.StopHosting(DateTimeOffset.UnixEpoch);
        var impostor = relay.Dial("impostor");
        var answered = 0;
        impostor.Received += frame =>
        {
            if (EnvelopeCodec.TryDecode(frame, out var resume) && resume!.Type == WireMessageType.Resume)
            {
                impostor.Send(EnvelopeCodec.Encode(WireEnvelope.ForJoinAccepted(code, resume.PublicKey!, hostKey)));
                Array.ForEach(oldFrames, impostor.Send);
                answered++;
            }
        };
        impostor.Send(EnvelopeCodec.Encode(WireEnvelope.ForCodeRequest(code)));

        relay.RunUntil(() => answered == 1, TimeSpan.FromSeconds(1));
        var rounds = 0;
        relay.RunUntil(() => ++rounds > 10);
        Assert.Equal(FightViewPhase.None, player.CurrentFightView.Phase);
        Assert.True(player.Join.Resuming);

        relay.RunUntil(() => player.Join.Phase == JoinPhase.Failed, TimeSpan.FromSeconds(5));
        Assert.Equal(SessionFailure.SeatExpired, player.Join.Failure);
    }

    private static WireMessageType? TypeOf(byte[] frame) =>
        EnvelopeCodec.TryDecode(frame, out var envelope) ? envelope!.Type : null;
}
