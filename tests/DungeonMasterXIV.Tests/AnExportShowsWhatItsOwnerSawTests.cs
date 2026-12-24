using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Data;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Rolls;
using Xunit;
using static DungeonMasterXIV.Tests.BaseChatFixture;

namespace DungeonMasterXIV.Tests;

/// <summary>A player's export holds their lines without what was withheld, and private lines are marked without naming anyone.</summary>
public sealed class AnExportShowsWhatItsOwnerSawTests
{
    [Fact]
    public void APlayersExportHoldsTheirLinesButNothingWithheldFromThem()
    {
        var host = Hosting(out var transport);
        using var eli = new SessionKeyExchange();
        using var mara = new SessionKeyExchange();
        AdmittedAs(host, Speaker, eli, "Eli");
        var maraCode = AdmittedAs(host, Listener, mara, "Mara");

        host.Say("welcome", Now);
        host.Say("only for mara", Now, MessageAudience.ToPlayer(maraCode.Value));
        host.ShareRoll(Rolled("1d6", 5), Now, MessageAudience.ToPlayer(maraCode.Value));
        transport.Deliver(SealedBy(eli, host, new SessionContent
        {
            Rolling = Rolled("1d20", 17),
            Audience = MessageAudience.Blind,
        }));
        host.Tick(TimeSpan.Zero, Now);

        var before = ExportFor(eli, host, transport);
        Assert.Contains("welcome", before, StringComparison.Ordinal);
        Assert.Contains("\tprivate\trolled for a player", before, StringComparison.Ordinal);
        Assert.Contains("\tprivate\t1d20 = ?", before, StringComparison.Ordinal);
        Assert.DoesNotContain("1d20 = 17", before, StringComparison.Ordinal);
        Assert.DoesNotContain("[17]", before, StringComparison.Ordinal);
        Assert.DoesNotContain("only for mara", before, StringComparison.Ordinal);
        Assert.DoesNotContain("1d6", before, StringComparison.Ordinal);
        Assert.DoesNotContain("Mara", before, StringComparison.Ordinal);

        Assert.True(host.Reveal(host.Recorded.Last().Stamp.Sequence, Now));
        Assert.Contains("\trevealed\t1d20 = 17 [17]", ExportFor(eli, host, transport), StringComparison.Ordinal);
    }

    [Fact]
    public void PrivateLinesAreMarkedWithoutSayingWhoTheyWereFor()
    {
        var host = Hosting(out _);
        using var mara = new SessionKeyExchange();
        var maraCode = AdmittedAs(host, Listener, mara, "Mara");

        host.Say("hello all", Now);
        host.Say("psst", Now, MessageAudience.ToPlayer(maraCode.Value));
        host.ShareRoll(Rolled("1d6", 5), Now, MessageAudience.DmSide);
        host.Reveal(host.Recorded.Last().Stamp.Sequence, Now);

        var exported = Export(StreamLogProjection.From(host.Recorded));

        Assert.Contains("\t\thello all", exported, StringComparison.Ordinal);
        Assert.Contains("\tprivate\tpsst", exported, StringComparison.Ordinal);
        Assert.Contains("\trevealed\t1d6 = 5 [5]", exported, StringComparison.Ordinal);
        Assert.DoesNotContain("Mara", exported, StringComparison.Ordinal);
        Assert.DoesNotContain(maraCode.Value, exported, StringComparison.Ordinal);
    }

    private static SharedRoll Rolled(string expression, int die) =>
        SharedRoll.From(expression, new RollEvaluator(new ScriptedDieRoller(die)).Evaluate(expression));

    /// <summary>The export of what a member holds: the latest line at each number, as a reveal replaces its placeholder.</summary>
    private static string ExportFor(SessionKeyExchange member, SessionCoordinator host, CapturingTransport transport) =>
        Export(StreamLogProjection.From(
            StampedLinesFor(member, host, transport).GroupBy(line => line.Sequence).Select(lines => lines.Last())));

    private static string Export(IReadOnlyList<LoggedEntry> entries) =>
        SessionExportFormat.Write(new RetainedLog(Guid.Empty, Now.UtcTicks, entries));

    private static PeerCode AdmittedAs(SessionCoordinator host, string code, SessionKeyExchange keys, string name)
    {
        var peerCode = PeerCodes.Of(code);
        host.ReceiveJoinRequest(
            peerCode, keys.PublicKey, Now, displayName: DisplayName.OrNone(name), supportsAudiences: true);
        host.Admit(peerCode);
        return peerCode;
    }
}
