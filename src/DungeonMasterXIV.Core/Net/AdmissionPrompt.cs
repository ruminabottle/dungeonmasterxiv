using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonMasterXIV.Net;

/// <summary>Supplies the headline and favoured choice the host sees for a join request.</summary>
public static class AdmissionPrompt
{
    public static AdmissionAction Favoured(PendingAdmission request) => AdmissionAction.None;

    public static string Headline(PendingAdmission request) =>
        request.Relink is { Matched: true, Label: { Length: > 0 } label }
            ? $"{request.DisplayName} ({request.PeerCode}) is asking to relink as {label}"
            : $"{request.DisplayName} ({request.PeerCode}) is asking to join";

    /// <summary>A warning that someone at the table already has this name, or null.</summary>
    public static string? SameName(PendingAdmission request, IReadOnlyList<RosterEntry> table) =>
        request.DisplayName.WasStated
        && table.Any(entry => string.Equals(entry.DisplayName, request.DisplayName.Value, StringComparison.OrdinalIgnoreCase))
            ? $"Someone called {request.DisplayName} is already here."
            : null;
}
