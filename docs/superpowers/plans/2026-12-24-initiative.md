# Initiative Tracking (v0.2.0) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Everyone at the table can glance at the panel and trust whose turn it is.

**Architecture:** The DM's client runs the fight rules in Core. After each change it builds one player view and sends it to each player whose view changed. Clients draw that view and work out their own alerts from it.

**Tech Stack:** C# / .NET 10, Dalamud ImGui, System.Text.Json, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-24-initiative-design.md` (on local branch `docs/initiative-design`). It holds the exact rules and wording; read it with every task.

## What ships, in order

1. **In-game test of the chat line and sound.** Throwaway, needs you for a few minutes. The rest can go on without it, except alerts.
2. **PR 1: crash-safe campaign saves.** Useful by itself.
3. **PR 2: the fight itself.** Rules, hidden-enemy view, networking and saving. Nothing visible yet.
4. **PR 3: the Initiative tab, alerts and spec updates.**
5. **In-game checks, then release v0.2.0.** Merging and releasing each wait for your yes.

## Global Constraints

- New wire fields are optional, and the protocol version stays 2. A missing fight field means "nothing changed".
- Limits: 50 combatants, 20 per add, names up to 32 characters, bonus -99 to +99.
- Combatant ids and turn ids are random GUIDs. No counts, bonuses, seat keys or participant ids reach players.
- Nothing is sent when a player's view has not changed.
- Smoke tests only: the two tests below and no others. Check `Total:` and `Skipped:`, not just "Passed!".
- Each new type has one `/// <summary>` line. No requirement IDs in code. No personal or character names in commits.
- Every task ends with `dotnet build DungeonMasterXIV.sln -warnaserror` and `dotnet test DungeonMasterXIV.sln -warnaserror` clean, then a commit.

## Review Focus

1. **Two clicks on End my turn.** The second must not end the next person's turn. Pinned by the test in Task 2.
2. **The shown combatant is defeated while a hidden enemy acts.** Players see nothing change until the turn moves on. Pinned by the test in Task 3.
3. **The last visible player defers and a hidden enemy is still to go.** "Next" on players' screens must not change during the pause. Add to the Task 3 test.
4. **A player reconnects mid-fight.** They get the current view once, and no repeat of an alert they already had. Checked in game, Task 8.
5. **The DM corrects the acting combatant's number.** Nobody is skipped or goes twice. Add to the Task 2 test.

---

### Task 0: Prove the chat line and sound (throwaway branch, never merged)

- [ ] Add a temporary `/dmx alerttest` command that prints one line with `IChatGui.Print` using `XivChatType.Echo`, then plays chat sound 3 with `UIGlobals.PlayChatSoundEffect(3)`. Confirm the call and its numbering in the installed FFXIVClientStructs.
- [ ] You load the build in game and run it. **Pass:** the line shows, it can be filtered in a chat tab, and the sound is the one `<se.3>` makes.
- [ ] Record the working calls in Task 7, then delete the branch. If the sound fails, stop and bring you the options.

### Task 1: Crash-safe campaign saves (PR 1)

**Files:** modify `src/DungeonMasterXIV.Core/Campaigns/CampaignFileArchive.cs`

- [ ] `WriteCampaign` writes to a temporary file in the same folder, flushes it to disk, then swaps it in with `File.Move(temp, target, overwrite: true)`.
- [ ] The temporary name must fail `CampaignFileName.IsCampaignFileName`, so a leftover is never loaded as a campaign. The next save overwrites it.
- [ ] Existing tests pass. Save a campaign twice against a temp folder: one readable file, no leftover.

### Task 2: Fight rules (PR 2)

**Files:** create `Combatant.cs`, `Fight.cs`, `FightHistory.cs` and `CombatantNames.cs` in `src/DungeonMasterXIV.Core/Encounters/`; test `tests/DungeonMasterXIV.Tests/ADeferredTurnComesBackInPlaceTests.cs`

**Produces:**
- `Combatant`: `Guid Id`, `string Name`, `string? OwnerSeat` (null is the DM), `int Bonus`, `int? Number`, `bool SetByDm, Hidden, Defeated, Deferring, HasGone`.
- `Fight`: `FightPhase Phase` (Setup, Running), `int Round`, `IReadOnlyList<Combatant> Combatants`, `Guid? ActingId`, `Guid TurnId`, `ShownTurn? Shown`.
- Setup: `AddPlayer(seat, name)`, `AddMonsters(name, count, bonus, hidden)`, `Remove(id)`, `RecordRoll(id, total)`, `SetNumber(id, int?)`, `MoveWithinTie(id, up)`, `Start()`.
- Turns: `Next()`, `EndTurn(id, turnId)`, `Defer(id, turnId)`, `TakeTurnNext(id)`, `JumpTo(id)`, `Back()`, `CanGoBack`.
- Marks: `SetHidden`, `SetDefeated`, `HandTo(id, seat?)`. Every operation returns `bool`: whether anything changed.

- [ ] Write the failing test. Order Mara 21, Goblin 15, Eli 14:
  - Mara defers, so Goblin acts. Mara takes the next turn: she acts after Goblin, then Eli.
  - Ending Goblin's turn twice with the same turn id advances once.
  - Eli ends: round 2 starts with Goblin, then Mara, then Eli, and Mara still shows 21.
  - Correct Goblin to 10 while it acts: Mara is still next, and Goblin does not go again that round.
- [ ] Implement. "Who goes next" uses `HasGone`, never list position. Deferred combatants who asked to come in go first, then the order, then the remaining deferrers.
- [ ] `FightHistory` keeps the last 50 turns in memory only. Each holds the order, round, deferrals, `HasGone`, shown turn, and the defeat or removal that ended it, if any.
- [ ] `CombatantNames` numbers visible monsters without gaps, and hidden ones after them.

### Task 3: What players see (PR 2)

**Files:** create `FightView.cs` and `PlayerFightView.cs` in the same folder; test `tests/DungeonMasterXIV.Tests/AHiddenEnemyShowsPlayersOnlyAPauseTests.cs`

**Produces:**
- `FightView(FightViewPhase Phase, int Round, Guid? TurnId, Guid? ActingId, Guid? NextId, IReadOnlyList<FightViewRow> Rows)`, with phases None, Setup and Running.
- `FightViewRow(Guid Id, string Name, int? Number, bool SetByDm, bool Defeated, bool Deferring, bool Yours)`.
- `PlayerFightView.For(Fight? fight, string seat)`, and value equality for `FightView` that includes its rows.

- [ ] Write the failing test. Play the same round with and without a hidden Assassin. While it acts, defeat the shown combatant. In a second pass, the last visible player defers just before it. Drop repeated views, replace ids with names, and ignore an opening view with nobody acting: both sequences are equal, and "Assassin" is in none of the encoded views.
- [ ] Implement. While a hidden combatant acts or nobody can, build the view **as if the shown combatant were still acting**: not deferring, defeated, hidden or removed. `ShownTurn` keeps a copy of its row for this.

### Task 4: Networking (PR 2)

**Files:** create `src/DungeonMasterXIV.Core/Net/FightRequest.cs`, `HostFight.cs` and `FightBroadcast.cs`; modify `SessionContent`, `SessionContentCodec`, `MemberContentReceipts`, `JoinDetails`, `OutboundHandshake`, `PendingAdmission`, `SessionAudience`, `AdmissionControl`, `InboundWiring`, `MemberMessage`, `SessionMembership`, `RosterBroadcast`, `SessionWiring`, `SessionCoordinator`

**Produces:**
- `SessionContent.Fight` (`FightView?`) and `SessionContent.FightRequest` (`FightRequest?`).
- `FightRequest(FightRequestKind Kind, Guid CombatantId, Guid? TurnId, SharedRoll? Roll)`, with kinds Roll, EndTurn, Defer and TakeTurnNext.
- `JoinDetails.Fights` and `SessionAudience.SupportsFights(peer)`, built as `Audiences` is.
- `SessionCoordinator.Fight` (`HostFight`, the DM's operations), `CurrentFightView`, and `RequestFight(FightRequest)`.

- [ ] Add and vet both fields in the codec: at most 50 rows, clean names, unknown kinds ignored. The host refuses a view sent by a member.
- [ ] The host checks ownership by `SeatKey`, the phase, and that a roll is exactly one kept d20 plus a bonus from -99 to +99, with a matching total.
- [ ] An accepted player roll also goes to Chat as a public roll labelled "Initiative". DM-made rolls do not.
- [ ] `HostFight` remembers each player's last bonus for **Roll everyone left**. During setup it adds people who join, unless the DM removed them.
- [ ] `FightBroadcast` remembers the last view sent to each player and sends only changes. It always sends on admission and on resume, and does not count a view as sent while the link is down.
- [ ] Players clear their view when a session starts or ends.

### Task 5: Saving the fight (PR 2)

**Files:** create `src/DungeonMasterXIV.Core/Encounters/FightFile.cs`; modify `Campaign.cs`, `HostingCampaign.cs`, `Plugin.cs`

- [ ] `Campaign.Fight` is a nullable raw `JsonElement`. `FightFile.Save(Fight)` and `FightFile.TryLoad(JsonElement, out Fight?)` convert it, so an unreadable fight is dropped with a log line and the campaign still opens.
- [ ] Save 2 seconds after the first unsaved change, and at once when hosting stops or the plugin unloads.
- [ ] Hosting the campaign restores the fight with owners intact. **End fight** clears it. Back starts empty.

### Task 6: The Initiative tab (PR 3)

**Files:** create `Windows/InitiativeTab.cs`, `FightCardView.cs`, `FightSetupView.cs`, `CombatantMenu.cs`, `InitiativeBonus.cs` and `Windows/Ui/Components/InitiativeRow.cs`; modify `PluginSettings.cs` (`PanelTab.Initiative = 3`), `PanelWindow.cs`, `Plugin.cs`

- [ ] Add the rail button below Session, and the empty states: "No fight yet" with **New fight**, "No fight right now", and Chat's no-session state.
- [ ] Build the spotlight card and list to the spec's sketches. The card stays put and only the list scrolls.
- [ ] Build the DM's add form, the ⋯ menu, and the confirmation on **End fight**.
- [ ] Player card: Roll, End my turn, Defer, Take my turn next. After a press it says "Ending your turn…" or "Deferring…" and the button still works.
- [ ] `InitiativeBonus` is the only source of a player's bonus, so character sheets can replace it later.
- [ ] Mark players who are away, and those whose plugin needs updating, on the DM's rows only.

### Task 7: Alerts (PR 3, needs Task 0)

**Files:** create `src/DungeonMasterXIV.Core/Encounters/TurnAlerts.cs` and `Services/GameChatAlerts.cs`; modify `PluginSettings.cs`, `SettingsTab.cs`, `Plugin.cs`

**Produces:** `TurnAlerts.Hear(FightView view)`, which returns the lines due now, each with its text and whether it has a sound.

- [ ] Use the spec's exact wording. Give each alert once per shown turn, and "your turn" wins over "you're next". The DM gets none.
- [ ] Print names as plain text. A failed sound is logged, and the line still prints.
- [ ] Add the setting, on by default, with the spec's label.

### Task 8: Specs, in-game checks and release

- [ ] In PR 3, amend `initiative.md` and `rolls.md` R-2.13 as the design lists.
- [ ] **Solo:** both phases at the panel's smallest size, hide and reveal, Back after a wrong defeat, and a fight restored after the game is killed.
- [ ] **With a second player:** rolling, ending and deferring, both alerts, a hidden enemy's turn, and reconnecting mid-fight.
- [ ] Fix what that finds, then tag v0.2.0 once you say so.

## How I suggest building it

**Subagent-driven:** an Opus agent builds each task and a fresh reviewer checks it before the next starts. The hidden-enemy and turn rules feed every later task, so a mistake there is cheapest to catch early. The alternative is that I build it all in this session, with one review at the end. That is faster and cheaper, but catches problems later.
