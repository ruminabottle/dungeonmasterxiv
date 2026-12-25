---
name: testing-the-player-side
description: Use when checking what a player sees or receives in Dungeon Master XIV and there is only one person or one game client, such as after changing NPC syncing, session content, joining, reconnecting or the relay, or when asked to test the player connection, act as the DM, or run a stand-in DM.
---

# Testing the player side

`tools/DungeonMasterXIV.StandInDm` hosts a session as the DM, so the owner can join it from their own game as a
player. It starts its own relay, which only this machine can reach, and never touches the real one. It reads the
NPCs in the newest saved campaign that has any, and never writes to it. It lets in anyone who asks.

Run everything from the root of the checkout being tested: the tool is built from that checkout's code.

## 1. Without the game

```bash
dotnet run --project tools/DungeonMasterXIV.StandInDm -- --selftest
```

About 10 seconds, with a second client in the same process as the player. If anything says FAIL, fix that before
asking the owner to test. `[link]` lines about having no campaign are normal.

## 2. With the game

Start this **in the background**, and read its output for the address and code:

```bash
dotnet run --project tools/DungeonMasterXIV.StandInDm -- --demo
```

Then give the owner these steps, with the real values filled in:

1. Load the build being tested. Leave any session.
2. Stand where the NPC was placed: same world, zone and instance. (`Place` in the campaign file, or `list`.)
3. **Settings → Connection → Relay address**: the printed `RELAY ADDRESS`. Say what the address was before.
4. **Session** tab: join with the printed `SESSION CODE`.
5. **Afterwards, put the old relay address back.** The default is `wss://relay.ruminabottle.com/session`.

The demo waits for them to join, then takes about 80 seconds: the NPC moves, turns, grows, is renamed, hides, moves
while hidden, is revealed, moves many times quickly, survives the DM losing connection, is removed, is added again,
and goes when the session ends. Each step prints `demo:` with what they should see. List the steps for them first.

To choose the steps by hand, the owner runs it without `--demo` in their own terminal and types `help`.

## 3. Afterwards

- Compare the `demo:` lines with what the owner saw, and look for `[ERR]` and `[DungeonMasterXIV]` lines in
  Dalamud's log. On XIV on Mac that is `~/Library/Application Support/XIV on Mac/logs/dalamud.log`.
- Check that `RelayAddress` in the plugin's settings file is the old one again. If not, remind them.
- Stop the background run you started, and nothing else.

## If it does not start

| It says | Do this |
|---|---|
| No saved campaign has NPCs in it | Have the owner host in the game, place an NPC and end the session. Or pass `--campaign <file>`. |
| Port 47811 is taken | An earlier run is still going. Stop it if you started it; otherwise ask. |

## What it does not prove

The real relay, TLS, two people in the same place, or Windows. Say so when reporting. Only what a DM's client sends
about NPCs is in the demo: for another feature, add a step to `Demo` and a check to `SelfTest` in `Program.cs`.
