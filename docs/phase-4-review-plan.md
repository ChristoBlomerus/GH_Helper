# Phase 4, part 2: the win chance, Poison and Wound, the goal, key moments and records

> **Written 2026-12-18**, with [part 1](phase-4-plan.md), which has §0 (the answers, the order to build and the decisions to agree) and §4a to §4g. This part has §4h to §4l. **Designed only; nothing is built.**
> The notes at the top of part 1 hold here too: where the facts come from, that `decompiled/` is never committed or quoted, reading each cited line before building on it, and the rules of [phase-3-plan.md §4](phase-3-plan.md).

### 4h. Why the win chance is what it is, and what would raise it

**Why.** "Need an indication of why it's positive or negative and what could improve to better chances."

**Facts.** The chance is a damage race, hand-tuned and not calibrated (`WinChance.cs`, `PartyOutlook.cs`, `ObjectiveModel.cs`, `ScenarioOutlook.cs`; constants in `OutlookSettings.cs:15-21`).
- **Per character** (`PartyOutlook.cs:67-82`):

  | Symbol | What it is |
  |---|---|
  | `r_c` | the damage rate, shrunk toward 5.8 |
  | `x_c` | the damage taken a round, shrunk toward the forecast or 2.7 |
  | heal | the healing received a round |
  | `i_c` | the net loss a round, `max(0, x_c − heal)` |
  | `u_c` | the rounds its health lasts, `HP ÷ i_c` |
  | `t_c` | the rounds its cards last, `StaminaMath.RoundsLeft` |
  | `h_c` | its horizon, `min(t_c, u_c)` |

- **The party** (`:51-65`): the damage rate `Σr` and its spread σ².
- **When the race ends:** `H_end = min(H_party, H_x, L_lose)` (`WinChance.cs:57`), where:
  - `H_party` is the longest horizon;
  - `H_x` is when X characters have fallen;
  - `L_lose` is the nearest round deadline.
- **A damage need N:** `P = Φ((μ − N) / √(V + (τN)²))`, with `μ = Σ r_c·min(h_c, H_end)` and τ = 0.15 (`:118-132`).
- **A survive need L:** `P = Φ((min(lasts, 99) − L) / (1 + 0.25L))` (`:134-144`).
- **Combining:** needs that are all required take the smallest chance; needs that each win alone take the largest (`:60-82`).
- **What the tile gets:** `drivers` (`Tiles.cs:156-170`, built at `WinTileBuilder.cs:58-67`): `damageNeeded`, `roundsToSurvive`, `partyDamagePerRound`, `roundsNeeded`, `roundsLeft`, `limitKind`, `limitedById` and `limitedByName`. The tile turns them into one sentence (`WinTile.tsx:71-89`).
- **Known faults:**
  - `LimitedBy` is the *longest-lasting* character (`PartyOutlook.cs:37-38`; `WinChance.cs:168-169`), but the sentence reads "(X's cards first)" or "(X falls first)" (`WinTile.tsx:61, 63`).
  - The overlay's no-limit mark is 90 (`WinTile.tsx:36`); the host's is 99.
  - Reach objectives have no display name (`WinTile.tsx:23-30`) and no detail text (`ObjectiveModel.cs:207-208`).
- **A what-if is cheap.** `WinChance.Of` is a pure function over immutable records (`WinChance.cs:27-36`), so a what-if is the same call on changed copies. No what-if code exists yet.
- **Round history:** `ScenarioOutlook.RoundPoints` gives the whole outlook at each round start (`ScenarioOutlook.cs:59-70`); the tile keeps only the chances (`WinTileBuilder.cs:34`).
- **The forecast** gives each monster's expected damage on each class (`MonsterShare.Expected`, `ThreatForecast.cs:31-39`). The outlook takes `ForecastDamage` from it (`ScenarioOutlook.cs:137-147`).

**Decisions.**
1. **Why, in the race's own terms.** Two lines under the number:
   - **the deciding need and its margin.** For example, "Needs 38 enemy health; the party deals 11.3 a round for about 5.5 rounds: 62 expected, 24 to spare". Short of it, "short by 9". For a survive need: "Must last 4 more rounds; the party lasts about 6".
   - **what ends the race first, and for whom.** For example:
     - "Cards run out first for the Sawbones (3.5 rounds)";
     - "Health runs out first for the Spellweaver (2 rounds at 3 taken a round)";
     - "The round limit comes first (2 rounds)".
   - A third line says which way the chance moved since the last round start, and why. For example, "+12% since round 3: two Bandits fell (18 enemy health)".
2. **What would raise it.** Each lever re-runs `WinChance.Of` with one input changed. The three largest gains are shown, for example "+9%: kill the Bandit Guard (9 health) before it acts". The levers:
   - **a kill:** for each visible monster, N less its health, and the party's damage taken less its forecast share; the best is named;
   - **a round of cards:** one more round for the character who runs out first (an earlier long rest, or one card fewer lost);
   - **health:** +3 for the character whose health ends the race first (a heal), or 1 less taken a round (a shield);
   - **damage:** +1 a round for each character in turn, showing whose extra damage matters most.

   Levers are only things a player can do, and each has a template sentence.
3. **It stays an estimate.**
   - The tile's footer stays.
   - Levers are rounded to whole percents.
   - A lever below +1% is hidden.
   - Once the scenario is over, nothing shows.
4. **Fixes:**
   - the "first" wording names the first to run out;
   - no-limit is 99 on both sides;
   - reach objectives get a name ("Reach the goal") and a detail line ("2 of 4 at the goal, about 3 rounds' walk").

**Build plan.**
- **H1. `WinChance` gives `WinRace`:**
  - each character's `r`, `h`, `t`, `u`, `i` and limit;
  - `H_end`, `H_x` and `L_lose`;
  - each need's μ, V and chance.

  The outlook keeps the forecast's `MonsterShare`s for the levers.
  - Test: the fixture's figures (`state.json`: 38 needed, 11.25 a round, 4 rounds needed, 5.5 left).
- **H2. `WinReasons`** (`Evaluators/WinReasons.cs`): decision 1's lines, from templates. The change since the last round start compares the two `RoundPoints` and names the input that moved most: enemy health, the damage rate, cards or health.
  - Tests:
    - a rise after kills names the kills;
    - a fall after a character loses cards names the cards;
    - each limit kind has its wording.
- **H3. `WinLevers`** (`Evaluators/WinLevers.cs`): decision 2's what-ifs, run with the same settings.
  - Tests:
    - killing the only enemy gives 100%;
    - the list is sorted and has at most three;
    - a lever under 1% is hidden.
- **H4. On the wire:** `win.why` `{need, ends, change}` (strings, `change` may be null) and `win.levers` `[{text, gain}]` (`Tiles.cs`, `protocol.ts`, golden `state.json`).
- **H5. `WinTile`:**
  - the why lines under the number, and the levers as a short list ("To raise it:");
  - decision 4's fixes.
  - Tests (`WinTile.test.tsx`):
    - the texts;
    - the levers hidden when the scenario is over;
    - the corrected wording.
- **H6. `outlook`** prints the reasons and levers at each round start.

**Built 2026-12-19 (H1 to H6).** Engine: `Evaluators/WinRace.cs`, `WinReasons.cs`, `WinLevers.cs`, with `PartyOutlook.With`, `CharacterOutlook` (now also `Health`, `CardRounds`, `HealthRounds`, `Loss`, `Taken`, `Healed`), `WinOutlook.Race`, and `OutlookPoint.Party` and `Enemies` in `ScenarioOutlook`. Host: `WinTile.Why` and `WinTile.Levers` (`Tiles.cs`, `WinTileBuilder`), `outlook` (`OutlookCommand`). Overlay: `protocol.ts`, `WinTile.tsx`, `tileContent.css`. Changed while building:
- **H1 keeps less than designed.** `WinRace` holds each character's `r`, `h`, `t`, `u`, `i`, `x` and limit, `H_party`, `H_x`, `L_lose`, `H_end`, the deciding need and `μ`. It does not keep each need's `V` and chance: the what-ifs re-run `WinChance.Of`, which is a pure function, so nothing needs them kept. The forecast's monster shares are kept as `LeverMonster` (class, health, the share on each party class) on `OutlookPoint.Enemies`. `WinRace` has its own value equality (the characters compared one by one), because the `ImmutableArray` inside it compares by reference and "asking again gives the same answer" failed on it.
- **H2, the change line** puts each input into how the board was and works the chance out again: the enemy health to remove, the party's damage a round, and **each character's cards and each character's health on their own**. The one named must have pushed the chance the way it went. (Reading the real journals found two faults in the first version: a reason that pulled against the move, "+2% since round 15: the Plagueherald's cards last fell from 25 to 10 rounds", and a named character whose figure was not what carried the effect. A horizon of 99 is now said as "no limit".)
- **H3, the levers** are as designed (a kill, one more round of cards, a heal of 3 and a shield of 1, one more damage), each rounded to a whole percent, the top three, nothing under 1%. The kill is worded "Kill the Ooze (9 health)"; it does not say "before it acts", which the model cannot know.
- **H4 and H5.** `win.why` `{need, ends, change}` and `win.levers` `[{text, gain}]`, with defaults in `protocol.ts` so an older host still parses. The tile shows the three lines under the number and "To raise it:" with each gain, and nothing of either once the scenario is over. The old one-sentence "drivers" text stays only for a host that sends no reasons.
- **Decision 4's fixes.** The "first" wording was wrong, not just vague: the host names the character that lasts longest, so it now says "the party's cards last about 5.5 rounds (Sawbones's are the last to run out)". No limit is 99 on both sides (the overlay had 90). A reach objective is named "Reach the goal" and, from the plugin's `current` and `target` and the walk the engine already works out, says "2 of 4 at the goal, about 3 rounds' walk" (`ObjectiveModel.StatusOf`; an older journal without a count says only the walk).
- **Tests.** `WinReasonsTests` (25), `WinReasonsRealTests` (1, real journals), four reach cases in `ObjectiveModelTests`, four in `OverlayStateBuilderTests`; the golden `state.json` carries a `why` and three levers for the overlay's fixtures; `WinTile.test.tsx` (the lines, the colours, the list, nothing when over, the old sentence, the 99 and 92 cases, the reach row). Vitest 937 of 937, typecheck and eslint clean, e2e 27 passed, 2 skipped, 1 known failure (the display width, 1707 against 1708).
- **Measured.** On the 12 journals: 69 round starts, 33 with a chance, 9 of those with at least one lever (a chance near 0 or 100% leaves every lever under 1%), 8 with a change line. **Cost per round start, reasons and levers together: median under 0.001 ms, slowest about 1 ms** (the plan allowed 5 ms). I read the output for `2026-11-20-journal-1712` and `-map`: for example round 3 of the first, 58%, "Needs 84 enemy health; the party deals 22.1 a round for about 16 rounds: 88 expected, 4 to spare", "Health runs out first for the Beast Tyrant (0.8 rounds at 2.6 taken a round)", and the levers "+42% Kill the Hound Elite (7 health)", "+26% One more damage a round from the Soothsinger", "+19% Heal the Beast Tyrant by 3". Those read as sensible. **For you to judge:** whether the kill gains look too large (a 7-health kill adding 42 points comes from the forecast share, which lets a nearly dead Beast Tyrant live).

**Measured before it ships.**
- Tests green.
- On the 12 journals, the reasons and levers at each round start are printed, and at least one per journal is read and judged sensible.
- Building the Win tile takes at most 5 ms more per publish (about 12 re-runs of a pure function).

**What it leaves out.**
- Calibration (Phase 5).
- Levers that need the advisor, such as a particular play: the What next? and Review tiles carry those.

---

### 4i. What Poison and Wound did

**Why.** "Damage big panel should show an additional section that shows affects like poison and wound and how much cumulative damage that wound and poison caused over all the rounds it was active."

**Facts.**
- **A Wound tick** is an `SEventActorDamaged` at the start of the wounded figure's turn (`GameState.cs:2033-2042`):
  - it has `CauseOfDamage` `Wound` (`GameState.cs:1136`), `AbilityType` `Wound` and `CardID` 2147483647;
  - its attacker fields name the game's `WoundedBy` (`GameState.cs:1441-1442, 1464`), the last figure to wound it, since every new Wound overwrites it (`CAbilityWound.cs:83-84`; `CActor.cs:197`);
  - the 12 journals have 11 ticks: 7 name the last applier, and 4 have no attacker fields.
- **Poison's +1:**
  - `SEventActorDamaged.PoisonDamage` is 1, or 2 with a ×2, or 0 with a null (`GameState.cs:1409-1422`; `SEventActorDamaged.cs:23`);
  - the journals have 154 ones and 14 twos;
  - the +1 is inside `DamageTaken` and credited to the attacker;
  - nothing in `src` reads it.
- **Applying a condition:**
  - an `SEventAbilityCondition` with `ApplyToActor` names the applier (`ActorClassID`, its current type) and the target's class (`ActedOnByClassID`), with no GUIDs (`CAbilityPoison.cs:59`; `CAbilityWound.cs:59`; `SEventAbility.cs:76-104`);
  - it is logged before the immunity check (`CAbilityWound.cs:59-61`);
  - next comes an `SEventActor` `ActorApplyNegativeCondition` with the target's GUID (`CActor.cs:2207-2230`), and with the condition names from plugin 0.4.0 (§4c C6);
  - an example of the three lines: journal 23744, lines 1180-1182.
- **Removing a condition:**
  - **a heal:** `SEventActorHealed` with `PoisonRemoved` or `WoundRemoved` (`CActor.cs:1672-1712`);
  - **RemoveConditions:** no event names what it removed (`CAbilityRemoveConditions.cs:58-80`), but the next live line stops listing it (each figure's `conditions`, `StateSnapshot.cs:137-147`);
  - **expiry:** never, for Poison and Wound (`CActor.cs:1715-1727`);
  - **death.**
- **Today:**
  - Wound ticks are counted as the wounder's ordinary damage (`ScenarioStats.cs:171-183`);
  - the poisoner gets nothing.
- This game build has no other damage over time (`CCondition.cs:8-20`).

**Decisions.**
1. **Wound damage** is the effective part of each tick (`min(taken, health before)`). It goes to the tick's attacker, the game's `WoundedBy`. A tick with no attacker goes to whoever last wounded that figure in the events (decision 3), or else to "unknown".
2. **Poison damage** is, for each hit on a poisoned figure, `min(PoisonDamage, the effective part of the hit)`.
   - It goes to whoever last poisoned the figure, not to the attacker.
   - The attacker keeps the whole hit in its own damage, as assists keep both.
3. **Who applied what.**
   - An `SEventAbilityCondition` `ApplyToActor` (applier, condition) is paired with the next `ActorApplyNegativeCondition` (the target's GUID). With 0.4.0, the names on that event confirm it.
   - An application with no `ActorApplyNegativeCondition` after it (an immune target) is dropped.
   - A condition is active from then until it is removed: a heal that removes it, the live line no longer listing it, or death.
4. **The section.** In the Damage tile's full view, one row per applier and condition:
   - how many figures it was put on;
   - the rounds it was active, summed over those figures;
   - the damage it did (effective);
   - the damage per round active;
   - how many times the enemy cured it.

   For example:

   | | Put on | Rounds active | Damage | A round | Cured |
   |---|---|---|---|---|---|
   | Plagueherald, Poison | 9 | 21 | 23 | 1.1 | 1 |
   | Plagueherald, Wound | 4 | 7 | 6 | 0.9 | 0 |

   Below it, the same for the monsters' Poison and Wound on your side, as damage taken. On the tile, the applier's row gets a sub-line, for example "of which Poison 23 · Wound 6".
5. **Totals don't change.** The section breaks down damage that is already in each character's figures.

**Build plan.**
- **I1. `ConditionLedger`** (`Journal/ConditionLedger.cs`): applications (decision 3), active spans per (figure GUID, condition), and removals.
  - Tests (hand-written events):
    - Poison applied, two hits, then a heal that removes it;
    - an immune target;
    - a RemoveConditions seen through the live line;
    - on a journal with both, the 0.4.0 names and the pairing give the same ledger.
- **I2. `ConditionDamage`** in `ScenarioStats` (decisions 1 and 2): totals per (applier, condition).
  - Tests:
    - the 11 ticks in the 12 journals: 7 credited from the tick, 4 by pairing;
    - journal 23744's Vile Pestilence on 6 Hounds credits the Plagueherald with the poison part of every hit that followed.
- **I3. On the wire:** `damage.conditions` `[{id, name, condition, putOn, roundsActive, damage, perRound, cured}]`, and `damage.taken` with the same shape (`Tiles.cs`, `protocol.ts`, golden).
- **I4. `DamageTile`:** the section in the full view, and the sub-line on the tile.
  - Tests: the section's rows; the sub-line shows only when the figure isn't zero.
- **I5. `metrics.md`:** the definitions.

**Built 2026-12-19 (I1 to I5).** `Journal/ConditionLedger.cs` (one replay does what I1 and I2 split in two, because the credit needs the ledger's last applier), `damage.conditions` and `damage.taken` on the wire (`Tiles.cs`, `protocol.ts`, golden), `DamageTile.tsx` (the sub-line, and the two tables in the full view from `FullPage`), `metrics.md`. 15 engine tests on hand-written events, 2 real-journal tests, 3 host tests, 6 overlay tests. Changed while building:
- **Only round starts can show a removal no event names.** A segment keeps its events and the live line of each round start, not every live line, so a card's remove-conditions is seen at the next round start, and only for a condition put on in an earlier round than that line's (so a stale line cannot cure a condition put on after it was written).
- **The 4 ticks "by pairing" are 3 "Unknown".** In the 12 journals there are 10 Wound ticks (the plan counted 11): 7 name the attacker and 3 do not. Those 3 are the Soothsinger's in journal 23744 (lines 104, 2427, 2506): no `ActorApplyNegativeCondition` for her exists anywhere in the journal, so the Wound was already on when it began, and there is nothing to pair with. They are credited to "Unknown", which is the true answer.
- **The game types some summons as both `Player` and `HeroSummon`** (ThornShooter, the Bear), so the ledger keeps rows by the actor key as written and the host adds rows of one class together.
- **The plugin 0.4.0 condition names are used as a check, not a source:** when `ActorApplyNegativeCondition` lists the target's conditions and the one applied is not among them, the application is dropped. No journal from 0.4.0 exists yet, so that path is tested on hand-written events only.
- **Measured on the 12 journals.** 178 of the 182 Poison damage in the events' `PoisonDamage` is credited: the 4 left over is poison beyond the health that was left, and 6 of the 178 go to "Unknown" (conditions already on when a journal began). Journal 23744: the Plagueherald put Poison on 6 monsters, for 11 rounds, doing 16 damage (1.5 a round). In the other journals her Poison did 0.5 to 1.0 damage a round (map: 28 put on, 71 rounds, 47 damage), and a summon's (ThornShooter) up to 1.7. **For you to judge:** that the Plagueherald's share looks right; the numbers are printed by `ConditionLedgerRealTests` (`--output Detailed`).

**Measured before it ships.**
- Tests green.
- The 12 journals' totals per condition are printed, and you judge the Plagueherald's share right.
- Existing damage totals don't change, apart from §4a's fixes.

**What it leaves out.**
- Curse, Muddle and the other conditions: they deal no damage.
- What the advisor thinks a Poison or a Wound is worth: that stays the advisor's (§3h).

---

### 4j. Stats for the scenario's goal

**Why.** "Tailored stats to scenario goals, eg. assisted movement when scenario goal is reach a hex (escape missions)."

**Facts.**
- **Objectives:**
  - every live line lists the active objectives (`ObjectivesSnapshot.cs:26-82`), read by `LiveObjectives.cs:16-90`;
  - the game's types (`EObjectiveType.cs:6-27`): KillAllEnemies, KillAllBosses, ReachRound, ActorReachPosition, XCharactersDie, LootX, CustomTrigger, DestroyXObjects, ActivateXPressurePlates, RevealAllRooms, AllCharactersMustLoot, AnyActorReachPosition, DeactivateXSpawners, ActorsEscaped, DealXDamage, ActivateXSpawners, ActorsNotInAllRooms and XActorsHealToMax.
- **Goal hexes:**
  - written only for ActorReachPosition and AnyActorReachPosition, and only once revealed (`ObjectivesSnapshot.cs:75-79, 88-103`);
  - which actors count (the filter) is not written;
  - ActorsEscaped has no hexes;
  - the one reach objective recorded (journal 23744) never had its hexes revealed.
- **Distance:** `ProgressGoals.DistancesTo` (`ProgressGoals.cs:71`) and `ProgressSetup.RoundsToReach` (`ProgressSetup.cs:130-153`).
- **Moves:**
  - `SEventAbilityMove` names the mover's class and the card the move came from (`CAbilityMove.cs:1691`);
  - a move another character gives carries that character's card: the Bear moved 2 with the Summoner's 250 (journal 13808, line 436);
  - card owners come from `CardOwnership.cs:10-12`;
  - with plugin 0.4.0 a move has its hexes (§4c C6), and before it there are only the live lines' tiles, once per phase;
  - Song of Speed's +1 isn't logged move by move. Its card is in the live `active` list (`ActiveCardsStamp.cs:12`), and its bonus in `Song.cs:48`.
- **Loot:** `SEventActorLooted` is logged, but not read today.

**Decisions.**
1. **A new Goal tile (`goal`):** one row per character, with columns chosen by the scenario's objectives (decision 2). A scenario with several objectives shows the columns of each. *Why a tile of its own:* the Win tile is about the chance; this is about who did what for the goal.
2. **Columns by objective:**

   | Objective | Columns |
   |---|---|
   | Reach a hex (ActorReachPosition, AnyActorReachPosition) | hexes gained toward the nearest goal by your own moves; hexes gained thanks to others; hexes you gave others; hexes still to go; the round you reached the goal |
   | Kill all, kill the bosses | your share of the enemy health removed; kills; damage to bosses |
   | Loot (LootX, AllCharactersMustLoot) | loot taken; hexes moved to loot |
   | Destroy objects or spawners | damage to objects |
   | Survive N rounds (ReachRound as a win) | damage prevented (shields and heals landed on others); damage taken; the round you were exhausted, if you were |
   | Anything else | the objective's own progress, when written |

3. **Hexes gained.** A move's gain is the distance to the nearest goal before it, minus the distance after (it can be negative), on the revealed map. The positions come from 0.4.0's move hexes; on older journals, from the live tiles at each phase. Until a goal hex is revealed, the columns say "goal not revealed".
4. **Assisted movement:**
   - **A move counts as assisted when:**
     - its card belongs to another character (`CardOwnership`); or
     - an ally pushed or pulled the mover (0.4.0's push entries, with the pusher's class); or
     - an ally's move bonus is up, such as Song of Speed. Then +1 a move is credited to the bonus's owner.
   - The same hexes count as given, for the card's owner.
5. **Rows are the party's only** (§4a decision 1). Escorts appear only as "at the goal" counts.

**Build plan.**
- **J1. `GoalStats`** (`Journal/GoalStats.cs`): decision 2's figures per objective type.
  - Tests (hand-written lines with goal hexes):
    - an own move;
    - a move given by another's card;
    - an ally's pull toward the goal;
    - Song of Speed up;
    - a goal not yet revealed.
- **J2. Reading loot** (`SEventActorLooted`).
  - Test: loot taken per character.
- **J3. On the wire:** `state.tiles.goal` (`Tiles.cs`, `protocol.ts`, golden). The tile's id goes in `shared/layout.ts`'s tile list, and its default spec in `layout.ts`.
- **J4. `GoalTile.tsx`** and its full view.
  - Tests:
    - the columns for each objective type;
    - "goal not revealed".
- **J5. Docs:** `metrics.md`, `overlay-protocol.md`.

**Built 2026-12-19 (J2 to J5, and J1 in a reduced form; read the deviations before judging it).** Engine: `Advisor/Progress/ReachDistances.cs` and `ReachProgress.cs` (walking steps from each character to the nearest revealed goal hex, summed over the round-start live lines and the latest one), `Journal/GoalStats.cs` (`LootTaken`). Host: `GoalTile`, `GoalGroup`, `GoalColumn` and `GoalRow` (`Tiles.cs`, `state.tiles.goal`, golden) and `State/GoalTileBuilder.cs`. Overlay: `protocol.ts`, `GoalTile.tsx`, `goalText.ts`, `tileContent.css`, the tile id and its spec in `shared/layout.ts` and `layout/layout.ts`. Tests: 11 engine (`ReachProgressTests`), 14 host (`GoalTileBuilderTests`) and one real-journal check, 7 overlay (`GoalTile.test.tsx`), 2 protocol, a layout test and one e2e. Changed while building:
- **The tile is generic over the goal, not one table per objective.** A group has its own columns (`key, label, unit`) and rows of cells, so a goal gets its figures from the host and the overlay only draws them. A unit it does not know is drawn as a plain count.
- **Hidden by default, like the Review.** Eleven tiles do not fit a 1080p screen, and the goal's figures are about one objective. A layout saved before the tile existed starts it hidden too; it is shown from the edit bar or its page.
- **Not built, because the data is not there yet:**
  - *hexes gained thanks to others* and *hexes given to others* (decision 2's reach columns, and decision 4). They need each move's hexes and who pushed whom, which plugin 0.4.0 writes and no recorded journal has. The gain is the whole of what moved the character, and the group's note says so.
  - *damage to bosses* and *damage to objects* (`DestroyXObjects`): the events do not say whether a target was a boss or an object, so the bosses' objective shows the kill figures for every enemy, with a note.
  - *hexes moved to loot*: a move's hexes are not in the journal before 0.4.0 either.
  - *the round you were exhausted* (survive): left out; the columns are damage prevented, damage taken and healing given.
- **A line that cannot see the goal breaks the chain.** A gain is the distance before minus the distance after between two live lines that both show a goal hex; a line with the goal out of view (or no map) is skipped without counting a jump from the line before it to the line after.
- **A summon has a row only when it has something to show** (a non-zero cell); every character has one. Without that the loot group was eleven rows, most of them zeros.
- **Measured on the saved journals.** The kill group's damage and kills equal the Damage tile's for every character in every journal (`RealJournalHostTests`). The saved runs produce kill 1, loot 4 and reach 2 groups. Both reach goals were never revealed in them, so the tile says "The goal is not revealed yet." **For you to judge:** nothing about the hexes gained can be checked on real data until an escape scenario is played with plugin 0.4.0 and its map shows the goal; then the gain should match the number of steps you walked toward it.

**Measured before it ships.**
- Tests green.
- On the 12 journals, the kill-all figures match the Damage tile's.
- At your next escape scenario played with 0.4.0, the hexes gained match the map.

**What it leaves out.**
- Progress for ActorsEscaped: the plugin writes no hexes for it. A later plugin change could add them.
- Which actors an AnyActorReachPosition objective counts (its filter isn't written).

---

### 4k. Key moments

**Why.** "Moments that made high impact. Should also make impact visible that stats doesn't eg. a heal made a player survive, kills that led to helping another character survive or prevent damage etc."

**Facts.**
- **Each hit:** an `SEventActorDamaged` gives (`journal-format.md` §4, lines 116-120):
  - the victim and the attacker;
  - `DamageTaken`, after shields;
  - `Shielded` and `ItemShielded`;
  - `Avoided`: damage negated by losing cards;
  - `Health` after the hit, below zero for overkill;
  - `PlayedThisRound`, `CauseOfDamage`, `AbilityType` (Retaliate among them) and `Round`.
- **Each heal:** an `SEventActorHealed` gives the healer, the target, `HealAmount`, `Health` after, `PoisonRemoved` and `WoundRemoved`.
- **Deaths and exhaustion:** an `SEventActor` `ActorOnDeath` gives `CauseOfDeath`: Damage, NoMoreCards or SummonerDied. It is seen 6 times on players in the journals, and nothing in `src` reads it.
- **Whose turn it is:** each event's `CurrentPhaseActorGuid` (`ActingNow.cs:20-24, 62-78`).
- **The forecast,** on any board:
  - each monster still to act, and its expected damage on each class (`MonsterShare.Expected`, `ThreatForecast.cs:31-39`);
  - each target's chance to go down (`TargetThreat.ChanceDown`, `:16-23`);
  - `ThreatForecaster.Forecast(…, only:)` can limit which monsters act (`ThreatForecaster.cs:38`).
- **The win chance:**
  - it is worked out at round starts and for now only (`ScenarioOutlook.cs:49-70`), and `Evaluate` is private (`:151-164`);
  - the segment keeps the latest live line and the round starts only (`ScenarioSegmenter.cs:78-79, 170-174`);
  - live lines come at each phase change, several per turn (`Plugin.cs:138-158`).
- **The planned design:** `metrics.md` defines WPA, clutch heals and threat removed, and `architecture.md:185` plans a "Win% & Key Moments" tile.

**Decisions.**
1. **The kinds of moment,** each with a template sentence:

   | Moment | When it counts | Example |
   |---|---|---|
   | A heal that kept someone in | the healed character's lowest health between the heal and the end of the next round, less what the heal restored, is 0 or below: without it, they'd have been exhausted or had to lose cards | "Soothsinger's heal kept the Spellweaver in: she dealt 14 after" |
   | A kill that saved someone | the monster hadn't acted this round; on the board before the kill, its share gave a party member a chance to go down of 0.2 or more, and that chance falls by 0.2 or more without it; or its expected damage on the party was 3 or more | "Killing the Bandit Guard before it acted took the Spellweaver's chance to go down from 42% to 6%" |
   | A shield or condition that saved someone | a hit with `Shielded` > 0 where `Health` after ≤ `Shielded`; or a Stun, Disarm, Immobilize or Muddle (from §4i's ledger, this round) on a monster whose forecast reached a character with low health | |
   | Cards lost to stay in | `Avoided` ≥ the health before the hit | |
   | An exhaustion | `ActorOnDeath` on a player | |
   | A turn's swing | the win chance at the turn's end minus at its start (WPA), 10 points or more, credited to the acting character | |
   | A big turn | two or more kills in one turn, or an elite killed before it acted | |

2. **A moment's size is the change in win chance it made.** §4h's what-if re-runs `WinChance.Of` on the outlook just before the moment, changed by it:
   - for a kept-in or saved character: that character exhausted at that point;
   - for a kill: the monster alive, its health back in N and its share back in the damage taken;
   - for a swing: the swing itself.

   When the chance isn't modelled (null), the size is in health instead (saved health, or the damage removed). A moment shows when its size is at least 5 points, or 5 health.
   - *Why one unit:* moments of different kinds can then be ranked together.
3. **Win chance per turn.** The segment keeps the first live line of each turn (`TurnStart`, with its event index), as it keeps round starts. The chance at each one is worked out with its round's rates.
4. **Where:**
   - **A Key moments tile (`moments`):** the scenario's top three, and the newest moment highlighted for a round.
   - **Its full view:** a timeline by round, with the win-chance line and the swings marked.
   - **Kept:** the moments go into the session file.
   - **No pop-ups.**

**Build plan.**
- **K1. Turn starts kept** in `ScenarioSegmenter`.
  - Test: a round with three turns keeps three.
- **K2. The outlook at any line:** `ScenarioOutlook.At(line)` returns the whole outlook (party and needs), and `AtTurns` the chance at each turn start.
  - Test: at a round start it equals `RoundPoints`.
- **K3. `MomentFinder`** (`Journal/Moments/`): decision 1's kinds, from the events, the lines and the forecast on the last line before the moment.
  - Tests: one hand-written case per kind.
  - Real: every moment in the 12 journals, printed.
- **K4. `MomentImpact`:** decision 2's what-ifs, with health as the fallback.
  - Tests:
    - taking out the only character gives 0;
    - killing the last monster gives 100.
- **K5. On the wire:** `state.tiles.moments` `{top, all, series}` (`Tiles.cs`, `protocol.ts`, golden). The tile's id and its default spec as in J3.
- **K6. `MomentsTile.tsx`** and its timeline full view.
  - Tests:
    - the top three are ordered;
    - the newest is highlighted;
    - the timeline marks the swings.
- **K7. Moments are found after each turn,** not at every publish.
  - Gate: building the state takes at most 10 ms more at p95 on replays of the 12 journals.

**Built 2026-12-19 (K3 to K7 in a lean form; read the deviations before judging it).** Engine: `Journal/Moments/KeyMoment.cs` and `MomentFinder.cs` (events only), `Evaluators/MomentImpact.cs` (the sizing and the ranking), and two what-ifs in `WinLevers` (`KillGain`, `ExhaustedLoss`, sharing `KillChange` with the kill lever). Host: `MomentsTile`, `MomentRow` and `MomentChance` (`Tiles.cs`, `state.tiles.moments`, golden) and `State/MomentsTileBuilder.cs`. Overlay: `protocol.ts`, `MomentsTile.tsx` with its full view (the timeline), `momentsText.ts`, `moments.css`, the `moments` tile id and spec. Tests: 20 finder (`MomentFinderTests`), 13 impact (`MomentImpactTests`), 8 host (`MomentsTileBuilderTests`), 12 overlay (`MomentsTile.test.tsx`, with the geometry), 2 protocol, layout tests and one e2e, plus `MomentsRealTests` on the saved journals. Changed while building:
- **No turn starts (K1) and no outlook at any line (K2).** The win chance exists at round starts only, so a swing is a whole round's, not a turn's, and it is credited to nobody. A turn's swing credited to the acting character stays unbuilt; it needs the segment to keep the first live line of each turn and `ScenarioOutlook` to work at any line.
- **Sizes come from the outlook at the start of the moment's round,** not from one just before it. A kept-in, shield, cards-lost or exhausted character is sized as "that character exhausted" at that round start (the chance as it was less the chance with their health at 0), which is how much the character matters to the win from there on, not how much the one heal added; a kill is the kill lever's gain at that round start for the monster of that class the hit could have finished (the least health that is at least what the hit took off it). So two moments of one character in one round have the same size.
- **Not built:** the "big turn" kind (two kills in a turn, or an elite killed before it acted: a kill before it acted already covers the second, and a turn is not a unit the events give), the clause "its share gave a party member a chance to go down of 0.2 or more" of the kill kind (only the expected-damage clause, 3 or more, is used), and the stun, disarm, immobilise and muddle saves (§4i's ledger has no such conditions).
- **Several saves in one round are one moment.** Three hits in a row that cards negated, each of which would have downed a character, are one "cards lost" moment with the amounts added; the first version listed three (8, 6 and 5 damage) in one round of one journal.
- **A swing is not measured from the first round start, nor from a chance made without the objectives.** The first start has no round behind it, and journal 1712 (written before the plugin listed objectives) swung 0% to 58% to 100% in its first rounds: the model's early chances, not the game.
- **Ranked by unit first.** Moments sized in win chance rank above those sized in health, then by size, then the newer first; mixing the two on one scale would say something the numbers cannot.
- **Cost (K7).** Finding and sizing every moment of a scenario, round outlooks included, takes a median of 1.0 ms and at most 5.5 ms on the saved journals (the Win tile has already warmed the round starts' basis, so that part is not the moments'). The plan's gate was 10 ms more at p95 of a publish; the moments are found again at every publish, which is simple and inside it, so K7's "after each turn" is not built.
- **Measured on the saved journals.** 14 scenarios give 3 kills before the monster acted (all sized in health: the win chance had no model at those rounds), 1 shield, 2 cards lost (sized 17 health, and 7.9 points for 19 damage avoided in one round), 6 exhaustions (the plan said 6 on players), no kept-in moment and no swing. **No heal kept anyone in:** of 71 heals none left the healed character's lowest health in the window at or below what it restored; the closest were 5 heals with a margin of 1. **For you to judge:** the top three of two scenarios (the output is printed by `MomentsRealTests`, `--output Detailed`), and whether "cards lost" for a 17-damage hit in the first journal reads as a moment.

- Tests green.
- The 12 journals' moments are printed, and you judge the top three of two scenarios.
- The publish p95 rises by at most 10%.

**What it leaves out.**
- Moments made by allies' hidden choices.
- Assists through elements and Bless.
- Grading your turns (Phase 4's accuracy waits for a calibrated chance, Phase 5).

---

### 4l. Records per campaign

**Why.** "Keep track of all the records of all characters per campaign on the highest stat achieved per scenario and indicate a new record achieved."

**Facts.**
- **Session files:**
  - one per scenario segment (`SessionDumper.cs:23-24`), in `<userData>\sessions` (`hostLaunch.ts:51`);
  - they hold the final tiles only;
  - nothing spans scenarios (decision D6, `phase-1-plan.md:271`: no SQLite until baselines).
- **Identity:**
  - there is no campaign or scenario key until §4c C5 (`RunSessionID`, `ScenarioState.ID`);
  - a character is known only by its class (and level);
  - player GUIDs change with each scenario.
- **The outcome:** `SEventActorFinishedScenario.ScenarioResult` (Win, Lose or Resign) becomes the segment's result (`ScenarioSegmenter.cs:36-43, 87-96`).
- **A scenario played over two game launches** gives two segments; the second has `ResumedAtRound` (`ScenarioSegmenter.cs:69-70`).
- **XP:** the scenario's XP is on `ActorFinishedScenario`.
- **The hits list** that gives the biggest hit is private in `ScenarioStats` (`:148-149, 207-208`).
- **The game's own records:** the game keeps `CPlayerRecords`, with `ScenarioBest` and `LifetimeTotal` (`CPlayerRecords.cs:10-18, 102-106`; `CharacterRecordStats.cs:12-34, 151-178`).
  - They are updated on the results screen (`UIScenarioAccomplishmentsList.cs:58-72`).
  - They hold the character's name, so they aren't read.

**Decisions.**
1. **The keys:**
   - the campaign is `scenario.campaign` (§4c);
   - a character is its class within the campaign;
   - journals without a key go to "No campaign", never mixed with a keyed one.
2. **What counts:** a scenario that ends in a Win or a Lose. A resign or an unfinished scenario keeps no record.
   - A scenario split over launches (the same campaign and scenario ID, the later segment resumed) is added up, since its totals are sums.
   - The store keeps it as an attempt in progress until it ends.
3. **The stats** (each character's best in one scenario):
   - effective damage;
   - kills;
   - kills before they acted;
   - the biggest single hit;
   - the most damage in a round;
   - healing landed;
   - damage shielded;
   - assists (damage, heal and shield);
   - Poison and Wound damage (§4i);
   - damage taken;
   - XP gained;
   - the biggest key moment (§4k).
4. **"Per scenario," both ways:**
   - the best in any one scenario (as the game's `ScenarioBest`);
   - the best on each scenario, by its ID.

   The store keeps every finished attempt's totals, so both come from the same data.
5. **A new record:**
   - **during the scenario:** when a running total passes the character's best, its cell on the Damage or Support tile gets a star, and the Key moments tile adds a line, for example "New record: the Brute's damage, 41 (was 36, scenario 7)";
   - **at the end:** the record is final;
   - **on a resign:** the stars go.
6. **The store:**
   - one file per campaign, `<userData>\records\<campaign>.json`;
   - written the way `SessionDumper` writes: a `.tmp` file moved over the old one;
   - it holds each finished attempt's totals per character, the attempt in progress, and each best with its scenario, date and result.
   - *Why JSON:* a campaign has tens of scenarios, and D6 left the database for baselines.
7. **A Records page** in the toolbar (edit mode):
   - a campaign picker;
   - per character, the bests with when they were set;
   - a tab with the bests on each scenario;
   - this session's new records marked.

**Build plan.**
- **L1. `RecordsStore`** (host, `State/Records/`). It loads and saves a campaign; adds an attempt; finishes it, which updates the bests and returns the new records.
  - Tests:
    - two scenarios give the bests;
    - resumed segments are added up;
    - a resign keeps none;
    - the write is atomic.
- **L2. `RecordStats`:** decision 3's figures, from `ScenarioStats`, §4i and §4k, plus XP and the biggest hit and round, whose lists it makes internal.
  - Test: each figure from hand-written events.
- **L3. A live new-record check** at each publish: the running totals against the loaded bests.
  - Test: a star appears as a total passes the best, and is gone after a resign.
- **L4. On the wire:**
  - `state.records` `{campaignKnown, newThisScenario: [{classId, stat, value, previous}]}`;
  - a `records` command, answered with a `records` message that holds the whole store for the page;
  - goldens for both.
- **L5. The overlay:**
  - the stars on the Damage and Support cells;
  - the line on the Key moments tile;
  - the Records page.
  - Tests for each.
- **L6. Docs:** `overlay-protocol.md`, `architecture.md` (the store's folder).

**Built 2026-12-19 (L1 to L6 in a lean form; read the deviations before judging it).** Engine: `Journal/RecordStats.cs` (`RecordStat`, the eleven names and the total-or-largest rule; `RecordStats.Of`, each character's figures from `ScenarioReport`, `ConditionReport` and the hits). Host: `State/RecordsFile.cs` (the attempt and the file, with the source-generated JSON), `State/RecordsStore.cs` (one file per campaign, atomic, cached), `State/RecordsBook.cs` (pure: the attempt, which attempts count, the comparison and the tile), `RecordsTile`, `RecordCharacter` and `RecordFigure` (`Tiles.cs`, `state.tiles.records`, golden), the `--records-dir` option, and `JournalPipeline` (keeps the scenario whenever it writes its session file). Overlay: `protocol.ts`, `RecordsTile.tsx` (the tile and, in its full view, the page), `RecordMark.tsx` (the star), `recordsText.ts`, `records.css`, the `records` tile id and spec, stars in `DamageTile` and `SupportTile`, the line in `MomentsTile`, and `hostLaunch.ts` (passes `--records-dir` for a live game). Tests: 13 engine (`RecordStatsTests`), 14 store (`RecordsStoreTests`), 29 book (`RecordsBookTests`), 6 pipeline, 2 options, a real-journal check (`RealJournalHostTests`), 2 protocol, 31 overlay (the tile, the text, the stars, the line), layout and toolbar expectations, one e2e. Changed while building:
- **No campaign picker, and no `records` command or message.** The records ride the state message as `tiles.records`, for the party and the campaign being played, so the plan's "whole store for the page" is not sent and the page cannot show another campaign. "The bests on each scenario" is a column ("Best here") of the same table, not a tab. A campaign picker needs a store listing and a command; it can be added without changing what is kept.
- **Flat files, a tile in place of a page.** The store's code is in `State/`, not `State/Records/`; the Records page is the Records tile's full view (`Shift+F9`, then Records), like the other tiles' pages, and the tile starts hidden.
- **The store keeps attempts, not bests.** Every attempt's figures are saved and the bests are worked out from the finished ones each time, which gives "best in any scenario" and "best on each scenario" from one list (decision 4) and cannot drift from the attempts. A campaign has tens of scenarios, so the cost is nothing. An attempt is saved when its scenario's session file is written (at its finish, at its end, and when the host ends), not during play: a host that dies mid-scenario loses that scenario's first half if the game is then resumed.
- **Records are opt-in.** Without `--records-dir` the store is off, so a replay, a test or a hand-run host never writes any; the overlay passes `<data folder>\records` for a live game only.
- **A new record needs a best above zero.** The first scenario of a campaign sets the bars and marks nothing; a character that never shielded does not get a star for its first shield. A new high of "damage taken" is flagged on the wire and left unmarked by the overlay. The stars are on the Damage figures (damage, kills) and the Support figures (shield, heal) only; the other stats are on the page.
- **"The biggest key moment" is not kept** (decision 3's last stat). The moments are found again at every publish and have no stable identity to compare between scenarios.
- **Carrying a scenario on is by scenario ID.** A scenario whose journal begins mid-way (`ResumedAtRound`) adds the figures of the unfinished attempt of the same scenario ID (totals add, the biggest hit and the busiest round stay the larger); the earlier attempt is marked `resumed` and counts for nothing twice. A scenario the journal did not name (no scenario ID) is never carried on, since it cannot be told from another.
- **A journal with no campaign key goes to "No campaign"** (decision 1), kept apart from every named campaign, and the page says so.
- **A resign keeps nothing and shows no stars,** from the moment the game says it; a scenario still going when the host ends is kept as unfinished and counts for nothing until a later launch carries it on to its end.
- **Measured on the saved journals.** Replaying every saved journal with a records folder, each scenario's saved attempt has the same damage, kills, kills before the monster acted, shield and healing as the Damage and Support tiles of its session file (`The_records_of_the_saved_journals_are_the_figures_of_their_damage_and_support_tiles`), and journal 3's first scenario, which ended in a resign, has a session file and no attempt. The saved journals are from before plugin 0.4.0, so they all go to "No campaign": **for you to check at your next play** that the campaign key stays the same from one scenario to the next (the file names in `<data folder>\records` and the "Set against N finished scenarios" line say so).

**Measured before it ships.**
- Tests green.
- The 12 journals, replayed as "No campaign", give bests that match their session files' tiles.
- At your next play, the campaign key stays the same from one scenario to the next.

**What it leaves out.**
- Games played before 0.4.0, which have no campaign key. They could later be imported under a name you choose.
- Totals over a lifetime (only bests are kept).
- The game's own records.

---

## What Phase 4 still leaves out

Once §4a to §4l are built, these remain:
- **Claude coaching** (the roadmap's Phase 4, second half): explanations and debriefs by an LLM, its budget and its claim verifier.
- **Graded toasts and the action feed** (`architecture.md:184`). The Key moments tile stands in for them for now.
- **Accuracy as win-chance regret** (`metrics.md`), until V(s) is calibrated (Phase 5). The review grades by the advisor's own score until then.
- **Baselines and "underperforming" alerts** (Phase 5). Records are the first step: a character's history per campaign.
- **Hindsight in the review** (§4f Step 2), once you have seen Step 1.
