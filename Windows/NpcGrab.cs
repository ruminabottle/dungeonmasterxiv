using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using DungeonMasterXIV.Net;
using DungeonMasterXIV.Scenes;
using DungeonMasterXIV.Services;
using DungeonMasterXIV.Windows.Ui;

namespace DungeonMasterXIV.Windows;

/// <summary>Carries one NPC along the ground under the mouse, as the game does with furnishings.</summary>
/// <remarks>While it does, an invisible window over the whole game keeps clicks and scrolling from reaching the game.</remarks>
internal sealed class NpcGrab(HostScene scene, GamePlace place, IGameGui gui, IKeyState keys, UiFonts fonts)
{
    // A ray that just misses a ledge can land far away on the scenery.
    private const float Reach = 50f;

    private const float TurnPerNotch = MathF.PI / 12f;

    private static readonly TimeSpan EscapeHeldFor = TimeSpan.FromMilliseconds(500);

    private const string Help = "Click to put it down\nScroll to turn it\nRight-click or Esc to put it back";

    /// <summary>The NPC as it was when picked up, or null while nothing is held.</summary>
    private SceneNpc? _before;

    private bool _justPickedUp;

    private TimeSpan _swallowEscape;

    public Guid? Held => _before?.Id;

    public void PickUp(SceneNpc npc)
    {
        _before = npc;
        _justPickedUp = true;
    }

    /// <summary>Runs every tick: lets go when the NPC cannot be carried any more, and hears Esc before the game does.</summary>
    public void Tick(TimeSpan elapsed)
    {
        if (_before is not null && (place.Blocked is not null || Current is not { } npc || npc.Place != place.Current))
        {
            _before = null;
        }

        if (_before is not null && keys[VirtualKey.ESCAPE])
        {
            PutBack();
            _swallowEscape = EscapeHeldFor;
        }

        // For a moment longer, since the key is still down and would open the game's menu.
        if (_swallowEscape > TimeSpan.Zero)
        {
            _swallowEscape -= elapsed;
            keys[VirtualKey.ESCAPE] = false;
        }
    }

    public void Draw()
    {
        if (_before is null || Current is not { } npc)
        {
            return;
        }

        var mouse = ImGui.GetMousePos();
        if (gui.ScreenToWorld(mouse, out var ground)
            && place.Standing is { } standing
            && Vector3.Distance(standing.Position, ground) <= Reach)
        {
            scene.Change(npc.Id, moved => moved.At(ground));
        }

        var viewport = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        ImGui.SetNextWindowViewport(viewport.ID);
        if (_justPickedUp)
        {
            ImGui.SetNextWindowFocus();
            _justPickedUp = false;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var shown = ImGui.Begin(
            "##dmx-grab",
            ImGuiWindowFlags.NoDecoration
            | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoNav
            | ImGuiWindowFlags.NoDocking
            | ImGuiWindowFlags.NoSavedSettings);
        ImGui.PopStyleVar();
        if (shown)
        {
            Handle(npc);
            DrawHelp(mouse);
        }

        ImGui.End();
    }

    private SceneNpc? Current => scene.Npcs.FirstOrDefault(npc => npc.Id == Held);

    private void Handle(SceneNpc npc)
    {
        // Pressed on release, so that the game never sees half of a click.
        var pressed = ImGui.InvisibleButton(
            "##world", ImGui.GetContentRegionAvail(), ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        if (pressed)
        {
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            {
                PutBack();
            }

            _before = null;
            return;
        }

        var wheel = ImGui.IsItemHovered() ? ImGui.GetIO().MouseWheel : 0f;
        if (wheel != 0f)
        {
            scene.Change(npc.Id, turned => turned with { Facing = Scene.Turned(turned.Facing + (wheel * TurnPerNotch)) });
        }
    }

    private void PutBack()
    {
        if (_before is { } before)
        {
            scene.Change(before.Id, moved => moved.At(before.Position) with { Facing = before.Facing });
            _before = null;
        }
    }

    private void DrawHelp(Vector2 mouse)
    {
        using var font = fonts.Meta.Push();
        var padding = new Vector2(2f * Metrics.Step);
        var start = mouse + new Vector2(6f * Metrics.Step);
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(
            start,
            start + ImGui.CalcTextSize(Help) + (2f * padding),
            ImGui.GetColorU32(Palette.SurfaceRaised),
            Metrics.ControlRounding);
        list.AddText(start + padding, ImGui.GetColorU32(Palette.Text), Help);
    }
}
