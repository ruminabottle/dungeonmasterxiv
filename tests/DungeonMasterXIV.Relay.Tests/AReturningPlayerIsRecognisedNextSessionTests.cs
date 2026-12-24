using DungeonMasterXIV.Campaigns;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Tests;
using Xunit;

namespace DungeonMasterXIV.Relay.Tests;

/// <summary>A player from a campaign's last session is recognised in the next one, under the same code or a new one, without sending their id.</summary>
public sealed class AReturningPlayerIsRecognisedNextSessionTests
{
    [Fact]
    public void APlayerFromLastWeekIsOfferedTheirOwnEntry()
    {
        var relay = new LoopbackRelay();
        var archive = new MemoryArchive();
        var memory = new RelinkMemory();

        var lastWeek = Play(relay, archive, memory, "last week");
        var thisWeek = Play(relay, archive, memory, "this week", crash: true);
        var afterTheCrash = Play(relay, archive, memory, "after the crash");

        Assert.False(lastWeek.Relink.Matched);
        Assert.Equal("Ysera", thisWeek.Relink.Label);
        Assert.Equal("Ysera", afterTheCrash.Relink.Label);
        Assert.Equal(new CampaignStore(archive, new SilentStoreLog()).Campaigns[0].PreferredCode, Assert.Single(memory.All()).SessionCode);
        Assert.Single(Assert.Single(new CampaignStore(archive, new SilentStoreLog()).Campaigns).Participants);
    }

    /// <summary>One session on freshly started clients; returns the join request the DM was shown. After a crash the relay still holds the code.</summary>
    private static PendingAdmission Play(LoopbackRelay relay, MemoryArchive archive, RelinkMemory memory, string week, bool crash = false)
    {
        var store = new CampaignStore(archive, new SilentStoreLog());
        var campaign = new HostingCampaign(store);
        var host = relay.Connect($"host {week}", new SessionCapabilities(
            MintParticipant: name => store.AddParticipant(campaign.Current!.CampaignId, name.Value)?.ParticipantId,
            ResolveRelink: claimed => CampaignRelink.Resolve(campaign.Current, claimed)));
        var player = relay.Connect($"player {week}");

        campaign.StartFor();
        host.StartHosting(campaign.UsualCode);
        relay.RunUntil(() => host.Host.Phase == HostingPhase.Hosting);
        var code = host.Host.Code!.Value;
        campaign.CodeAccepted(code);

        player.RequestJoin(code, DisplayName.OrNone("Ysera"), memory.IdsToProve(code));
        relay.RunUntil(() => host.Admissions.Pending.Count == 1);
        var request = host.Admissions.Pending[0];
        AssertTheRequestCarriesOnlyProofs(relay, host);
        host.Admit(request.PeerCode, asClaimed: true);
        relay.RunUntil(() => player.Join.Phase == JoinPhase.Admitted);
        memory.Remember(code, player.Join.ParticipantId!.Value);

        if (!crash)
        {
            host.StopHosting(DateTimeOffset.UtcNow);
        }

        player.Membership.Leave();
        return request;
    }

    private static void AssertTheRequestCarriesOnlyProofs(LoopbackRelay relay, SessionCoordinator host)
    {
        var sent = relay.Seen
            .Select(frame => EnvelopeCodec.TryDecode(frame, out var envelope) ? envelope! : null)
            .Last(envelope => envelope?.Type == WireMessageType.JoinRequest)!;
        var key = host.HostKeys!.DeriveSharedKey(sent.PublicKey!, host.Host.Code!.Value);
        var details = JoinDetailsCodec.TryOpen(key, sent)!;

        Assert.Null(details.ParticipantId);
        Assert.Equal(ParticipantProof.ListLength, details.Proofs!.Count);
    }
}
