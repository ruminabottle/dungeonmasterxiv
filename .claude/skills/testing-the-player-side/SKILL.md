---
name: testing-the-player-side
description: Use when checking what a player sees or receives in Dungeon Master XIV and there is only one person or one game client, such as after changing NPC syncing, session content, joining, reconnecting or the relay, or when asked to test the player connection, act as the DM, or run a stand-in DM.
---

# Testing the player side

`tools/DungeonMasterXIV.StandInDm` hosts a session as the DM, so the owner can join it from their own game as a
player. It starts its own relay, which only this machine can reach, and never touches the real one. It reads the
NPCs in the newest saved campaign that has any, and never writes to it. It lets in anyone who asks.

Run everything from the root of the checkout being tested: the tool is built from that checkout's code.

Paths below are for XIV on Mac, where `$XIV` is `~/Library/Application Support/XIV on Mac`. With XIVLauncher on
Windows it is `%AppData%\XIVLauncher`, and on Linux `~/.xlcore`.

## 1. Without the game

```bash
dotnet run --project tools/DungeonMasterXIV.StandInDm -- --selftest
dotnet test tests/DungeonMasterXIV.Tests
```

About 10 seconds once built. The first has a second client in the same process as the player. If anything fails, fix
that before asking the owner to test. `[link]` lines about having no campaign are normal.

## 2. Make sure the game has the right build

An old build makes the whole test meaningless, and nothing above builds the plugin.

1. Build it against the Dalamud version the game uses, the newest numbered folder in `$XIV/dalamud/Hooks`:
   `DALAMUD_HOME="$XIV/dalamud/Hooks/<version>" dotnet build DungeonMasterXIV.csproj -c Debug`
2. In `$XIV/dalamudConfig.json`, `DevPluginLoadLocations` must have this checkout's
   `bin/Debug/DungeonMasterXIV.dll`, enabled. If it does not, give the owner the path to add in `/xlsettings` →
   **Experimental**. Wine writes `/Users/…` as `Z:\Users\…`.
3. The last `Dungeon Master XIV loaded` in `$XIV/logs/dalamud.log` must be later than the DLL. If it is not, the
   owner switches the plugin off and on in `/xlplugins`. They must not press its trash icon, which deletes the DLL.

## 3. With the game

Run this **in the background**. It prints where the NPCs are, the steps, the address and the code:

```bash
dotnet run --project tools/DungeonMasterXIV.StandInDm -- --demo
```

Send the owner these steps with the real values filled in, and the printed list of what they should see:

1. Leave any session.
2. Go to the NPC: same world, zone and instance. Name the places, not their ids. The names are in the game's `World`
   and `TerritoryType` data, which xivapi serves by id.
3. **Settings → Connection → Relay address**: the printed `RELAY ADDRESS`. Tell them the present one, from
   `RelayAddress` in `$XIV/pluginConfigs/DungeonMasterXIV.json`, so that they can put it back.
4. Face the spot **before joining**. The demo starts as soon as they are let in, lasts a bit over a minute, and
   runs once.
5. **Session** tab → **Join**: the printed `SESSION CODE`, then **Request to join**.
6. **Afterwards, put the old relay address back**, or they cannot join real sessions.

To see it again, restart it and send the new code. To choose the steps by hand, the owner runs it without `--demo`
in their own terminal.

## 4. Afterwards

- Compare the `demo` lines with what the owner saw, and look for `[ERR]` and `[DungeonMasterXIV]` lines in the log.
- Check that `RelayAddress` is the old one again. If not, remind them.
- Stop the run you started, and nothing else. `lsof -nP -iTCP:47811 -sTCP:LISTEN` then prints nothing.

## When something is wrong

| Problem | Look at |
|---|---|
| No saved campaign has NPCs in it | The owner hosts in the game, places an NPC and ends the session. Or pass `--campaign <file>`. |
| Port 47811 is taken | An earlier run is still going. Stop it if you started it. Otherwise ask. |
| They cannot join | Whether the address was typed exactly, and the run is still going. |
| They joined but see nothing | The line `Their plugin can / can NOT show NPCs`: "can NOT" is an old build. Then the world, zone and instance, and **Show the NPCs my DM places in the world** in Settings. NPCs never show in a duty, cutscene or group pose. |

## What it does not prove

The real relay, TLS, two people in the same place, or Windows. Say so when reporting. Only what a DM's client sends
about NPCs is in the demo: for another feature, add a step to `Demo` and a check to `SelfTest` in `Program.cs`.
