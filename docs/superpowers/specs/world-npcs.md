# World NPCs: product spec

Describes the current product. The reasons, the approaches weighed and what in-game testing showed are in
[the world NPCs design](2026-12-24-world-npcs-design.md).

Principles are cited as `product-overview D-n` and session requirements as `session-layer R-1.x`; neither
is restated here. "Scene" here is the DM's list of placed NPCs.

## Purpose

A DM sets a scene by standing a creature from the game in the world, where everyone in the session who is
in the same place sees it. It is scenery: it does not walk, fight, or count for anything.

## Requirements

### R-8.1 What an NPC is

- **A character that exists only on each client that shows it,** made from a model the game already has.
  The game's servers are never told about it (product-overview D-1), and nobody without the plugin sees it.
- It cannot be targeted, and the plugin never presents it as a real game object.
- **Monsters only.** Humanoids, players, pets and companions are refused.
- It has a name, a place, a position, a facing, a size and whether it is hidden. Its id is random.
- **Limits:** 8 NPCs in a scene, sizes from 0.25 to 4 times the monster's own, and names of up to 32
  characters.

**Acceptance criteria**
- **A-8.1** An NPC cannot be targeted by clicking or by the game's targeting keys.
- **A-8.1a** With 8 NPCs placed, the DM cannot place a ninth and is told why.

### R-8.2 Choosing a monster

- **The DM searches a list by name and picks from it.** Names are in the game's own language. Monsters
  that share a name but differ in model or rough size are numbered, as in "(look 2)".
- The game's data does not say which name goes with which monster, so the plugin ships a list derived from
  Teamcraft (MIT). **It has gaps:** it gives each monster one name, and monsters newer than the list are
  missing until it is rebuilt for a release.
- **Use my target** picks the monster the DM is targeting, whether or not the list has it. The plugin
  remembers it, on that machine, so the list has it from then on.

**Acceptance criteria**
- **A-8.2** Target a monster the list lacks and press **Use my target**: it can be placed, and it is in the
  list after a restart.
- **A-8.2a** Targeting a player, a pet or a humanoid picks nothing and says why.

### R-8.3 Placing and changing

- **Place here** puts the NPC where the DM stands, facing the way the DM faces.
- **Grab** carries it under the mouse, along the surface the mouse points at and within 50 yalms of the DM.
  Scrolling turns it. A left click puts it down; a right click or Esc puts it back as it was. Meanwhile
  clicks, scrolling and Esc do not reach the game. The plugin withholds them, and sends nothing in their
  place.
- **The arrow pad** moves it in small steps as the DM's camera sees them, with height apart. Holding an
  arrow keeps it moving.
- The DM can also set its facing and size, rename it, hide or reveal it, bring it to where they stand
  (**Move here**), and remove it. Removing asks first.
- **Names** start as the game's name for the monster, shortened if too long. They are cleaned like a display
  name (session-layer R-1.3j), but may also hold the punctuation that the game's names use. An empty name
  shows nothing.
- The plugin draws the name above the NPC, because the game shows none. It can show through walls, and it
  fades out between 15 and 30 yalms.

**Acceptance criteria**
- **A-8.3** Grab an NPC, move and turn it, and press Esc: it is back where it was, facing as it did, and the
  game's menu has not opened.
- **A-8.3a** Clicking to put an NPC down targets nothing, and scrolling while holding it does not zoom the
  camera.

### R-8.4 Hidden NPCs

- An NPC can be placed hidden, and hidden or revealed later. The DM sees a hidden one faintly.
- **Hidden means absent from what is sent** (product-overview D-13). Adding, changing or removing a hidden
  NPC sends players nothing, and never delays what they are sent about the others.
- Players know an NPC by a random id that changes each time it comes into sight, and are sent NPCs in the
  order of those ids. So a revealed NPC does not show that it was there earlier, or that they saw it before.

**Acceptance criteria**
- **A-8.4** The DM adds, moves and removes a hidden NPC: nothing is sent to any player. The DM reveals one:
  players are sent every NPC they may see, that one included.

### R-8.5 Being in the same place

- **The place is the current world, the zone, the public instance, and for housing the ward outdoors or the
  exact house, apartment or room indoors.** A client shows an NPC only when every part matches its own. If a
  part cannot be read, it shows none.
- Each NPC keeps its own place, so a DM can prepare several.
- **Every player whose plugin supports NPCs is sent the place of every visible one, wherever they are.** The
  Scene tab tells the DM so. It travels encrypted, so the relay cannot read it (product-overview D-11).
- **Known limit:** the game gives nothing here to tell inn rooms apart. Two players in their own rooms at
  the same inn count as being in the same place.

**Acceptance criteria**
- **A-8.5** Two players in the same zone but different instances: only the one in the NPC's instance sees it.
- **A-8.5a** Two players in different houses in the same ward: only the one in the NPC's house sees it.

### R-8.6 When NPCs are taken out of the world

- **Never in a duty,** with no exception for an empty or unsynced one. Also never in PvP, in a cutscene, in
  group pose, while changing zones, or while logged out. The Scene tab says which applies.
- Entering any of these takes the NPCs out of the world. They return afterwards.
- They also go when the session ends, when a player leaves it, and when the plugin unloads.

**Acceptance criteria**
- **A-8.6** With NPCs out, enter and leave each of: a duty, group pose, a cutscene, another zone, the title
  screen. None is seen during it, and each is back afterwards.
- **A-8.6a** Unload the plugin with NPCs out: none is left.

### R-8.7 Players

- Players get the visible NPCs on admission, on every change, and after a reconnect on either side.
  Dragging a control sends at most four updates a second, and always the final value.
- **A player can switch NPCs off** with "Show the NPCs my DM places in the world" in Settings, on by
  default. It affects only their own screen, and the DM is not told.
- **Only the host authors the scene** (product-overview D-3). One sent by a member is refused and counted.
- **What is received is checked before it is used.** Numbers must be finite and in range and the limits
  must hold. This client's own game data must have the monster with the same model, and the size comes from
  there. An NPC that fails is left out, and no record of it names anyone (product-overview D-22).
- A player whose plugin is too old for NPCs is not sent any, and the Scene tab names them to the DM.

**Acceptance criteria**
- **A-8.7** A player who joins after NPCs were placed sees the same ones, in the same spots, as a player who
  was there throughout.
- **A-8.7b** NPCs are made in a burst of at most 16 and then 2 a second, whatever a player's client is sent.
- **A-8.7a** A received scene with a non-finite position, an unknown monster or too many NPCs: the bad ones
  are never made, and the game keeps running.

### R-8.8 Saving

- **The scene is part of the campaign and saves itself,** as an encounter does (initiative R-3.11).
  Hosting the campaign again brings it back, hidden NPCs included.
- **A scene that cannot be read, or that a newer version saved, is set aside.** The campaign opens without
  it, and the Scene tab warns that placing an NPC replaces it.
- Players save nothing, and no NPC or place is in any export (product-overview D-20).

**Acceptance criteria**
- **A-8.8** Place NPCs, end the session and host the campaign again: they are back, with their names, sizes
  and hidden state.

### R-8.9 When the game does not fit

- If the game functions that NPCs need are missing, as after a patch, NPCs are off and the rest of the
  plugin works. The Scene tab says so to the DM, and Settings says so to a player.
- A monster that this game does not have is left out. The Scene tab marks it "couldn't be shown".
- This cannot catch a function that is still found but behaves differently, so **each game patch needs a
  check in the game.**

### R-8.10 The Scene tab

- It is a tab below Initiative on the rail, **shown only while hosting.** Players have none. If it was the
  tab last used and no session is being hosted, the panel opens on Session.
- The form for adding stands above the list, so that placing an NPC does not move the buttons under the
  mouse. It stays open, so several can be placed in a row.
- Selecting an NPC in the list opens its controls. One that is hidden, elsewhere or could not be shown says
  so in its row.

### R-8.11 NPCs in initiative

- **Place here** can place several at once, 2 yalms apart, and **Add to initiative** puts each in the turn order
  with its own body. It starts setting up a fight if there is none.
- **An NPC already placed can be added too,** from its controls, with a bonus. It keeps its body, and stays
  hidden if it was.
- While there is no fight, both say that adding starts one, because players are then told to roll, even if
  every NPC added is hidden.
- A monster already in the turn order can be given a body from its ⋯ menu. A player's own character cannot.
  Placing the body, or cancelling, returns to the Initiative tab.
- A tied body takes its name, and whether it is hidden, from its combatant. **A defeated one leaves the world,
  and returns if that is undone.** Whoever's turn it is has a marker over their name.
- When a combatant is removed or the fight ends, its body stays as an ordinary NPC, or is removed if defeated.
- **Players see bodies as they see the turn order.** While a hidden combatant acts, neither moves on, so a body
  never gives one away. The DM sees every change at once.

**Acceptance criteria**
- **A-8.9** While a hidden combatant acts, mark the shown one defeated: players see no change until their turn
  order moves on.
- **A-8.9a** Place a hidden NPC while a fight is being set up, then add it to initiative: nothing is sent to
  any player.
- **A-8.10** Place three and add them to initiative, defeat one, undo it, and end the fight: the bodies follow.

## Out of scope

- Walking, following, fighting, emotes and speech bubbles.
- Humanoid NPCs, for now, and custom or modded looks.
- Furniture, props and visual effects.
- A grid, collision, distance, range and line of sight (product-overview D-4).
- Players placing or moving NPCs.

## Open questions

- Whether NPCs are stable on Windows and Linux. **Windows must be tried before a release.**

## Retired IDs

None.
