# Roadmap

> Each phase ends in an **exit gate**: a check that has to pass before the next phase starts.
> Durations are rough solo-developer estimates.
> Related docs: [architecture.md](architecture.md) · [metrics.md](metrics.md) · [player-log-format.md](player-log-format.md) · [journal-format.md](journal-format.md).

**Why journal-first (changed 2026-11-19):** the plan was to deliver Phase 1 from `Player.log` alone, with nothing installed in the game. The read-only plugin turned out to be cheap to build and stable in Phase 0 (six real runs, no crashes of its own), and the log can't give hands, piles or the board. So Phase 1 reads the plugin's journal, and the `Player.log` tailer became a fallback to build only if a game patch breaks the plugin ([phase-1-plan.md §8](phase-1-plan.md)).

## Phase 0: Setup and feasibility (1–2 weeks)
- [x] Research and design docs (2026-11-18).
- [x] **Share access for Claude Code:** decided 2026-11-18 to approve read prompts manually (see *Your actions* #1).
- [x] **Export YML** (2026-11-18): 3,575 files in `\\REALITYWARP-GAM\Gloomhaven\ModdingExport`, catalogued in [yml-export-format.md](yml-export-format.md).
- [x] **Preserve the only full combat log** (2026-11-18): `Player-prev.log` (the June 16 co-op session) copied to the git-ignored `captures/raw/` ([captures/README.md](../captures/README.md)).
- [x] **YML importer v0** (2026-11-18) on .NET 10: pure parsers behind an `IExportSource`, following [yml-export-format.md §7](yml-export-format.md#7-importer-rules-phase-0).
  - **Your full export loads with no errors in both modes:** Campaign + both DLCs reads 1,769 files; Guildmaster reads 1,721.
  - **Contents:** 21 classes, 607 class cards plus the long rest, 165 monsters with all 8 levels, 85 modifiers, 218 perks, 164 items.
  - **Quirks it tolerates and reports:** stray indentation in 29 enemy files, repeated keys, and modifiers listed before the ability type ([§3](yml-export-format.md#3-conventions-every-parser-needs)).
  - **Tests:** unit tests plus 13 real-export spot checks. Line coverage of the engine is 97.7%.
- [x] **Decompile** (2026-11-18) `GH.Runtime`, `ScenarioRuleLibrary`, `MapRuleLibrary` and `SharedLibrary` with the ILSpy CLI into the git-ignored `decompiled/`. Findings are in [game-internals.md](game-internals.md):
  - **The game keeps a typed event log** (`SEvent`: damage, heals, modifier draws, discards, losses, phases). It becomes the plugin's primary tap, replacing `AddToSimpleLog`.
  - **State graph:** one root (`ScenarioManager.CurrentScenarioState`) with a deep-copy constructor. Phase machine: `PhaseManager.SetNextPhase`. Hexes: odd-r offset coordinates.
  - **Honest mode** has to drop four RNG states and must not use the order in one modifier-event field.
  - **Importer questions answered.** One real bug: for duplicate monster IDs the game keeps the *first* definition, and the importer kept the last.
- [x] **Importer follow-ups** (2026-11-19, TDD), so the importer now matches the game's loader:
  - It loads layers in the game's order, and the first monster definition wins.
  - The ability type comes from the game's 107 type keys plus `AbilityType:`, and the last one wins.
  - Stat formulas read every field and are evaluated with the game's rounding and limits.
  - The real-export tests pass.
- [x] **Log grammar, mostly** (2026-11-19): rows 17–28 added to [player-log-format.md](player-log-format.md) from masked templates of the saved session. Still unseen: pierce, short rest, exhaustion, doors, spawns, scenario end ([§7](player-log-format.md#7-not-observed-yet-phase-0-checklist)). Redacted fixtures are still to do.
- [x] **Hello-world plugin** on BepInEx 5.4.23.6. **Built and first run 2026-11-19:** `src/GhCoach.Bridge` loads, both hooks attach, and it journaled 1,088 typed events and phase lines with no player names. The run ended in a game crash (`Stack empty` in `GameState.EndTurnCheckNextActorAndMoveToNextPhase`, after a recover-discarded-cards potion was used mid-turn). It reproduced with no plugins installed, so it's a game bug, not the plugin. To avoid it, don't use that potion mid-turn. **Second run, same day:** 2 rounds played with no problems: 2,777 lines, none unparseable, every phase seen, 21 event types, no errors. **Third run, same day, with scenario-state snapshots** (one per phase change, honest-mode whitelist): 188 snapshots, all populated (4 players, the boss, a summon, the element board, hands, piles, modifier-deck counts), no names, and the boss's health change in the snapshots (63) equals the replayed event damage (63). **Fourth run (multi-monster scenario):** the snapshots show that `ScenarioManager.CurrentScenarioState` is only refreshed at the start of each round (`SelectAbilityCardsOrLongRest`): player health, hands, piles and monster health stay frozen in between, and the cards played this round are never filled in. So the snapshot is exact at round start but stale mid-round. **Fifth run, with live snapshots** (`kind: live`, read from the running actors): health, hand, this round's cards and discard now change mid-round, monster health falls as damage lands, the element slots are named (Fire, Ice, Air, Earth, Light, Dark, Any) and the plugin log shows no failures. The tile lookup works (revealed monsters were shown, none withheld). **Door test (sixth run):** a round that opened a door began with no monsters in the live list, then three appeared once the door was opened, and the plugin log never reported a withheld monster. So, in this scenario at least, the game doesn't put monsters from unopened rooms in its actor list, and the fog-of-war filter stays only as a safety net that has never fired. Event damage includes overkill: 29 damage dealt against 19 health left, the extra 10 being overkill. The replay now splits it (the event's own `Health` after the hit goes below zero on a kill, so overkill is what's below zero): 19 effective plus 10 overkill, matching the live monster health. The two checks still open are listed on their own below. Prerequisite done 2026-11-18: BepInEx is installed and loads, and `BepInEx\plugins` is shared as `\\REALITYWARP-GAM\plugins` ([gaming-pc-setup.md](gaming-pc-setup.md)).
  1. Postfix `SEventLog.AddEvent` (typed events) and `PhaseManager.SetNextPhase` (round-start snapshot), and write both to NDJSON ([game-internals.md §3](game-internals.md#3-hook-targets-exact-signatures)).
  2. Verify in a solo scenario: done, with no stutter in a real scenario on plugin 0.2.0 (2026-11-22).
- [ ] **Plugin in co-op:** one co-op session with no desync and no frame hitches. It needs a friend.
- [ ] **Fog-of-war filter:** a scenario that really hides monsters. The filter has never fired.
- [x] **Journal replay** (2026-11-19, TDD): `JournalReader` and `ScenarioStats` in `src/GhCoach.Engine/Journal/` turn the plugin's journal into per-actor stats (damage dealt, damage taken, self-damage, damage prevented, healing given and received, average modifier effect, damage per round). Replaying the saved 2-round run reproduces the game's own numbers (total 42 damage to the boss, split by attacker, including a summon). To re-run that check, set `GHCOACH_JOURNAL` to `captures/raw/2026-11-19-journal.ndjson`. To see the table yourself: `dotnet run --project src/GhCoach.Cli -- journal <path-to-journal.ndjson>`. Line coverage of the engine is 98.2%.
- [x] **Oracle spike** (2026-11-19): **yes, as a dev-time reference.** The game's own rules code loads and runs under .NET 10 outside Unity (a stand-in for 22 Unity members), parses 2,093 of 2,104 rules files, builds classes and actors, applies damage and runs the attack-modifier draw and expression. It can't ship (it needs the player's own game files), so it generates golden test cases for the C# engine. A whole-scenario run is not tried. Details: [game-internals.md §7](game-internals.md#7-rules-oracle-feasibility); tool: [`tools/rules-oracle/`](../tools/rules-oracle/README.md). **It found two errors in `ModifierDeckOdds`, now fixed (2026-11-19, TDD):** a multiplier applies to the base plus the additions drawn with it, and advantage and disadvantage work as described in §7.3. The corrected odds agree with the game's real draw code over 40,000 runs per mode (largest gap 0.003), and with all 72 recorded attack-modifier events, including the old "base 18, ×2, final 18" mystery: the target replaced the ×2 with +0 before it applied.
- **Exit gate (met):**
  - A full-scenario journal with events and snapshots.
  - The YML importer loads your party's classes and the scenario's monsters.
  - A yes/no decision on the oracle.

## Phase 1: Overlay shell and live stats from the plugin's journal (done 2026-11-20)
> **Detailed plan and results:** [phase-1-plan.md](phase-1-plan.md). Decisions D1 (journal-first) and D10 (one Windows installer that sets up the app, BepInEx and the plugin) were taken 2026-11-19. Built in milestones M0 to M7; the exit-gate results are in that file's M5 and M7 sections.

- [x] **Electron tray app:** launches and supervises the .NET host sidecar; global hotkeys `F9` (show/hide) and `Shift+F9` (edit layout); a transparent, click-through, non-focusable overlay on the game's monitor. `F10` (ask) moved to Phase 3.
- [x] **Tile system:** default layout, move, resize, hide (✕), ＋ palette to add tiles back, reset with undo, layout saved per display. Five tiles: Board, Damage, Support, Pace and Deck.
- [x] **Host:** follows the plugin's journal (`BepInEx\GhCoach\journal-*.ndjson`), segments it into scenarios, builds the tile state and sends it to the overlay at most 4 times a second; writes a session file per scenario. The `Player.log` tailer, honest-mode filters on the log and the SQLite store moved out of Phase 1 ([phase-1-plan.md §8](phase-1-plan.md)).
- [x] **Installer:** `GhCoach-Setup-<version>.exe` installs the app, BepInEx (only if it's missing) and the plugin, cleans up stray copies of the plugin, and uninstalls what it added (journals stay). It was in Phase 5 and moved here.
- [x] **Metrics v1 (journal):**
  - Damage: effective damage, overkill, kills, kills before the monster acted, conversion.
  - Support: damage shielded, healing landed, wasted heals, cleanses, tank share.
  - Pace: hand, discard and lost cards, turns left, the cost of one more lost card, damage negated, XP per round, and cards on the board (persistent bonuses) with the turns they give back or cost.
  - Deck: the modifier-deck odds per character.
  - **Luck index:** built after M7 (2026-11-20), the simple version, as a column of the Damage tile.
  - **Assists:** built after M7 (2026-11-20). An **Assist** column on the Damage tile (damage others dealt with your cards) and the Support tile (shield and healing others got from your cards), found generically from each card's owner in the rules export. The one who acted keeps the number too. Checked on the recorded journals (Sawbones' Medical Pack played by Berserker: 4 heal assist; Sawbones' shield on Berserker: 8 of 17 shielded). **Persistent song (checked 2026-11-20 on `journal-1712`, Soothsinger's Soothing Lullaby top): 14 heal assist, and a count made straight from the raw events agrees.** The game logs the song once, when it is played (`PlaySong` with the card), and after that each ally's start-of-turn heal is a heal ability with **no card** (ID 2147483647, type `None`) followed by a heal event on the ally themselves, so nothing names the song. **It is not specific to songs** (generalised the same day): the rules export says which ability cards leave a persistent bonus that heals (22 of them: the two Soothsinger songs, and auras such as the Quartermaster's, the Sawbones' and the Elementalist's, found by a `Heal` under `AddActiveBonus` or `Song` next to an `ActiveBonus`), and the live lines' `active` list says which of them are on the board (a segment keeps a stamp each time that set changes). A card-less heal is credited to the owner of the one healing card on the board that is not the healed character's own (a summon counts as its owner). It is left uncredited when that is open: the healed character, or their owner, has a healing card out too (it could be the one that fired), or two other characters do. A hero summon healed by the bonus counts, the owner's own heal does not, and a card that leaves the board stops being credited. Without live lines (the `GhCoach.Cli` report) only a played song is known, from the events. **Only the song is checked against a real journal;** the others rest on the same logging being used for every persistent bonus, which is the assumption to test with a journal that has one. **Modifier heals (checked on the same journal):** a heal from an attack modifier card (a perk's rolling Heal) is logged as a heal ability whose card type is `AttackModifier`; it counts as the performer's own healing, and the deck's owner gets the heal assist. A character's own modifier is no assist. A summon draws from its owner's deck, and the owner is known exactly only for a companion (`CompanionSummonData` in the character export, e.g. the Beast Tyrant's Bear: 5 heal assist for the Beast Tyrant, the Bear's own healing unchanged); a summon made by a card has no known owner, so it gets none. **Tank** now also shows the damage taken (health lost to monster hits, after shields), not only the shares. Not yet seen in a real journal: a "+N healing received" bonus; that needs a played example. The second rule asked for, a bonus from the *receiver's own* card counting as the receiver's own healing, is not built: the heal event only holds the total, so it can't be split without a real example of such an event.
  - **Not built, moved on:** card value table (your call), synergy (Phase 2), true overheal (Phase 2).
- **Exit gate (met 2026-11-20, one item left):**
  - **Live:** tiles update during real scenarios on the gaming PC; p95 lag 283 to 433 ms in steady state (limit 1 s). Catch-up reads at host start are now counted apart.
  - **Replay equals live:** the live host's session file and an instant replay of the same journal are identical, all five tiles.
  - **Layout:** survives a restart; reset, undo, hide and add-back are covered by the end-to-end tests.
  - **Focus:** the overlay never takes the game's focus (your check).
  - **Installer:** install, update, clean-up and uninstall checked on the gaming PC.
  - **Left:** co-op with `ShowAllPlayersCards=false`, when a friend is available (it doesn't block Phase 2).

## Phase 2: Bridge plugin and engine core (3–5 weeks)
> **Started 2026-11-20, monster AI first.** The detailed plan is [phase-2-plan.md](phase-2-plan.md). First finding: the journal has no map, so the plugin has to write one (walls, doors, obstacles) before the AI's predictions can be checked against the game. **Done so far:** the plugin's `map` line (P2-M1, checked in the real game) and the C# port of the *gloom* solver (P2-M2: 545 of its 546 scenarios pass, one is an open case in gloom itself). the agreement check (P2-M3: 95.5% on the first journal with a map, 100% on the second, 96.8% together, so the 95% gate is met). the Threat tile (P2-M4, first version: expected damage per character from the AI over each deck's remaining cards; per-hex exposure waits for the advisor). the objective model, V(s) v1 and the Win chance tile (P2-M5, first version: a hand-tuned damage race, not calibrated; the plugin now writes the scenario's objectives; the outcome comes from the game's own finished event, which also tells a surrender apart). The exact stamina recursion (P2-M6, 2026-11-21) now measures a character's cards in rounds, rests included. The objectives matched the game's panel in two real scenarios; loot and reach-position goals still have no model, so those give "no estimate". **Since then:** the plugin writes the map data for those goals (2026-11-22), but they still have no model. Calibration is in Phase 5, and the advisor is Phase 3.
- [ ] **Plugin:** (events, phase lines and live snapshots on the shared contract were built in Phase 0 and 1: [journal-format.md](journal-format.md))
  - [x] Snapshots and events on the shared contract.
  - [x] Background queue: the journal is written on its own thread. A full queue drops and counts lines, so a slow disk can't stall the game.
  - [ ] Version guard: hooks are found by name, so a changed game can switch a hook off with a warning in the log, but nothing checks the game's version.
  - [ ] Honest-mode export (in co-op, your hand only): `ShowAllPlayersCards=false` replaces **every** character's cards with counts, yours too, so in co-op the advisor has no cards to work with.
  - Reconnect no longer applies: the plugin writes a journal file and holds no connection.
- [ ] **Engine:**
  - [x] YML importer.
  - [x] Exact modifier-deck math (v1 done 2026-11-19: rolling cards, advantage and disadvantage, checked against a simulation and, since the second plugin run, against the game's real draw code and 72 recorded attack-modifier events: all agree after the 2026-11-19 correction).
  - [x] C# port of the *gloom* monster AI with its golden tests (545 of 546 pass; the other is an open case in gloom itself).
  - [x] LOS and pathing.
  - [x] Stamina model (exact, in rounds) and V(s) v1 (hand-tuned, not calibrated).
  - [ ] Objective models: v1 is built, but loot and reach-position goals have no estimate.
  - [ ] Threat map: damage is forecast per character, and the advisor forecasts the hex a play ends on. There is no map of every hex.
- [x] **Tiles:** Threat, Objective, Win%; exact versions of Party Pace and Modifier Odds. *(The objectives are rows of the Win chance tile. Pace counts turns left, not rounds.)*
- **Exit gate:**
  - Monster-AI predictions match ≥ 95% of in-game monster actions on recorded journals. (Met 2026-11-20: 90 of 93 turns on two journals, 96.8%.)
  - Exact modifier-deck math matches a 1M-sample Monte Carlo within 0.5%. (Not run as written: the test uses 300,000 samples for each of no advantage, advantage and disadvantage, and passes within 0.5%.)
  - No visible frame hitches from the plugin. (Met: no stutter in a real scenario with plugin 0.2.0, 2026-11-22.)

## Phase 3: Advisor, "What should I do next?" (3–4 weeks)
> **Planned 2026-11-21:** milestones P3-M1 to P3-M6 and the order they are built in are in [phase-3-plan.md](phase-3-plan.md). **Built:** P3-M1, the typed reader of card effects (2026-11-21), and P3-M2, card values (2026-11-22): the Cards tile and its full view, behind a toolbar that `Shift+F9` now opens (Home, the tiles to arrange, and a full view per tile). Checked in a real scenario on 2026-11-22: the Cards numbers match the game's cards, and the tiles drag and the toolbar clicks. P3-M3, turn state and legal plays (2026-11-22): every half you played that could be checked, 260 of them, is among the legal plays listed for its board, none disagrees. The plugin now also writes the loot still on the board and the goal hexes of a reach-position objective, revealed tiles only (2026-11-22, in the next installer). P3-M4 (turn search), 2026-11-23: a greedy baseline ranks the turns two cards allow, and a search that looks across both halves (a move is placed for the attack the next half makes from there) beats it: on 140 recorded turns it changes the top turn in 35 and scores higher in 33, lower in none. `GhCoach.Host advise` prints the turns for a recorded round (`--greedy` for the baseline); a monster a turn may kill now counts for the chance it is alive; the median is 60 ms and the p95 657 ms on the recorded turns, with no turn out of its 2 s budget (it was 0.3 s and 2.1 s until, on 2026-11-24, the monster forecast began to share a board's grid, sight and travel between its cases). P3-M5 (card selection, first version), 2026-11-24: every pair of the hand is scored by the best turn it allows, on several threads; on 156 recorded selections the median is 173 ms and the p95 1.86 s (one tail of 9 s on a board of 13 monsters), the pair the player took is first in 56 and in the top three in 82, and `GhCoach.Host advise --select` prints it. P3-M6 (the Ask tile and `F10`), 2026-11-24: `F10` asks the host for the best plays of the character acting, from the card choice or the turn in progress, and the *What next?* tile shows the top three with their damage, kills, healing, damage still to take, stamina and a sentence on why; who is acting is read from the journal and was never wrong on 621 recorded turns; the advisor's p95 is 543 ms on 60 recorded moments. Checked against the real host and a stand-in in the Electron suite, and played in a real scenario for the first time on 2026-11-24, which found the Soothsinger's ties (songs are not priced) and led to the advice for the second half of a turn, built the same day: between the halves it reads which slot the first half used and ranks the other card's remaining half against the default action (202 of 238 recorded turns answered, median 11 ms). Songs for this round (§3g Step 1 of [phase-3-plan.md](phase-3-plan.md), 2026-11-24): the Soothsinger's shield, retaliate, heal and disadvantage songs are priced for the rest of the round, a shield counts against each attack, an aura shields the allies it reaches and not the singer, and the songs on the board count for every character; her round-1 card choice on the first play session's board was a tie and now puts Defensive Ditty + Echoing Aria first, and the p95 of turns, selections and the Ask key moved by under 4%. The next round (§3g Step 2, 2026-11-24 and 25): a play is also worth what a likely kill, the songs it leaves up and a song slot do next round, shown as its own figure; the top turn changed in 5 of 140, the pair taken ranked better in 12 selections and worse in 5, and no p95 got worse. Poison already on the board (§3h Step 0, 2026-11-25): an attack on a poisoned figure is 1 stronger, and a heal on a poisoned ally cures it instead of restoring health; the top turn changed in 33 of 140, and timed as the app runs them no p95 got more than 10% slower. The Poison and Curse a turn applies (§3h Step 1, 2026-11-25): the advisor picks their targets and prices them for this round and the next; the top turn changed in 24 of 140, the pairs you took that carry Poison or Curse rank better, no p95 got worse and the slowest card choice takes less than half as long. Stun, Disarm, Immobilize and Muddle (§3h Step 2, 2026-11-25): each counts for the one turn of the monster it touches, this round or the next, and the explanation names what it saves; the top turn changed in 10 of 140. Every p95 is lower than before the step, because the forecast is now kept for boards that differ only in health. On their own, though, the four conditions make the card-choice p95 7% slower, and 26% slower leaving out each run's first choice. On the way, a fault since P3-M4 was fixed: area attacks counted hexes that only an enhancement adds. Commands, corrected (2026-11-25): a command now takes only the summons its card allows and can reach, and a mind control no longer commands your own summons. Wound and Strengthen on yourself (§3h Step 3, 2026-11-25): a Wound counts the damage it will still do, a monster it kills before its turn doesn't act, and a Strengthen gives the turn's later attacks advantage; the top turn changed in 6 of 140, and timed as the app runs them no p95 got more than 3% slower. **Next:** the songs not priced yet, summons, re-plan the second half for each outcome of the first, and score by the change in V(s).
- [ ] **Turn mode:** enumerate card order × top/bottom × destination × targets × elements; expectimax over modifier outcomes and monster responses.
  - [x] Card order, halves, destinations and targets (the two-half search, 2026-11-23).
  - [x] Scored on expected values over the modifier deck and the monsters' possible cards, with a likely kill counted for its chance.
  - [x] Songs, this round and the next, and what a likely kill is worth next round (§3g of [phase-3-plan.md](phase-3-plan.md), 2026-11-24 and 25).
  - [ ] Elements: an element ability is played as printed. Using or consuming one is not yet a choice.
  - [ ] Pricing for conditions. *(Designed 2026-11-25, §3h of [phase-3-plan.md](phase-3-plan.md).)*
    - [x] Poison already on the board: an attack on a poisoned figure is 1 stronger, and a heal on a poisoned ally cures it instead of healing it (§3h Step 0, 2026-11-25).
    - [x] The Poison and Curse a turn applies: targets are picked, and each is priced for this round and the next, Poison on your own side as a cost (§3h Step 1, 2026-11-25).
    - [x] Stun, Disarm, Immobilize and Muddle: priced for the turn of the monster they touch, this round or the next, with what each saves named (§3h Step 2, 2026-11-25).
    - [x] Wound, and Strengthen on yourself: a Wound is priced by its ticks, a monster it kills before its turn doesn't act, and curing an ally's Wound counts next round (§3h Step 3, 2026-11-25).
  - [ ] Pricing for summons and the other songs.
- [ ] **Card-selection mode:** determinized sampling of monster cards; greedy round simulation; rest options.
  - [x] First version (2026-11-24): every pair of the hand is scored by the best turn it allows.
  - [ ] Sampled monster cards in a greedy round simulation. (Today's forecast averages over every card each monster deck may still draw, but no round is played out in initiative order.)
  - [ ] Rest options.
- [ ] **Modes by play style:**
  - [ ] Party mode for solo play: iterative best response across mercs.
  - [ ] Honest co-op mode: plan for your merc only; allies' initiatives come in as public info once they're revealed. (The advisor already skips a character whose cards the journal doesn't list, but the plugin can't yet list yours alone: Phase 2, *Honest-mode export*. Allies' initiatives are not used.)
- [x] **Ask tile and `F10`:** top 3 plays, with deltas for damage, kills, incoming damage and stamina. *(Built 2026-11-24 and played once the same day. It advises the second half of a turn between the halves; not a half still being played. The song and next-round work came later and has not been played.)*
- **Exit gate:**
  - p95 latency ≤ 3 s. (Met on the recorded journals, 2026-11-25: turns 325 ms, card choices 1.08 s, the Ask key 144 ms. The slowest card choice took 5.6 s.)
  - In self-play on recorded scenario starts, the advisor beats a greedy baseline on win rate. (Not met: there is no self-play yet. It needs a round simulator.)

## Phase 4: Attribution and AI coaching (2–3 weeks)
- [ ] **Attribution:**
  - WPA, regret/accuracy, key moments, role lens.
  - Templated explanations and graded toasts.
- [ ] **Claude:**
  - Tool use over Engine functions.
  - `claude-sonnet-5-5` for explanations and chat.
  - `claude-opus-5-5` for "think harder" and debriefs (via Batch).
  - `claude-haiku-5-5` for rules Q&A.
  - Prompt caching and the numeric-claim verifier.
  - API key in Windows Credential Manager; daily budget cap.
- **Exit gate:**
  - The verifier passes 100% on a 50-question eval set.
  - A debrief costs ≤ $0.25 per scenario.

## Phase 5: Learning and polish (ongoing)
- [ ] **Learned win% model:** ML.NET logistic regression or GBM, trained on your journals plus simulator self-play, with calibration.
- [ ] **Baselines:** shrinkage and "underperforming" alerts; per-class progress pages.
- [ ] **Distribution:** auto-update, code signing, settings UI (the installer itself moved to Phase 1 and is done).
- [ ] **Search:** upgrade the advisor to IS-MCTS over 2–3 rounds if the simulator is fast enough.

## Your actions
1. **Share access for Claude Code.** Decided: you approve read prompts manually.
   - Claude Code can't pre-approve reads from UNC paths (`\\server\share`), even with allow rules.
   - If the prompts become annoying: map each share to a drive letter (`net use Z: \\REALITYWARP-GAM\Gloomhaven /persistent:yes`), then add the drives to `.claude/settings.json` under `permissions.additionalDirectories`, with `Edit` denied.
2. ~~**In game:** *Modding → Export YML*.~~ Done 2026-11-18.
3. **Deploy access.** Decided 2026-11-18: install BepInEx once, then share only `BepInEx\plugins` writable to the dev PC. Since 2026-11-19 the setup file does this; the manual steps in [gaming-pc-setup.md](gaming-pc-setup.md) §1–2 are the fallback. The setup file is dropped in `\\Realitywarp-gam\lan st` after each build, and `\\REALITYWARP-GAM\ghcoach-overlay` (the overlay's data) and `\\REALITYWARP-GAM\BepInEx\GhCoach` (journals) are shared for reading.
4. **Display mode:** run the game **windowed or borderless fullscreen**. Overlays can't draw over exclusive fullscreen.
5. **Phase 4:** an Anthropic API key.
6. **Co-op:** your friends don't need to install anything; the plugin is read-only and local to your PC.
7. **Logs:** each `Player.log` survives only one more game launch. Copy sessions worth keeping into `captures/raw/` ([gaming-pc-setup.md](gaming-pc-setup.md) §4).

## Risks
| Risk | Impact | Mitigation |
|---|---|---|
| A game patch moves hook targets | Plugin features break | Version guard; `AccessTools` lookups that fail soft; log-mode fallback. The build has been stable since 2024-04-11. |
| Log format drift | Log-mode stats break | Unknown-pattern counter; fixture tests; plugin events as ground truth |
| Co-op desync or version mismatch | Multiplayer session breaks | Read-only plugin: no game actions, no RNG calls, no network changes. Test with 2 players before relying on it. |
| Simulator ≠ the digital game's rules (optional rules, quirks) | Wrong advice | Read the active rules from state; continuous predicted-vs-actual KPI; show confidence on advice |
| Hidden-information leak (log shows RNG states and deck shuffles) | Unfair advice, spoilers | Honest-mode filters before storage; no RNG fields in the schema |
| Exclusive fullscreen / focus stealing | Overlay hidden, or game minimizes | Borderless mode; non-activating window; edit mode only on hotkey |
| Hotkey clashes with game bindings | Keys don't work | Configurable hotkeys |
| LLM hallucination | Bad coaching | Tool-only numbers, claim verifier, templated toasts |
| Privacy (names, IDs, secret in `Player.log`) | Data leak | Raw logs never leave the PC; structured, anonymized LLM input |
| Scope creep | Never ships | Phase gates; the advisor plans one round ahead first |
| `.lvldat` maps are BinaryFormatter payloads | Code execution if deserialized | Never use BinaryFormatter; prefer plugin snapshots; read offline maps with `System.Formats.Nrbf` if they're ever needed |
| Unity keeps only one previous log | Sessions lost before they're captured | Copy sessions worth keeping to `captures/raw/`; from Phase 1 the host journals every session live |
