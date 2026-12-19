# Plugin journal format (observed)

> Written 2026-11-19 from five real journals (about 12,000 lines, solo, four characters). The journal is what `src/GhCoach.Bridge` writes while the game runs; the engine reads it with `JournalReader` (`src/GhCoach.Engine/Journal/`).
> It is **not a stable API of the game**: event shapes come from the game's own classes and can change with a patch. The plugin version is on the `start` line.
> Spoiler-safe: no boss, scenario or player names appear here. Class IDs and card IDs are the game's own.
> Related docs: [game-internals.md](game-internals.md) (where each value comes from) · [player-log-format.md](player-log-format.md) (the older text log) · [roadmap.md](roadmap.md).

## 1. Where it lives
| Item | Value |
|---|---|
| File | `BepInEx\GhCoach\journal-<yyyyMMdd-HHmmss>-<pid>.ndjson` on the gaming PC, one file per game launch |
| From the dev PC | `\\REALITYWARP-GAM\BepInEx\GhCoach\`. Open files with read-share enabled; the game is still writing, and the share's directory listing can show 0 bytes for a file that has data |
| Encoding | UTF-8, one JSON object per line (NDJSON) |
| Size | about 0.5–2 MB per 2–3 rounds |
| Writer | a background thread with a bounded queue (10,000 lines). If the queue fills, lines are dropped and counted rather than slowing the game |
| Damage | a crash can cut the last line short; the reader reports it as a bad line and carries on |

Keep real journals in the git-ignored `captures/raw/`. They contain the party's class IDs and the scenario's monsters.

## 2. Line kinds
Every line has `"v":1` (format version) and a `kind`. Readers must ignore kinds they don't know.

| `kind` | Written | Source |
|---|---|---|
| `start` | once, first | the plugin: `{"v":1,"kind":"start","plugin":"0.4.0","t":1763546400123}`. 0.3.0 is the first version that writes the fields of §4 and §4a marked "0.3.0"; 0.4.0 the ones marked "0.4.0" (the `scenario` line, `sharing` and `yours`, and the hexes, pushes and condition names of §5) |
| `scenario` | (0.4.0) once per scenario, right after the phase line that first sees its `ScenarioState` (or announces `StartScenarioEffects`), before that phase's `snapshot` | `{"v":1,"kind":"scenario","campaign":"<RunSessionID>","mode":"Campaign","difficulty":"Normal","scenario":"<ID>","level":3,"online":false}`: which campaign and scenario the lines after it belong to (§6). Any member that can't be read is left out; a journal from before 0.4.0 has none |
| `phase` | each `PhaseManager.SetNextPhase` | `{"phase":"Action","round":3,"t":1763546400123}`; `round` is -1 when no scenario is loaded |
| `event` | each typed event the game logs (`SEventLog.AddEvent`) | `{"t":1763546400123,"data":{"$type":"SEventActorDamaged",...}}`: the whole event, filtered (§6) |
| `snapshot` | right after each `phase` line | the saved `ScenarioState` (§3) |
| `live` | right after each `snapshot` | the running actors (§4) |
| `map` | after a `live` line, only when the revealed map changed or a new scenario started | the revealed hexes, their walls and doors, and the props that matter to movement (§4a; plugin versions after 2026-11-20) |
| `result` | **not written any more.** The plugin version of 2026-11-20 tried to, from postfixes on `Choreographer.WinScenario` and `LoseScenario`, but those methods start a coroutine that sets `IsRestarting` before the postfix runs, so the guard always skipped the line | `{"v":1,"kind":"result","result":"win","round":7,"t":1763546400123}`. Readers still accept it (`win` or `lose`), but how a scenario ended comes from the game's own `SEventActorFinishedScenario` event, whose `ScenarioResult` is `Win`, `Lose` or `Resign` (a quit through the escape menu). That event is in every journal, so older ones have a result too |

**`t`** is the Unix time in milliseconds when the plugin saw the line. It is on `start`, `phase` and `event` lines from plugin 0.2.0; earlier journals and the `snapshot` and `live` lines have none, and readers must treat it as optional. The host measures its lag from it, which is meaningful only when it runs on the same PC as the game (two PCs' clocks differ).

### Phase names seen
`StartScenarioEffects`, `StartRoundEffects`, `SelectAbilityCardsOrLongRest`, `MonsterClassesSelectAbilityCards`, `CheckForInitiativeAdjustments`, `CheckForForgoActionActiveBonuses`, `StartTurn`, `ActionSelection`, `Action`, `EndTurnLoot`, `EndTurn`, `PlayerExhausted`, `EndRound`, `Autosave`.

## 3. `snapshot`: the saved state copy
**Exact at the start of each round, stale in between.** The game refreshes this object only at `SelectAbilityCardsOrLongRest`. In a 194-snapshot run, player health, hands, piles and monster health changed 4 times. Use it for round-start questions (card selection), never for mid-round state. Use `live` for that.

```
{"v":1,"kind":"snapshot","phase":"…","round":3,"level":6,
 "players":[ {class, health, maxHealth, level, tile:[x,y], played, conditions:[{name,rounds}],
              longResting, hand:[ids], selected:[ids], modifierDeck:{available:{card:count}, discarded:{card:count}},
              discard:[ids], lost:[ids]} ],
 "monsters":[ {faction, class, health, maxHealth, level, tile, played, conditions, id, summon} ],
 "heroSummons":[ {class, health, maxHealth, level, tile, played, conditions, id} ],
 "elements":["Inert","Waning",…] }
```
- `selected` is a fixed per-scenario card list, **not** this round's picks (it never changed in a run). Don't use it for the cards played.
- `elements` is indexed in the order Fire, Ice, Air, Earth, Light, Dark, Any.
- Lists are cut at 64 items.

## 4. `live`: the running actors
Read from `ScenarioManager.Scenario`, which the rules engine updates continuously. Health, hands, this round's cards and monster health all change mid-round (checked on a 116-snapshot run).

```
{"v":1,"kind":"live","phase":"…","round":3,"sharing":"yours",
 "players":[ {class, yours, health, maxHealth, level, tile, conditions, longResting, shortRested, items:[[id,"State"],…],
              hand:[ids], round:[ids], modifierDeck:{available:{…}, discarded:{…}}, discard:[ids], lost:[ids],
              active:[ids], activeLost:[ids]} ],
 "monsters":[ {faction, class, health, maxHealth, level, tile, conditions, standee, card, summon, guid} ],
 "heroSummons":[ {class, health, maxHealth, level, tile, conditions, standee} ],
 "elements":{"Fire":"Inert","Ice":"Inert","Air":"Waning",…} }
```
- `sharing` (0.4.0) is whose cards the line lists: `yours` (the default), `all` or `none` (§6). It is also written on the extra live lines of an ally's pick (below).
- `yours` (0.4.0, players) is whether the character is one of yours, whether or not its cards are listed: offline every character, online the ones you control now **and** at the last card choice (the same rule as §6). Once allies' cards can be listed (`sharing` is `all`), "its cards are listed" no longer means "it is yours", so readers use this field when it is there and fall back to the cards only for older lines. The field is left out when the plugin can't tell.
- **An ally's pick (0.4.0):** while `sharing` is `all`, the plugin also writes a live line, with the phase unchanged, when an ally's round cards, hand and piles reach the game (the game copies them to every player's game as the ally picks, `CCharacterClass.ProxySetStartRoundDeckState`). At most one such line every 250 ms, and the latest pick is never lost: a pick inside the interval is written once it has passed. With `yours` or `none`, nothing extra is written.
- `standee` (0.3.0, monsters and hero summons) is the number on the figure's standee, the last tie-break of the turn order (`CActor.cs:662-676`).
- `card` (0.3.0, monsters) is the ability card its class drew this round: the same card ID as the events' monster `CardID`, with an elite class showing its normal variant's. Written **only** after the draw: `CheckForInitiativeAdjustments`, `CheckForForgoActionActiveBonuses`, `StartTurn`, `ActionSelection`, `Action`, `EndTurnLoot`, `EndTurn` and `EndRound`. At every other phase the card is last round's or not drawn yet, so it is left out; a class that has drawn none has no field.
- `items` (0.3.0, players) lists each carried item as `[card ID, state]`, in the game's slot order: head, body, legs, two hands, one hand, small items, quest items. The states are the game's `EItemSlotState` names: `Equipped`, `Useable`, `Selected`, `Locked`, `Consumed`, `Spent`, `Active`. Items lie face up, so they are written for every player. An empty list means none; no field means it couldn't be read.
- `shortRested` (0.3.0, players) is true once the character has short rested this round.
- A player whose cards are hidden (§6) has `handCount`, `roundCount` and `modifierDeckCount` instead of `hand`, `round` and `modifierDeck`, and (0.3.0), after the draw, `initiative`: what the table sees once everyone has chosen. It is 99 for a long rest, else the initiative card's plus any bonus, never below 1 with one (`CPlayerActor.cs:156-196`; cards that grant extra turns aren't covered).
- `round` (cards played this round) fills in during selection and action and empties at turn end.
- `objectives` (plugin versions after 2026-11-20; absent in older journals, which readers must treat as "not known") lists the scenario's win objectives then its lose objectives, as the game's objective panel shows them: **only active, non-hidden ones**. Each has `type` (the game's `EObjectiveType` name, e.g. `KillAllEnemies`, `ReachRound`, `LootX`), `result` (`win` or `lose`), `complete`, `unable`, `optional`, `enoughToWinAlone`, `winsDespiteExhaustion`, and by type:
  - `KillAllEnemies`: `fraction` (0 to 1, three decimals), the bar's fill. **No counts**: how many monsters there are in all (rooms not yet opened, monsters still to spawn) is not public. Absent until the game has counted.
  - `ReachRound`: `reachRound`, `countFromActivation`, `roundActivatedOn`. It is complete at the end of round `reachRound` (plus `roundActivatedOn` when counted from activation).
  - `LootX`, `DestroyXObjects`, `XCharactersDie`: `current` and `target`, the target being the game's list entry for the party's size.
  - `ActorReachPosition`, `AnyActorReachPosition` (plugin builds after 2026-11-22): `current` (how many figures stand on a goal hex, as the game last counted), `target` (the entry for the party's size), and `positions`, the goal hexes as `[[x,y], …]` in tile coordinates. **Only goal hexes on revealed tiles are listed** (an unknown reveal state counts as hidden), so a goal in a room not yet opened is missing until the door opens. Older journals have none of the three.
  - Every other type has the common fields only; `complete` is its progress.
  - Read without calling the game's progress methods, which write state for the kill objectives. The game panel also hides an objective with no text of its own; the plugin cannot tell that without running game code, so a few more may appear than the panel shows.
- `active` (added 2026-11-20, in the 0.2.0 plugin build of that day; the version number didn't change) lists the cards on the board: persistent bonuses, read from `CharacterClass.ActivatedAbilityCards`, and credited to the player whose deck each card belongs to (`ClassID`), not the player whose board it sits on: a card given to an ally, like the Sawbones' Research the Cure, is on the ally's board but missing from its owner's piles and goes to its owner's pile when it ends (seen 2026-11-20). A card whose owner can't be read stays with the player whose board it is on. A card there is in none of `hand`, `round`, `discard` or `lost` until its bonus ends. It is face up, so it is written even when the other players' hands are hidden. `activeLost` is the subset whose played half sends it to the lost pile when the bonus ends (`SelectedAction.CardPile`, or `LastSelectedAction` when none is selected; an unknown one counts as not lost). Items that are active are left out. Journals written before this field have neither list, and readers treat that as none. Not yet checked against a real persistent card: the first run with one will show whether `SelectedAction` is still set while the card is on the board.
- `tile` is the game's array index `[x,y]` (odd-row offset coordinates, see [game-internals.md §4.3](game-internals.md#43-hexes)).
- `faction` is `enemy`, `ally`, `enemy2` or `neutral`. Elite monsters are separate class IDs (`…EliteID`), not a flag.
- The **players list order changes** between snapshots (three different orders in one run). Match players by `class`, never by position.
- A monster is matched across snapshots by its `guid`; journals from before 2026-11-20 have only class and tile (match by class and nearby tile, or use events).
- **Monsters from an unopened room are not in the list** until the door opens (checked once: empty before, three after).

## 4a. `map`: the revealed board
Written for the monster-AI port ([phase-2-plan.md](phase-2-plan.md)). It holds what the game's own line-of-sight and pathing code reads (`ScenarioManager.Tiles` and `PathFinder.Nodes`), nothing else.

```jsonc
{"v":1,"kind":"map","round":3,"width":40,"height":30,"houseRules":"None",
 "hexes":[[x,y,flags,map,map2], …],
 "props":[[x,y,"Trap"], …],
 "loot":[[x,y,"MoneyToken"], …],
 "traps":[[x,y,damage,["Stun", …],adjacentRange], …]}
```
- `traps` (0.3.0) says what each trap on a revealed hex does. `damage` follows the game's own rule (`CObjectTrap.cs:195-211`): 0 for a trap that only gives conditions; its own value when one was set or somebody owns it; else the scenario level's trap damage. The plugin applies the rule from the trap's members and doesn't call the game's `GetTrapDamage`, which writes to the game's log. The conditions go on the figure that springs it; `adjacentRange` is how far around it the trap also reaches (0 for none; what it does there isn't listed). A trap whose damage can't be told, and every trap in an older journal, appears in `props` only.
  - **What a trap does by who made it** (checked in the game's code and in the saved journals). A trap an ability laid does what that ability's card says (`Trap:` in the card: its damage, conditions and adjacent range), whatever the scenario level is. Every other trap does the scenario level's `TrapDamage`. The saved games agree: the 4 traps nobody laid did 7, the table's figure for their level, and the 3 laid ones did 3 each at levels 5, 5 and 6, where the table says 7 and 8. In the one with a placement in the journal (29868) the card is the Archer's 538, which says 3.
  - **Reading it from an older journal.** A card laying a trap logs `SEventAbilityTrap` with `CardID`, `CardType` (`MonsterAbility` or `CharacterAbility`) and a `TrapState` that steps through `CheckForDelayedDrops`, `SelectTrapPosition`, `SpawnTrap` and `TrapDone`. The event has **no hex and no damage** (`Strength` and `TrapTriggeredXP` stay 0). The engine takes the one with `TrapState` `SpawnTrap` and `AbilitySubType` `AbilityComplete` as a trap put on the board, and gives that card's trap to the trap prop that turns up on the next `map` line on a hex the line before already showed (`PlacedTraps`). A trap in a room just revealed, a trap with no placement before it, and a placement whose cards differ are left at the level's damage. A journal that starts after the trap was laid has no placement to read: in the saved 1027 and 36792 the owned trap that went off for 3 was already on the first `map` line.
- `hexes` has one entry per **revealed** hex, with the same `[x,y]` as `tile` in the `live` line. `width` and `height` are the size of the whole array, revealed or not.
- `flags` is a bit set: `1` walkable, `2` blocked, `4` door, `8` door open (set on every ordinary hex too, so read it only when `4` is set), `16` has health (a destructible obstacle), `32` difficult terrain. A wall is the *absence* of adjacency between hexes of different `map` numbers that are not joined by a door, as in the game's `IsTileAdjacent`; there is no wall list.
- `map` and `map2` number the map tiles (rooms) a hex belongs to, counted in order of first appearance **on that line only**, so the numbers can change from one `map` line to the next. A door hex belongs to two map tiles (`map2` is the other), every other hex to one (`map2` is -1).
- `props` lists only the props that change movement or sight: `Door`, `Trap`, `Obstacle`, `PressurePlate`, `Portal`, `TerrainHotCoals`, `TerrainWater`, `TerrainRubble`, `TerrainThorns`.
- `loot` (plugin builds after 2026-11-22; absent in older journals, read as none) lists what is still there to pick up: `MoneyToken`, `Chest`, `GoalChest`, `CarryableQuestItem`, `Resource`, the props the game's own looting step takes. Looting takes a prop off its tile, so a token picked up is gone from the next line. Only the kind is written, never what a chest holds.
- `houseRules` is the game's house-rule flags as text; the AI port needs to know whether `FrosthavenLOS` is on.
- The latest `map` line before a monster's turn is the map for that turn. A line is written when the revealed map differs from the last one written (a room was revealed, a door opened, an obstacle was destroyed, a token was picked up) or when the round number went back, so every scenario starts with one.
- It is written at a phase change, **just after that change's `live` line**. A door opened or a token picked up during a character's half therefore shows in the `map` line right after the `live` line at the next `ActionSelection` (or at `EndTurnLoot`, for a pickup), which is the line that opens the next half. Both are true of such a line: the half that just ended was played across the change, so its map is the one before; and the half that starts on that line is played on the new map. `RecordedHalfExtractor` does both: a `map` line right after the `live` line that closes a half marks that half as one whose board changed, and a `map` line that comes before a half's first event is the half's own board. A change that is only in `loot` is not a change of board for either.
- Honest mode: unrevealed hexes, and the props and loot on them, are never written; if the reveal check can't be made for a hex, it counts as unrevealed.

## 5. `event`: what the game logs
30 event types were seen. The most frequent: `SEventPhase`, `SEventAction`, `SEventAbilityAttack`, `SEventItem`, `SEventAbilityTargeting`, `SEventAbilityMove`, `SEventHand`, `SEventAbilityDamage`, `SEventActor`, `SEventActorDamaged`, `SEventDiscardCard`, `SEventAttackModifier`. The full list is in [game-internals.md §4.4](game-internals.md#44-typed-event-log-sevent).

Fields the engine reads today:

| Event | Fields | Notes |
|---|---|---|
| `SEventActorDamaged` | `ActorClassID`, `ActorType` (the **victim**), `ActedOnByClassID`, `ActedOnType` (the **attacker**), `DamageTaken`, `Shielded`, `ItemShielded`, `Avoided`, `CauseOfDamage`, `Health`, `Round` | `ActorType` is `Player`, `Enemy` or `HeroSummon`. `CauseOfDamage` is `Self` for a card's own cost. `DamageTaken` is after shields. `Avoided` is damage negated by losing a card. **`Health` is the victim's health after the hit and goes below zero on a kill: the part below zero is overkill**, so `DamageTaken` overstates what a kill really removed |
| `SEventActorHealed` | `ActorClassID`/`ActorType` (target), `ActedOnByClassID` (healer), `HealAmount` | healer equals target for a self-heal |
| `SEventAttackModifier` | `ActorClass`, `PreModifierAttackStrength`, `FinalAttackStrength`, `AdvantageStatus`, `UsedAttackModifierStrings`, `UsedAttackModifierStringsModified`, `TargetActorShield`, `FinalPierce` | the actor is named by `ActorClass` (not `ActorClassID`) together with `ActorType` (`Player`, `HeroSummon`, …), so a summon's attacks are filed under the summon's own class. *(An earlier version of this page said there was no `ActorType`; the saved journals show there is.)* The game also logs some of a summon's own actions, such as its moves, with `ActorType` `Player`, so decide whether a class is a summon from all of its events, not from one. **`FinalAttackStrength` is net of the target's shield**: `max(0, (pre + additions) × multipliers) − max(0, TargetActorShield − FinalPierce)`, using `UsedAttackModifierStringsModified` when it is non-empty (a target can change the drawn cards, for example a ×2 into +0). Card strings carry colour tags and sprite names (`<b><color=…>x2</color></b> <sprite name=Shuffle>`): strip tags and anything after the first space. Verified on 72 events |

Always zero in what was observed: `PreDamageHealth` and `LastDamageAmount`. Do not rely on them.

**Three shapes the plugin writes from 0.4.0.** The event writer keeps only plain values (strings, numbers, booleans, enum names and lists of those), so a figure's hexes and its conditions were dropped before. Three of the game's value types are now written in a fixed shape, matched by type name:
- a **hex** (`TileIndex`) as `[x,y]`: a move's `MovedFromPoint` and `MovedToPoint` (`SEventAbilityMove`), in the same array coordinates as `live`'s `tile`;
- a **condition** (`NegativeConditionPair`) as its condition's name: an actor's `NegativeConditions` becomes `["Poison","Wound"]` (`SEventActor`), without the durations;
- a **push or pull** (`CAbilityPush.PushedActorStats`) as `[distance,[fromX,fromY],[toX,toY]]`: `SEventAbilityPush.ActorsDistanceMoved` is a list of these. A hex the plugin could not read is `null`. **The pushed figure's `Name` is never written:** it could be a player's name, and the hex it was pushed from identifies the figure anyway.

The applier of a condition is on the `SEventAbilityCondition` just before the target's `ActorApplyNegativeCondition` event, which keeps only the target's GUID. Journals from before 0.4.0 have none of these members, and readers treat that as "not known".

## 6. Honest mode and privacy
What the plugin never writes, by design ([game-internals.md §6](game-internals.md#6-honest-mode-what-never-leaves-the-plugin)):

| Dropped | Where | How |
|---|---|---|
| Random-number states, seeds | events | member names containing `RNG`, `Random`, `Seed`, `Shuffle` are skipped |
| Unrevealed rooms | `map`, `live` | hexes whose map tile isn't revealed are left out, with their props and loot, and so are the goal hexes of a reach-position objective that lie on them; an unknown reveal state counts as hidden |
| Undrawn-card lists | events | members containing `Unused`, `DrawPile` are skipped |
| Names and accounts | events | members containing `Name`, `Player`, `User`, `Account`, `Platform`, `Steam`, `Epic` are skipped (this also drops fields such as `CurrentPhaseActorName`) |
| Everything not named | `snapshot`, `live` | **whitelist**: only the members listed in §3 and §4 are read |
| Deck order | `snapshot`, `live` | a modifier deck is written as counts per card, sorted by name |
| GUIDs, scenario text | `snapshot`, `live` | never read, except a monster's `guid` in `live` (added 2026-11-20 for the agreement check): the turn events already carry the acting monster's GUID as `CurrentPhaseActorGuid`, and without it identical monsters standing still can't be told apart. Players' and summons' GUIDs are still not written |
| Other players' cards | `snapshot`, `live` | (0.3.0) offline, everyone's are written. Online (`FFSNetwork.IsOnline`), only your characters': those under your control now **and** at the last card choice, so that a character you control only for a moment (a mind control marks it as yours meanwhile, `GameState.cs:3440-3475`) is never listed. A hidden character's hand, this round's cards and modifier deck become counts (`handCount`, `roundCount`, `modifierDeckCount`). Anything that can't be told counts as online and not yours. The setting `Honesty/ShowAllPlayersCards = false` hides every character's, yours too. Before 0.3.0, only the setting hid cards, and it hid them all. Not yet checked in a real co-op session. **(0.4.0) You choose whose cards are listed** with `[Honesty] CardSharing`: `yours` (the default, the rule above), `all` (every character's, online too, which includes the allies' hands the game has already copied to your PC) or `none` (counts only). An old `ShowAllPlayersCards = false` reads as `none`. The overlay can change it while the game runs by writing `BepInEx\GhCoach\sharing.json` (`{"cardSharing":"all"}`), which the plugin checks by write time at each phase and which overrides the setting while it is there; a broken file or an unknown word sets nothing and is logged once, so an unknown word never turns sharing on. Every live line says what it listed (`sharing`) and whose each character is (`yours`) |
| Campaign key | `scenario` | (0.4.0) the game's `RunSessionID`, a random key made when the party is created. It names no one. `PartyName`, `Name`, `Owner` and the save name are personal and are never read. Only the ID of the scenario being played is written, never a name |
| Pushed figures' names | events | (0.4.0) the `Name` of a pushed figure is left out of a push (§5) |
| Monsters on unrevealed tiles | `live` | withheld; if a tile can't be checked the monster counts as hidden. The count goes to the BepInEx log (`Monsters withheld as unrevealed: N`), never the journal |

Known gap: the event filter is a denylist, so a new game field with a harmless-looking name goes into the journal. Review a new journal for new strings after each game patch (a script that lists every distinct string value is enough).

## 7. Reading it
- Engine: `JournalReader.Read(lines)` returns events and the numbers of bad lines; `ScenarioStats.From(events)` returns per-actor damage dealt, overkill and effective damage, damage taken, self-damage, damage prevented, healing, and modifier averages.
- Command line: `dotnet run --project src/GhCoach.Cli -- journal <path>`.
- Round-trip check: the replayed boss damage matched the change in the snapshots' monster health on every run checked.

## 8. Open questions
- `selected` in `snapshot` is not understood beyond "fixed per scenario".
- `live` has no monster ID; whether one exists elsewhere in the actor is not known.
- Co-op: whether other players' state differs in `live` for a remote player is untested.
- **`FinalAttackStrength` is after the target's shield.** It is `max(0, modified − max(0, TargetActorShield − FinalPierce))` (true for all 258 recorded attack-modifier events, 127 of them players'); `PreModifierAttackStrength` is the base. To get the value the modifier cards gave, add the shield back, or when the final is 0, work it out from `UsedAttackModifierStrings`. Earlier journals had no shielded targets, so this stayed hidden until the 2026-11-20 run. The engine does it in `AttackDraw.Modified`.
- The `AdvantageStatus` events list the cards that counted, not the ones discarded (`UnusedAttackModifierStrings` may list them; unverified).
