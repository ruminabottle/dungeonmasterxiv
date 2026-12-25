# Initiative: one tracker the whole table can trust

Date: 2026-12-24. Target release: v0.2.0. Builds [initiative.md](initiative.md), and amends it and rolls
R-2.13 as listed under "Spec changes".

Items marked **(call)** were settled by the designer, not the owner. Everything else was decided or
approved by the owner.

## Why

Today the turn order lives outside the game: someone keeps it by hand, and it drifts from what really
happened. The plugin listing already advertises initiative, and nothing implements it.

**Success:** anyone at the table can glance at the panel and trust whose turn it is.

## Goals

- The DM sets up a fight, everyone rolls, and every client shows the same order, turn and round.
- Players run their own turns: end, defer, come back in.
- A player is told when they are next and when their turn starts, without watching the panel.
- Hidden enemies stay hidden, on the wire as well as on screen.
- A fight survives a reconnect, a DM crash, and the end of a session.

## Non-goals for this release

- HP, conditions, and turn timers.
- A fight history. The tracker knows the present only.
- **Limited** access (a "mystery" entry). A combatant is hidden or fully shown. It stays in the spec
  for later.
- Message ids and acknowledgement for chat lost on a silently dead connection. Separate work.
- An interface for making someone an Assistant. None exists today.
- Reading initiative bonuses from character sheets. See "Later: character sheets".

## What would make this a failure

- Two people looking at their panels and seeing different turns.
- A player working out from the plugin that something hidden is there, by anything except a pause.
- A player losing their turn to a double click, a dropped connection, or a forgotten deferral.

## Approaches

- **A. Send each player their whole view after every change. Picked.** The host works out what players
  may see and sends the complete list, as `RosterBroadcast` does for the roster. The next update
  corrects a lost one, and reconnecting needs nothing special. It cannot replay a fight.
- **B. Send each change as an event** and rebuild the list on each client. It gives a history nearly
  free, but one missed event leaves someone on the wrong turn, and hidden events leave gaps to cover.
- **Ruled out: players updating each other.** The DM's client is authoritative (product-overview D-3).

## The fight

### Setting up

- The DM presses **New fight**. Everyone at the table is added, except the DM. Players' panels show
  "A fight is starting".
- Someone who joins during setup is added too, unless the DM already removed them from this fight.
  Someone who joins after the start is not; the DM adds them. **(call)**
- The DM adds monsters by name, how many, bonus, and Hidden. **+ Add** also lists players at the table
  who are not in the fight. A player who plays a character the DM handed them counts as already in.
- "Goblin × 2" becomes Goblin 1 and Goblin 2. One monster gets no number unless the name is taken.
- **Names must not give a hidden monster away (call).** Players see the names they would see if the
  hidden monsters did not exist. A revealed monster is named as if the DM had just added it: "Goblin"
  if it is the only one players can see, then "Goblin 2". Names players can see do not change. On the
  DM's screen, a hidden monster keeps its name while that exact name is free, or while players are still
  shown it under that name. Otherwise it takes the first free one.
- **Limits (call):** 50 combatants, 20 per add, names up to 32 characters cleaned like a display name
  (session-layer R-1.3j, which also sets a safety bound in bytes), and a bonus from -99 to +99. A
  full view must fit well inside the relay's 64 KiB message.

### Rolling

- A roll is one d20 plus a bonus. The player types the bonus and presses **Roll**. The field keeps its
  value for the rest of the session.
- Each combatant rolls once per fight. The DM can clear a number to allow another roll. **(call)**
- A player with several combatants is asked for each in turn.
- **Roll monsters** rolls for every unrolled DM-owned combatant. **Roll everyone left** also covers
  players. A player's own character uses the last bonus the host accepted from them this session, or +0.
  A monster always uses the bonus the DM typed, even when handed to a player. **(call)**
- During the fight, **Roll monsters** shows while a DM-owned combatant has no number, and **Roll everyone
  left** while a player's has none.
- The DM can set any number. It then shows "set by DM"; a rolled number does not, even if the DM sets it to
  what it already is.
- Players' initiative rolls appear in Chat as ordinary public roll cards labelled "Initiative", and in
  saved logs as ordinary rolls. The label never carries a combatant's name, because exports name
  nobody (product-overview D-20). Rolls the DM makes for players appear only in the tracker. **(call)**
- Monster rolls appear only in the tracker. Players see a visible monster's number, never its bonus or
  die.

### Order

- Highest first. Ties go by which number the host received first, and the DM can move someone within a
  tie. Combatants without a number go last, in the order they were added.
- **Starting fixes the order as a list, and from then on the list is the order.** Deferring moves
  people in it without changing their number.
- During the fight, a combatant who is added, or whose number changes, moves at once to just before the
  first one with a lower number. Changing the current combatant's number does not end their turn.
  **(call)**

### Turns

- **Next** starts the turn of the first combatant in the order who has not gone this round, skipping
  defeated and deferring ones. When everyone has gone, the round goes up by one and the list starts
  again.
- **The host tracks who has gone this round, separately from the order.** So correcting a number never
  costs anyone a turn or gives them two. Mara (21) is acting and is corrected to 10: Goblin (15) is
  still next, and Mara does not go again this round. Someone added above the current turn counts as
  having gone, and first acts next round. **(call)**
- A player can end the turn of a combatant they own. The DM can end any turn.
- **Jump** starts any combatant's turn now. The round and order stay as they are. Everyone above them
  then counts as having gone this round, and everyone below as not. Jumping to someone deferring places
  them right after the interrupted turn, or, while a hidden combatant acts, right after the one players are
  shown. Hidden ones who had gone, the interrupted one included, do not go again. **(call)**
- **Back** returns to the turn that was really taken before. **(call)**
  - It restores that turn's order, round, deferrals, and who had gone. Anyone added since is still to go,
    even above the current turn. This is the same with or without hidden enemies, and players may see the
    view change.
  - It keeps later edits to numbers, names, hidden, defeated, and who is in the fight. Anyone added, or
    whose number changed, since then is placed by number. That does not change who has gone, with one
    exception: someone who counted as gone only because they were added above the current turn, and has
    since been corrected to below it, is still to go. So Back can give a turn, but never take one away.
  - **It undoes the click that ended the turn.** If that was marking the combatant defeated or removing
    it, that is undone too, so Back fixes a misclick.
  - It passes over turns whose combatant has since been defeated or removed in some other way. It also
    passes over a turn it cannot restore, because the removed combatant no longer fits in a full fight,
    or because that player has been added again.
  - It passes over a deferral that handed the turn straight back, which is not a turn of its own.
  - It reaches at least 50 turns. It is not saved, so after a resume it is off until a turn passes.
- Removing the current combatant, or marking it defeated, starts the next turn. **(call)**
- **Someone brought back from defeated acts at their place in the order.** If that place has already passed
  this round, they wait for it next round. Mara (21) was defeated in round 1. In round 2 the DM brings
  them back during Goblin's turn (15): Eli (14) is next, and Mara acts at 21 in round 3.
  - A place passes when a turn starts for someone after it. So marking the wrong combatant defeated and
    undoing it before the next turn starts changes nothing.
  - If they had already acted this round, they do not act again.
  - If it was their own turn, marking them defeated ended it. Undoing that from the row only clears the
    mark. **Back** returns the turn, before or after that. **(call)**
  - Correcting a number while defeated moves them, but does not give back a place that has passed. Ties go
    by the order of the list, as always.
  - Someone deferring has no place to miss: they still go at the end of the round. If they had asked to take
    their turn next and that moment passed while they were defeated, they have to ask again. **(call)**
- If nobody can act, there is no current turn and the DM sees "Nobody left to act". Once someone is brought
  back, **Next** goes on, in a new round if everyone who can act has had their place. **(call)**
- **End fight** asks first, then closes the tracker for everyone. Ending the session does not end the
  fight.

### Deferring

- A player can defer only on their own turn. The DM can defer any combatant on its turn, monsters
  included.
- They leave the order and are marked "deferring". The next turn starts.
- **Take my turn next** puts them in as soon as the current turn ends. If several press it, they go in
  the order the host received it. The DM can do this for anyone.
- Someone who never comes back in goes at the end of the round, in the order they deferred. The round
  does not go up until they have gone.
- **They keep the new place in later rounds**, and keep their number.
- Defer is always offered on your turn, even to the last player in the order. If nobody else is left
  this round, their turn simply starts again. Greying it out would say who else is, or is not, still
  to act. **(call)**

## Hidden enemies

**While a hidden combatant acts, players' screens stay on the last visible turn. A pause is the only
clue they may get.**

- One view is built for all players; only the "yours" marks differ. A hidden combatant is not in it.
- The view holds the **shown turn**: the most recent turn whose combatant was visible when it began.
  The round shown is that turn's round. If a hidden enemy goes first, players see "Round 1" with nobody
  acting.
- "Next" in the view is the next visible combatant, even if a hidden one acts in between.
- **Nothing is sent when a hidden change leaves the players' view the same.** An identical update is
  itself a clue.
- Combatant ids and turn ids are random. A counter would show gaps. Totals such as "6 in the fight" are
  on the DM's screen only.
- **After a player ends their turn,** the card says "Ending your turn…" and the button stays usable
  until the view moves on. It looks the same whether a hidden enemy is acting or the connection is slow.
  Deferring works the same way with "Deferring…", and players see the deferral only when their view
  moves on.
- **Back** restores the shown turn of the turn it returns to. If that shown combatant has since been hidden,
  removed or defeated, the view stays on the turn it shows now.
- **While a hidden combatant acts, the shown turn is frozen.** If the combatant being shown is defeated,
  removed or hidden, players see that only when their view moves on, like a deferral. Without the hidden
  enemy the view would have moved on at once, so showing it would be a clue. Other visible changes, such
  as another combatant's number, still appear at once. **(call)**
- **When nobody can act,** the view freezes in the same way. **(call)**
- **Reveal** puts the combatant in the view at its real place at once. If it is acting, its turn is
  shown.
- **Hiding** a visible combatant removes it from the view. If its turn is being shown, that waits until
  the view moves on, and the DM's row says "hidden after this turn". **(call)**
- **One exception to "only a pause":** when a hidden enemy opens the fight, players see "Round 1" with
  nobody acting. No earlier turn exists to stay on.
- **More cases are accepted.** Each needs an unusual moment, and closing it would cost more rules than it
  saves:
  - If every combatant players can see is out of the fight, hidden ones may use up whole rounds, and the
    round number players see can then skip.
  - When the DM jumps to a hidden combatant, those passed over lose their turn as with any jump, even if
    players were shown them as next.
  - When the DM jumps away from a hidden combatant that has opened the next round, players see the target
    act in that new round, where the jump would otherwise have stayed in the old one.
  - When Back returns to an earlier hidden turn in the same pause, a "take my turn next" pressed since is
    dropped, and who is next can change while the shown turn stays.
  - After Back, combatants tied on a number that was changed since can stand in another order than players
    saw before. This can also happen with nothing hidden.
  - If the shown player's combatant is removed and added again during a pause, it can act straight after
    the pause, although players were shown someone else as next.
  - If the shown combatant is defeated during a pause, players can still see it as next until their view
    moves on, because its defeat is held back.
  - If a hidden enemy opens the fight, a combatant revealed above it before any turn is shown can be shown
    as next, and then wait for the next round.
- **The order must not give a hidden enemy away either:**
  - Combatants players can see are placed by comparing with each other only. A hidden number never decides
    where they go. Hidden ones are placed against everyone.
  - While a hidden combatant acts, anyone in sight who is added, or whose number changes, is placed as if
    the shown turn were still going on. Someone added above it counts as having gone, and someone added
    below it is still to go. A correction still never costs a turn. If no turn has been shown yet, everyone
    is still to go.
  - Whether the place of someone brought back has passed is judged by the turns players have seen, so a
    hidden turn passes over only hidden combatants. The shown combatant has already acted, so bringing it
    back during a pause changes nothing for players.
  - Revealing someone never changes whether they have gone.
  - Someone who takes their turn next goes right after the shown combatant, and still acts as soon as the
    hidden turn ends.
  - Once a hidden enemy has opened the next round, the round players see is over for everyone, and the DM's
    round never goes back by itself. Anyone in sight who is added, brought back from defeated, or renumbered
    then acts in the new round, and players see its first visible combatant as next. The accepted cost: a
    newcomer who could have acted at the end of the old round waits for the new one.
  - If a player's combatant is removed and added again while the old one is still shown, players see the new
    one only when their view moves on.
- **Only DM-owned combatants can be hidden,** and handing one to a player reveals it. This keeps one
  view for all players. **(call)**

## Alerts

- Two private lines in the player's own FFXIV chat log, each with the sound `<se.3>` plays:
  - "You're next, after Mara."
  - "It's your turn."
- A third line, "A fight is starting. Roll initiative.", has no sound. **(call)**
- With several combatants, the line names the one meant: "Wolf is next, after Mara." **(call)**
- **The client works alerts out from the players' view,** so they cannot say more than the panel does.
- Each is given at most once while a turn is shown, including after a reconnect, and the roll line once
  per fight. After Back, a player is told again only if where they stand has changed. If a defeat, jump or
  deferral makes someone next mid-turn, they are told then. Someone who is both acting and next hears only
  that it is their turn. **(call)**
- The DM gets none, and a defeated combatant raises none. **(call)**
- One setting, on by default: "Tell me in game chat when a fight starts, when I'm next, and when it's my
  turn".
- **Nothing is sent to the game or to anyone.** This is a local line (product-overview D-1), printed
  with a chat type the player can filter (rolls R-2.13). Names go in as plain text, never as game
  formatting or macro codes. If the sound fails, the line still prints.

## The Initiative tab

A third tab on the rail, below Session, with a raised-fist icon, because the icon set has no crossed
swords. It follows the approved mockups (spotlight layout), which are local files and not in the
repository. In text:

```
DM, fight running                        Player, on their turn
┌──────────────────────────────────┐     ┌──────────────────────────────────┐
│ Round 2 · acting now             │     │ Round 2                          │
│ GOBLIN 1                         │     │ YOUR TURN, ELI                   │
│ [‹ Back] [Next turn ›] Next: Eli │     │ [Defer] [End my turn] Next: Mara │
└──────────────────────────────────┘     └──────────────────────────────────┘
   21  Mara                                 21  Mara
   18  Assassin        hidden · Reveal      15  Goblin 1            set by DM
 ▸ 15  Goblin 1        set by DM   ⋯      ▸ 14  Eli                 you
   14  Eli                         ⋯         9  Goblin 2            defeated
    9  Goblin 2        defeated    ⋯         –  Tuka                deferring
    –  Tuka            deferring   ⋯
 [+ Add]                  [End fight]

DM, setting up                           Player, setting up
┌──────────────────────────────────┐     ┌──────────────────────────────────┐
│ Setting up                       │     │ A fight is starting              │
│ WAITING FOR ELI                  │     │ ROLL INITIATIVE, ELI             │
│ [Roll monsters]                  │     │ Your bonus                       │
│ [Roll everyone left][Start fight]│     │ [+3]  [Roll d20+3]               │
└──────────────────────────────────┘     └──────────────────────────────────┘
 Add a monster: name, how many,
 bonus, Hidden, [Add]
```

- **The card never scrolls away.** Only the list scrolls.
- **Player, someone else's turn:** "Goblin 1 is acting" and who is next. **While deferring:** the same,
  with **Take my turn next** and "If you wait, you go at the end of the round", until they are shown as
  next.
- **Once the DM has ended the session,** players keep the fight on screen without its buttons while it
  closes.
- **Nobody shown as acting** happens only at the start: the card says "Round 1" and "Waiting for the
  first turn". **(call)**
- **⋯ on each row, DM only:** change or clear the number, move up or down within a tie, jump to their
  turn, defer or bring back in, hide or reveal, mark defeated or undo it, hand to a player or take
  back, remove.
- **Start fight** works before everyone has rolled.
- **Styling:** the current row has a `Gold` edge and ▸, hidden rows use the `Private*` colours, defeated
  names are struck through, and deferring rows sit at the bottom with a dashed edge.
- **It fits the panel's smallest size,** wrapping buttons to a second line if needed.
- **With no fight:** the DM sees "No fight yet" and **New fight**. Players see "No fight right now".
  With no session, everyone sees "No session yet" and "Host or join a session to run a fight."
- `PanelTab.Initiative` is `3`. Saved tab numbers do not change.

## How it fits the code

- **The rules live in Core with no Dalamud or network types:** the fight, its operations, and the
  function that builds the players' view. The host's client is the only one that runs the rules.
- **`SessionContent` gains optional fields:** the view (host to player) and a request (player to host:
  roll, end turn, defer, take turn next). The protocol version stays 2. `SessionContentCodec` rebuilds
  content field by field, so new fields must be added and vetted there, and `MemberContentReceipts`
  must refuse a view sent by a member.
- **No fight is a stated view, not a missing field.** A missing field means "nothing changed".
- **The host checks every request:** the sender owns the combatant, the phase allows it, and a roll is
  exactly one d20 plus a bonus in range. End and Defer name the turn they mean, so a repeated or late
  one does nothing. The one limit: if the DM has pressed Back to that same turn since, a late duplicate
  ends it again. "Take my turn next" names the turn the player was shown, and counts if that turn was
  shown since they deferred. After a Back, one may be dropped or an old one may count.
- **Requests wait out a dropped connection** as chat does (`MemberMessage`). One sent just before the drop
  is noticed is lost, so the card then stops saying it is on its way.
- **The view goes out** on every change to it, to a player on admission and on resume, and to everyone
  when the host's own connection comes back, since views sent as it dropped may be lost. Otherwise the
  same view is never sent twice in a row.
- **Owners are kept by `SeatKey`.** The view never carries it or a participant id: each combatant is
  marked yours or not.
- **Older plugins:** a joiner says it supports fights, as it does for `Audiences`. A player whose plugin
  does not is still added, and the DM's row says "Eli's plugin needs updating for initiative". The DM
  rolls and ends turns for them.
- **Someone who leaves** stays in the fight, marked away on the DM's screen. The DM can act for them.
- **Assistants:** if one ever exists before their rights are built, they get the players' view.
  **(call)**

### Saving

- The fight is part of the `Campaign`, saved within a few seconds of a change, with bursts gathered into
  one write, and once more on a clean end.
- **Writes must become crash-safe first.** `CampaignFileArchive.WriteCampaign` overwrites the file in
  place, so a crash mid-write can destroy the campaign. Write a temporary file and swap it in, so the
  previous save survives (session-layer A-1.11f).
- Hosting that campaign again brings the fight back as it stood, with players matched to their
  combatants by participant id as they return.
- A fight that cannot be read, or that a newer version saved, is set aside: the campaign opens without
  it, with one log line. Its data stays in the campaign's file until the DM starts a new fight. **(call)**

### Later: character sheets

The owner expects bonuses to come from character sheets later. So the bonus reaches the roll through
one small source, today "what the player typed", and nothing else assumes a person typed it.
initiative.md and product-overview D-4 currently say the plugin never reads a sheet; the character
sheet design has to settle that, not this one.

## Spec changes

Made in the same pull request as the code:

- **initiative.md**
  - R-3.4 and A-3.1: the order is set at the start; deferring moves people in it.
  - R-3.5: add deferring, and Back as described here.
  - R-3.6 and A-3.11a: a pause on the last visible turn, or before the first one, is the one permitted
    clue, beside the accepted cases listed under "Hidden enemies". An update sent for a hidden change is
    still a failure.
  - A-3.4b (Limited): marked not built yet.
  - Out of scope: turn alerts are built and can be switched off. Timers are still not built. Note that
    bonuses may later come from character sheets.
- **rolls.md R-2.13:** turn alerts are a separate default-on line with their own setting. The roll and
  membership echo is still not built.
- **rolls.md R-2.2:** the DM may roll initiative for players, in the tracker only. **R-2.7:** speaking as a
  hidden combatant is left for when NPC speakers are built.
- **product-overview.md D-13:** a pause is the one permitted timing clue.
- **session-layer.md R-1.3j and A-1.2s:** a name also has a safety bound of 256 bytes.

## Checking it

- **First, in game:** a throwaway build that prints one line and plays the sound. The plugin has never
  written to game chat, and the alerts depend on it.
- **Automated, following the repo's smoke-test policy, two small tests:**
  1. A fight with a hidden enemy: over a full round that includes a defeat while it acts, players get the
     same sequence of views as in the same fight without it, ignoring random ids, when each arrives, and
     an opening "nobody acting" view. No view is sent twice in a row.
  2. Defer, come back in, and finish the round: order, round and turn are right, and a repeated End does
     nothing.
- **In game, solo:** both phases at the smallest panel size, hide and reveal, Back, and a fight resumed
  after the game is killed.
- **In game, two clients:** rolling, ending and deferring turns, both alerts, and reconnecting mid-fight.

## Left to the builder

Type names, file layout, the wire field shapes, the save delay, how Back stores earlier turns, exact
spacing, and how the work is split into pull requests.
