# NPCs in initiative — design

**Status: approved 2026-12-24.** Builds on [world NPCs](2026-12-24-world-npcs-design.md) and
[initiative](2026-12-24-initiative-design.md). Items marked **(call)** are the builder's, open to challenge.

## What it is for

A monster in the turn order can have a body in the world. The DM places three goblins and gets Goblin 1 to 3 in
initiative, each tied to its own body.

## How the DM uses it

- **Scene tab:** choose **How many**, tick **Add to initiative**, give a bonus, and press **Place here**. The bodies
  stand in a row, 2 yalms apart. If there is no fight, this starts setting one up. **(call)**
- **Initiative tab:** a monster's ⋯ menu has **Give it a body**, which opens the Scene tab to pick one.
- Player characters are never tied to a body: they are already there.

## Once tied

| In initiative | The body |
|---|---|
| Renamed or renumbered | Its name follows |
| Hidden or revealed | It is hidden or revealed. The Scene tab's own Hide and Reveal act on the combatant |
| Its turn | The name above it is marked |
| Defeated | It disappears, and returns if that is undone |
| Removed, or the fight ends | It stays as an ordinary NPC. A defeated one is removed |

Removing the body leaves the combatant in the fight.

## Players see bodies as they see the turn order

While a hidden enemy acts, players' turn order stays on the last turn they could see. A body that changed sooner would
give the enemy away. So for players a tied body's name, presence and defeat come from **their view of the fight**
(`PlayerFightView`), never from the DM's fight. A body whose combatant they cannot see is left out, like any hidden NPC.
The DM sees every change at once.

A combatant removed while players are still shown it keeps its body until their view moves on.

When the DM hides or defeats one that players are still shown, players keep what they last saw of its body: moving or
removing it sends nothing until their view moves on. A hidden body loses its number when it is untied, because
"Goblin 3" would say that there are two more.

Back can return a combatant that had left, and its body is then tied again. If the campaign's fight cannot be read,
bodies keep their ties for when it can, and act as ordinary NPCs meanwhile.

## Data

- `SceneNpc` gains the combatant's id and whether it is down. Both are saved with the scene.
- Players are sent the combatant's id with a body. They already have it from the turn order, and use it to mark whose
  turn it is. They are never sent a body that is down.
- The DM's scene copies each tied combatant's name, hiding and defeat after every change to the fight. So when a
  combatant goes, the body already has its last state.

## Limits

- 8 NPCs at once, though a fight holds 50. The rest have no body.
- What players last saw of a body is not saved. Ending the session while a hidden enemy acts, and hosting again, can
  show players a hide or defeat made in that turn early.
- If a fight cannot be read, a hidden body keeps its number until the DM renames it.
- No death animation. It needs its own test in the game.
- Initiative's names allow less punctuation than the game's. Other marks become a hyphen for a tied monster. **(call)**

## Tests

- While a hidden combatant acts, the DM marks the shown goblin defeated, hides it and removes it: players are sent
  nothing about bodies until their turn order moves.
- Place, defeat, undo, and end the fight: the bodies follow as in the table.
