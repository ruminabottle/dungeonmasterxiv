using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Campaigns;

/// <summary>Saves the DM's fight in the campaign being hosted, and brings it back when that is hosted again.</summary>
public sealed class FightSaver
{
    /// <summary>How long the first unsaved change waits, so that a burst becomes one write.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    private readonly CampaignStore _store;
    private readonly HostFight _fight;
    private readonly ICampaignStoreLog _log;

    // Holds more than one only when a write failed and another campaign was hosted since.
    private readonly HashSet<Campaign> _unwritten = [];

    private Campaign? _hosted;
    private int _seenRevision;
    private TimeSpan _waited;
    private bool _failureLogged;

    public FightSaver(CampaignStore store, HostFight fight, ICampaignStoreLog log)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(log);

        _store = store;
        _fight = fight;
        _log = log;
        _fight.LettingGo += HostingStopped;
    }

    /// <summary>Brings back the campaign's fight and follows it from now on. Call it once hosting has started.</summary>
    public void HostingStarted(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        _hosted = campaign;
        if (campaign.Fight is { } saved)
        {
            if (FightFile.TryLoad(saved, out var fight) && fight is not null)
            {
                _fight.Restore(fight);
            }
            else
            {
                _log.Warning(
                    $"The fight saved in campaign {campaign.CampaignId} could not be read, so the campaign opens "
                    + "without it. It stays in the campaign's file until a new fight is started.");
            }
        }

        _seenRevision = _fight.Revision;
    }

    public void Tick(TimeSpan sinceLastTick)
    {
        var wasWaiting = _unwritten.Count > 0;
        NoteChange();
        if (!wasWaiting)
        {
            _waited = TimeSpan.Zero;
            return;
        }

        _waited += sinceLastTick;
        if (_waited >= Delay)
        {
            Write();
        }
    }

    /// <summary>Writes any unsaved change without waiting.</summary>
    public void SaveNow()
    {
        NoteChange();
        Write();
    }

    private void HostingStopped()
    {
        if (_hosted is not null)
        {
            SaveNow();
            _hosted = null;
        }
    }

    private void NoteChange()
    {
        if (_hosted is not null && _fight.Revision != _seenRevision)
        {
            _seenRevision = _fight.Revision;
            _unwritten.Add(_hosted);
        }
    }

    /// <summary>Writes what is unsaved. A failed write stays unsaved, to be tried again after the same wait.</summary>
    private void Write()
    {
        _waited = TimeSpan.Zero;
        if (_hosted is not null && _unwritten.Contains(_hosted))
        {
            _hosted.Fight = _fight.Current is { } current ? FightFile.Save(current) : null;
        }

        foreach (var campaign in _unwritten.ToList())
        {
            // Saving a campaign deleted since would bring its file back.
            if (_store.Find(campaign.CampaignId) != campaign || TrySave(campaign))
            {
                _unwritten.Remove(campaign);
            }
        }
    }

    // Any exception here would otherwise stop the framework update, or a session from ending.
    private bool TrySave(Campaign campaign)
    {
        try
        {
            _store.Save(campaign);
            _failureLogged = false;
            return true;
        }
        catch (Exception failure)
        {
            if (!_failureLogged)
            {
                _log.Warning(
                    $"Could not save the fight in campaign {campaign.CampaignId}: {failure.Message}. "
                    + "The previous save has been kept and this will be tried again.");
                _failureLogged = true;
            }

            return false;
        }
    }
}
