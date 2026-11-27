# P2-M5 plan: objectives, V(s) v1 and the Win% tile

> **Correction (2026-11-21):** the plugin's `result` line (§3.1) never got written, so it was removed. The two `Choreographer` postfixes ran after the game's coroutines had already set `IsRestarting`, which the guard read as "restarting". The outcome now comes from the game's own `SEventActorFinishedScenario` event (`ScenarioResult` is `Win`, `Lose` or `Resign`), which every journal has; a resign shows "Surrendered" with no chance.
>
> **Status (2026-11-20): built, first version.** What was built and what the saved journals showed is in [phase-2-plan.md](phase-2-plan.md) §3d. Differences from this plan: `WinDrivers` carries `damageNeeded` and `roundsToSurvive` (both nullable) instead of `enemyHealthLeft`; kills come from the stats' kill count rather than an `ActorOnDeath` event; and the acceptance line about a dip in round 17 became "the chance falls where the race shortens" (see §3d). Part of [phase-2-plan.md](phase-2-plan.md) (milestone P2-M5). The steps in §4 are in build order. Each step is test-first and ends green. Facts about the game cite the decompiled sources in `decompiled/` (git-ignored).

## 1. Goal and scope
- **Goal.** Show, while you play, the chance the party wins this scenario, why, and how that chance moved round by round. The same number is the `P(win | s)` that WPA and accuracy (Phase 4) will use, so it must be cheap and explainable.
- **In scope:**
  - The scenario's objectives in the journal.
  - The scenario's result in the journal.
  - An objective model (what is left to do, and by when).
  - V(s) v1: a hand-tuned "damage race" with no learned weights.
  - A Win tile with the chance, a per-round sparkline, the objectives and one line of drivers.
  - An `outlook` command to check it on saved journals.
- **Out of scope:**
  - Learned weights and calibration (Phase 5, once there are enough outcomes).
  - WPA, accuracy and key moments (Phase 4).
  - The exact stamina recursion (P2-M6). V(s) uses `StaminaMath.TurnsLeft` until then, behind one function, so M6 swaps it in.
  - Per-hex threat.
- **One tile, not two.** The roadmap lists an Objective tile and a Win% tile. They share every input, so they are one tile, `win`, titled "Win chance". It shows the objectives as its rows. *(Decision: overrule it if you want them split.)*

## 2. What the game gives us (checked in the decompiled code)
- **The objectives:** `ScenarioManager.CurrentScenarioState.WinObjectives` and `.LoseObjectives`, each a `List<CObjective>` (`ScenarioRuleLibrary/ScenarioState.cs:112`).
  - Common auto-properties (`CObjective.cs`): `ObjectiveType` (enum `EObjectiveType`, 18 values), `Result` (Win/Lose), `IsComplete`, `UnableToComplete`, `IsActive`, `IsHidden`, `IsOptional`, `EnoughToWinAlone`, `WinsDespiteExhaustion`, `ActivateOnRound`, `RoundActivatedOn`.
  - All of them are auto-properties, so `ObjectSnapshot`'s rule (fields and auto-properties only, never game code) can read them.
- **Progress, by type:** all auto-properties, and the plugin must not call `GetObjectiveProgress`. `CObjective_KillAllEnemies.GetObjectiveProgress` calls `CheckObjectiveComplete`, which writes `IsComplete`, so calling it would change game state.
  - `KillAllEnemies`: `CurrentKills`, `ValidTargets`, `CheckedEnemies`. `ValidTargets` counts hidden monsters and monsters still to spawn.
  - `ReachRound`: `ReachRoundNumber`, `CountFromActivationRound`, plus `RoundActivatedOn`. It is complete at the end of round `ReachRoundNumber (+ RoundActivatedOn when counted from activation)`.
  - `LootX`: `LootAmount` (a list per party size), `CurrentLootedAmount`.
  - `DestroyXObjects`: `DestroyAmount` (list), `CurrentObjectsDestroyed`.
  - `XCharactersDie`: `KillAmount` (list), `CurrentKills`.
  - Per-party-size lists are indexed `max(0, partySize − 1)`, where `partySize = CurrentScenarioState.Players.Count` (`CObjective_LootX.cs:131`).
  - `KillAllBosses` keeps no counters. Its progress comes from the monsters, so the engine computes it from the live line and the rules' `MonsterKind.Boss`.
- **What the player sees (honest mode):**
  - The objective panel shows only objectives that are active and not hidden (`MissionObjectiveContainer.cs:121`).
  - For `KillAllEnemies` and `KillAllBosses` it draws a progress bar **without the "x of y" text** (`MissionObjectiveUI.cs:93`). So the plugin writes the bar's fraction for those, never `ValidTargets`.
- **How the game decides the result:** `ScenarioState.CheckObjectivesComplete` (`ScenarioState.cs:1562`), checked in this order:
  1. Any active, complete lose objective other than ReachRound: lose.
  2. Any complete win objective with `EnoughToWinAlone`: win.
  3. Any non-optional win objective that is `UnableToComplete`: lose.
  4. All win objectives optional or complete: win.
  5. An active, complete ReachRound lose objective: lose.
  - Separately, when every character is down, the party loses, unless every win objective has `WinsDespiteExhaustion` and is met (`Choreographer.cs:9199`).
- **The end:** `Choreographer.WinScenario(bool forceUI = true)` and `LoseScenario(bool forceUI = true)` (GH.Runtime, global namespace, `Choreographer.cs:12788` and `:12853`). Each starts a coroutine that exits early when `IsRestarting` or `ScenarioRuleClient.ScenarioRuleClientStopped`.
- **Outcomes in the saved journals:** today nothing says win or lose. `SEventActor/ActorFinishedScenario` appears in 3 of the 8 journals (`journal-3`, round 6; `journal-1027`, round 14; `journal-map`, round 20, after two characters were exhausted with `NoMoreCards`). Those 3 look like wins. The others stop mid-scenario. **So there are no losses to learn from yet.** V(s) v1 is hand-tuned and the `result` line starts collecting labels.

## 3. Design
### 3.1 Plugin (needs a reinstall and a new scenario before it shows up)
- **`live.objectives`:** written with every `live` line, in Win then Lose order. Only active and not hidden ones, matching the panel. One object each:
  - Always: `type` (enum name), `result` (`win`/`lose`), `complete`, `unable`, `optional`, `enoughToWinAlone`, `winsDespiteExhaustion`.
  - `KillAllEnemies`: `fraction` = `CurrentKills / ValidTargets`, rounded to 3 decimals. Only when `CheckedEnemies` and `ValidTargets > 0`; otherwise absent.
  - `ReachRound`: `reachRound`, `countFromActivation`, `roundActivatedOn`.
  - `LootX`, `DestroyXObjects`, `XCharactersDie`: `current` and `target`. The plugin resolves `target` from the list with `Players.Count` (pure field reads), so readers never need the party size.
  - Every other type gets only the common fields (`complete` is its progress).
  - Built by a new `ObjectivesSnapshot` in `GhCoach.Contracts`, using reflection like `StateSnapshot` (`Member`, `Items`). It reads fields and auto-properties only. An objective that throws while being read is skipped, and anything unreadable is left out (fail closed).
  - `LiveSnapshot.ToJson` gets the `ScenarioState` (the plugin already has `_stateGetter`).
- **New line kind `result`:**
  - Shape: `{"v":1,"kind":"result","round":N,"result":"win"|"lose","t":ms}`.
  - Source: a Harmony postfix on `Choreographer.WinScenario` and `LoseScenario`, patched by type name `"Choreographer"` with the existing fail-soft `Patch` helper.
  - Skip it when `IsRestarting` or `ScenarioRuleClient.ScenarioRuleClientStopped` reads true.
  - Write once per scenario: reset the flag on the `StartScenarioEffects` phase.
  - It runs on Unity's main thread. `JournalWriter` is a `BlockingCollection`, so it's safe from both threads.
- **Docs:** [journal-format.md](journal-format.md) §2 (the new kind) and §4 (the `objectives` field).

### 3.2 Engine: reading
- `JournalKind.Result`. `JournalReader` reads `result` and `round`.
- `ScenarioSegment.Result` (`"win"`, `"lose"` or null). The `Finished` property also becomes true on a result line.
- `LiveObjective` record plus `LiveObjectives.From(JournalEvent live)` in `Journal/`. A missing `objectives` field gives `ObjectivesKnown = false`, which is every journal written so far.
- **Round starts:** `ScenarioSegment.RoundStarts`, a list of `RoundStart(int Round, int EventCount, JournalEvent Live)`.
  - Recorded at the first `live` line of each round in `SelectAbilityCardsOrLongRest`, or the first `live` line of a round when a journal resumes mid-round.
  - Same pattern as `ActiveCardsStamp`.
  - It gives the per-round history and the round-start threat forecast.

### 3.3 Objective model (`Engine/Evaluators/ObjectiveModel.cs`)
Each objective becomes a **need**. Before the plugin update (`ObjectivesKnown = false`), assume one win objective, `KillAllEnemies` with no fraction, and say so on the tile.

| Objective | Need | Notes |
|---|---|---|
| `KillAllEnemies` (win) | **Damage** `N` = the summed health of living visible enemy-faction monsters, plus unseen `U` | See the unseen-work rule below |
| `KillAllBosses` (win) | **Damage** `N` = the summed health of living bosses (`rules.Monsters[class].Kind == Boss`) | |
| `DestroyXObjects` (win) | **Damage** `N` = `(target − current)` × the mean health of visible `Object` monsters | Unmodelled when none is visible |
| `ReachRound` (win) | **Survive** `L` rounds, `L = reachRound + (countFromActivation ? roundActivatedOn : 0) − R + 1` | `R` = the live round |
| `ReachRound` (lose) | **Deadline** `L_lose`, the same formula | Win must come first |
| `XCharactersDie` (lose) | **Deadline**: the party falls when `target − current` more characters drop | Uses the horizons in §3.4 |
| anything else (`LootX`, `CustomTrigger`, reach a position, pressure plates, escape, spawners, …) | **Unmodelled** | Its progress is shown, but no chance |

- **Unseen work for `KillAllEnemies`:**
  - `K` = enemy-faction deaths so far (`SEventActor` `ActorOnDeath`, `ActorType` Enemy, not summons).
  - `meanHP` = the mean max health of the enemies seen so far.
  - With `0 < fraction < 1`: `U = max(0, K·(1 − fraction)/fraction − visibleAlive) × meanHP`.
  - Otherwise `U = 0`, with a note that rooms not yet opened may hold more.
  - Known gap: an objective `Filter` (nested object) can limit which enemies count. v1 counts all enemies.
- **Combining objectives:**
  - Required win objectives (non-optional): the chance is the **minimum** of their chances. "The hardest one decides", which is safer than a product, since they share the same party.
  - An `EnoughToWinAlone` objective: `max(required, alone)`.
  - Optional objectives: shown, not counted.
  - Any required one unmodelled: no chance (availability `unmodelled`), progress only.
- **Known outcome:** a `result` line gives 1 or 0. All characters down gives 0. A met win rule with no lose rule met gives 1.

### 3.4 V(s) v1: the damage race (`Engine/Evaluators/WinChance.cs`, `PartyOutlook.cs`)
For each living character `c` (from the live line; summons fold into their owner via `SummonOwners`, damage and all):

- **Damage rate per round** `r_c = (D_c + k·r0) / (n_c + k)`.
  - `D_c` = effective damage (dealt minus overkill) of `c` and its summons in completed rounds.
  - `n_c` = completed rounds `c` has been in.
  - `r0` = the prior rate measured in step S3.
  - `k = 2`.
- **Party spread per round:**
  - `σ² = (n·s² + k·(cv0·Σr)²) / (n + k)`.
  - `s²` = the sample variance of the party's effective damage per completed round (`ScenarioReport.EffectiveDamageByRound`).
  - `cv0` = the prior coefficient of variation from S3.
- **Horizon** `h_c = min(t_c, u_c)`: the rounds `c` can still contribute.
  - **Cards:** `t_c = StaminaMath.TurnsLeft(hand, discard + roundCards, longResting)`, the same as the Pace tile. M6 replaces it.
  - **Health:** `u_c = HP_c / i_c` when `i_c > 0`, else 99.
    - `i_c = max(0, x_c − heal_c)`.
    - `x_c = (n_c·obs_c + k·fc_c) / (n_c + k)`.
    - `obs_c` = enemy damage taken per completed round.
    - `fc_c` = the Threat forecast's expected damage at the latest round start, a full round. Without a map, use `x0` from S3.
    - `heal_c` = healing received per completed round.
  - The limit kind is `cards` or `health`, whichever is smaller.
- **When the race ends:** `H_end = min(H_party, H_x, L_lose)`.
  - `H_party = max_c h_c` (all characters down), unless every win objective `winsDespiteExhaustion`.
  - `H_x` = the `X`-th smallest `h_c` for an `XCharactersDie` lose objective.
  - `L_lose` = a ReachRound deadline.
  - Remember what set it, for the drivers line.
- **Damage need `N`:**
  - `μ = Σ_c r_c · min(h_c, H_end)`.
  - `V = σ² · Σ_c (r_c/Σr) · min(h_c, H_end)`.
  - `P = Φ((μ − N) / sqrt(V + (τ·N)²))`.
  - `τ = 0.15` is model doubt, so the tile never shows 100% while a fight is open.
  - `N = 0` gives `P = 1`.
- **Survive need `L`:**
  - `P = Φ((H_party' − L) / (1 + 0.25·L))`.
  - `H_party'` = `H_party` capped by any deadline.
- **Drivers** (kept for the tile and the `outlook` command):
  - `N`.
  - `Σr` (party damage per round).
  - `roundsNeeded`, the first `r` where `Σ_c r_c·min(h_c, r) ≥ N`, else null.
  - `H_end`, and who or what limits it: a character and `cards`/`health`, or `deadline`/`characters`.
- **`Φ`:** a standard normal CDF via an `erfc` rational approximation (error below 1.2e-7). .NET has no `erf`.
- **Constants:** `r0`, `cv0`, `x0`, `k`, `τ` and the survive spread live in one `OutlookSettings` record, marked *(tune)* in [metrics.md](metrics.md).
- **Not modelled in v1 (listed on the tile footnote):**
  - Party shields and monster shields (damage is before shields).
  - Turn order inside a round.
  - Healing as part of the race (it is only in `heal_c`).
  - Boss special rules.
  - Summons' own health.
  - An objective `Filter`.

### 3.5 Host
- **`tiles.win`:** `WinTile(string Availability, int Round, double? Chance, string? Result, bool ObjectivesKnown, int FirstRound, ImmutableArray<double> ByRound, ImmutableArray<ObjectiveRow> Objectives, WinDrivers? Drivers)`.
  - `Availability` is one of `ok`, `no-live`, `loading`, `missing`, `failed`, `unmodelled` or `over`.
  - `ObjectiveRow(string Type, string Result, bool Complete, bool Optional, double? Progress, string? Detail, bool Modelled)`.
    - `Detail` is plain text such as "round 7 of 10" or "3 of 5".
    - `Progress` is the fraction 0 to 1, or null when unknown.
  - `WinDrivers(int EnemyHealthLeft, double PartyDamagePerRound, double? RoundsNeeded, double RoundsLeft, string LimitKind, string? LimitedById, string? LimitedByName)`.
  - Rounding as in the other tiles: chances to 4 decimals, rates to 3.
- **History:** `ByRound` holds the chance at each `RoundStart`, using the events up to its `EventCount`.
- **Speed:**
  - A round start never changes once it is past, so memoise its chance and its threat forecast on the round-start `JournalEvent`, with a `ConditionalWeakTable` (the events are immutable).
  - Budget: under 1 s the first time a round start is seen, and under 50 ms per tick after that. Add both to `RealJournalHostTests`.
- **`GhCoach.Host outlook --journal <file> --rules <dir>`:** prints, per round start, the chance and the drivers, and at the end the result if one is known. Same style as `agree`.

### 3.6 Overlay
- `TILE_IDS` gains `win`, at the end, so saved layouts keep their places.
  - `TILE_SPECS.win`: 360×240, minimum 280×112.
  - Update the default-layout test: `threat` and `win` now share the second column.
  - Update the e2e test (seven tiles).
- **`WinTile.tsx`:**
  - The chance, large.
  - The sparkline. `Sparkline` gains an optional fixed `max` (1 for a chance) so 40% isn't drawn as the top.
  - The objectives as rows with a bar (`t-bar`).
  - One drivers sentence, for example: "Needs about 38 enemy health; the party deals about 11 a round, so about 4 rounds; cards and health last about 5 (Plagueherald's cards first)."
  - Notes for `unmodelled`, for "objectives assumed (update GhCoach)", and for `over` (Won / Lost).
  - Colours as in the other tiles: amber for the chance, blood when it is under 25%, moss when it is over 75%.
- zod schema for `tiles.win`, and `WinTile.test.tsx`. Regenerate the golden files with `GHCOACH_UPDATE_GOLDEN=1`.

## 4. Build order
| Step | What | Done when |
|---|---|---|
| **S1** | **Plugin + Contracts:** `ObjectivesSnapshot` (honest rules: active and not hidden only; kill objectives as a fraction only; `ValidTargets` never written), `JournalLine.Result`, the `Choreographer` postfixes, `journal-format.md`. Tests in `GhCoach.Contracts.Tests` use fake objective classes shaped like the game's (auto-properties) | Contracts tests green; the plugin builds; the installer is rebuilt and copied to the share (standing rule) |
| **S2** | **Engine reading:** `JournalKind.Result`, `ScenarioSegment.Result` and `RoundStarts`, `LiveObjectives` | Reader, segmenter and parser tests green, including the old journals (no objectives, no result) |
| **S3** | **Priors from the saved journals:** `r0` (mean effective damage per character-round, summons folded in), `cv0` (party per-round coefficient of variation), `x0` (mean enemy damage per character-round). A one-off scratch script over `captures/raw` | The three numbers and how they were measured are written in [metrics.md](metrics.md) and in `OutlookSettings` |
| **S4** | **Evaluators:** `ObjectiveModel`, `PartyOutlook`, `WinChance`, `Φ` | Unit tests green, including the property tests below |
| **S5** | **Host:** the Win tile, memoisation, protocol and golden files, the `outlook` command | Host tests green; `outlook` runs on all 8 saved journals with no NaN; the real-journal checks in §5 pass |
| **S6** | **Overlay:** `WinTile`, `Sparkline.max`, the layout spec, tests, e2e | `vitest`, typecheck, lint, prettier and `npm run e2e` green |
| **S7** | **Docs and ship:** [phase-2-plan.md](phase-2-plan.md) §3d (as built), [overlay-protocol.md](overlay-protocol.md), [metrics.md](metrics.md) (symbols `r_c`, `h_c`, `N`, `H_end`), [roadmap.md](roadmap.md); installer rebuilt and copied (list first, check SHA-256) | Full .NET suite and overlay suite green |

- **S4 property tests** (each a small built state):
  - The chance falls as enemy health rises.
  - It rises with more cards or more health.
  - It falls as a ReachRound deadline comes closer.
  - No enemies left on a kill objective gives 1. All characters down gives 0. A `result` line gives 1 or 0.
  - Two required objectives give the lower chance; an `EnoughToWinAlone` objective can lift it.
  - An unmodelled required objective gives null.
  - The prior dominates at round 1 and the observed rate by round 4 (`k = 2`).
  - `Φ` against known values (0 gives 0.5, 1.96 gives 0.975).
- **S1 tests:**
  - Hidden and inactive objectives are not written.
  - Kill objectives carry no counts.
  - `target` is taken from the party-size list.
  - An objective whose getter throws is skipped.
  - `result` line format.
  - Only one result per scenario.

## 5. Acceptance (the P2-M5 gate)
- Every test suite green, plus the e2e run.
- **On the saved journals (`outlook`):**
  - For each of the 3 finished scenarios, the chance at the start of their last round is at least 80%.
  - No round gives NaN or a value outside 0 to 1.
  - `journal-map` shows a visible dip in round 17, when the Plagueherald ran out of cards.
- Speed as in §3.5, measured by `RealJournalHostTests`.
- **After you play with the new installer (§7):**
  - The tile's objectives match the game's objective panel.
  - The journal has a `result` line.
- **Not a gate for v1:** calibration. With a handful of outcomes a Brier score means nothing. The `result` lines are collected for Phase 5, and `outlook` prints the outcome next to the curve so it can be eyeballed.

## 6. Constants to tune
| Constant | Starting value | Where it comes from |
|---|---|---|
| `r0`, `cv0`, `x0` | measured in S3 | the saved journals |
| `k` (shrinkage, in rounds) | 2 | hand-set: the prior weighs as much as two rounds of play |
| `τ` (model doubt) | 0.15 | hand-set: keeps open fights off 0% and 100% |
| survive spread | `1 + 0.25·L` rounds | hand-set |
| colour bands | under 25% blood, over 75% moss | hand-set, the same 25% as the Threat tile |

## 7. What needs you
1. **After S1:** install the new build on the gaming PC and play one or two scenarios. One with an objective that isn't "kill all enemies" (a ReachRound or loot scenario) is the most useful, and a lost one is worth even more. Check that the overlay's objectives match the game's panel. Copy the journals into `captures/raw/` as before.
2. Nothing else blocks S2 to S7. They run on the saved journals with the "objectives assumed" fallback.

## 8. Risks
| Risk | Mitigation |
|---|---|
| Too few outcomes to know if the numbers are right | The tile says "estimate"; `outlook` shows curve and outcome together; `result` lines collect labels for Phase 5 |
| Objectives v1 can't model (custom triggers, escorts, pressure plates, loot) | Shown with progress and no chance (`unmodelled`); counted on the tile, never guessed |
| Monsters behind closed doors make the work look smaller | The objective bar's fraction scales the work up (§3.3); before it moves, the tile notes that more may come |
| Reading objectives changes game state | Auto-properties and fields only; never `GetObjectiveProgress` or `CheckObjectiveComplete` (they write `IsComplete`) |
| Leaking hidden information | Only what the game's panel shows: hidden and inactive objectives are left out, kill objectives as a fraction |
| Early-round rates are noise | Shrink toward the measured prior (`k = 2`) |
| History is slow to rebuild every tick | Memoise each round start; budgets checked on real data |
| The win hook fires on a restart | Skip when `IsRestarting` or the rule client has stopped; one result per scenario |

## 9. Decisions taken (overrule any of them)
1. One `win` tile carries the objectives; no separate Objective tile.
2. V(s) v1 is the damage race in §3.4: explainable, no learned weights, not calibrated.
3. Required objectives combine by their minimum chance, not their product.
4. Only kill, boss, destroy and survive objectives get a chance in v1; the rest show progress only.
5. Objectives come from the plugin's `live` line, filtered the way the game's own panel filters them. Until the plugin is updated the tile assumes "kill all enemies" and says so.
