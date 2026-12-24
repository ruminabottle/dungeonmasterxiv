using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Data;

/// <summary>Converts a host's record, or the lines a member received, into log entries, naming each event kind.</summary>
public static class StreamLogProjection
{
    public static LoggedEntry From(StreamEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var privacy = entry.Privacy;
        return new LoggedEntry(
            new LoggedStamp(entry.Stamp.Sequence, entry.Stamp.AtUtcTicks),
            NameOf(entry.Kind),
            entry.Peer.Value,
            entry.Text,
            privacy is null ? null : AudienceNameOf(privacy.Audience.Kind),
            privacy?.Audience.To,
            privacy?.RevealedBy,
            privacy?.RevealedAtUtcTicks);
    }

    public static IReadOnlyList<LoggedEntry> From(IEnumerable<StreamEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries.Select(From).ToList();
    }

    /// <summary>A member's log, holding what their stream showed: placeholders stay placeholders and a blind roll keeps its "?".</summary>
    public static IReadOnlyList<LoggedEntry> From(IEnumerable<StreamLine> received)
    {
        ArgumentNullException.ThrowIfNull(received);

        // A kind this build does not know is not drawn, so it is not logged either.
        return received.Where(line => Enum.IsDefined(line.Kind)).Select(From).ToList();
    }

    private static LoggedEntry From(StreamLine line)
    {
        var withheld = line.Withheld == true;
        return new LoggedEntry(
            new LoggedStamp(line.Sequence, line.AtUtcTicks),
            NameOf(withheld ? StreamEventKind.Roll : line.Kind),
            line.Peer,
            ShownTextOf(line),
            withheld ? "withheld" : ReceivedAudienceNameOf(line.Audience),
            line.To,
            line.RevealedBy);
    }

    private static string ShownTextOf(StreamLine line)
    {
        if (line.Withheld == true)
        {
            // Any other placeholder names the player the roll was for.
            return line.Text is AudienceRules.ForTheDm or AudienceRules.ByTheDm ? line.Text : "rolled for a player";
        }

        return line.Audience == AudienceKind.Blind && line.RevealedBy is null
            ? line.Roll?.SummaryWithoutResult() ?? "?"
            : line.Text ?? string.Empty;
    }

    private static string? ReceivedAudienceNameOf(AudienceKind? kind) => kind switch
    {
        null or AudienceKind.Public => null,
        { } known when Enum.IsDefined(known) => AudienceNameOf(known),
        _ => "unknown",
    };

    private static string AudienceNameOf(AudienceKind kind) => kind switch
    {
        AudienceKind.DmSide => "dm-side",
        AudienceKind.Blind => "blind",
        AudienceKind.Player => "player",

        _ => throw new NotSupportedException(
            $"The log projection has not been taught the audience kind '{kind}'. "
            + "A new private audience kind needs a word here, or exports will throw."),
    };

    private static string NameOf(StreamEventKind kind) => kind switch
    {
        StreamEventKind.Message => "message",
        StreamEventKind.Roll => "roll",
        StreamEventKind.Joined => "joined",
        StreamEventKind.Left => "left",
        StreamEventKind.Dropped => "dropped",
        StreamEventKind.Reconnected => "reconnected",

        StreamEventKind.Gap => "gap",

        _ => throw new NotSupportedException(
            $"The log projection has not been taught the stream event kind '{kind}'. "
            + "The stream gained a kind after this file was written; teach it here rather than "
            + "letting an export invent or discard the line."),
    };
}
