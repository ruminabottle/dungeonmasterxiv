using System;
using System.Collections.Generic;
using System.Linq;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;

namespace DungeonMasterXIV.Campaigns;

/// <summary>Saves the DM's fight and scene in the campaign being hosted, and brings them back when that is hosted again.</summary>
public sealed class CampaignSaver
{
    /// <summary>How long the first unsaved change waits, so that a burst becomes one write.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    private readonly CampaignStore _store;
    private readonly HostFight _fight;
    private readonly HostScene _scene;
    private readonly ICampaignStoreLog _log;

    // Holds more than one only when a write failed and another campaign was hosted since.
    private readonly HashSet<Campaign> _unwritten = [];

    private readonly HashSet<Campaign> _failureLogged = [];

    private Campaign? _hosted;
    private int _seenFight;
    private int _seenScene;

    // Kept apart, so that saving one never overwrites the other when it could not be read.
    private bool _fightChanged;
    private bool _sceneChanged;
    private TimeSpan _waited;

    public CampaignSaver(CampaignStore store, HostFight fight, HostScene scene, ICampaignStoreLog log)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(log);

        _store = store;
        _fight = fight;
        _scene = scene;
        _log = log;
        _fight.LettingGo += HostingStopped;
    }

    /// <summary>Brings back the campaign's fight and scene and follows them from now on. Call it once hosting has started.</summary>
    public void HostingStarted(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        _hosted = campaign;
        var fightUnread = false;
        if (campaign.Fight is { } saved)
        {
            if (FightFile.TryLoad(saved, out var fight) && fight is not null)
            {
                _fight.Restore(fight);
            }
            else
            {
                fightUnread = true;
                _log.Warning(
                    $"The fight saved in campaign {campaign.CampaignId} could not be read, so the campaign opens "
                    + "without it. It stays in the campaign's file until a new fight is started.");
            }
        }

        if (campaign.Scene is { } savedScene)
        {
            if (SceneFile.TryLoad(savedScene, out var scene) && scene is not null)
            {
                _scene.Restore(scene, fightUnread);
            }
            else
            {
                _log.Warning(
                    $"The NPCs saved in campaign {campaign.CampaignId} could not be read, so the campaign opens "
                    + "without them. They stay in the campaign's file until a new one is placed.");
                _scene.SavedOneIsUnreadable();
            }
        }

        _seenFight = _fight.Revision;
        _seenScene = _scene.Revision;
        _fightChanged = false;
        _sceneChanged = false;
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
        if (_hosted is null)
        {
            return;
        }

        if (_fight.Revision != _seenFight)
        {
            _seenFight = _fight.Revision;
            _fightChanged = true;
            _unwritten.Add(_hosted);
        }

        if (_scene.Revision != _seenScene)
        {
            _seenScene = _scene.Revision;
            _sceneChanged = true;
            _unwritten.Add(_hosted);
        }
    }

    /// <summary>Writes what is unsaved. A failed write stays unsaved, to be tried again after the same wait.</summary>
    private void Write()
    {
        _waited = TimeSpan.Zero;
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
            if (campaign == _hosted && _fightChanged)
            {
                campaign.Fight = _fight.ToSave is { } current ? FightFile.Save(current) : null;
                _fightChanged = false;
            }

            if (campaign == _hosted && _sceneChanged)
            {
                campaign.Scene = _scene.ToSave is { Npcs.Count: > 0 } placed ? SceneFile.Save(placed) : null;
                _sceneChanged = false;
            }

            _store.Save(campaign);
            _failureLogged.Remove(campaign);
            return true;
        }
        catch (Exception failure)
        {
            if (_failureLogged.Add(campaign))
            {
                _log.Warning(
                    $"Could not save the fight and NPCs in campaign {campaign.CampaignId}: {failure.Message}. "
                    + "The previous save has been kept and this will be tried again.");
            }

            return false;
        }
    }
}
