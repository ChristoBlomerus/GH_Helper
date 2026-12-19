# Metrics and evaluation model

> These metrics are meant to show how your actions changed the scenario. Raw totals like "damage done" aren't enough for that.
> Formulas are v1; constants marked *(tune)* get calibrated on your recorded journals.
> Data source per metric: **Log** = originally `Player.log` parsing; **since 2026-11-19 it means the plugin's journal** (events and `live` snapshots, [journal-format.md](journal-format.md)), which Phase 1 reads instead. **Plugin** = the extra snapshot state Phase 2 needs, **Engine** = simulation/evaluation (Phase 2+).
> **Built in Phase 1** (by row, with `Phase 1` in the last column): effective damage, overkill, kills before the monster acted, conversion, effective heal and wasted heals, tank share, and the luck index (simple version, a column of the Damage tile); not built: synergy (Phase 2) and the card value table (your call). Also built, not in the catalogue below: damage shielded, cleanses, XP per round, cards left in the pile counts, the modifier-deck odds, and **cards on the board**, shown on the Pace tile.

## 1. Principles
1. **Judge decisions, not dice.** Grade plays by expected value. Modifier luck is shown separately (the luck index), so bad draws aren't scored as bad play.
2. **Role-aware.** Weight the impact score by what your class is built to do (§4).
3. **Personal baselines.** "Underperforming" means below your own history for this class, level and difficulty, with uncertainty taken into account (§5).
4. **Explainable.** Every number comes with a one-line *because …* (§6).
5. **One currency.** **HP-equivalents (HPE):** enemy HP removed or party HP saved, both in expectation. Win% is the global scale (§3).

## 2. Notation
| Symbol | Meaning |
|---|---|
| `d`, `h` | damage dealt / healing done by one event |
| `hp⁻`, `hp⁺` | target HP before / after the event; `maxHP` from YML |
| `E[A_m]` | expected damage of monster *m*'s next activation. Inputs: the remaining ability-deck composition, whether it can reach a target (path + LOS), and the monster modifier-deck EV. |
| `G(n)` | max card-playing turns with *n* non-lost cards, long-resting only: `⌊n/2⌋·⌈n/2⌉` (8→16, 9→20, 10→25) |
| `S` | exact remaining turns from the current hand/discard/lost and rest options (recursion; ≈ `G(n)`) |
| `R_need` | projected rounds needed to complete the objective (objective model) |
| `v_turn` | your rolling mean HPE created per round with this class |
| `P(win \| s)` | engine value function: heuristic in v1, learned in Phase 5 |

## 3. Catalogue
### Did my damage matter?
| Metric | Formula | Source | Phase |
|---|---|---|---|
| Effective damage | `Σ min(d, hp⁻)` | Log | 1 |
| **Overkill waste** | `Σ max(0, d − hp⁻)` on lethal hits | Log | 1 |
| **Kill-before-act %** | Kills of monsters that hadn't acted yet this round ÷ all kills. Initiatives come from `Possible targets` lines or snapshots. | Log | 1 |
| Conversion rate | Damage on targets that died this round or next ÷ total damage. Rewards focus fire over spread damage. | Log | 1 |
| **Condition damage** *(Phase 4 §4i, Damage tile's full view)* | Per applier and condition (Poison or Wound), on monsters and, separately, on the party's side. **Put on** = confirmed applications (an `SEventAbilityCondition` paired with the next `ActorApplyNegativeCondition`; an immune target has none) on a figure that did not already carry it from that applier. **Rounds** = from the round it was put on to the round it ended, both counted, summed over the figures; it ends on a heal that removes it, on the figure's death, or when the live line at a round start no longer lists it. **Damage** = the effective part (`taken − overkill`) of each Wound tick, credited to the tick's attacker (the game's `WoundedBy`) or, with none, to whoever last wounded that figure; and for each hit on a poisoned figure `min(PoisonDamage, effective part of the hit)`, credited to whoever last poisoned it, not the attacker. **A round** = damage ÷ rounds. **Cured** = taken off before the figure died. A condition already on when the journal began has no application, so its damage goes to "Unknown". It breaks down damage that is already in each character's figures: no total changes. | Log | 4 |
| **Goal figures** *(Phase 4 §4j, Goal tile)* | One group for each kind of **win** objective the live line lists; a lose objective has none. **Reach a hex** (`ActorReachPosition`, `AnyActorReachPosition`): *hexes to go* = the advisor's walking steps (walls and obstacles gone round, difficult terrain 2, a closed door no way through) from the character to the nearest goal hex that has been revealed; *hexes gained* = the sum, over consecutive live lines (the round starts, and the latest line) that both show a goal hex, of the distance before minus the distance after, so it is negative when the character went away, and a line with no goal in view breaks the chain instead of counting a jump; *reached on* = the round of the first live line that has the character on a goal hex. A gain counts every move that took the character nearer, its own or another's: telling those apart needs the moves' hexes that plugin 0.4.0 writes. **Kill** (`KillAllEnemies`, `KillAllBosses`): the Damage tile's effective damage and kills, and the share of the party's effective damage; for the bosses they cover every enemy. **Loot** (`LootX`, `AllCharactersMustLoot`): one for each `SEventActorLooted`, credited to the looter. **Survive** (`ReachRound` as a win): damage shielded or negated, damage taken and healing given. A summon has a row only when it has something to show. | Log | 4 |
| **Key moments** *(Phase 4 §4k, Key moments tile)* | A moment is found from the events and sized by what it changed in the win chance, worked out like §4h's levers (`WinChance.Of` over the outlook at the start of the moment's round, one input changed), in points; where the chance has no model, in health. **Kept in:** a heal after which the healed figure's lowest health to the end of the next round, less what the heal restored, is 0 or below (the first of overlapping heals); size = the chance as it was less the chance with that character exhausted. **Shield saved / cards lost:** a hit that left a character on 1 health or more, where `Shielded` (or `Avoided`) was at least the health left; several in one round are one moment, the amounts added; sized as kept in. **Kill before act:** the first lethal hit on a monster by the party while `PlayedThisRound` was false, where the Threat forecast expected 3 damage or more from a monster of its class; size = the kill lever's gain at that round's start. **Exhaustion:** `ActorOnDeath` of a character; always shown. **Swing:** a round that moved the win chance by 10 points or more, from the second round start on and with the objectives listed. A moment shows at 5 points or 5 health; those sized in points rank above those sized in health. Whole rounds, not turns, so a swing is credited to nobody. | Log | 4 |
| **Records** *(Phase 4 §4l, Records tile and the stars)* | Each character's figures for one scenario, kept per campaign for the scenarios that ended in a win or a lose, and compared with the best of them. A character is its class; a summon has none. **Damage** = effective damage (the Damage tile's); **kills**, **kills before the monster acted**, **healing** (given plus to itself), **shielded** (the Support tile's damage shielded), **assists** (damage, heal and shield assists added), **damage taken**, **XP** = the same tiles' figures; **condition damage** = the Poison and Wound damage credited to it by §4i's ledger on monsters; **biggest hit** = the largest single hit on a monster, overkill left out; **most damage in a round** = the most effective damage it did in one round. A total adds up when a scenario is played over two launches, and a largest stays the larger. A figure is a **new record** when it is above the best of every earlier finished scenario of the campaign and that best is above zero; the best of *this scenario* is kept beside it. The biggest key moment was in the design and is not kept. | Log | 4 |
| **Threat removed** | For each kill: `1[not yet acted]·E[A_m] + Σₖ₌₁..K γᵏ·E[A_m]`, where `K = min(R_left, expected rounds m would have survived)` and `γ = 0.8` *(tune)* | Engine | 2 |
| Objective damage | Damage that counted toward a win condition (boss HP, `DestroyXObjects`, `KillAmount`, …) | Plugin | 2 |

### Did my support matter?
| Metric | Formula | Source | Phase |
|---|---|---|---|
| Effective heal / overheal | `EH = Σ min(h, maxHP − hp⁻)`; `OH = Σh − EH` | Log + YML | 1 |
| **Clutch heals** | Heals that cut P(exhaustion within 2 rounds) by ≥ 0.2 *(tune)* | Engine | 4 |
| **Damage prevented** | Shield absorbed + retaliate dealt + condition value. Stun → `E[A_m]`; disarm → attack part of `E[A_m]`; immobilize → `E[A_m]·P(m must move to attack)`; muddle → `E[A_m] − E[A_m \| disadvantage]`; invisible ally → expected damage it would have taken as focus. | Engine | 2 |
| **Assists** *(built after Phase 1, Damage and Support tiles)* | Damage, shield and healing that others got from **your cards**: `Σ` effective damage of attacks made with your card by another character; the damage your shield on an ally absorbed (shared by strength when several shields were up that round, and only for the part the known shields explain); healing from your card played by someone else (a Medical Pack), healing from an attack modifier card in your deck when your companion summon draws it (it stays the summon's own healing), and healing from your persistent card that heals (a song, an aura): the game logs the bonus firing as a heal with no card, so it is credited to the owner of the one such card on the board that isn't the healed character's own, and left uncredited when that is ambiguous; a heal that restored and removed nothing is no assist. A heal from your card that takes off Poison or a wound, in any of these ways, is also a **cleanse assist**, even when no health comes back (curing Poison restores none); it counts once whatever it removed. The one who acted keeps the number in their own column too, so you see both the output and who helped. A card's owner is the `Character` of the ability card in the rules export, so every card is covered; summons never count as a character, and items and modifier cards (which share ID numbers) are ignored. | Journal + rules | 1 |
| Synergy | Elements you infused that allies consumed, plus the HPE of the effect that consumed them; also realized value of buffs (bless, strengthen) | Log | 1 |

### Am I spending resources well?
| Metric | Formula | Source | Phase |
|---|---|---|---|
| **Stamina pace** | `pace = S − R_need`. Positive means you'll finish before exhausting. | Plugin + Engine | 2 |
| Cards on the board *(built in Phase 1, Pace tile)* | Persistent bonuses sit in none of hand, discard or lost, and are credited to the character whose deck the card belongs to (a card given to an ally is still its owner's). `Turns` leaves them out. **When back** = `T(h, d + returning) − T(h, d)`, the turns gained when the cards that return to the discard pile are back. **Burnt** = `T(h, d + lostWhenEnds) − T(h, d)`, the turns the cards that will be lost cost (already out of `Turns`), where `T` is the turns-left formula and `h`, `d` the hand and discard counts. Whether a card returns or is lost comes from the half that was played. | Journal | 1 |
| **Loss-card ROI** | `HPE(card) / ((G(n) − G(n−1)) · v_turn)`. Above 1 means it was worth burning. The turns cost shrinks as your hand shrinks: 10→9 cards costs 5 turns, 8→7 costs 4. | Engine | 2 |
| Negation cost | HP saved ÷ stamina turns given up when losing 1 hand card or 2 discard cards to negate damage | Plugin | 2 |
| Rest quality | On rest: was the lost card the lowest-value one available? Was long vs. short the better choice, given current HP and pace? | Plugin + Engine | 2 |
| **Card value table** | Mean HPE per use, by card and half (top/bottom), across scenarios; plus cards never played. Feeds deck-building and level-ups. | Log (your cards) | 1 |

### Am I positioned well?
| Metric | Formula | Source | Phase |
|---|---|---|---|
| **Exposure** | Expected incoming damage at the hex where you end your turn (threat map). A *danger turn* is one where P(incoming ≥ current HP) > 0.25 *(tune)*. | Engine | 2 |
| Tank share | Monster attacks you absorbed ÷ all monster attacks, weighted by your remaining HP %. Shown for tank roles. | Log | 1 |

### Are we winning, and how good were my decisions?
| Metric | Formula | Source | Phase |
|---|---|---|---|
| Win% | `P(win \| s)` after every event | Engine | 2 |
| **WPA** (win probability added) | `P(win \| after) − P(win \| before)`, totalled per action, card, merc and round. Key moments = the biggest absolute swings. | Engine | 4 |
| **Accuracy** | Regret `r = P(win \| best) − P(win \| chosen)` in percentage points, mapped to `100·e^(−k·r)` with `k` *(tune)*, Lichess-style. Labels by `r`: < 1 Excellent, < 3 Good, < 7 Inaccuracy, < 15 Mistake, ≥ 15 Blunder *(tune)*. | Engine | 4 |
| **Review gap** *(built in Phase 4 §4f, Review tile; stands in for Accuracy until Phase 5)* | `gap = V(advised) − V(played)`, both scored by the advisor's own model on the same board, in **expected health** (not win chance). Per moment (a card choice, or a character's turn): `same` when `\|gap\| ≤ 0.05`, `advice` when it is higher, `yours` when what was played is, `unweighed` when the advisor never ranked it. Per scenario one line, not a grade: moments played as advised, the sum of the gaps where the advice was ahead, how often the play was, and the largest gap with its round. A turn is compared by its cards and halves, not its aim. Not a regret in win chance, so no letter grade and no `100·e^(−k·r)` mapping until the value `V(s)` is calibrated in Phase 5. | Engine | 4 |
| **Luck index** *(built in Phase 1, simple version, Damage tile)* | `Σ (attack after the modifier cards − E[attack])` over a character's attacks (the attack value is taken before the target's shield, which the event's final value already has taken off), where `E` is the exact expected attack from the modifier deck in the latest `live` line before the draw (same maths as the Deck tile, with the attack's own advantage or disadvantage). It is in attack points, not yet HPE. Positive is luckier than the deck's odds. It is exact when a character attacks once per round and an approximation otherwise, because cards drawn earlier in the same round aren't taken out of the deck yet. Attacks it can't judge (no `live` line yet, hidden deck in co-op, no known card) are left out, and the tile says how many attacks it covers. Shown beside performance so luck and skill stay separate. | Journal | 1 |

#### Win% v1 priors (P2-M5 S3, measured 2026-11-20)
The damage race in [phase-2-m5-plan.md](phase-2-m5-plan.md) §3.4 shrinks each character's observed rates toward these. They live in `OutlookSettings` (`Engine/Evaluators/OutlookSettings.cs`).

| Symbol | Value | Meaning | How it was measured |
|---|---|---|---|
| `r0` *(tune)* | 5.8 | Effective damage per character per round, summons folded in | Pooled over the finished or resumed scenarios with a `live` line and at least 3 completed rounds: `journal-1027` (4 characters, 3 rounds), `journal-1712` (4, 4 rounds), `journal-map` (2, 20 rounds): 394 effective damage over 68 character-rounds. Player counts come from the `live` line (the stats' own "Player" keys also hold non-party actors) |
| `cv0` *(tune)* | 0.45 | Coefficient of variation of the party's effective damage per round | Per scenario: 0.55, 0.16, 0.49 (mean 0.40, median 0.49). The two long ones agree and the 4-round one is tight by chance, so 0.45 |
| `x0` *(tune)* | 2.7 | Enemy damage taken per character per round, before the Threat forecast exists | The same pooling: 186 damage over 68 character-rounds |

The other symbols of the damage race: `r_c` a character's damage rate per round (observed, shrunk toward `r0`), `h_c` the rounds it can still contribute (the smaller of what its cards and its health last), `N` the enemy health still to remove, `H_end` the round the race ends (the party's last character falling, enough characters falling, or a round limit). Definitions: [phase-2-m5-plan.md](phase-2-m5-plan.md) §3.4.

Three scenarios and one of them is 20 rounds long, so these are rough. They are weights in a shrinkage average (`k = 2`), so the observed rates take over after a few rounds. Re-measure when the `captures/raw` set grows, and when a loss is recorded (the new `result` line).

## 4. Role lens
1. For each class, compute **potential value shares** from its YML cards across 8 categories: damage (attack × targets, including AoE), healing, mitigation (shield, retaliate, invisibility), control (conditions, push/pull, immobilize), summons, mobility, loot, and element generation. Seed and sanity-check the vector with the game's own role text (`Character.Role`; the Brute's is "Melee Damage/Tank", see [yml-export-format.md](yml-export-format.md)).
2. Normalize them into a role vector `r` (it sums to 1). You can override it per class.
3. **Composite impact** `I = Σₖ rₖ · zₖ`, where `zₖ = (your metricₖ − baselineₖ) / σₖ`.
4. **Role fit radar:** your *realized* value distribution vs. the class's *potential*. This shows, for example, that your support class spent its turns attacking.
5. Typical emphasis:
   - Tank-like: tank share, damage prevented.
   - Burst caster: loss-card ROI, kill-before-act.
   - Support: effective heal, clutch heals, synergy.

## 5. Baselines and "underperforming"
- **Baseline key:** class × level band × difficulty × scenario objective type.
- **Shrunk mean:** `μ̂ = (n·x̄ + k·μ₀)/(n + k)`, with `k = 5` *(tune)*. `μ₀` is your all-scenario mean for that class, falling back to a simulated class par.
- **Live band:** the 25th–75th percentile for the current round number.
- **Alert:** "underperforming" only when *all* of these hold:
  - The composite impact sits below the 25th percentile for 2+ consecutive rounds.
  - The gap isn't explained by the luck index.
  - Pace is negative.
- **Trends:** the per-class progress page plots accuracy, impact per round, stamina efficiency and exposure over time.

## 6. Templated explanations (no LLM needed)
These are examples of the format; the numbers are illustrative.
- *Overkill 4:* Archer at 2 HP took 6. The same attack on the Guard would have killed it before it acted (≈ 3.1 expected damage denied).
- *Kill before act:* Hound killed at initiative 12, before its turn at 54. It would have hit Sawbones for ≈ 2.4.
- *Loss-card ROI 0.6:* the loss card created 5 HPE but cost ≈ 4 turns (≈ 8 HPE at your current pace).
- *Danger turn:* you ended on a hex where 2 archers focus you; expected incoming 6.2 vs. 5 HP (38% chance you'd be forced to lose cards).
