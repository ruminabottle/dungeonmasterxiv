# Initiative: product spec

Describes the current product. Converted 2026-09-29 from `PRD-3-initiative.md`, plus the resolved
escalations that bear on it; the original is archived at
`~/archive/dungeonmasterxiv-agent-team-2026-09-29/claude/team/product/prd/PRD-3-initiative.md`.

Principles are cited as `product-overview D-n`, session requirements as `session-layer R-1.x`, and
roll requirements as `rolls R-2.x`; none is restated here. The full rules, with their reasons, are in
[the initiative design](2026-12-24-initiative-design.md). "Encounter" here is what the plugin's own
text calls a fight.

## Purpose

Initiative order is the second problem the product exists to solve: everyone can see whose turn it
is, on every admitted client, without anyone keeping it up by hand (product-overview "Problems it
solves"). An encounter is an explicit object the DM creates, populates, starts and ends, with a
roster of combatants each holding a numeric initiative.

## The model: Foundry VTT's combat tracker

Deliberately modelled on Foundry's, per product-overview D-4 and its "not a Foundry system" framing.
Reference: <https://foundryvtt.com/article/combat/>.

**Taken:** an encounter as an explicit object the DM creates, populates, starts and ends. A roster of
combatants each holding a numeric initiative. Roll-all versus roll-for-NPCs, so players roll their
own. A distinct "begin encounter" step separate from adding people. Next-turn and round advancement.
Hidden combatants the DM can see and players cannot. Defeated markers. The DM able to edit any
initiative value directly.

**Not taken, because there is no map:** tokens, scenes, and selecting combatants by clicking them on
a canvas. Combatants here are session participants plus DM-created entries.

**Not taken, because of product-overview D-4:** Foundry derives initiative from the game system's
formula — Pathfinder's Perception, 5e's Dexterity. This product encodes no system; see below. Scenes,
tokens, canvas, vision, lighting, walls and movement are also not taken, for the same reason: FFXIV is
the map.

## How initiative is determined

**A flat `d20`, plus an optional modifier the participant types themselves**, from -99 to +99. The
plugin never knows what a Perception score is, and never computes a bonus (product-overview D-4). It
reads no sheet today. Bonuses may later come from character sheets; that area's design settles how.

The modifier is a field where a human types a number they already know, not a rules engine — the
plugin still knows nothing about where the number came from. Nearly every tabletop system gives
initiative a bonus, and a tracker that cannot express `d20+4` forces arithmetic in the player's head
and a correction request to the DM.

## Requirements

### R-3.1 The encounter

- The DM creates an encounter. It exists in the session and is visible to every admitted participant
  (the DM's client is authoritative for it: product-overview D-3).
- Creating an encounter is separate from **starting** it. A DM assembles the roster, gets initiative
  in, and then begins.
- The DM ends an encounter. Ending is explicit, never implicit. The DM is asked to confirm, and then the
  tracker closes for everyone, with no announcement. Ending the session does not end the encounter
  (R-3.11), but players can then ask nothing more of it, so their buttons go.
- One active encounter per session. Sequential encounters are fine; concurrent ones are not.
- **Each encounter starts with no initiative values.** Nothing carries over from an earlier encounter
  in the session; everyone rolls again. A resumed encounter keeps its own order (session-layer
  R-1.6a); that is the same encounter continuing, not a new one.

**Acceptance criteria**
- **A-3.6** The DM creates an encounter and it appears on every admitted client whose plugin supports
  encounters (R-3.7).
- **A-3.6a** A second encounter in the same session starts with no initiative values, whatever the
  first one held.

### R-3.2 The roster

- **Creating an encounter adds everyone at the table except the DM.** Someone who joins during setup
  is added too, unless the DM already removed them from this encounter. Someone who joins after the
  start is not; the DM can add them. A player who plays a character the DM handed them counts as already
  in.
- **Every combatant has one owner: a participant or the DM.** A participant can own several (their
  character plus a companion or a summon), each its own entry with its own initiative and status. The
  DM can hand a combatant to a participant or take it back.
- The DM can add **DM-controlled combatants** — monsters, NPCs — which are entries with a name, owned
  by the DM. The DM gives a name, how many, a bonus, and whether they are hidden. A DM running six
  goblins adds them once and gets six entries, "Goblin 1" to "Goblin 6".
- **A name never gives a hidden combatant away.** Players see the names they would see if the hidden
  ones did not exist. A revealed combatant is named as if the DM had just added it. Names players can
  already see do not change. On the DM's screen, a hidden one keeps its name until someone in sight has it.
- **Limits:** 50 combatants, 20 per add, and names of up to 32 characters, cleaned and bounded like a
  display name (session-layer R-1.3j).
- Each combatant shows: display name, initiative value, and status markers. No portraits or
  thumbnails.
- The DM can remove a combatant mid-encounter.
- **Someone who leaves the session stays in the encounter,** marked away on the DM's screen. The DM can
  act for them.

**Acceptance criteria**
- **A-3.12** A participant who owns two combatants rolls initiative for each and both land in the
  order as separate entries. A participant cannot roll for, or end the turn of, a combatant they do
  not own.
- **A-3.12a** The DM hands a combatant to a participant, and that participant can then roll for it and
  end its turn; taking it back removes both.
- **A-3.12b** Create an encounter with players at the table: each has an entry and the DM has none. A
  player who joins during setup gets one. A player the DM removed during setup, who then rejoins, does
  not, if they are let back in as the same participant. Let in as a new player, they get one.
- **A-3.12c** With a hidden "Goblin" present, the DM adds a visible "Goblin". Players see "Goblin", with
  no number. The hidden one is then revealed, and players see it as "Goblin 2".

### R-3.3 Rolling initiative

- A participant rolls initiative for each combatant they own — `d20` plus their typed modifier — and
  it lands in the roster. The modifier field keeps its value until the player leaves the session. If they
  rejoin, it starts at +0 again.
- **Each combatant rolls once per encounter.** The DM can clear a number to allow another roll.
- The DM can roll at once for every DM-controlled combatant without a number ("Roll monsters"), or for
  everyone without one ("Roll everyone left"). A player's own character uses the last bonus the host
  accepted from them this session, or +0. A monster always uses the bonus the DM typed, even when handed
  to a player. Once the encounter has started, each button shows only while someone it covers has no
  number, and what it rolls follows the same rules as any number given then (R-3.4, R-3.5).
- **A player's initiative roll also appears in Chat** as an ordinary public roll card labelled
  "Initiative", and in saved logs as an ordinary roll. The label never carries a combatant's name,
  because an export names nobody (product-overview D-20).
- **Rolls the DM makes appear only in the tracker**, for monsters and for players. Players see a visible
  monster's number, never its bonus or its die.
- The host accepts a player's roll only for a combatant they own that has no number, and only if it is
  one d20 plus a bonus in range.
- The DM can set or edit any initiative value directly, including a participant's. Tables do this
  constantly, and refusing it would make the tool an obstacle.
- An edited value is visibly marked as DM-set rather than rolled, so the table can see why a number is
  not what the dice said. Setting the number a combatant already has changes nothing, so a rolled one
  stays rolled.

**Acceptance criteria**
- **A-3.7** A player rolls initiative and their position updates on every client without the DM
  editing anything.
- **A-3.9** A DM-edited initiative value is visibly marked as DM-set rather than rolled.
- **A-3.9a** A rolled value is **not** marked DM-set. A-3.9 alone tests one direction, so a build that
  marks every value DM-set satisfies it; both directions fail separately, and this needs a rolled
  value present in the same encounter as an edited one.
- **A-3.7a** A player's initiative roll appears in Chat labelled "Initiative", and nothing on the card
  or in an export names the combatant. The DM uses **Roll everyone left**: no roll card appears.
- **A-3.7b** A combatant that has a number cannot be rolled for again until the DM clears it.

### R-3.4 Order and ties

- Combatants order by initiative, highest first. Those without a number go last, in the order they were
  added.
- **Starting the encounter fixes the order as a list, and from then on the list is the order.**
  Deferring moves people in it without changing their number (R-3.8).
- During the encounter, a combatant who is added, or whose number changes, moves at once to just before
  the first one with a lower number.
- Combatants players can see are placed by comparing with each other only. A hidden number never decides
  where they go.
- Ties hold their tied value and order by which roll the host received first (product-overview D-3).
  Deterministic on every client, no coin flips, no divergence.
- The DM can reorder tied combatants manually. Most tables resolve ties by GM fiat, so that is the
  affordance rather than an automatic rule nobody would agree with.

**Acceptance criteria**
- **A-3.1** When the encounter starts, combatants order by initiative descending; tied values order by
  host receipt order, identically on two clients fed the same events in different local timing. After
  the start, someone who deferred and came back in keeps their new place, even below a lower number.
- **A-3.1a** During the encounter, the DM changes a number: that combatant moves to just before the
  first one with a lower number, and nobody else changes place.

### R-3.5 Turns and rounds

- A current combatant is highlighted on every client. While a hidden one acts, players' screens stay on
  the last turn they could see (R-3.9).
- **Next turn starts the turn of the first combatant in the order who has not gone this round,**
  skipping defeated and deferring ones. When everyone has gone, the round goes up by one and the list
  starts again.
- **The host tracks who has gone this round separately from the order.** Correcting a number never costs
  anyone a turn or gives them two, and correcting the current combatant's number does not end their
  turn. Someone added above the current turn counts as having gone, and first acts next round.
- The round number is visible.
- A player may end the turn of a combatant they own. DM-controlled combatants' turns are ended by the
  DM, who can end any turn. This keeps players moving without letting anyone advance past someone
  else. A request to end a turn names that turn, so a repeated or late one does nothing, unless
  the DM has pressed Back to that same turn since. "Take my turn next" names the turn the player was shown,
  so a late one from an earlier deferral does nothing. After a Back, one may be dropped or an old one may
  count.
- **Removing the current combatant, or marking it defeated, starts the next turn.**
- **Someone brought back from defeated acts at their place in the order.** If a turn after that place has
  already started this round, they wait for it next round. Someone who had already acted does not act again.
  Someone deferring still goes at the end of the round, but has to ask again to go next if that moment
  passed while they were defeated.
- **If nobody can act, there is no current turn,** and the DM is told so. Once someone is brought back, Next
  goes on.
- **The DM can jump to any combatant,** which starts their turn now. The round and the order stay as
  they are. Everyone above them then counts as having gone this round, and everyone below as not.
  Someone deferring who is jumped to goes in right after the interrupted turn, or, while a hidden
  combatant acts, right after the one players are shown.
- **Back returns to the turn that was really taken before.**
  - It restores that turn's order, round, deferrals, and who had gone. Anyone added since is still to
    go.
  - It keeps later edits to numbers, names, hidden, defeated, and who is in the encounter. Anyone added,
    or whose number changed, since then is placed by number.
  - It can give a turn, but never takes one away. Someone who counted as gone only because they were
    added above the current turn, and has since been corrected to below it, is still to go.
  - It undoes the click that ended the turn. If that marked the combatant defeated or removed it, that
    is undone too.
  - It passes over turns whose combatant has since been defeated or removed in some other way, and turns
    it cannot restore because the encounter is full or that player has been added again.
  - It passes over a deferral that handed the turn straight back (R-3.8), which is not a turn of its own.
  - It reaches at least 50 turns. It is not saved, so after a resume it is off until a turn passes.

**Acceptance criteria**
- **A-3.2** Next turn starts the turn of the first combatant who has not gone this round and can act.
  Once everyone who can act has gone, it increments the round and returns to the first.
- **A-3.2a** Mara (21) is acting, with Goblin (15) and Eli (14) still to go. The DM corrects Mara to 10.
  Mara's turn goes on, Goblin is next, and Mara does not go again this round.
- **A-3.2b** Someone added during a round, whose first number puts them above the current turn, does not
  act this round, and does act in the next.
- **A-3.8** Advancing the turn moves the highlight on every client that supports encounters (R-3.7),
  unless the new turn is a hidden combatant's (R-3.9).
- **A-3.10** A player can end their own turn; a player cannot end a DM-controlled combatant's turn.
- **A-3.10a** A player's request to end a turn arrives twice, with no Back in between: one turn ends,
  not two.
- **A-3.13** The DM presses Next and then Back: the turn, round, order, deferrals and who has gone are
  as they were before Next. If the DM changed a number in between, it keeps its new value, and that
  combatant is placed by it.
- **A-3.13a** The DM marks the acting combatant defeated by mistake, and the next turn starts. Back
  returns to their turn, and they are no longer defeated. The same holds for removing them.
- **A-3.13b** Back never makes anyone who was still to go at the restored turn count as having gone.
- **A-3.13c** Mara (21) was defeated in round 1. In round 2, during Goblin's turn (15), the DM undoes it:
  Eli (14) is next, and Mara acts first in round 3.
- **A-3.13d** The DM marks a combatant that is not acting defeated, and undoes it before the next turn
  starts: the turn, the order and who is still to go are as before.
- **A-3.14** Jump to a combatant in the middle of the order: those below act after them this round,
  those above do not, and the round number stays.
- **A-3.14a** With every combatant defeated, there is no current turn and the DM is told so. The round
  does not keep going up.

### R-3.6 Hidden and defeated

- **Hidden combatants** appear on the DM's tracker and not on players'. This is what makes the
  tracker usable for an ambush or an unrevealed enemy.
  - This is not a boolean; it is product-overview D-13's four-level access model. A hidden combatant
    is one on which players are at **None**; revealing it raises them to **Observer**. **Limited** is
    meant to be available too: the party knows *something* is in the initiative order without knowing
    what. **Limited is not built yet.** Today a combatant is hidden or fully shown.
  - None means absent from the payload (product-overview D-13). An unrevealed combatant must not be
    inferable from the roster's length, the round order, a gap in the turn sequence, or any other
    channel a client's received stream carries. **A pause is the one permitted clue** (R-3.9).
  - **Only DM-controlled combatants can be hidden,** and handing one to a player reveals it. So there is
    one view for all players, and only the marks for their own combatants differ.
  - **Revealing** puts the combatant at its real place at once. If it is acting, its turn is shown.
    Revealing never changes whether it has gone.
  - **Hiding** a visible combatant removes it from players' screens. If its turn is being shown, that
    waits until the view moves on, and the DM's row says so.
- **Defeated** is a marker the DM sets, and can undo. A defeated combatant stays visible, marked, and is
  skipped when advancing turns. The DM can still jump to it.
- Neither marker means anything mechanically. The plugin records what the DM decided
  (product-overview D-4).

**A-3.4 and A-3.11a are the pair that matters, and they are deliberately separate.** A-3.4 tests the
wire; A-3.11a tests what a client's received stream can be used to infer. A hidden combatant filtered
client-side passes any UI inspection and leaks to anyone reading the traffic — and the whole point of
the feature is that the players do not know the thing is there.

**Acceptance criteria**
- **A-3.3** A defeated combatant is skipped when advancing.
- **A-3.4** A combatant on which players are at None is absent from the payload sent to their
  clients — not merely hidden in their UI. Verified against what crosses the wire (product-overview
  D-13).
- **A-3.4b** (Not built yet.) A combatant at Limited appears in the players' order without its name or
  details; raising it to Observer reveals it.
- **A-3.11a** Nothing a client at None receives lets it infer the hidden combatant exists — not a
  count, not a gap in an ordering, not a timing, and not any other channel. **The one permitted clue is
  a pause:** on the last turn players could see, or before the first one. An update sent because of a
  hidden change is not a pause, and fails. The cases R-3.9 lists as accepted do not fail this. Assessed
  over what the client receives, not what it displays. The list above is illustrative, not exhaustive,
  and this criterion is written over the whole received stream so a further channel is covered without
  amending it.
- **A-3.11b** With a hidden combatant present, nothing on a player's screen reveals its existence.
  This is the rendering half, with the same permitted pause; A-3.11a is the one that can catch
  client-side filtering.
- **A-3.11c** The DM hands a hidden combatant to a player: it is revealed to everyone. A combatant a
  player owns cannot be hidden.

### R-3.7 Reconnect and late arrival

- A participant joining or reconnecting mid-encounter receives the current roster, initiative values,
  turn and round — not an empty tracker (session-layer R-1.4, product-overview D-3). While a hidden
  combatant acts, the turn and round are the ones the other players are shown (R-3.9).
- **No encounter is something the host states,** so a client never keeps showing one that has ended.
- What a player pressed once their client knows the connection is down is sent when it is back, as chat
  is. What they pressed just before, on a line that was already dead, is lost and never sent again. When
  the client notices the break it stops saying "Ending your turn…" and the like, so the player can see
  that they must press again.
- **A player whose plugin is too old for encounters is still added.** They see no tracker, and the DM's
  row says their plugin needs updating. The DM rolls and ends turns for them.
- A player whose DM's plugin is too old for encounters is told that it needs updating.
- Hidden combatants are not sent to player clients on reconnect either. The obvious way to leak this
  is to send everything and filter in the UI; that is not permitted.

**Acceptance criteria**
- **A-3.5** A client joining mid-encounter reconstructs roster, initiative, current turn and round,
  with hidden combatants still absent.
- **A-3.5a** A client that reconnects while a hidden combatant acts shows the same turn, round and
  rows as the players who stayed connected, apart from which rows are marked as its own.
- **A-3.5b** A player with an older plugin joins during setup: they have an entry, the DM's row says
  their plugin needs updating, and the DM can roll and end turns for them.

### R-3.8 Deferring

- **A player can defer only on their own turn.** The DM can defer any combatant on its turn, monsters
  included.
- Someone who defers leaves the order and is marked as deferring. The next turn starts.
- **"Take my turn next" puts them in as soon as the current turn ends.** If several ask, they go in the
  order the host received it. The DM can do this for anyone deferring who is not defeated. A player is not
  offered it for someone they are already shown as next.
- **Someone who never comes back in goes at the end of the round,** in the order they deferred. The
  round does not go up until they have gone.
- **They keep the new place in later rounds,** and keep their number.
- **Defer is always offered on your turn,** even when nobody else is left this round. Their turn then
  simply starts again, and Back does not count that as an earlier turn. Greying it out would say who is,
  or is not, still to act.

**Acceptance criteria**
- **A-3.15** Mara (21), Goblin (15) and Eli (14) are in order. Mara defers, then asks to take their
  turn next during Goblin's turn. Mara acts right after Goblin, then Eli, and only then does the round
  go up. The next round runs Goblin, Mara, Eli, and Mara's number is still 21.
- **A-3.15a** Two combatants defer and never come back in: both act at the end of the round, in the
  order they deferred, before the round goes up.
- **A-3.15b** A player cannot defer outside their own turn, or defer a combatant they do not own. A
  repeated request to defer does nothing.
- **A-3.15c** The last combatant to act this round is still offered Defer. Using it starts their turn
  again, in the same round.

### R-3.9 What players see while a hidden combatant acts

**Players' screens stay on the last turn they could see. A pause is the only clue they may get.**

- **The shown turn** is the most recent turn whose combatant was visible when it began. The round
  players see is that turn's round, and "next" is the next combatant they can see, even if a hidden
  one acts in between.
- **If a hidden combatant opens the encounter,** players see round 1 with nobody acting, because there
  is no earlier turn to stay on.
- **The shown turn is frozen while a hidden combatant acts, and when nobody can act.** If the combatant
  being shown defers, or is defeated, removed or hidden, players see that only when their view moves on.
  Without the hidden combatant the view would have moved on at once, so showing it would be a clue.
- **Other visible changes still appear at once.** Someone added, brought back from defeated, or whose number
  changes, is treated as if the shown turn were still going on.
- **Nothing is sent when a hidden change leaves the players' view the same.** An identical update is
  itself a clue. The same view is sent again only to a player who is admitted or reconnects, and to
  everyone when the host's own connection comes back.
- **Combatant and turn ids are random.** Totals, such as how many are in the encounter, are on the DM's
  screen only.
- **After a player ends their turn or defers,** the card says "Ending your turn…" or "Deferring…" and
  the button stays usable until the view moves on. It looks the same whether a hidden combatant is
  acting or the connection is slow.
- **These cases are accepted,** beyond the pause:
  - If everyone players can see is out of the encounter, hidden combatants may use up whole rounds, and
    the round number players see can then skip.
  - When the DM jumps to a hidden combatant, those passed over lose their turn as with any jump, even if
    players were shown them as next.
  - Once a hidden combatant has opened the next round, anyone in sight who is added, renumbered, or
    brought back from defeated acts in the new round. They may wait longer than they would have.
  - When the DM jumps away from a hidden combatant that has opened the next round, players see the
    target act in that new round, where the jump would otherwise have stayed in the old one.
  - When Back returns to an earlier hidden turn in the same pause, a "take my turn next" pressed since
    is dropped, and who is next can change while the shown turn stays.
  - After Back, combatants tied on a number that was changed since can stand in another order than
    players saw before. This can also happen with nothing hidden.
  - If the shown player's combatant is removed and added again during a pause, it can act straight after
    the pause, although players were shown someone else as next.
  - If the shown combatant is defeated during a pause, players can still see it as next until their view
    moves on, because its defeat is held back.
  - If a hidden combatant opens the encounter, one revealed above it before any turn is shown can be
    shown as next, and then wait for the next round.

The rest of the rules are in [the design](2026-12-24-initiative-design.md), under "Hidden enemies".

**Acceptance criteria**
- **A-3.16** Run the same round with and without a hidden combatant, including a defeat while it acts.
  Players receive the same sequence of views, ignoring random ids, when each arrives, and an opening
  view with nobody acting.
- **A-3.16a** While a hidden combatant acts, the DM marks the shown combatant defeated: no player's
  view changes until the next turn they can see. The DM then changes another visible combatant's
  number during such a pause: players see that at once.
- **A-3.16b** The DM adds, renumbers, defeats or removes a hidden combatant that is not acting:
  nothing is sent to players. Assessed on what the client receives.
- **A-3.16c** The DM reveals a hidden combatant during its turn: players see it at its real place,
  acting.
- **A-3.16d** A player ends their turn and a hidden combatant is next: the card says "Ending your
  turn…", as it does on a slow connection, and nothing says that anyone else is acting.

### R-3.10 Turn alerts

- **A player is told in their own FFXIV chat log** when they are next ("You're next, after Mara.") and
  when their turn starts ("It's your turn."). Each of these two lines plays the sound `<se.3>` plays.
- "A fight is starting. Roll initiative." is a third line, with no sound.
- A player with several combatants is told which one is meant: "Wolf is next, after Mara." and "It's
  Wolf's turn."
- When nobody is shown as acting yet, the first line is just "You're next."
- **Alerts are worked out from the view the player already has,** so they cannot say more than the panel
  does.
- **Each is given at most once while a turn is shown,** including after a reconnect, and the roll line
  once per encounter. After Back, a player is told again only if where they stand has changed: from
  acting back to next, for example. If a defeat, a jump or a deferral makes someone next mid-turn, they
  are told then. Someone who is both acting and next hears only that it is their turn.
- The DM gets no alerts, and a defeated combatant raises none.
- **One setting, on by default,** turns them off: "Tell me in game chat when a fight starts, when I'm
  next, and when it's my turn".
- **Nothing is sent to the game or to anyone** (product-overview D-1). The lines print with a chat
  type the player can filter (rolls R-2.13). Names go in as plain text, never as game formatting or
  macro codes. If the sound fails, the line still prints.

**Acceptance criteria**
- **A-3.17** On a fresh install, a player gets one line with a sound when they become next, and one when
  their turn starts. With the setting off, they get neither.
- **A-3.17a** A player reconnects during a turn they were already told about: no line repeats.
- **A-3.17b** A hidden combatant acts just before the player: no alert comes until the view moves on,
  and none mentions the hidden combatant.
- **A-3.17c** The DM's client prints no alert, whoever is acting.
- **A-3.17d** A combatant whose name looks like a macro code, such as `se.1`, appears in the line as
  typed, and plays no sound of its own.

### R-3.11 Saving and resuming

- **The encounter is part of the campaign and saves itself** (session-layer R-1.6a), within a few
  seconds of a change and once more on a clean end.
- **Ending the session does not end the encounter.** Hosting that campaign again brings it back as it
  stood, with its hidden, defeated and deferring combatants. Players are matched to their combatants by
  participant id as they return.
- Earlier turns are not saved, so Back starts empty (R-3.5).
- **The DM is asked to check whose turn it is** when a started encounter comes back, because the last couple
  of seconds before a crash may be missing. The line goes at the first change.
- **An encounter that cannot be read, or that a newer version saved, is set aside.** The campaign opens
  without it, and one line in the plugin's log says so. Its data stays in the campaign's file until the
  DM starts a new encounter.

**Acceptance criteria**
- **A-3.18** Kill the DM's client mid-encounter, a few seconds after a change, and host the campaign
  again: the order, round, current turn, numbers, and who is hidden, defeated or deferring are all
  there.
- **A-3.18a** A player who returns to that session owns the same combatants and can end their turn.
- **A-3.18b** Damage only the saved encounter: the campaign still opens, with its roster, and no
  encounter is running. The damaged data is still in the file until the DM starts a new encounter.

### R-3.12 The Initiative tab

- The tracker is a tab in the panel, below Session on the rail (core-skeleton R-0.3).
- **The card at the top says whose turn it is, or what is awaited, and holds the main buttons. It never
  scrolls away;** only the list scrolls.
- **A player's own rows carry a small "you" tag** among the row's notes, where "set by DM" goes. Notes
  stand beside the name, or under it when they would squeeze it. The tag is never in parentheses, which
  mean only the person behind the speaker (product-overview Session panel item 12).
- **With no encounter,** the DM is offered one to create and a player is told there is none. With no
  session, everyone sees the same empty state as Chat.
- **A double click counts once.** The buttons that move the encounter on ignore a press within half a second
  of the change that put them there.
- **The list scrolls to whoever's turn begins,** but not while the mouse is over it or a menu is open.
- **Reveal on a row takes two presses.** The first asks, for 3 seconds, because players cannot unsee it.
- While the encounter is running, each row has a button that marks it defeated, or undoes that. Right-clicking
  a row opens its ⋯ menu.
- Handing a hidden combatant to a player says that it reveals it.
- Enter in the form for adding a monster adds it.
- Removing a combatant once the encounter has started asks first, as ending it does.
- While the session is reconnecting or closing, one line above the card says so.
- Layout and wording are in [the design](2026-12-24-initiative-design.md), under "The Initiative tab".

**Acceptance criteria**
- **A-3.19** At the panel's smallest size, with more combatants than fit, the card and all its buttons
  stay in view while the list scrolls. Setting up and running are checked separately.

## Out of scope

- Any system's initiative formula (product-overview D-4). No Perception, no Dexterity, no ability
  scores. A number the human types is fine; a number the plugin derives is not. Bonuses may later come
  from character sheets, which that area's design has to settle.
- Conditions, statuses and HP belong to the HP-and-status area.
- Maps, tokens, positioning, distance and movement (product-overview D-4: FFXIV is the map).
- Automatic turn timers are not built. This is a scope choice, not a technical limitation: a tracker
  that nags is a tracker people close. It remains open to reconsideration. Turn alerts are built, and a
  player can switch them off (R-3.10).
- An encounter history. The tracker knows the present only.
- Reading game chat, in any form (product-overview non-goals; rolls A-2.7).

## Open questions

None.

## Retired IDs

- A-3.11 (with a hidden combatant in the encounter, nothing on a player's screen reveals its
  existence): superseded by A-3.11a and A-3.11b. It enumerated three inference channels and omitted
  timing, and it was scoped to a player's screen (UI inspection), which passes exactly the
  client-side filtering that leaks to anyone reading the traffic.
