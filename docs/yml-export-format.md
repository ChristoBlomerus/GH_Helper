# YML export format (Modding → Export YML)

> **Observed:** 2026-11-18, from your own export (game build of 2024-04-11). Facts come from the files themselves; ⓘ marks inferences still to verify.
> **Spoiler-safe:** this doc names only the Brute and monsters that already appear in your logs.
> **Related:** [architecture.md](architecture.md) (`RulesData` module) · [player-log-format.md](player-log-format.md) · [metrics.md](metrics.md).

## 1. Location and size
- **Gaming PC:** `%USERPROFILE%\AppData\LocalLow\FlamingFowlStudios\Gloomhaven\ModdingExport`
- **From the dev PC:** `\\REALITYWARP-GAM\Gloomhaven\ModdingExport` (read-only share)
- **Contents:** 3,575 files, 27.5 MB: 3,415 `.yml`, 156 `.lvldat` (scenario maps), 4 `.csv` (text).
- **Re-export after any game update.** The importer records when the export was written, so stale data can be flagged.
- **Never commit it.** It is the game's content (see `.gitignore`). Tests read it from the `GHCOACH_EXPORT_DIR` environment variable.

## 2. Folder layout
The export is split into **ruleset layers**. Like the game, the importer loads `Global`, then each owned DLC's `Global`, then `Shared` and each DLC's `Shared`, then the active mode and each DLC's mode folder ([game-internals.md §8](game-internals.md#8-yml-loading-answers-to-the-importers-open-questions)).

| Folder | Holds | Main types (file count) |
|---|---|---|
| `Global\` | Mode-independent rules | Character (17), AbilityCard (496), AttackModifier (72), AttackModifierDeck (4), Perk (179), ItemCard (136), HeroSummon (39), Difficulty, IconGlossary |
| `Shared\` | Used by both modes | EnemyCard (335 monster ability cards), Enemy (17), ScenarioAbility (33), BattleGoal (24) |
| `Campaign\` | Campaign mode | Enemy (99), EnemyCard (34), MonsterData, Quest (95), **CustomLevels (95 `.lvldat`)**, ScenarioAbility (46), events, treasure tables |
| `Guildmaster\` | Guildmaster mode | Scenario (157, procedural), Quest (169), Enemy (76), EnemyCard (28), CustomLevels (19), MonsterData |
| `DLC_JoTL\` | Jaws of the Lion | 4 classes, 112 ability cards, 14 modifiers, 39 perks, 11 items, 2 summons, 25 levels, 80 enemy cards |
| `DLC_Solo\` | Solo scenarios | 17 levels, 46 enemies, 17 items |
| root | Text | `LanguageExport.csv` (5.4 MB), `LanguageExport_Consoles.csv`; plus `DLC_*\LangUpdates\LangUpdate.csv` |

There is no Forgotten Circles folder, so that DLC isn't installed ⓘ.

## 3. Conventions every parser needs
- **Dispatch on `Parser:`**, the first line of every YML file (e.g. `Parser: AbilityCard`), not on the folder name.
- **IDs:**
  - Strings for classes and monsters: `BruteID`, `InoxGuardID`, `InoxGuardEliteID`.
  - Integers for ability cards (`ID: 1`) and monster cards (`ID: 524`).
  - Items have both: `ID: 24` and `StringID: AmuletOfLifeID`.
- **Cross-references:**

  | From | Field | To |
  |---|---|---|
  | AbilityCard | `Character` | Character `ID` |
  | Perk | `CharacterID`; `CardsToAdd` / `CardsToRemove` | Character `ID`; AttackModifier `Name` |
  | AttackModifierDeck | `AttackModifierCards: [[Name, Count], …]` | AttackModifier `Name` |
  | Enemy | `AbilityCards: [8 IDs]` | EnemyCard `ID` |
  | Enemy (elite) | `NonEliteVariant` | the normal Enemy `ID` |
  | Quest | `Scenario.ScenarioPool` | `CustomLevels\<id>.lvldat`, or a Guildmaster `Scenario` |

- **Text keys:** `$Key$` (sometimes bare, e.g. Perk `Name: PERK_Brute_01`) → `LanguageExport.csv`. Lookups are **case-insensitive**: `$DIFFICULTY_HARD_ENEMIES$` matches the CSV key `DIFFICULTY_Hard_Enemies`.
- **YAML quirks** the parser must tolerate:
  - Scalar *or* map for the same field: `Move: 3` vs `Move: {Amount: 4, Jump: True}`.
  - Booleans written `True`/`False`/`true`/`false`.
  - Flow sequences, including pairs: `- [AMC_Basic_P0, 6]`.
  - Trailing spaces (`Slot: Head `) and commented-out blocks.
  - **Stray indentation that strict YAML rejects.** 29 enemy files (16 Campaign, 9 Guildmaster, 4 Shared) indent some top-level keys by one space, e.g. ` Level3:` after `Level2:` blocks.
    - This is why they looked as if they defined only `Level0`–`Level2`.
    - The importer repairs this only after strict parsing fails. It moves each such line to the nearest open level, re-parses strictly, and reports `RepairedIndentation` with the line numbers.
    - It never repairs files with tab indentation or block scalars (`|`, `>`). The export has neither.
  - **Repeated keys** (11 in 9 files). Examples:
    - A card half that writes `Abilities:` twice, where last-wins would drop its Move.
    - Halves with two `Infuse:` lines.
    - An item with two `Usage:` lines.

    The importer keeps every raw entry, merges repeated maps, joins repeated lists, and adds up list fields (`StrList`). Anything else keeps its last value. Each repeat is reported as `DuplicateKey`.
  - → Read with YamlDotNet's event parser into a generic node tree, then map by hand. YamlDotNet's representation model rejects repeated keys, and strict typed deserialization would break on all of the above.
- **`Layout:` blocks only draw the card face** (`*TAttack*` = value, `@TAttack@` = enhancement slots). The engine ignores them; the rules live under `Data:`.
- **Ability entries:** each key under `Abilities:` is an author-chosen *name* (`TAttack`/`BMove` on cards, `Move1`/`Attack1` on monster cards, `AHealSelf` on items). Inside it, one key sets the ability *type* (`Attack`, `Move`, `Heal`, …) and the rest are properties.
  - The type key is usually first, but 29 abilities list a property first: `AnimOverload`, `Range`, `Target`, `Targeting` or `AreaEffect`, e.g. `Range, AreaEffect, Curse`.
  - The importer uses the game's own list of 107 type keys, plus `AbilityType: X`. As in the game, a later type key overwrites an earlier one, and some keys set a differently named type (`LootData` → Loot) ([game-internals.md §5.2](game-internals.md#52-ability-cards-abilitydata)).
  - It reports `UnexpectedAbilityShape` when no key sets the type, which the game rejects. The export has none.

## 4. Types the engine uses

### 4.1 Character (21 = 17 + 4 JoTL)
```yaml
Parser: Character
ID: BruteID
LocKey: $Brute$
HealthTable: [10, 12, 14, 16, 18, 20, 22, 24, 26]   # levels 1–9
NumberAbilityCardsInBattle: 10                     # hand size
Role: $Brute_ROLE$                                  # → "Melee Damage/Tank"
```
`Role` is the game's own role text, and it seeds the role lens ([metrics.md §4](metrics.md#4-role-lens)). One class also has `CompanionSummonData`.

### 4.2 AbilityCard (608 = 496 + 112)
| Field | Values |
|---|---|
| `Character`, `ID`, `Name` | class ID, numeric ID, `$ABILITY_CARD_<Name>$` |
| `Level` | `1` (210 cards), `X` (65), `2`–`9` (42 each; level 5 has 38), `0` (1: the long rest) |
| `Initiative` | 1–99 |
| `Discard: [top, bottom]` | pile the card goes to after using that half: `Discard`, `Lost` or `Permanently Lost` |
| `Data.Top` / `Data.Bottom` | `Abilities:`, plus half-level `XP:` and `Infuse:` |

- **Discard counts:** `[Discard,Discard]` 270, `[Lost,Discard]` 195, `[Discard,Lost]` 116, `[Lost,Lost]` 16, *Permanently Lost* variants 10. That is 607 class cards.
- **The long rest** is the 608th file, `Global/AbilityCard/LongRest.yml`:
  - `Character: All`, ID −1, initiative 99.
  - No `Discard` and no halves.
  - The importer keeps it apart from class cards, in `RulesDatabase.SharedCards`.
- **Permanently Lost** cards can't be recovered by any effect. There are 10 of them, the same number as `RecoverLostCards` abilities ⓘ. The stamina model treats them as gone.

```yaml
# 001_Brute_Trample.yml, Data section (flow style for brevity; the file uses block style)
Discard: [Discard,Lost]
Data:
    Top:
        Abilities:
            TAttack:
                Attack: { Amount: 3, Enhancements: 1, Pierce: 2 }
    Bottom:
        Abilities:
            BMoveAttack:
                MergedMoveAttack:
                    Abilities:
                        BMove:   { Move: { Amount: 4, Jump: True } }
                        BAttack: { Attack: { Amount: 2 }, AllTargetsOnMovePath: True }
        XP: 2
```

**AoE patterns:** `AreaEffect: "0,0,G|1,1,R|2,0,R|1,-1,R|-1,1,E"` (Sweeping Blow).
- Each hex is `x,y,tag` in **doubled-width coordinates** ⓘ: the neighbours of `(0,0)` are `(±2,0)` and `(±1,±1)`.
- `G` = the attacker, `R` = a target hex, `E` = a hex an area enhancement can add. The game makes it part of the area only once the card is enhanced (`CardProcessingShared.CreateArea` creates it disabled; `CAbility.ApplyEnhancement` enables it), so the advisor leaves it out (2026-11-25). 32 ability cards have one; no monster card does.

**Vocabulary (~200 keys, most common first):**
- **Core:** Attack, Move, Heal, Shield, Retaliate, Push, Pull, Loot, Summon, Damage, Kill, Jump, Fly, Pierce, Range, Target (`-1` = all ⓘ), Filter, AreaEffect, MultiPassAttack.
- **Conditions:** Poison, Wound, Stun, Immobilize, Disarm, Muddle, Curse, Bless, Strengthen, Invisible.
- **Elements:** Infuse, Consumes, Elements, ConsumeGroup.
- **Lasting effects:** ActiveBonus {Duration, Behaviour}, ActiveBonusDuration, IsAura, AuraFilter, IsToggleBonus.
- **XP:** XP, XPTracker, XPPerTarget, AbilityXP, TriggeredXP.
- **Card economy:** RecoverLostCards, RecoverDiscardedCards, RefreshItems.
- **Composition:** SubAbilities, IsInlineSubAbility, ParentName, AbilityOverrides, ConditionalOverrides, StatIsBasedOnX.
- **Class mechanics:** doom, songs, augments, character resources, supply cards, actor control, traps.

The importer keeps every key: unknown ones stay in the raw node and are counted, never dropped.

### 4.3 Monsters: Enemy (283), EnemyCard (486), MonsterData
**Enemy:** one file per variant. Normal and elite are separate IDs that share one ability deck.
```yaml
ID: InoxGuardEliteID
MonsterType: Monster          # Monster 231 · Boss 46 · Object 6
StandeeLimit: 6
NonEliteVariant: InoxGuardID  # only on elites
AbilityCards: [524,525,526,527,528,529,530,531]
Level0: { Health: 9, Move: 1, Attack: 3 }   # also Range, Target, …; Level0 through Level7
```
- **Per-level stats:** Health, Move, Attack, Range, Target, plus optional Shield, Retaliate, RetaliateRange, Pierce, Flying, Conditions (applied by attacks), Immunities, Advantage, AttackersGainDisadvantage, OnDeathAbilities, Specials, Invulnerable, Untargetable.
- **Boss HP is a formula:** `StatIsBasedOnX: {Health: {BasedOn: InitialPlayerCharacterCount, Multiplier: 9}}` means HP = 9 × party size.
- **Other stats use formulas too.** There are six `BasedOn` variants:

  | `BasedOn` | Uses |
  |---|---|
  | `InitialPlayerCharacterCount` | 288 |
  | `XAddedToYTimesLevel` | 32 |
  | `ActorCount` | 24 |
  | `DeadActorCount` | 8 |
  | `InitialPlayerCharacterCountMinusYTimesX` | 8 |
  | `HexesMovedThisAction` | 8 |

  - Every `Multiplier` is a whole number.
  - Optional fields, with the game's defaults: `SecondVariable` (Y, 1), `RoundingType` (`RoundOff` = half away from zero, `ToFloor`, `ToCeil`), `AddTo` (add to the plain stat instead of replacing it), `MinValue`/`MaxValue` (clamp).
  - The importer reads them all (`StatFormula`). It computes the first, second and fifth variants from party size and level, the way the game does. The other three depend on live state (actor counts, hexes moved), so `Evaluate` returns null: use the value from game state.
- **Spot check against the board game:** Inox Guard level 0 is 5 HP / move 2 / attack 2 (normal) and 9 / 1 / 3 (elite). Both match.
- **Each mode has its own copies:** `Campaign\Enemy` (99), `Guildmaster\Enemy` (76), `Shared\Enemy` (17), plus DLC. Resolve them by the active mode: they differ (see §8).
- Every monster has `Level0`–`Level7`. The 29 files that seemed to stop at `Level2` have stray-indented level keys (see §3).
- `PropDummyObject` (type `Object`) is an internal prop with no English name.

**EnemyCard:** `ID`, `Initiative`, `Shuffle`, `Data.Abilities`. Amounts are **deltas on the monster's base stats** (`Attack: -1`). With `RangeIsBase`, `TargetIsBase` or `StrengthIsBase: True`, the value replaces the base stat instead ⓘ.
```yaml
# 525_Guard.yml (524_Guard.yml: initiative 15, Shuffle: True, Shield 1 + Retaliate 2 for the round)
ID: 525
Initiative: 30
Shuffle: False
Data:
    Abilities:
        Move1:   { Move: 1 }
        Attack1: { Attack: -1, Filter: Enemy }
```
- **Element-conditional parts:** `CFire`, `CIce`, `CAir`, `CEarth`, `CLight`, `CDark`, `CAny` (with `Consumes`).
- **Focus hints:** `AIFocusOverride`, `UseFurthestFocus`, `FocusBenign`, `OverrideTargetType`. The monster-AI port must honour them.

**MonsterData** (`Monsters.yml`, one per mode):
- `Threats: {<MonsterID>: [normal, elite]}` holds the game's own weights for building Guildmaster rooms: standard monsters 25/50, weak ones 13/25, drakes and demons 38/75, heavy monsters 50/100, bosses 75.
- Use them as a **prior and sanity check** for the threat model, not as expected damage.
- `MonsterFamilies` holds flavour text.

### 4.4 Attack modifiers
**AttackModifier (86):** `Name`, `MathModifier` (`"+0"`…`"+4"`, `"-1"`, `"-2"`, `"*2"`, `"*0"`), and optional flags:

| Flag | Meaning |
|---|---|
| `Shuffle: True` | reshuffle the deck at round end (`*0`, `*2`, and the ±2 *Shuffle* cards) |
| `Rolling: True` | rolling modifier |
| `IsBless` / `IsCurse` | `Bless` = `*2`, `Curse` = `*0`; `Reduced_Randomness_Curse` = `-2` |
| `AddTarget: True` | +1 target |
| `Abilities:` | infuse, heal, shield, push/pull, damage adjacent, refresh items |
| `AbilityOverrides.NegCon` | changes the attack itself: `Conditions: [Stun]`, `Pierce: 3` |

**AttackModifierDeck (4):**

| Deck | Cards |
|---|---|
| `Standard`, `MonsterDeck` | +0×6, +1×5, −1×5, +2, −2, `*0` (null), `*2` (crit): 20 cards |
| `ReducedRandomness`, `MonsterReducedRandomness` | null and crit replaced by −2 and +2 *Shuffle* cards |

The exact-odds math must read which variant is active from game state.

**Perk (218):** `CharacterID`, `Available` (how many times it can be taken), `CardsToAdd`, `CardsToRemove`. Some set `IgnoreNegativeScenarioEffects` or `IgnoreNegativeItemEffects`.

### 4.5 Items, summons, difficulty
- **ItemCard (164):** `Slot` (SmallItem, OneHand, TwoHand, Body, Head, Legs, QuestItem), `Usage` (Consumed, Spent, Unrestricted), `Trigger` (DuringOwnTurn, PassiveEffect, EntireAction, SingleTarget, SingleAbility, OnAttacked, AtEndOfTurn), and `Data` (`Abilities`, or `Overrides` + `CompareAbility`).
- **HeroSummon (41):** `HealthTable` (by character level) or `Health`, `Move`, `Attack`, `Range`, plus optional Shield, Retaliate, Flying, OnAttackCondition and auras.
- **Difficulty:**
  - Campaign: Easy −1, Hard +1, Brutal +2, Deadly +3 to scenario level; *Healthy* = hero HP ×1.5; *Blessed* = 3 bless cards in the deck.
  - Guildmaster adds *Peaceful* (`Threat: 0.75`).
  - The engine reads the active difficulty from game state.

### 4.6 Scenarios and objectives
- **Campaign:** a `Quest` YML (chapter, unlocks, `ScenarioPool`) points to `CustomLevels\Scenario_Campaign_NNN.lvldat`. The map, monsters and objectives live in the `.lvldat` (§5).
- **Guildmaster:** `Scenario` YML with procedural `Rooms` (threat budgets, monster groups, obstacles, traps), plus `ScenarioLayout.Objectives` and `ScenarioModifiers`.
- **Objective types (17):**
  - In YML: KillAllEnemies, XCharactersDie, LootX, ReachRound, ActorReachPosition, DestroyXObjects.
  - Only in `.lvldat`: CustomTrigger, ActivatePressurePlateX, AnyActorReachPosition, ActorsEscaped, AllCharactersMustLoot, XActorsHealToMax, RevealAllRooms, ActivateXSpawners, DeactivateXSpawners, ActorsNotInAllRooms, KillAllBosses.
  - Each needs a rounds-to-goal model in the objective evaluator ([metrics.md](metrics.md)).
- **Objective fields:** `Result` (Win/Lose), `KillAmount: [1,1,1,1]` (per party size ⓘ), `Filter` (PlayerClasses, EnemyClasses, ActorType), `LootType`/`LootAmount`, `ReachRound`, `ActorAmount`, `DestroyAmount`, `ObjectClasses`.
- **Scenario modifiers** include SetElements, TriggerAbility, ApplyConditionToActor, ApplyActiveBonusToActor, AddConditionsToAbilities, AddModifierCards and Teleport.

## 5. `.lvldat`: serialized game state ⚠
- **Format:** MS-NRBF, the .NET **BinaryFormatter** format.
  - Header bytes: `00 01 00 00 00 FF FF FF FF 01 00 00 00 00 00 00 00`.
  - Library: `ScenarioRuleLibrary, Version=0.0.0.0`.
  - Root object: `ScenarioRuleLibrary.CustomLevels.CCustomLevelData` (`Name`, `YMLFile`, `DLCUsed`, `ScenarioState`, `LevelMessages`, `LevelEvents`, …).
- **It holds the game's own runtime `ScenarioState`:**
  - Board: `CMap`, `CMapTile`.
  - Actors: `PlayerState`, `EnemyState`, `EnemyClassState`, `HeroSummonState`.
  - Objects: doors, traps, chests, gold, obstacles, terrain, pressure plates.
  - Decks and elements: `AttackModifierDeckState`, `AbilityDeckState`, `ElementInfusionBoardManager`.
  - Rules: `CObjective_*`, `CScenarioModifier*`, spawners (`CSpawner`, `SpawnerData`, `SpawnRoundEntry`).
  - `CAIFocusOverrideDetails`, in 100 of the 156 levels.
  - An RNG state: `Extensions+RandomState`.
- **Never load it with BinaryFormatter.** A crafted file can run code, and .NET 9 and later removed the formatter. If offline maps are ever needed, read the records with the `System.Formats.Nrbf` decoder, which never instantiates types ⓘ (check the package when it's used).
- **Preferred source:** the plugin's live snapshot gives the map, objectives and focus overrides. Use `.lvldat` only for offline simulator test scenarios.
- **Honest mode:** ignore `RandomState` and the deck order inside the deck states.
- **Bonus for Phase 0:** this type list is a ready-made outline of the snapshot graph for `docs/game-internals.md`.

## 6. Language CSVs
- **Columns:** `Key, English [en-GB], French, German, Spanish`.
  - DLC `LangUpdate.csv` files add Polish, and name the key column `Key` (JoTL) or `Keys` (Solo).
  - So: take column 0 as the key, and find English by its header.
- **Quoting:** RFC 4180 (`""` escapes; commas and line breaks inside quotes). Use a real CSV parser.
- **Rich text:** strip tags (`<sprite name=XP1>`, `<nobr>`, `<color=…>`) for plain display.
- **Use:** ID → `LocKey` → English name. This resolves the display names in `Player.log` (`InoxGuardID` → `$InoxGuard$` → "Inox Guard"), which settles identity resolution in [player-log-format.md §5](player-log-format.md#5-identity-resolution).

## 7. Importer rules (Phase 0)
1. **Layering:**
   - Load in the game's order (§2): `Global`, each DLC's `Global`, `Shared`, each DLC's `Shared`, the mode (`Campaign` or `Guildmaster`), each DLC's mode folder.
   - Within a layer, files load in ordinal path order.
   - **Duplicate IDs, as in the game:**
     - A monster (`Enemy`): the **first** definition wins, and the later file is reported as ignored.
     - Everything else: the later definition replaces the earlier one (difficulty settings by mode and key), and the override is reported. The game patches field by field instead, which gives the same result because every overriding file in the export is complete.
   - Your export has 11 duplicates in Campaign and 2 in Guildmaster. The Campaign ones are 8 boss monster cards and 2 monsters in both `Shared` and `Campaign`, plus Jaws of the Lion's `AMC_Fire_P2` over the base card. One of the 2 monsters is a boss whose `Campaign` file doubles the health multipliers; the game uses the `Shared` one.
2. **Tolerant parsing:**
   - Dispatch by `Parser:` and map from a generic node tree, tolerating the quirks in §3.
   - Problems become `ImportDiagnostics` with the file path, never exceptions, and one bad file never stops the others.
   - Only I/O errors propagate, so a partial database can't pass for a complete one.
3. **Lossless:** typed fields for what the engine uses now; the raw node is kept for everything else, including every repeated key.
4. **Text:**
   - Keys are case-insensitive, and DLC `LangUpdate` files override base strings ⓘ.
   - A malformed CSV row costs only the line it starts on, and is reported by line number.
5. **Spot checks against the real export** (`RealExportTests`, which run when `GHCOACH_EXPORT_DIR` is set):
   - Both modes import with no errors, and the catalogue counts match.
   - Every monster has `Level0`–`Level7`.
   - The Brute's HP table and hand size.
   - Inox Guard normal and elite at level 0.
   - The Standard deck's 20 cards.
   - Trample's bottom half is Lost with 2 XP.
   - Every class and monster has an English name, except the internal `PropDummyObject`.
   - The classes from your logs load.
   - Both duplicate monsters keep their `Shared` definition.
   - A printout of every ability type, with the rare ones listed in full.
6. **Purity:** the parsers are pure (text in, records out). File access sits behind an `IExportSource`, so the engine stays I/O-free.

## 8. Open questions
- What the AoE tag `E` means, and how the doubled-width axes map onto the in-game grid (check against a snapshot). The game's grid is odd-r offset ([game-internals.md §4.3](game-internals.md#43-hexes)).
- Exact semantics of `*IsBase` on monster cards.
- What indexes `KillAmount` (party size 1–4?).
- The four missing level-5 cards.

**Answered 2026-11-18** (by the decompile, [game-internals.md](game-internals.md), and by comparing files):
- **Campaign vs Guildmaster monsters:** 107 of the 111 monster files that exist in both differ, almost all only in `StandeeLimit` (Campaign 4/6/10 like the board game, Guildmaster 16). 9 files also differ in abilities, health or card lists (bosses and DLC monsters). So stats must be read per mode.
- **Repeated keys:** the game keeps them all, and each loader decides. On card halves, `Abilities` and `Infuse` accumulate and `XP` keeps the last value. That matches the importer.
- **Stray indentation:** the game reads ` Level3:` as top-level, the same as the importer's repair. Its parser accepted all 3,415 files.
- **Ability types:** 107 type keys plus `AbilityType:`; a later one wins (§3). The importer now uses the game's list.
- **Formula rounding:** round half away from zero by default (`RoundingType` can say floor or ceiling), then clamp to `MinValue`/`MaxValue` (§4.3). The importer reads and applies all of these.
- **DLC `Global` over base:** yes. A DLC file patches the base entry field by field, so JoTL's `AMC_Fire_P2` wins in both modes.
- **Duplicate monster IDs:** the game keeps the first (§7.1), and so does the importer now.
