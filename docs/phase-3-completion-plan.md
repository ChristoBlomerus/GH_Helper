# Phase 3, completion plan, part 1: what the advisor still has to see and value

> **Written 2026-11-28** at your request: "finish all the design work that's not covered yet". **Built so far:** §3m (see its "As built"), §3j Parts B and C (see "Part B, as built" and "Part C, as built" in [phase-3-plan.md](phase-3-plan.md)), §3i Step 3 ("Step 3 and D1, as built" and "Item 15, as built" there), §3y (see its "As built", 2026-12-03), §3n (see its "As built", 2026-12-08), §3t (see its "As built", 2026-12-09), §3o, §3q, §3p, §3r and §3s (see their "As built", 2026-12-17). The rest is designed only. All that was built before §3o is in `GhCoach-Setup-0.3.0.exe`, put on the gaming PC's share on 2026-12-17 and not yet installed or played; the "As built" notes before §3o that say "not in an installer" were written before that. §3o, §3q, §3p, §3r and §3s are in no installer.
> It continues the numbering of [phase-3-plan.md](phase-3-plan.md) (§3a to §3l). This part has §3m to §3t, and §3y (the party's own moves onto traps, designed 2026-12-03 and put last, though it is built fourth); [part 2](phase-3-party-plan.md) has §3u to §3x (the round playout, the party plan, honest co-op and the phase's exit gate).
> Game facts come from the decompile in `decompiled/`, cited by file and line. **It is the game's code: never commit, quote at length or share it.** Card and item facts come from the export (`tools/rules-oracle/export`), and play facts from the 12 journals in `captures/raw`.
> The rules of [phase-3-plan.md §4](phase-3-plan.md) hold for every step here: honest mode, the latency budget, tests first. Each step is measured as §3i was: every test green, no errors on the 140 recorded turns, 156 selections and 60 Ask moments, the p95 gates named in the step, the top turns that change with the six largest printed, agreement by class, and the printed cases read as right before it ships.

## 0. Where everything stands, and the order to build it

### What is covered where

| Still open in Phase 3 | Where |
|---|---|
| Look-ahead for commands (built 2026-11-28) | §3j Part B ([phase-3-plan.md](phase-3-plan.md); designed 2026-11-26) |
| Pushes and pulls, traps and hazards (built 2026-11-28) | §3j Part C ([phase-3-plan.md](phase-3-plan.md); designed 2026-11-26; its plugin item C4 moved to §3m here) |
| What a lost card costs, retaliate that exhausts (built 2026-12-03) | §3i Step 3 items 16 and 17 and §3j D1 |
| Lasting Wound and Poison (item 15, built 2026-12-08) | §3i Step 3 item 15 ([phase-3-plan.md](phase-3-plan.md)) |
| The party's own moves onto traps and hazardous terrain (built 2026-12-03; the trap-card fix had left them unpriced) | **§3y** |
| The empty room: progress, doors, the whole party at the goal | **§3s** (replaces §3i Step 4) |
| The monsters' cards and standee numbers, your items, co-op, trap effects in the journal | **§3m**, one plugin change |
| "Monsters in order" (§3k's three left-out limits) | **§3n** |
| Elements: infusing and consuming as choices | **§3o** |
| Items | **§3p** |
| Summons placed, the other songs, Bless, an ally's action, direct damage and the rest of the "not priced" list | **§3q** |
| Rests: short and long, at card choice | **§3r** |
| The second half chosen after the first half's kill or miss; the first half's shield | **§3t** |
| Playing a round forward, figure by figure | **§3u** (part 2) |
| Party mode: your characters' cards chosen together | **§3v** (part 2) |
| Honest co-op mode | **§3w** (part 2) |
| The exit gate: self-play against a greedy baseline | **§3x** (part 2) |

### The order to build

| # | Step | Size | Needs |
|---|---|---|---|
| 1 | §3m, the plugin change | small | nothing; checked in the game at your next test |
| 2 | §3j Part B, look-ahead for commands | medium | nothing |
| 3 | §3j Part C, pushes and pulls | large | §3m P6 for trap effects (without it, the scenario level's trap damage) |
| 4 | §3i Step 3 with D1 (items 16 and 17 and D1 built 2026-12-03, item 15 on 2026-12-08) | medium | nothing; gives `v` and `R`, which 7 to 11 use |
| 4a | §3y, the party's own moves onto traps (built 2026-12-03) | medium | Step 3 (the price of a lost card) and D1 |
| 5 | §3n, monsters in order (built 2026-12-08) | medium | §3m P2 (without it, only classes that have acted) |
| 6 | §3t, the turn's loose ends (built 2026-12-09) | small | nothing |
| 7 | §3o, elements (built 2026-12-17) | medium | §3n for the order elements are used in |
| 8 | §3q, the effects still not valued (built 2026-12-17) | large | Step 3 (summons' lost cards), Part C (moving enemies) |
| 9 | §3p, items (built 2026-12-17) | medium | §3m P3, Step 3, §3o (Major Mana Potion) |
| 10 | §3r, rests (built 2026-12-17) | medium | Step 3, §3p (refreshed items) |
| 11 | §3s, the empty room (built 2026-12-17) | medium | Step 3 (`v`, `R`) |
| 12 | §3u, the round playout (built 2026-12-17) | large | §3n |
| 13 | §3v, the party plan (built 2026-12-17) | large | §3u |
| 14 | §3w, honest co-op (built 2026-12-17) | small | §3m P5; a co-op session to check it |
| 15 | §3x, self-play and the exit gate (built 2026-12-18; the gate is met) | large | §3u, and every step it plays |

Why this order:
- **The plugin change comes first.** It is the one step that needs a new installer before it can be seen working, and its engine readers (P7) give steps 5, 9, 10 and 14 the fields they read. You'll play only once Phase 3 is built, so until then those steps are tested on lines with the fields written in, and §3n is measured on the 12 journals with each class's card taken from later in its round (N5). Their checks in the game come with your next test.
- Part B, then Part C, were next already. Both change the turn search, so the later steps are measured on top of them.
- **Step 3 comes before what it prices.** Items, rests, summons and the empty room all use its value of a turn and the rounds the scenario still needs.
- **Own moves onto traps follow Step 3 and D1.** A walk that would exhaust a character costs a card, which Step 3 prices and D1 weighs, and without that price a lethal trap would cost nothing. It comes before the steps after it so that they are measured on top of it.
- **Monsters in order improves every turn's forecast once the drawn cards are known,** and elements need its order.
- **Values come before the party plan,** which adds them up; the playout comes before the party plan and self-play.
- Co-op comes late because checking it needs a friend.

**For your test:** every step is measured and kept in code as it is built. An installer is built only when you ask. The plugin change is the one step whose effect needs the new installer in the game before it can be seen.

### Decisions (agreed 2026-11-28)

On 2026-11-28 you answered: "go with your recommendations, start building from §3m". All six recommendations below are agreed, and so is the order above.

1. **Party plan timing (§3v).** F10 at card choice gives each character's advice in up to 3 s, as now. The party plan follows as a second answer within 10 s and replaces it on the tile. *Recommended.* Other ways: only the party plan (nothing for up to 10 s), or the party plan on its own key.
2. **Doors (§3s).** The advice brings the whole party to the door before it advises opening it, and says to open it with the character who acts first, so the others can act before the new monsters. *Recommended.*
3. **Goal hexes with monsters around (§3s).** Moving toward a revealed goal hex counts even while monsters are on the board; the damage still to take already weighs the danger of the way. *Recommended.* Moving toward a door still counts only in an empty room.
4. **Self-play (§3x)** plays rooms: doors stay shut, a room is won when its monsters are dead, and lost when every character is exhausted or 15 rounds pass; 20 seeds per room. *Recommended.*
5. **Plugin version (§3m P8).** Bump to 0.3.0 with the plugin change, so the journal's `start` line says which journals can hold the new fields. *Recommended.* Installing doesn't need it: the setup file replaces a same-version plugin whose files differ (`ModInstaller.cs:151-154`, `installer.nsh:10`).
6. **"Monsters in order" (§3n)** was proposed on 2026-11-27 and not agreed. It is designed here and in the order at step 5.

---

### 3m. One plugin change (designed and built 2026-11-28; not yet checked in the game)

**Why.** Five designs need facts the journal doesn't carry yet:
- the monsters' drawn cards and standee numbers (§3n)
- each character's items (§3p)
- whether a character has short rested this round (§3r)
- what each trap does (§3j C4)
- in co-op, which characters are yours (§3w)

Each is public at the table. A plugin change needs a new installer, so they all go in one change.

**Game facts.**
- *Drawn monster cards.* A class's card for the round is `CMonsterClass.RoundAbilityCard` (`CMonsterClass.cs:92-111`); an elite class returns its normal variant's card.
  - The game counts it as this round's card only from `MonsterClassesSelectAbilityCards` on (`CEnemyActor.cs:204-215`). That check is a `>=` on the phase enum, which also takes in `StartRoundEffects`, the start of the next round, so the plugin must list its phases itself.
  - The drawn cards are face up for every player.
- *Standee numbers.* `CEnemyActor.StandeeID` (`CEnemyActor.cs:17`). `CActor.ID` returns it for monsters and hero summons (`CActor.cs:662-676`), and it is the turn order's last tie-break (`GameState.cs:161-171`).
- *Items.* `CActor.Inventory` (`CActor.cs:390`) holds the head, body and legs items, one-hand items, a two-hand item, small items and quest items (`CInventory.cs:11-23`).
  - Each `CItem` has its card id and a `SlotState`: Equipped, Useable, Selected, Locked, Consumed, Spent or Active (`CItem.cs:18-28`).
  - Items are face up.
- *Short rest done.* `CCharacterClass.HasShortRested` (`CCharacterClass.cs:179-189`), cleared each round (`GameState.cs:1743`).
- *Yours in co-op.*
  - `CActor.IsUnderMyControl` (`CActor.cs:751`) marks your characters.
  - The game lets a character choose cards only when it is offline or the character is yours (`CPlayerActorExtensions.cs:9, 16-24`, using `FFSNetwork.IsOnline`).
  - Today `ShowAllPlayersCards = false` hides every character's cards, yours too (`Plugin.cs:52-53, 81-85`).
- *Allies' initiative.* Once every character has chosen, each one's initiative is shown to all.
- *Traps.* As §3j C4.

**Decisions.**
1. **One change, every new field optional.** Older journals read as before.
2. **When a drawn card is written.** Only on live lines whose phase comes after the monsters draw in the same round: `CheckForInitiativeAdjustments`, `CheckForForgoActionActiveBonuses`, `StartTurn`, `ActionSelection`, `Action`, `EndTurnLoot`, `EndTurn` and `EndRound`. Never at `StartRoundEffects`, `SelectAbilityCardsOrLongRest`, `MonsterClassesSelectAbilityCards` or `PlayerExhausted`, where the card is last round's, not drawn yet, or uncertain.
3. **Whose cards are written.**
   - Online, a character's hand, round cards and modifier deck are written only when it is yours. The others get counts and, from decision 2's phases on, their `initiative`.
   - Offline, everyone's cards are written.
   - `ShowAllPlayersCards = false` still hides every character's cards, as a privacy switch.
4. **Items and standee numbers are written for everyone,** since they are on the table.

**What the live line gains** (`docs/journal-format.md` §4):

| Where | Field | Example |
|---|---|---|
| a monster | `standee`, and `card` in decision 2's phases | `"standee":3,"card":587` |
| a hero summon | `standee` | `"standee":1` |
| a player | `items`, slot order | `"items":[[42,"Useable"],[100,"Spent"]]` |
| a player | `shortRested` | `"shortRested":false` |
| a player whose cards are hidden | `initiative`, in decision 2's phases | `"initiative":27` |
| the map line's traps | as §3j C4 | |

**Build plan.**
- **P1.** `LiveSnapshot` writes `standee` for monsters and hero summons, and leaves it out when the member can't be read.
  - Tests (`GhCoach.Contracts` tests, fake actors): it is written; it is left out for an actor without it.
- **P2.** `card` on monsters, from `Class.RoundAbilityCard.ID`, only in decision 2's phases. The plugin passes the phase; the list lives in `LiveSnapshot`.
  - Tests: present at `StartTurn`; absent at `SelectAbilityCardsOrLongRest`, `StartRoundEffects` and `MonsterClassesSelectAbilityCards`; an elite's card is its normal class's; a class with no card has none.
- **P3.** `items` for every player, also when cards are hidden: each filled slot's item id and `SlotState` name.
  - Tests: slot order; state names; empty slots left out.
- **P4.** `shortRested` from `CharacterClass.HasShortRested`.
- **P5.** Whose cards (decision 3). The plugin builds `showCardsOf` from `FFSNetwork.IsOnline` and `IsUnderMyControl`, looked up with `AccessTools`. It fails closed: online with the flag unreadable gives counts only.
  - Tests: online and not yours gives counts and `initiative`; online and yours gives cards; offline gives cards; the switch off gives counts for everyone.
- **P6.** §3j C4, moved here unchanged.
- **P7.** Engine readers:
  - `BoardFigure.Standee` and `BoardFigure.Card`, null when absent
  - `LivePlayer.Items` (id and state), `LivePlayer.ShortRested` and `LivePlayer.Initiative`
  - C4's trap entries in `BoardMap`
  - Tests: a line with each field and without it.
- **P8.** `docs/journal-format.md` §4, §4a and §6 updated; the version bumped to 0.3.0 (decision 5).

**Measured before it ships.**
- Every test green; the bundle allowlist check passes.
- In the first scenario played with it (your next test), checked against what the game showed:
  - every class has a drawn card during turns, and none at card choice
  - the standee numbers match the game's
  - the items match each character's sheet
  - `shortRested` is true after a short rest
  - the traps are listed
- No frame hitches.

**What it leaves out.** The monsters' cards at card choice (they aren't drawn yet); allies' cards in co-op (they are private).

**As built (2026-11-28; not in an installer, not yet checked in the game; no code-reviewer run).** P1 to P8 are built, with the tests first. For the live line, the card privacy and the engine's readers, the tests were seen failing before the code. For the plugin's trap entries (P6), the tests and the code went in back to back; afterwards, removing the trap output made 5 of them fail, so they do test it.
- *The plugin's shared code* (`GhCoach.Contracts`): `LiveSnapshot` writes the new fields, `MapSnapshot` writes the traps, and `CardPrivacy` (new) decides whose cards are written.
- *The plugin* looks the game's co-op flag up at the first phase, not when it loads: the game's assembly may not be there yet, and a failed look-up would hide every card, even solo. If the check ever fails, only counts are written, and the log says so.
- *The engine* reads them as `BoardFigure.Standee` and `Card`, `LivePlayer.Items`, `ShortRested` and `Initiative`, and `BoardMap.Traps`. Nothing uses them yet.
- [journal-format.md](journal-format.md) §4, §4a and §6 say what is written and when. The version is 0.3.0.

*Changes from the design:*

1. *Trap damage is worked out from the trap's fields, and the game's method isn't called.*
   - *The design* (§3j C4, which P6 takes over): "`MapSnapshot` adds an optional entry to each trap: its damage (`GetTrapDamage`), its conditions and its adjacent range."
   - *Built:* the map line gets a separate `traps` list, `[x, y, damage, [conditions], range]`, so its `props` list is unchanged. The damage follows the game's rule, read from the trap's fields. It is 0 for a trap that does no damage. It is the trap's own value when one was set or the trap has an owner, and the scenario level's `TrapDamage` otherwise.
   - *Why:* each call to `GetTrapDamage` writes two lines to the game's own log (`CObjectTrap.cs:195-201`). The map line is written at every phase, and the plugin only reads.
   - *The cost:* if our copy of the rule differs from the game's, the figure is wrong. Your next test checks it.
2. *In co-op, a character is yours only if it is yours now and was at the last card choice.*
   - *The design* (decision 3, P5): online, a character is yours when the game marks it as under your control (`IsUnderMyControl`).
   - *Why:* while one character controls another, the game marks the controlled one as yours for that moment (`GameState.cs:3440-3475`). Under the design's rule, an ally's hand would be written to your journal then. The second condition can only hide more.
   - *The cost:* if a character is handed to you mid-round, or the plugin starts mid-round, your own cards stay hidden until the next card choice.
   - The rule is in `CardPrivacy`, in the shared code, so it can be tested: the plugin itself has no tests.

*A hidden character's initiative* is worked out from the same fields as the game's `CPlayerActor.Initiative()` (99 on a long rest, else the initiative card's number plus any bonus), because the plugin calls no game method. Cards for an extra turn aren't covered.

*Checks.*
- The full .NET run with the real journals and export (Release): 2,741 passed and 5 skipped. The one failure was the card-choice timing check, which you accepted in a full Release run on 2026-11-28: p95 3,104 ms against 3,000.
- Alone, it passed three times (2,776, 2,629 and 2,775 ms), which is above §3l's 2,389. So it was timed against the code from before §3m, three alternating Release runs of each: median p95 2,348 ms with §3m and 2,374 ms without. The difference from §3l is the PC's load. The median card choice was about 15 ms slower with §3m (244 against 229 ms), which wasn't traced.
- Overlay unit tests 775 of 775. End-to-end 23 passed, 2 skipped. The bundle allowlist check passes on a staged 0.3.0 (`-StageOnly`; nothing packaged). The plugin builds in Release with no warnings.
- Line coverage of the changed files: `CardPrivacy` and `LiveSnapshot` 100%, `MapSnapshot` 98%. From the journal tests alone, `LiveState` 99%, `LiveBoard` 88% and `BoardMap` 82%.

*Still to check:* everything under "Measured before it ships" that needs the game, at your next test with an installer that holds 0.3.0. Co-op needs a friend (§3w).

---

### 3n. Monsters in order (designed 2026-11-28; built 2026-12-08; not yet checked in the game)

**Why.** §3k left three limits ([phase-3-plan.md](phase-3-plan.md), §3k, "When the first three are covered"):
- a monster that wasn't attacking a summon keeps its plan when the summon dies
- the order the monsters act in isn't used
- a summon whose expected damage is under its health passes nothing on, though a bad draw could kill it

All three come from forecasting each monster alone on one board. During a turn every class's card is known (§3m P2), so the monsters still to act can be played in the game's order, each on the board the ones before it leave.

Also fixed here: a sleeping monster is forecast as acting. `MonsterActionBuilder.cs:69` checks Stun only.

**Game facts.**
- **The turn order** (`GameState.ActorInitiativeComparer`, `GameState.cs:50-171`):
  - lower initiative first
  - a character before a monster on a tie (116-123)
  - a summon just before its owner (100-115)
  - among monsters at one initiative: a class marked to act just before another (126-133), then the group type (134-139), then the class id, which puts elites before normals (140-154), then the standee number (161-171; `CActor.cs:662-676`)
- **The order changes when a door opens.** It is rebuilt (`CObjectDoor.cs:401` calls `GameState.cs:1640-1712`, which adds only monsters whose class has a card). The next figure to act is the first in that order that hasn't acted (`GameState.cs:1770-1786`).
- **Sleep.**
  - A sleeping figure's abilities are skipped (for example `CAbilityAddModifierToMonsterDeck.cs:61`).
  - An enemy's ability on it wakes it (`CAbility.cs:2498-2500`). *(Wrong: see "As built", change 1.)*
  - Attackers' focus ignores sleeping figures (`CAbilityAttack.cs:337`).
- **Our MonsterSolver port** agrees with the game's monster turns (96.8% on two journals, roadmap Phase 2).

**Decisions.**
1. **Ordered only where the cards are known.** During a turn every class still to act has a known card (§3m P2; in older journals, only the classes that have acted, from `MonsterDeckTracker`). When every class still to act has one, those monsters are played in the game's order. Otherwise, and at every card choice (no card is drawn yet), the forecast is today's, with §3l's cases.
2. **One board, the likeliest outcome, as within your turn.**
   - Each monster moves to its likeliest end tile (ties: the lowest hex index, as `OpeningBoard`).
   - Its attacks' expected damage comes off the targets: a character never below 1, since it can lose a card instead.
   - A summon leaves the board when the chance it is dead is over ½. Otherwise it stays at its health less the expected damage, with its chance of being dead carried (`SummonWear`).
3. **The chance a summon is dead, and what comes after it.**
   - The damage odds of every attack on the summon so far are added up, attack after attack (`AttackOdds`' distributions), so `d`, the chance its health is reached, comes from the draws, not from the average.
   - A later monster whose plan attacks the summon on either board is solved on both. Its reply is `d ×` its plan without the summon `+ (1 − d) ×` its plan with it.
   - The board carried on to the next monsters is the likelier one (decision 2).
   - This replaces §3k's half-attack rule (`LaterAttacks`) wherever the order is used; card choice keeps the half-attack rule.
4. **Sleep.**
   - A sleeping monster doesn't act.
   - A play that targets it wakes it, so the reply on the board after that play includes it.
   - A sleeping figure on your side isn't a focus for monsters.
5. **Cost guard.**
   - The ordered forecast is sequential, so it can't share work between monsters the way today's does. It is memoized by `TurnAdvisor.ForecastKey`, as today's is.
   - If the turn p95 rises more than 20%, only monsters that can meet are ordered: one whose path, end tile or targets touch another's. The rest keep their own forecast.

**How it is priced.** Nothing new is priced. The forecast is still a `MonsterReply` with `Cards`, here one card per class, so `Before`, `After`, `Given`, song pricing and summon wear read it as they do now.

**Build plan.**
- **N1. `TurnOrder`** (new, `MonsterAi/TurnOrder.cs`) orders figures as the game does.
  - Tests, one per tie-break in the facts: a character before a monster at 30; the Bear before the Beast Tyrant; an elite Hound before a normal one at 26; standee 2 before standee 5.
  - Find the export key the game reads into `MonsterClassIDToActImmediatelyBefore`, list the monsters that have it, and test one if any does.
- **N2. Known cards.** `MonsterDeckTracker` takes the live line's `card` (§3m P7) as each class's drawn card.
  - Tests: with `card`, the class's card is known before any of its monsters has acted; without it, as today.
- **N3. `OrderedForecast`** (new, `MonsterAi/OrderedForecast.cs`), decisions 2 to 4. Tests:
  - Two monsters with one focus, where the first takes the only hex next to it: the second ends elsewhere. Today both end there.
  - A summon on 2 health that the first monster's Attack 3 surely kills: the second monster attacks the character behind it (limit 1).
  - An elite and a normal monster of one class: the elite's attack lands first (limit 2).
  - A summon on 4 health hit by Attack 2 with a monster modifier deck: `d` comes from the summed draws. The next attack on it counts `1 − d`, and `d` of that monster's plan is its plan without the summon (limit 3).
  - A sleeping monster doesn't act; one that an attack targets does.
- **N4. Using it.** `TurnAdvisor.MonstersReply` and `Given(i)` use `OrderedForecast` when every class still to act has a known card.
  - Tests: on a turn of a journal with `card`, the reply is the ordered one; on an older journal, unchanged.
- **N5. `GhCoach.Host agree --ordered`.** From the live line at each character's turn, predict the end tile of every monster still to act this round, ordered and as today, and count how often the likeliest tile is where the monster really ended (from the live line after its turn).
  - The 12 journals have no `card`. For this measurement only, each class's card is the one `MonsterDeckTracker` learns when the class acts later in the round, which is what §3m P2 gives live. The advice never looks ahead like this.
- **N6. Text.** When a summon's death changes a later monster's plan, the step says so: "the Hound Elite then goes for the Soothsinger if the Bear is dead (35%)".

**Measured before it ships.**
- N5's end-tile hits: ordered at least as many as today's, both printed.
- Turn and Ask p95 within +20% (decision 5's fall-back before shipping otherwise).
- The top turns that change, with the six largest.
- 13808 round 9 (§3k's K7 case): the hex it advises now, and its figures.

**What it leaves out.** Card choice, where no card is drawn yet. Monsters a door reveals this round. One board per step, so a monster that might end on one of several tiles is placed on one.

**As built (2026-12-08; not in an installer, not yet checked in the game; no code-reviewer run).** N1 to N6 are built, with tests.
- *Order:* `MonsterAi/TurnOrder.cs` (N1). No monster in the export is marked to act just before another, so that tie-break isn't there.
- *Cards:* `MonsterDeckTracker.CardOf` (N2) gives the card face up on the line, or the one the class has acted with.
- *The forecast:* `MonsterAi/OrderedForecast.cs` (N3), used by `TurnAdvisor.MonstersReply` when every class still to act shows its card (N4). A shield a play gives a summon now comes off each draw against it (`BoardFigure.Shield`), so it can keep the summon alive.
- *Measuring:* `GhCoach.Host agree --ordered` (N5).
- *Text:* "The Hound Elite then goes for the Soothsinger if the Bear is dead (35%)." (N6).
- *Sleep:* a sleeping monster doesn't act, in either forecast; a sleeping figure of yours isn't a focus; a play wakes monsters as the game does (change 1).

*Changes from the design:*

1. *What wakes a sleeping monster.* The design's game fact was wrong.
   - *The design:* "An enemy's ability on it wakes it (`CAbility.cs:2498-2500`)", and decision 4, "A play that targets it wakes it".
   - *The game:* those lines wake each sleeping enemy beside a figure when that figure's move, push, pull, fear or teleport ends. A sleeping figure also wakes when it takes damage (`CActor.cs:1404-1411`) or is given a condition (`CAbilityCondition.cs:43-50`). Being pushed doesn't wake it.
   - *Built:* the game's rules (`HypotheticalBoard.Wake`). 13808 shows the first: a Drake woke at full health when the Plagueherald moved beside it in round 1, and another when the Bear did in round 3.
   - *Why:* built as designed, the advice could walk a figure up to a sleeping Drake and count no attack from it. I built it that way first, and found the gap while checking why 13808's answers had changed.
2. *A woken monster counts next round too.*
   - *The design:* "so the reply on the board after that play includes it". It says nothing of next round.
   - *Built:* next round's reply is asked again with the woken monsters awake (`RoundAhead`).
   - *Why:* next round's reply is made once, with the sleepers not acting, so waking one after its turn had passed would have cost nothing.
3. *The face-up card is read beside "has acted", not into it.*
   - *The design:* "`MonsterDeckTracker` takes the live line's `card` (§3m P7) as each class's drawn card."
   - *Built:* a separate `CardOf`; `DrawnThisRound` still means the class has acted.
   - *Why:* the condition and defence rules read `DrawnThisRound` as "has had its turn". Face-up cards in it would have marked every class as done at the first turn.
   - *Also:* the Threat tile and the unordered forecast use the face-up card too, instead of every card the deck may still draw.
4. *The carried board keeps each figure's health.*
   - *The design* (decision 2): the expected damage comes off the targets, and a summon "stays at its health less the expected damage".
   - *Built:* only the odds of the damage drawn are carried.
   - *Why:* the monster solver doesn't read health, so lowering it would change nothing.
5. *Cases the design didn't cover:*
   - Allied monsters can leave the board as summons do.
   - With two figures that may both be dead, each is weighed in turn, not the four cases together.
   - A monster doesn't end on the hex of a figure that may still be alive. It moves before its attack is drawn, so it can't end on the hex of a summon it is about to kill.
6. *The memo key is wider.* The design said "memoized by `TurnAdvisor.ForecastKey`, as today's is". The key now also holds each monster's card and your figures' Sleep, and for an ordered forecast the health and shield of your summons, since the answer depends on them.
7. *The cost guard (decision 5) isn't built:* turns got faster.
8. *N5 counts three ways, not two:* today's (no cards), cards known but each monster on its own, and in turn order, so the two gains are told apart. The saved journals have no standee numbers, so within a kind the order the monsters really acted in stands in for them (for this measurement only). With the board's list order instead, "in turn order" scored the same as "on its own".
9. *N6:* the line says "once the Bear is dead" when it surely is. Two lines at most, none under 10%, and none for a monster the turn stuns, disarms, immobilizes or likely kills.

*Measured.*

End tiles (N5) on the 12 journals: 121 character turns, 511 monster ends followed.

| Forecast | Likeliest tile was right |
|---|---|
| Today (cards not known) | 382 (75%) |
| Cards known, each monster on its own | 401 (78%) |
| In turn order | 410 (80%) |

Speed, on copies of the journals with the cards written in, two alternating runs of each build:

| p95 | Before | After |
|---|---|---|
| Turns | 459 and 423 ms | 172 and 164 ms |
| Ask moments | 528 and 536 ms | 443 and 454 ms |
| Card choices | 2,633 and 2,378 ms | 2,255 and 2,267 ms |

Turns are faster because one card per class is solved, not every card the deck may still draw. Sleeping monsters aren't solved either.

With the cards written in, 23 of 148 top turns change, 11 of 168 card choices' top pair and 6 of 60 Ask moments. The six largest turns:

| Turn | Score | What changes |
|---|---|---|
| map journal r16, Beast Tyrant | 1.38 → 16.47 | heals (curing a Wound) instead of the default move; damage still to take 14.08 → 0.00 |
| 1712 r1, Beast Tyrant | −13.47 → −21.65 | takes the default move and attack; damage 11.46 → 2.84, with 24.49 still to take |
| 13808 r1, Plagueherald | −4.73 → 2.00 | leaves the Drake asleep: skips the attack and heals the Bear |
| map journal r15, Beast Tyrant | −27.33 → −22.77 | ends on (8,2), not (7,2): 25.18 still to take, not 29.73 |
| map journal r7, Summoner | −4.29 → 0.00 | gives the Bear and Thorn Shooter retaliate; nothing left to take |
| map journal r12, Soothsinger | −0.72 → 3.13 | sings the heal song and muddles the Ooze Elite |

- *13808 round 9 (§3k's K7 case),* with the cards written in: ending on (8,5) and on (9,4) both count 3.46 (before: 5.58 and 5.71). The advice is still (8,5), the first of the tie. So (8,5) is no longer counted as less, which K7 asked for and the half-attack rule missed with the songs up. On the saved journal, with no cards, both are as before.
- *Saved journals (no `card`):* 5 of 148 top turns, 11 card choices and 2 Ask moments change. All are in 13808 and come from Sleep: its five Spitting Drakes start asleep, and the advice used to count them as acting.
- *Checks:* the full run with the real journals and export (Release): 3,016 passed and 7 skipped. The one failure was the card-choice timing check (p95 3,041 ms in the full run); alone it passed twice (2,436 and 2,381 ms).

*What it leaves out as built,* besides the list above:
- A trap a monster springs on its way is still there for the next one.
- A half is chosen on the forecast made before it. A wake counts in the turn's figures and ranking, not in that choice, and with nothing coming, tied tiles aren't compared.
- A sleeping figure of yours isn't woken by a monster that ends beside it. No card in the export puts Sleep on anyone.
- Waking is priced for this round and the next only, and the advice doesn't know the scenario's goal yet (§3s). It will now often leave sleeping monsters asleep. That suits 13808, won by reaching a hex and looting; in a kill-all scenario they must be woken some time.

---

### 3o. Elements (designed 2026-11-28; built 2026-12-17; not yet checked in the game)

**Why.** Three of your four classes use elements:

| Class | Cards that infuse | Cards that consume |
|---|---|---|
| Beast Tyrant | 6 | 3 |
| Plagueherald | 11 | 6 |
| Summoner | 6 | 7 |
| Soothsinger | none | none |

The advisor plays an infusion as printed and reads no consume at all, on your cards or on the monsters' (43 monster cards infuse and 63 consume). On the 12 journals: 42 infusions, 10 consumes by the party and 9 by monsters (all 9 in journal 13808).

**Game facts.**
- **Infuse and consume.**
  - A card half has `Infuse` and `Consumes` (game-internals §5.2).
  - A consume names its elements and either changes the half's abilities (Skewer, card 011: Air for +1 attack and Pierce 1) or adds abilities.
  - Monster cards have the same (Living Spirit, card 587: Ice for Stun on its attack).
- **When an element is there.**
  - An infusion waits until the end of the infuser's turn; then the element is Strong (`ElementInfusionBoardManager.cs:97-120`). Your other half can't consume what this turn infused.
  - At the end of each round every element moves down one column, Strong to Waning to Inert (122-135).
  - Consuming sets an element Inert (205-223). An element can be consumed while Strong or Waning.
- **Who consumes.**
  - A character chooses which consumes to use (`GameState.cs:1475-1500`).
  - A monster uses every consume its card allows (`GameState.cs:2141-2144`).
  - A monster class consumes once for all its monsters this round (`ElementInfusionBoardManager.cs:225-255`; `CActionAugmentation.cs:107-134`).
  - A monster's "Any" consume takes a random available element (`CActionAugmentation.cs:127-131`); a monster's "Any" infusion takes a random element that isn't Strong (`ElementInfusionBoardManager.cs:146-168`).
- **The engine today** reads `Infuse` on your cards only (`AbilityCardParser.cs:59`) and no consume anywhere; `MonsterCardParser` reads neither. The live line has the element board (`elements`).

**Decisions.**
1. **A consume is your choice.** A half with a consume is offered with it, when its elements are available at the start of your turn, and without it. "Any" is each available element in turn. The search keeps whichever scores better. Two halves can't consume the same element.
2. **Monsters consume as the game does.** When a class's card has a consume and its element is available as the class acts, every monster of the class gets the bonus this round.
   - In order (§3n), the element board changes as classes consume and infuse.
   - Out of order (at card choice), the forecast reads the elements as they stand at the choice.
3. **What an element left on the board is worth to the party** (`ElementWorth`): the best of what another of your characters can get by consuming it.
   - This round: a character acting after you whose chosen card has a consume of it, at that consume's full bonus.
   - Next round: ½ of the best bonus among that character's hand cards that consume it, if the element will still be there (Strong now, or infused now).
   - One consume uses an element up, so the best counts, not the sum.
4. **A bonus's worth** is the half's value with the consume less without it, from `CardValues` (P3-M2, the Cards tile's figures) on the current board. That is cheap, and the same figures the tile shows.
5. **Infusing and consuming both have a cost and a gain.**
   - *Infusing* gains the element's worth to the party (decision 3). It costs the bonus of any monster class that will consume it: classes acting after you this round, and next round's forecast with the element Waning.
   - *Consuming* gains your bonus (the search's own figures) and the monsters' bonuses it denies this round. It costs the element's worth to the party.
6. **Party mode prices elements exactly** (§3v plays the allies' turns). Decision 3 is the stand-in for one character's advice.

**How it is priced.**

| What | Worth | Goes into |
|---|---|---|
| A consume's bonus | the half's value with the consume, less without | the half's own figures |
| An element left for the party | decision 3: this round in full, next round ½, the best one | this round's part in the score, next round's in `nextRound` |
| A monster class's consume | its card's bonus, in the forecast | damage still to take |
| Infusing | + the element's worth − the bonuses of monster classes that will consume it | score and `nextRound` |
| Consuming | + your bonus + the monsters' bonuses denied − the element's worth | score |

**Build plan.**
- **E1. Read consumes.**
  - `CardHalf.Consumes` and `MonsterAbilityCard.Consumes`: each one's elements, the overrides (`AbilityOverrides`, each with a `ParentName`) and any added abilities.
  - `CardEffects` applies an override to the ability it names: amount, range, targets, pierce, conditions, push and pull, shield, retaliate, jump. Any other key is named as not modelled.
  - Real-export test: every consume in the export is read, with the unmodelled keys listed.
  - Tests: Skewer's Air gives +1 attack and Pierce 1; Living Spirit's Ice adds Stun to its attack.
- **E2. `ElementBoard`** (new, `Advisor/ElementBoard.cs`, carried on `TurnState`): columns from the live line, `Available(e)`, your pending infusions, `Consumed(e)` and `NextRound()`.
  - Tests: Strong to Waning to Inert; this turn's infusion isn't available to your second half; consuming makes the element Inert.
- **E3. Legal plays** (decision 1).
  - Tests: Skewer with Air Waning offers both; with Air Inert, only without; two halves can't consume the same element.
- **E4. Monster consumes in the forecast:** `ThreatForecaster.HitsBy` applies the card's consume when the element is available. That is the board's elements at card choice, or the running `ElementBoard` in `OrderedForecast`.
  - Tests: 587 adds Stun with Ice Strong, not with it Inert; in order, a second class that would consume Fire after the first gets nothing.
- **E5. `ElementWorth`** (new, `Advisor/ElementWorth.cs`) and the prices of decision 5, in `GreedyTurn.Finish` and `RoundAhead`. Tests:
  - infusing Earth with the Beast Tyrant's Earth heal consume in hand counts ½ its bonus next round
  - with a monster class after you that consumes Earth, that class's bonus comes off
  - consuming Air that the Summoner, acting later with an Air consume chosen, would use costs its bonus
- **E6. Text:**
  - "consumes Air: +1 attack, Pierce 1"
  - "infuses Earth, worth 1.0 to the Beast Tyrant next round"
  - "leaves Fire for the Summoner"
  - `advise` prints the element board.

**Measured before it ships.** As above: turns and Ask p95 within +10%, card choices at or under 3 s. Every consume on your recorded turns (10) is among the plays listed, with its values with and without printed.

**What it leaves out.** Which element a monster's "Any" takes (random, so it is averaged). Elements your allies infuse before you this round, at card choice (the party plan covers them). Element items (§3p prices them through `ElementWorth`).

**As built (2026-12-17; not in an installer, not yet played; no code-reviewer run).** E1 to E6 are built, with tests.

What you see:
- A half whose card has a consume is offered with and without it. Its line ends "consumes Air: +1 attack, Pierce 1".
- Under a turn, where it matters to another character: "Infuses Air, worth 0.5 to the Summoner next round.", "Takes Air from the Summoner, worth 1.0 this round." or "Leaves Fire for the Summoner."
- `advise` prints the elements on the board.

What an ally is credited for: only the attack, damage, healing, shield or retaliate a consume adds. Borrowed Essence's +2 heal for Earth counts; Volatile Flame's Stun for Dark counts nothing.

On the recorded data:
- The export has 231 consumes; 30 change nothing the advisor plays. Of your classes' cards, one is not modelled (Storm of Wings, `AllTargetsOnAttackPath`).
- 275 recorded halves agree with the legal plays, none disagrees. Six recorded halves used an element: five are among those 275, checked with their consume, and one is skipped because an item was used. The report prints each with its value with and without.
- Two lines of the first card choice on the 2026-11-25 journal moved, both by this term: an infusion an ally holds a consume for is worth 0.5 next round.

Measured on the 148 recorded turns and the What next? answer at the start of each, two alternating passes a side. "Before" is the same code with consume reading and the element board switched off.

| | before | with elements |
|---|---|---|
| Turns, median | 46, 44 ms | 49, 39 ms |
| Turns, p95 | 254, 346 ms | 296, 269 ms |
| What next?, median | 47, 44 ms | 50, 42 ms |
| What next?, p95 | 286, 284 ms | 267, 227 ms |

- **Within +10%.** The two passes of one side differ more than the two sides do.
- **Card choices:** p95 2.3 s with that check run alone (limit 3 s). In the full suite, with everything running at once, it reaches 3.1 to 3.4 s and the check fails; the last run had no other failure.
- **Top turns:** 5 of 148 read differently and 8 score differently.
  - Round 15 on the 2026-11-20 map journal: the Plagueherald's Stinging Cloud now uses Dark for Muddle (+13.86 to +18.42). You used that Dark on that card.
  - Six move by +0.5 to +1.1: an infusion an ally can use.
  - One moves by +3.3, mostly not from elements: the Iron Beast steps to (4,4) and saves 2.8 damage. The search asks the monsters about only a few tied tiles, and the element term changed which.

**What this does not reach yet.** Five of the six recorded consumes are on Mass Extinction's bottom, which adds +1 to direct damage. The advisor does not price direct damage yet (it prints "Damage as printed"), so it never suggests using those elements. §3q prices it.

Departures, each with what the design said, what was built and why:
1. **Where the element board is kept.** *Design:* `Advisor/ElementBoard.cs`, carried on `TurnState`. *Built:* `Journal/ElementBoard.cs`, on `LiveBoard`. *Why:* the monster forecast is given a board, not a turn, and it needs the elements to know what a monster takes.
2. **The monsters' side of an element.** *Design:* two separate amounts, "− the bonuses of monster classes that will consume it" and "+ the monsters' bonuses denied". *Built:* no separate sum. The forecast is asked about the board with the elements the play leaves (this round, and one column down for next round), and the damage still to take moves by itself. A half's choice takes that difference for this round. *Why:* the forecast knows which class acts first, takes an element once per class, and whether the monsters can reach anyone; a sum of bonuses would count monsters that can't. *Gap:* next round's forecast starts from the elements your turn leaves and does not use up what monsters take later this round; and a half's choice does not see next round's difference, only the turn's score does.
3. **This round's use while the cards are chosen.** *Design:* a character acting after you whose chosen card has a consume. *Built:* at card choice only next round counts. *Why:* the others' cards for the round are not known then.
4. **Consumes of two elements, or of any element.** *Design:* no limit. *Built:* not counted for allies (your own half still offers them). *Why:* each element is valued on its own, so one "any" consume would be counted once for every element on the board. No card of your classes has one.
5. **Monsters' consumes.** A monster's "Any" takes the first element available, not a random one averaged, and its "Any" infusion is ignored. A condition a monster consume adds (Living Spirit's Stun) is not shown or priced, as no condition from a monster on your side is.
6. **A condition added by your consume** is played on attacks only; on any other ability it is named as not modelled.
7. **Added to the design's text:** the "Takes … from …" line, and the explanation can say a play "leaves your allies 1.0 more in elements".

---

### 3p. Items (designed 2026-11-28; built 2026-12-17; not yet checked in the game)

**Why.** You use items often and well. On 2026-11-25 you used potions, Ring of Haste twice (once to heal the Bear after it took retaliate damage), and Robes of Summoning. The 12 journals have 116 item uses. The advisor doesn't know which items a character has, so a turn with an item in it can't be checked against your recorded halves either: 19 halves are skipped for it (§3b).

**Game facts.**
- **Items and their states** come from §3m P3.
- **Usage** (`CItem.cs:31-37`):
  - a `Spent` item comes back on a long rest (`GameState.cs:2569-2570`)
  - a `Consumed` item is gone for the scenario
  - an `Unrestricted` item can be used again
- **Triggers** (`CItem.cs:54-65`): PassiveEffect, AtStartOfRound, DuringOwnTurn, SingleTarget, SingleAbility, EntireAction, OnAttacked, AtEndOfTurn.
- **Kind** (`CItem.cs:68-73`): an `Ability` item does something itself (`Data: Abilities` in the export); an `Override` item changes one of your abilities (`Data: Overrides` with a `CompareAbility` it must fit).
- **Your party's items** (from the 2026-11-25 journal's item events), as the export defines them:

| Item (id) | Usage | When | What |
|---|---|---|---|
| Amulet of Life (24) | Spent | your turn | heal 1 on yourself |
| Minor and Major Stamina Potion (13, 34) | Consumed | your turn | recover 1 or 2 discarded cards |
| Major Mana Potion (48) | Consumed | your turn | infuse any element (two on the card's layout) |
| Robes of Summoning (100) | Spent | your turn | heal 2 on every summon |
| Ring of Haste (42) | Consumed | end of your turn | "play one card from your hand and immediately perform the bottom action of the card" |
| Minor Power Potion (14) | Consumed | an attack action | +1 attack |
| Eagle-Eye Goggles (6) | Spent | an attack action | advantage |
| Boots of Dashing (36) | Spent | a move | a move override of 3 |
| Volatile Bomb (33) | Consumed | one ranged attack | an area |

  Staff of Command is used in that journal too but isn't in the `Global` items; I1 finds it.
- **The engine** has `ItemCard` with its `Raw` data (`ItemCard.cs`) and nothing else.

**Decisions.**
1. **An item is a choice in the turn,** offered only while it is Useable:
   - An `Ability` item used during your turn is one more ability: before your first half, between the halves or after the second, whichever scores best.
   - Ring of Haste is a third half at the end of the turn: the bottom of a card from your hand. That card leaves the hand, to the pile its bottom names.
   - An `Override` item is offered on each of your abilities it fits.
   - An `OnAttacked` item (armour) counts in the forecast against the attacks on you while it is Useable; each use spends or consumes it as its card says.
   - A `PassiveEffect` item changes your figures.
2. **Keeping an item is worth something.** Using it now gives up a later use: `keep = κ × u`.
   - `u` is the item's value at a typical use:
     - heal X: X
     - +X attack: X
     - advantage: the gain on an attack of your class's median strength (`ModifierDeckOdds`)
     - an extra bottom: the median value of your hand's bottoms (`CardValues`)
     - recover N cards: N cards' worth of stamina (Step 3's `v`)
     - infuse: §3o's `ElementWorth`
   - κ starts at:
     - 0.5 for a Consumed item
     - 0.25 for a Spent item when a long rest is likely before the scenario ends (`R` above your rounds to the next long rest)
     - 0 in the scenario's last round (`R` ≤ 1)
   - The search uses an item only when what it does now beats `keep`.
3. **Stamina potions** are priced as Step 3 prices lost cards, the other way round: the turns the recovered cards add, at `v` each, when the scenario needs them.
4. **In party mode** (§3v), an ally's item is part of that ally's turn.

**Build plan.**
- **I1. Typed items.** `ItemCard` gets its kind, usage, triggers, and its abilities (read by `CardEffects` like a card half) or its overrides with `CompareAbility`.
  - Real-export test: every item's data is read or named as not modelled; the items in the table read as listed.
  - Find Staff of Command and Boots of Dashing's move rule (whether `Strength: 3` adds 3 or sets the move to 3: check how `CAbilityOverride` applies `Strength` to a move) and note both here.
- **I2. Items on the board.** `LivePlayer.Items` (§3m P7) go into `TurnState` (the Useable ones).
- **I3. Measure κ** on the item events of the 12 journals (116 uses):
  - for each item, how many rounds it was Useable before it was used, and how many of its chances it took
  - the item events carry no owner; check whether `CurrentPhaseActorGuid` gives it
  - choose κ from that, and write the values here. If the owners can't be found, decision 2's starting values ship, and κ is measured on the journals of your next test, which have `items`
- **I4. Legal plays and search** (decision 1), at most one use of each item a turn. Tests:
  - Minor Power Potion on Skewer adds 1 against every target.
  - Eagle-Eye Goggles gives the whole attack action advantage.
  - Ring of Haste adds Patch Fur's bottom at the end of the turn, and Patch Fur leaves the hand.
  - Robes of Summoning heals the Bear 2.
  - Major Stamina Potion is worth 2 cards of stamina when `R` is above `T`, and nothing when it is below.
- **I5. The keep price** in `GreedyTurn.Finish` (decision 2).
  - Tests: a Minor Power Potion isn't used on an attack that kills anyway; it is used when it makes a kill likely.
- **I6. `OnAttacked` and `PassiveEffect` items** in the forecast and the figures.
  - Test: an armour's Shield 1 lowers the damage still to take while it is Useable.
- **I7. Text:**
  - "use Minor Power Potion: +1 attack, kills the Hound Elite 85% of the time"
  - "then Ring of Haste: Patch Fur's bottom heals the Bear 3"
  - `advise` lists each character's items.

**Measured before it ships.**
- As above: turns and Ask p95 within +10%, card choices at or under 3 s. If card choice can't fit, items are weighed only in the turns of each character's top six pairs.
- The 19 recorded halves with an item: the item use is among the plays listed.
- The top turns that change.

**What it leaves out.** Buying and equipping items (campaign). Items whose data I1 names as not modelled.

**As built (2026-12-17; not in an installer, not yet checked in the game; no code-reviewer run).** I1 to I7 are built in `Advisor/Items` (`ItemKit`, `ItemBelt`, `ItemPlays`), with `ItemTests`.
- *Typed items:* of the export's 164 items, 63 are played in full, 20 in part and 81 not at all. Most of those left out are passive bonuses (`AddActiveBonus`, `AddModifiers`, and passive `Shield`, `Move` and `Attack` abilities), then refreshing items, summoning and controlling.
- *Boots of Dashing* adds 3 to the move: the game adds an override's `Strength` (`CAbility.cs:4040`).
- *Staff of Command* (an extra turn of the current action) is not played.
- *In a turn:* Minor Power Potion, Eagle-Eye Goggles, Boots of Dashing, Hawk Helm, Winged Shoes, War Hammer and Volatile Bomb change an ability; Amulet of Life, healing potions, Robes of Summoning, stamina and mana potions are used after the halves; Ring of Haste adds a third half from your hand; Tower Shield and toggled armour take their shield off one attack's damage; Magma Waders and Drakescale Boots stop hazardous terrain (which closes §3y's decision 8).
- *Robes of Summoning heals every summon on your side,* other characters' too: on the gaming PC your Summoner's Robes healed the Beast Tyrant's Bear. It also gives back what retaliate took this turn.

*I3, measured* on the item events of the 12 journals. The events carry no owner, but `CurrentPhaseActorGuid` gives it for your characters. Of 623 rounds in which an item was usable, it was used in 80 (13%): the things that are used up 5% to 23% of their chances (stamina potions 5% to 7%, Minor Power Potion 11%, Ring of Haste 23%), the things that come back 38% to 63% (Eagle-Eye Goggles 38%, Robes 60%, Boots 63%). So `κ` ships as designed (1/2 used up, 1/4 spent with a long rest likely, 0 in the last round), with one change below.

*Changes from the design:*

1. *An attack bonus counts twice for `u`.*
   - *The design:* `u` for +X attack is X.
   - *Built:* 2X.
   - *Why:* with X, +1 on any single attack that kills nothing is worth more than keeping the potion, so it would be drunk on the first attack. You used it at 11% of its chances.
2. *An item's abilities are used after the two halves only.*
   - *The design:* before the first half, between the halves or after the second, whichever scores best.
   - *Built:* after the second.
   - *Why:* weighing each place would multiply the forecasts. After is where a heal gives back what the turn's retaliate took, and a mana potion's element can't be used in the same turn anyway.
3. *Ring of Haste is weighed on the two best turns of a question,* with the card in hand whose bottom does most on its own; a move counts nothing there, and its `u` is at least 2 for the same reason.
4. *The typed reading lives in the advisor* (`ItemKit`), not in `ItemCard`, so the rules data doesn't depend on the advisor.
5. *Not combined:* an item and an element consume in one half, or two changing items in one half.
6. *Armour* takes its shield off your expected damage once, less what keeping it is worth. A toggle's disadvantage isn't counted.
7. *The recorded halves with an item* are still skipped by the half check, because your journals have no item lists. The comparison below rebuilds the lists from the item events instead.

*Measured* (before = §3q's build), on copies of the 12 journals with each character's items rebuilt from its item events:

| | Before | After |
|---|---|---|
| Turn, p95 (148) | 184 ms | 184 ms |
| Ask, p95 | 231 ms | 203 ms |
| Card choice, p95 (168) | 2.0 s | 2.4 s |
| Your pair's average rank at card choice (167) | 6.7 of 15.4 | 6.4 |
| Your pair first / in the top three | 52 / 84 | 52 / 83 |

- On the real journals, which have no item lists, the card-choice check reads p95 2.1 s alone and just over 3 s when the whole suite runs at once, as before.
- In the 43 recorded turns where you used an item, the best turn uses all of yours in 16 and the top three in 17. By item (yours / in the best turn): Robes 7/6, Ring of Haste 7/5, Minor Power Potion 3/3, Eagle-Eye Goggles 7/3, Amulet 3/2, Boots of Dashing 12/2, Minor Stamina Potion 9/1, Major Stamina Potion 4/1.
- **Worth checking when you play:** two differences from how you play. Boots are advised only when the longer move lets something happen (a target in reach), not for standing farther off. A stamina potion is advised only when the scenario is expected to need the rounds it gives; you drink them earlier.

---

### 3q. The effects still not valued (designed 2026-11-28; built 2026-12-17; not yet checked in the game)

**Why.** A play with an effect the advisor doesn't value looks worse than it is, and the tile lists the effect under "not priced". The effects still on that list in your four classes' cards:
- placing a summon (Beast Tyrant, Summoner)
- a character's action given by another's card (Soothsinger's Commanding Presence: "an ally performs Attack 2")
- moving an enemy (Commanding Presence's bottom, Pull the Strings)
- Bless (Soothsinger)
- direct damage and Kill (Plagueherald, Summoner)
- loot, Swap (Beast Tyrant), RemoveConditions (Plagueherald), recovering lost cards (Summoner)
- Strengthen on an ally
- Defensive Ditty's bottom (`PreventDamage`)
- Retaliate on ordinary cards
- seven songs: Power Ballad, Captivating Performance, Wistful Wounding, Song of Speed, Mobilizing Measure, Pull the Strings, Nightmare Serenade

The commands of your own summons, the shield, retaliate, heal and disadvantage songs, the conditions and Strengthen on yourself are valued already (§3g, §3h, §3j).

**Game facts.**
- **Summons:**
  - The engine reads each summon's stats per level from the export into `HeroSummon` (`RulesData/Model/HeroSummon.cs`).
  - A summon acts just before its owner each round (`GameState.cs:100-115`), with the monsters' AI on your side (§3j A1-A2, built).
- **Direct damage ignores shields:** `CAbilityDamage` calls `GameState.ActorBeenDamaged` without a shield (`CAbilityDamage.cs:419`; `GameState.cs:1123`, where `shield` defaults to 0).
- **Commanding Presence (373):**
  - Top: an ally within 3 performs Attack 2, as its own attack with its own modifier deck (`ControlActor` with `StrengthIsBase`).
  - Bottom: the enemies in an area each move 2 as you choose (`ControlForOneAction`, `ControlActorType: Player`).
- **The songs, by their data:**

| Song (card) | What it does |
|---|---|
| Power Ballad (348), Captivating Performance (374) | a bonus on allies' attacks: `Strength: 1` on 348, `Attack: 1` on 374 (Q7 checks in the game's song code what each means) |
| Wistful Wounding (357) | allies' attacks add Wound |
| Song of Speed (350) | allies' moves +1, and their ranged attacks' range +1 |
| Mobilizing Measure (367) | allies' attacks get a Move 1 |
| Pull the Strings (368) | at the start of each of her turns, an enemy within 5 moves 2 as she chooses |
| Nightmare Serenade (370) | at the start of each of her turns, Curse on an enemy within 5 |

**Decisions.** Each effect gets one row. Where its worth turns on what your allies do, the stand-in is their attacks per round, `a`:
- **In a turn (solo):** from their chosen cards, the attack abilities on the better half of each card by `CardValues`.
- **At card choice:** each ally's average attacks per round so far in this scenario (from the journal's attack events); before two rounds are played, the median over every character in the 12 journals.

The party plan (§3v) replaces these estimates with the allies' played turns.

| Effect | Worth | Goes into |
|---|---|---|
| A summon placed | its own turn next round, played as A6 plays your summons on the board you leave, and the same again each round it is expected to live after that: `L` = its health ÷ the damage it is expected to take a round (this round's forecast with it on the board), capped at `min(K, R − 1)`. The damage it draws off the party this round is in the reply already | `nextRound` |
| Bless on a figure | the gain from a ×2 over that figure's mean modifier, on an attack of its median strength (`ModifierDeckOdds`), × the chance it attacks before the scenario ends (1 when `R` ≥ 1). This round if it attacks after you, else next round | damage or `nextRound` |
| An ally's action (`ControlActor` on a character) | that character's best play of the ability, from where it stands, with its own modifier deck, valued as a command is (§3j) | its own figures |
| Moving an enemy (`ControlActor` on a monster) | a push to a hex you choose: Part C's ways in any direction, the amount as its move, Part C's prices | damage, kills, damage still to take |
| Direct damage | `min(amount, health)`, no modifier and no shield; a kill when it reaches the health | damage, kills |
| Kill | the target's health, and a sure kill | damage, kills |
| Swap | both figures change hexes; the board after shows it | the figures' positions |
| RemoveConditions on allies | as curing them (§3h, and Step 3 for lasting ones) | `nextRound` |
| Recovering lost or discarded cards | the turns they add, at `v` each when `R` is above `T` (Step 3) | score |
| Strengthen on an ally | as on yourself (§3h Step 3), on that ally's next attack: this round if it acts after you, else next round | damage or `nextRound` |
| `PreventDamage` on a figure | the damage of the forecast's largest attack on it this round | damage still to take |
| Retaliate from a card, on yourself | `r` for each attack on you within its range, never more than the attacker's health, as §3g prices retaliate songs | damage, kills |
| Power Ballad, Captivating Performance | each covered ally's `a` attacks × the bonus: this round for allies after her, next round for all | damage and `nextRound` |
| Wistful Wounding | a Wound on each target of those attacks that lives, at §3h's Wound price | `nextRound` |
| Song of Speed | in an empty room, §3s's progress; in combat not valued (named) | progress |
| Mobilizing Measure | in an empty room, 1 hex of progress for each covered ally's attack; in combat not valued (named) | progress |
| Pull the Strings | each of her turns, as moving an enemy 2 (the row above), this round and next | as that row |
| Nightmare Serenade | each of her turns, a Curse on the best enemy within 5 (§3h's Curse price), this round and next | `nextRound` |

When summons are valued, Step 3's rule that a half with a summon isn't charged for its lost card goes: a summon half is charged like any other.

**Build plan.**
- **Q1. Measure first.**
  - On the recorded turns and selections of the 12 journals, count each type in "not priced", by class, and print the list.
  - Build the rows in that order. Name any type not in the table, with its count, here.
  - Q1 runs again after Q8, and both lists are printed.
- **Q2. Summons placed** (`Advisor/Summons/SummonWorth.cs`).
  - Tests: the Summoner's summon next to two monsters is worth its turn next round; `L` is capped at `min(K, R − 1)`; the lost card is now charged.
- **Q3. Bless,** in `ConditionPricing`, mirroring Curse.
  - Tests: Bless on a character with a median attack of 3 adds the ×2's gain on Attack 3; a Bless and a Curse of the same size on two figures price symmetrically.
- **Q4. An ally's action.** `CommandRules` takes characters as the figure a command moves, when the ability's filter allows them (`Ally` and `Player`), with that character's deck and position.
  - Tests: Commanding Presence's top makes the Beast Tyrant attack the Hound Elite next to it; nothing when no ally is within 3.
- **Q5. Moving an enemy,** once Part C is built.
  - Test: Commanding Presence's bottom moves a Hound out of reach of the Soothsinger.
- **Q6. Direct damage, Kill, Swap, RemoveConditions, recovering cards, Strengthen on an ally, `PreventDamage`, Retaliate:** one test each from its row.
- **Q7. The songs,** one test each. First read `CSong.cs` for how a song's `Strength` and `Attack` bonuses apply, and note the answer in the table above. Two of the tests:
  - with Power Ballad up, a covered ally with two attacks after her adds 2 this round
  - Song of Speed on round 3 of the 2026-11-25 journal (§3s)
- **Q8. Text:** each new worth is named in the sentence: "the Mystic Ally is worth 4.2 over the next rounds", "Bless on the Beast Tyrant: +2.1 on its next attack".

**Measured before it ships.** As above, with Q1's lists before and after, and agreement by class: the Soothsinger's and the Summoner's are expected to move most.

**What it leaves out.** Allies' attacks at card choice are estimates until the party plan. A summon's worth past `K` rounds. Loot outside a loot objective (gold isn't valued; §3s values loot for a LootX objective). Any effect Q1 finds rare.

**As built (2026-12-17; not in an installer, not yet checked in the game; no code-reviewer run).** Q1 to Q8 are built, with tests (`RoundGuardTests`, `SongAidTests`, `RareEffectTests`, `DirectDamageTests`, `AllyActionTests`, `AllyCardsTests`, `PlacedSummonTests`, `SteeredMoveTests`).
- *Summons:* `Summons/SummonWorth.cs`; a placed summon draws the monsters this round and is worth its turns after; a summon half is charged for its lost card.
- *Your allies:* Bless, Curse and Strengthen on your own side (`AllyAttacks.cs`); a character given an action by a card (`Command.ForCharacter`, with its own modifier deck).
- *Enemies:* direct damage and Kill (`FoeFilter.cs`), moving an enemy (`SteeredMoves.cs`).
- *Guards and songs:* Retaliate, disadvantage and `PreventDamage` from cards (`RoundGuards.cs`); Power Ballad, Captivating Performance, Wistful Wounding and Nightmare Serenade (`SongPricing.Aided`). A song's `Strength` and `Attack` both add to attack strength (`CAbility.cs:4040`), so 348 and 374 are each +1.
- *Rare ones:* Swap, RemoveConditions, Null Targeting, recovering lost cards (`LegalPlays.Rare.cs`).

*What is still "not priced"*, on the 148 recorded turns and 168 card choices (turns / choices):

| Before §3q | After |
|---|---|
| Damage 13/27, ControlActor 7/22, Summon 36/1, Curse 5/22, Bless 10/16, Strengthen 5/20, disadvantage 4/19, Retaliate 5/13, RecoverLostCards 6/0, PreventDamage 3/2, NullTargeting 2/3, Kill 1/1 | none of these |
| Song slot 6/4, AddActiveBonus 16/1, Song 1/4, ForgoActionsForCompanion 2/1 | Song slot (366) 6/6, AddActiveBonus (499, 300) 16/1, Song of Speed (350) 1/6, ForgoActionsForCompanion (481) 2/1 |

Also not built: card 368's bottom (an enemy makes an attack) and its song, which no recorded hand holds; Song of Speed and Mobilizing Measure are progress only (§3s).

*Changes from the design:*

1. *A summon is priced once for a question, on the board the question started from.*
   - *The design:* its turns are played "on the board you leave", and the damage it draws is in this round's forecast.
   - *Built:* the summon stands beside the one who summons it on the starting board. That one forecast gives the damage it draws and the rounds it lives (its health over that damage, at most `min(K, R − 1)`; two of one class share the damage), and is used wherever in the turn it is placed.
   - *Why:* one forecast for each position a turn could leave put card choice far past 3 s.
2. *One hex per summon, and it is always placed.*
   - *The design:* placement is not specified beyond "a summon placed".
   - *Built:* a ranged summon goes to the farthest hex it may take, any other to the hex nearest an enemy. "Place none" isn't offered.
   - *Why:* each choice costs another forecast.
3. *A new summon isn't on the board for the rest of the turn.* A card can't command or heal it in the turn it is placed. *Why:* every later board would need a forecast with it on it.
4. *Bless and Strengthen on your own side are counted in next round's figure,* also when the ally still acts this round. The score is the same either way; only the split in the text differs.
5. *An ally's attacks per round, `a`, come from their chosen cards only.*
   - *The design:* at card choice, each ally's average attacks per round so far in the scenario, from the journal.
   - *Built:* the most attacks the two chosen cards make; 1 when the cards aren't chosen and the hand has an attack; 1 for a summon. An ally's usual attack is the median of the attacks in their hand and chosen cards.
   - *Why:* simpler, and §3v replaces the estimate with the ally's played turn.
6. *`PreventDamage` takes an average attack, once for each entry in its tracker.*
   - *The design:* "the damage of the forecast's largest attack on it".
   - *Built:* an average one of the attacks on the figures the card covers (Frost Armor's two entries take two).
   - *Why:* the forecast holds damage and attack counts by class, not each attack.
7. *Wistful Wounding's Wounds go on the unwounded enemies with the most health,* since which enemy an ally will attack isn't known. Nightmare Serenade's curse is counted next round only.
8. *Swap leaves out the traps* on the hexes the two figures swap onto.
9. *Recovering cards brings back lost cards only;* recovering discarded ones is the stamina potions' (§3p).

*Found on the way, and fixed:*
- The greedy baseline first plays every plan against an empty forecast, to order them; a summon's worth worked out then was kept for the question. Two recorded turns scored above the full search because of it.
- A monster probably dead is put back for the forecast, and an enemy sent onto its hex then crashed the forecast. The figure that is there now keeps the hex (`SituationBuilder`).
- Curses on the monsters' deck are now counted up to the game's 10 cards (`CMonsterClass.cs:889`), which Mass Extinction passes.

*Measured* (before = §3o's build):

| | Before | After |
|---|---|---|
| Turn, p95 (148) | 182 ms | 190 ms |
| Ask, p95 | 197 ms | 195 ms |
| Card choice, p95 (168) | 1.6 s | 2.1 s |
| Your pair's average rank at card choice (167) | 6.2 of 15.4 | 6.7 |
| Your pair first / in the top three | 52 / 87 | 52 / 84 |

- Card choice stays under 3 s; the Soothsinger's choices take twice as long (8 s to 16 s over 41 of them). The timing test passes alone and can read just over 3 s when the whole suite runs at once.
- The top turn changes in 32 of 140, none scoring lower: Soothsinger 17, Summoner 12, Plagueherald 3. The six largest: Plagueherald r13 (13808) −5.4 → +27.0, Mass Extinction's bottom deals its damage; Summoner r7 (13808) 4.1 → 24.0, Unending Dominance brings back 4 lost cards; Plagueherald r3 (map) −3.6 → 6.2, Mass Extinction again; Soothsinger r3 (map) −2.6 → 5.0, the same plays with the Bless counted; Summoner r1 (23744) 1.7 → 8.5, a Healing Sprite; Soothsinger r2 (23744) −7.6 → −1.0, curse then bless.
- **Worth checking when you play:** agreement fell most for the Plagueherald (rank 8.3 → 9.6), not the Soothsinger or Summoner as the design expected. Mass Extinction (317) is now in the advised pair in about two of every three choices where you hold it, and you played it in 5. It curses and wounds every monster at once, which the advisor now rates very high.

---

### 3r. Rests (designed 2026-11-28; built 2026-12-17; not yet checked in the game)

**Why.** The advice never offers a rest (the roadmap's "Rest options"). The 12 journals have 28 long-rest and 16 short-rest ability events (a rest logs more than one).

**Game facts.**
- **Both rests are chosen at card choice** (`SelectAbilityCardsOrLongRest`). The short rest button shows only in that phase, and only when the discard has 2 cards or more and you haven't short rested this round (`CardsHandUI.cs:694-711`).
- **Short rest:**
  - one discarded card, picked at random, is lost
  - the rest of the discard returns to your hand
  - you may take 1 damage to have another card picked, once (`GameState.cs:2609-2660`, `loseHealth`)
  - then you choose your two cards from the bigger hand
- **Long rest:**
  - initiative 99, the shared card with id −1 (`AbilityCard.cs`); you play no cards this round
  - at your turn you lose a discarded card of your choice and the rest return to your hand
  - you heal 2, and your spent items are refreshed (`GameState.cs:2542-2571`)
  - the heal goes through tokens, so Poison is cured instead (§3h Step 0's rule)
- **Stamina:** `StaminaMath`.

**Decisions.**
1. **At card choice, three kinds of option are ranked together:**
   - a pair (today)
   - a long rest, when the discard has 2 cards or more
   - a short rest and then a pair, when the discard has 2 or more and you haven't short rested this round (§3m P4)
2. **A long rest** (replaces §3i Step 4 item 21):
   - Its lead is 99, so every monster acts first (Step 2's timing and §3l's cases). You do nothing else this round.
   - It heals 2, or cures Poison, and refreshes your spent items, each worth its keep value (§3p).
   - It loses the discarded card worth least on this board (its better half by `CardValues`); the advice names it.
   - Step 3's stamina price is charged for that card.
3. **A short rest and then a pair** is ranked from the same search as the pairs.
   - Card choice ranks the pairs of your hand plus your discard once. "No rest" is the best pair within your hand; "short rest" is the best pair overall.
   - That pair loses `p × min(1, s − s′)`, where:
     - `p` is the chance the card lost is one of its cards from the discard (that many ÷ the discard's size)
     - 1 is the damage of the redraw
     - `s − s′` is what the pair is worth over the best pair without that card
   - Step 3's price for one lost card is charged too.
   - One search covers both options, so the short rest costs only the extra pairs.
4. **When to rest is a question of stamina.** A rest you don't need costs a card the scenario may have used, and Step 3's price (`v × max(0, R − T_after)`) says when that matters.
5. **Text:**
   - "Long rest: every monster acts first; heals 2, refreshes Eagle-Eye Goggles, loses Patch Fur (least useful now)."
   - "Short rest first, then Echoing Aria + Provoke Terror: 1 in 6 that one of them is the card lost (take 1 damage to redraw)."

**Build plan.**
- **R1. Rest options in `CardSelection`:** a `RestOption` beside the pairs, with the same score fields.
- **R2. The long rest** (decision 2). Tests:
  - in an empty room with 6 discards and a Wound, it ranks above a pair that does nothing
  - with monsters next to you, it ranks below an attack that kills
  - a spent Eagle-Eye Goggles adds its keep value
  - the card lost is the discard worth least
- **R3. The short rest** (decision 3). Tests:
  - with no discard card in the best pair, "no rest" and "short rest" rank as their own pairs
  - a pair with a discard card is offered as a short rest, with its loss
  - not offered after a short rest this round, or with one discard
- **R4. Wire and text:** a play titled "Long rest" or "Short rest, then …"; its stamina figure shows the card lost. No new fields.

**Measured before it ships.**
- Card choice p95 at or under 3 s with the bigger search. If not, the short rest is weighed only for the top 6 pairs of the union that hold a discard card.
- Of your recorded rests, how many the advice ranks first or in its top three; of your selections without a rest, how often it ranks a rest first.

**What it leaves out.** The improved short rest some classes have (`CAbilityImprovedShortRest`; none in your party). Planning a rest for a later round (it looks one round ahead).

**As built (2026-12-17).** Both rests are ranked with the pairs at card choice, in the tile and in `GhCoach.Host advise --select`. Code: `Advisor/Rests/` (`RestOption`, `RestRanking`); `RankedPairs.Choices` puts pairs and rests in one order; the live line's `discard` list is now read. No new wire fields and no overlay change. A hand of one card or none is now advised (it used to say the hand was not listed).

Where it departs from the design:

1. **What a rest is charged in stamina.**
   - *Design:* "Step 3's price for one lost card".
   - *Built:* the rounds that resting now takes from those the scenario would have used, compared with playing on, at the character's worth per round.
   - *Why:* a long rest later loses that card anyway, so charging it again counts it twice. Resting with a full hand also throws away the turns those cards could have been played first, which one card's price leaves out. A rest forced by a hand too small to play costs nothing. With many rounds in hand to spare, both rules give 0.
2. **A pair made of the whole discard pile is not offered as a short rest.**
   - *Design:* such a pair loses `p × min(1, s − s′)`.
   - *Built:* left out.
   - *Why:* one of its cards is always the card lost, and the redraw cannot save it, so it can never be played.
3. **Which short-rest pairs are searched.**
   - *Design:* all pairs of hand plus discard; the top 6 only if card choice goes over 3 s.
   - *Built:* the top 6, always. They are picked by the cards' printed worth, each discarded card with its best partner first. A fifth of the time budget (at most 600 ms) is set aside for them.
   - *Why:* with all pairs, card choice was at p95 3.2 s (median 583 ms).
4. **Which card is worth least.**
   - *Design:* "its better half by `CardValues`".
   - *Built:* the better half, with half a point per hex of movement and a nominal figure for each effect that has no price (summon 6, song 5, stun 3 and so on; `CardValues.Rough`).
   - *Why:* songs and summons have no price there, so the advice told the Soothsinger to lose Defensive Ditty.
5. **Which short rest is offered.** Only when its pair does better than the best pair in your hand, and of equals the one with fewer cards open to the random pick. The pair's risk is added up card by card, each with its own "best pair without it", which is the design's formula made exact for two cards.

**Measured** on your journals (168 card choices):

| | Before | After |
|---|---|---|
| Card choice, median / p95 | 250 ms / 2.0 to 2.4 s | 380 ms / 2.8 s |
| "What next?" at card choice (72 asks, up to four characters), p95 | not measured | 2.9 s |
| The pair you took: first / top three / average rank | 52 / 83 / 6.7 of 15.4 | 52 / 84 / 6.8 of 15.4 |

| Your choice | Count | Advice ranked it first | Top three |
|---|---|---|---|
| Short rest | 13 | 10 | 12 |
| Long rest | 31 | 5 | 31 |
| No rest (how often the advice put a rest first) | 166 | a short rest 27 times, a long rest never | |

42 of the choices had no pair in hand at all.

**To watch when you play.** With a hand too small to play, the advice usually puts a short rest above a long rest, and you usually long rested. The model counts that a short rest lets you act this round. It does not count that a long rest lets you choose which card goes, so a good card can be lost by chance. If the short rest is suggested too readily, this is the thing to price.

**Also changed in the tests.** The three tests that time the advice now run on their own, after the others (`LatencyCollection`): timed while the whole suite ran, they failed although each passed alone. One ordering check now allows ties, which the ranking treats as equal to rounding.

---

### 3s. The empty room, revised (designed 2026-11-28; built 2026-12-17; not yet checked in the game; replaces §3i Step 4)

**Why.** §3i Step 4 (items 18 to 22) was designed but not built. Since then you asked how the advice handles a room with no monsters, when the goal is to reach a hex or open a door. Step 4 pulls each character to its nearest closed door on its own. It values nothing about when to open a door, and plans no character's arrival with the others'. This replaces it.

**Game facts.**
- **Goal hexes and doors on the board.**
  - Goal hexes are `LiveObjective.Positions`, revealed tiles only. `ActorReachPosition` has `current` and `target`, the figures needed: 4 for your party on 2026-11-25.
  - The win chance models no reach objective (`ObjectiveModel.cs:74-79` lists the types it does).
  - A closed door can be stepped onto, which opens it, but not walked past (§3b).
- **What opening a door does.**
  - It reveals the rooms behind it (`CObjectDoor.cs:349-405`) and places their monsters. A class with no card this round draws one at once (`CScenario.cs:357-362`).
  - The turn order is rebuilt (`CObjectDoor.cs:401`, `GameState.cs:1640-1712`), and the next figure to act is the first in that order that hasn't acted (`GameState.cs:1770-1786`).
  - **So the new monsters act this round:** any whose initiative has passed act right after the figure that opened the door, ahead of everyone still to act; the rest at their own initiative.
- **What's behind a door is never known in advance** (honest mode).
- **The 12 journals:** 6 doors opened.
- **Loot** is the map line's `loot`; `LootX` objectives have `current` and `target`.

**Decisions.**
1. **Progress counts toward the objective.**
   - **A reach objective with goal hexes revealed:** characters are assigned to different goal hexes, the fewest total steps, as many as `target − current` still needs. Progress is the path each gains toward its own. A character already on its goal loses that progress if it leaves. This counts with monsters on the board too, since the damage still to take already weighs the way ([decision 3 for you](#decisions-for-you)). It replaces Step 4's decision 13 for reach goals.
   - **No goal revealed, and no enemy on the revealed board:** progress is toward one door for the whole party, the closed door with the fewest total steps from your characters (ties: the lowest hex). A character's progress counts until it is "at the door", within its usual move `m` of the door hex, and not beyond.
   - **A `LootX` objective, no enemy on the board:** progress is toward the nearest loot token, and a token picked up counts as a goal reached.
2. **Opening a door is its own step.**
   - It is worth `v`, a round of the party's time, only when every character is at the door; otherwise nothing. So the advice brings the party together first.
   - Of the characters at the door, the one who acts first this round should open it, so the others can act before the new monsters that come later in the round. The text says so: "Open the door at (8,3) with the Beast Tyrant (initiative 23): new monsters act this round, any below 23 right after it."
   - In the party plan (§3v), opening the door counts only for the first of the party to act this round, so the plan gives the door to that character ([decision 2 for you](#decisions-for-you)).
3. **The rounds a reach objective needs** (`R`) are the most any assigned character needs (its steps ÷ `m`, rounded up). The win chance gains a reach need: the party's stamina against those rounds.
4. **Song of Speed and the song slot:** as Step 4 items 19 and 20.
   - Song of Speed is worth 1 hex for each covered ally's move still to come, this round and next, at `v / m`.
   - The slot is worth one round of the song in her hand it lets her keep.
5. **The long rest** moves to §3r.
6. **The tile** shows the `progress` figure (Step 4 item 22) in hexes: "3 hexes closer", or "opens the door".

**How it is priced.**

| What | Worth | Goes into |
|---|---|---|
| Progress toward your goal hex (reach objective) | `v / m` for each hex gained on the assigned path | progress |
| Progress toward the door, no enemy in view | `v / m` for each hex, until within `m` of the door | progress |
| Opening the door, everyone at it | `v` | progress |
| A loot token for `LootX` | `v` for each token; `v / m` for each hex toward the nearest, no enemy in view | progress |
| Song of Speed in an empty room | 1 hex for each covered ally's move still to come, this round and next, at `v / m` | progress |
| The song slot in an empty room | one round of the song in her hand it lets her keep (§3g) | `nextRound` |

**Build plan.**
- **S1. `Progress`** (new, `Advisor/Progress.cs`) finds the targets of decision 1. The assignment is tried every way: at most 8 hexes and 4 characters. Tests:
  - two characters and two goal hexes: each takes its own
  - a character on its goal stays
  - with no goal, the door with the fewest total steps
  - a character within `m` of the door gains nothing more
- **S2. The door step** (decision 2).
  - Tests: a move onto the door with one character far away is worth nothing; with everyone at the door, `v`; the text names the opener rule.
- **S3. The reach need** in `ObjectiveModel` and `WinChance`, and `R` from it.
  - Test: characters 5, 7, 3 and 9 hexes away with `m = 3` need 3 rounds.
- **S4. Song of Speed and S5. the song slot,** as Step 4 items 19 and 20, with their tests.
- **S6. Loot for `LootX`.**
  - Test: with no enemy in view, a move to the nearest token beats staying.
- **S7. Text and wire,** as Step 4 item 22: `progress` on `LivePlay` and `AdvicePlay`, the zod schema, the golden fixture and `docs/overlay-protocol.md`.

**Measured before it ships.**
- Round 3 of the 2026-11-25 journal, all four characters printed: they move toward the door together, Song of Speed stays up, and Melody and Harmony is worth more than 0.
- The 2026-11-24 scenario, whose five goal hexes show from round 8: progress toward them.
- Turns and Ask p95 within +10%, card choices at or under 3 s.

**What it leaves out.** What's behind a door. Doors while monsters are in view. Loot for gold. A door the scenario opens by itself. A token picked up from a distance by a Loot action.

**As built (2026-12-17).** The empty room is priced at card choice and during a turn. Code: `Advisor/Progress/` (`ProgressSetup` picks where each character is heading, `ProgressGoals` measures the way, `Walking` adds the loot token and Song of Speed). A play carries two new fields to the tile, `progress` and `opensDoor`, and the tile says "3 hexes closer" or "opens the door". The win chance now counts a reach objective: it needs as many rounds as the character furthest from their goal.

Where it departs from the design:

1. **Opening the door early.**
   - *Design:* worth `v` only with everyone at it, "otherwise nothing".
   - *Built:* otherwise a little less than nothing, the worth of half a hex.
   - *Why:* at exactly nothing, a play that opens the door early ties with one that stays, and the tie could go to opening it.
2. **What the door line says.**
   - *Design:* "Open the door at (8,3) with the Beast Tyrant (initiative 23): new monsters act this round, any below 23 right after it."
   - *Built:* "Open the door at (8,3): new monsters act this round, those faster than you right after your turn."
   - *Why:* each character is advised on their own, so one character's advice can't pick another to open it. Choosing the opener across the party is §3v's job.
3. **The usual move `m`.**
   - *Design (§3i):* the mean Move of the move halves in hand, never below 2.
   - *Built:* the middle value (median) of each card's best move, never below 2, over the hand, the cards played this round and the discard pile.
   - *Why:* a figure from the hand alone swings as the hand empties, and the rounds a goal needs swing with it. One large move card would also pull a mean up.
4. **The song slot.** As designed: one round of the song in the Soothsinger's hand that the slot lets them sing. This needed a change for empty rooms. §3g's formula takes the lesser of the song already up and the song in hand, and that gave 0, because Song of Speed does nothing against the enemies last seen.
5. **Wording for a turn that only walks.** Not in the design. "Trades the most health: 0 damage, 0 kills, …" now reads "Best on the way: opens the door, …".
6. **Monsters that never come to you** (added 2026-12-17, found by §3x's self-play).
   - *Design:* the walk is only for a room with no enemy in view.
   - *Built:* it is also for a room where no enemy in view can come to the party: each is asleep, or of a kind whose move is 0 (Ancient Artillery, Deep Terrors, Siege Cannons). Each character heads for the nearest of them. A reach objective still comes first. A song of speed counts for this walk too.
     - *Where the walk ends.* To a sleeper, beside it, which is what wakes it. To a kind that never moves, a usual move plus a usual attack range short of it (both the median over the character's cards, as `m` is), since it shoots already. Ending beside an artillery paid a ranged character to walk up to something they could already shoot, and paid a move-and-attack twice.
     - *Why two ends.* I first stopped both short. Standing a move short of a sleeping Elite Drake costs nothing, while attacking it wakes it, which costs the damage it then does; so the advice never went in, and 13808's first room went from 11 wins in 20 self-play episodes to 2. Paying the walk up to the sleeper's side brings it back.
   - *Why:* such a monster counted as "in view" switched the walk off, and nothing else drew the party to it. With only sleeping drakes or two far artillery left, the advice was to stand still, for as many rounds as the scenario lasted. Your 2026-11-21 journal 13808 has both.

**Measured** on your 2026-11-25 journal at its last line, the round 3 card choice with no enemy in view. The goal hexes are not yet revealed there, so it is the door case.
- The Plagueherald's best pairs open the door at (3,8). The other three are already within their move of it, so they have no hexes to gain.
- Song of Speed stays up. Melody and Harmony is worth 0.75 (0 before the change in point 4), and the Soothsinger's best play is now a short rest, then Melody and Harmony.
- The 2026-11-24 scenario with five goal hexes from round 8 is not among your saved journals, so goal hexes are checked by tests only.

**One pinned test changed.** `FirstPlayCasesRealTests` held that no best pair in that round loses a card. It now lets the Soothsinger lose Melody and Harmony for the song slot, which this design asks for, and still holds that Song of Speed stays up and that nothing else is lost.

**What changed on your journals.** The first play changed in 13 of 258 character choices, all of them in rooms with no enemy. Most are loot rounds of 2026-11-21: those journals have no loot positions, so the advice heads for the door, one door for the whole party. So a character can be sent the long way when another door is nearer to them alone.

**Speed,** two alternating runs of the builds before and after: turns at p95 189 and 176 ms against 185 and 181; "What next?" during a turn 207 and 198 ms against 211 and 193. Card choice, one run each over 72 asks: p95 2.95 s against 2.97 (median 613 ms against 628). All inside the limits.

**To watch when you play.** At card choice more than one character could be told to open the same door. Give it to the one who acts first.

---

### 3t. The turn's loose ends (designed 2026-11-28; built 2026-12-09; not yet checked in the game)

**Why.** Two gaps in turn advice:
- **The second half is planned on one board,** the one where the first half's likelier outcome stands: a kill when one is more likely than not, never both outcomes. So a turn that can change its target after a kill or a miss is valued a little low (§3j decision 2, and "What it leaves out").
- **Asking between the halves misses a shield the first half gave** (the Ask tile's open item): the live line has no shields.

**Decisions.**
1. **Two outcomes for a first half that may kill.**
   - When the first half leaves a monster dead with a chance from 0.2 to 0.8, the second half is searched on both boards, each weighted by its chance. The lead's value is the first half plus the weighted best second halves.
   - This applies to the 4 best first halves by benefit; the rest stay as today.
   - Turns only: F10 during your turn, and recorded turns. Card choice keeps one board, for time.
2. **The first half's shield.** Between the halves, the shield and retaliate the first half gave this round are read from that half (`RecordedHalfExtractor` knows which it was) and put on the state, so the second half's advice counts them.

**Build plan.**
- **T1. Two-outcome second halves,** in `TurnSearch.Weigh`.
  - Test: a first half that kills one monster half the time, then a ranged second half that can hit either of two monsters, is worth the average of both best second halves, more than today's figure.
- **T2. The first half's shield,** in `LiveAdvisor.SecondHalf`.
  - Test: after a first half with Shield 2 on yourself, the damage still to take on the second half's advice counts the shield.

**Measured before it ships.** Turn p95 within +20%; if not, 2 first halves instead of 4. The top turns that change.

**What it leaves out.** More than two outcomes (damage on a survivor stays at its expected value). Card choice.

**As built (2026-12-09; not in an installer, not yet checked in the game; no code-reviewer run).** T1 and T2 are built, with tests.
- *T1:* `Advisor/SecondHalfOutcomes.cs` (which monster is in doubt, and what the other outcome is worth), `HypotheticalBoard.Settled` (the board with that monster put back alive or taken off), and `TurnSearch` (`Surveyor`, `Weigh` and `Complete`) and `GreedyTurn.Play`, which add the amount to a turn's score and show it as `TurnOption.Outcomes`. `TurnAdvisor.For` asks for it on turns; card choice doesn't.
- *T2:* `RecordedHalf.Shielded` reads the shields the half gave, `TurnState.WithOpeningShields` puts them on the state, and `LiveAdvisor.SecondHalf` does that before it ranks the second half.
- *Tests:* 16 for T1 (`SecondHalfOutcomesTests`: settling a monster, the edges of the 0.2 to 0.8 range, two in doubt, and four whole-turn searches with the flag off, at an even chance, at three in four and at certainty) and 5 for T2 (3 in `RecordedHalvesTests`, 2 in `LiveAdvisorTests`). The whole solution: 3,038 pass, 0 fail, 7 skip (they need `GHCOACH_BENCHMARKS` or a journal that isn't set).

*Changes from the design:*

1. *Retaliate isn't carried between the halves.*
   - *The design* (decision 2): "the shield and retaliate the first half gave this round are read from that half … and put on the state".
   - *Built:* the shield only.
   - *Why:* a card's own Retaliate is one of the effects a whole turn names as not counted (`NoteUnpriced`), so there is no figure for a second half to add to. Counting it only when you ask between the halves would make the same card worth a different amount depending on when you ask. It stays uncounted, in both.
2. *The shield is read from the game's events, not worked out from the play.*
   - *The design:* "read from that half (`RecordedHalfExtractor` knows which it was)".
   - *Built:* the half's own shield events (`SEventAbilityTargeting`, shield, `ApplyToActor`, with the class and the strength), summed per class. A shield from another card or a monster is left out.
   - *Why:* the journal records what the game gave each figure, so nothing is worked out again from the card.
   - *A limit:* the events name the class, not the figure, so a shield a play gives a summon is counted for its class and not put on the summon (`BoardFigure.Shield`, §3n).
3. *The two outcomes are added as a difference, and the greedy turn gets it too.*
   - *The design:* "The lead's value is the first half plus the weighted best second halves", for the 4 best first halves.
   - *Built:* the same value, written as the likelier board's value plus (the other board's chance × (the best second half there − the best on the likelier board)). It is the weighted mix, with one search more per first half. The turn the search compares against, the greedy one, gets its own amount.
   - *Why:* the likelier board is searched already. The greedy turn is added so that the two are weighed alike. Otherwise a searched turn would beat it by the amount alone.
4. *One monster is settled, not each.*
   - *The design:* "when the first half leaves a monster dead with a chance from 0.2 to 0.8, the second half is searched on both boards", and "more than two outcomes" is left out.
   - *Built:* with two or more monsters in doubt, only the one nearest an even chance is settled both ways. The others stay at their likelier outcome.
   - *Why:* each one more doubles the boards (four for two), and the design keeps to two.
5. *Only the score has the other board; the text is for the likelier one.*
   - *The design* doesn't say.
   - *Built:* the turn's text and its second half are for the board the first half shows. What the second half does on the other board is only in the score (`Outcomes`).
   - *Why:* the player sees the draw before the second half. A text for the other board would be a second answer, shown before the player knows which applies.

*Measured* on the 12 saved journals, 3 runs of the build before it and of this one, alternating:
- *What changes:* 1 of 148 recorded turns changes its top play: the Plagueherald in round 10 of the 2026-11-21 game (journal 13808) now attacks with card 300's top half and skips card 292's bottom, where it was the other way round. 3 top scores change, by +0.160 (the Beast Tyrant, round 13 of the map game), +0.477 (that Plagueherald turn) and +0.257 (the Plagueherald, round 7 of 13808); none falls. The 168 card choices don't change, and 1 of the 60 Ask moments changes its top play.
- *Time:* turn p95 is 196 ms before and 195 after (the fastest of three runs for each moment), and the runs' own p95s are 206 to 234 before and 206 to 259 after. That is inside the design's +20%, so the 4 first halves stay. The Ask p95 reads +8% (fastest of three) to +30% (the median run): its p95 is the third slowest of 60 moments, and that one is journal 13808's, at or under about 650 ms before and 815 to 849 after. Every Ask total is within ±6%. If 200 ms on a moment like that matters, `SecondHalfOutcomes.FirstHalves` goes from 4 to 2, which is the design's own fallback.
- *Not measured:* T2. The bench asks at the card selection, never between the halves, so its answers don't change (checked: all 60 are the same). Its 5 tests are all the evidence there is, and it will show at your next F10 after a first half that gave a shield.

*What it leaves out, besides the design's:* a second monster in doubt, a card's retaliate, and a shield on a summon's figure.

### 3y. The party's own moves onto traps and hazardous terrain (designed 2026-12-03; built the same day, see "As built" at its end)

**Why.** After the trap-card fix you asked for "pricing for the party's own moves onto traps". Part C charges a push of a monster for every trap and hazard on its way (§3j C3). A move of your own is charged for none. `Reach.Of` lets a walk end on, or cross, a trap or hazardous terrain, and nothing counts what that does, so the advice walks a character over a trap for free, and can't tell a way round it from a way through it.
- *It happens.* In the saved journals a trap went off 7 times. `ActionActor` of that event, which I read as the figure that entered the trap, was a party figure 6 times: the Beast Tyrant for 3 and for 7, the Summoner 7, the Bear 7, the Plagueherald 3 and the Soothsinger 3. The seventh was a Bandit Guard, 7. The journal doesn't say whether a move of the figure's own or a push did it, so 6 is the most own moves there can be. About 4% of the recorded turns (6 of 148) hold one at most.
- *It is large.* An unlaid trap does 2 to 9 by scenario level (8 at level 6, hazardous terrain 4), and a laid one its card's damage (3 in the saved games).

**What the game does** (`CAbilityMove.cs`, `CObjectTrap.cs`, `CObjectHazardousTerrain.cs`, `CPlayerActor.cs`, cited by line only):
1. *A walk sets off every trap and hazard it enters, a jump only the one it lands on, a flight none.* Each tile a walk enters activates the props on it (`CAbilityMove.cs:754-788`; `CheckProps`, `:1131-1171`, for a figure it carries). A jump and a flight skip that (`:754`), and a jump's landing tile activates its props when the move ends (`:1502-1505`, `m_Jump && !m_Fly`). A trap does nothing to a flyer (`CObjectTrap.cs:357-373`), and hazardous terrain nothing to a flyer or to a figure that ignores it (`CObjectHazardousTerrain.cs:83-87`). The hex a move starts on goes off for nobody.
2. *What goes off.* A trap puts its conditions on, then does its damage, with no shield; its damage is its own when somebody laid it and the scenario level's otherwise; it is used up (`CObjectTrap.cs:195-197`, `:241-287`; `CObjectProp.cs:376-382`) and its blast also reaches the figures around it (`:300-342`). Hazardous terrain does the level's damage every time it is entered and stays (`CObjectHazardousTerrain.cs:57`, `:82-116`).
3. *A character can pay a card instead.* Both ask the game whether the player avoids the damage (`checkIfPlayerCanAvoidDamage: true`, `CObjectTrap.cs:286`, `CObjectHazardousTerrain.cs:103`). That is the rule D1 prices for retaliate.
4. *Some ground ends the move.* For a character or the companion, a trap or hazard that would hurt it pauses the walk. One that would kill it (its health, after what the walk has already cost it, is no more than the damage), or a trap with Stun, Immobilize or Sleep, cancels the move, which ends there once the prop has gone off (`CAbilityMove.cs:756-781`, `:1139-1165`, `:481-485`, `:787`).
5. *The way.* The game's own path first avoids every trap except one on the destination, and every hazard (unless ignored) except one on the destination. When there is no such path, or it costs more than the move has left, it takes the cheapest path through them (`CAbilityMove.cs:1195-1202`; the list of what it avoids is `CPlayerActor.cs:333-359`). The player can click waypoints instead, and each leg between them takes the cheapest path, trap or not (`CAbilityMove.cs:1234-1253`). So a way round is the game's own choice whenever one fits in the move, and the way through the fewest traps is the player's to set when none does.
6. *Ignoring hazardous terrain* comes from a move bonus (`CAbilityMove.cs:288`, `:369-371`, `:441-443`). In the export only two cards carry it, both items (Magma Waders and Drakescale Boots), so it waits for §3p.

**What the advisor does today.** `Reach.Of` (`Advisor/Reach.cs`) lists each hex a move can end on, with the cost of the cheapest path, and never looks at what is on the way. `TurnState.GroundAt(figure, hex)` already says what entering a hex does (a trap not used up, with what the map line says or the level's damage; hazardous terrain; null for a flyer), and only pushes ask it (`PushHexes.cs:51`, `PushChoices.cs:46`, through `GroundOnWay`). A summon's own turn is the monster AI's, whose map already counts a trap or hazard as damaging to a non-flyer (`MonsterMap.cs:77`).

**Decisions** (recommended; not agreed yet).
1. *Price the way with the least damage that fits the move.* For each end hex, among the walks that cost no more than the move, take the one that sets off the least damage; a tie goes to fewer traps, then to fewer points. That is the game's own way when a clean one fits (game fact 5), and the best the player can set when none does. A jump pays only for its landing hex, and a flight nothing.
2. *Health at 1:1, as retaliate is.* The damage comes off the score like a retaliate (`GreedyTurn.Benefit` and `Finish`, `GreedyTurn.cs:375` and `:786`), and lowers the character's health on the board for the rest of the turn, so a later heal counts what the trap took and D1's chance starts from the health the attacks start with.
3. *Damage that would exhaust costs one card, not health.* When the damage is at least the character's health, the character loses a card to avoid it (game fact 3), keeps its health, and the score takes the price of one lost card (§3i item 16, `StaminaPrice`) in place of the health. D1 charges retaliate its capped health and the chance of exhaustion times a card, because retaliate is a chance. A trap's damage is a known number, so the card is charged alone. A non-lethal trap stays health: a card may be worth less than the health in some turns, but Step 3 prices a card at stamina alone, and with the scenario short of cards that is 0, which would make every trap free.
4. *Ground that kills or stops ends the move.* A hex whose damage would take the character's health (less what the walk has taken already) to 0 or below, and a trap with Stun, Immobilize or Sleep, can be ended on but not passed, as a closed door is in `PathCosts`.
5. *A trap you spring is used up.* It joins `Live.SprungTraps` for the rest of the turn: a second move in the same half, the second half, the commands' look-ahead and the monsters' reply all see it gone (`SituationBuilder.cs:121-128` turns it into floor). Hazardous terrain stays.
6. *Conditions a trap gives* go on the character the way a card's own do: `PlayValues.Inflict` puts them on (Poison and Curse are priced for the party, the others are named as not counted), and an Immobilize or a Stun stops its later moves, which `Reach` already reads. The rest of a stunned turn is not played out.
7. *A summon you command is charged too,* from its own health: it can't pay a card. `SummonWear.Struck(damage, 1, health)` takes the damage, so a summon that a trap kills deals nothing after it, and what it loses is health lost. A summon whose stat card says `Flying` (`SummonTurn.cs:53`) is never charged.
8. *Hazard-ignoring waits for items.* The actor carries a flag, false until §3p reads items.
9. *A trap's blast on the figures around it is not counted,* and the step says so, as a push does (`PlayValues.cs:122`).

**Build plan.** Tests come first in each part, in the style of `GroundRulesTests` and `PushPlaysTests`; boards are hand-made, with a corridor (see `CorridorWithATrap` in `LiveAdvisorTests`) and a room with a way round.

- **O1. The way, in `Reach`.**
  - `MoveEnd(Hex, Cost)` gains `GroundOnWay? Way`, the traps and hazards on the priced way in the order entered (`GroundOnWay` is internal: declare the property `internal`). `Cost` stays the cheapest path's, as now.
  - `GroundOnWay`'s `Survived(health)` and `TrapsSetOffBy(health)` are the stop rule of decision 4, as for pushes (`CAbilityPush.cs:425-450`).
  - A walk with no trap or hazard within the move's points (check the hexes `PathCosts` reached) runs as it does today, so the cost is zero on most boards. Otherwise a layered pass over the reached hexes: `least[points][hex]` is the least damage over walks that spend exactly `points`, built from `least[points - step][neighbour]` plus what entering the hex does, with the same edge rules as `PathCosts` (walls, `CanEnter`, difficult terrain costs 2). A hex that stops the move is entered but never left. Take, for each end hex, the points with the least damage (ties: fewer traps, then fewer points) and read the way back through the parents.
  - The call to `GroundAt` is made once per hex that holds a trap or hazard, with the actor's own index; a figure that flies by its stat card makes the whole pass unnecessary. `GroundHit` with 0 damage and no conditions is nothing, so `GroundRules.None` leaves every end as today.
  - `GroundRules.Flies` also reads `rules.Summons` (`Raw.Bool("Flying")`), so a flying summon is never charged.
  - Tests:
    1. A one-hex-wide corridor with a trap in it: the end beyond it carries the trap's damage (3 from the map line), the hex before it none. Without an entry on the map line it is the level's (7); with `GroundRules.None` every end, its cost and no ground are exactly what `Reach` gave before.
    2. A room with a way round that fits the move: the end beyond carries 0 and no trap. One point short of the way round, it carries the trap's damage and the straight way's cost.
    3. Two traps in a line: their damage adds; with one in `SprungTraps` only the other counts.
    4. A flight sets off nothing. A jump over a trap sets off nothing and one that lands on it sets it off. A flying summon is never charged.
    5. Hazardous terrain does the level's hazard damage at each entry and is never used up. With the actor's ignore flag set it does none.
    6. With health 3 and a trap of 3 in a corridor, the trap's hex is an end and the hex beyond it isn't; with health 4 it is. With two traps of 2 and health 3, the second is where the move ends. A trap with Immobilize ends the move there, one with Poison doesn't.
- **O2. The step and the state, in `LegalPlays` and `TurnState`.**
  - `MoveStep(To, Cost)` gains `Way`. `LegalPlays.Choices` builds the next state with a new `TurnState.Walked(end)` in place of `MovedTo(end.Hex)`: the actor on the end hex, the traps of the way in `Live.SprungTraps`, its health lowered by the damage unless that would exhaust it (then unchanged), and the conditions of the traps on it.
  - Tests: two moves in one half over the same trap set it off once; after a trap that immobilizes, the half's next move can only stay; after a trap of 2 on 5 health, a heal of 2 on yourself counts 2.
- **O3. The price, in `PlayValues`.**
  - `case MoveStep move` prices `move.Way` as `Move` does a push's: the damage, `Inflict` for each trap's conditions on the actor, "Trap blast" for a trap with an adjacent range. `PlayValue` gains `GroundTaken` (health lost: 0 when it would exhaust) and `GroundCards` (cards lost to avoid it), `WalkSprung` (the hexes), and `RetaliateTaken` is capped at the health left after `GroundTaken`.
  - A summon takes `wear.Struck(damage, 1, health)`; the health lost goes to `GroundTaken`, and `Share()` for the rest of the play follows the new wear.
  - `GreedyTurn.Benefit` and `Retaliated` count `GroundTaken` with the retaliate (cap: the health the turn started with), and the turn's `Finish` takes `GroundCards` times the price of one lost card. D1's chance of exhausting starts from the health after the ground damage.
  - `HypotheticalBoard.Made` puts the lowered health and `WalkSprung` on the board it leaves.
  - Tests:
    1. A play of Move 3 onto a trap of 3 and then an attack: `GroundTaken` is 3 and the benefit is lower by exactly 3 than the same play with no trap.
    2. On 3 health: `GroundTaken` is 0, `GroundCards` is 1, and the turn's score is lower by the price of a card (with the price set to 0.9, 0.9).
    3. Retaliate 3 after a trap of 2 on 4 health: D1 sees 2 health left and charges a card.
    4. A summon with 2 health walking onto a trap of 3: the wear is gone, and the attack after the move counts 0.
    5. A trap that poisons: `Inflicted` holds Poison on the actor and `ConditionPricing` charges it.
    6. `HypotheticalBoard.Next`: the actor's health and `SprungTraps` are as O2, and the monsters' reply board has floor where the trap was.
- **O4. The words, in `GreedyTurn.Describe`.** `move to (4,5)` is followed by `OnTheWay(way)`, the same text a push has: "move to (4,5) through a trap (3)", "through 2 traps (6)", "through hazardous terrain (4)". When the walk costs a card: "move to (4,5) through a trap (7), which costs a card: it would take all your health". The sentence of `PlayWhy` and the wire are unchanged. Tests: `PlayText`/`GreedyTurn` text for each of those, and for a way with no ground (no addition).
- **O5. End to end.** `LiveAdvisor.Ask` in the trap corridor with a monster beyond the trap: an attack worth 2 there, against a trap of 3, stays put; worth 5, it crosses and the step says "through a trap (3)".

**Measured before it ships,** as in §3i, on the 12 journals, against a build made just before it:
- Every test green, the real-export tests included (`GHCOACH_EXPORT_DIR` set; they skip silently with no export). No errors on the recorded turns, card choices and Ask moments (148, 168 and 60 at the last count).
- **Nothing changes where there is no ground.** Every turn, card choice and Ask moment whose board has no unsprung trap and no hazardous terrain within the movement of any card in play must give the same top play, score and text as the build before. Count them, and any difference is a fault.
- **Where there is ground, only plays that cross it fall.** Count the top turns that change, and print the six largest score drops: each must name a trap or hazard on the old top play's way.
- **The recorded cases.** For each recorded half that moved onto or across a trap the journal shows going off that turn (the 6 above, as far as they are own moves), the damage charged equals the journal's `Damage`. List the ones that don't match, and say whether a push or a summon's own turn did it.
- **The recorded plays are still legal.** `RecordedHalvesRealTests` still finds every recorded play; a miss means the stop rule or the way is wrong, and is printed.
- **Speed,** as each moment runs in the app, each moment's median over alternating Release runs: turns, card choices and Ask moments each within +5% at p95, and `CardSelectionRealTests`' 3 s check still passing alone (it had 2.7 to 2.9 s on a quiet machine, so this step may not add more than about 3%). Report how many `Reach` calls ran the pass for ground. If the gate fails, cache a `Reach` result by actor hex, move points, jump and fly, the figures' hexes, the sprung traps and the actor's health, as `ExposureCache` keys its forecasts.
- Print the printed cases and ship only if they read as right.

**Order.** After §3i Step 3 and D1 (row 4a of the table above): decision 3 needs Step 3's price of a lost card, and without it a walk onto a lethal trap would cost nothing. Before §3n, since later steps are measured on top of it.

**What it leaves out.**
- *A trap's blast* on the figures around it (decision 9).
- *The AI's moves.* A summon's own turn, and the monsters', are the monster AI's. The AI port counts a trap or hazard as damaging to a non-flyer when it picks a way (`MonsterMap.cs:77`), but whether `OpeningSummons` charges a summon for the ground it does walk over is not checked here.
- *Items that ignore hazardous terrain,* until §3p; until then a character wearing them is charged for hazards it would not take.
- *The rest of a stunned turn,* and Sleep.
- *Paying a card for damage that would not exhaust,* which a player may choose; it stays health (decision 3).
- *Telling you to click waypoints.* When the priced way is not the game's own, which takes the cheapest path through the traps, the step names the damage and not the route.
- *The health a trap took in next round's forecast,* beyond the lowered figure on the board, as for retaliate.
- *A condition on a trap in a scenario:* none of the saved journals has one, so the Stun, Immobilize and Sleep stop rule comes from the code and has no recorded case.

**As built (2026-12-03).** O1 to O5 are built, with Step 3 items 16 and 17 and D1 first ("Step 3 and D1, as built" in [phase-3-plan.md](phase-3-plan.md)). It is in no installer and has not been played. Each departure, with what the design said, what was built and why:
- *The way (O1).* As designed: `MoveEnd` carries `Way`, `ReachGround` (new, `Advisor/ReachGround.cs`) runs the layered pass over (points, hex) only when a trap or hazard that does anything lies in the hexes the move reaches, the least damage wins, then fewer traps, then fewer points, and a hex that takes the rest of the health or holds the figure (Stun, Immobilize, Sleep on a trap) is entered but never left. A jump's way is the hex it lands on, a flight's nothing. What differs: the pass is a file of its own and not part of `Reach`, since `Reach` would have passed 150 lines; `GroundHit` with no damage and no condition counts as nothing (design as written); `GroundRules.From` also reads `rules.Summons` `Flying`.
- *The flag for hazard-ignoring (decision 8).* The design said "the actor carries a flag, false until §3p". Built: `TurnState.IgnoresHazards` and `WithIgnoresHazards`, which `GroundAt` reads for the acting figure only. Nothing sets it.
- *Conditions on the board (decision 6).* The design put a trap's conditions on the character through `PlayValues.Inflict`, which prices Poison and Curse and names the others as not counted. That is built, and a second thing too: `PlayValue.WalkConditions` holds every condition the walk's traps put on it, priced or not, and `HypotheticalBoard` puts them on the board the play leaves. Without it a trap that immobilizes would stop the rest of its own half (`TurnState.Walked`) and not the half after it.
- *Cards for ground are cards (decision 3).* The design charged `GroundCards × the price of one lost card`. Built: the cards are counted with the turn's lost halves and priced together, `state.Stamina.Of(lost halves + ground cards)`, since both come out of the same piles and two cards cost what `Of(2)` says, not twice `Of(1)`. `TurnOption.CardsLost` includes them (so a tie goes against the turn that pays one), `LiveAdvisor` reads that count for `StaminaTurns`, and so `StaminaWorth` and the sentence in `PlayWhy` include them. `Benefit` also takes the price of a ground card off (the design had it count only `GroundTaken`), so the half that crosses a lethal trap is not chosen over the half that does not before the turn is scored.
- *A summon (decision 7).* As designed through `SummonWear.Struck(damage, 1, health)`; a summon's health on the board is not lowered by it (the wear is what says what it lost, as for retaliate), where the design said the board's health goes down for the rest of the turn. A character's does.
- *`RetaliateTaken`* is capped at the health left after the ground, never below 1 for a character that is not exhausted; the design said "the health left after `GroundTaken`".
- *A heal after a walk* makes up what the walk took (`Mend` is told what the ground took), which is the design's O2 test: after a trap of 2 on 7 of 8 health, a heal of 2 counts 2.
- *The words (O4).* As designed, "move to (2,0) through a trap (3)", "through 2 traps (6)", "through hazardous terrain (4)", and for a character "which costs a card: it would take all your health". A summon's step does not say the last, since it pays no card.
- *Tests.* `ReachGroundTests` (21 cases: corridor, way round and one point short of it, two traps and one gone, flight, jump, a stat-card flyer, hazard and the ignore flag, health 3 and 4, two traps that together take the health, Immobilize, Stun, Sleep and Poison, health not in the line, staying put), `OwnMoveGroundTests` (18: the state a walk leaves, one trap set off once, an immobilizing trap, the heal, the price against the same play without a trap, 3 health costing a card and no health, the score lower by 0.9 with the price at 0.9, retaliate after a trap, a summon that a trap kills, Poison, the board left, and the words) and `LiveAdvisorTests` (the end-to-end pair: an attack worth 2 beyond a trap of 3 stays put, one worth 5 crosses and says "move to (3,0) through a trap (3)"). Every Engine test is green: 2368 run, 7 skipped, none failed, the two real-journal timing checks left out (below).
- *Measured on the 12 journals, against the same build with ground pricing switched off* (the build with Step 3 and D1 only):
  - **No errors** on the recorded turns, card choices and Ask moments (148, 168 and 60).
  - **Where there is no ground nothing changes.** 10 of 148 top turns changed, 3 of 168 card choices (one of them listed twice) and 4 of 60 Ask moments; all of them are in the five journals that have traps on the map (1712, map, 13808, 29868 and 36792), and none in the seven that have none. In the five, 138 of 148 turns are exactly as before, scores included.
  - **Where there is ground, plays that cross it fall.** The six largest drops: 13808 round 7, Beast Tyrant, 1.37 below zero to 6.70 below; 29868 round 2, Beast Tyrant, the same play now "through a trap (3)" and exactly 3.0 lower; 29868 round 1, Summoner, 3.73 to 1.82; map round 1, Beast Tyrant, 8.47 to 6.89 below (**its score rose**, which a price cannot do to one play: the old top play moved a commanded summon to (4,12), and under the pricing the turn that keeps it put scores better than the old top did. I read it as the greedy pick of the commanded summon changing, which chooses by what each play does and not by the turn's score; I have not traced it); map round 2, Summoner, 13.68 to 15.01 below; 29868 round 2, Soothsinger, 1.38 to 0.43. **Only the second is traced:** its play is still in the list and carries the trap's 3. For the others the old top play is no longer among the options the search keeps (14), so the check "each names a trap on the old play's way" could not be made; they are in journals with traps, and that is all that is known.
  - **The recorded cases.** The journals show a trap going off 7 times. Two have no map line before them (journals from before the map was written), one is a Bandit Guard (not the party), three happened in a half in which the figure did not move (a push or another figure's play set the trap off, or the half the journal's order puts it in is not the one), and one is an own move: journal 29868 round 2, the Plagueherald from (8,20) to (10,16), cost 4, which the way prices at 3, the journal's own 3. So one own move is checked, and it matches. `RecordedHalvesRealTests` still finds every recorded play (it is in the 2368 above).
  - **Speed,** the harness's own run of each moment, two runs of each build alternating, the p95 of the two runs together, build before against this one: turns 798 ms against 805 (+0.9%), card choices 3530 against 3641 (+3.1%), Ask moments 1010 against 931 (−7.8%). Each is inside the +5% gate; the card choices are the closest, and the 3% the design allowed this step is used up. **A second measurement later the same day (two alternating runs of each build, same machine, CPU 15 to 25% busy) read differently for the card choices' p95:** 3,720 and 3,738 ms against 3,389 and 3,448 for the build with ground pricing off (+9.8% and +8.4%), while the medians were lower (479 and 516 against 525 and 538) and the total over all 168 choices was +1.1% (192.1 s against 190.1 s). Turns' p95 read +2.3% and +6.2%, Ask moments' −4.7% and −16%. The p95 here is the 160th of 168 choices, a single time-limited hand (map round 14, Plagueherald, 8 pairs: 3,758 against 3,418 ms), and the slowest hands moved both ways (journal 1712 round 1 Beast Tyrant +1.6 s, round 2 Beast Tyrant −0.9 s), so the p95 is the least steady of the figures. Read together: no slowdown beyond about 1% in total, but by the p95 alone the card choices are **inside the 10% limit of §3i's gates and outside the 5% this step was held to**; a quiet-machine run is still needed. The same day `CardSelectionRealTests` run alone in Debug gave p95 4,710 ms (median 720), and the turn check passed alone at p95 2,128 ms. **`CardSelectionRealTests`' 3 s check fails today, and fails for the build before as well:** the harness measures 3.3 to 3.7 s at the p95 of the card choices for it, against 2.7 to 2.9 s on the quiet machine the check was set on, so what it would say for this step is not known until it can be run alone on a quiet machine. The same goes for the 3 s check of the Ask moments.
  - **Not counted:** how many `Reach` calls ran the pass for ground (the design asked for it, to decide on a cache); nothing counts them, and the times above are inside the gate without one.
- *What it leaves out* is as designed above, and a first-play check of the trap cases in the game waits for your next test.
