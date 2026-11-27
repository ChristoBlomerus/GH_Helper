# Game internals (from the decompile)

> **Source:** ILSpy 11.2 decompile of the game build of 2024-04-11, read 2026-11-18.
> Assemblies: `ScenarioRuleLibrary` (rules engine), `GH.Runtime` (Unity side: UI, saves, YML loading), `SharedLibrary` (YAML parser, logging) and `MapRuleLibrary` (campaign map). The output lives in the git-ignored `decompiled/`. **It is the game's code: never commit, quote at length or share it.**
> **Confidence:** everything here comes from reading code statically. ⓘ marks what still needs confirming at runtime (plugin snapshot or log).
> **Spoiler-safe:** no locked classes or bosses are named.
> **Related:** [architecture.md](architecture.md) · [yml-export-format.md](yml-export-format.md) · [player-log-format.md](player-log-format.md) · [roadmap.md](roadmap.md).

## 1. Summary for the plugin
- **The game already keeps a typed event log.** Every combat event is an `SEvent` subclass (damage, heal, modifier draw, card discard/loss, phase, round …), stored in `ScenarioState.ScenarioEventLog` and saved with the game. **This replaces `AddToSimpleLog` as the primary tap**: same events, but typed fields instead of text to parse.
- **The whole scenario state hangs off one static**: `ScenarioManager.CurrentScenarioState` (a serializable `ScenarioState`). It has a deep-copy constructor, so the plugin can take a consistent copy at a phase boundary and serialize it off the game thread.
- **The phase machine is explicit** (`PhaseManager` + `CPhase.PhaseType`), so snapshot points are a single hook.
- **Honest mode must filter actively**: the state holds RNG states, and one event type carries modifier-deck contents (§6).
- **Rules oracle:** promising but unproven. The YAML parser runs fine under .NET 10; the full rules library is untested (§7).

## 2. Threads and data flow
```
UI thread (Unity)          Rules thread (ScenarioRuleLibrary)          Event-log thread
Choreographer  <──CMessageData──  ScenarioRuleClient.MessageHandler
  .MessageHandler (queues;        PhaseManager / CPhase* / CAbility*
   ProcessMessage on Update)        │ SEventLogMessageHandler.AddEventLogMessage ──queue──> SEventLog.AddEvent
                                    │ SimpleLog.AddToSimpleLog ──> Player.log [SIMPLE]
                                    └ mutates ScenarioManager.CurrentScenarioState
```
- The rules engine talks to the UI through ~220 `C*_MessageData` classes (`CActorBeenDamaged`, `CActorHasMoved`, `CStartTurn`, `CEndRound`, `CNextRound`, `CPlayerLongRested`, …), delivered through one delegate.
- `SEvent`s are queued and written to the log by a dedicated background thread. A `processImmediately` flag skips the queue.
- **Consequence:** a postfix on the rules side runs on the rules thread and must only enqueue. Serialization happens on the plugin's own thread.

## 3. Hook targets (exact signatures)
All are in `ScenarioRuleLibrary` unless noted. Harmony postfixes only; never block, never throw.

| Purpose | Target | Thread | Notes |
|---|---|---|---|
| **Typed events (primary)** | `SEventLog.AddEvent(SEvent eventToAdd)` (instance) | event-log thread (or caller's, if `processImmediately`) | Already off the rules thread. Alternative: `static SEventLogMessageHandler.AddEventLogMessage(SEvent sEvent, bool processImmediately = false)` on the producer's thread. |
| Phase boundaries → snapshots | `static PhaseManager.SetNextPhase(CPhase.PhaseType type)` | rules | Also `StepComplete(bool passingStep = false)`, `NextStep(bool passing = false)`. Current phase is in `private static CPhase s_CurrentPhase`. |
| Rules → UI messages | `GH.Runtime: Choreographer.MessageHandler(CMessageData message, bool processImmediately)` (instance) | rules (queues to UI) | Registered via `static ScenarioRuleClient.SetMessageHandler(MessageHandlerCallback)`; the delegate is `void MessageHandlerCallback(CMessageData message, bool processImmediately = false)`. Patch the Choreographer method, never replace the delegate. |
| Text event stream (fallback) | `SharedLibrary: static SimpleLog.AddToSimpleLog(string addString, bool sendToClientLog = true)` | caller's | The `Player.log` `[SIMPLE]` lines. Strips `<…>` tags before logging. |
| State root | `static ScenarioManager.CurrentScenarioState { get; set; }` (`ScenarioState`) | — | Read at phase boundaries only. |
| Board | `static ScenarioManager.Tiles` (`CTile[,]`), `static ScenarioManager.Scenario` (`CScenario`) | — | Live objects, not serializable state. |

## 4. State graph
### 4.1 `ScenarioState` (serializable, saved with the game)
| Field(s) | Type | Meaning |
|---|---|---|
| `RoundNumber`, `Level`, `Seed` | int | Round, scenario level, seed |
| `Players` | `List<PlayerState>` | One per character; `Players.Count` is the party size used by monster formulas (§5.3) |
| `Monsters`, `AllyMonsters`, `Enemy2Monsters`, `NeutralMonsters` | `List<EnemyState>` | Monsters by faction |
| `HeroSummons`, `Objects` | lists | Summons; props/objects |
| `EnemyClassManager` | `EnemyClassManagerState` | Monster decks per class; modifier decks (enemy, allied, enemy2, neutral, boss) |
| `ElementColumn` | — | Element infusion levels |
| `WinObjectives`, `LoseObjectives` | `List<CObjective>` | `KillAllEnemies`, `LootX`, `ReachRound`, `DestroyXObjects`, … |
| `ScenarioModifiers` | — | Scenario special rules |
| `ScenarioEventLog` | `SEventLog` | The typed event log (§4.4) |
| `ScenarioRNGState`, `EnemyIDRNGState`, `EnemyAbilityCardRNGState`, `GuidRNGState` | RNG states | **Never export** (§6) |

### 4.2 Actors
- **`ActorState`** (base): `ClassID`, `ActorGuid`, `Location` (`TileIndex`), `Health`, `MaxHealth`, `Level`, conditions, `PlayedThisRound`, `CauseOfDeath`, `KilledByActorGuid`, `CharacterResources`.
- **`PlayerState`** adds: `CharacterName` (may be player-chosen: treat as personal data), `ScenarioGold`, `ScenarioXP`, `IsLongResting`, `AbilityDeck` (`AbilityDeckState`), `AttackModifierDeck` (`AttackModifierDeckState`), `Items`, `CompanionSummonGuid`.
- **`EnemyState`**: monster instance; elite/normal and per-party-size configuration.
- **Card piles** live on the class object `CCharacterClass`: `SelectedAbilityCards`, `RoundAbilityCards`, `HandAbilityCards`, `DiscardedAbilityCards`, `LostAbilityCards`, `PermanentlyLostAbilityCards`, plus `CharacterID` and `Perks`.

### 4.3 Hexes
- `CTile.m_ArrayIndex` (`AStar.Point` X, Y) indexes `ScenarioManager.Tiles[x, y]`. Each tile belongs to a map tile (`m_HexMap`); doors belong to two (`m_Hex2Map`).
- **Offset coordinates, odd rows shifted ("odd-r").** From an even row, the diagonal neighbours one row away are `x-1` and `x`; from an odd row, `x` and `x+1`.
- **Distance** (`ScenarioManager.GetTileDistance`), with `dx = x2 − x1`, `dy = y2 − y1`:
  `distance = |dy| + max(0, |dx| − k)`, where `k = ⌊|dy|/2⌋` if `(dx < 0) == (y1 is odd)`, else `k = ⌈|dy|/2⌉`.
  This ignores walls; it is the "range" distance.
- **Adjacency** (`IsTileAdjacent`): one of the six `EAdjacentPosition` neighbours (`ELeft` … `EBottomRight`) **and** on the same map tile, unless either node is a bridge (an open door). So a wall between map tiles breaks adjacency.
- Pathing is `PathFinder.Nodes[x, y]` (A*). Line of sight: not read yet ⓘ.

### 4.4 Typed event log (`SEvent`)
Every event carries `Type` (`ESEType`), `Text`, `Round`, `CurrentPhaseActorName`, `CurrentPhaseActorGuid` and the available elements.

`ESEType`: `None`, `Internal`, `Phase`, `Actor`, `Item`, `Action`, `Ability`, `AttackModifier`, `ObjectProp`, `Element`, `Donate`, `Perk`, `Enhancement`, `PersonalQuest`, `Round`, `LoseCard`, `DiscardCard`.

| Event | Key fields | Feeds |
|---|---|---|
| `SEventActor` (+ sub-types) | `ActorGuid`, `ActorClassID`, `Health`, `MaxHealth`, `PreDamageHealth`, `LastDamageAmount`, `ActedOnByGUID`/`ClassID`, `CardID`, `AbilityType`, conditions, adjacency counts, `AttackerAtDisadvantage`, `TimeStamp` | All per-actor metrics |
| `SEventActorDamaged` | `Avoided`, `Shielded`, `ItemShielded`, `IsMelee`, `Shield`, `PoisonDamage`, `DamageTaken`, `CauseOfDamage` | Effective damage, overkill, damage prevented |
| `SEventActorHealed` | `HealAmount` | Effective heal / overheal |
| `SEventActorEndTurn` | `TileX`, `TileY` | Exposure, positioning |
| `SEventAttackModifier` | `PreModifierAttackStrength`, `FinalAttackStrength`, `UsedAttackModifierStrings`, `UnusedAttackModifierStrings`, `AdvantageStatus`, `TargetActorShield`, `FinalPierce` | Luck index, modifier odds (see §6) |
| `SEventAbility` | `AbilityType`, `Name`, `CardID`, `Strength`, conditions | Card value table |
| `SEventHand` | `HandSize`, `DiscardSize` | Stamina pace |
| `SEventDiscardCard` / `SEventLoseCard` | `CharacterID`, `CardID`, `Pile` / `Amount` | Loss-card ROI, negation cost |
| `SEventRound` | `MonsterCount` | Round boundaries |
| `SEventPhase` | phase | Phase timeline |

`SEventLog` also has static queries (`FindLastEventOfType`, `FindAllEventsOfType<T>`, …) and `WriteToFile(string path)`.

## 5. Phases and rules
### 5.1 Phase machine
`PhaseManager` drives `CPhase` subclasses. `CPhase.PhaseType`:
`PlayerExhausted`, `SelectAbilityCardsOrLongRest`, `MonsterClassesSelectAbilityCards`, `StartTurn`, `ActionSelection`, `Action`, `EndTurn`, `EndRound`, `Count`, `None`, `Autosave`, `StartRoundEffects`, `CheckForInitiativeAdjustments`, `CheckForForgoActionActiveBonuses`, `StartScenarioEffects`, `EndTurnLoot`.
Each transition logs an `SEventPhase` and a `[SIMPLE]` line "Setting Next Phase: …".

**Snapshot points:** `SelectAbilityCardsOrLongRest` (card selection), `StartTurn`, `EndTurn`, `EndRound`.

### 5.2 Ability cards (`AbilityData`)
- A card half accepts only `Abilities`, `Consumes`, `Infuse` and `XP`. Anything else is a parse error ("Invalid entry under Data").
- Repeated keys: `Abilities` and `Infuse` **accumulate** (`AddRange`); `XP` keeps the **last** value.
- **Ability type:** `ParseAbilityProperties` walks every key of an ability in order, and every type assignment is unconditional, so **a later type key overwrites an earlier one**.
  - 107 keys set the type (`Attack`, `Move`, `Heal`, …), and `AbilityType: X` names it explicitly. About 147 other keys are properties (`Range`, `Target`, `AreaEffect`, …).
  - 15 keys set a differently named type, e.g. `LootData` → Loot, `Summons` → Summon, `AllowOverheal` → Overheal.
  - Quirk: `RecoverDiscardedCards` written as a map sets **RecoverLostCards**.
  - An ability with no type key is rejected ("All Abilities must have a type").
  - The importer follows these rules exactly (`AbilityTypes.cs`).

### 5.3 Monster stat formulas (`StatIsBasedOnX`)
- Fields: `BasedOn`, `Multiplier` (default 1), `SecondVariable` (default 1), `RoundingType` (default `RoundOff`), `AddTo`, `MinValue`, `MaxValue`, `Filter`, `IncludeUnrevealed`, `CheckGUIDs`.
- **Rounding:** `RoundOff` = round half away from zero; `ToFloor`; `ToCeil`. Then clamp to `[MinValue, MaxValue]`.
- **Party size** is `ScenarioState.Players.Count` (`InitialPlayerCharacterCount` uses `max(count, 1)`); level is the scenario level.
- `AddTo: true` adds the result to the base stat instead of replacing it; the result is floored at 0.
- About 20 formula shapes, e.g. `InitialPlayerCharacterCount` = C × X, `XAddedToCharactersTimesLevel` = X + C × L, `LevelTimesXPlusY` = L × X + Y, plus actor counts and round-dependent forms.

## 6. Honest mode: what never leaves the plugin
| Data | Why | Rule |
|---|---|---|
| `ScenarioRNGState`, `EnemyIDRNGState`, `EnemyAbilityCardRNGState`, `GuidRNGState`, `Seed` | Predict future draws | Never serialized |
| Monster ability deck order (`EnemyClassManager`) | Future monster actions | Export only revealed cards and the remaining **set**, never order |
| Modifier deck order (`AttackModifierDeckState`) | Future draws | Export composition (counts) only |
| `SEventAttackModifier.UnusedAttackModifierStrings` | May list undrawn cards ⓘ | Treat as a **multiset**; never use its order |
| Other players' hands (co-op) | Private information | Only your own `CCharacterClass` piles |
| `CharacterName`, player names | Personal data | Replace with class ID |

## 7. Rules oracle feasibility
**Answer (2026-11-19): yes, as a dev-time reference, not as a runtime dependency.** The game's own rules code runs under .NET 10 outside Unity, and it already corrected two assumptions in the engine (§7.3). The harness is in [`tools/rules-oracle/`](../tools/rules-oracle/README.md).

### 7.1 What was proven, step by step
| Step | Result |
|---|---|
| Load `ScenarioRuleLibrary` and the other rules assemblies (.NET Framework 4.0 builds) | works: 1,889 types |
| `ScenarioRuleClient.Initialise()` | works once Unity's native calls are replaced (below) |
| Load the whole export through the game's **own** per-type parsers | works: 2,093 of 2,104 rules files load with no errors; counts match the importer's (21 characters, 608 ability cards, 85 modifiers, 164 items, 444 monster cards, 133 monsters) |
| `SRLYML.Validate()`, `ScenarioRuleClient.LoadData()` (class, monster and action managers) | work |
| Build a runtime class and player actor from the YML | works (`CharacterClassManager.Find`, `new CPlayerActor(...)`) |
| Apply damage with the game's damage code | works; the rules engine emits its UI message (`CActorBeenDamaged_MessageData`) to whatever handler is registered |
| The game's attack-modifier draw and expression on hand-built decks | works (§7.3) |
| **Not tried:** a whole scenario (map, phases, an ability played through targeting) | open; see §7.4 |

### 7.2 What it took
- **Unity's native calls.** `Debug.Log` and similar are internal calls that .NET refuses outside Unity. The rules assemblies reference only **8 Unity types and 22 members** (`Debug`, `Mathf`, `Application`, `Object`, `Vector2/3`, `Cursor`, `SerializeField`), so a plain managed stand-in for `UnityEngine.CoreModule` replaces the real one.
- **Dependencies:** `SharedLibrary`, `SM.Utils`, `Utilities`, `Newtonsoft.Json`. `MapRuleLibrary` isn't needed for scenario rules.
- **Loading order matters.** The game processes parser types in a fixed order (attack modifiers before decks, characters before ability cards and perks, monster data before scenarios); in directory order most files fail on "Unrecognized reference". Data is split into `GlobalData` (Global and Shared folders) and `RulesetData` (the mode folder), with `YMLMode = StandardRuleset`.
- **Scenarios are lazy by default** (`ScenarioYML.EnableLazy`); set it to false to load them.
- **The rules engine talks to the UI through one handler** (`ScenarioRuleClient.SetMessageHandler`). Anything that applies damage, heals or draws sends a message, so a harness must register a handler (the harness records them).
- **Loose ends:** 11 of 157 scenarios fail to resolve some monster class (casing and DLC-related, such as `CaptainoftheGuardID` vs `CaptainOfTheGuardID`); campaign-level files (599) aren't parsed because they belong to `MapRuleLibrary`.

### 7.3 What the oracle already showed about attack modifiers
Run on hand-built decks with the game's draw code and expression parser (attack 5 unless noted; `r` is a rolling card):

| Draw | Game's result | What the engine assumed |
|---|---|---|
| none: +1r, ×2 | `(5+1)*2` = **12** | `5*2+1` = 11 |
| none: ×2 on base 18 | `(18)*2` = 36 | 36 |
| none: +1r, ×0 | 0 | 0 |
| advantage: +2, −1 | picks +2: 7 (the −1 is "not used") | 7 |
| advantage: ×2, +2 | picks ×2: 10 | 10 |
| advantage: +1r, +2 | **both used**: `5+1+2` = 8 | picks the better of two chains |
| advantage: +1r, +1r, +2 | all three used: 9 | not modelled this way |
| disadvantage: +2, −1 | picks −1: 4 | 4 |
| disadvantage: +1r, −1 | **the rolling card is discarded**, only −1 counts: 4 | a chain |
| disadvantage: +1r, +1r, +2 | rolling cards discarded, only +2 counts: 7 | a chain |

The rules, read from `CActor.DrawAttackModifierCards` and `GameState.DrawAndApplyAttackModifierCards` and then confirmed by running them:
- The attack is one expression: `(base + every additive card)` followed by each multiplier, evaluated by the game's parser and rounded. **A multiplier applies to the base plus the additions drawn with it**, not to the base alone.
- **Advantage:** draw two. If either is rolling, both are used (and drawing continues while both drawn are rolling, until a non-rolling card). If neither is rolling, the higher result wins; ties prefer a card with an additional effect, then the larger multiplier.
- **Disadvantage:** rolling cards are discarded unused; only the non-rolling card counts (if both are rolling, draw until a non-rolling card). If neither is rolling, the lower result wins.
- A house rule (`FrosthavenRollingAttackModifiers`) changes this; it was off in these runs. The draw may also be adjusted by listeners on the target (`m_OnDrawModifierListeners`), which may explain the earlier "base 18, ×2, final 18" event.
- **`ModifierDeckOdds` now follows these rules** and was checked three ways: hand-calculated cases from the table above; the game's real `DrawAttackModifierCards` run 40,000 times per mode on the Brute's real 20-card deck plus rolling cards (largest probability gap 0.003, means within 0.01); and 72 recorded `SEventAttackModifier` events, all of which agree.
- **What a recorded event's final number is:** `FinalAttackStrength = max(0, (PreModifierAttackStrength + additions) × multipliers) − max(0, TargetActorShield − FinalPierce)`, floored at 0, where the cards are `UsedAttackModifierStringsModified` when present (the list after the target's listeners changed the draw) and otherwise `UsedAttackModifierStrings`. So `FinalAttackStrength` is already net of the target's shield. The earlier "base 18, ×2, final 18" event was a target that replaced the ×2 with +0.

### 7.4 What this means for the plan
- **Use the oracle to check the engine, not to replace it.** It needs the player's own game files, so it can't ship; it can generate golden test cases (as in §7.3) that the C# engine must reproduce.
- **A whole-scenario run is likely possible but expensive**: it needs a map (the `.lvldat` files are BinaryFormatter payloads, [roadmap.md](roadmap.md) risks) and a harness that answers the rules engine's UI messages. Defer it until a specific question needs it.
- `ScenarioState` and the YAML loaders remain the reference the engine's simulator is checked against.

## 8. YML loading (answers to the importer's open questions)
- **Parser:** the game uses its own YAML parser (`SharedLibrary/YamlFormats`). A mapping keeps **every** entry in order, so repeated keys survive and each loader decides. It accepted all 3,415 export files.
- **Stray indentation:** the game reads a line like ` Level3:` as a top-level key, which is exactly what the importer's repair produces.
- **Load order:** `Global`, then each DLC's `Global` (JoTL, then Solo); later, for the chosen mode, `Shared`, each DLC's `Shared`, the mode folder, each DLC's mode folder. Within a layer: by parser type, then by order in the ruleset zip. `Global` content goes in a separate store from the mode content; lookups search both.
- **Duplicate IDs** are not handled the same way for every type:
  - **Most types** (ability cards, monster cards, modifiers, decks, characters, items, perks, summons): the later file **patches** the existing entry field by field (only fields it sets).
  - **Monsters (`Enemy`)**: every file is appended, and the lookup returns the **first**. So in Campaign mode the `Shared` definition wins over a `Campaign` file with the same ID.
  - Your export has 2 such monster collisions in Campaign mode (1 in Guildmaster). In one of them the `Campaign` file doubles a boss's health multipliers, so it matters ⓘ (confirm with a snapshot's `MaxHealth`).
  - The importer now loads layers in the game's order and keeps the first `Enemy` definition; a real-export test checks both collisions.
