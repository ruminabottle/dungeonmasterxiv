using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Scenes;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace DungeonMasterXIV.Services;

/// <summary>Reads from the game where this player is, what they are targeting, and whether NPCs may be out.</summary>
/// <remarks>Main thread only. Cheap enough to ask several times a frame.</remarks>
public sealed class GamePlace
{
    // TerritoryType.TerritoryIntendedUse. Houses, chambers, apartments, lobbies and workshops are all "indoors".
    private const uint HousingWard = 13;
    private const uint HousingIndoors = 14;

    private readonly IObjectTable _objects;
    private readonly ITargetManager _targets;
    private readonly IClientState _client;
    private readonly ICondition _condition;
    private readonly IPluginLog _log;
    private readonly ExcelSheet<TerritoryType> _zones;
    private readonly ExcelSheet<BNpcBase> _monsters;

    // A game function missing after a patch stays missing, so each is given up on after its first failure.
    private bool _housingFailed;
    private bool _groupPoseFailed;

    public GamePlace(
        IObjectTable objects, ITargetManager targets, IClientState client, ICondition condition, IDataManager data, IPluginLog log)
    {
        _objects = objects;
        _targets = targets;
        _client = client;
        _condition = condition;
        _log = log;
        _zones = data.GetExcelSheet<TerritoryType>();
        _monsters = data.GetExcelSheet<BNpcBase>();
    }

    /// <summary>Why no NPC may be out now, as the end of "NPCs can't be placed …", or null when they may.</summary>
    public string? Blocked
    {
        get
        {
            // The player is briefly missing between zones, so this comes before the login check.
            if (_condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51])
                return "while you change zones";
            if (_objects.LocalPlayer is null)
                return "until you are in the game";
            if (_condition[ConditionFlag.BoundByDuty]
                || _condition[ConditionFlag.BoundByDuty56]
                || _condition[ConditionFlag.BoundByDuty95])
                return "in a duty";
            if (_client.IsPvP)
                return "in a PvP area";
            if (_condition[ConditionFlag.WatchingCutscene]
                || _condition[ConditionFlag.WatchingCutscene78]
                || _condition[ConditionFlag.OccupiedInCutSceneEvent])
                return "during a cutscene";
            return GroupPose() switch
            {
                true => "in group pose",
                false => null,
                null => "until the plugin is updated for this game patch",
            };
        }
    }

    /// <summary>The exact copy of the zone this player is in, or null when any part of it cannot be read.</summary>
    public Place? Current
    {
        get
        {
            if (_objects.LocalPlayer is not { } player)
                return null;

            var world = player.CurrentWorld.RowId;
            uint zone = _client.TerritoryType;
            if (world == 0 || zone == 0 || !_zones.TryGetRow(zone, out var row))
                return null;

            switch (row.TerritoryIntendedUse.RowId)
            {
                case HousingWard:
                    return Housing(indoors: false) is { Ward: { } ward }
                        ? new Place(world, zone, _client.Instance, ward, null)
                        : null;
                case HousingIndoors:
                    return Housing(indoors: true) is { House: { } house }
                        ? new Place(world, zone, _client.Instance, null, house)
                        : null;
                default:
                    return new Place(world, zone, _client.Instance, null, null);
            }
        }
    }

    /// <summary>Where this player stands and faces, or null when they are not in the world.</summary>
    public (Vector3 Position, float Facing)? Standing =>
        _objects.LocalPlayer is { } player ? (player.Position, player.Rotation) : null;

    /// <summary>The level direction this player's camera looks in, or null when it cannot be read.</summary>
    public unsafe Vector3? Looking
    {
        get
        {
            var cameras = CameraManager.Instance();
            var camera = cameras is null ? null : cameras->Camera;
            if (camera is null)
            {
                return null;
            }

            Vector3 from = camera->SceneCamera.Position;
            Vector3 to = camera->SceneCamera.LookAtVector;
            var level = (to - from) with { Y = 0f };
            return level.LengthSquared() > 0.0001f ? Vector3.Normalize(level) : null;
        }
    }

    /// <summary>A zone's name in the game's language.</summary>
    public string ZoneName(uint zone)
    {
        var name = _zones.TryGetRow(zone, out var row) ? row.PlaceName.ValueNullable?.Name.ExtractText() : null;
        return string.IsNullOrWhiteSpace(name) ? $"Zone {zone}" : name;
    }

    /// <summary>The monster this player is targeting, or null with the reason to show them.</summary>
    public (uint BaseId, uint NameId)? TargetedMonster(out string? refusal)
    {
        refusal = null;
        switch (_targets.Target)
        {
            case null:
                refusal = "Target a monster first.";
                return null;
            case IBattleNpc { BattleNpcKind: BattleNpcSubKind.Combatant } monster:
                if (monster.BaseId != 0 && _monsters.TryGetRow(monster.BaseId, out var body)
                    && body.ModelChara.ValueNullable is { } model)
                {
                    // Types 2 and 3 are drawn from the model alone. Type 1 is a human body wearing gear.
                    if (body.ModelChara.RowId != 0 && model.Type is 2 or 3)
                        return (monster.BaseId, monster.NameId);
                    if (model.Type == 1)
                    {
                        refusal = "Humanoids can't be copied yet. Target an animal or monster.";
                        return null;
                    }
                }

                refusal = "This one can't be copied. Try another monster.";
                return null;
            case { ObjectKind: ObjectKind.Pc }:
                refusal = "Players can't be copied. Target a monster.";
                return null;
            case IBattleNpc:
                refusal = "Pets and companions can't be copied. Target a monster.";
                return null;
            default:
                refusal = "Only monsters can be copied. Target a monster.";
                return null;
        }
    }

    private bool? GroupPose()
    {
        if (_groupPoseFailed)
            return null;
        try
        {
            return _client.IsGPosing;
        }
        catch (Exception e)
        {
            _groupPoseFailed = true;
            _log.Error(e, "Could not tell whether group pose is on, so NPCs stay away until the plugin restarts.");
            return null;
        }
    }

    private (int? Ward, ulong? House) Housing(bool indoors)
    {
        if (_housingFailed)
            return default;
        try
        {
            return indoors ? (null, ReadHouse()) : (ReadWard(), null);
        }
        catch (Exception e)
        {
            _housingFailed = true;
            _log.Error(e, "Could not read the housing location, so NPCs stay out of housing until the plugin restarts.");
            return default;
        }
    }

    // Kept out of line, so that a missing game member fails inside the try above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static unsafe int? ReadWard()
    {
        var housing = HousingManager.Instance();
        if (housing == null || !housing->IsOutside())
            return null;
        // Counted from 0, and -1 when there is none.
        int ward = housing->GetCurrentWard();
        return ward is >= 0 and < 100 ? ward : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static unsafe ulong? ReadHouse()
    {
        var housing = HousingManager.Instance();
        if (housing == null)
            return null;

        ulong house;
        if (housing->IsInWorkshop())
            house = housing->GetCurrentHouseId().Id;
        else if (housing->IsInside())
            house = housing->GetCurrentIndoorHouseId().Id;
        else
            return null;
        // All ones is the game's "no house".
        return house is 0 or ulong.MaxValue ? null : house;
    }
}
