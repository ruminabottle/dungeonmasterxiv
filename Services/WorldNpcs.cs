using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Scenes;
using DungeonMasterXIV.Windows.Ui;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace DungeonMasterXIV.Services;

/// <summary>Puts NPCs in the world on this client only, by making it match a wanted list. All unsafe code for them lives here.</summary>
public sealed unsafe class WorldNpcs : IDisposable
{
    private const uint NoSlot = 0xFFFFFFFF;

    /// <summary>How many times one NPC is made again after the game deletes it, before it is left out.</summary>
    private const int MaxRemakes = 3;

    /// <summary>How many can be made in a burst, and how many a second after that. It holds for all NPCs together,
    /// because a DM's plugin that has been tampered with could otherwise have a player's game make them without end.</summary>
    private const float MaxBurst = 2f * Scene.MaxNpcs;
    private const float MadePerSecond = 2f;

    private const int MaxWarnings = 20;

    private const float HiddenAlpha = 0.4f;
    private const float NameFadesFrom = 15f;
    private const float NameGoneAt = 30f;

    private static readonly TimeSpan DrawTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettledAfter = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan UnloadWait = TimeSpan.FromSeconds(2);

    private readonly IFramework _framework;
    private readonly IGameGui _gui;
    private readonly IPluginLog _log;

    private readonly Dictionary<Guid, Actor> _actors = [];

    /// <summary>This game's own version of a monster, or null. Making one that it lacks could crash the game.</summary>
    private readonly Func<MonsterLook, MonsterLook?> _known;

    private bool _namesOff;

    /// <summary>The combatant whose turn it is, whose body is marked.</summary>
    private Guid? _acting;

    private float _canMake = MaxBurst;

    private int _warnings;

    private bool _disposed;

    public WorldNpcs(IFramework framework, IGameGui gui, Func<MonsterLook, MonsterLook?> known, IPluginLog log)
    {
        _known = known;
        _framework = framework;
        _gui = gui;
        _log = log;
    }

    /// <summary>What to tell the user when this game version cannot show NPCs, or null while it can.</summary>
    public string? Problem { get; private set; }

    /// <summary>Whether an NPC should be out here but could not be made.</summary>
    public bool LeftOut(Guid id) => _actors.TryGetValue(id, out var actor) && actor.GaveUp;

    /// <summary>Makes the world match. Pass a null place to take every NPC away. Call it every tick, on the framework thread.</summary>
    public void Show(IReadOnlyList<SceneNpc> wanted, Place? here, Guid? acting, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        _acting = acting;

        if (Problem is not null || _disposed)
        {
            return;
        }

        try
        {
            Match(wanted, here, elapsed);
        }
        catch (Exception failure)
        {
            SwitchOff(failure);
        }
    }

    /// <summary>Draws the names over the NPCs that are out. Call it while drawing the UI.</summary>
    public void DrawNames()
    {
        if (Problem is not null || _namesOff || _disposed || _actors.Count == 0)
        {
            return;
        }

        try
        {
            DrawEachName();
        }
        catch (Exception failure)
        {
            _namesOff = true;
            _log.Error(failure, "Drawing NPC names failed, so names are off until the plugin is loaded again.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_framework.IsInFrameworkUpdateThread)
        {
            _disposed = true;
            RemoveAll();
            return;
        }

        // Waits only so long, because the main thread may itself be waiting for this plugin to unload.
        try
        {
            if (!_framework.RunOnFrameworkThread(RemoveAll).Wait(UnloadWait))
            {
                _log.Warning("NPCs could not be removed in time while unloading.");
            }
        }
        catch (Exception failure)
        {
            _log.Error(failure, "NPCs could not be removed while unloading.");
        }

        _disposed = true;
    }

    /// <summary>One character we made, or tried to. It is looked up again each time it is needed.</summary>
    private sealed class Actor(SceneNpc npc)
    {
        public SceneNpc Npc { get; set; } = npc;

        public ushort Slot { get; set; }

        /// <summary>Only ever compared with what the game now holds in the slot; never followed.</summary>
        public nint Address { get; set; }

        /// <summary>The slot's memory is reused, so the address alone cannot tell ours from a later one.</summary>
        public uint BaseId { get; set; }

        public bool Drawn { get; set; }

        /// <summary>The model's scale as the game first drew it, which Size multiplies.</summary>
        public float? DrawnScale { get; set; }

        public bool Faint { get; set; }

        public TimeSpan Waited { get; set; }

        public int Made { get; set; }

        public bool GaveUp { get; set; }
    }

    private void Match(IReadOnlyList<SceneNpc> wanted, Place? here, TimeSpan elapsed)
    {
        _canMake = MathF.Min(MaxBurst, _canMake + ((float)elapsed.TotalSeconds * MadePerSecond));
        var present = here is null
            ? []
            : wanted.Where(npc => npc.Place == here).DistinctBy(npc => npc.Id).ToDictionary(npc => npc.Id);

        foreach (var (id, actor) in _actors.ToList())
        {
            if (!present.TryGetValue(id, out var npc) || !IsSameMonster(npc.Look, actor.Npc.Look))
            {
                Remove(actor);
                _actors.Remove(id);
            }
        }

        // All before any is made, since a new one can take over a deleted one's slot and address.
        foreach (var actor in _actors.Values)
        {
            ForgetIfGone(actor);
        }

        foreach (var npc in present.Values)
        {
            if (!_actors.TryGetValue(npc.Id, out var actor))
            {
                actor = new Actor(npc);
                _actors.Add(npc.Id, actor);
            }

            Update(actor, npc, elapsed);
        }
    }

    // Not by the size sent with it, which is never used: this game's own is.
    private static bool IsSameMonster(MonsterLook one, MonsterLook other) =>
        one.BaseId == other.BaseId && one.NameId == other.NameId && one.ModelId == other.ModelId;

    private void ForgetIfGone(Actor actor)
    {
        if (actor.Address == 0 || Find(actor) is not null)
        {
            return;
        }

        var manager = ClientObjectManager.Instance();
        var held = manager is null ? null : manager->GetObjectByIndex(actor.Slot);
        _log.Information(
            "NPC in slot {Slot} is gone: made as monster {Made}, and the slot now holds {Held}.",
            actor.Slot,
            actor.BaseId,
            held is null ? "nothing" : (nint)held == actor.Address ? $"monster {held->BaseId} at the same address" : "another");
        actor.Address = 0;
    }

    private void Update(Actor actor, SceneNpc npc, TimeSpan elapsed)
    {
        var moved = npc != actor.Npc;
        actor.Npc = npc;
        if (actor.GaveUp)
        {
            return;
        }

        var chara = Find(actor);
        if (chara is null)
        {
            Make(actor);
            return;
        }

        if (moved)
        {
            Pose(npc, chara);
        }

        if (!actor.Drawn)
        {
            DrawWhenReady(actor, chara, elapsed);
            return;
        }

        Resize(actor, chara);
        Fade(actor, chara);

        actor.Waited += elapsed;
        if (actor.Waited > SettledAfter)
        {
            actor.Made = 1;
        }
    }

    private void Make(Actor actor)
    {
        actor.Address = 0;
        actor.Drawn = false;
        actor.DrawnScale = null;
        actor.Faint = false;
        actor.Waited = TimeSpan.Zero;

        if (actor.Made > MaxRemakes)
        {
            GiveUp(actor, "the game keeps deleting it");
            return;
        }

        if (_known(actor.Npc.Look) is not { } look)
        {
            GiveUp(actor, "this game has no such monster");
            return;
        }

        // Tried again next tick.
        if (_canMake < 1f)
        {
            return;
        }

        RequireNativeFunctions();
        _canMake--;
        actor.Made++;
        var manager = ClientObjectManager.Instance();
        var slot = manager is null ? NoSlot : manager->CreateBattleCharacter();
        if (slot == NoSlot)
        {
            GiveUp(actor, "the game had no room for it");
            return;
        }

        var chara = manager->GetObjectByIndex((ushort)slot);
        if (chara is null)
        {
            GiveUp(actor, "the game made nothing");
            return;
        }

        // Noted before anything else can fail, so that it can always be removed.
        actor.Slot = (ushort)slot;
        actor.Address = (nint)chara;
        actor.BaseId = chara->BaseId;

        chara->CharacterSetup.SetupBNpc(look.BaseId, look.NameId);
        actor.BaseId = chara->BaseId;
        chara->ObjectKind = ObjectKind.BattleNpc;
        chara->TargetableStatus = 0;
        chara->Scale = look.Scale;
        Pose(actor.Npc, chara);
    }

    /// <summary>Checked before making anything, so that a patch cannot leave us able to make one but not remove it.</summary>
    private static void RequireNativeFunctions()
    {
        if (ClientObjectManager.Addresses.CreateBattleCharacter.Value == 0
            || ClientObjectManager.Addresses.GetObjectByIndex.Value == 0
            || ClientObjectManager.Addresses.DeleteObjectByIndex.Value == 0
            || CharacterSetupContainer.Addresses.SetupBNpc.Value == 0
            || GameObject.Addresses.SetPosition.Value == 0
            || GameObject.Addresses.SetRotation.Value == 0)
        {
            throw new InvalidOperationException("A game function that NPCs need was not found.");
        }
    }

    private void DrawWhenReady(Actor actor, Character* chara, TimeSpan elapsed)
    {
        if (chara->IsReadyToDraw())
        {
            chara->EnableDraw();
            actor.Drawn = true;
            actor.Waited = TimeSpan.Zero;
            return;
        }

        actor.Waited += elapsed;
        if (actor.Waited > DrawTimeout)
        {
            Remove(actor);
            GiveUp(actor, "it never became ready to draw");
        }
    }

    // The character's own Scale is only read when the model is made, so Size goes to the model itself.
    private static void Resize(Actor actor, Character* chara)
    {
        var model = chara->DrawObject;
        if (model is null)
        {
            return;
        }

        actor.DrawnScale ??= model->Scale.X;
        var scale = actor.DrawnScale.Value * actor.Npc.Size;
        if (MathF.Abs(model->Scale.X - scale) >= 0.001f)
        {
            model->Scale = new Vector3(scale, scale, scale);
        }
    }

    /// <summary>Makes a hidden NPC see-through for the DM, and touches the others only to undo that.</summary>
    private static void Fade(Actor actor, Character* chara)
    {
        if (actor.Npc.Hidden)
        {
            actor.Faint = true;
            if (MathF.Abs(chara->Alpha - HiddenAlpha) >= 0.01f)
            {
                chara->Alpha = HiddenAlpha;
            }
        }
        else if (actor.Faint)
        {
            actor.Faint = false;
            chara->Alpha = 1f;
        }
    }

    private static void Pose(SceneNpc npc, Character* chara)
    {
        chara->SetPosition(npc.X, npc.Y, npc.Z);
        chara->SetRotation(npc.Facing);
    }

    private void DrawEachName()
    {
        // Slot 0 of the game's object table is this player.
        var player = GameObjectManager.Instance() is var all && all is not null ? all->Objects.IndexSorted[0].Value : null;
        if (player is null)
        {
            return;
        }

        Vector3 from = player->Position;
        var list = ImGui.GetBackgroundDrawList();
        foreach (var actor in _actors.Values)
        {
            var npc = actor.Npc;
            if (!actor.Drawn || npc.Name.Length == 0)
            {
                continue;
            }

            var alpha = Math.Clamp((NameGoneAt - Vector3.Distance(from, npc.Position)) / (NameGoneAt - NameFadesFrom), 0f, 1f);
            var chara = alpha > 0f ? Find(actor) : null;
            if (chara is null)
            {
                continue;
            }

            var head = npc.Position + new Vector3(0f, (chara->GetHeight() * npc.Size) + 0.3f, 0f);
            if (!_gui.WorldToScreen(head, out var at))
            {
                continue;
            }

            var text = ImGui.CalcTextSize(npc.Name);
            at.X -= text.X / 2f;
            var colour = npc.Hidden ? Palette.PrivateText : Palette.GoldBright;
            list.AddText(at + Vector2.One, ImGui.GetColorU32(Palette.Surface with { W = alpha }), npc.Name);
            list.AddText(at, ImGui.GetColorU32(colour with { W = alpha }), npc.Name);
            if (npc.Combatant is { } combatant && combatant == _acting)
            {
                DrawTurnMarker(list, at + new Vector2(text.X / 2f, -0.3f * text.Y), text.Y, alpha);
            }
        }
    }

    /// <summary>A triangle over the name, pointing down at whoever's turn it is.</summary>
    private static void DrawTurnMarker(ImDrawListPtr list, Vector2 tip, float size, float alpha)
    {
        var left = tip + new Vector2(-0.5f * size, -0.7f * size);
        var right = tip + new Vector2(0.5f * size, -0.7f * size);
        list.AddTriangleFilled(
            left + Vector2.One, right + Vector2.One, tip + Vector2.One, ImGui.GetColorU32(Palette.Surface with { W = alpha }));
        list.AddTriangleFilled(left, right, tip, ImGui.GetColorU32(Palette.GoldBright with { W = alpha }));
    }

    private void GiveUp(Actor actor, string why)
    {
        actor.GaveUp = true;
        if (++_warnings > MaxWarnings)
        {
            return;
        }

        _log.Warning("An NPC (monster {BaseId}) is left out: {Why}.", actor.Npc.Look.BaseId, why);
    }

    private void SwitchOff(Exception failure)
    {
        Problem = "NPCs can't be shown in this version of the game. Everything else still works.";
        _log.Error(failure, "Showing NPCs failed, so it is off until the plugin is loaded again.");
        RemoveAll();
    }

    /// <summary>Removes every NPC. One that fails does not keep the others in the world.</summary>
    private void RemoveAll()
    {
        Exception? failed = null;
        foreach (var actor in _actors.Values)
        {
            try
            {
                Remove(actor);
            }
            catch (Exception failure)
            {
                failed = failure;
            }
        }

        _actors.Clear();
        if (failed is not null)
        {
            _log.Error(failed, "Some NPCs could not be removed.");
        }
    }

    private static void Remove(Actor actor)
    {
        var chara = Find(actor);
        actor.Address = 0;
        actor.Drawn = false;
        if (chara is not null)
        {
            chara->DisableDraw();
            ClientObjectManager.Instance()->DeleteObjectByIndex(actor.Slot, 0);
        }
    }

    /// <summary>Looks the character up again, or null when the slot no longer holds the one we made.</summary>
    private static Character* Find(Actor actor)
    {
        if (actor.Address == 0)
        {
            return null;
        }

        var manager = ClientObjectManager.Instance();
        if (manager is null)
        {
            return null;
        }

        var held = manager->GetObjectByIndex(actor.Slot);
        return (nint)held == actor.Address && held->BaseId == actor.BaseId ? held : null;
    }
}
