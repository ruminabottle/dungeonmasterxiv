using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Campaigns;

/// <summary>Holds the campaign chosen for hosting, by default the last one hosted, and the one in use.</summary>
public sealed class HostingCampaign
{
    private readonly CampaignStore _store;

    private Guid? _picked;

    private bool _startNew;

    public HostingCampaign(CampaignStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
    }

    /// <summary>The campaign the next session resumes, or null when it starts a new one.</summary>
    public Campaign? Chosen =>
        _startNew ? null : (_picked is { } picked ? _store.Find(picked) : null) ?? MostRecent;

    public Campaign? Current { get; private set; }

    public IReadOnlyList<Campaign> Resumable => _store.Campaigns;

    private Campaign? MostRecent =>
        _store.Campaigns.MaxBy(campaign => campaign.LastHostedUtc ?? campaign.CreatedUtc);

    public void Choose(Guid campaignId)
    {
        _picked = campaignId;
        _startNew = false;
    }

    public void ChooseNew()
    {
        _picked = null;
        _startNew = true;
    }

    /// <summary>Opens the chosen campaign, or a new one, and makes it the default for the next session.</summary>
    public Campaign StartFor()
    {
        Current = Chosen ?? _store.Create(null);
        _picked = null;
        _startNew = false;

        Current.LastHostedUtc = DateTimeOffset.UtcNow;
        _store.TrySave(Current);
        return Current;
    }

    /// <summary>The code to ask the relay for first, or null when the campaign has no valid one yet.</summary>
    public SessionCode? UsualCode => SessionCode.TryParse(Current?.PreferredCode, out var code) ? code : null;

    /// <summary>Stores the code the relay accepted, so the next session asks for it; does nothing when it is already stored.</summary>
    public void CodeAccepted(SessionCode code)
    {
        if (Current is { } campaign && campaign.PreferredCode != code.Value)
        {
            _store.SetPreferredCode(campaign.CampaignId, code);
        }
    }

    public void Ended() => Current = null;

    /// <summary>Clears the current campaign whenever hosting is not running, including after a failed start.</summary>
    public void Follow(bool hosting)
    {
        if (!hosting)
        {
            Current = null;
        }
    }

    public bool LetsReturningPlayersIn => Current?.LetReturningPlayersIn == true;

    public void SetReturningPlayers(bool letIn)
    {
        if (Current is not { } campaign || campaign.LetReturningPlayersIn == letIn)
        {
            return;
        }

        campaign.LetReturningPlayersIn = letIn;
        _store.TrySave(campaign);
    }
}
