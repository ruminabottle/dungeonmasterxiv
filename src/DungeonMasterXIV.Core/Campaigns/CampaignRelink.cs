using System;
using System.Linq;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Campaigns;

/// <summary>Resolves a joiner's claim against a campaign's participants into a relink claim.</summary>
public static class CampaignRelink
{
    public static RelinkClaim Resolve(Campaign? campaign, ParticipantClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);

        if (campaign is null || claim.FindIn(campaign.Participants.Select(known => known.ParticipantId)) is not { } claimed)
        {
            return RelinkClaim.None;
        }

        var participant = campaign.Participants.First(known => known.ParticipantId == claimed);
        return new RelinkClaim(true, participant.Label, participant.ParticipantId);
    }
}
