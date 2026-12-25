# World NPCs: put a character from the game where the table can see it

Date: 2026-12-24, checked against v0.2.0. **Status: approved by the owner. Monsters are built, for
the DM and for players, and not released.** Requirements are in [world-npcs.md](world-npcs.md). Humanoid
NPCs are not built. Where building it changed a decision, the text below says so.

The owner asked to place an NPC, using a model that already exists in the game, somewhere in the world.
The owner also decided that it is **for setting scenes**, that it **stays out of duties**, and that
**players see a name above the NPC**. Items marked **(call)** were settled by the designer, and the owner
approved the design with them in it.

## Why

It is for setting scenes. A DM describes a creature or a character, and the table has only text to
picture it with. FFXIV is the map (product-overview D-4), but the DM cannot put anything on it.

**Success:** the DM places a goblin in the clearing, and every player standing there sees the same
goblin in the same spot, facing the same way, with the same name above it.

## Goals

- The DM picks a monster or NPC from the game and places it in the world.
- Everyone in the session who is in the same place sees it.
- The DM can move, turn, resize, hide and remove it.
- A game patch that breaks this leaves chat, rolls and initiative working.

## Non-goals for the first version

- Walking, pathfinding, following, or fighting.
- Custom appearances: modded looks, imported character files, Penumbra or Glamourer support.
- Furniture, props, and visual effects.
- Emotes and poses, and speech bubbles.
- Players placing or moving NPCs.
- Measuring distance, range, or line of sight.
- Linking an NPC to a combatant in the initiative tracker. See "Later: initiative".

## What would make this a failure

- The game crashes.
- An NPC is left behind after the session ends or the plugin unloads.
- Two players in the same place see different things.
- A player learns about a hidden NPC before the DM reveals it.
- Anything about the NPC reaches the game's servers.

## What we know

From reading other plugins' source on 2026-12-24. **None of it has been run by us.**

- The game can create a character that exists only on one client. `FFXIVClientStructs` exposes this as
  `ClientObjectManager.CreateBattleCharacter`. The plugin sets the model and position, waits until the
  character is ready, then turns on drawing.
- The game server takes no part, so **only people running the plugin can see the NPC**, and each client
  creates its own copy.
- Several plugins do this today. MasterEvent, a DM tool, also syncs NPCs to players through a relay.
  Orange Guidance Tomestone is in Dalamud's official repository, and A Realm Repopulated is in its
  testing channel.
- **Monster names are not linked to monster models in the game's own data.** MasterEvent uses a
  community table (LuminaSupplemental) to search by name. Copying the DM's current target needs no table.
- Since v0.2.0 the plugin already references `FFXIVClientStructs`, for the turn alert sound. That is one
  simple call. Creating characters is the first use of it that needs unsafe code.
- A Realm Repopulated reports a crash when `SetupBNpc(0)` was called for a character spawned on water.

**Licences:** this project is MIT. RaidsRewritten and FFXIVClientStructs are MIT. MasterEvent and Brio
are GPL-3.0, and A Realm Repopulated is AGPL-3.0: learn from those, copy no code from them.

## What the throwaway test showed

Run in game on 2026-12-24 by the owner, on macOS with Dalamud 15.0.4.3 and one kind of monster. The code is
on the local branch `spike/world-npc` and is not merged.

- **Stable:** 46 NPCs made, no crash and no error. All but one of those taken away were removed by us. The
  game had already deleted the other at logout, and looking the character up again noticed that.
- **Works:** placing, turning, moving, resizing, naming, 20 quick rounds of placing and removing, standing in
  water, changing zones, a duty, group pose, logging out, and reloading the plugin. Where they should, NPCs
  came back by themselves.
- **They appear 9 to 64 ms after being made.**
- **The game shows no name** for an NPC that cannot be targeted, so the plugin draws it.
- **Size has to be set on the drawn model** (`DrawObject.Scale`). The character's own `Scale` is read only
  when the model is made. Set once, it stays.
- **Eight at once cost nothing measurable:** 76 frames a second without them, 84 with. Larger models were not
  tried.
- **Build against the Dalamud version the game runs.** The default path on this Mac holds a different one, and
  native code depends on it. `DALAMUD_HOME` selects it.
- **Not tested:** Windows, Linux, other kinds of monster, and an NPC in view when a cutscene starts. The
  cutscene itself was detected. **Windows must be tried before a release.**

## What the DM version showed

Run in game by the owner on 2026-12-24, on macOS.

- **Works:** picking from the list, placing, the arrow pad, and coming back when the campaign is hosted
  again. A hidden NPC looks faint to the DM.
- **Grab works,** on stairs, tables and housing furniture too. Clicks, scrolling and Esc did not reach the
  game.
- **No crash and no error in the log.**
- **Not tested:** Windows and Linux; anything on a player's side in the game, or two real clients; an NPC in
  view when a cutscene starts; telling houses, rooms and instances apart; a crowded city; reloading,
  duties, group pose and zone changes with this version, which rests on the throwaway test for them.

## Approaches

- **A. Create real game characters on each client. Recommended.** They are lit, animated and hidden
  behind walls like any other character. The cost is unsafe code that can crash the game and can break
  on a patch.
- **B. Draw a marker or picture over the game with Dalamud's normal UI.** Much safer, but it is a flat
  label, not a model, so it does not do what was asked. It is a possible fallback.
- **C. Depend on another plugin, such as Brio, to create the NPC.** Less code here, but every player
  would need a second plugin, and we would inherit its breakages.

For syncing, use the approach initiative shipped with: **the host sends each player the complete list of
NPCs they may see**, after every change. The next update corrects a lost one, and reconnecting needs
nothing special.

## What the DM can do

### Where the controls are

- **A Scene tab on the rail, below Initiative, shown only while hosting. (call)** It lists the NPCs, with
  the controls for each. `PanelTab.Scene` is `4`; saved tab numbers do not change. If the saved tab is
  Scene and the user is not hosting, the panel opens on Session.
- It has to fit the panel's smallest size, 480 by 360, with one more button on the rail.
- **The form for adding stands above the list.** Below it, each placed NPC pushed the form down, and a double
  click on Place here landed on another button.

### Choosing

- **A searchable list is the main way to pick** (owner's decision while it was being built). The community
  table named above is GPL-3.0, so it cannot ship here. The list comes from Teamcraft's data, which is MIT.
  It has about 12,000 monsters in the game's language, and `tools/monster-names` rebuilds it.
- **The list has gaps.** Teamcraft gives each monster one name, and the game reuses monsters under several:
  the hammer beak from the first test is not in it. It needs a rebuild after each game patch.
- **Use my target** is the second way, and fills those gaps: a monster used this way is remembered in the
  DM's settings. Other players' characters cannot be copied. **(call)**
- **Monsters come first, humanoid NPCs second.** A humanoid also needs face, body, gear and weapons.
  **(call)**

### Naming

- **Players see the NPC's name above it.** It starts as the game's name for the monster, and the DM can
  change it. An empty name shows nothing. **(call)**
- A name is up to 32 characters and is cleaned like a display name, by the host and again by each
  player's client. **(call)** It may also hold the punctuation that the game's names use, because the rule
  for players' names refused about half of the Japanese ones. A longer game name is shortened.
- **The plugin draws the name itself,** because the game shows none for a character that cannot be
  targeted. A name we draw can show through walls, so it fades out with distance. **(call)**
- The DM's list shows the same name, so there is only one to keep track of.

### Placing

- **Place here** puts the NPC where the DM is standing, facing the way the DM faces.
- **Move here** brings an existing NPC to the DM. Turning and size are controls in the panel. **(call)**
- **Grab** carries an NPC along the ground with the mouse, like a furnishing (owner's request). Scroll turns
  it, a left click puts it down, and a right click or Esc puts it back. An invisible window over the game
  keeps the mouse from reaching it.
- **An arrow pad** makes the small moves, laid out like a controller's (owner's request). It follows the
  camera, so up is always away from the DM.
- The NPC cannot be targeted, clicked or attacked. The product never presents it as a real game object.

### Showing and hiding

- An NPC can be placed hidden, so a DM can set a scene up early. The DM sees it faintly; players do not
  have it at all. **(call)**
- **Hidden means absent from what is sent** (product-overview D-13). Nothing is sent when a hidden NPC
  is added, moved or removed, and ids are random so that gaps do not show. Initiative's accepted pause
  is an exception for turns only. NPCs have no exception.

### Limits **(call)**

- 8 NPCs at once, matching MasterEvent. The real ceiling and the frame-rate cost are unknown.
- Size from 0.25 to 4 times normal.

## What a player gets

- NPCs appear when the player is in the same place, and vanish when they leave it.
- **A player can turn this off** with "Show the NPCs my DM places in the world", on by default. **(call)**
- If the game version cannot show NPCs, Settings says so under that box. Players have no Scene tab. The
  approved design had the Session tab say when NPCs are off or unavailable, and that was not built.

## Being in the same place

A zone id is not enough: two players can share one and be in different copies of it. **The place is the
world the player is currently on, the zone, the public instance number, and for housing the ward, plot
or room.**

- A client draws an NPC only when every part matches. If any part cannot be read, it draws nothing.
- Each NPC remembers its own place, so a DM can prepare several.
- **Inn rooms cannot be told apart.** Two players in their own rooms at the same inn count as being in the
  same place, so both see an NPC placed in either.
- **This tells every player in the session where the DM's NPCs are, even players elsewhere.** The place
  travels encrypted, so the relay cannot read it. The DM is told this where they place an NPC. **(call)**

## Safety

- **Never create an NPC** in a duty, in PvP, in a cutscene, in group pose, while changing zones, or
  while logged out. Entering any of these removes the ones already there. They return afterwards.
  **(call)**
- **Duties are blocked with no exception,** including an empty or unsynced dungeon (owner's decision).
  The DM sees "NPCs can't be placed in a duty".
- **Remove every NPC** on zone change, logout, leaving or ending the session, and plugin unload. On a
  zone change the game may already have destroyed them, so clean-up must never use an old pointer.
- Game memory is touched only on the game's main thread, and a character is looked up again each time.
- **Everything received is checked before use:** the model must exist in this client's own game data and
  be on the list of kinds we support, numbers must be finite and in range, and the list must be within
  the limit. A bad entry is dropped and logged without naming anyone (product-overview D-22).
- **It switches itself off when it does not fit the game.** If the needed functions are not found, the
  feature is unavailable and the rest of the plugin runs as normal. This catches a missing function. It
  cannot catch one that is found but behaves differently, so each game patch needs an in-game check.

## How it fits the code

- **Core holds the scene:** the list, its limits, the place comparison, and the function that builds the
  players' view. It has no Dalamud types.
- **The plugin project holds one small service** that makes the world match a wanted list. All unsafe
  code lives there. It is used the same way on the DM's client and on players'.
- **`SessionContent` gains one optional field,** the NPC view, next to `Fight`. `SessionContentCodec`
  rebuilds content field by field, so the field must be added and vetted there, as `VettedFight` does. A
  view sent by a member is refused and counted in `MemberContentReceipts`, because only the host authors
  shared state (product-overview D-3).
- **An empty list is a stated view.** A missing field means nothing changed.
- **Sending follows `FightBroadcast`:** remember the last view sent to each player and send only when it
  differs. Send again on admission, on resume, and to everyone when the host's own connection comes back.
  Dragging a slider sends at most four updates a second, and always the final value.
- **Older plugins:** a joiner says it supports NPCs, as it does for fights. The DM sees which players'
  plugins need updating. The protocol version stays 2 and the relay does not change.
- **Saving (call)** follows the fight. The scene is part of the `Campaign`, with its own version number,
  kept as raw JSON so that a scene this build cannot read is not lost. Changes are gathered for about two
  seconds, by the same `CampaignSaver` that saves the fight, and campaign writes have been crash-safe since v0.2.0. Players save
  nothing. No NPC or place is written to an export (product-overview D-20).

## Spec changes

Made in the same pull request as the code:

- **product-overview D-1, Purpose, and "How state is shared"** say the only thing written into the game
  client is a local echo line, which since v0.2.0 can play a sound. Add characters that exist only on the
  player's own client. The rule that nothing is sent into the game stays as it is.
- **product-overview D-4** says scenes and tokens are not taken from Foundry. State the exception: an
  NPC can stand in the world, with no grid, movement rules, vision or measurement.
- **initiative.md** needs no change from this work.
- **A new area spec,** [world-npcs.md](world-npcs.md), holds the requirements as `R-8.*` and `A-8.*`.
- **distribution R-7.3:** the listing says NPCs are visible only to session members with the plugin.

## Order of work

1. **Throwaway test, local only.** Copy a targeted monster, place it, turn it, show its name, remove
   it. Then change zones, unload the plugin, enter a cutscene and stand in water. Run it on Windows and
   on macOS.
   **If this is not stable, stop here.**
2. **DM only:** the real service, the panel controls and the safety rules.
3. **Syncing** to players, including late joiners and hidden NPCs.
4. **Humanoid NPCs.**

## Checking it

- **Automated, two small tests, following the repo's smoke-test policy:**
  1. Adding, moving and removing a hidden NPC sends players nothing; revealing it sends the full view.
  2. A received list with an unknown model, a non-finite position or too many entries never reaches the
     code that creates characters.
- **In game, solo:** every item under "Safety", and a check that nothing remains after unloading.
- **In game, two clients:** the same spot and facing, a late joiner, a reconnect, and two copies of the
  same zone.

## Open questions

None for the owner. What is still to be tested is under "What the DM version showed".

## Later: initiative

[Initiative](2026-12-24-initiative-design.md) shipped in v0.2.0. The two are meant to meet: a combatant
in the tracker gets a body in the world. That link is not part of this work, which changes nothing in
initiative. What v0.2.0 already settles for it:

- **The link can be by id.** Every combatant and every NPC has a random id that is saved with the campaign.
  The link itself is kept on the DM's client.
- **A linked body must follow what players are shown, not the DM's fight.** While a hidden combatant acts,
  players' screens are frozen on the last visible turn, and a defeat, removal or hiding of the combatant
  being shown is held back until their view moves on. A body that vanished at once would give the hidden
  enemy away. So `PlayerFightView` decides when players see the body change, and the DM sees it at once.
- **The same goes for names.** Hidden monsters can be renumbered on the DM's screen, so a linked body shows
  the name in the players' view.
- **Revealing** shows the row and the body together.

The link still needs its own short design.

## Later: everything else

Emotes, saved scenes, and walking.

## Left to the builder

Type names, file layout, the wire field's shape, exact control layout, the update rate, and how each
part of a place is read from the game.
