using System;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Rolls;
using Xunit;
using static DungeonMasterXIV.Tests.BaseChatFixture;

namespace DungeonMasterXIV.Tests;

/// <summary>A roll no real client can make is dropped, and the messages that arrived with it still go through.</summary>
public sealed class ABadRollLeavesTheRestOfTheBatchTests
{
    [Fact]
    public void AMessageBehindABadRollStillReachesTheTable()
    {
        var host = Hosting(out var transport);
        using var member = new SessionKeyExchange();
        using var listener = new SessionKeyExchange();
        Admitted(host, Speaker, member);
        Admitted(host, Listener, listener);

        var badRoll = new SharedRoll("1d20", null, new[] { new RolledDie(20, int.MinValue) }, 1, null);
        transport.Deliver(SealedBy(member, host, new SessionContent { Rolling = badRoll }));
        transport.Deliver(SealedBy(member, host, new SessionContent { Saying = "still here" }));
        host.Tick(TimeSpan.Zero, Now);

        var lines = StampedLinesFor(listener, host, transport);
        Assert.DoesNotContain(lines, line => line.Kind == StreamEventKind.Roll);
        Assert.Contains(lines, line => line.Text == "still here");
    }
}
