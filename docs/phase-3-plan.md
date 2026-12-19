# Phase 3 plan: the advisor, "What should I do next?"

> **Status (2026-11-22): P3-M1, P3-M2 and P3-M3 are built.** P3-M3 lists every legal way to play a card half on the board, for a character and for a summon it commands (§3b). On your saved journals every half that could be checked, 260 of them, is among the plays listed, and none disagrees. `CardEffects.Of` types every card half in your real export (1619 effects, none left as "Other"; merged abilities carry their parts, found by the key that set the type, since the game renames a few). `CardValues.Of` prices a half in expected damage (from `ModifierDeckOdds` over the live draw pile), healing, shield, retaliate and movement, lists the effect types it cannot price, and gives the turns a lost half costs. The Cards tile shows it: on Home, each character's best attack and best heal or shield, with what losing the card costs; its full view lists every card in hand with both halves. Full views came with a toolbar (§3a). Checked in a real scenario on 2026-11-22: the numbers match the game's cards. The plugin now also writes the loot still on the board and the goal hexes of a reach-position objective, revealed tiles only (in the next installer). **P3-M4 is built in two parts (2026-11-23):** a greedy baseline ranks the turns a character's two cards allow (§3c), and a search that looks across both halves beats it on your recorded turns (§3d). `GhCoach.Host advise` prints either for any recorded turn. **P3-M5, a first version of card selection, is built (2026-11-24, §3e):** every pair of the hand is scored by the best turn it allows, on several threads (median 173 ms and p95 1.86 s on your 156 recorded selections, one tail of 9 s on a crowded board), and `advise --select` prints the best pairs next to the one the player took. **P3-M6, the Ask tile and its key, is built (2026-11-24, §3f):** `F10` asks the host, which weighs the card choice or the turn in progress for the character that is acting (who that is, is read from the journal's events, and was never wrong on 621 recorded turns, though it cannot yet name a character that has not acted once in the scenario) and answers with the top three plays, each with its damage, kills, healing, the damage still to take, the stamina turns it costs and a sentence on why; the *What next?* tile shows them. The Electron suite asks both the real host and a stand-in, and it was played in a real scenario for the first time on 2026-11-24, which led to the advice for the second half of a turn (§3f). **Songs, Step 1 (this round), is built (2026-11-24, §3g, "Step 1, as built" at its end):** the Soothsinger's shield, retaliate, heal and disadvantage songs are priced for the rest of the round; a shield counts against each attack; an aura shields the allies it reaches, not the singer; the songs on the board count for every character; and the advice names the song a new one replaces. Her round-1 card choice on the first play session's board was a tie; it now ranks Defensive Ditty + Echoing Aria first, and of her 38 recorded selections every pair is tied in 3 (it was 7). The p95 of turns, selections and the Ask key moved by under 4%. **Songs, Step 2 (next round), is built (2026-11-24 and 25, §3g, "Step 2, as built"):** a play is also worth what it does next round, against the monsters' reply with every monster acting: a monster it may kill, the songs it leaves up, and a song slot it takes. The tile shows this as a `next round` figure. On your saved journals the top turn changed in 5 of 140. The pair you took ranked better in 12 selections and worse in 5, and no p95 got worse. Both are in the installer dropped on the share on 2026-11-25; neither has been played yet. **Conditions are designed (2026-11-25, §3h). Step 0, Poison already on the board, is built (2026-11-25, §3h, "Step 0, as built"):** an attack on a poisoned figure is 1 stronger, whichever side makes it, and a heal on a poisoned ally restores no health but cures it, which is priced for this round and the next. On your saved journals the top turn changed in 33 of 140. **Step 1, the Poison and Curse a turn applies, is built (2026-11-25, §3h, "Step 1, as built"):** the advisor now picks targets for them, counts what Poison and Curse are worth this round and next (and what Poison on your own side costs), and the steps say what each play does to whom. The top turn changed in 24 of 140, the pairs you took that carry Poison or Curse rank clearly better, and the slowest card choice takes less than half as long. **Steps 2 and 3 of §3h are built too (2026-11-25), and the installer dropped on the share on 2026-11-25 at 19:26 has all of §3g and §3h.** **Its first play (2026-11-25) beat the advice, and §3i designs what comes next. Step 1 of it, the fixes, is built (2026-11-26, §3i, "Step 1, as built"). Step 2, card choice weighing when the monsters act, is built and measured (2026-11-27, §3i, "Step 2, as built"). Step 3 is built (items 16 and 17 with D1 on 2026-12-03, item 15 on 2026-12-08, §3i, "Step 3 ... as built"; not in an installer). Step 4 is replaced by §3s of [phase-3-completion-plan.md](phase-3-completion-plan.md), built 2026-12-17. §3j, designed 2026-11-26, covers cards that work together (summons' own turns, retaliate that kills, look-ahead for commands, and pushes) and sets the order for building it all. Its Part A, summons' own turns and retaliate death, is built and measured (2026-11-26, §3j, "Part A, as built").** A health cap on summons, which replaces Part A's retaliate rule, was built and measured (2026-11-27, §3j, "The health cap"). Measuring it found a bias. You chose a finer rule instead, which drops only the killing attack's overflow. **It is built and measured (2026-11-27, §3k, "As built").** It passes its gates except one: slow turn advice takes 27% longer (95th percentile 173 → 220 ms, over the +20% limit), which you accepted. You also chose that card choice checks both starting positions when it can't tell whether monsters move before you. **That is built and measured (2026-11-28, §3l, "As built").** It checks both for a deck from ¼ to ¾ likely to come first, because splitting every unsure deck took card choice just past its 3 s. **§3i Steps 1 and 2, §3j Part A, the fixes made after it, §3k and §3l are in the installer dropped on the share on 2026-11-28 at 09:35. None of them has been played yet.** **Everything else Phase 3 needs was designed on 2026-11-28, with the order to build it: [phase-3-completion-plan.md](phase-3-completion-plan.md) (§3m to §3t, and the order in its §0) and [phase-3-party-plan.md](phase-3-party-plan.md) (§3u to §3x).** You agreed that order and its decisions the same day. **§3m, the one plugin change, is built (2026-11-28; not in an installer or checked in the game). §3j Part B, look-ahead for commands, is built and measured (2026-11-28, §3j, "Part B, as built"; not in an installer). So is §3j Part C, pushes and pulls with trap and hazard damage (2026-11-28, §3j, "Part C, as built"). So is the fix for the traps that cards lay, which now do their card's damage on older journals too (2026-12-02, §3j, "Traps the cards lay"; not in an installer).** The rest is not built yet. §3i's steps:
>
> - Step 1 fixes six faults that play showed: heals and shields on allies read as on yourself, filters written as maps, a monster's Shield and Retaliate, lost cards and ties, the tile's rounding, and the Bear missing at round 1.
> - Step 2 makes card choice weigh when the monsters act.
> - Step 3 prices Wound and Poison until they are cured, and the turns a lost card costs.
> - Step 4 values progress, Song of Speed, the song slot and a long rest in an empty room.
>
> After that: a plan for the party, items and elements (a plugin change), summons, re-planning the second half for each outcome of the first, and scoring by the change in V(s). (This line used to say that conditions and summons decide most of the selections where the pair taken ranks near the bottom. That had not been measured. Measured for §3h: of the 23 in the bottom quarter, 14 took a pair carrying a condition and 4 a pair with a summon. That shows where to look, not the cause.) Part of the [roadmap](roadmap.md). The research behind it is in the [research report](research/2026-11-18-gloomhaven-overlay-research.md) §2.4 (6). This plan turns that into milestones that each end green and visible.

## 1. What the advisor answers
- **In your turn:** which of your two cards, which half of each, in which order, where to move, whom to hit. The answer is the top three plays with what each is expected to do to the scenario, and why.
- **At card selection:** which two cards to take into the round (and whether to rest), given what the monsters can do.
- It is **not** a model that plays for you. It reads the journal and the map and suggests; it never sends a command to the game.

## 2. What we already have, and what is missing
| Need | Have | Missing |
|---|---|---|
| What a card half does | `AbilityCard` halves with `Ability(Type, Amount, Body)` parsed from the export | A typed reader of the properties (range, targets, pierce, jump, merged abilities, conditions) → **P3-M1** |
| Damage of an attack | Exact modifier-deck odds (`ModifierDeckOdds`) with advantage, rolling cards | The attacker's own bonuses (class perks, items, active bonuses) |
| Monster replies | The *gloom* port (`MonsterSolver`), the per-deck tracker, the Threat forecast | Running it on a hypothetical board ("if I stand here") |
| How good a position is | V(s) v1 (damage race) and the objective model | Models for loot and reach-position goals; calibration |
| The board | `map` lines (hexes, walls, doors, obstacles, and the loot still on the board) and `live` lines (positions, health, conditions, and the goal hexes of a reach-position objective) | Loot and goal hexes are in the plugin since 2026-11-22 (`BoardMap.Loot`, `LiveObjective.Positions`, revealed tiles only); both seen in real journals (loot 2026-11-22, goal hexes 2026-11-24) |

## 3. Milestones
| Step | What | Visible result | Needs you |
|---|---|---|---|
| **P3-M1** | **Card effects:** a typed `CardEffect` for every ability of a card half, merged abilities flattened. Tested on fixtures and, env-gated, on the whole real export (a report of types seen and any left untyped) | Nothing yet (data) | No |
| **P3-M2** | **Card values:** for each card in hand, the expected damage (against the live modifier deck), healing, shield and movement per half, and its stamina cost (`PlanFor`, lost or discarded). The first piece the advisor and the metrics catalogue's "card value table" share | A *Cards* tile, or extra columns on Deck: "what each of my cards is worth right now" | A scenario to look at it |
| **P3-M3** (**built 2026-11-22**, §3b) | **Turn state and legal plays:** from `live` + `map`, a `TurnState` and the plays it allows (move up to *n* with jump or fly, attack a target in range and line of sight, heal or shield a reachable ally). Reuses `HexGrid` and its line of sight | None (tests against recorded turns: the play the player made must be among the plays listed) | No |
| **P3-M4** (greedy baseline and two-half search **built 2026-11-23**, §3c, §3d) | **Turn search:** expectimax over the modifier distribution and the monsters' replies (`MonsterSolver` on the resulting board), scored by the change in V(s). Greedy baseline first, so there is something to beat | `GhCoach.Host advise --journal <file> --round n` prints the top plays for a recorded turn | No |
| **P3-M5** (first version **built 2026-11-24**, §3e) | **Card-selection mode:** sample the monsters' next cards from the deck's remaining ones, play each candidate pair out with the greedy policy, average the change in V(s); rest options. *Built so far: each pair of the hand scored by the best turn it allows; no sampling, no round simulation, no rest option* | `GhCoach.Host advise --select --round n` for a recorded card-selection moment | No |
| **P3-M6** (**built 2026-11-24**, §3f; waiting for a play session) | **Ask tile and `F10`:** top three plays, each with expected damage, kills, damage taken and stamina, and a templated sentence on why. Honest mode: your merc only in co-op | The tile | A play session |

### 3a. The toolbar and full views (built with P3-M2, 2026-11-22)
Your design: a toolbar with Home at the top, which is the tiles as before, where tiles are added and removed; and an entry for each tile's full version. What was decided with you, and what was built:
- **`Shift+F9` opens the toolbar** and gives the overlay the mouse; `Shift+F9` again returns to the game, click-through. The window never takes the keyboard, so there is no Esc; the toolbar says "Shift+F9: back to the game". The tray item is now *Toolbar and layout (Shift+F9)*.
- **The page stays as you left it** (changed 2026-11-25 on your request; until then leaving always went back to Home). It starts on Home. A full view stays up in the game, and the toolbar opens on it, until you pick another page. In the game it can't be scrolled, since the overlay has no mouse then; `Shift+F9` to scroll it. `F10` while another tile's full view is up turns to the *What next?* view, where the answer is (your choice); on Home the tile has it. The tray's *Reset layout* goes to Home, where it can be undone.
- **Every tile keeps its entry**, also when it is removed from Home.
- **A full view is a see-through panel** beside the toolbar, so the board shows behind it: the slate at 84%, the lowest that keeps the muted text at 4.5:1 over a white game screen, with the tray's opacity on top. It updates live, and everything in it is a quarter larger than on Home.
- **Cards has its own full view:** every card each character holds, both halves, the effects not priced yet, and what losing the card costs. The other tiles show themselves larger until they get one.
- **The Cards tile on Home** shows one row per character: the half with the most expected damage and the best heal or shield, each with its cost if lost.

### 3b. Legal plays (P3-M3, built 2026-11-22)
Code in `src/GhCoach.Engine/Advisor/`. `TurnState.For(map, live, actor)` is the board from the acting figure's side; `LegalPlays.Of(state, half)` lists every way to play one card half from it, each as its steps (where the move ends, whom each attack, heal or shield picks) and the hex the figure ends on. The board comes from the same `BoardGrid` the monster AI uses, now shared, so both read the map line the same way.

The rules the plays follow:
- **Order and choice.** Abilities are played in the order printed, and each may be left out. A move changes the hex the abilities after it are played from. A stunned figure plays nothing; a disarmed one doesn't attack; an immobilized one doesn't move. Plays that tie go to the one offered first, so the order they are offered in is a rule: an attack or a heal is offered left out first (one that does nothing is worth nothing for sure), a shield or retaliate is offered played first and left out last (it costs nothing, and what it is worth rests on a forecast; found 2026-11-24, when a Soothsinger shield the forecast saw no use for came out as "skip the shield").
- **Moves** (`Reach`). A walk passes allies, not enemies, neutral figures or obstacles; difficult terrain costs 2; traps and hazardous terrain may be stepped into. A jump passes over figures, obstacles and traps and pays for difficult terrain only where it lands. A flight passes over everything but walls and may end on an obstacle. Nothing crosses a wall. A closed door may be stepped onto (which opens it) but not walked past. No move ends on another figure.
- **Targets** (`Targeting`). Melee reaches the figures next to the hex with no wall between; a ranged ability reaches figures within range, counted around walls, and in line of sight (full-hex under the `FrosthavenLOS` house rule, corner to corner otherwise). Invisible enemies can't be picked. An attack on n targets offers every set of 1 to n; "all targets" offers them all together. A heal or shield with no range is the figure's own; with a range, its filter says whether the figure, its allies, or both.
- **Commands** (`Command`). A card that has a summon act (`ControlActor`: the Beast Tyrant's commands, the Summoner's) is played by the summon from its own hex, at its own move, attack and range plus the card's numbers, unless the card marks a number as the whole amount (`StrengthIsBase`, `RangeIsBase`, `TargetIsBase`). The character who commands does not move with it. Which summons play it follows the command's own targeting (corrected 2026-11-25; "Commands, corrected" in §3h): `Companion` picks the character's companion alone (the Beast Tyrant's Bear); a filter on summon allies, or on allies, reaches the character's summons within its range; and it takes as many as it prints (all for `Target: -1` or `Targeting: All`, one when it prints none), the one whose play does most first. A command that can also pick a monster (`Enemy`: mind control) or another character (`Ally`) is listed as not priced, and a half that commands no summon says so.
- **Defaults.** Attack 2 (melee) for a top half and move 2 for a bottom half.

**Area attacks** (`AreaAttacks`, added 2026-11-23). The pattern is the game's `AreaEffect` text (`0,0,G|2,0,R|1,1,R`). A pattern with a `G` hex is drawn around the attacker, on that hex, in each of the six turns; one without it is placed with any of its hexes on a hex the attacker could aim at by range and line of sight, again in each of the six turns. That hex need not hold an enemy: the first version pinned the pattern on an enemy in range, and three real halves disagreed (2026-11-24; all Plagueherald's Vile Pestilence, range 2 with a flower of seven hexes, whose victims stood 3 and 4 hexes away, so only a pattern placed on an empty hex in range can have hit them). Every distinct set of enemies a placement covers is a play; friends and the invisible are not hit. Mirror images are not offered, so no placement is listed that the game would not allow; none of the 260 real halves the golden test checks needed one (the flower is symmetrical, so those three say nothing either way: a pattern that is not symmetrical has not been met yet). A pattern that is not a list of hexes (`AreaEffect: Line` is in the export) stays "played as printed". Until 2026-11-25 the pattern's `E` hexes, slots an enhancement can fill, were counted too, which gave extra targets and extra reach ("Step 2, as built" in §3h); the golden test could not see it, because another placement still caught exactly the real victims.

Not modelled yet, and listed as "played as printed" so the search knows a choice is missing: attacks on every enemy along the move's path, attacks along a line, loot, songs and every other effect without a target. The amounts are the printed ones: bonuses from active cards, songs, elements and items are the turn search's to add (P3-M4).

**The golden test** (`RecordedHalfCheck`, and `RecordedHalvesRealTests` on the saved journals with the real export). The journal writes a live line at `ActionSelection` before each half and another after it, so each half the party played can be read out: its card, the abilities the game started (with the figure that started each and the game's own amount), the monsters each figure damaged and the figures it healed. The half is told apart by the abilities the game started; the default actions by the game's own marker. Each figure that acted is checked from its own tile, and the check passes when one listed play ends where the figure ended and attacks exactly whom it attacked. The figures act one after another (the character, then each summon it commanded in the order the game started them), so each is checked on the board the ones before it left; found 2026-11-24, when a second summon ended on the hex the first had just moved off and looked blocked. A summon's own turn comes before its character's, as a turn of its own (its abilities are `CardType None`, between its own `StartTurn` and `EndTurn`), so the live line a half starts on already has it; inside a half the character's `ControlActor` is always started first (all 168 halves with more than one figure in the saved journals, 2026-11-24), so the order the check uses is the order of the game. Moves are taken at the game's own amount, so the rules of movement are tested on their own (four halves moved one further than printed, from a bonus).

Result on the five journals with map lines: **260 halves agree, 0 disagree**. Of the 355 halves in all the journals, 95 are skipped, each with its reason: 46 in journals with no map line yet, 19 with an item used (its effect isn't on the card), 10 whose victim can't be told apart in a journal written before monster ids, 8 songs, 6 with a door opened or an obstacle gone during the half, 3 with two summons of one class, and 3 where an ally was given an action on another's card.

The 5 "door opened mid-half" were misread (found 2026-11-22). The plugin writes the `map` line just after the `live` line of the same phase change, so a door opened in one half shows up right after the line that opens the *next* half, and the next half was the one skipped, though it is played on the new map. A `map` line that comes before a half's first event is now that half's own board, which also keeps the loot now in the `map` line from skipping the half after every pickup. Checked again on 2026-11-22: 4 of the 5 now agree, and the fifth is skipped for a victim that can't be told apart.

The same ordering had a second half, found on the first journal with loot (2026-11-22). The half that opened the door is the one just *before* that line, and nothing marked it: it was checked against the map from before the door opened, and disagreed (the Plagueherald's move ended in the new room, on a hex the old map didn't have). A `map` line right after the `live` line that closes a half now marks that half as one whose board changed, so it is skipped with its reason, and the half after it starts on the new board. A change that is only in `loot` is not a change of board, so a token picked up costs no half.

### 3c. The greedy baseline (P3-M4, first part, built 2026-11-23)
Code in `src/GhCoach.Engine/Advisor/`. It is the thing the search has to beat, and the first thing that says something about a real turn.
- `PlayValues.Of` prices one play on a board: expected damage and kill chance per target against the actor's live modifier deck (with the attacker's advantage or disadvantage), the healing that was really missing, the shield each figure gets, and the ability types it has no price for.
- `HypotheticalBoard.Next` gives the board after a play, for the next half. It takes the most likely outcome: a target loses its expected damage rounded, and is gone when the attack is more likely to have killed it than not. (The search that follows will branch on the draw instead.)
- `GreedyTurn.RankWithin` lists every turn two cards allow, up to 14: which card in which slot, the default attack 2 or move 2 in either slot, either order. Each half is played as well as it can be at that moment (damage, healing, a shield that has damage to take off), on the board the half before left. A turn scores as **damage dealt + health healed − the damage the monsters are still expected to do to the party afterwards**: `ThreatForecaster` on the board the turn leaves, less the shields it gave. A move is only told apart from another by that exposure.
- A card that commands summons (`ControlActor`) is priced too (`CommandRules`: the summons' stats from the export, and who owns each from `SummonOwners`). Each summon the acting character owns plays the card's nested abilities from its own hex, one after another on the board the one before left, and attacks with the owner's modifier deck. A summon with no single owner is not commanded. A summon's own safety is not forecast: on a tie it stays put, which also keeps these plays cheap (the Summoner's five summons would otherwise cost five forecasts a half).
- `TurnAdvisor.For` does this for a recorded turn (`RecordedTurns` groups the halves): the two chosen cards and the modifier deck from the live line before it, the board from the map line, the monsters' decks from the journal before it.
- `GhCoach.Host advise --journal <file> --rules <ModdingExport folder> --round <n> [--actor <class id>] [--top <n>]` prints the top turns for each character's turn in the round, next to what was played.

**What it cannot see**, which the output says where it can:
- *Not priced:* conditions (poison, stun, muddle…), the Summon ability itself (a new summon's attack or health), songs (the shield, retaliate, heal and disadvantage songs are priced since 2026-11-24, §3g), retaliate on ordinary cards, where an area attack lands, item and active bonuses, XP. A turn that gives one of these up looks better than it is, so the command lists the unpriced types of every turn it weighed. On your 140 recorded turns the best turn leaves out (area attacks aimed, 2026-11-24; before they were, an attack played as printed was left out 8 times, now 4): strengthen 7, stun 7, summon 6, a song 6, poison 5, push 5, retaliate 4, curse 4, an attack played as printed 4 (`TurnAdvisorRealTests` prints the list); none stands out, so pricing conditions is a number of small gains, not one. A card sent to the lost pile is flagged, not charged: there is no stamina term yet.
- *The revealed board only.* A turn that opens a door and fights in the new room is advised as if the room were not there (seen on 2026-11-22: the Plagueherald's turn comes out as "do nothing").
- *A target's shield* is not in the live line and counts as none.
- *Greedy.* It never looks at the next half, so a move is picked for where it is safest and not for what it sets up.

**Latency.** A forecast cost about 11 ms per (monster, card) case in the monster solver, so 250 ms on a busy board (before the cases shared the board's work, §3d: the numbers of this paragraph are from then); the deck rebuild, the odds and the plays are a few ms each. What is spared is forecasts: a half with nothing coming stays put without asking where else to go; when plays tie, only five tiles are asked about (staying, then the farthest from the enemies); the turns are weighed in the order of what they do before anyone answers; and there is a budget of 2 s, after which the turns weighed so far are returned and the advice says how many of the possible turns that was. On the 140 turns in the saved journals that can be advised (24 more have no map line yet, 15 do not have two cards chosen), run with `TurnAdvisorRealTests` (the baseline, before the search of §3d): **median 0.3 s, p95 2.1 s, slowest 2.4 s**, no errors (measured again once commands were priced); 125 weighed every option, 15 ran out of time after about 5 of 14. The slowest are the Beast Tyrant's and the Summoner's turns on big boards, where the monsters' forecast is the cost, not the commands. (Re-timed with the search of §3d, after the cases of a forecast began to share the board's work: median 60 ms, p95 657 ms, slowest 1.6 s, 2026-11-24.)

### 3d. The two-half search (P3-M4, second part, built 2026-11-23)
Code in `src/GhCoach.Engine/Advisor/TurnSearch.cs`. `TurnAdvisor` uses it; `advise --greedy` prints the baseline of §3c instead, to read the two side by side.

**What the baseline got wrong.** A half that only moves was placed for safety alone, so "Move 3 on one card, then Attack on the other" was rated as if the move went nowhere, and the turn was never found unless the one card had both the move and the attack. That is a common pair of cards.

**What the search does.** For each way of ordering and choosing the two halves, every place the first half can leave the figure (one play for each end hex and set of figures hit, healed or shielded) is tried together with the best the second half then does from there, on the board the first half left. What a play does is its damage, healing and the shield that has damage to take off; screening that costs a few milliseconds and asks the monsters nothing. The turns with the most in all are kept, and among them the monsters are asked about the five boards likeliest to be safest (staying put, then the farthest from the enemies). The greedy turn for the same halves is weighed with them, so a turn never scores below the baseline's.

**Result on your recorded turns**, `TurnAdvisorRealTests.The_search_is_read_against_the_greedy_baseline_on_every_recorded_turn` (no clock, so the same on every run; it takes about 35 seconds): of 140 turns the top turn changes in 35. The search scores higher by 0.05 or more in 33 of them (1.9 on average, in the same units as the score: damage and healing, less the damage still to come) and lower in none. It finds more damage and healing in 21 and less in 6, where the turn it prefers trades some damage for much less to take. The five that gain most all play a half with a move first and attack from where it leaves the character (two are the Summoner's, one each the Beast Tyrant's, the Plagueherald's and the Soothsinger's); the baseline attacked from where the character stood, or without moving. Part of each gain is the shield or the tile, not only the damage. (Measured again on 2026-11-24, with area attacks aimed; the first figures, 2.5 on average and more damage and healing in 25, were from before.)

**Kills weighed** (added the same day). The board a play leaves still takes the likelier outcome, for the next half to be played on, but it no longer decides what the monsters can do to the party. `HypotheticalBoard` remembers each monster the plays may have killed and the chance (the likeliest of the attacks that hit it; a certain kill is simply gone). The forecast now says what each monster does on its own (`ThreatForecast.Monsters`: its expected damage to each class, the cards equally likely), and a turn's exposure is worked out on the board with every monster not surely dead put back, each counted for the chance it is alive. No forecast is added: the board asked is the same size. A reply that does not say which monster does what (`MonsterReply.ByMonster` null) is asked of the board as the plays leave it, as before.

Measured on your recorded turns (`TurnAdvisorRealTests`; figures of 2026-11-24, with area attacks aimed: 46 of the 140 and 12 below; at the first measurement, 39 and 9, with the search then at 38 and 2.35): 46 of the 140 best turns hit a monster with a kill chance between 5% and 95%. The exposure shown for those was either that monster's full damage (a kill chance of half or less) or none of it (more than half), so the turns near the half mark were scored with a cliff in them. The best turn itself changes in 12 of 140 once the kills are weighed (of the six the test prints, two differ only in a tile and four in which halves are played), so the weighing mostly corrects what a turn is said to cost, and sometimes what is chosen. The search still beats the baseline on the score they share: the top turn changes in 35, the search scores higher by 0.05 or more in 33 (1.9 on average) and lower in none.

**Latency** (2 s budget, `TurnAdvisorRealTests.Every_recorded_turn_is_advised_without_error_and_within_the_time_limit`), measured on 2026-11-24 once the cases of a forecast shared the board's work (below): **median 60 ms, p95 657 ms, slowest 1.6 s, and all 140 turns weighed every option**. Before, it was median 0.31 s, p95 2.1 s, slowest 2.2 s, with about 20 of 140 turns out of time after about 4 of 14 options (more than the baseline's 15, as each turn asks about the five boards of the leads as well as the baseline's turn). The slowest turns are still the forecasts: Plagueherald's round 2, 13 monsters, took 47 forecasts in 1085 ms, 23 ms each. The turns are weighed in the order of what they do, so if the budget does run out the ones cut are the least promising.

**Forecast speed** (2026-11-23). The forecast is the cost of a turn (§3c), so it was timed on its own: `ThreatForecasterTests.A_busy_boards_forecast_time_is_reported`, run with `GHCOACH_BENCHMARKS=1` (skipped otherwise, since a timing test is flaky on a busy machine). It forecasts a made-up board of 10 monsters and 3 heroes, 5 cards each (melee, ranged, one ranged area attack) on a 26 x 18 board with walls that block sight, in a Debug build, and prints where the time goes. It was **134 ms** and each solve started from nothing: the board's hex grid, the lines of sight and the travel graph were built again for every (monster, card) case, though they are the same for all of them. They are now shared by the cases of one forecast (`SituationBuilder.Prepare` → `PreparedBoard` → `SharedBoard`):

| What is shared by the cases of a forecast | Forecast time |
|---|---|
| Nothing (before) | 134 ms |
| The hex grid and its distances and lines of sight | 76 ms |
| + the travel graph of each way of moving | 62 ms |
| + the cheapest-travel search from each start hex | **40 ms** |

The advisor asks about many boards of one map in a row (one for each way a turn may end, the heroes in different places), so `TurnAdvisor.MonstersReply` also keeps one prepared board for the whole query: the grid, the lines of sight, the distances and the travel of each layout of characters stay for the next board. Six boards of the made-up map one after another, as the benchmark's last line prints: **45 ms each alone, 30 ms each on one prepared board**. (`ThreatForecaster.Forecast` takes the board as an optional hint and makes its own when it is not given or does not reach every figure.)

Same answers: the shared board is checked against solving each case alone, on a hand-built board and on 25 random boards with two layouts of figures each, with the key mutated (leave out the jump flag, or the characters) to see the check fail; and a forecast on a board prepared for another layout is checked against the forecast without it. The sight cache is now keyed by the sight rule too, as a grid shared between two rules would have answered the second with the first's answers. What is left is mostly the solver's own work per case (about 0.7 ms a case in this build), which differs per monster. **On the saved journals** (2026-11-24, the same tests): a forecast on the slowest turns now takes 23 ms on average (the earlier figure was about 250 ms on a busy board, not the same boards), an advised turn from a median of 0.31 s to 60 ms (p95 2.1 s to 657 ms), and no turn ran out of the 2 s budget; the real-journal comparisons of this section, which take the clock out and weigh every option, went from about four minutes each to about 40 seconds. That is a larger gain than on the made-up board (3.4 times); the likely reason, not measured, is that real boards have more ranged attacks and sight lines, which the shared grid keeps from one monster to the next.

**What it still does not do.**
- *Re-plan the second half for each outcome of the first.* The player sees the draw before the second half and chooses with it; the search plays the second half for the likelier outcome only, and the chance of a kill counts only in the damage to come. Two hits on one monster count as the likelier of the two chances, not their combination, and the monsters' plays are not worked out again when one of them is gone (a monster's share is its expected damage with all of them there).
- *Weigh damage against exposure beyond the boards it asks.* The turns with the most damage and healing come first and exposure only tells those apart (and the baseline's turn is weighed against them), so a turn that does a little less to take much less may not be among those asked.
- *Score by the change in V(s).* A turn is still damage and healing less the damage to come.
- Everything of §3c's list of what is not priced, and the revealed board only.

### 3e. Card selection (P3-M5, first version, built 2026-11-24)
Code in `src/GhCoach.Engine/Advisor/CardSelection.cs` (the ranking), `Recorded/RecordedSelection.cs` (where a journal shows cards being chosen) and `CardSelectionAdvisor.cs` (a recorded selection in, advice out). `GhCoach.Host advise --select --journal <file> --rules <export> --round n [--actor <class>] [--top n]` prints, for each character who chose that round, the best pairs of its hand next to the pair it took, or that it rested.

**What it does.** Every pair of the hand (10 cards: 45 pairs) is scored by the best turn the two cards allow on the board as it stands, found by the two-half search of §3d, with the hand and the modifier deck of the character's own line and the monsters' decks rebuilt from the journal before the selection. The pairs share one record of what the monsters would do to each board. A pair acts at the earlier of its two initiatives. This is a first version: it ranks pairs by the turn they allow, it does not sample the monsters' next cards or play the round out, and it has no rest option.

**Where a journal shows it.** The live line of phase `SelectAbilityCardsOrLongRest` has every hand and nothing played; the next live line has the two cards each character took in its `round` list, the one whose initiative counts first, or `longResting`. A selection with no map line before it, or a hand the line does not list (hidden cards, or a journal from before they were written) is not advised, and the output says why. Of the 191 selections of a character in your saved journals, 156 are advised, 24 have no map line and 11 have no hand.

**Time.** The survey of a pair (what its halves can do, §3d) is most of the cost: the survey and one turn for each pair took 72 to 84% of the search of the three largest hands with the monsters' forecast left out (the forecast added 5 to 20% more), and it is the same work whatever the monsters do, so the pairs are weighed on several threads (`CardSelection.DefaultWorkers`: half the processors, 12 of the 24 here, so the game keeps the rest). What had to be made safe for it: the grid's distance, range and sight caches (`HexGrid`), what a board keeps for the solver (`SharedBoard`), and the record of what the monsters do to a board (a board is asked about once, however many threads come to it; boards are forecast side by side). Each has a test that fails without the change: a plain dictionary corrupts under 16 threads on the grid, the shared board's graphs fail a threaded solve, and the monsters are asked about a board up to four times without the guard. Each pair is given an equal share of the time that is left (scaled by the threads) and is always weighed for at least its best turn; `RankedPairs.Cut` counts the pairs whose own search was stopped short, and the output says so.

Measured on your saved journals (`CardSelectionRealTests`, 2 s budget, 12 threads): **median 173 ms, p95 1.86 s, 141 of 156 selections weighed every pair in full, 15 had some pairs cut (244 of 2205 pairs)**. The largest hands, 11 cards and 55 pairs at the start of a scenario, took 5.7 to 16.8 s on one thread and 2.1 to 2.9 s now. Two earlier attempts are worth knowing about. Weighing the pairs one after the other until the time ran out left the last pairs of a large hand unweighed (18 of 156 selections, and the pair the player took was one of them in 9). Giving each pair a share of the time on one thread weighed them all but made things worse (p95 2.5 s, slowest 22.9 s), because even one turn for each of 55 pairs costs more than the whole budget on a busy board, and a pair cut short is scored on its first turn, which ignores what is to come. **The tail:** one selection takes 9 s, a round 2 hand of 36 pairs on a board of 13 monsters; with the monsters left out, its pairs take 24 s one after the other (0.7 s each, 2.4 s for the worst), because four cards (the multi-target ones) multiply the sets of targets on a crowded board. Garbage-collector settings made no difference. The next saving is in the survey: prune the target sets, and share the first half's work between the pairs that have the same card.

**Read against what the player took** (156 selections, 155 weighed the pair taken): the pair taken is first in 56 and in the top three in 82; on average it ranks 6.9 of 14.2 (a random pair would be first about once in 14), and it scores within 0.05 of the best in 82. This is agreement, not accuracy: a player knows things the score does not. Where the pair taken ranks near the bottom it is usually conditions and summons, which are not priced (§3c): the Plagueherald's Poison, Curse and Immobilize cards, and the Summoner's summons, are the cases the output lists under "not priced".

**Not weighed.** When the character acts against the monsters (the forecast has the monsters act after the party, so going first is worth nothing), the cards a pair loses and the turns it leaves, a long rest, and what the other characters will do. The output ends with that list.

### 3f. The Ask tile and `F10` (P3-M6, built 2026-11-24, not yet played)
Press `F10` (or *What should I do next?* in the tray) and the *What next?* tile, the last tile of the default layout, shows the best plays for the character that is acting: up to three, each with the damage it deals, the kills, the healing, the damage still to take and the stamina turns it costs, and one sentence on why. The best play also lists its steps; the tile's full view (`Shift+F9`, then *What next?*) lists the steps of every play and every character.

**What is asked.** `LiveAdvisor.Ask` (`src/GhCoach.Engine/Advisor/Live/`) reads the journal as it stands. In the card-selection phase it advises the choice of cards for each character whose hand the live line lists, with the advisor of §3e. At any other moment `ActingNow` says who is acting and the turn is advised with the search of §3d: a monster or a summon acting gets a note and no plays; a character whose cards are not listed gets a note; and when the game has not said who is acting, each character with two cards chosen is advised and the answer says it is provisional. A play is the advisors' pair or turn as it is, with its figures, plus a stamina figure (the turns its lost halves take away, one lost card after another, from the hand and discard on the live line) and a sentence from `PlayWhy`: the best play "trades the most health: 4.9 damage, 0.6 kills, 3 healed, 1.3 still to take" and what it has over the next, or that the next is within rounding; each later play says how far below the best it is, and from what. A template, not a model. Notes, reasons and, since 2026-11-25, the steps of each play name a character, a monster or a summon as the game does (`ActorNames`: "attack Forest Imp Elite at (4,10)"), and the id only when the rules have no name. Examples of step text further down, written before that, show ids.

**The second half (built 2026-11-24).** A card leaves the character's `round` list only when its half is finished, so between the halves the list has one card and the live line shows the board the first half left. `LiveAdvisor` reads the character's first half of the round from the journal, finds the slot of its card it was played in (`RecordedHalfCheck.SlotPlayed`: the game's default marker; else the abilities it started, told apart by what a commanded summon started when both halves start `ControlActor`; a song by the `TPlaySong` name the export gives its half), and the half left is the other slot of the card that is left, played as that card's own half or as the default action of the slot (`GreedyTurn.RankHalfWithin`, each as well as it can be on the board now: with one half there is nothing after it to look ahead to). The plays are titled "Second half: …". On your 25 live journals the slot of the first half is known for 229 of the 238 turns of two halves, and where both halves' slots are known the second is the opposite slot in 197 of 200 (the three others are one card used for both halves: two Soothsinger songs and a Summoner card). Asked between the halves of each of the 238 turns, it answers 202 (30 are in journals with no map line yet, 6 have a first half it cannot place), with a median of 11 ms and a p95 of 150 ms; its best play is the kind that was played (the card's half or the default) in 191 of those 202, which is agreement on a coarse choice and not accuracy.

**Whose turn.** The live line does not say. The acting figure is the one named by the latest journal event that carries a phase actor (`CurrentPhaseActorGuid`); a monster is matched by its guid on the live line, and a character or a summon is learned from the ability events under that guid. The game logs a summon's actions as a player's, under its owner's guid, when they run inside the owner's turn, so a character on the board wins over a summon of the same class. A first reading named the wrong figure on 60 of 621 recorded turns; with the guid taken from the latest event and the character winning over the summon, it was **never wrong on the 621** (`ActingNowRealTests`: "not known" is allowed, a wrong name is not). The limit is that a character's guid is learned from the first ability it plays, so before a character has acted once in the scenario it cannot be named, and the answer is provisional: every listed character with two cards chosen is advised and it says so. Journals from before the plugin wrote the monsters' guids can leave it unknown more often.

**Honest mode.** A character is advised only if the live line lists its cards (a `hand` or `round` list). Nothing reads a card that is not shown. The advisor is ready for a line that lists your cards alone: it then advises only your merc, and the note says when the one acting is not yours. **Plugin 0.3.0 writes such a line** (§3m of [phase-3-completion-plan.md](phase-3-completion-plan.md), built 2026-11-28): online, only your own characters' cards are listed. It has not been checked in co-op yet (§3w), and no installer holds it. Before 0.3.0, `ShowAllPlayersCards=false` was the only way to hide an ally's cards, and it counted yours too (found 2026-11-25).

**Time.** 3 s in all (`LiveAdvisor.DefaultBudget`), shared between the characters advised and never less than 750 ms each. On 60 sampled recorded moments (`LiveAdvisorRealTests`; all of them when `GHCOACH_LIVE_ALL` is set) the p95 is 543 ms.

**The wire.** The overlay writes the host `{"type":"ask","id":n}`; the host answers with one `advice` line with the same id: `status` `answer`, or why there is none (`busy`, `no-scenario`, `rules-loading`, `rules-missing`, `rules-failed`, `failed`) with a `message`. It is a separate message, never part of `state`; the host works one question at a time and answers `busy` to another; nothing it does reaches the overlay as an exception. `docs/overlay-protocol.md` describes it, and golden lines in `tests/fixtures/protocol` keep the C# records and the zod schemas in step.

**The overlay.** `F10` is a third hotkey (`hotkeys.ask` in `settings.json`; an old settings file gets the default). The tray has the same as *What should I do next? (F10)*, so a key another program holds costs nothing. The main process owns the question (`askController`): it sends the ask, shows "working" at once, and shows the answer with the same id, or why there is none: no host, the host stopped, or no answer in 20 s (the host's own budget is 3 s). It is never left on "working". Asking with the overlay hidden shows it. The view lives in `App`, not in the tile, so the answer is still there after a full view and back. The tile says when the answer is for an earlier moment (a later round, or another phase) and to ask again; it does not refresh by itself.

**Checked.** Unit tests on each layer (the advisor, the host's command and answer, the controller, the bridge, the tile); the golden `advice` lines parse in C# and in TypeScript; the Electron suite asks the real host (with no rules export, so it gets its honest "not found") and a stand-in host that answers with the golden advice, and checks that the tile shows the plays in order, and that asking while hidden brings the overlay back. **Not yet:** a real scenario with the real plugin and rules, which is the visible result this milestone promises.

**Not done.**
- *The second half, further.* A shield the first half gave is not counted when the second half is weighed (the live line does not list shields). A half still being played is not advised on its own: asked during the first half, the answer is for the whole turn from the board as it was. When the first half is a song, the journal can show two halves of one card and the answer may be for the whole turn (seen in the journals, not looked into).
- Conditions and summons are not priced (§3c): a Plagueherald or Summoner answer lists them under "effects not counted".
- The tile shows one character's three plays and the steps of the best; a solo party's other characters, and every step, are in the full view.

### 3g. Songs, and what a turn does to the next round (designed 2026-11-24; Step 1 built the same day, Step 2 on 2026-11-24 and 25)
This is the design for the session that builds it. The game facts come from the game's code (`decompiled/ScenarioRuleLibrary`, with the class and method named) and from the export (`tools/rules-oracle/export`). The journal facts come from your live journals. Where something is a choice, the reason is given.

**Why.** On the first real play of the Ask tile (2026-11-24) the Soothsinger's whole hand tied. Her songs and most of her bottoms are not priced, so every pair scored the same and the "top three" were only the first three of a tie. Two of her halves are also priced on the wrong figure. Defensive Ditty's top is read as Shield 1 on her, and Echoing Aria's bottom as Shield 2 on her. The game gives both to her allies, not to her.

**What the game does.**
- *Song slots.* A character has one song slot, plus one for each `AddSong` bonus on the board (`CActor.SongSlots`); Melody and Harmony's top is one. When the slots are full, a new song replaces one: with one slot, the song there (`CActor.AddAugmentOrSong`); with more, the one the player picks (`CActiveBonusSongSlotChoice_MessageData`). A song lasts until it is replaced, because its bonus is `Persistent`. Its card then goes to the discard pile, since every song half is `Discard`.
- *Who a song covers.* The song's filter decides, judged from the singer (`CCharacterClass.FindAllSongActiveBonuses`). `Ally` is every figure on her side except her, `Self` is her, and `Enemy` is every enemy. The figure itself passes only with `Self` (`CAbilityFilter.CheckTargetType`). So her songs never cover her, and the shield and retaliate songs reach her allies only (`CActor.CalculateShield`, `CActor.CalculateRetaliate`).
- *When a song acts.* A shield, retaliate or disadvantage song acts all the time. A song with `Behaviour: StartTurnAbility` fires at the start of each covered figure's turn (`PhaseManager`, the `StartTurn` phase).
- *Auras* (`IsAura: True`). The bonus goes to the figures within the ability's range that its `AuraFilter` names, judged from the caster (`CActiveBonus.FindValidActorsInRangeOfAura`). With `AuraFilter: [Ally]` those are the caster's allies in range, not the caster.

**What the journals show.** The live line's `active` list holds the songs on the board, and a song stays there a long time. In the journal of 2026-11-20 12:17, Echoing Aria was on the board from round 1 to round 9, and Defensive Ditty from round 3 to round 8. Melody and Harmony was on the board by round 2 or 3 in every Soothsinger scenario whose start the journals have, so two songs are usually up.

**The twelve songs** are all top halves. The text is the game's own, from `LanguageExport.csv`.

| Card | What it does | Covers | Priced as |
|---|---|---|---|
| 349 Defensive Ditty | Shield 1 | allies | shield |
| 362 Echoing Aria | Retaliate 2, range 2 | allies | retaliate |
| 360 Soothing Lullaby, 372 Tranquil Trill | Heal 1 (Tranquil Trill: 2), self, at the start of each of their turns | allies | heal |
| 364 Disorienting Dirge | Disadvantage on all their attacks | enemies | disadvantage |
| 348 Power Ballad, 374 Captivating Performance | +1 Attack on one attack a turn (Captivating Performance: on every attack) | allies | not priced |
| 357 Wistful Wounding | Wound on every attack | allies | not priced |
| 350 Song of Speed, 367 Mobilizing Measure | +1 Move and +1 Range on ranged attacks (Mobilizing Measure: Move 1 before each attack) | allies | not priced |
| 368 Pull the Strings, 370 Nightmare Serenade | At the start of her turn, move an enemy 2 (Nightmare Serenade: curse one), range 5 | her | not priced |

Melody and Harmony (366) is not a song. It gives the second slot (`AddSong`), and its top is lost. The unpriced songs would need to know what the allies will attack, or a value for conditions or for movement. They are listed as "Song" under "Effects not counted". A new song that would replace one of them counts it as worth nothing.

**Decisions.**
1. *Two steps.* Step 1 prices songs for the rest of this round, which is all the score counts today. Step 2 adds the next round, for songs and kills together. A song's next round is never counted without a kill's. Killing a monster also spares the party its attacks next round, so counting one and not the other would tilt the advice towards songs. Step 1 is complete on its own and can ship.
2. *One more round, not the song's whole life.* Songs last many rounds, but the alternative to singing now is usually singing next turn. The board also changes, as monsters die, move, and come out of new rooms. So Step 2 counts one more round for everything that lasts. A longer horizon waits for V(s) (Phase 5).
3. *Worked out once per question, on the board as it stands.* A song's worth doesn't depend on where the singer moves, since a song has no range. So it is the same for every play that sings it, and no forecast is added per play.
4. *A shield counts against each attack.* In the game a shield takes its amount off every attack. The forecast will say how many attacks each monster makes on each class (Step 1, item 3). Every shield, whether a song's or a card's, is then worth `min(shield × attacks, expected damage)` for a class. A reply without attack counts, like the totals many unit tests use, assumes one attack, which is today's rule.
5. *Songs on the board are part of the board.* Every player's songs lower the damage still to take, for every play alike. So a shield card is worth less while a shield song is up. The `active` lists are written even when hands are hidden. Only the acting character's own songs can be replaced by her play.
6. *Which song a new one replaces.* With one slot, the song there. With two full slots, the one worth least. The player chooses, and the advice assumes she keeps the better one (in Step 2, judged by this round and the next together). The step names the song replaced: "sing Disorienting Dirge, replacing Song of Speed". Leaving the song out is offered after singing it, and the search picks it when the new song would replace a better one. A song whose card is already on the board is not sung again. That also covers the song halves the journals sometimes show twice.
7. *Where it shows.* Step 1 adds no figure. A song's effect this round goes into the figures there already are, less what the song it replaces would have done:
   - a shield or disadvantage, into the damage still to take;
   - retaliate, into damage;
   - a heal, into healing.

   Damage or healing can therefore come out below what the play itself does, when it replaces a song that would have done more. Step 2 adds one figure, `nextRound`, to the score, the wire and the tile.

**How each kind is priced.** Notation, from the reply on the board in question:
- `E[m][c]` is monster m's expected damage to class c this round.
- `A[m][c]` is its expected number of attacks on c.
- `alive[m]` is 1 minus the chance the turn killed m.
- A class is covered when the song covers it.

The kinds:
- *Shield s.* A covered class's damage still to take is `max(0, ρ[c] × E[c] − (s + the turn's own shields on c) × A[c])`. Here `E[c] = Σ alive[m] × E[m][c]`, and `A[c]` is summed the same way.
- *Disadvantage.* `ρ[c]` is class c's expected damage with every enemy muddled, divided by the same without; it is 1 when no disadvantage song is up.
  - It comes from one more forecast of the board as it stands, made only when a disadvantage song is in hand or on the board.
  - `BoardFigure.Advantage` already reads a muddle as disadvantage, and lets a strengthen cancel it.
  - `ExposureCache`'s key does not include conditions, so the muddled board is forecast directly, never through the cache.
- *Retaliate r, range q.* Damage dealt is `Σ alive[m] × min(r × the attacks m makes on covered classes from q hexes or less, m's health)`.
- *Start-of-turn heal h.* Healing is the sum of `min(h, missing health)` over the covered figures whose turn is still to come. In the card-selection phase that is every one of them. Otherwise it is a character with cards in its `round` list, or a hero summon whose owner has (`SummonOwners`).
- *Slot (Step 2 only).* It counts when the singer's slots are full and she holds a song in hand. It is then worth the next round of the song she would otherwise lose: the lesser of her worst song up and her best song in hand. Otherwise it is worth nothing.

**Step 2, the next round.** It needs one more forecast per question: the board as it stands, with every monster's deck as it will be next round. `MonsterDeckTracker.From(rules, before, round + 1)` takes this round's draws off and has nobody drawn yet, so every monster acts. Then:

`nextRound = (taken next round before − after) + (retaliate dealt after − before) + (healed after − before) + slot`

- *Before* is the board now, with the songs on it and nobody killed.
- *After* weighs each monster by `alive[m]` and has the songs the turn leaves. A certain kill is gone from the end board and is not among `TurnState.Casualties`, so its `alive` is 0.

The score becomes damage + healing − damage still to take + `nextRound`.

**Build plan.** Tests first, as everywhere; each item names its tests.

Step 1:
1. `LivePlayer.ActiveCards`: the card ids in `active`, read like `HandCards` (`LiveState`). Tests: a live line with `active` gives the ids, and one without gives none.
2. A song reader in `src/GhCoach.Engine/Advisor/Songs/`. `Songs.Of(AbilityCard)` gives a `Song` with its card id, kind, amount, range and whom it covers; `Songs.IsSong(CardEffect)` says whether an effect is one.
   - *What is a song.* An effect of type `PlaySong`, or one whose `ActiveBonus` has `OverrideAsSong: True`. Melody and Harmony's `AddSong` is the slot.
   - *The kind* comes from the data, never from the card id.
   - *A shield or retaliate song* takes its type and amount from the effect, its range from `RetaliateRange`, and its cover from `ActiveBonus.Filter`.
   - *A `PlaySong`* takes its cover from `Song.Filter`, and its kind from every `SongEffect`, read with `YMapping.All`: Song of Speed writes the key twice, and the indexer merges the two.
     - A `Heal` under `Abilities`, with `ActiveBonus.Behaviour: StartTurnAbility`, is a heal.
     - `AttackHasDisadvantage: True` on an `Enemy` song is disadvantage.
     - Anything else is "other".
   - *Real-export test:* exactly the twelve cards of the table are songs, with the kinds and numbers it gives. 366 is the slot. No other card in the export is either.
3. Attack counts in the forecast.
   - `ThreatForecaster` records, for each monster and target, the expected number of attacks: each play's share times each card's share, as it does for damage. It also records the distance each attack is made from: from `MonsterMove.AttackLocation` to the target's hex, measured the way the monster AI measures range.
   - These become `MonsterShare.Attacks` (by class, then distance) and `MonsterReply.Attacks` (by `MonsterReply.KeyOf`). Both are init properties, so no constructor changes. `TurnAdvisor.MonstersReply` fills the reply.
   - Tests:
     - a melee monster next to one hero makes 1 attack, from distance 1;
     - two plays that tie on two heroes give 0.5 attacks each;
     - a ranged attack from 3 hexes counts at distance 3;
     - the cards count equally.
4. `LegalPlays`.
   - A song effect becomes a new `SongStep(Type, Sings)`, offered singing first and left out last. Its type (`Shield`, `Retaliate`) would otherwise send it through the friend targets.
   - An effect with `ActiveBonus.IsAura: True` is aimed at every figure its `AuraFilter` names within its `Range`, judged from the actor, instead of by its `Filter`. That fixes Echoing Aria's bottom and the other shield and heal auras.
   - Tests: Defensive Ditty's top offers sing or leave out, not "shield the Soothsinger". Echoing Aria's bottom shields the allies within 3 hexes, not her.
5. `PlayValue.Sings`, an init property: the play sang its half's song, or took the slot.
6. A `LastingContext`, built once per question from the live line, the rules and the reply. It holds:
   - the songs on the board for every player (`Songs.Of` over `ActiveCards`);
   - the acting character's slots and the songs in her hand;
   - `ρ[c]`, when a disadvantage song is involved;
   - each of her songs' worth this round on the board as it stands, which also decides which song a new one would replace.

   Unit tests on hand-built replies: one per kind, and the slot rules (one slot: the song there; two full: the least; a free slot: none replaced; a card already up: not sung).
7. `GreedyTurn` and `TurnSearch`.
   - They take `LastingContext? lasting = null` next to `commands`, through `RankWithin`, `RankHalfWithin`, `Plans` and `Slot`, `Price` and `BestPlay`. `CardSelection.RankWithin` passes it on. Null is today's behaviour, so the existing tests stand.
   - In screening (`Benefit`, `Price`), a play that sings adds the song's worth this round, less the replaced song's.
   - `NetExposure` counts shields per attack, with the songs the turn leaves.
   - `Finish` adds a new song's retaliate to the damage and its heal to the healing, less the replaced song's, on the board the turn leaves.
   - Tests:
     - a turn that sings Defensive Ditty beats the default attack when two allies are attacked;
     - singing a song that would replace a better one loses to leaving it out;
     - two shields on one class add up per attack.
8. Text.
   - `GreedyTurn.Describe` and `PlayText` say "sing Defensive Ditty (Shield 1 for every ally)", plus ", replacing Echoing Aria" when one is replaced. A song left out reads "leave out the song".
   - The unpriced list says `Song` instead of `PlaySong`, and in Step 1 `Song slot` instead of `AddSong`.
9. Entry points. `TurnAdvisor.For`, `CardSelectionAdvisor.For` and `LiveAdvisor` (turn, second half, selection) build the context from the live line they already read. The host's `advise` goes through them.

Step 2:
10. `TurnAdvisor.RoundReply(rules, map, before, round)`: the reply with next round's decks. It is made once per question, on the board as it stands, for every character, since kills count for everyone. Its muddled version is made only when a disadvantage song is involved.
11. `TurnOption.NextRound`, worked out in `Finish` by the formula above, with no forecast. The score includes it. Tests:
    - a likely kill of a monster that hits for 3 adds about `chance × 3`;
    - a song the turn starts adds its next round, and one it replaces takes its own away;
    - the slot is worth the song it saves.
12. The wire and the tile.
    - `LivePlay.NextRound` and `AdvicePlay.NextRound`, with `nextRound` added to the zod schema, the golden `tests/fixtures/protocol/advice.json` and `docs/overlay-protocol.md`.
    - `askText.playFigures` shows "next round" when it rounds to more than 0.
    - `PlayWhy` adds it to the headline and to the differences ("saves 1.5 more next round").

**Measured before each step ships**, on your journals, with the tests and commands of §3c to §3f:
- Every test is green, and the real-export song test passes.
- No errors on the 140 recorded turns and the 156 selections.
- The p95 of turns, selections and the 60 Ask moments stays within 10% of a run made just before the change, on the same machine.
- The Soothsinger's selections: how many had every pair tied, and where the pair she took ranks, before and after. That is agreement, not a target.
- The moment of the screenshot (the live journal of the first play session, 2026-11-24, round 1): Defensive Ditty's top is sung, not skipped. Print the top three.
- Shields per attack change other classes' turns too. Count the top turns that change on the 140 and print the six largest, as §3d did.
- Step 2 also changes the top turn wherever a kill was weighed. Report the same counts, and the selections' agreement for every class before and after. Ship it only if the printed cases read as right. It adds one forecast per question.

**Step 1, as built (2026-11-24).** It follows the build list, with the differences below. The measurements are the ones the list above asks for, made on your journals with two builds of the engine run one after the other on the same machine: the last Release build made before the song work began (it has the second-half advice and no songs; the folder is not a git repository, so that build is the only "before", and that it equals the source just before the change is inferred from what it contains, not proven) and the current one. A throwaway harness advised every recorded turn, selection and Ask moment as the app does, once with the default time budget for the time and once weighed in full for what it says. It is not the test of §3e, so its times do not match that section's 173 ms and 1.86 s; compare only before with after.
- *Where the songs live.* Items 5 and 6 became one thing, `SongBoard` (`Advisor/Songs/SongBoard.cs`), carried on `TurnState.Songs`. No function gained a `lasting` parameter, and `SongBoard.None` is today's behaviour, so the existing tests stand as they were. It holds the songs up for every player, each singer's slots, the owners of the hero summons, and ρ, which is made only when a disadvantage song is up or in hand (one more forecast with every enemy muddled, made directly, not through `ExposureCache`). What a play did to it is on `PlayValue` (`Sung`, `Replaced`, `SlotsAdded`) and on the step, `SongStep(Type, Sung, Replaces, SlotsAdded)`.
- *Which song a new one replaces* is a play choice, not a rule. When her slots are full, `LegalPlays` offers one `SongStep` for each song she could replace (the only one, with one slot), singing first and leaving out last, and the search keeps the best. That is decision 6's "she keeps the better one", worked out by the search. A song already up is only offered left out.
- *Priced as designed.* A shield is `max(0, ρ·E − (song shields + the turn's own shields)·A)` for each class, with one attack when the reply has no counts. Retaliate counts the attacks made from within its range, and a heal counts the covered figures with a turn to come. A turn's damage and healing include what the songs it leaves would do, less what the songs at its start would have done, so either can come out below what its play does.
- *Where.* `Advisor/Songs/` (`Song`, `SongReader`, `SongBoard`, `SongPricing`, `SongText`), `Advisor/Coming.cs` (a reply read by class, with its attack counts and the distances they are made from), the attack counts in `MonsterAi/ThreatForecaster.cs`, and the entry points `TurnAdvisor.For`, `CardSelectionAdvisor.For` and `LiveAdvisor` (turn, second half and selection), which read `active` through `LivePlayer.ActiveCards`.

Measured:
- *Tests:* the whole solution, with the export and the journals set: 2029 tests, 0 failed, 5 skipped (the same five as before: two need `GHCOACH_JOURNAL`, three need `GHCOACH_BENCHMARKS`), where it was 1954 before this work. The real-export song tests ran and passed, not skipped: exactly the twelve songs of the table with the kinds and numbers it gives, and Melody and Harmony as the one card that adds a slot. The overlay suites were not rerun: nothing in the overlay or the protocol changed.
- *No errors:* 140 turns, 156 selections and 60 Ask moments, advised both before and after, none unavailable.
- *p95*, before → after: turns 316 → 327 ms (+3.5%), selections 1077 → 1073 ms (−0.4%), Ask moments 144 → 145 ms (+0.7%). The medians rose, since each pair has more to weigh: turns 31 → 36 ms, selections 72 → 93 ms. The slowest selection went from 5.5 s to 6.7 s.
- *The Soothsinger's 38 selections:* every pair is tied in 3; it was 7. The three that stay tied: Strengthen, Curse and Stun are not priced (journal 1712, round 4); no monster is left on the board (13808, round 18); two songs are up that either song in her hand would only replace (36792, round 4). The pair she took ranks 4.05 on average, 4.76 before; it is first in 18, 17 before; better in 7, worse in 6, the same in 25. That is agreement, not a target: in the crowded early rounds the advice now puts shielding the party first, where she attacked.
- *The screenshot moment* (the first play session, round 1, her card choice). The top three:
  1. Defensive Ditty + Echoing Aria, −1.00 (taken 1.00): sing Defensive Ditty (Shield 1 for every ally); Echoing Aria's bottom shields BeastTyrantID, PlagueheraldID and SummonerID.
  2. Disorienting Dirge + Echoing Aria, −1.13: sing Disorienting Dirge; the same bottom.
  3. Song of Speed + Echoing Aria, −2.00 (damage 2.00, taken 4.00): sing Echoing Aria (Retaliate 2, range 2, for every ally); Song of Speed's bottom is a Muddle, not priced.

  Before, the top three were three pairs tied at −3.00, each with Defensive Ditty as "shield SoothsingerID".
- *Other classes' top turns* (110 of the 140; the other 30 are the Soothsinger's): the top turn changed in 6 and the score in 49. Run again with every `active` list emptied (the songs taken off the board), shields per attack alone change the top turn in 3 and the score in 5, by 1.7 at the most. The rest is the songs on the board, which lower the damage still to take for every play alike (decision 5). None of the six largest changes the play: Beast Tyrant, journal 13808 round 4 (damage still to take 21.3 → 10.3, with Disorienting Dirge and Defensive Ditty up); Beast Tyrant, 1712 round 3 (33.1 → 22.8); Beast Tyrant, 13808 round 12 (21.9 → 11.6); Summoner, 13808 round 5 (17.9 → 8.4); Plagueherald, 13808 round 11 (18.6 → 9.2) and round 4 (15.6 → 6.9).
- *The Soothsinger's own turns* (30): the top turn changed in 19 and the score in 21. A song is sung, or left out because it would replace a better one, and Echoing Aria's bottom is aimed at her allies instead of at her.

**What it leaves out.**
- The songs marked "not priced", Defensive Ditty's bottom (`PreventDamage`), and persistent bonuses with a use count (like "the next four attacks") stay unpriced. They can follow the same pattern.
- A song's worth is for the board as it stands. Monsters moving, and the order of play against initiative, are not weighed; the score makes the same simplification.
- Retaliate on ordinary cards (a round bonus) stays unpriced. It can use the same formula next.
- Conditions a turn applies still count for nothing, this round and next.
- The Threat tile, the Win chance and the Cards tile don't apply songs yet.
- A song card can be on the board for its bottom's round bonus instead (Defensive Ditty's and Echoing Aria's bottoms are both auras). It is taken as its song until the round ends.
- Monster pierce against a song's shield is not applied.
- A shield is taken off a class's expected damage (`ρ·E − shield·A`), not off each attack's own draw of the modifier deck, so beside attacks that are small next to the shield it values the shield a little high. The rule for one attack did the same; now it counts on every attack.
- Taking the song slot (Melody and Harmony's top) is worth nothing in Step 1, and the score does not weigh a lost card, so it can win a tie it would lose if the card counted.
- The tile prints a negative damage with a hyphen (`-4`) where the other tiles use the true minus, and leaves out a healing that is not above 0. Both happen only when a turn replaces a song that would have done more.

**Step 2, as built (2026-11-24 and 25).** It follows items 10 to 12, with the differences below.
- *Where it lives.* `Advisor/RoundAhead.cs`, carried on `TurnState.Ahead` as the songs are on `TurnState.Songs`. `RoundAhead.None` prices nothing, so the tests written before stand as they were. `TurnAdvisor.RoundReply(rules, map, before, round)` is the monsters' reply with the next round's decks. It is made only when needed, plus once with every enemy muddled when a disadvantage song is priced. The design said once per question; it is made once per character advised, since each has its own `RoundAhead`, so an Ask that advises four characters can make it four times (they share the prepared map, and the Ask times below include it). `TurnAdvisor.For`, `CardSelectionAdvisor.For` and `LiveAdvisor.Ask` take it as `nextRoundReply`. A caller that gives its own `monstersReply` without one gets no next-round pricing.
- *The formula* is the design's, with one difference for heal songs. *Before* is the forecast with the songs at the start and nobody killed, and retaliate is capped at each monster's health now. *After* weighs each monster by the chance it is still there, has the songs the turn leaves, and caps retaliate at the health the turn leaves. A heal song is measured on both sides against the health missing after the turn, so a turn's own heal takes nothing off a song already up. The design's "before is the board now" would take it off: a heal that tops up a covered ally could then score nothing and tie with skipping it. As built, such a heal is valued high by at most what the heal songs up give each ally it heals (1, 2 for Tranquil Trill, 3 with both up). **Decided 2026-11-25: keep it as built.** A turn's own card shields do not carry over. A start-of-turn heal next round counts every figure the song covers, the one acting included.
- *The slot* is worth the lesser of her worst song up and her best song in hand that this turn did not play. It counts only when the turn takes a slot, her songs at the start filled her slots, and she holds a song.
- *Kills count only when a turn is scored* (`Finish`). Screening half-plays (`Benefit`) adds a song's next-round change but not a kill's. The search keeps the most damaging halves and then scores the completed turns, so a half whose only edge is a likelier kill can be screened out before it is scored.
- *Retaliate takes some damage back.* A retaliate song deals at most what each monster has left. So damage to a monster the song would finish next round anyway comes off `nextRound`: this round counts it, and the song cannot deal it again. This makes `nextRound` negative even for a character who sings nothing. In journal 2026-11-20 (map), round 10, Echoing Aria is up. The Plagueherald's best turn now hits the oozes at (7,3) and (6,2), not (7,3) and (6,3). The ooze at (6,3) has 5 health left and the song would finish it, so hitting it is worth −0.45 next round. With the songs taken off the board it is worth +0.36 (the kill chance), and the old choice wins again. `NextRoundSongsTests` pins this. This round's overlap is not taken off: a song already up is the same for every play this round, so the score leaves it out, and damage to a monster it would finish this round still counts in full.
- *Text and wire.* The tile shows `next round` whenever it rounds to something, in red when negative; the design said only above 0. `PlayWhy` says "worth 2.4 next round" or "costs 1.2 next round" in the headline (left out below 0.25, as healing is). In the differences it says "is worth 1.5 more next round" or "less" (from 0.5, as the other figures do); the design's wording was "saves 1.5 more next round". `AdvicePlay.NextRound` comes after `DamageTaken`, and the overlay reads a missing one as 0.

Measured (the Step 1 build and Step 2, run one after the other on the same machine with the same throwaway harness):
- *Tests:* the whole solution with the export and the journals set: 2059 tests, 0 failed, 5 skipped. The count of skips is the same as after Step 1; the 30 new tests are Step 2's. The real-export song tests ran and passed. Overlay: 765 unit tests pass, the type check passes, and the Electron suite has 23 passed and 2 skipped. The linter is clean on the changed files; `npm run lint` still reports one error in `e2e/layout.spec.ts`, last changed 2026-11-22, before this work.
- *No errors:* 140 turns, 156 selections and 60 Ask moments, the same ones advised before and after.
- *p95*, before → after: turns 345 → 325 ms, selections 1247 → 1080 ms, Ask moments 250 → 144 ms. The run just before was noisy. Earlier that day the same Step 1 build measured 327, 1073 and 145 ms, and Step 2 matches those, so no p95 is worse. Medians: turns 36 → 51 ms (the extra forecast), selections 101 → 105 ms, Ask 5 → 6 ms. The slowest selection went from 5.7 s to 5.6 s.
- *Top turns* (140): the top play changed in 5 and its score in 60. By class (play changed, score changed, of all): Beast Tyrant 1, 22 of 38; Plagueherald 3, 17 of 40; Soothsinger 1, 15 of 30; Summoner 0, 6 of 32. 54 top turns have a next round above 0.05 and 3 below −0.05. Two of the 3 are the retaliate overlap: with the songs taken off the board, the same play is worth more than 0 next round. The third replaces a heal song with Disorienting Dirge.
- *The five changed top plays:*
  - Soothsinger, map round 4: she moves and attacks an elite imp, with a 57% chance to kill it, instead of Strengthen and healing herself 3.
  - Plagueherald, map round 10: the retaliate case above.
  - Plagueherald, map round 14: a default attack on an imp (23% kill) instead of an attack on two elite drakes that deals 0.5 more.
  - Beast Tyrant, map round 18: the same two halves in the other order, with 0.2 less damage and 1.7 next round.
  - Plagueherald, 13808 round 2: a near tie (0.02 apart).
- *The six largest score changes* are all Soothsinger turns that sing or take the song slot, from +4.5 to +11.2, and none changes the play. Next round every monster acts after the song is up.
- *Selections:* the mean rank of the pair you took, before → after. Beast Tyrant 8.35 → 8.22 (37), Plagueherald 9.78 → 9.62 (45), Soothsinger 4.05 → 3.95 (38), Summoner 4.56 → 4.47 (36). All 156: 6.84 → 6.72. It ranked first in 55 → 56 and in the top three in 85 → 86; it ranked better in 12, worse in 5 and the same in 139. Every pair is tied in 16, as before (the Soothsinger in 3, as before). Three or more pairs tie at the top in 45 of the 128 selections with three or more pairs, against 46 before (the Soothsinger 8 of 29, against 10). That is agreement, not a target.
- *The 60 Ask moments:* 11 answers changed, mostly the same top plays with new scores.
- *The screenshot moment* (the first play session, round 1, her card choice). Step 1 put Defensive Ditty + Echoing Aria first, singing Defensive Ditty. Now eight pairs tie first at 0.00, each singing Echoing Aria's top (Retaliate 2, range 2): 2.00 damage now and 2.00 next round, where Defensive Ditty's song is worth 1.00 a round. The pair you took is one of the eight; before, it was one of six tied at −2.00, ranked third to eighth. They tie because nothing the second card adds there is priced, so the tile shows three of the eight in no meaningful order.

**What Step 2 leaves out.**
- The next round is priced on the board as it stands: where the party and the monsters will be, and the monsters' choices once the board has changed, are not forecast.
- A kill is not weighed when half-plays are screened (above).
- This round's retaliate overlap is not taken off, nor a turn's own heal off a heal song's next round (both above).
- A kill is only worth the next round, not every round the monster would have lived; the rest waits for V(s) (decision 2).
- Conditions and summons are still unpriced, for both rounds.

### 3h. Conditions (designed 2026-11-25; Steps 0 to 3 built)
This is the design for the sessions that build it; what was built, step by step ("Step 0, as built" to "Step 3, as built", with "Commands, corrected" before the last), is at its end. The game facts come from the game's code (`decompiled/ScenarioRuleLibrary`, with the class and method named) and from the export (`tools/rules-oracle/export`). The journal figures come from the 11 journals in `captures/raw`. They were counted by two throwaway scripts that are not in the repository, so repeat a count before relying on it for anything new.

**Why.** Conditions are worth nothing to the advisor today. Of the 128 recorded selections with a choice, 23 have the pair taken in the bottom quarter. 14 of those pairs carry a condition and 4 a summon (2 carry both), and 7 carry neither. "Place" below is where the pair taken ranked, 0 for first and 1 for last. A pair carries a condition if either half of either card prints one, used or not, so this is a pointer and not a proof.

| The pair taken carries | Selections | Mean place | In the bottom quarter |
|---|---|---|---|
| all selections | 128 | 0.38 | 23 |
| no condition, no summon | 44 | 0.33 | 7 |
| Immobilize | 9 | 0.82 | 6 |
| Curse | 23 | 0.61 | 9 |
| Poison | 17 | 0.55 | 7 |
| Muddle | 14 | 0.25 | 2 |

**What the game does.**
- *How long.* Poison and Wound stay until a heal removes them. Stun, Disarm, Immobilize, Muddle, Strengthen and Invisible come off at the end of the affected figure's turn (`GameState.EndTurnCheckNextActorAndMoveToNextPhase` calls `CActor.ProcessConditionTokens`). One put on a figure during its own turn lasts through its next turn as well (`CActor.ApplyCondition`). So a condition the party puts on a monster touches exactly one of its turns: the one still to come this round, or else next round's.
- *Poison* adds 1 to an attack on the figure before the attack modifier is drawn, so a ×2 doubles it too (`CAttackSummary.TargetSummary`).
- *Wound* does 1 damage at the start of the figure's turn (`GameState`, the `StartTurn` phase).
- *A heal* removes Wound. On a poisoned figure it removes Poison and restores **no health** (`CActor.Healed`). A heal song's heals are heal abilities run at the start of a turn (`StartTurnAbility`), so the same holds for them.
- *An attack's condition* is applied after the attack's targets are resolved, to each target still standing, whatever the damage, including none (`CAbilityAttack`).
- *Curse* puts a curse card (no damage) into the draw pile of the target's attack modifier deck (`MonsterClassManager.AddCurseCard`). Enemies share one deck; bosses draw from their own, as allies and neutrals do.
- *Immunity* is per monster and level (`Immunities`, already parsed). None of the 23 monster kinds in the journals has any; bosses do.

**What the cards and journals show.**
- *Where a card writes a condition.* An attack carries it as `Condition:` (a word or a list), some as `Conditions:`. An ability can be a condition by itself (`Immobilize: True`) and add a second with `Condition:` (card 313's top is Curse and Muddle). `Targeting: All` with no `Range` means every enemy (card 313's bottom). A sub-ability can poison your own side (Rot Maggots, card 304, poisons the allies next to its target). A summon can put a condition on every attack (`OnAttackCondition`: 10 summons, the Thorn Shooter's is Poison). An element consume can add one (card 311).
- *What the party applied to enemies:* Poison 101 times (17 by the Thorn Shooter), Curse 49, Muddle 43, Immobilize 13, Stun 10, Wound 2, Disarm never. *To its own side:* Strengthen 28, Bless 20.
- *Already on the board:* at 42 of the 63 moments cards were chosen an enemy was already poisoned, and at 23 a party figure was.
- *How much a poisoned monster is hit again* (party attacks from other turns, after a turn that attacked it): 0.43 later in the same round and 0.83 in the next over all 248 such turns. Leaving out each monster's last attacking turn, as if each had killed it, gives 0.64 and 1.25. The truth for a monster that survives lies between.

**What is wrong today.** The first three are mispricings, not only gaps.
1. An attack on a poisoned enemy is not given the +1 (`PlayValues.Hit`), so its damage and kill chance are low.
2. The forecast does not add the +1 to attacks on a poisoned party figure (`ThreatForecaster`), so the damage still to take is low. The Threat and Win tiles use the same forecast, so Step 0 changes them too.
3. A heal on a poisoned ally counts the missing health as restored, and the game restores none (`PlayValues.Healed`, `SongPricing.Missing`).
4. An ability that is only a condition offers no target (`LegalPlays` lists it "as printed").
5. A condition on an attack, and a summon's `OnAttackCondition`, are ignored.
6. `Targeting: All` is not understood, and a missing `Range` is read as melee (`Targeting.Foes`). Once such an ability gets targets, card 313's "all enemies" would mean the adjacent ones.

**Decisions.**
1. *Fix before adding.* Step 0 corrects 1 to 3. It changes advice on most boards with poison, whether or not a card in hand applies anything.
2. *Order by the data.* Poison and Curse come first: the party applied them most (101 and 49 times), pairs carrying them are placed worse than average (0.55 and 0.61), and neither needs a new forecast. Then the conditions that change a monster's turn, then the rest. Pairs with Immobilize are placed worst of all (0.82), but there are only 9 of them and it was applied 13 times. The earlier suggestion was to start with Stun, Immobilize, Disarm and Muddle. The counts do not support that: Disarm was never applied, and pairs with Muddle already rank better than average.
3. *One turn, whichever comes next.* A monster whose deck has not drawn this round is yet to act, and its condition counts this round, in the damage still to take. One that has drawn counts in `nextRound`, against next round's reply. While cards are chosen, every monster is yet to act, as the score already assumes.
4. *A condition on a monster is not put on the board.* The turn keeps it apart (`TurnState.Applied`: monster key to conditions). `ExposureCache`'s key has no conditions, so a monster's condition written on its `BoardFigure` would be priced from a stale forecast, and adding it to the key would forecast every board again for each set of conditions.
5. *Re-forecast only the monster that changed.* Stun and Disarm need no forecast: that monster's damage and attacks are zero. Immobilize and Muddle change where it goes and whom it picks, so that monster alone is forecast again with the condition, on the board its other figures come from, and cached by board, monster and conditions. This is exact, not a ratio: `ThreatForecaster` solves each monster against the unchanged board, and `SituationBuilder` reads no other figure's conditions. A test holds it to that.
6. *Party conditions go on the board and into the key.* Poison on a party figure changes the forecast, and a heal removes it. `ExposureCache.KeyOf` adds the party figures' conditions.
7. *Poison's later hits are a measured constant.* 0.5 later this round, counted only while another party figure still has a turn, and 1.0 next round, from the range above. Counting only the same turn's later attacks would leave a poisoning half worth almost nothing. The constants come from one party of four with summons; name them in the code and measure again when the party changes.
8. *No new figure.* A condition's worth goes into damage, damage still to take or next round. `nextRound` then also holds Poison's hits later this round.

**How each condition is priced.** Everything put on a monster is multiplied by the chance the monster survives the turn. A condition it is immune to, or already has, is worth nothing. `E` and `A` are the expected damage and attacks, as in §3g.

| What | Worth | Goes into |
|---|---|---|
| Poison on an enemy | +1 on each later attack on it in the same turn, commanded summons' too (exact). Then 0.5 + 1.0 later hits (decision 7), never more than the health it has left. | damage; next round |
| Curse on an enemy | `(Σ E this round + Σ E next round) / max(N + 1, Σ A over both rounds)`. The sums cover the monsters that draw from the cursed one's deck. The plugin does not record that deck, so `N` is the size of the starting deck, which the forecast already assumes. For `c` curses in a turn: `c × Σ E / max(N + c, Σ A)`. The draw pile is usually smaller than the starting deck, so a curse is likely valued low. | damage still to take; next round |
| Stun or Disarm | The monster's next turn deals nothing and makes no attacks, so retaliate gets none from it. | damage still to take, or next round |
| Immobilize, Muddle, or both | The monster's next turn as forecast with the condition (decision 5). | damage still to take, or next round |
| Wound on an enemy | 1 damage at each of its turns in this round and the next, never more than its health. A monster left on 1 health that is yet to act dies first: it counts as killed for that turn. | next round; damage still to take |
| Heal on a poisoned ally | No health. Poison and Wound go: 1 less on each attack on them. This round from the forecast (decision 6), next round `A next round` for that class. | damage still to take; next round |
| Poison on your own side | The same as removing it, as a cost. | damage still to take; next round |
| Strengthen on yourself | Advantage on the turn's later attacks (exact, `ModifierDeckOdds`). Its next turn is not counted. | damage |

**Build plan.** Tests first, as everywhere. Each step ships on its own.

Step 0, conditions already on the board:
1. `PlayValues.Hit`: against a poisoned target, the attack's amount is 1 higher before the modifier odds. Tests: attack 3 on a poisoned monster does what attack 4 does on a clean one, ×2 included, and the kill chance rises with it; a commanded summon's attack gets it too.
2. `ThreatForecaster`: the same +1 against a poisoned party figure. `ExposureCache.KeyOf` includes party figures' conditions. Tests: the forecast rises by what attack+1 gives; two boards differing only in a hero's Poison get different keys.
3. Heals: a poisoned figure gets 0 health, and `HypotheticalBoard.Next` takes Poison and Wound off it. The next-round saving goes into `nextRound`. Such a heal is offered played first, like a shield. A heal song does the same this round and heals as usual next round. Tests: a heal on a poisoned ally under attack beats leaving it out; one on a poisoned ally nothing can reach adds nothing this round.

Step 1, Poison and Curse a turn applies (no new forecast):

4. One reader of a card's conditions, in `Advisor/Conditions/`: an attack's `Condition` and `Conditions`, a condition ability and its extra one, a sub-ability that conditions your own side, and a summon's `OnAttackCondition`. Real-export test: every condition source on the four classes' cards and summons is listed, each marked priced or not priced, and none is dropped.
5. `LegalPlays`: a condition ability aimed at enemies gets targets from its `Range` and `Target`; `Targeting: All` with no `Range` is every enemy. It is offered played first and left out last. Tests: card 309's bottom offers sets of up to 3 enemies in range 5; card 313's bottom hits every enemy.
6. `TurnState.Applied` (decision 4), filled by `HypotheticalBoard.Next` from the hits and condition steps. It skips immune monsters and conditions already held. `PlayValues.Hit` reads the live conditions and the applied ones.
7. Poison's later hits, Curse, and Poison on your own side, as in the table. `GreedyTurn.Benefit` counts them too, or the search screens the halves out.
8. Text: "attack HoundID at (3,2), poisoning it"; "immune" where it is; the priced types leave the "Effects not counted" list.

Step 2, Stun, Disarm, Immobilize and Muddle:

9. `ThreatForecaster.Forecast` takes an optional set of monsters to forecast; the others still stand on the board. Test on recorded boards: for each monster, forecasting it alone gives exactly its row of the full forecast.
10. The rows of decision 5, picked by the timing of decision 3, used by `Coming.WeighedBy` for this round and `RoundAhead` for the next. Tests: stunning a monster yet to act lowers the damage still to take by its share; stunning one that has acted changes only `nextRound`; an immobilized melee monster that cannot reach anyone is worth its whole share; an immobilized one the actor then steps next to still attacks.
11. `PlayWhy` names the largest saving: "stunning the Hound saves 3.1 damage".

Step 3, Wound and Strengthen on yourself:

12. As in the table. Tests: a wounded monster on 1 health that is yet to act counts as killed; the second attack of a turn that strengthened first is priced with advantage.

**Measured before each step ships**, as in §3g, with a run made just before the step on the same machine:
- Every test is green, and the real-export condition test passes.
- No errors on the 140 recorded turns, the 156 selections and the 60 Ask moments.
- The p95 of turns, selections and Ask moments stays within 10%, and the slowest selection is reported. Step 2 adds forecasts, and the crowded boards are already the slow ones.
- Count the top turns that change and print the six largest.
- Selection agreement per class before and after, and the mean place of the pairs carrying that step's conditions. Count tied pairs at their shared middle place: the order of tied pairs is arbitrary, and a change can reorder them. Counted this way, after Step 0: Poison 0.57, Curse 0.62, Immobilize 0.81, Muddle 0.33, all pairs 0.43. (The table above and "today: Poison 0.55, Curse 0.61, Immobilize 0.82, Muddle 0.25" are places in the list, which depend on that order.) That is agreement, not a target.
- Time card choices and Ask moments on their own, as the app runs them, and take each one's median over several runs (see "Step 0, as built").
- Ship only if the printed cases read as right.

**What it leaves out.**
- Strengthen and Bless on allies (28 and 20 applications): their worth depends on what the allies will attack, the same reason the attack-bonus songs are unpriced.
- Invisible: the party never applied it in the journals. The forecast also still lets monsters target an invisible party figure.
- Conditions on your own side other than Poison, and conditions from items, attack modifier cards and element consumes (elements are not a choice yet).
- The songs that depend on conditions: Wistful Wounding needs the allies' attacks. Nightmare Serenade's curse could use the Curse price later.
- A monster's attacks that put conditions on the party.
- Poison's later hits ignore which characters can still reach the monster.
- The monsters' real draw pile, with the curses and blesses already in it and the limit of 10 curses. Knowing it needs the plugin to record the monster deck.

**Step 0, as built (2026-11-25).** It follows items 1 to 3, with these differences:
- *Where it lives.* `BoardFigure` (`Journal/LiveBoard.cs`) reads Poison, gives an attack's value against the figure, and makes the cured figure. `PlayValues.Hit` and `ThreatForecaster` add the 1. A heal records whom it cures (`PlayValue.Cleansed`) and counts no health on a poisoned figure; `HypotheticalBoard.Next` takes Poison and Wound off before the heals. `ExposureCache.KeyOf` includes the party figures' conditions. The Threat and Win tiles use the same forecast, so they change too. The journal can list a condition several times on one figure (Poison twice, Wound six times); a cure takes off every copy.
- *Next round* is priced against the board the question was asked about. Its forecast is made with everyone as poisoned as then, and the 1 comes off whoever is no longer poisoned on the board the turn leaves (`HypotheticalBoard.PoisonTakenOff`). The forecast counts attacks by class, so curing one of two summons of a class takes it off half that class's attacks.
- *Heal songs:* a song's cure also takes the 1 off this round's expected damage, besides giving no health. With two heal songs on a poisoned figure, the larger heal is the one spent on the cure; the order they heal in is not known.
- *Wound* comes off the board, but its removal is worth nothing yet. The table's "Heal on a poisoned ally" row prices only the Poison. Taking Wound off an ally belongs with Step 3.
- *Known simplification:* next round, a heal song counts health for a covered figure even if it is still poisoned (it had no turn this round for a song to cure it), where the game would only cure it.
- *Text:* a heal step names what it takes off, after the figure it takes it off: "heal SummonerID at (4,5) and BeastTyrantBearID at (4,2) (cures Poison)".

Measured against a build made just before the step, on the same machine, with a throwaway harness:
- *Tests:* the whole solution with the export and the journals set: 2080 tests, 0 failed, 5 skipped.
- *No errors:* 140 turns, 156 selections and 60 Ask moments, in both builds.
- *Times.* The first harness runs searched each moment again with no time limit after timing it. They showed the p95 of selections 19 to 40% slower and of Ask moments 13 to 36% slower. The app never does that second search. Timed on their own, as the app runs them, with each moment's median over 6 runs (Ask moments over 4): selections in total 45.0 → 45.0 s, median 100 → 97 ms, p95 1.18 → 1.23 s (+4%); on the 68 with a poisoned party figure, p95 1.57 → 1.58 s; Ask p95 154 → 169 ms (+9.7%; that p95 is one moment's time); the slowest selection (13808 round 2, Plagueherald) 5.30 → 5.41 s. Turns, measured by the first harness, were within 4% both times (328 → 339 and 362 → 357 ms). The harness's second search is the likely cause of the first figures; that was not tested.
- *Top turns* (140, searched with no time limit, which gives the same answer on every run but for the order of exact ties): the top play changed in 33 and its score in 81. By class (play changed, score changed, of all): Beast Tyrant 10, 22 of 38; Plagueherald 10, 22 of 40; Soothsinger 5, 14 of 30; Summoner 8, 23 of 32.
- *The six largest score changes among changed top plays* all read right. Each one is Poison priced for the first time:
  - 29868 round 2, Beast Tyrant (+7.49): the summons and the card all attack a poisoned elite Bandit Guard on 7 health, which is now likelier to die, so less damage is still to come.
  - 13808 round 14, Plagueherald (+7.39): all six targets are poisoned, and staying to attack now beats retreating.
  - Map round 15, Plagueherald (+5.68): five of the targets are poisoned, and the bottom attack now goes first.
  - Map round 9, Plagueherald (+3.93): the same play; the poisoned Bear gains no health and is cured.
  - Map round 11, Plagueherald (+3.49): the heal goes to a poisoned Nail Sphere instead of the poisoned Bear. Neither would gain health, and the forecast makes the Sphere's cure worth more.
  - 13808 round 4, Summoner (+3.00): an attack moves from a Wind Demon on 3 health to a poisoned Sun Demon.
- *Selections:* the top pair changed in 25 of 156. The pair you took, with tied pairs counted at their shared middle place (155 selections have it among their pairs), before → after, with the count of selections for each class: Beast Tyrant 8.41 → 8.19 (37), Plagueherald 10.10 → 10.15 (44), Soothsinger 4.04 → 3.57 (38), Summoner 5.06 → 4.71 (36), all 7.04 → 6.80. First or tied first 75 → 75; in the top three 95 → 92 (Plagueherald 20 → 17). Better in 18, worse in 20, the same in 117. By condition (128 selections with a choice): all 0.43 → 0.43, Poison 0.57 → 0.57, Curse 0.62 → 0.62, Immobilize 0.84 → 0.81, Muddle 0.36 → 0.33. That is agreement, not a target; Step 0 prices no condition that a card applies. These figures are not comparable with §3g's, which are places in the list.
- *The Plagueherald's two largest drops* read right:
  - 13808 round 8: the Plagueherald is poisoned. The old build counted 2 health for healing it, which the game does not give. The new build counts the cure instead, worth about 1.9 over the two rounds, so the pairs that cure it rank above the one taken. The top one beats a shield by 0.16.
  - Map round 15: against poisoned targets, a six-target attack passes the four-target one by 0.03.
- *Ask moments:* 12 of the 60 answers changed.

**Found while checking, not part of this step:** the forecast ignores Sleep. In the game a sleeping monster does not attack until an enemy targets it, which wakes it (`CAbilityAttack`, `CAbility`). The forecast has it act like any other monster, so on boards with sleeping monsters the damage still to take and next round come out too high. Journal 13808 has such boards (rounds 4 and 8).

**Step 1, as built (2026-11-25).** First, a fault found while reading the cards was fixed and measured on its own. `LegalPlays` read `MultiPassAttack: False`, which cards write on ordinary attacks, as "attacks along a line", so those attacks were left as printed. The game reads it as true or false, and now so does the advisor. On its own: the top play changed in 10 of 140 turns (score 8), the top pair in 5 of 156, and 2 of 60 Ask answers; the pair you took moved from place 6.59 to 6.69 in the list (first 57 → 57, top three 84 → 81, better 2, worse 10). The two largest drops read right. Step 1 is measured against the build with this fix.

Step 1 follows items 4 to 8, with these differences:
- *Where it lives:* `Advisor/Conditions/` holds the reader (`CardConditions`), the rules facts (`ConditionRules`: immunity by level, bosses, the monster deck's size), the pricing (`ConditionPricing`) and the step text (`ConditionText`). What a turn puts on monsters is in `TurnState.Applied`; what it puts on the party goes on the board, so it reaches the forecast and `ExposureCache`'s key.
- *Priced:* Poison and Curse on an attack (a summon's `OnAttackCondition` too), from a condition ability aimed only at enemies, and the Poison an attack puts on your own side: beside its target (Rot Maggots, 304) or on everyone in its area (card 289). Mass Extinction's top (317) also curses and wounds allies, so it is left as printed. A rider that is not priced yet, such as Stun, is named in the step and listed under "Effects not counted".
- *Placements:* an area that poisons everyone in it offers placements that catch the same enemies but different allies apart.
- *Poison's later hits* count only when next round is priced, all in `nextRound`. "Another party figure still has a turn" is read as a heal song reads it, leaving out the acting character's summons, which act before it.
- *Curse:* this round's share comes off the damage still to take (never below 0) even when next round is not priced. It counts for the chance its target survives the turn, while `E` also weighs each monster by its own chance, so a curse on a monster the turn may kill counts a little low. The game's limit of 10 curses is still left out; one measured turn reaches exactly 10 (Soothsinger 355 top, then 364 bottom).
- *A half being chosen* counts only what that half puts on figures, so killing a monster the first half poisoned is not marked down.
- *Text:* "attack HoundID at (3,2), poisoning it" or "them"; "(immune to Poison)" after an immune target; Poison on a poisoned figure is not mentioned; a condition ability reads "curse and muddle …"; the poisoned allies follow as "(poisons … at (2,0))".
- *Speed.* The first timing failed the gate: Ask p95 192–206 → 443 ms, card choices p95 +21%, the slowest choice 6.4 → 9.1 s. Profiling showed two calculations being repeated, and both are now kept. Neither changes advice: every top play, score and Ask answer stayed the same, and only exact ties changed order. (1) Each attack's damage distribution is worked out once per question (`AttackOdds`, held by `TurnState`). One card choice had worked out the same 4 distributions 23,101 times, 71 s of CPU time across threads. (2) Next round's forecast after a state is worked out once (`RoundAhead.NextAfter`), where each curse play rebuilt it.

Measured against the build with only the `MultiPassAttack` fix, on the same machine, with the throwaway harness:
- *Tests:* the whole solution with the export and the journals set: 2157 tests, 0 failed, 5 skipped. The real-export test lists every condition source on the four classes' cards and summons, 22 of the card rows priced, and none is dropped. The changed advisor files are 97.7% or more covered.
- *No errors:* 140 turns, 156 selections and 60 Ask moments.
- *Times* (as the app runs them, 6 runs each, alternating builds, each moment's median): card choices p95 1188 → 1026 ms (−14%), slowest 5766 → 2452 ms, total 46.3 → 37.4 s, median 103 → 101 ms. Leaving out the first card choice of each run (4 of 156: its time depends mostly on which character happens to go first, which differs between runs): p95 961 → 796 ms, slowest 5793 → 2017 ms. Ask p95 184 → 187 ms (+2%), slowest 591 → 497 ms. Turns, from one full run: p95 412 → 343 ms.
- *Top turns:* the top play changed in 24 of 140 and its score in 17. By class (play changed, score changed, of all): Beast Tyrant 1, 0 of 38; Plagueherald 14, 12 of 40; Soothsinger 8, 4 of 30; Summoner 1, 1 of 32.
- *The six largest changes* read right:
  - 1712 round 1, Soothsinger (+9.67): Disorienting Dirge's bottom now curses the six enemies in range, instead of its top singing the disadvantage song.
  - 29868 round 1 (+9.19), map round 14 (+8.02) and 1712 round 1 (+7.68), Plagueherald: the poison ability now goes first, on enemies the attack then hits for 1 more, cursing them.
  - Map round 2, Plagueherald (+8.09): its attack already poisons what it hits, so the poison ability goes to three other enemies.
  - Map round 5, Plagueherald (+7.50): the same area attack now counts the Poison on its five targets.
- *Selections:* the top pair changed in 20 of 156. The place of the pair you took, with tied pairs at their shared middle place (155), before → after: Beast Tyrant 8.57 → 8.57, Plagueherald 10.15 → 7.49, Soothsinger 3.57 → 3.43, Summoner 4.79 → 4.81, all 6.91 → 6.13. First or tied first 71 → 71, top three 91 → 94, better in 16, worse in 9, the same in 130. By condition (128 selections with a choice; 0 is first, 1 last): all 0.43 → 0.40 (in the bottom quarter 22 → 18), Poison 0.57 → 0.34, Curse 0.62 → 0.45, Immobilize 0.81 → 0.45, Muddle 0.33 → 0.37. That is agreement, not a target. The two largest drops read right: the pair taken kept its score, and pairs that now apply Poison or Curse rose above it.
- *Ask moments:* 5 of the 60 answers changed.
- *Until Step 2:* Stun still counts for nothing, so where nothing else gains, a curse now wins. Map round 7: the Soothsinger's top turn was "Stun as printed" and now moves and curses two oozes (+0.73). In the game the stun is probably better; Step 2 prices it.

**Step 2, as built (2026-11-25).** Two faults found along the way were fixed and measured on their own before Step 2 was measured.
- *Next round kept this round's conditions.* A monster yet to act loses a Stun, Disarm, Immobilize, Muddle, Strengthen or Invisible at the end of this round's turn, but next round's forecast still had them on it. It now asks about the board as next round will find it (`MonsterTiming.NextRound`). Against the Step 1 build: the top play changed in 3 of 140 turns (score 17, top three 24), what a selection shows in 17 of 156 (no top pair; the pair you took kept its mean place), and no Ask answers. Checked: on 13808 round 8 an elite Ancient Artillery that was stunned and yet to act had also been forecast stunned next round.
- *Enhancement hexes counted as part of areas* (a fault since P3-M4). In an area pattern, `E` marks a hex that only an enhancement adds. The game creates it switched off (`CardProcessingShared.CreateArea`) and switches it on in `CAbility.ApplyEnhancement`. The journals don't record enhancements, so it is now left out. 32 ability cards have one, no monster card does, and the party's cards 302, 315, 354, 355, 369, 370, 485 and 493 were affected: extra targets, and sometimes extra reach. The check against your real attacks (260 agree, 0 disagree) could not see this, because it only shows that no real attack is missing, and none needed an `E` hex. It was found while checking printed cases: the Soothsinger's 369, whose area has 3 hexes without them, stunned 4 imps. On its own: the top play changed in 4 of 140 turns (all Plagueherald), the top pair in 2 of 156, 1 Ask answer; the pair you took moved from 6.13 to 6.01 (tied pairs at their middle place; top three 94 → 96, better in 10, worse in 1). On 29868 round 2 the Plagueherald's score rose by 1.67. The old search's top attack reached an archer 5 rows away through an `E` hex, and since the search scores only the leads with the most to gain at once, the legal attack on the guard had never been scored.

Step 2 follows items 9 to 11, with these differences:
- *Where it lives:* `Advisor/Conditions/` holds who has acted and what next round keeps (`MonsterTiming`), the rows a condition changes (`Disables`) and what each saves (`ConditionSaving`). `ThreatForecaster.Forecast` takes `only`. A reply carries `MonsterReply.Alone`, which forecasts one monster with conditions added and keeps the answer, and `Expected` keeps what each set of conditions leaves on a board. `TurnState.Acted` says which monsters have had their turn.
- *A lost retaliate:* when a stunned or disarmed monster would have attacked into a retaliate song, the damage the song would have dealt is taken off. The turn's damage can come out below what its play does, even below 0, as with a replaced song.
- *Savings:* each monster's saving is the difference between the turn with and without its conditions, the others left on. A saving of 0.05 or more is kept, and only the explanation uses it ("Stunning the Hound saves 3.1 damage." with " next round" for a monster that has acted).
- *No double conditions:* no figure takes a condition other than a curse twice, and the step text leaves out one it already has.
- *Approximations:* a disadvantage song's ratio also applies to a re-forecast muddled monster; a half is screened with the forecast of the board before the play; Stun, Disarm, Immobilize and Muddle on your own side are still listed under "Effects not counted".
- *Speed:* the first timing failed the gate. Card choices, leaving out the first of each run, went from p95 793 to 889 ms (+12%), and the slowest from 2229 to 2619 ms. Profiling showed 55 to 163 one-monster forecasts per card choice (0.3 to 0.65 s of CPU across threads). It also showed that full forecasts were repeated for boards that differ only in health (13808 round 2: 119 full forecasts, 15 of them distinct without health; map round 14: 95 and 4). The forecast reads health only for each hero's chance of dying, which the advisor drops. So `TurnAdvisor.MonstersReply` now keeps one forecast per board without health, with its one-monster forecasts. Tests hold the forecast to that, on your journals' boards too. The cache changes no advice: with and without it, no top play, score or Ask answer differed, only the order of exact ties, a "−0.000" and one next-round figure on a rounding edge.

Measured on your journals against the build just before the step (both fixes in, no cache), on the same machine, with the throwaway harness:
- *Tests:* the whole solution with the export and the journals set: 2193 tests, 0 failed, 5 skipped. On the real boards, each monster forecast alone matches its row of the full forecast (79 rows on 23 boards), and a condition changes no other row (164 conditioned boards). The files Step 2 changed are 95% or more covered (`LiveAdvisor.cs` 95.1%, the rest 97% or more).
- *No errors:* 140 turns, 156 selections and 60 Ask moments.
- *Times* (as the app runs them, 6 runs each, alternating builds, each moment's median): card choices p95 1136 → 647 ms (−43%), slowest 2558 → 1831 ms, total 38.4 → 26.0 s, median 106 → 86 ms; without the first card choice of each run, p95 807 → 525 ms and slowest 2012 → 1038 ms. Ask p95 211 → 134 ms, slowest 497 → 335 ms. Turns p95 295 → 205 ms, slowest 582 → 462 ms. Every single run's p95 after was below every run's before.
- *What Step 2 costs on its own*, against a build that has the cache but doesn't price these four conditions: card choices total +7%, p95 602 → 647 ms (+7%); without the first card choice of each run, p95 416 → 525 ms (+26%) and slowest 805 → 1038 ms; Ask p95 118 → 134 ms (+14%); turns +1%. By this stricter measure two figures are past 10%. The extra time is the one-monster forecasts (on 13808 round 14, 130 for the Plagueherald, about 0.27 s of CPU across threads, mostly its area Muddle) and more distinct second halves to price. The savings figures cost 6 to 87 ms of CPU per card choice. Two speed-ups are possible and not built: work out savings only for the turn that is explained, and reuse a melee monster's movement for Muddle (the solver reads Muddle only for ranged monsters).
- *Top turns:* the top play changed in 10 of 140 and its score in 11. By class (play changed, score changed, of all): Beast Tyrant 0, 1 of 38; Plagueherald 3, 5 of 40; Soothsinger 7, 5 of 30; Summoner 0, 0 of 32.
- *The six largest changes* read right (each monster's timing and each saving checked):
  - 13808 round 5, Soothsinger (+3.33): she moves to (9,9) and stuns a Wind Demon and a Spitting Drake that have both acted (next round: 1.03 and 2.30 saved).
  - Map round 1, Plagueherald (+2.53): its area attack now muddles 6 monsters, about 0.6 each this round.
  - 13808 round 8, Soothsinger (+2.35): she moves to (7,6) and stuns an elite Ancient Artillery yet to act (3.62 saved).
  - Map round 5, Soothsinger (+2.30): she stuns an elite imp that has acted (2.55 next round) and two oozes yet to act (1.83 and 1.41).
  - Map round 14, Plagueherald (+1.21): it immobilizes two Rending Drakes that have acted (6.22 and 3.25 next round) and gives up 2.6 damage.
  - 13808 round 3, Soothsinger (+0.76): she muddles a Wind Demon.
- *Selections:* the top pair changed in 10 of 156, and what is shown or the place of the pair you took in 43. The place of the pair you took, with tied pairs at their shared middle place (155), before → after: Beast Tyrant 8.49 → 8.45, Plagueherald 7.16 → 7.44, Soothsinger 3.41 → 3.66, Summoner 4.81 → 4.81, all 6.01 → 6.14. First or tied first 72 → 72, top three 96 → 93, better in 4, worse in 19, the same in 132. By what the two cards carry (0 is first, 1 last): all selections 0.39 → 0.40 (in the bottom quarter 18 → 20), any condition 0.39 → 0.41, Disarm 0.52 → 0.40, Stun 0.47 → 0.47, Muddle 0.36 → 0.36, Immobilize 0.40 → 0.44, Poison 0.31 → 0.35, Curse 0.42 → 0.46, Wound 0.57 → 0.63, Strengthen 0.53 → 0.58. That is agreement, not a target: pairs that now stun, disarm or muddle rose above pairs you took for effects still unpriced. The largest drops read right: on 1712 round 1 an attack that disarms the artillery now ranks above the Beast Tyrant's pair, whose worth is mostly a summon that is still unpriced; on 29868 round 2 pairs that muddle three monsters rose above the Plagueherald's.
- *Ask moments:* 5 of the 60 answers changed.
- *Limitation:* with enhancements not recorded, an enhanced card is priced without its enhancement.

**Commands, corrected (2026-11-25).** A fault found while reading the cards for Step 3, fixed and measured on its own before that step.
- *The fault:* every summon the character owned was commanded, at any distance. A mind control, which commands an enemy, commanded your own summons. A command on allies that skipped other characters was not listed as "not priced".
- *What the game does:* it picks a command's targets by filter, range and target count (`CAbilityFilter`; `CAbilityControlActor` is a targeting ability). `Companion` allows only the player's companion summon. The Beast Tyrant's commands are on the companion, but for 496's second command and 501, which are on allied summons. The Summoner's 238, 239, 250, 251, 254, 258 and 260 command allied summons within range 1 to 3. The Summoner's 237 and the Soothsinger's mind controls command enemies, and the Soothsinger's 352, 356, 365, 371, 373 and 375 command allies.
- *Now* (`CommandRules.PickedBy`, `GreedyTurn.Commanded`): only your summons that the filter and range pick are commanded. With no range, distance doesn't matter. A command that takes fewer than are in reach picks the most useful, one at a time. A command that could pick an enemy or another character is listed as not priced. When a command takes none of your summons, the step reads "play the command as printed" if it could pick someone else, and "command no one: nothing it can command is in reach" if not.
- *Left out:* only your own summons are priced; the choice among them is greedy; reach is judged from where the character is after its own abilities earlier in the half.

Measured against the Step 2 build:
- *Top turns:* the top play changed in 15 of 140 (Beast Tyrant 5, Soothsinger 4, Summoner 6). Without the new step wording it was 10, so the other 5 differ only in wording. The score changed in 3, all Summoner: 13808 round 4 (−6.61), 13808 round 7 (−5.69) and 1712 round 3 (−1.96). The old build counted summons the command could not reach (checked on the board; 250, with range 2, still reaches the Iron Beast).
- *Selections:* the place of the pair you took, with tied pairs at their shared middle place, went from 6.14 to 6.10 (Summoner 4.81 → 4.63, better in 4 and worse in none; the others unchanged). First or tied first 72 → 74, top three 93 → 94.
- *Ask moments:* 6 of the 60 answers changed, 3 of them only in wording.

**Step 3, as built (2026-11-25).** It follows item 12, with these differences:
- *Where it lives:* `Advisor/Conditions/Wounds.cs` counts a Wound's ticks and says which monsters die of one. `ConditionPricing` prices the ticks with Poison's later hits, together never more than the health the monster has left. A monster yet to act has two ticks to come, one that has acted has one. `LegalPlays` always plays a Strengthen on yourself, and `PlayValues` gives the turn's later attacks advantage.
- *Dying before acting:* a wounded monster on 1 health that is yet to act dies first, so its attacks leave the damage still to take. When it is the turn that leaves it that way, it counts among the turn's kills. A monster that the ticks would kill before its turn next round drops out of next round. Both hold for Wounds already on the board too. Health is judged on the board asked about, with the likelier outcome of each attack. A monster the turn has more likely than not killed is not on that board, so it keeps its chance of being there.
- *Wounds on the party:* 1 damage at the start of each wounded figure's turn still to come (the acting figure's has started already), and 1 next round unless a heal song will have cured it. All of it is counted in next round, this round's ticks included, so a cure shows there.
- *What applies them:* of the party's cards, 258's top and 355's bottom wound, and so do the Vicious Jackal's and the Lava Golem's attacks. The only Strengthen on yourself is card 490's, on the Bear.
- *Speed:* the first timing failed the gate: Ask p95 135 → 150 ms (+11%), with every run after the step above every run before it. The first guess, the cost of the odds with advantage, was wrong: they take under 1 ms. The cause was the forecast cache's key, which held the Bear's Strengthen, so two Ask moments made more forecasts (19 → 24 and 38 → 44). The forecast reads only Poison on the party, so the key now holds only Poison for players and summons. Tests hold the forecast to that, on your journals' boards too. It changes no advice: with and without it, no top play, score or Ask answer differed, only the order of exact ties.

Measured against the build with the command fix, on the same machine, with the throwaway harness:
- *Tests:* the whole solution with the export and the journals set: 2229 tests, 0 failed, 5 skipped. The changed advisor files are 97% or more covered.
- *No errors:* 140 turns, 156 selections and 60 Ask moments.
- *Times* (as the app runs them, 6 runs each, alternating builds, each moment's median): card choices p95 672 → 667 ms (−1%), slowest 1896 → 1920 ms, total 26.4 → 27.2 s (+3%), median 89 → 90 ms. Ask p95 138 → 142 ms (+3%), slowest 335 → 332 ms. Turns p95 201 → 199 ms, slowest 453 → 463 ms.
- *What the step costs on its own,* against a third build in the same runs (the one before the step, with the new cache key): card choices p95 730 → 667 ms, total +1%; Ask p95 139 → 142 ms (+2%); turns p95 206 → 199 ms. Without the four card choices of 1712 round 1, each run's first, p95 went from 479 to 491 ms against the build before the step, and from 444 to 491 ms (+11%) against the third build. That 11% is within the noise: the two builds before the step differ only in the cache key, yet differ by 7% on this p95 and by 51% on the slowest choice.
- *Top turns:* the top play changed in 6 of 140 and its score in 4, all Beast Tyrant (of 38).
- *The six changes* read right:
  - 1712 round 1 (+1.02): the Bear strengthens first, so 492's attack has advantage (damage 10.74 → 11.46).
  - Map round 14 (+0.68): 490 now goes first (damage 10.08 → 10.17, damage still to take 6.32 → 6.02).
  - 29868 round 1 (+0.66): damage 9.76 → 10.43.
  - 13808 round 7 (+0.57): damage 10.27 → 10.47, damage still to take 11.77 → 11.59.
  - Map rounds 7 and 18: the same score; only the text changed.
- *Selections:* the top pair changed in 2 of 156, both Soothsinger pairs that now use 355's Wound (map rounds 4 and 7; on round 7 it is the pair you took). A third changed only by the order of a tie. On map round 14 the Beast Tyrant's top pair, 490 and 492, is the same and worth 1.93 more. What is shown, or the place of the pair you took, changed in 15, some only by the order of ties.
- *Places* of the pair you took, with tied pairs at their shared middle place (155), before → after: Beast Tyrant 8.45 → 8.39, Plagueherald 7.44 → 7.44, Soothsinger 3.66 → 3.70, Summoner 4.63 → 4.63, all 6.10 → 6.10. First or tied first 74 → 75, top three 94 → 94, better in 3, worse in 3, the same in 149. By what the two cards carry (0 is first, 1 last): all selections 0.40 → 0.40, any condition 0.41 → 0.42, Wound 0.63 → 0.61, Strengthen 0.58 → 0.60, Stun 0.47 → 0.50, Curse 0.46 → 0.45; Poison, Immobilize, Disarm and Muddle unchanged. That is agreement, not a target.
- *The three largest drops,* all Soothsinger, read right. In each, only pairs using 355's Wound moved above the pair you took, which kept its score. Map round 4: the Wound is on an elite imp on 4 health, which after the attack is likely to die of it before its next turn. 1712 round 2: it adds two ticks (2.00) on a Hound the attack can't kill. 1712 round 4: it adds one tick in the 7.7% where the Hound survives, which breaks a tie.
- *Ask moments:* 3 of the 60 answers changed. One changed in score and reads right (4.25 → 6.20); the other two changed only in text.

What Step 3 leaves out:
- A play that only wounds is screened, when a half is chosen, by the Wound's ticks and not by the monster dying early. The turn is then scored with the death.
- Wounds on the party are not in the damage still to take. Whether a heal song's heal or the Wound comes first at the start of a turn is not weighed.
- The Threat and Win tiles don't apply the dying rule.
- A Strengthen's effect on the figure's next turn is not counted.
- The explanation of a play says nothing about Wounds.

### 3i. After the first play of the 19:26 installer (designed 2026-11-25; Step 1 built 2026-11-26, Step 2 on 2026-11-27)
This is the design for the sessions that build it. Steps 1 to 4 are built in that order, and each ships on its own; "Later" is an outline, not a design. **Since 2026-11-26, §3j adds parts between them, and its order replaces this one.** The game facts come from the game's code (`decompiled/ScenarioRuleLibrary`, with the file and line), from the export (`tools/rules-oracle/export`) and, for the shapes of the cards, from a throwaway survey of every ability card. The play facts come from the journal of 2026-11-25 19:50 (`journal-20261125-195030-23744.ndjson`), which was still on the gaming PC when this was written. Before Step 1, copy it into `captures/raw` once its scenario has ended (a read from the share, done by hand). Below it is "the 2026-11-25 journal".

**Why.** On 2026-11-25 you played the installer dropped at 19:26 for the first time. The room held 2 Hounds and 4 Hound Elites at level 6, the objective was to reach a position with all four characters, and a road event left every character Wounded at the start. The party was the Soothsinger (level 8), the Beast Tyrant (9) with the Bear, the Plagueherald (9) and the Summoner (7). Your play beat the advice in all three rounds:
- *Round 1.* You took late initiatives: Plagueherald 27, Beast Tyrant 29, Summoner 81. The Hound deck holds 6, 7, 19, 19, 26, 26, 72 and 83, so each of you acted after the Hounds 6 or 7 times in 8. The Hounds came to you, and Vile Pestilence poisoned all six. Tranquil Trill's song cured every ally's Wound before it ticked, and the Bear's Poison. Echoing Aria's aura put Shield 2 on the Bear, which prevented 6 (the advisor had forecast 6.5).
  - The advisor ranked your pairs low: the Plagueherald's 43rd of 55 (8.3 below the best), the Beast Tyrant's 24th of 45, the Summoner's 25th of 36.
  - The Soothsinger's pair tied first, but the advisor planned it around Echoing Aria's song. The turn you played with it (Tranquil Trill's song and Echoing Aria's aura) scored −3.1, against +0.4 for the advisor's.
  - Once the Hounds had moved, the turn advice for the Plagueherald and the Beast Tyrant was exactly what you played.
- *Round 2.* Your pairs ranked: Beast Tyrant 3rd of 21, Plagueherald 7th of 36, Summoner tied first, Soothsinger 15th of 21 (Bless and Song of Speed are not priced). The advisor wanted the Summoner's heal on the Soothsinger's Wound; you put both heals on the Bear, which was on 7 of 26. The Bear took 9 from the Hound Elites' Retaliate in each of rounds 1 and 2.
- *Round 3.* Every monster was dead, and the goal hexes were not revealed yet. Every play scored 0, so the order of the ties made the advice: Defensive Ditty replacing Song of Speed, a lost card to stay put (the Plagueherald's Winged Congregation), and the Summoner's lost-card summons. You wanted to move, to keep Song of Speed, and to play Melody and Harmony (the second song slot) while nothing threatened.

**What is wrong.** All six were found in the review of that play, except a monster's Shield (in 3), which was found while writing this design.
1. *A heal, shield or retaliate on allies with no `Range` is read as one on yourself.* `Targeting.Friends` picks yourself whenever there is no range. 24 abilities on 23 cards are affected: 075, 076, 087, 123, 186, 193, 194, 204, 253, 305, 352, 410, 413, 432, 435, 437, 442, 470, 484, 490, 491 (twice), 503, and 483's aura. Among them are Energizing Strike's bottom (490: Heal 1 on every ally) and Maul's bottom (484: Shield 1 on an adjacent ally).
2. *Three filter shapes are read as no filter:* a filter written as a map, an `AuraFilter` written as a map, and a `FilterContainer`. `CardEffects.Words` keeps only a word or a list. In the export, 159 filters on 130 ability cards are maps, and 4 cards use a container (233, 235, 245, 381). Patch Fur's top (483: an aura of Shield 1 on every summon on your side) became "shield Beast Tyrant at (3,7)".
3. *A monster's printed Shield and Retaliate are ignored.* The Retaliate is never charged to the figure that attacks it, and the Shield is never taken off the attack. `PlayValues` counts a target's shield as none ("not in the live line"). Both numbers are on the monster's stat card for its level (`MonsterStats.Shield`, `Retaliate`, `RetaliateRange`).
4. *A lost card costs nothing in the score, and ties go to the lower initiative* (`CardSelection.RankWithin`; in a turn, to whichever play was weighed first). In an empty room every play ties at 0, so a lost card or a replaced song can come first. The tile shows the stamina a play costs, but the score leaves it out.
5. *The tile and the sentence round differently.* `AdviceBuilder` sends each figure rounded to 2 decimals, and the tile rounds it again to 1 (`format.ts`, `oneDecimal`), while `PlayWhy` rounds the raw figure once. A raw 1.7468 reads "1.7" in the sentence and "1.8" on the tile (from 1.75).
6. *Round 1's card choice is advised without the companion summon.* The game summons it only after the cards are chosen (below), so the Beast Tyrant's commands find no Bear, and nothing can shield or heal it. The starting hexes can also still change.

**What is missing.**
7. Card choice assumes the character acts before every monster (§3e). Your round 1 turned on the opposite.
8. A Wound or Poison is priced for this round and the next only (§3g decision 2, §3h Step 3), though it lasts until a heal or a long rest cures it.
9. In an empty room nothing is worth anything. Getting closer to the goal or the next door, Song of Speed and a song slot count for nothing, and a long rest is never offered.
10. A plan for the party rather than one character at a time, items and elements, health valued by the danger the figure is in, and summons and Bless. See "Later".

**What the game does.**
- *Default range and filter.* A player's ability with no `Range` has range 1, a monster's 0 (`ScenarioRuleLibrary.YML/AbilityData.cs:780`). Targeting is `Range` unless the card says otherwise (line 785). A `Heal`, `Shield` or `Retaliate` with no filter is `Self` (lines 1749-1751, 1960-1962, 2443-2446).
- *Filters* (`CAbilityFilter.cs:17-47`). `TargetType` is a set of `Self`, `Enemy`, `Ally` and `Companion`. `ActorType` is a set of `Player`, `Enemy`, `Summon`, `Ally` and `Neutral`. A `FilterContainer` holds several filters, joined by OR unless it says `AndLogic: True` (`CardProcessingShared.GetAbilityFilterContainer`, `CAbilityFilterContainer.IsValidTarget`).
- *`Targeting: All`* reaches every player, hero summon and monster on the map that the filter passes, at any distance (`SharedAbilityTargeting.cs:248-310`). `Room` and `AllConnectedRooms` limit that to the room.
  - The target count still applies. Elemental Aid's bottom (075, `Targeting: All` and no `Target`) is "any one ally", and its element bonus sets `Target: -1`, which is every one.
  - `LegalPlays` already reads `-1` as every figure in reach.
- *Auras* (`CActiveBonus.cs:1223-1294`). With `AuraTargeting: Range` (the default), the bonus goes to the figures within the ability's range that pass its `AuraFilter`. With `All`, `Room` or `AllConnectedRooms`, it goes to every player and hero summon on the map (or in the room) that passes it.
- *Retaliate.* After an attack on a figure, the attacker takes that figure's Retaliate if the figure is still on the map and the attacker is within its retaliate range (`CAbilityAttack.cs:1606-1630`; `CActor.ApplyRetaliateToAttack`, `CActor.cs:1578-1617`).
  - The amount is the stat card's Retaliate within its `RetaliateRange`, plus active bonuses and songs (`CActor.CalculateRetaliate`, `CActor.cs:1471-1509`). The distance is the path length with blocked hexes ignored.
  - The damage is dealt with a shield of 0 (`GameState.ActorBeenDamaged` with `EAbilityType.Retaliate`), so **a Shield does not reduce it**. A player can still lose cards to avoid it.
  - A target the attack kills does not retaliate; the journal agrees.
- *Order of play* (`GameState.ActorInitiativeComparer`, `GameState.cs:59-160`).
  - Lower initiative goes first. On a tie a player goes before a monster (lines 116-119), and two players are ordered by their second card (`SubInitiative`). A hero summon goes right before its owner, at its owner's initiative (`CHeroSummonActor.Initiative`; comparer lines 100-115).
  - A player's initiative is that of the card chosen to lead (`CPlayerActor.Initiative`), or 99 for a long rest.
  - Each monster class draws its card after the players have chosen theirs (`MonsterClassesSelectAbilityCards`), and acts at that card's initiative (`CEnemyActor.Initiative`).
- *The companion summon* is placed during round 1's `MonsterClassesSelectAbilityCards`, after the cards are chosen (`PhaseManager.cs:114-131`). It is a summon with range 1 (`CAbilitySummon.CreateCompanionSummon`), on an empty hex next to its owner that the player picks, unless the scenario sets the hexes (`CScenarioModifierOverrideCompanionSummonTiles`). The Beast Tyrant's is `BeastTyrantBearID` (`CompanionSummonData` in `Character/BeastTyrant.yml`).
- *A long rest* (`GameState.PlayerLongRested`, `GameState.cs:2542-2570`) moves the chosen card from the discard pile to the lost pile and the rest of the discard pile to the hand. It heals 2 like any heal, so it cures Wound and Poison (and on a poisoned figure restores no health), and it refreshes spent items.

**What the journal shows.**
- The monsters' cards are not recorded when they are drawn. In the 2026-11-25 journal nothing between `MonsterClassesSelectAbilityCards` and the first turn names one, in round 1 or 2, and the live line has no monster card. A class's card is known once one of its monsters has acted (`MonsterDeckTracker`).
- No event says at which initiative a character acts, but the live line lists a player's round cards with the one chosen to lead first (corrected 2026-11-26; checked on the 12 journals while building §3j Part A, which see).
- The Bear is not on the board at round 1's card choice; its summon events come after `MonsterClassesSelectAbilityCards`.

**Decisions.**
1. *Four steps, fixes first.* Step 1 corrects 1 to 6 and adds no forecast. Step 2 adds timing (7), Step 3 prices what lasts and what a lost card costs (8), and Step 4 covers the empty room (9). Each step is measured and ships on its own.
2. *Filters are read once, the game's way, for abilities and auras alike.* A filter key the advisor cannot check leaves the ability "played as printed", with the key named, rather than guessed.
3. *A monster's defences come from its stat card at its level.* Once its class has acted this round, the Shield and Retaliate on the card it played are added. Retaliate taken goes into the damage still to take, weighed by the chance the target survives the attack, and no shield reduces it. No new figure.
4. *Ties go to the play that keeps more.* Equal scores are ordered by fewer lost cards, then by not replacing a song, then (in card choice) by the lower initiative.
5. *One rounding.* Every figure is rounded once, to one decimal and away from zero, by one helper that the wire and the sentence share. A difference in the sentence is the difference between the two figures shown.
6. *Who acts first is a chance read from the decks.* For a lead initiative `i`, monster class `c` acts before the character with chance `p_c(i)`: the share of its remaining cards with an initiative below `i`. A card at `i` goes after, since players go first on a tie. Nothing hidden is read.
7. *A monster's round is split by its cards.* The forecast keeps what each monster does with each card. For lead `i`, the cards below `i` make up the damage taken before the turn, which the turn cannot change. The rest is the damage still to take after it, as today.
8. *One board per lead, by the likelier case,* as `HypotheticalBoard` does for kills.
   - A class with `p_c(i)` above 0.5 has acted. Its monsters stand where their cards below `i` most often take them, and they count as having acted for conditions (`TurnState.Acted`; a moved monster's key is its new tile). The damage taken before the turn comes off the party's health (rounded, never below 1), so a heal has room.
   - A class at 0.5 or below stays where it is.
9. *Both leads are weighed.* A pair is weighed with each of its cards leading, when the two split the monsters' cards differently, and keeps the better. The advice names the card to lead.
10. *In a turn, the monsters still to act draw only cards at or above the character's initiative.* This needs no hidden card: a monster that has not acted by the character's turn comes after it.
    - The character's initiative is that of the card the live line lists first among its round cards, the one chosen to lead (`FigureInitiative.OfPlayer` reads it already). This replaces "the lower of its two cards, unless an acted monster rules it out" (corrected 2026-11-26): 20 of 193 turns on the 12 journals led with the higher card.
    - When the deck has no such card, the whole deck is used. That happens only when the tracker is wrong, as with a journal begun mid-scenario.
11. *Wound and Poison last until cured, so they are priced until then,* with a cap. This changes §3g decision 2 for these two only, because how long they last is a rule, not a guess about the board. Kills and songs keep one round.
12. *A lost card costs the turns it takes away that the scenario would have used.* A half the advisor cannot price (a summon, Bless) is not charged. Otherwise every summon would lose to doing nothing.
13. *An empty room is about getting there.* With no enemy on the revealed board, a move is worth the rounds it saves on the way to the goal, or to the next door when the goal is not revealed. With an enemy on the board, progress counts nothing: weighing the two needs V(s).
14. *A monster another character's summon kills before it acts doesn't act* (added 2026-11-27, for Step 2). This depends on the summon owner's initiative against the monster's, not against yours. §3j A7 works out the monsters' reply as though their summons weren't there, since without timing, taking their kill off the reply would have rewarded a late lead for a kill that happens anyway. With the monsters' cards split by initiative, it can be taken off card by card, the same whatever your lead (item 12a).

**How it is priced.** The notation is §3g's, plus:
- `R_c` is the cards class `c`'s deck may still draw, `n_c` how many there are, and `init(r)` is card `r`'s initiative.
- `E[m][r]` is monster `m`'s expected damage to the party when its class plays card `r` (the forecast's card part).
- `T` is the character's turns left (`StaminaMath.TurnsLeft`), and `T_after` is the same after the option.
- `v` is what one of the character's turns is worth, in health.
- `R` is the rounds the scenario still needs after this one.

| What | Worth | Goes into |
|---|---|---|
| A monster's Shield `s`, against an attack with pierce `p` | Each outcome of the modifier draw less `max(0, s − p)`, never below 0 | damage, kills |
| A monster's Retaliate `r`, range `q`, attacked from `d ≤ q` | `r × (1 − kill chance)` on the attacker, never more than its health; no shield takes it off | damage still to take |
| Lead `i` | Taken before the turn: `Σ_m Σ_{r ∈ R_c, init(r) < i} E[m][r] / n_c`, less the shields of the songs up at the start. Still to take after the turn: the same over `init(r) ≥ i`, on the board the turn leaves | damage still to take (the round's, in a card choice) |
| Another character's summon that may kill monster `m` before it acts with card `r` | `E[m][r] × (1 − b(m, r))`, whatever your lead (item 12a) | damage still to take |
| Wound on a party figure | 1 a turn for `H` rounds. For a character, `H` runs to its next long rest (`⌊hand / 2⌋` rounds, at least 1), capped at `K`. For a summon, `H = K` | next round |
| Poison on a party figure | 1 on each attack on it (`A` a round for its class), for `H` rounds | next round |
| Wound on a monster | 1 a turn for up to `K` rounds, never more than its health | next round |
| Lost cards, or a long rest | `v × max(0, R − T_after)` | score |
| Progress, in an empty room | `v / m` per hex gained toward the target, where `m` is the character's usual move | progress |
| Song of Speed, in an empty room | 1 hex for each covered ally's move still to come, this round and next, at `v / m` | progress |

The constants are named in the code and measured, as Poison's later hits were (§3h decision 7):
- `K`: start at 3 rounds. Measure from the 11 journals how many rounds a Wound on a party figure lasted before it was cured, and use the median, rounded up.
- `v`: the character's damage plus healing per completed round in this scenario, the figures the Damage and Support tiles show. Until two rounds are complete, use the median of that over every character in the 11 journals.
- `R`: the Win outlook's rounds needed (`WinChance.RoundsNeeded`) when it has a figure. Otherwise, the median length of the scenarios in `captures/raw`, less the rounds played, at least 1.
- `m`: the mean Move on the move halves in the character's hand, never below 2 (the default move).

**Build plan.** Tests first, as everywhere. Each item names its tests.

Step 1, the fixes:
1. *`FriendFilter`* (new, `Advisor/FriendFilter.cs`). It says whom a heal, shield or retaliate may pick on your side: yourself, characters, summons, your companion, summon classes, and conditions the target must have. It also lists the keys it could not read.
   - `FriendFilter.Of(CardEffect)` reads `Filter` (a word, a list or a map) or `FilterContainer` (OR, or AND with `AndLogic: True`). It is `Self` when there is no filter.
   - `FriendFilter.OfAura(CardEffect)` reads `ActiveBonus.AuraFilter` the same way. It is null when the effect is not an aura.
   - Map keys read: `TargetType`, `ActorType` (`Player` is a character, `Summon` a hero summon), `HeroSummonClasses`, `TargetHasNegativeCondition` and `TargetHasNegativeConditions`. `CardEffects.AuraFilterOf` and `Words` stay for their other callers.
   - Unit tests:
     - `Ally` passes characters and summons, but not yourself. `[Self, Ally]` passes all three.
     - `{TargetType: Ally, ActorType: Player}` passes only characters, and `{ActorType: Summon, TargetType: Ally}` only summons.
     - 233's container passes yourself and summons. The same container with `AndLogic: True` passes no one.
     - No filter is yourself.
     - `{TargetType: Ally, TargetHasNegativeCondition: Poison}` passes only poisoned allies, and `HeroSummonClasses: [BeastTyrantBearID]` only the Bear.
     - `CasterAdjacentAllies` is reported unread.
   - Real-export test: every `Heal`, `Shield` and `Retaliate` on the ability cards is read, auras included. The cards with an unread key are pinned in a list, and each one is looked at. 429's `CasterAdjacentAllies` is expected; the test will find any others.
2. *`Targeting.Friends(state, from, effect)`* replaces `(range, filter)`.
   - Reach is the whole map with `Targeting: All`. `Room` and `AllConnectedRooms` are read as `All`; no party heal, shield or retaliate in the export uses them. Otherwise reach is the `Range`, or 1 when there is none, and you are always in reach of yourself.
   - Tests:
     - Maul's bottom (484) offers each adjacent ally, and not the Beast Tyrant.
     - Energizing Strike's bottom (490) heals every ally on the map at once.
     - Elemental Aid's bottom (075) offers any one ally on the map.
     - Ethereal Vines (244) offers only the adjacent summons, and 410's shield only an adjacent character.
3. *`LegalPlays`*.
   - The friend branch uses the new `Targeting.Friends`.
   - An aura uses `OfAura` and its `AuraTargeting`: `All` and `Room` reach the whole map, and `Range` the ability's range, or 1.
   - An ability with an unread key becomes an `UnchosenStep` with "a filter the advisor does not read: …".
   - Tests: in round 1 of the 2026-11-25 journal, Patch Fur's top shields every summon on your side wherever it stands, and not the Beast Tyrant. Echoing Aria's bottom still shields the allies within 3.
4. *Monster defences* (new, `Advisor/MonsterDefences.cs`, carried on `TurnState` like `ConditionRules`).
   - Shield, Retaliate and RetaliateRange come from `StatsByLevel[figure.Level]`. Once the class has drawn this round (`MonsterDeckState.DrawnThisRound`), the `Shield` and `Retaliate` abilities in that card's `MonsterAbilityCard.Abilities` are added.
   - `PlayValues.Hit` takes `max(0, s − pierce)` off every outcome of the draw, after Poison's +1 and the modifier. Tests: attack 3 against Shield 1 gives attack 3's outcomes less 1, never below 0, and a lower kill chance; pierce 1 cancels the shield.
   - `AttackHit.RetaliateTaken = r × (1 − KillChance)` when the attacker is within range `q`, measured as `Grid.ProximityDistances` counts it (around walls). The attacker is the acting figure, or the summon commanded to attack.
   - `GreedyTurn.Finish` adds the sum to the damage still to take, after the shields. `Benefit` takes it off too; otherwise the search would screen retaliated attacks as free. The step says "(takes 3 from its retaliate)".
   - Tests:
     - The Bear's attack on an adjacent level-6 Hound Elite (Retaliate 3, range 1) adds `3 × (1 − kill chance)`.
     - A ranged attack from 2 hexes adds nothing, and neither does a sure kill.
     - The Bear's Shield 2 does not lower it.
     - A monster whose class acted this round with a Retaliate card adds that Retaliate.
5. *Ties.*
   - `CardSelection.RankWithin` orders by score, then fewer lost halves, then initiative, then the card ids.
   - `TurnSearch` and `GreedyTurn` keep a later turn over an earlier one with an equal score (within `Tie`) when it loses fewer cards.
   - `LegalPlays.Sung` offers "leave it out" before a song that would replace one, so only a strictly better song replaces one.
   - Tests: in round 3 of the 2026-11-25 journal, no top play loses a card, and Song of Speed stays up. The existing tests where a better song replaces a worse one still pass.
6. *Rounding.* `Shown.Of(double)` (new, `Advisor/Live/Shown.cs`) rounds to one decimal, away from zero, and gives 0 for −0.
   - `AdviceBuilder` uses it for every figure, and `Digits` goes. `PlayWhy.Number` and `Differences` use it, so a difference is taken between shown figures.
   - Tests:
     - `AdviceBuilderTests`: 1.7468 goes out as 1.7.
     - `PlayWhyTests`: raw 3.26 and 2.74 (shown 3.3 and 2.7) give a difference of "0.6", and raw 2.04 and 1.96 give none.
     - `format.test.ts`: a figure with one decimal prints as it is.
   - Update `docs/overlay-protocol.md` to say one decimal, and the golden `tests/fixtures/protocol/advice.json` if it has two.
7. *The companion summon at round 1* (new, `Advisor/Companions.cs`).
   - At a round-1 card choice, a character gets its companion summon if its class has a `CompanionSummonData` and the board has no hero summon of that class. It goes on the empty hex next to the character with the shortest path to the nearest enemy (the lowest hex index on a tie). It has full health: the summon's stats at the character's level, as `CommandRules` reads them.
   - `CardSelectionAdvisor` and `LiveAdvisor` (selection) advise on that board. The answer's note says: "Round 1: the Bear is placed at (4,6) for this advice. You place it after choosing cards, and the starting hexes can still change."
   - Tests: at the 2026-11-25 journal's round-1 card choice, the board has the Bear next to the Beast Tyrant, and the note is there. Round 2 is unchanged.

Step 2, timing:
8. *Card parts in the forecast.* `ThreatForecaster` keeps each card's part for each monster: `MonsterShare.Cards`, from card id to `CardPart`.
   - A `CardPart` holds the expected damage by class, the attacks by class and distance, and, when `ends: true` is asked, the tiles the monster ends on, from `MonsterMove.Destinations`, each with its share.
   - `Expected` and `Attacks` stay the averages, so nothing else changes.
   - For the ends, a card without an attack is solved for its move too; today it is skipped. `ends` is asked for only on the board a card choice starts from.
   - Tests: a monster's card parts average to its share, on the journals' boards as in §3h Step 2. A move-only card has ends. Without `ends`, the forecast costs what it does today.
9. *`MonsterReply.Cards`*, filled by `TurnAdvisor.ReplyOf`, and three views of a reply.
   - `Before(Lead)` and `After(Lead)` are the cards on each side, summed and divided by the cards left, so the two add up to the reply.
   - `Given(int atLeast)` takes only the cards at or above `atLeast`, as their own average.
   - A reply with no `Cards`, like the unit tests' totals, is split by the chances alone.
   - Tests: `Before` plus `After` is the whole. With every card below the lead, everything is before. A card at the lead's initiative is after. `Given` with no card at or above is the whole reply.
10. *`Lead`* (new, `Advisor/Timing/Lead.cs`). It holds an initiative and, for each class with a deck, the cards below it and the chance the class acts first. `Lead.Signature` says which leads split the cards the same way.
    - Tests on the Hound deck (6, 7, 19, 19, 26, 26, 72, 83): lead 27 is before 6 times in 8, lead 26 is 4 in 8 (26 goes after), and lead 8 is 2 in 8. Leads 27 and 29 have the same signature.
11. *`OpeningBoard`* (new, `Advisor/Timing/OpeningBoard.cs`): the board a lead starts the turn on (decision 8).
    - Monsters are placed class by class: first the class with the lowest initiative among its cards below the lead, elites before normals, then in the live line's order. A monster whose likeliest end is taken goes to its next likeliest, or else stays.
    - `RoundAhead` is made for each opening board, which adds one next-round forecast each.
    - Tests: on the 2026-11-25 journal's round-1 board, lead 27 moves the six Hounds where their cards below 27 take them (print them, and check against where they ended in round 1), and lead 8 moves none. A moved class counts as having acted, so a Stun on one of its monsters counts next round.
12. *`CardSelection.RankWithin`* weighs each pair once for each distinct signature of its two leads, on that lead's board.
    - Each signature has its own `ExposureCache` over `After(lead)`. The forecast cache in `TurnAdvisor.MonstersReply` is keyed by board, so every lead shares it.
    - The pair's score is the turn's score less the damage taken before. `CardPair` gets `Lead` (the card), `TakenBefore` and `Timing` (for each class, the cards below and the cards left).
    - Tests:
      - With a deck whose low cards attack and whose high cards don't, a pair that kills before the monsters act ranks above one that waits.
      - With monsters out of reach that come to the party on their low cards, a high lead that then hits them ranks above a low lead.
      - Both leads of a pair are weighed when their signatures differ.
12a. *Other characters' summons and the monsters' reply* (decision 14).
    - For monster `m` and a card `r` of its class, `b(m, r) = 1 − Π_j (1 − k_j(m) × q_j(r))` over the other characters' summons `j` that may kill `m`. `k_j(m)` is the chance summon `j` kills `m` on its turn (A7). `q_j(r)` is the chance its owner acts at or before `init(r)`, since a player goes first on a tie.
      - At a card choice it is the share of the owner's hand at or below `init(r)`, and 0.5 when the hand isn't listed.
      - In a turn it is 1 when the owner's initiative (decision 10) is at or below `init(r)`, and 0 when it is above or the cards aren't shown. Only summons that haven't had their turn count (A7).
    - Each card part of `m` is scaled by `1 − b(m, r)` before `Before`, `After` and `Given` average the parts. It comes on top of A7's rule for your own plays: your kill saves what it would have if their summon didn't get there first.
    - Their turns are used even when their owner acts after you, since they can still come before a monster. For what your attacks count, A7 stays as it is.
    - Their turns are played on each lead's opening board, as yours are (A6). Their kills are carried back to the starting board through the monsters' moves, for `Before`.
    - Tests:
      - With the owner's hand all above a monster's only card, that monster's reply is unchanged. All below it, it falls by `k`. Half below, by `k / 2`. Equal counts as before.
      - With every lead, the reply for a board you don't touch is the same.
      - Your own certain kill takes the whole share off, whether or not theirs might have got there first.
13. *In a turn* (decision 10), `TurnAdvisor.For` and `LiveAdvisor` (the turn and the second half) use `Given(i)` for this round.
    - Tests (with the first listed round card leading, decision 10; corrected 2026-11-27): with a deck of cards at 6, 30 and 72 and no monster acted, a monster yet to act is forecast from 30 and 72 when the round cards are listed as 27 then 40, and from 72 alone when listed as 40 then 27.
14. *Text.*
    - The pair's title names the lead: "Vile Pestilence + Succumb to the Gift, lead Vile Pestilence (initiative 27)".
    - For a card choice, the damage still to take on the tile is the round's, before plus after. `PlayWhy` adds one sentence from `Timing` and `TakenBefore`: "Acts after the Hounds 6 times in 8; 4.1 of the damage comes before your turn." There is no wire change.
    - `advise --select` prints the lead and the timing.

Step 3, what lasts and what a lost card costs:
15. *Horizon.* `Wounds` and `ConditionPricing` price a Wound or Poison on a party figure, and a Wound on a monster, for `H` rounds as in the table. The rounds after next go into `nextRound`.
    - Tests: with `K = 3`, a Wound on a character with 6 cards in hand costs 3 rounds of ticks, with 2 cards 1, and on a summon `K`. Curing it is worth the same. Poison counts its class's attacks each round. A monster's Wound is never worth more than its health.
16. *Stamina price.* `StaminaPrice` (new, `Advisor/StaminaPrice.cs`) is `v × max(0, R − T_after)`.
    - `StaminaOfLosses` moves from `LiveAdvisor` to `StaminaMath`. `TurnState` carries the character's hand and discard counts, `v` and `R`; the entry points set them, as `WithLasting` sets the songs.
    - `GreedyTurn.Finish` takes the price off the score, and `Benefit` off a lost half, unless the half has an effect that is not priced. `TurnOption.StaminaCost` holds it.
    - Tests: with `R` well below `T`, a lost card costs nothing; with `R` above `T`, it costs `v` a turn. A half with a summon is not charged. A pair with a lost card loses a tie, and wins only by more than its price.
17. *Text.* When the price is above 0, `PlayWhy` says "costs 1 more turn of stamina, worth 2.4".

**Step 3 (items 16 and 17) and D1, as built (2026-12-03).** Item 15 came later ("Item 15, as built" below). Where the build differs from the items, with what the design said and why:
- *Rounds, not turns (item 16).* The design said `v × max(0, R − T_after)`. `v` is the damage and healing a character does per **round**, rest rounds included, which is what the damage race measures, so setting it against turns would count a long rest as free. Built: `StaminaPrice(Hand, Discard, TurnValue, RoundsNeeded)` prices `n` lost cards at `v × (min(rounds now, R) − min(rounds after, R))`, where rounds are `StaminaMath.RoundsLeft` (the turns the cards pay for plus the long rests between them). While the scenario needs fewer rounds than the cards last, a lost card costs nothing, as designed.
- *Where `v` and `R` come from (`ScenarioPace`, new).* `v`: the character's effective damage (its summons' too) plus the healing it gave, per completed round, once two rounds have shown it; before that the usual 4.8 (the median of the 48 characters of the saved journals that had two rounds behind them). `R`: the win outlook's rounds needed, less the round under way; without one, 17 less the round (the median of the last rounds of the 4 finished scenarios, 8, 14, 20 and 23). Both are read from the lines before the round and worked out once for a round start (at most 220 ms the first time, median 25 ms, over the 72 round starts of the saved journals).
- *Charged in `Finish` only.* The design said `Benefit` takes it off a lost half too. Built: `GreedyTurn.Finish` takes `state.Stamina.Of(cards)` off the turn's score, and `Benefit`, which chooses the play within a half, does not, since whether a half loses its card is the slot's and not the play's. A half with an effect that is not priced is still not charged, except a command that was priced. A character that long-rests is never charged, and a card choice prices the cards after the two chosen are played (hand less 2, discard plus 2).
- *`StaminaMath.TurnsLostTo`* is `LiveAdvisor`'s old `StaminaOfLosses`, moved as the design said, and `LiveAdvisor` reads it for `LivePlay.StaminaTurns`.
- *Text (item 17).* `LivePlay` carries `StaminaWorth` (what the score was charged for the lost cards, engine side, no wire change), and `PlayWhy` adds it to the stamina phrase when the difference rounds to something: "costs 1 more turn of stamina, worth 2.4", "saves 2 turns of stamina, worth 4.8".
- *D1 as designed, with these additions.* `AttackHit` carries `RetaliateAmount` and `RetaliateChance`, and `PlayValues.ExhaustedBy` is the chance that the retaliates of all the turn's hits, each coming on its own chance, take the character's whole health (health at the turn's start, less what the ground of its own moves took, §3y). That chance times the price of one lost card comes off the score (`TurnOption.ExhaustChance`). It is kept apart from `StaminaCost`, so "worth" in the sentence is the lost cards' alone; it is also taken off in `Benefit`, so a half that risks it is not chosen over a safer one before the turn is scored; and it is not worked out at all while the price is 0. The `Why` sentence does not name it.
- *Tests.* `StaminaPriceTests` (9), `StaminaChargeTests` (7), `RetaliateExhaustTests` (11), `PlayWhyTests` (3 added), `StaminaMathTests` (`TurnsLostTo`), `ScenarioPaceTests` (12, added later the same day: the cards left once the turn is played, the long rest, the usual round and scenario length when the journal has no round start or fewer than two rounds). Not tested: the measured worth of a round and `R` from the win outlook, which need a journal with damage in it; the real-journal timing above is the only check on those.
- *Measured, on the 12 journals, against the build before.* Turns: 0 of 148 top turns or scores changed. Card choices: 1 (a Beast Tyrant pair, round 10 of journal 13808, 499 + 496 at 15.5 against 484 + 490 at 9.1: the old pair loses two cards late in a long scenario). Ask moments: 1, two steps of a tie in another order. The price is 0 whenever the scenario needs fewer rounds than the cards last, which is most of the saved boards.

**Item 15, as built (2026-12-08).** A Wound or Poison is now priced for the rounds it would last: `Advisor/Conditions/Horizon.cs` (new) says how many, `TurnState.RoundsKept` carries it for each figure (set from the live line's hands in `TurnAdvisor.WithLasting`, so every entry point has it), `SongPricing.WoundTicks` and `PoisonLater` (new) count the party's side into `nextRound`, and `ConditionPricing` the Wound on a monster. Where the build differs from the item and its table, with what the design said and why:
- *`K` is 2, not the measured median.* The design: "start at 3 rounds. Measure from the 11 journals how many rounds a Wound on a party figure lasted before it was cured, and use the median, rounded up." Measured on the 12 journals: 6 Wounds ended, after 0, 0, 0, 0, 1 and 3 rounds, and 5 were still on when the journal ended (at least 0, 0, 0, 0 and 2 more). The median is 0, mostly because the party's own heal took them off in the round they came. A `K` of 0 would price less than the next round, which was priced already, so the rule can't be followed. 2 is the median of the two that outlasted their round. You agreed to 2 on 2026-12-08 ("go with your recommendations"); it is one constant (`Horizon.Cap`).
- *A character that long-rests this round keeps nothing.* The design: "`H` runs to its next long rest (`⌊hand / 2⌋` rounds, at least 1)". For one resting now, the rest is this round's and cures both, so it has no tick and no poisoned attack from next round. This also takes off the next round that was counted before.
- *What the hand is.* The design doesn't say. At a card choice the two cards about to be played are taken out first.
- *What `H` and `K` count.* Rounds from the next one, as the item's "the rounds after next go into `nextRound`" reads. This round's tick is counted as before, so a monster yet to act can be priced `K + 1` ticks, never more than its health. The party has no health cap, as the table gives none.
- *Poison on the party* adds the attacks next round's forecast has on its class, once more for each round after, with two summons of a class sharing them. **It assumes the monsters are still there and still in reach.** A heal song up cures it, as for a Wound.
- *Tests:* `ConditionHorizonTests` (21 cases); the two `ConditionWoundTests` that held the old two ticks now hold `K + 1` and `K`.
- *Measured, on the 12 journals, against the build before.* Turns: the top play changed in 3 of 148 and its score in 26. The 3 read right: a Plagueherald area attack leaves out the fourth target that would poison the Bear (13808 round 12); the Summoner cures the Plagueherald's Poison instead of attacking (map round 3); and the Beast Tyrant moves instead of healing a Wounded Plagueherald that long-rests that round, which cures it anyway (map round 16). Card choices: the top pair changed in 10 of 168, Ask moments in 2 of 60. Nearly all move to a cure or a heal song. Two card choices don't: on map round 2 the Soothsinger now takes the song slot (a slot is worth what the best song in her hand would do, and her heal songs are worth more), and on map round 4 her pair also wounds an imp, which now counts one more tick.
- *The case the design names* (round 1 of the 2026-11-25 journal): every pair that sings Tranquil Trill's Heal 2 is worth 3 more, one more round of ticks for each of the three Wounded allies her song covers. The pair you took moved from 8th of 36 (1.3 below the best) to 6th (0.8 below).
- *Where your pairs rank* (list position, not tied-middle): mean 5.95 to 6.04 over 167; better in 8, worse in 9. The Plagueherald's got worse (7.57 to 8.11, worse in 9, better in 2): each time pairs with card 315's party heal rose above them, and theirs kept their scores. Largest: 1712 round 1, 7th to 17th of 55.
- *Speed,* two alternating runs of each build: card choices' p95 3,070 and 3,057 ms against 3,048 and 3,064 (median 342 and 335 against 325 and 325); turns' p95 414 and 437 against 432 and 415; Ask moments' 571 and 561 against 537 and 544. All inside the 10% gate.
- *The 3 s checks,* each run alone in Release: `LiveAdvisorRealTests` passes (p95 783 ms). `CardSelectionRealTests` fails at p95 3,207 ms, and **failed for the build before item 15 as well, at 3,058 ms** (one run each, the previous engine swapped into a copy of the test folder). In a full solution run both fail under the load. `FirstPlayCasesRealTests` and `LeadCasesRealTests` held figures that item 15 changes; each change was checked against a cure or a Wound and the figures updated. Everything else passed in a full run with the real export and journals (2,967 tests, 7 skipped).

**Card choice speed (2026-12-08).** The 3 s card choice check failed (p95 3,058 ms before item 15, 3,207 ms after). Budgets could not fix it: `TurnSearch.RankWithin` surveys every card order before it first looks at the clock, so the survey itself had to get cheaper. Three kinds of repeated work were removed, none of which changes a result:
- *The monsters' reply to a play* is worked out once for the plays that share it (`PlayWeighing`, which took over `GreedyTurn.Benefit`): it rests on a play's shields, songs, cures, heals and conditions, not on where the figure walks or what it hits for.
- *The hexes an area pattern covers* are kept for each board, attacker's hex, range and sight rule (`AreaAttacks`); only who stands on them is read each time.
- *Summons' attacks:* no sort of a single blow into attack order, the chance a summon is alive added up once (`SummonWear.Alive`), and a half's abilities read once for all its plays (`PlayValues.OfEach`).

*Checked* with a scratch engine that ran the old pricing and area code beside the new on every call of the 12 journals' turns, card choices and Ask moments: 18,185,742 play worths identical to the last bit, and 118,846 area placements identical. *Measured,* alternating with the engine before: card choices' p95 2,405 and 2,865 ms against 3,135 and 3,047 (median 311 and 299 against 356 and 348), turns' p95 416 and 400 against 485 and 466. `CardSelectionRealTests` alone passes at p95 2,479 ms. The slowest card choices, the Beast Tyrant's, still take 5 to 7 s: what remains there is the search of command ways.

*Noise in the bench:* two runs of one engine can differ in a `-0.000`, or in which of two equal-scoring card orders is listed first, since the order of some sums follows string hashes, which .NET seeds anew in each process.

Step 4, the empty room. **Replaced on 2026-11-28 by §3s of [phase-3-completion-plan.md](phase-3-completion-plan.md), and item 21, the long rest, by §3r there. Don't build items 18 to 22 from here.**
18. *Progress* (new, `Advisor/Progress.cs`).
    - With no enemy on the revealed board, the target is the nearest revealed goal hex of a reach objective (`LiveObjective.Positions`), or else the nearest closed door (`BoardGrid.ClosedDoors`), by path (`Reach`).
    - A play's progress is the hexes it gains, at `v / m` each.
    - Tests: a move 3 hexes toward the door beats staying. With an enemy on the board, progress is 0. A revealed goal hex is preferred to a door.
19. *Song of Speed* in an empty room is priced as in the table. The other movement song stays unpriced. Tests: in round 3 of the 2026-11-25 journal, Song of Speed stays up and has a value.
20. *The song slot in an empty room* is worth one round of the song in her hand that it would let her keep.
    - That round is priced as in §3g, on the last board in the journal with an enemy on it, forecast again with every monster acting. Step 3 charges its lost card.
    - Tests: in round 3 of the 2026-11-25 journal, Melody and Harmony is worth more than 0. The slot is still worth nothing while she has a free slot.
21. *Long rest at card choice*, offered when the discard pile has 2 cards or more.
    - It leads at 99, so Step 2 has every monster act first. It heals 2 on yourself and does nothing else. Step 3 prices it by `T_after` for resting now.
    - It is listed among the pairs as "Long rest".
    - Tests: in an empty room, with a wounded character and a full discard pile, it ranks above a pair that does nothing. With monsters next to the party, it ranks below an attack that kills.
22. *Text and wire.* A new figure, `progress`, in hexes: `LivePlay.Progress` and `AdvicePlay.Progress`, the zod schema, the golden fixture and `docs/overlay-protocol.md`. The tile shows "3 hexes closer" when it is above 0, and the sentence says it too.

**Measured before each step ships**, as in §3g and §3h, against a build made just before the step, on the same machine, with the throwaway harness:
- Every test is green, and the real-export filter test passes.
- No errors on the 140 recorded turns, 156 selections and 60 Ask moments of the 11 journals, or on the 2026-11-25 journal.
- Times, as the app runs them, each moment's median over several runs:
  - Steps 1, 3 and 4: the p95 of turns, card choices and Ask moments stays within 10%.
  - Step 2 weighs up to twice as many pairs. The p95 of card choices and of Ask moments stays at or under 3 s (the plan's target), and turns stay within 10%.
  - Step 2 also reports how many pairs are cut short, before and after. Raise the card-choice budget from 2 s to 3 s only if more are cut short.
- Count the top turns that change, and print the six largest.
- Selection agreement per class, with tied pairs at their shared middle place: first, top three, better, worse and the same. Step 2 adds how often the advised lead falls on the same side of each monster class as the lead you took.
- The 2026-11-25 cases:
  - Step 1: Patch Fur's top shields the Bear, Maul's bottom shields an ally, and Energizing Strike's bottom heals everyone. The Bear's attacks on the Hound Elites cost 3 each. Round 3 keeps Song of Speed and loses no card. The tile's figures match the sentence.
  - Step 2: print each character's round-1 top three and where your pair ranks. Before: Plagueherald 43rd of 55, Beast Tyrant 24th of 45, Summoner 25th of 36.
  - Step 3: the Wounds round 1 started with, and what Tranquil Trill's cure is worth.
  - Step 4: round 3's advice for all four characters.
- Ship only if the printed cases read as right. That is agreement, not a target.

**What it leaves out.**
- Step 2's one board per lead: a moved class's cards above the lead are forecast from where it moved, and an unmoved class's cards below the lead from where it stood.
- What the monsters that act first do to the party besides damage, such as conditions. What your other characters do before you.
- The monsters' cards this round, which the game shows and the journal does not (see "Later").
- A monster's Shield or Retaliate from this round's card before its class has acted.
- `Room` and `AllConnectedRooms` are read as `All`.
- Progress while enemies are on the board, and loot in an empty room.
- `K`, `v`, `R` and `m` are estimates. V(s) should replace them.

**Later** (outlined, not designed here; on 2026-11-28 the party plan became §3v of [phase-3-party-plan.md](phase-3-party-plan.md), items and elements §3p and §3o, and the monsters' cards §3m and §3n of [phase-3-completion-plan.md](phase-3-completion-plan.md); health by risk stays in Phase 5):
- *A plan for the party.* Advise all of your characters' cards at once: their initiatives against each other and against the monsters, who heals or shields whom, and who sets up whom (as the Plagueherald poisoned the Hounds after they came). This would be an iterative best response, one character at a time against the others' plans (research report §2.4, item 6).
- *Items and elements.* This needs the plugin to write each character's items and whether each is spent or consumed, which means a new installer. An item is priced like a card half: Ring of Haste (42) gives an extra bottom action at the end of the turn, Major Mana Potion (48) infuses two elements, and Robes of Summoning (100) heals 2 on every summon. The elements a half infuses or consumes are priced too. A long rest refreshes spent items.
- *The monsters' cards this round.* This needs the plugin to write each monster class's card once it is drawn, which is public. The turn forecast then uses the card, not the deck. Proposed on 2026-11-27: add it to §3j Part C's plugin change (§3k, "When the first three are covered").
- *Health by risk.* Health on a figure in danger is worth more than on one that is safe, such as the Bear on 7 of 26 next to the Hounds. That is V(s), in Phase 5.
- *Summons and Bless.* A summon is priced by its attacks over its expected life (its stats, as `CommandRules` reads them) and by the attacks it draws away. Bless is priced by the ×2 it adds to an ally's deck.
- *The Threat and Win tiles*, with a monster's Shield and Retaliate, and with timing.

**Step 1, as built (2026-11-25 and 26).** It follows items 1 to 7, with these differences:
- *The journal* was copied to `captures/raw/2026-11-25-journal-23744.ndjson` before its scenario ended, as you asked. It has rounds 1 and 2 and the card choice of round 3.
- *Items 1 and 3.* No ally filter in the export is left unread: 429's `CasterAdjacentAllies` is on an ability that recovers cards, not a heal, shield or retaliate. The real-export test reads 178 of those and pins the unread list as empty. A `Companion` target without `Ally` is left unread: the game then passes only your own companion, which the filter does not check. An aura goes to every figure it passes, all at once. Read like a plain ability, Patch Fur, which has no `Target`, would have been aimed at one summon at a time.
- *Item 4.* A step says the expected retaliate: the retaliate times the chance the target survives ("takes 2.1 from its retaliate"), added up when there are several targets ("takes 6 from their retaliate").
- *Item 5.* Scores are compared to 9 decimal places. Equal ones are ordered by fewer lost cards, then by fewer songs replaced, then (in card choice) by initiative and card ids. In a turn, a later play with an equal score is kept only if it keeps more.
- *Item 7.* The Bear's health and level come out as on the Bear the game placed (26 at level 9). A scenario that fixes the companion's hex is not read, since the journal doesn't say. `advise --select` prints the note too.

**Measured** against a build made just before Step 1, on the same machine:
- No test fails: 2,320 .NET tests (5 skipped), 775 overlay tests, and the Electron suite (23 passed, 2 skipped). The real-journal tests for the 2026-11-25 cases are `FirstPlayCasesRealTests`.
- No errors on the 11 journals (140 turns, 156 selections, 60 Ask moments) or on the 2026-11-25 journal (8, 12, 26).
- *Against the game.* On all 12 journals, each of the 292 party attacks on a monster met the shield predicted. 146 of them had one, of 1 to 3, some from the card the monster's class had played. All 13 retaliates the party took were the amount predicted.
- *Times,* each moment's median over four alternating runs on the 11 journals: the p95 of turns went from 219 to 186 ms, of card choices from 760 to 622 ms, and of Ask moments from 164 to 153 ms. None got slower. Why turns and card choices got faster was not isolated. Both builds weigh the same 1,960 plans over the 140 turns.
- *Top turns:* 42 of 140 changed (not counting the new retaliate wording). In four of the six largest, monster Shields now come off attacks (Sun and Wind Demons, Forest Imps, Oozes, Bandit Guards). In the fifth, Energizing Strike now heals every ally and cures Poison. In the sixth, Patch Fur now shields every summon.
- *Top turns, 2026-11-25:* 4 of 8 changed. The largest is the Beast Tyrant's round 2, from 13.4 to 21.5. With retaliate charged, a Hound costs less than the Hound Elite for the Bear's second Jaws of Death attack, so it moves to (4,4), where Lash Out then reaches all five Hounds. The old search never weighed this line: what a commanded summon does inside a command is chosen for that half alone. (The two-half search does try every place the character's own half can leave it, but it scores those without what the commands do.) That is unchanged. The line also counts a Lash Out hit on the Hound Elite that Jaws of Death's push would move. Pushes are not modelled, which is older than Step 1. It also charges the Bear for that first attack's retaliate, which the game would not apply after the push (below).
- *Your pairs, 11 journals* (155 compared; tied pairs at their shared middle place): the mean place went from 6.10 to 5.62, better in 28, worse in 22 and the same in 105. First or tied first went from 75 to 72, and top three from 94 to 93.

| Class | n | Mean place | First or tied | Top three | Better / worse / same |
|---|---|---|---|---|---|
| Beast Tyrant | 37 | 8.39 → 6.74 | 13 → 12 | 17 → 17 | 10 / 7 / 20 |
| Plagueherald | 44 | 7.44 → 7.44 | 14 → 14 | 20 → 19 | 10 / 7 / 27 |
| Soothsinger | 38 | 3.70 → 3.71 | 23 → 20 | 27 → 27 | 2 / 4 / 32 |
| Summoner | 36 | 4.63 → 4.25 | 25 → 26 | 30 → 30 | 6 / 4 / 26 |

  The three Soothsinger choices that lost first place fell to 2nd or 3rd. In two, the Bear is now on the round-1 board, so her shield or retaliate song has it to protect. In the third, the Forest Imps' Shields now count.
- *Your pairs, 2026-11-25* (12): the mean place went from 14.42 to 11.83, better in 5, worse in 2 and the same in 5. First or tied first went from 2 to 3, and top three from 4 to 6. In round 1, with a tie given as its range:

| Round 1 | Before | After |
|---|---|---|
| Beast Tyrant | 18th to 24th of 45 | 3rd to 10th |
| Plagueherald | 43rd to 55th of 55 | 39th to 55th |
| Summoner | 16th to 36th of 36 | the same |
| Soothsinger | 1st to 8th of 36 | the same |

  In round 2 your Beast Tyrant pair went from 8th to 1st at one card choice and from 3rd to 2nd at the other. The Plagueherald's late initiative in round 1 is what Step 2 is for.
- *The 2026-11-25 cases read as right.* Round 1's note puts the Bear at (4,6). The Beast Tyrant's best pair is now Energizing Strike and Patch Fur: shield the Bear, and cure every ally's Wound. Maul's bottom shields one ally. The Bear's attacks on the Hound Elites cost 3, as in the game. In round 3 no advised pair loses a card, and Song of Speed stays up (Defensive Ditty is left out rather than replacing it). The figures there are still mostly 0, which is Step 4's job. In spot checks of the card choices of rounds 1 to 3, the sentences match the tile's figures.

**What Step 1 leaves out,** besides the design's list above:
- A figure that retaliate would kill still makes its later attacks. The retaliate charged to it is capped at its health.
- *A mistake in item 4:* an attack that pushes or pulls is charged retaliate from where the target stood. The game checks it after the push or pull, from where the target ends up (`CAbilityAttack.cs:1623-1630`, `CAbilityPush.cs:622-628`, `CAbilityPull.cs:542-547`), so pushing a monster out of its retaliate range avoids it. The check against the game compared only the amounts of retaliates that happened, so it could not show this.
- A summon's own turn, which comes just before its owner's, is not played out. The advice uses a summon only when a card commands it.

**Step 2, as built (2026-11-27; in the installer of 2026-11-28).** It follows items 8 to 14, with these differences:
- *Item 8.* Each monster's card parts are kept in `ThreatForecast.ByCard`, one for each monster yet to act, not in `MonsterShare.Cards`. A monster that reaches no one has no share, but it still moves.
- *Item 11, the opening board.* Each monster is solved again on the board as it stands when its turn comes, past the ones that moved before it.
  - Solved on the starting board alone, almost every card sent all six Hounds of 2026-11-25's round 1 to (4,5), so all but the first stayed where they were.
  - Solved as they move, in the game's order (by standee number) and with your party where it stood after changing its starting hexes, all six end on exactly the hexes the Hounds ended round 1 on.
  - The journal has no standee numbers, so the advisor moves monsters in the live line's order, and its board can differ from the game's.
- *Item 11.* The damage taken before the lead is forecast from the starting board, each monster on its own.
- *Item 12a.* Your own summon that the monsters are expected to kill before you doesn't act (A6). Another character's summon still takes its turn for item 12a.
- *Item 13.* In the second half only one card is left, and it need not be the lead. So the lead is read from the round's latest line that listed both cards. When no line does, every monster card stays possible. Item 12a applies in the second half too, to the other characters' summons still waiting.
- *Item 14.* The sentence says "before the Hounds" when none of the deck's cards come first, and "after the Hounds" when all of them do.
- *The budget.* More pairs were cut short, so a card choice now gets 3 s instead of 2 (`CardSelectionAdvisor.DefaultBudget`). `advise --select` uses it. `F10` already allowed 3 s in all, shared between your characters.

**Measured** against a build made just before Step 2 (Part A with its fixes), on the same machine:
- All 2,563 tests ran: 2,558 passed and 5 were skipped. There are no errors on the 12 journals (148 turns, 168 card choices, 60 Ask moments). Line coverage of Step 2's files is 94% to 100%.
- *Times,* each moment's median over five alternating runs of a release build: the p95 of turns went from 175 to 173 ms, of card choices from 512 to 1,363 ms (median 85 to 162 ms), and of Ask moments from 185 to 282 ms. All meet the plan's limits.
- *Pairs cut short.*
  - In each run of the card choices, about 20 to 40 pairs were cut before Step 2, 178 to 224 with it at 2 s, and 88 to 97 at 3 s.
  - In a separate run, 9 of 168 card choices had pairs cut. Each showed the same top three pairs and the same top score as a full search.
  - In the Ask sample, 2 of 37 card choices were not weighed in full before, and 3 to 5 after.
  - In one run, a card choice with 55 pairs and a poisoned party took 3.8 s. Every pair is searched for at least its best turn, even past the budget.
- *A test with less room.* `CardSelectionRealTests` requires the p95 of card choices to be at most 3 s on a debug build. It was 2.2 s, against 1.4 s on a release build. With coverage measurement running it was 4.0 s and failed, so a heavily loaded machine could fail it too.
- *Top turns:* 4 of 148 changed. The score changed on 96, because a monster yet to act now draws only a card at or above your initiative.
- *Card choices:* the top pair changed in 22 of 168. In 4 of 60 Ask moments, some character's top play changed.
- *Your pairs* (167 compared; tied pairs at their shared middle place): the mean place went from 6.16 to 5.89 (42 better, 32 worse, 93 the same). Top three went from 99 to 95, and first or tied first from 72 to 64.

| Class | n | Mean place | First or tied | Top three | Better / worse / same |
|---|---|---|---|---|---|
| Beast Tyrant | 40 | 6.18 → 6.06 | 12 → 12 | 21 → 20 | 9 / 10 / 21 |
| Plagueherald | 47 | 8.66 → 7.64 | 14 → 14 | 20 → 21 | 15 / 9 / 23 |
| Soothsinger | 41 | 4.32 → 4.05 | 21 → 19 | 27 → 27 | 10 / 4 / 27 |
| Summoner | 39 | 5.06 → 5.54 | 25 → 19 | 31 → 27 | 8 / 9 / 22 |

- *The Summoner's lost firsts.* All six pairs had been tied with others, from 2 to 35 of them, and the timing now splits the ties. In round 1 of the 29868 journal, which was checked, the damage expected before you act leaves the Bear hurt. Healing it then ranks above summoning, which has no price.
- *Your leads.* For each monster deck at each card choice, did the advised lead and your lead fall on the same side of it?
  - Judged by whether more than half of the deck's cards come first, they agreed on 85% of 288 before and 82% after. Judged against the card the monsters then drew, 87% of 256 before and 84% after.
  - Where they differ, Step 2 more often has you wait. It advised acting after monsters you went before 34 times (20 before Step 2), and the other way round 18 times (24 before).
  - Where the advised pair was yours, it led your card 48 times in 56 (54 in 58 before). The advised lead is the pair's higher card in 23 of 168 choices.
- *2026-11-25, round 1.* Your pair's place, with a tie given as its range:

| Round 1 | Before Step 2 | After |
|---|---|---|
| Soothsinger | 1st to 8th of 36 | 2nd of 36 |
| Beast Tyrant | 8th to 14th of 45 | 7th of 45 |
| Plagueherald | 39th to 55th of 55 | 18th to 19th of 55 |
| Summoner | 16th to 36th of 36 | 16th to 33rd of 36 |

- *The advice for it now.* These read as right.
  - *Soothsinger:* Song of Speed and Echoing Aria, leading Song of Speed, before the Hounds. Your pair is second, with the lead you chose (Echoing Aria).
  - *Beast Tyrant:* Howling Bolts and Energizing Strike. The Bear attacks first, Howling Bolts hits three Hound Elites, and Energizing Strike cures every ally's Wound, as you did.
  - *Plagueherald:* Accelerated End and Blistering Vortex, after the Hounds. They poison and attack the Hound Elites, and Blistering Vortex is lost.
  - *Summoner:* two heals on the Bear, after the Hounds have come. This relies on the expected damage falling on the Bear, though in a real round it could fall elsewhere or not at all. Your pair's main effect, Negative Energy's bottom, keeps the party from being targeted and has no price.

**What Step 2 leaves out,** besides the design's list above:
- *One board per lead favours waiting* (decision 8). When monsters more likely than not come before the lead, they are moved to where they would most likely end. Your attacks then reach them every time, even when they come first only 6 times in 8. This is the likely reason the advised leads wait more often than yours, though it hasn't been measured on its own. Weighing both boards by their chance would roughly double the search for those leads. *You chose it on 2026-11-27.* It was built on 2026-11-28 for decks from ¼ to ¾ likely to come first (§3l, "As built"). It didn't bring the advised leads closer to yours, so the guess above isn't supported.
- A stunned or disarmed monster takes nothing from a retaliate song, so a Stun can show negative damage. This is older than Step 2, but in one turn (the 2026-11-20 map journal, round 7) it is now the top play.

### 3j. Cards that work together (designed 2026-11-26; Part A built the same day)
This is the design for the sessions that build it. It comes from your four points of 2026-11-26, after Step 1 of §3i. The game facts come from the game's code (`decompiled/ScenarioRuleLibrary`, with the file and line) and the export (`tools/rules-oracle/export`). The play facts come from the 12 journals used to measure §3i Step 1: the 11, and the 2026-11-25 journal.

**The order from now on.** This replaces the order given at the top of §3i.
1. Part A (summons' turns and retaliate death), then §3i Step 2 (items 8 to 14). Together they are one step and ship together. A is built and measured first: it holds without Step 2, because card choice still has you act before every monster.
2. Added 2026-11-27: §3k (a summon's death; built), then §3l (both starting positions at a card choice; built 2026-11-28). Each ships on its own.
3. Part B (look-ahead for commands), then Part C (pushes and pulls). Each ships on its own. (Item 5 replaces this: the monsters' cards come with §3m, and "monsters in order" is §3n.)
4. §3i Step 3 (items 15 to 17) with item D1 below, then §3i Step 4.
5. *Agreed on 2026-11-28:* the order in §0 of [phase-3-completion-plan.md](phase-3-completion-plan.md) replaces items 3 and 4. It puts the one plugin change first (§3m, which takes in C4 and writes the monsters' cards), then Part B, Part C and §3i Step 3 with D1 as here, then the steps designed that day. Its §3s replaces §3i Step 4.

**Why.** Your points:
- A push should count trap and hazardous-terrain damage on a monster, and set up another card: Jaws of Death's push putting a monster next to another, so that Lash Out hits both.
- A summon acts before its owner. Say one monster on 2 health is next to the Bear and another is one hex further, and you pick Energizing Strike and Patch Fur. The Bear's own turn kills the first, so Energizing Strike's command has nothing to attack. With a top attack and Patch Fur's bottom, it is the Beast Tyrant's attack that loses its target. Other characters' summons count too.
- Cards work together, so a limited look-ahead picks wrongly.
- Retaliate can kill the attacker. You didn't know how to handle that.

**What is wrong.**
1. *A summon's own turn is never played.* The advice uses a summon only when a card commands it.
2. *Commands are chosen without looking ahead.* The two-half search tries every hex your own half can leave the character on, but compares them without what the commands do (`TurnSearch.cs:115-126`). Each commanded summon takes the play that is best for that command alone, and no other is tried (`GreedyTurn.cs:465-481`). A command that sets up the other half is found only by chance.
3. *Pushes and pulls do nothing.* A later attack can count a monster the push would have moved (§3i, "Step 1, as built"), and traps are never used against monsters.
4. *An attacker that retaliate would kill keeps attacking.* Only the retaliate it takes is capped at its health.
5. *An attack that pushes or pulls is charged retaliate from the wrong hex* (§3i item 4, a mistake): the one the target stood on before it moved.

**What the game does.**
- *Order.* A hero summon goes right before its owner. One owner's summons go in the order they were summoned (`GameState.SortIntoInitiativeAndIDOrder`, `GameState.cs:1640-1713`; the sort is at line 1682). The live line lists them from the same list (`LiveSnapshot.cs:72`).
- *A summon made during a round doesn't act in it.* It is marked as having played (`CAbilitySummon.cs:423` and `:433`; `MoveToNextActor` skips it, `GameState.cs:1770-1780`). The companion does act in round 1: it is placed during `MonsterClassesSelectAbilityCards` (`PhaseManager.cs:114-131`), before the marks are cleared (`GameState.cs:1962-1972`).
- *Its turn* is a move, then one attack on one target at its stats, then its special abilities (`CHeroSummonActor.ActionSelection`, `CHeroSummonActor.cs:213-245`). It moves with the monsters' AI (`CHeroSummonActor.cs:247-250`) with the sides swapped: its targets are the enemy monsters and hostile objects (`CActorStatic.cs:514-537`), less sleeping and untargetable ones (lines 620-625).
  - With nobody to focus on, it stays. With the house rule `FrosthavenSummonFocus`, it goes back to its owner (`CAbilityMove.cs:645-694`).
- *Modifier deck.* A summon draws from its owner's, on its own turn and when commanded (`GameState.cs:835-843`).
- *An attack on several targets* is made one target at a time unless the card says otherwise. This is the default for an attack on a card, commanded ones included; a sub-ability or merged ability is the other way round (`ScenarioRuleLibrary.YML/AbilityData.cs:806`; commands are read at lines 6675-6695). The targets go in the order the game holds them (`CAbilityAttack.cs:1468-1528`). Retaliate comes after each (lines 1613-1665), and the next target is attacked only if the attacker lives (line 1820).
  - An attack marked `MultiPassAttack: False` attacks every target first and takes the retaliates together (lines 1754-1783). Lash Out's top, Forceful Swipe and Booming Proclamation are marked so.
  - A dead summon is taken off the board (`GameState.cs:1572-1575`), so nothing later in the turn can use it. A player can lose cards instead of taking damage, and carry on.
- *Retaliate against a push or pull attack* is checked after the target moves, from where it ends up (`CAbilityAttack.cs:1623-1630` and `:1777-1782`; `CAbilityPush.cs:622-628`; `CAbilityPull.cs:542-547`). When the target can't be moved at all, it is checked from where it stands (`CAbilityPush.cs:259-282`).
- *Pushing* (`CAbilityPush.GetPushTiles`, `CAbilityPush.cs:874-944`).
  - Each hex is strictly farther from the pusher, counted along the path with blocked hexes ignored.
  - Closed doors, blocked hexes and obstacles stop it, unless the pushed figure flies.
  - It may pass through figures allied with it but not through others, and it ends on an empty hex.
  - It may go any distance up to the number. The player picks the end hex and the way there (lines 391-468). An ability can be skipped (`CAbility.cs:313`; nothing in `CAbilityPush` turns that off). Immune and Immovable figures can't be pushed (lines 229-255).
  - A pull is the same, each hex strictly nearer (`CAbilityPull.cs:790-841`).
- *Every trap and hazard on the way goes off* (`CAbilityPush.cs:532-592`), and the way ends at the first that would kill (lines 425-450).
  - *A trap* does nothing to a flyer (`CObjectTrap.cs:240-245`). Otherwise its conditions go on, then its damage, with no shield (lines 258-287). The damage is the trap's own when it has one, and the scenario level's `TrapDamage` when not (lines 195-199). Some traps also hit the figures around them (lines 300-342). A trap that has gone off is used up (`CObjectProp.cs:376-382`).
  - *Hazardous terrain* does the level's `HazardousTerrainDamage`, with no shield, to anything that neither flies nor ignores it, and it stays (`CObjectHazardousTerrain.cs:57` and `:82-116`).
  - *By level:* the table's entry is the scenario level (`ScenarioManager.cs:120`). In `Campaign/Headquarters/Headquarters.yml` (lines 163-165), `TrapDamage` is 2 to 9 and `HazardousTerrainDamage` is 1, 1, 2, 2, 3, 3, 4, 4 for levels 0 to 7. Guildmaster's file has the same figures. At level 6 they are 8 and 4.

**What the journals show.**
- A summon's own turn is logged with the actor type `HeroSummon`, and a commanded action with `Player`, both under the summon's class. The 12 journals hold 143 summon turns with a move or an attack: the Bear 60, the Thorn Shooter 38, the Nail Sphere 20, the Swamp Lizard 8, the Shadow Wolf 6, the Healing Sprite and the Iron Beast 4 each, and the Void Eater 3.
- In round 1 of the 2026-11-25 journal the Bear took its own turn just before the Beast Tyrant: it moved, attacked and took retaliate.
- The snapshot line holds the scenario level (`StateSnapshot.cs:40`; 6 in the 2026-11-25 journal), but `JournalReader` drops that line's contents (`JournalReader.cs:99`).
- The map line gives only a prop's kind, such as `Trap`, not what a trap does (`MapSnapshot.cs:139-150`). The maps in `captures/raw` have traps and no hazardous terrain.

**The party's pushes** (the 2026-11-25 party; none of its cards pulls). Soothsinger: Provoke Terror (369, bottom: an attack with Push 3), Booming Proclamation (371, top: an attack on all with Push 2). Beast Tyrant: Forceful Swipe (485, bottom: the Bear moves and pushes one), Lash Out (502, bottom: it moves and pushes all adjacent), Jaws of Death (504, bottom: its first attack pushes 3); the Wind Totem that Storm Sigil's top (500) summons pushes with its own attack. Summoner: only Biting Wind (240), and only with an element.

**Decisions.**
1. *Your summons' turns are played before yours, with the monsters' AI and the sides swapped.* The game moves them with the same code, and our copy of it is already checked against the monsters.
2. *What a summon's turn may kill is counted by chance.* A monster it may kill stays on the board, and every later attack on it counts for the chance it is still alive.
   - Within a turn, today's rule takes a monster off when it is more likely dead than not. Here that would give your attack nothing when the Bear kills 65 times in 100 (its Attack 2 against 2 health with a starting modifier deck), and everything at 49.
   - Searching both outcomes would double the work, and with Step 2's two leads make it four times.
   - What this gives up: you pick your target after seeing what the summon did, so a turn that can change target is worth a little more than counted.
3. *Other characters' summons only take targets away.* Their damage isn't yours, and at a card choice it isn't known whether they act before you. The chance comes from their owner's hand.
4. *Retaliate death is tracked for summons only.* A summon can't pay to stay alive, so what it does after taking retaliate counts for the chance it is still there. A character can lose a card instead and keep attacking, so its attacks stay counted in full, and Step 3 charges the card (D1).
5. *A command offers several plays,* the best `K` that leave the board differently, not just the best one now. Every play of one half against every play of the other is too large to search. `K` is measured.
6. *The way a push takes is yours.* For each hex it can end on, the advisor takes the way with the most trap and hazard damage. Each end hex is a choice, and so is not pushing.
7. *A monster is told apart by who it is, not by where it stands,* because pushes move monsters. Today it is told apart by its tile ("the search never moves one", `MonsterReply.cs:70-71`).

**How it is priced.** `p` is the chance a monster is dead before you act, `q` the chance another character's summon acts before you, `k` the chance that summon kills the monster, `a` the chance your summon is still there, `h` the monster's health, `D` an attack's damage after Shield (over the modifier draw), and `T` the trap and hazard damage on a push's way.

| What | Worth | Goes into |
|---|---|---|
| Your summon's turn | As a commanded move and attack at its stats, with your modifier deck and its on-attack condition. Where the AI's plays tie, each counts equally | damage, kills, healing; its retaliate in damage still to take |
| A monster your summon's turn may kill (`p`) | Every later attack on it: damage and kill chance × `(1 − p)`, against the health it has if it lived. Its share of the monsters' reply × `(1 − p)` | damage, kills, damage still to take |
| Another character's summon that may act first and kill it | The same, as `p = q × k`, and nothing else | the same |
| Several of those on one monster | The chances of living multiply | the same |
| `q` at a card choice | The share of the owner's hand with an initiative below your lead, an equal one counting half. 0.5 when the hand isn't listed | |
| `q` in a turn | 1 when the owner's initiative (§3i decision 10) is below yours and the summon hasn't had its turn, and 0 otherwise | |
| Retaliate on your summon | Each target that survives, within its retaliate range, adds its Retaliate to what the summon has taken, with its chance of surviving. `a` is the chance the total stays below the summon's health. It is updated after each target, or after the whole attack when it is marked `MultiPassAttack: False` | damage still to take |
| What your summon does after that | Damage, kill chance, healing and shield × `a`. A condition goes on only when `a` is above 0.5. Its share of the reply × `a` | all |
| An attack that then pushes through `T` | Kill chance `P(D ≥ h − T)`; damage `E[min(D, h)] + E[min(T, max(h − D, 0))]` | damage, kills |
| A push alone through `T` | Damage `min(T, h)`; a kill when `T ≥ h` | damage, kills |
| Retaliate on an attack that pushes or pulls | From where the target ends, × the chance it survives both the attack and the way | damage still to take |

**Build plan.** Tests first, as everywhere. Each item names its tests.

Part A, summons' turns and retaliate death:
- **A1.** *What a summon does on its turn* (new, `Advisor/Summons/SummonTurn.cs`).
  - From the export's summon: a move (`Move`, `Flying`), an attack on one target (`Attack`, `Range`, `OnAttackCondition`), then its `SpecialAbilities`.
  - An `AttackOverride` (the Wind Totem's push), a `MoveOverride`, a stat based on X, and a special ability the legal plays can't read are not played out. They are named in "Effects not counted".
  - Tests: on the real export, every summon gives a turn or names what it leaves out. The Bear moves 3 and attacks for 2 in melee. The Void Eater attacks for 2 at range 2 and curses.
- **A2.** *The monsters' AI for a summon.* `SituationBuilder` takes the side that is acting. The summon acts, the enemy monsters (not Invisible ones) are its targets, and every other figure stands as its ally.
  - For the focus tie-break, a monster's initiative is that of its class's drawn card, or the median of the cards its deck may still draw.
  - Muddle sets `MonsterAction.Muddled`. With no focus it stays; the house rule's return to the owner isn't played.
  - Tests: a summon next to a monster attacks without moving. A ranged one steps back from an adjacent monster. Of two equally near monsters, the one with the lower initiative is the focus. With no way to any monster, it stays.
- **A3.** *Checked against the game before it is used.* `GhCoach.Host agree` also takes summon turns. Each is predicted from the live line before it, and agrees when the end hex is among the predicted ones and the monster attacked is among the predicted targets. Every miss is printed. Go on when the rate is at least the monsters' on the same journals, or every miss is explained.
  - Test: a real-journal test over `captures/raw`, skipped without them.
- **A4.** *Monsters that may be dead.* `Casualty` gets `TakenBefore`, the chance a summon's turn killed it before you.
  - `HypotheticalBoard` keeps such a monster on the board unless the kill is certain, at the health it has if it lived: its health less the expected damage when it survives, never below 1.
  - Every later attack on it counts × `(1 − TakenBefore)`, and puts a condition on only when `TakenBefore` is 0.5 or below. The casualty weighing there is today counts its share of the reply.
  - The plays of your own two halves keep today's likelier-case rule.
  - Tests: with 2 health and `p = 0.65`, a later Attack 4 that always kills counts 0.35 kills and 0.7 damage, and the reply counts the monster 0.35. With `p = 1` it is off the board. A test pins today's rule for your own plays.
- **A5.** *Summons that may be gone.* `TurnState` keeps, for each summon, the chances of each total of retaliate it may have taken, and so `a`. A summon's `PlayValue` is scaled by `a`, and a command doesn't pick a summon at 0.
  - An attack is resolved as the game does it. By default each target counts at the `a` the ones before it leave. With `MultiPassAttack: False` they all count at the same `a`, and the retaliates are added after. `CardEffects` reads the mark, with the game's default. (Today only `LegalPlays` reads it: it leaves an attack that writes `True` as printed, `LegalPlays.cs:64-68`. Only card 061 does, and that stays.)
  - Where you pick the targets, the advisor takes those that can't retaliate first, then the likeliest kill. First trace whether you also set the order when the card takes every target. Where you don't, use the game's order.
  - Tests:
    - A summon on 4 takes Retaliate 3 in two abilities in turn, each from a target that survives 85 times in 100: what it does third counts 0.2775.
    - A summon on 3 attacks two sure survivors with Retaliate 3: the second target counts nothing. With `MultiPassAttack: False` both count in full.
    - With one target that retaliates and one that doesn't, the one that doesn't is attacked first, and both count in full.
    - A summon on 3 that attacks a sure survivor with Retaliate 3 is at 0, and a later command doesn't pick it.
    - Its share of the reply is × `a`.
- **A6.** *Your summons' turns, before yours* (new, `Advisor/Summons/OpeningSummons.cs`).
  - It plays your summons that weren't summoned this round (the round-1 companion counts), in the live line's order, each on the board the ones before it leave.
  - A Wound ticks first. With Stun or Sleep there is no turn, with Immobilize no move, and with Disarm no attack.
  - Where the AI's plays tie, each target counts for its share of them. The board takes the end hex most of them have (the lowest hex index on a tie).
  - It gives the state every pair of a card choice starts from, with the summons' plays for the figures and the steps. It is made once for each starting board (one solver run a summon), not once a pair.
  - *At a card choice* the starting board is today's. With Step 2 it is each lead's opening board, after the monsters that act first. A summon doesn't act if its share of the damage taken before the turn reaches its health.
  - *In a turn* it plays only a summon that wasn't summoned this round, while neither it nor its owner has started an ability this round.
  - The figures and the score include these turns.
  - Tests:
    - Your first example on a made-up board: Energizing Strike's command counts the monster on 2 health at the chance it lived, and can't reach the other.
    - Your second: a top melee attack that reaches only the monster on 2 health, with Patch Fur's bottom, ranks below a pair whose top attack reaches the other.
    - A summon made this round doesn't act, and `F10` during the owner's turn doesn't play its turn again.
    - On the 2026-11-25 journal's round-1 board, the Bear's turn comes before the Beast Tyrant's.
- **A7.** *Other characters' summons*, applied before A6, since a character that acts before you brings its summons before yours.
  - Each that wasn't summoned this round, hasn't had its turn and has `q` above 0 takes its turn on the starting board. Each monster it attacks gets `TakenBefore` from `q × k`.
  - It gives no figures and takes no retaliate, and nothing on the board moves for it.
  - Tests: 3 of 6 cards below your lead give `q = 0.5`, and an equal one counts half. A hand that isn't listed gives 0.5. In a turn, an owner with a lower initiative whose summon hasn't acted gives 1, and one that has acted gives 0.
- **A8.** *Text.*
  - A step before your first half for each of your summons: "Your Bear acts first: moves to (4,6) and attacks the Hound at (4,5), killing it 65% of the time."
  - When another summon may kill a monster you attack, the step says so: "the Void Eater may kill it first (30%)".
  - `F10` during your own summon's turn says "Your Bear is taking its turn. Ask again on your turn." Today's "a summon plays inside its owner's turn" (`LiveAdvisor.cs:75`) is wrong.
  - `advise` prints the steps. There is no wire change.
  - Tests: `PlayText` for both lines; `LiveAdvisorTests` for the message.

Then §3i Step 2, items 8 to 14, with A6 on each lead's opening board.

Part B, look-ahead for commands:
- **B1.** *Measure first.* On the turns and card choices of the 12 journals, count for each command how many of the summon's plays differ (end hex, targets, heals, shields, cures, conditions): the median, p95 and the most, and what pricing them costs. Choose `K` from that, starting at 8, and write it down.
- **B2.** *The survey counts what the commands do.* A lead's total (`TurnSearch.cs:115-126`) adds what both halves' commanded plays are worth, each priced on the state it is made from. A second half with a command is played through (`Advance`) to price it.
  - Today's leads, ranked without the commands, are weighed too, so no turn comes out worse than today's.
- **B3.** *The ways a command can go.* `GreedyTurn.Commanded` takes the commanded plays to make when it is given them.
  - `CommandChoices` gives up to `K` ways a half's commands can go: for each command, the `K` best plays that differ, for each summon it may pick. With several commands or summons, the `K` best totals are kept after each one.
  - The survey makes a lead for each way, today's greedy way among them. `EffectKey` includes what the commands do.
  - Tests:
    - A command (Move 3, Attack 2) can attack monster A from two hexes, one of them next to monster B. The other half commands a melee Attack 4 with no move. The search takes the hex next to B.
    - With two summons and a command that picks one, both are weighed.
    - With no time budget, no recorded turn's top score is below today's.

Part C, pushes and pulls:
- **C1.** *Read them:* an attack's push or pull (inline or not), and a push or pull on its own (amount, range, targets, filter), on cards and in commands. Pushes from an element, a modifier card or an ongoing bonus stay unmodelled, and are named.
  - Tests: 485 (a command: Push 2 on one), 502 (move, then Push 2 on all adjacent), 504 (an attack with Push 3), 369 and 371 (inline pushes on each target). On the real export, every push or pull ability is read or named.
- **C2.** *Where a push can end* (new, `Advisor/PushHexes.cs`): the game's `GetPushTiles` and `GetPullTiles`.
  - For each end hex it keeps the way with the most trap and hazard damage. A way stops at the first trap or hazard that would kill.
  - A monster immune to it (the stat card's immunities) or Immovable isn't moved.
  - Tests: each step is farther (nearer for a pull). A figure passes its own side but can't end on it, and can't pass a party figure. Walls, obstacles and closed doors stop it, except that a flyer passes obstacles. Between two ways, the one through the trap is taken.
  - On the real journals, every push or pull the party made, read from the live lines before and after it, ends on a hex this allows. Misses are printed.
- **C3.** *Trap and hazard damage.*
  - `JournalReader` keeps the snapshot's scenario level; without one, the monsters' level is used. `RulesDatabase` reads `TrapDamage` and `HazardousTerrainDamage` from the played mode's `Headquarters.yml`.
  - A flying monster sets off neither. On the advisor's board a trap is used up and a hazard stays (`TerrainHotCoals` and `TerrainThorns`, `BoardGrid.DamagingProps`). No shield counts.
  - Tests: at level 6 a trap does 8 and a hazard 4. A flyer passes and the trap stays. A used trap does nothing to the next push. Any trap damage the journals record matches; say how many there were.
- **C4.** *The map line says what each trap does* (plugin). `MapSnapshot` adds an optional entry to each trap: its damage (`GetTrapDamage`), its conditions and its adjacent range.
  - The engine uses the damage and the conditions, which go on a monster that lives. What a trap does to the figures around it is named as not counted. A journal without the entry is read as before, with the level's damage.
  - It reaches your game only with a new installer, built when you ask.
  - Tests: `MapSnapshot` writes it, and `BoardMap` reads a trap with and without it.
  - **Moved on 2026-11-28 into the one plugin change, §3m P6 of [phase-3-completion-plan.md](phase-3-completion-plan.md).** Part C doesn't wait for it: without the entry, the level's damage is used, as above.
- **C5.** *Monsters keep their identity.* `BoardFigure` gets an `Id`, set as the live line is read: its guid, or its class and tile in that line. `MonsterReply.KeyOf` returns it and the forecast's shares carry it, so conditions, casualties and having acted follow a monster that moves. This replaces "a moved monster's key is its new tile" (§3i item 11).
  - Tests: a pushed monster keeps its Stun, its casualty and having acted, and the reply on the new board still names it.
- **C6.** *Plays and values.*
  - `LegalPlays` gives an attack with a push or pull every end hex for each target, and the choice not to push.
  - A push on several targets (Lash Out's bottom) is made one at a time, since each leaves the next its hexes. The `K` best orders and hexes are kept (B3's `K`).
  - A play records where each monster went. `HypotheticalBoard` moves them and takes off used traps, so later abilities, the monsters' reply and next round see the new board.
  - `EffectKey` includes where the monsters end, so Part B keeps the push that sets up a later attack.
  - Retaliate is checked from where the target ends, which replaces §3i item 4 for these attacks.
  - Tests:
    - Jaws of Death pushes a monster next to another so that Lash Out hits both, and the search takes that push.
    - A push into a trap kills as the table says.
    - Pushing a Retaliate 3, range 1 monster away from an adjacent attacker costs nothing.
    - Provoke Terror's push through a hazard adds its damage.
- **C7.** *Text.* A step reads "attacks the Hound at (4,5) and pushes it to (4,3) through a trap (8)". When traps do any of the damage, the sentence says how much. There is no wire change.
  - Tests: `PlayText` and `PlayWhy`.

Added to §3i Step 3:
- **D1.** *A retaliate that would exhaust a character costs a card.* The chance that the retaliate a character takes brings it to 0, times the price of one lost card (item 16), comes off the score.
  - Tests: on 3 health, Retaliate 3 from a sure survivor is charged one card; on 4 health, nothing.

**Measured before each part ships**, as in §3i, on the 12 journals, against a build made just before the part:
- Every test is green, the real-export filter test passes, and there are no errors.
- Times, as the app runs them, each moment's median over several runs:
  - A: the p95 of turns, card choices and Ask moments stays within 10%.
  - B and C search more. The p95 of turns, card choices and Ask moments stays at or under 3 s. Report the pairs cut short before and after, and lower `K` before raising any budget.
- Top turns changed, with the six largest, and selection agreement per class, as in §3i.
- A: A3's agreement for summon turns; the Bear's turns in rounds 1 and 2 of the 2026-11-25 journal, predicted and as played; the Beast Tyrant's advice for both rounds.
- B: B1's counts, and the 2026-11-25 round-2 Beast Tyrant turn.
- C: C2's journal check, and the same turn with its push played out.
- Ship only if the printed cases read as right.

**What it leaves out.**
- Choosing your target after seeing what your summon did (decision 2), and planning the second half again after the first.
- A monster a summon has probably killed still blocks its hex.
- What other characters do on their own turns before yours, and where their summons go.
- Where the AI's plays tie, only one of the boards is kept.
- A summon killed by retaliate is not charged for what it would have done in later rounds. Summons have no price yet (§3i, "Later").
- A summon's own Shield and Retaliate against monsters are read as today.
- Pushes from elements, modifier cards and ongoing bonuses, the Wind Totem's own attack, and what a trap does to the figures around it.

**Part A, as built (2026-11-26; in the installer of 2026-11-28).** It follows A1 to A8, with these differences:
- *A1.* A summon's attack carries its Pierce. A summon with no Move stays where it is, and one with no Attack makes none.
- *A2.* Invisible and sleeping monsters, and neutral ones, stand in a summon's way as obstacles would.
- *An obstacle fix, found while checking A3.* A hex the map marks as blocked is an obstacle, because scenery over several hexes has the Obstacle prop on only one of them. A ranged area attack is in range when any hex of its area in sight is, an obstacle included, as the game has it (`CAreaEffect.cs:228-246`). The build before this fix advised moving onto an obstacle in 6 of 148 top turns. Measured on its own, the fix changed 8 top turns, 1 of 168 card choices and 1 of 60 Ask moments. Your pairs' mean place went from 6.07 to 6.12 (7 better, 2 worse, 158 the same).
- *A3.* On the 12 journals, 112 of 129 summon turns agreed (86.8%), against 181 of 208 monster turns (87.0%). All 17 misses were explained: 13 were Song of Speed's extra move (8 also needed its extra range), 3 were the `FrosthavenSummonFocus` return to the owner, and 1 depended on monster cards that are hidden until those monsters act. The fixes below play both out, and 127 of 129 agree.
- *A5, the order of targets.* Where you pick them, those that can't retaliate come first, then the likeliest kill. A card that takes every target uses the game's order (`GameState.ActorListOnly`: nearest by walking distance, then initiative, then tile).
- *A5, a retaliate that kills* (found by measuring). The summon's share of the reply is × `a` as designed, except for damage beyond its health, which still counts for the chance retaliate killed it: `a × R + k × max(0, R − h)`.
  - `R` is what comes to the summon after shields, `k` the chance retaliate killed it, and `h` the lower of its health at the start of the turn and its health on the board.
  - Without this, dying removed damage the summon never had to lose. In 13808's round 12 the Bear had 4 health and 8.6 damage coming, so letting a Guard's retaliate kill it removed all 8.6, and that became the best turn. Now dying to retaliate never leaves less to take than not attacking, and that turn picks the same play as before.
  - A Wound that kills a summon is not retaliate, and is unchanged.
  - *Replaced on 2026-11-27 by the health cap (below), which §3k's finer rule replaced in turn.*
- *A6.* A round with the same number in an earlier scenario of the journal no longer counts as started.
- *A7, the monsters' reply.* The design also takes another summon's kill off the monsters' share (`× (1 − p)`). That rewards a late lead for a kill that happens whatever you do, even when you do nothing. As built, their kill lowers only your damage, kills and conditions. The reply is worked out as if their summons weren't there: each monster counts for the chance it is alive, given that theirs didn't kill it. So your kill, or your summon's, saves what it would without them. A first version also stopped your own kill reducing a monster's reply when theirs might take it first: on 36792's round 3, that raised the damage still to take for your Plagueherald's pair, which leads late, from 0.22 to 1.96.
- *The card that leads* (A7's `q` in a turn). The live line lists the card chosen to lead first, and it isn't always the lower one. On the 12 journals, none of 239 pairs of players acting one after the other was out of order by the first card, while 12 were by the lower card. 20 of 193 turns led with the higher card. §3i's decision 10 and "What the journal shows" are corrected above. `FigureInitiative.OfPlayer` already read the first card.

**Fixed after Part A (2026-11-27; in the installer of 2026-11-28).**
- *Song of Speed* (card 350). Every ally of the singer, summons included but not the singer, gets +1 on a move and +1 on a ranged attack's range while it is up. It applies to your cards, commanded actions and summons' own turns.
- *The return to the owner* (this replaces A2's "isn't played"). With `FrosthavenSummonFocus` on, a summon with no focus moves back toward its owner, and the step says you can skip its move to keep it where it is. The advisor assumes you take the return. On the 12 journals, 4 turns offered a return that would have moved the summon: you took 3 and skipped 1.
- *A replayed round.* When the game reloads a round's autosave, everything from the first try is dropped: summons that had acted, monster cards drawn, modifier draws, active cards and the totals. This is done where the journal is read, so the turn advice, card choice, `F10`, the stats and the threat figures all follow. On the 12 journals, two rounds were replayed (13808 round 10 and 23744 round 2). A replay is recognised when card selection comes back for a round whose turns had started.
- *Agreement.* 127 of 129 summon turns agree. One of the two misses is the turn where you skipped the return. The other depends on monster cards that are hidden until those monsters act.

**Measured for the fixes,** against Part A as first built:
- All 2,495 tests ran: 2,490 passed and 5 were skipped. There are no errors on the 12 journals.
- 4 of 148 top turns, 3 of 168 card choices and 4 of 60 Ask moments changed. All 11 are from rounds with Song of Speed up. The largest change: in the first journal's round 8, the Plagueherald now reaches 5 Oozes (7.75 damage) where it advised skipping the attack.
- Your pairs (167 compared): mean place 6.14 → 6.16, top three 98 → 99, 3 better, 4 worse and 160 the same.
- *Times,* each moment's median over five alternating runs: the p95 of turns went from 167 to 165 ms, of card choices from 506 to 490 ms, and of Ask moments from 171 to 188 ms. All are within 10%. The medians are unchanged.

**Limits found.**
- The next round's reply doesn't weigh a summon's retaliate wear. Two summons of one class share an average, and wear doesn't scale a curse's share of a monster's damage.
- As before Part A, the forecast can put more damage on a living summon than its health, and shields and heals on it are valued against all of it. The health cap (below) changes this.
- Card choice still has you act before every monster. So in round 1 of the 2026-11-25 journal the Bear moves toward Hounds that in your game had already come to it. §3i Step 2 fixes this.

**Measured** against a build made just before Part A, with the obstacle fix in:
- All 2,465 tests ran: 2,460 passed and 5 were skipped. Line coverage of Part A's files is 92% to 100%. There are no errors on the 12 journals (148 turns, 168 card choices, 60 Ask moments).
- *Times,* each moment's median over five alternating runs: the p95 of turns went from 195 to 182 ms, of card choices from 574 to 599 ms (+4%), and of Ask moments from 189 to 193 ms. All are within 10%. Without journal 1712's first round, which includes the runtime's warm-up, card choices went from 513 to 494 ms.
- *Top turns:* 7 of 148 changed, all the Beast Tyrant's, and only in the order of an attack's targets. No top score changed. *Card choices:* the top pair changed in 22 of 168. *Ask moments:* some character's top play changed in 9 of 60.
- *Your pairs* (167 compared; tied pairs at their shared middle place):

| Class | n | Mean place | First or tied | Top three | Better / worse / same |
|---|---|---|---|---|---|
| Beast Tyrant | 40 | 6.38 → 6.16 | 13 → 12 | 22 → 21 | 9 / 11 / 20 |
| Plagueherald | 47 | 8.60 → 8.60 | 14 → 14 | 19 → 19 | 4 / 4 / 39 |
| Soothsinger | 41 | 4.40 → 4.32 | 21 → 21 | 28 → 27 | 3 / 1 / 37 |
| Summoner | 39 | 4.68 → 5.08 | 27 → 25 | 32 → 31 | 3 / 5 / 31 |
| All | 167 | 6.12 → 6.14 | 75 → 72 | 101 → 98 | 19 / 21 / 127 |

- *The largest drops* read as right, given that card choice has you act first:
  - 13808 round 2, Summoner (3.5th → 13.5th): the Thorn Shooter's turn is predicted exactly as played. It damages the Drake first, so the command on that Drake adds little. The other half of your pair summoned Nail Spheres, which the advisor doesn't price.
  - 2026-11-25 round 2, Summoner (1st → 7th): the Void Eater is played before you. In your game it acted after every Hound was dead, since you took late initiatives (§3i Step 2).
  - 36792 round 3, Plagueherald (2nd → 7th): your pair leads later, so the Bear, the Thorn Shooter and the Void Eater are more likely to take the Bandit Archers first.
  - 2026-11-25 round 1, Beast Tyrant (6.5th → 11th): the Bear moves before the Hounds do (§3i Step 2).
- *The largest gains* (29868 round 1, 40.5th → 23rd, and the map journal's round 2, 13.5th → 3rd, both Beast Tyrant) read as right too. The Bear's own turn brings it within reach of the commands, which before found nothing to hit.
- *The Bear in the 2026-11-25 journal.*
  - Round 1: at card choice the Bear moves to (6,4). As played, the Hounds came to it first; it then healed and attacked from (3,5), taking 3 retaliate.
  - Round 2: predicted from (3,5) to attack the Hound Elite at (4,5) or (3,4), taking retaliate if the target survives. As played, it attacked the one at (4,5), didn't kill it and took 3.
  - Predicted from the board just before each turn, all 3 summon turns in that journal agree, the Bear's 2 among them.
- *The Beast Tyrant's advice there.* Round 1: Energizing Strike and Patch Fur come first; your pair is 14th of 45. Round 2: Blood Hunger and Lash Out come first; your Lash Out and Jaws of Death are 3rd of 21, 0.9 behind.

**The health cap (2026-11-27, after §3i Step 2; built and measured; replaced the same day by the finer rule in §3k, never in an installer).** It was recommended with Part A's departures: stop a summon's forecast damage at its health, which would make A5 as designed work without its retaliate exception.
- *The rule* replaces the retaliate exception. A summon takes no more of the forecast than the health it has left: its health on the board, less what retaliate has taken (`SummonWear.Takes`). When the line doesn't give its health, nothing caps it. Of two summons of one class, each gets half the class's damage and has its own cap.
- *Heals this turn.* A summon's retaliate charge includes health healed this turn. Otherwise healing it and then losing it to retaliate would look like a saving.
- *Greedy choices.* Weighing a heal on a summon now asks the forecast, so that a heal on a doomed summon doesn't beat a useful one.
- *Next round.* Both sides of every comparison use the health the summon had when you asked, with no wear. Using the health after the turn would charge a heal for next round, or credit a retaliate death with saving next round's damage.
- *Card choice.* A summon that the damage before your lead takes all of is kept on 1 on the board, with nothing left to take (`SummonWear.Spent`). Otherwise a late lead was charged up to 1 extra damage.
- *Ties.* Help on a doomed summon is worth 0, so it tied with skipping it, and "skip the heal" won. Now, in a tie, help that does something is given rather than skipped: a heal that restores health or cures, or a shield. Its amount and its target don't count. A first version that preferred the most health took a cure from the Soothsinger in the 2026-11-25 journal, to heal the Bear twice.

*Measured* against the Step 2 build:
- All 2,586 tests ran in Release: 2,581 passed and 5 were skipped. In Debug, the card-choice timing check fails when the whole suite runs in parallel (p95 3,121 to 3,544 ms, five runs). Run alone it passes (2,009 to 2,738 ms). The last full Debug run before the cap passed it.
- *Times,* each moment's median over five alternating Release runs, on the final code: the p95 of turns went from 172 to 173 ms, of card choices from 1,437 to 1,552 ms, and of Ask moments from 278 to 283 ms. Over four such measurements, taken as the cap was fixed, the card-choice p95 averaged 1,487 ms before and 1,489 ms after.
- 5 of 148 top turns, 5 of 168 card choices and 1 of 60 Ask moments changed.
- *Your pairs* (167 compared): mean place 5.89 → 5.94, first or tied 64 → 64, top three 95 → 95; 5 better, 7 worse and 155 the same.

*What the changed cases show.*
- Some read as right. In 1712 round 2, the Plagueherald no longer moves where it would take 8.8 damage on 11 health. In 1712 round 4, the Summoner retreats instead of moving into 13 damage on 8 health.
- Two card choices changed by 0.01 or only in the order of tied pairs. Shield songs, heals and cures on doomed summons lost value, mostly for next round.
- **A bias that does not read as right:** the cap drops all damage beyond a summon's health. In the game only the overflow of the attack that kills it is lost, and later attacks turn to someone else in reach. So a tile that draws fire onto a weak summon is overrated. In 13808 round 9 the Bear has 1 health, and the Summoner now moves to (8,5). The monsters' total there is 14.00 against 13.25 at (9,4), but 7 of it falls on the Bear, so only 8.00 is counted against 10.75. In 1712 round 4, 26 damage counts as 17 once the Summoner is out of reach. These figures come from a check that leaves out your summons' own turns.
- A retaliate song still counts every attack on a summon, even those that would come after it died, while the cap drops their damage. This tilts the advice toward retaliate songs over shields. In 1712 round 3 the Soothsinger's pair changed to the retaliate song.

*Recommendation: go back to Part A's rule before the next installer.* While someone else is in reach, its error is at most about one attack's overflow for each summon that dies. The cap's error grows with how much fire falls on a weak summon. When no one else is in reach, the overflow really is lost, and there the cap is right.

*What you chose (2026-11-27):* the finer rule, which drops only the killing attack's overflow. It is designed and built in §3k.

**Part B, as built (2026-11-28; not in an installer).** It follows B1 to B3.

*B1, counted* on the recorded turns and card choices of the saved journals. Report only: `CommandPlaysRealTests`, run with `GHCOACH_BENCHMARKS` set.
- There were 529 commands. 176 had no summon to pick and 15 had more than one. No half has two commands.
- For the 371 pairs of a command and a summon it can pick:

| | Median | p95 | Most |
|---|---|---|---|
| Legal plays | 4 | 110 | 549 |
| Plays that differ | 3 | 35 | 164 |
| Of them, tied at the best (damage + healing − retaliate) | 1 | 14 | 30 |
| Milliseconds to price them | 0.13 | 4.3 | 65 |

- At most 8 differ in 70% of pairs. The ties at the best fit within 8 in 85%, and within 16 in 96%. The most are the Bear's with Rampage (496): 1 to 164, median 22.

*`K` stays 8* (`CommandChoices.Kept`). On the two slowest card choices, with no time limit, from an instrumented copy:

| | 1712 round 1 | 13808 round 1 |
|---|---|---|
| No look-ahead | 10.1 s, best −22.23 | 10.6 s, best −2.17 |
| `K` = 4 | 12.3 s, best −20.92 | 15.8 s, best −1.03 |
| `K` = 8 | 12.4 s, best −20.92 | 16.2 s, best −0.38 |
| `K` = 16 | 12.5 s, best −20.92 | 16.7 s, best −0.38 |

- With 4, one of the two loses part of its gain, and little time is saved. 16 finds nothing more on either.
- The added time goes into listing the ways and playing second halves through. Weighing the extra turns costs about nothing.
- *Tried, not built:* sharing a second half's command pricing between first halves that differ only in where your character ends. It saved 7% and 11% on those two card choices, and all 90 pairs' results were the same. It isn't exact: it notices your new hex blocking the best summon play, but not your old hex opening a better one.

*Where it departs from the design:*
- *B3's last test.* The design: "With no time budget, no recorded turn's top score is below today's." As built, this is checked by comparing every recorded turn and card choice with the build made just before Part B: none is lower. A unit test would need the old search kept in the code.
- *Plays worth the same.* The design doesn't say which of a summon's tied plays to keep. As built: the one giving the most help, then the one ending next to the most enemies (what a command after it can use), then staying put.
- *Which ways are kept.* The design: "With several commands or summons, the `K` best totals are kept after each one." As built, the best way of each choice of summons is kept first, then the best totals. With the plain `K` best, one summon with 8 or more tied plays would push every play of the other summon out, which breaks the design's own test, "both are weighed".
- *Which boards are weighed.* Among leads that tie, those that count the commands are also ordered by how far from the enemies their summons end. Today's leads are weighed as before, so no turn comes out worse.
- *Telling the ways apart.* The design: "`EffectKey` includes what the commands do." As built, `EffectKey` is unchanged, and ways are told apart by the board they leave (`BoardKey`), which holds what the commands did.
- *Structure.* The survey is now a small class (`TurnSearch`'s `Surveyor`). It gives the same results: every turn is identical, and 4 card choices differ only in the order of exactly tied halves or heal targets.

*Limit:* a command in the second half still takes the best play at that moment. So a pure move made only for safety there isn't looked for; on a tie the summon stays put.

*Measured* against the build made just before Part B.
- *With no time limit,* no turn or card choice scores lower. 8 of 148 turns and 16 of 168 card choices score higher. All turns are complete, and no card pair is cut short.
- The top turn changed in 11 of 148 (8 Beast Tyrant, 3 Summoner), the top pair in 7 of 168 card choices, and some character's top play in 4 of 60 Ask moments.
- *Your pairs* (167 compared; tied pairs at their shared middle place):

| Class | n | Mean place | First or tied | Top three | Better / worse / same |
|---|---|---|---|---|---|
| Beast Tyrant | 40 | 5.79 → 5.89 | 12 → 12 | 21 → 22 | 5 / 11 / 24 |
| Plagueherald | 47 | 7.78 → 7.78 | 13 → 13 | 20 → 20 | 0 / 0 / 47 |
| Soothsinger | 41 | 4.23 → 4.23 | 19 → 19 | 26 → 26 | 0 / 0 / 41 |
| Summoner | 39 | 5.78 → 5.88 | 20 → 20 | 25 → 25 | 0 / 1 / 38 |
| All | 167 | 5.96 → 6.01 | 64 → 64 | 92 → 93 | 5 / 12 / 150 |

- *Times,* each moment's median over five alternating Release runs, as the app runs them:

| | p95 before → after | Median | Slowest | Cut short by the time limit |
|---|---|---|---|---|
| Turns (148) | 257 → 257 ms | 41 → 45 ms | 452 → 730 ms | none → none |
| Card choices (168) | 2,126 → 2,676 ms | 225 → 238 ms | 5,430 → 6,250 ms | 22 moments (368 pairs) → 26 (409) |
| Ask moments (60) | 335 → 410 ms | 12 → 11 ms | 2,509 → 3,285 ms | 2 (5 pairs) → 2 (6) |

  All three p95 times are within 3 s. Nothing was left unweighed. The growth is in the Beast Tyrant's early card choices; the largest is 1712's round 1, from 2.5 s to 6.3 s, with 44 pairs cut instead of 17.
- *Tests,* the full Release run with your saved data: 2,752 tests, of which 6 were skipped and 2 failed. One was the pinned card choice below, read again and pinned again; that class's 11 tests then passed. The other was the card-choice timing check, which you accepted failing in a full run on 2026-11-28 (p95 3,604 ms, from 3,104 at §3m).
  - Run on its own, the check passed three times: p95 2,967, 2,791 and 2,831 ms (at §3m: 2,776, 2,629 and 2,775).
  - **The room left under 3 s is small, as little as 33 ms.** Part C and later steps that search more must lower a limit or search less, since the design says to lower `K` before raising any budget.
- *Coverage* of the changed files, from tests on made-up boards alone: `CommandChoices.cs` 97%, `TurnSearch.cs` 100%, `GreedyTurn.cs` 99%.

*What the changed cases show.* They read as right: each one moves or strengthens a summon so that the other card does more.
- 36792 round 3 (−14.50 → +0.13): Howling Bolts' bottom moves the Bear first, so Lash Out's top attacks two Bandit Guards. The old advice did no damage there.
- 13808 round 11 (−8.18 → −5.00) and round 8 (−0.41 → +1.26): Lash Out's bottom moves the Bear, then Energizing Strike's top attacks and strengthens it, instead of only healing.
- 1712 round 3 (−13.08 → −10.69): the move is played first, for the same damage and 2.4 less coming.
- 2026-11-25 round 1 (9.14 → 11.28): Energizing Strike strengthens the Bear before Vicious Ally's double attack.
- The map journal's round 8 (−0.75 → 0): Forceful Swipe moves the Bear out of reach.
- *Card choice,* the largest: in the 2026-11-25 journal's round 2, Blood Hunger and Lash Out (12.5) give way to Rampage and Lash Out (20.4). Rampage moves the Bear first, so Lash Out hits five Hounds instead of four (damage 23.8 → 28.4).
- The round-2 Beast Tyrant *turn* there, which the plan names, is unchanged (the same top three).
- *The pinned first card choice* of that journal (`FirstPlayCasesRealTests`, §3l L7) changed for the Beast Tyrant only. Now second and third, tied at −5.69: Lash Out with Rampage's bottom or with Jaws of Death's, which move the Bear among the Hounds so Lash Out's top reaches four of them. Your pair keeps its score (−5.94) and is 5th instead of 3rd. It reads as right, and is pinned again.

**Part C, as built (2026-11-28; not in an installer).** It follows C1 to C7, except C4, which moved to §3m P6.

*What it reads and allows.*
- *C1.* On the real export, 43 pushes and pulls on cards are read, and 16 are named as not counted: 10 come from an element, 1 from an ongoing bonus and 1 only when a condition is met; 3 are extra effects of a push (into obstacles twice, tracked when blocked once); and 1 pulls toward a hex.
- *C2* is as designed. Its journal check had nothing to check: your side made 5 pushes or pulls in journals with board snapshots, and none moved a monster.
- *C3* is as designed. All 7 traps sprung in the saved games match: the 4 map traps did 7, the level-5 figure, and the 3 that had an owner did their own 3.
- *C7.* A step reads "attack the Hound at (4,5) and push it to (4,3) through a trap (8)"; two traps read "through 2 traps (14)"; a push on its own, "push the Ooze at (3,13) to (4,12) through a trap (7)". The sentence under a play says "(8 of it from traps)". Nothing is new on the wire.

*A bug found and fixed while building C5:* the two forecast caches told boards apart without the monsters' ids. So when two monsters of one class swapped places, both boards got one key, and the second got a reply naming the first board's monster. Both keys now hold each monster's id.

*Where it departs from the design:*
- *A monster's id* (C5). The design: "its guid, or its class and tile in that line". As built, it is always the class and the tile the monster stood on when the line was read (`LiveBoard.cs:39`). Ids are only compared within one question, and every board in a question comes from one live line, where no two figures share a tile. So the guid adds nothing, and one rule also covers the older journals, which have no guids.
- *Which ways of a command are kept.* The design: "A command offers several plays, the best `K` that leave the board differently" (decision 5), and C6's "`EffectKey` includes where the monsters end, so Part B keeps the push that sets up a later attack." As first built that way, one list of 8 held every way, and each end hex of a push is a different board. When not pushing leaves the target able to retaliate, it does a little less at that moment than every push, so the pushes took all 8 places and not pushing was never weighed. On the turn this part's gate names, the 2026-11-25 round-2 Beast Tyrant turn, the best score fell from 21.11 to 14.06: Jaws of Death pushed a Hound out of retaliate's reach, so Lash Out hit four Hounds instead of five. As built, each summon and each command keeps its 8 best ways without a push **and** its 8 best with one. A new test fails without this. No turn or card choice now scores lower than before Part C.
- *"Best" for a push on several.* The design: "The `K` best orders and hexes are kept (B3's `K`)", without saying best by what. As built: the most trap and hazard damage first. Among equals it takes, in turn, the way that puts the pushed monsters farthest from the party and the way that leaves them side by side for an attack on all adjacent. Not pushing is always offered as well.
- *Asking the monsters about tied plays* (not in the design). The monsters are asked about at most 5 tied plays, to find the safest, and plays that push come after those that don't. Otherwise a push's many end hexes would fill the 5 places meant for different tiles to move to. What this gives up: a push whose only gain is a safer party is found only when fewer than 5 of the tied plays don't push.
- *A command's tied plays.* Part B's tie-break "ends next to the most enemies" counts the enemies where this play's pushes leave them. `EffectKey` tells the ways apart, but without this the push that sets up Lash Out isn't kept; a test shows it.
- *Damage after a trap* (not in the design). Once a trap or hazard has hurt a monster in a play, later hits on it in that play count only for the chance it survived. Two plain attacks on one target are still counted as before, an older double count that is left as it is.

*Speed.* Every board the advisor makes also built an `ImmutableDictionary` of which figure stands where, and C6 makes a board for every push end it offers. `FigureAt` now looks through the 10 to 20 figures instead, which took about 5% off the run's total card-choice time. That wasn't all of the cost: the push commands' extra ways take the rest.
- Beast Tyrant card choices in the 2026-11-25 game now take about 1.4 s instead of 0.7 to 1.0 s, and in round 1 more of their pairs are cut short (3 → 10, median of five runs).
- Over three runs each, the app's time limit gave the same top three pairs, with the same scores, as no limit at all, with up to 15 of 45 pairs cut.

*Limits.*
- *Fixed on 2026-12-02 (see "Traps the cards lay").* A trap placed during play does its own damage (3 in the saved games), but older journals don't say what a trap does, so Part C priced it at the level's figure (7), and "through 2 traps (14)" in 29868 round 2 was really 10. Journals from plugin 0.3.0 give each trap's damage (§3m P6); for older ones the engine now reads it from the card that laid the trap.
- A trap's damage to the figures around it is named "Trap blast" and not counted.
- Not counted, as designed: pushes from elements, modifier cards and ongoing bonuses, and the Wind Totem's own attack.
- As for any move before Part C, only the first plays with the most to show at that moment are played through to the end. So a push that wins at once could in theory hide a better turn. No saved turn or card choice shows it.

*Measured* against the build made just before Part C, on the saved journals.
- *Tests,* the full Release run with your saved data: 2,835 tests, of which 7 were skipped and 1 failed. The failure was the card-choice timing check under the full run's load (p95 3,311 ms; 3,604 at Part B, which you accepted). On its own it passed three times: p95 2,724, 2,775 and 2,920 ms (at Part B: 2,967, 2,791 and 2,831). There are no errors on the journals (148 turns, 168 card choices, 60 Ask moments).
- *Coverage* from tests on made-up boards alone. New files: `PushHexes.cs` and `GroundRules.cs` 100%, `PushChoices.cs` 92%, `ForcedMoves.cs` 88%. Changed files: `TurnSearch.cs` and `PlayWhy.cs` 100%; `GreedyTurn.cs` and `TurnState.cs` 99%; `PlayValues.cs`, `HypotheticalBoard.cs` and `LiveBoard.cs` 98% or more; `CommandChoices.cs` 97%; `SituationBuilder.cs` 96%; `LegalPlays.cs` 94%; `TurnAdvisor.cs` 84%.
- *Times,* each moment's median over five alternating Release runs, as the app runs them. All three p95s are within 3 s, and none is worse.

| | p95 before → after | Median | Slowest | Cut short by the time limit |
|---|---|---|---|---|
| Turns (148) | 234 → 220 ms | 39 → 38 ms | 635 → 641 ms | none → none |
| Card choices (168) | 2,813 → 2,746 ms | 254 → 213 ms | 5,115 → 4,947 ms | 28 moments (436 pairs) → 34 (434) |
| Ask moments (60) | 373 → 349 ms | 10 → 10 ms | 3,397 → 3,365 ms | 2 (5 pairs) → 2 (5) |

  `K` stays 8, now 8 of each kind.
- *With no time limit,* no turn or card choice scores lower. 1 turn and 8 card choices score higher. No Ask moment's top play changed.
- *Top turns:* 5 of 148 changed, all the Beast Tyrant's. In four only the words changed ("Push as printed" is now "skip the push"). The one that scores higher (the map journal's round 12, 1.20 → 1.28): Forceful Swipe moves the Bear and pushes an elite Ooze.
- *Card choice:* the top pair changed in 6 of 168, each now with a push:

| Journal, round, class | Before → after | The push |
|---|---|---|
| map, 1, Beast Tyrant | −0.04 → 2.83 | Forceful Swipe's push puts an Ooze on a trap |
| 29868, 1, Beast Tyrant | −1.47 → 8.85 | Lash Out puts both Bandit Guards on the two map traps |
| 29868, 1, Soothsinger | 0.25 → 7.57 | Provoke Terror puts a Guard on a trap |
| 29868, 2, Beast Tyrant | 8.86 → 11.60 | Lash Out puts an Archer on a trap |
| 29868, 2, Soothsinger | −0.93 → 7.43 | Provoke Terror pushes a Guard through two traps (one placed in play; see *Limits*) |
| 36792, 3, Beast Tyrant | 4.72 → 5.95 | Lash Out pushes an Archer through a trap |

  Each was checked against the map's traps and reads as right.
- *Your pairs* (167 compared; tied pairs at their shared middle place). The six that fell in the ranking score the same or higher than before; other pairs gained.

| Class | n | Mean place | First or tied | Top three | Better / worse / same |
|---|---|---|---|---|---|
| Beast Tyrant | 40 | 5.89 → 6.24 | 12 → 11 | 22 → 22 | 0 / 3 / 37 |
| Plagueherald | 47 | 7.78 → 7.78 | 13 → 13 | 20 → 20 | 0 / 0 / 47 |
| Soothsinger | 41 | 4.23 → 4.43 | 19 → 18 | 26 → 25 | 1 / 3 / 37 |
| Summoner | 39 | 5.88 → 5.88 | 20 → 20 | 25 → 25 | 0 / 0 / 39 |
| All | 167 | 6.01 → 6.14 | 64 → 62 | 93 → 92 | 1 / 6 / 160 |

- *The 2026-11-25 round-2 Beast Tyrant turn with its push.* The best turn is unchanged (21.11). Jaws of Death's first attack on the elite Hound at (3,4) doesn't push it, and takes 3 retaliate, so that Lash Out's top reaches five Hounds; pushing it to (4,2) would save the 3 but leave four. When Lash Out's top is played as the default attack instead, the push is taken, and that plan goes from −3.01 to −0.01.
- *The pinned first card choice* of that journal (`FirstPlayCasesRealTests`) changed for the Beast Tyrant only. Lash Out with Jaws of Death's bottom is now second at −4.60 (before: third, at −5.69). On the board where the Hounds act first, Jaws of Death pushes the elite Hound out of retaliate's reach and beside where the Bear goes next, so Lash Out's top reaches three Hounds instead of two. It reads as right, and is pinned again.

**Traps the cards lay (2026-12-02; not in an installer).** You said a trap a monster lays does what its ability card says, and a scenario's own traps do what the scenario says, with damage by level. The game's code agrees. The advisor already did the second half, and it got the first half wrong on every journal written before plugin 0.3.0.

*What the game does* (`CObjectTrap.cs`, cited by line only):
- A trap's damage is its own value when somebody laid it or a custom value was set, and the scenario level's `TrapDamage` otherwise (lines 195-197). A trap an ability lays is made from that ability's `Trap:` block (lines 163-175, `CAbilityTrap.cs:293`): damage, conditions, adjacent range, adjacent damage and conditions. A trap with 0 damage and no adjacent damage does none and only gives its conditions.
- The scenario's own traps get the level's damage: random ones are made with it (`CMapScenarioState.cs:1236`), and so are those from a delayed drop or a spawner (`DelayedDropSMB.cs:134`, `CSpawner.cs:397`). Only the level editor sets a custom damage (`LevelEditorUnitDisplay.cs:847`). A trap saved in a scenario file is read back with whatever the file kept, and conditions and a custom damage can be among it. Plugin 0.3.0 reads both from the trap itself, so the advisor sees them. I have not checked whether any scenario sets either.
- A figure that walks or is pushed onto a trap sets it off, whichever side laid it (so a monster pushed onto an Archer's trap is hurt). A flyer sets none off, no shield counts, and the conditions go on before the damage (lines 241-287).

*What was right, and what wasn't.*
- Right: the saved games match the rule. The 4 traps nobody laid did 7, the table's figure for their level. The 3 laid ones did 3 each at levels 5, 5 and 6, where the table says 7 and 8. Plugin 0.3.0 writes each trap's own damage, conditions and range, so a journal from it needs nothing more.
- Wrong: a journal from before 0.3.0 lists traps as props only. Part C priced every one at the level's damage, so a laid trap read as 7 where its card says 3, and "through 2 traps (14)" in 29868 round 2 was really 10.

*What is built.*
- `TrapReader` and `TrapCard` read the `Trap:` of a card's ability. In the real export the monster cards that lay one are the Archer's 538 (3), the Flame Demon's 635 (4) and the Vermling Raiders' 379 and 499 (3); none has a condition or a blast. The Tinkerer's, the Cragheart's Dig Pit and the Doomstalker's class cards lay traps too, some with conditions or a blast.
- `PlacedTraps.Complete(map, before, rules)` gives each trap on the map that its own line doesn't describe the data of the card that laid it. The journal says that a card laid a trap (`SEventAbilityTrap`, with the card's id and kind, but no hex) and the next map line shows where. So a trap that turns up on a hex the line before already showed, after one or more placements, gets the card's damage, conditions and range. Left at the level's damage: a trap in a hex just revealed, a trap with no placement before it, a trap after placements of cards that do different things, and a placement whose card the rules don't have. A trap the map line describes keeps what the line says.
- It runs once per question at the three places a turn's board is made from a map line: `TurnAdvisor.For`, `CardSelectionAdvisor.For` and the second half in `LiveAdvisor`. A map with no unlisted trap, which is a map from 0.3.0 whose traps the plugin could all describe, is returned untouched and the journal is not read.
- Tests: `TrapReaderTests` (5, and 2 on the real export), `PlacedTrapsTests` (14, and 1 that checks the saved journals), and one through `LiveAdvisor.Ask`: a push of 2 through a trap an Archer laid reads "(3)", and through one nobody laid, "(7)".

*Choices, and what I left out.*
- *Where it runs.* One call in `TurnAdvisor.WithLasting` would be one place to wire. It runs for every lead start of a card choice, each time reading the journal, so I put it at the three entries, where it runs once.
- *Pairing.* The placement event has no hex, so a trap is paired by turning up on a revealed hex after the placement. Where the placements between two map lines were of cards that differ, I left the trap at the level's damage and did not guess.
- *A class card with a trap in each half* is left alone too, since the event doesn't say which half was played.
- *Not counted, unchanged:* a trap's damage to the figures around it ("Trap blast"). No monster card has one; the Doomstalker's do.

*Limits.*
- A journal that starts after the trap was laid can't say what laid it. In the saved 1027 and 36792 the trap that went off for 3 was already on the first map line, so those two stay at the level's damage; the journals show only the one in 29868 as explained. Journals from 0.3.0 don't have this limit.
- A trap put on the board by a spawner or a delayed drop between two map lines that also have a placement would take the card's data. None in the saved journals.
- **Found while checking, and not fixed: the party's own moves.** `Reach` lets a walk end on, or cross, a trap or hazardous terrain, and nothing charges the character for it. A push of a monster is charged (§3j C3), and a move of your own is not. At level 5 a trap is 7. Pricing it takes the path with the least ground damage that the move allows, the damage and conditions on the character (an Immobilize or a Stun stops a later move), and the chance it brings the character to 0. It belongs with §3i Step 3 and D1, which price self-damage. **Designed on 2026-12-03 as §3y of [phase-3-completion-plan.md](phase-3-completion-plan.md) and built the same day, after Step 3 and D1 (its "as built" section says where it differs); in no installer yet, not played.**

*Measured* against the build just before this change, on the saved journals.
- *Tests,* the full Release run with your saved data: 2,858 tests (23 new), 7 skipped and 1 failed. The failure is the card-choice timing check under the full run's load (p95 3,419 ms; 3,311 at Part C). The new files `PlacedTraps.cs`, `TrapReader.cs` and `TrapCard.cs` have 100% of their lines covered.
- *Advice:* one moment changed in all of the journals. In 29868 round 2 the Soothsinger's pushes through two traps now read "(10)" and not "(14)". The scores are the same (the plays count 8.00 of damage either way). No top score, top pair or Ask answer changed in any of the 168 card choices, 148 turns and 60 Ask moments.
- *Times,* each moment's median over four runs of each build, alternating, in Release: card choices 500 ms before, 516 ms after (median); p95 3,713 before, 3,567 after; pairs cut short by the time limit 642 and 631. Turns were equal. The machine was about three times slower than in Part C's runs, so both builds are over 3 s at p95 today, and the 3 s check (`CardSelectionRealTests`) fails alone at 3,060 to 3,283 ms where Part C passed at 2,724 to 2,920. The build before this change is over 3 s as well on the same machine now, so I take it as load, and the check should be run again when the machine is quiet.

### 3k. A summon's death, and the attacks after it (designed and built 2026-11-27; in the installer of 2026-11-28)
This is the design, with how it was built at the end ("As built"). On 2026-11-27 you chose it ("finer one") over going back to Part A's rule or keeping the health cap (§3j, "The health cap"). The code had kept the cap until then.

**The idea.** As with the cap, a summon takes no more than its health. What changes is the rest. Today it disappears. In the game, only the part of the killing attack beyond the summon's health is lost, and the monsters that attack after it has died pick someone else. So the advisor works out how many attacks it takes to kill the summon, and gives the later ones to whoever the monsters would attack with it gone.

**What is wrong today** (the cases are in §3j, "The health cap"):
1. A tile that draws fire onto a weak summon looks good, because the extra damage disappears.
2. A retaliate song counts every attack on a summon, even those after it died, while the cap drops their damage.

**What the game does.**
- Damage comes off one figure's health. Nothing beyond it goes to anyone else (`CActor.Damaged`, `CActor.cs:1391-1398`).
- A dead summon is taken off the board (`GameState.cs:1572-1575`).
- Each monster picks whom it goes for on its own turn, from the figures then standing: every AI move clears its focus when it starts (`CAbilityMove.cs:271`).
- Our forecast solves each monster against the board as it stands (`ThreatForecaster.cs:29-31`). So it can already say what a monster does with a summon gone: forecast the board without it.

**What a prototype showed** (2026-11-27). A scratch program applied the rule to the forecast alone, with no shields, retaliate wear or summons' own turns, so its figures differ from the advisor's. The figures are the damage still to take:

| Case | Part A | Cap (today) | Finer |
|---|---|---|---|
| 13808 round 9, the Bear on 1 health: the Summoner ends on (9,4) | 13.25 | 10.75 | 10.75 |
| The same round, the Summoner ends on (8,5) | 14.00 | 8.00 | 10.75 |
| 13808 round 12, the Beast Tyrant stays put; the Bear on 4 health has 19.9 coming | 24.91 | 9.00 | 22.50 |
| 1712 round 4, the Summoner retreats to (1,5) | 26.00 | 17.00 | 18.94 |
| 1712 round 2, the Plagueherald ends on (2,6) | 30.17 | 23.04 | 27.32 |
| The same round, the Plagueherald ends on (4,6) | 30.17 | 25.01 | 27.74 |

- In round 9 the Summoner no longer gains by moving where the monsters pile onto the Bear: the two tiles tie.
- In round 12 the monsters' later attacks go to the Summoner, who has 11 health: 18.5 damage comes to the Summoner, where the monsters had 5.0 for them. The cap ignored the rest.
- In 1712 round 4 the retreat is still far better than staying (24.50).

**What it costs** (an upper bound). A harness asked for one extra forecast, of the whole board, whenever a summon could die to more than one attack (judged before shields). It ran over the 12 journals, four alternating runs with and without.
- That was true of 12% of the boards asked about in turns and 21% in card choices. 27 of 148 turns and 70 of 168 card choices had at least one such board.
- The p95 of turns went from 730 to 868 ms (+19%), and of card choices from 1,624 to 1,818 ms (+12%). Over the questions with such a board, the median time rose 43% for turns and 14% for card choices.
- The PC was about 3 to 4 times slower than during the cap's measurements: the earlier benchmark, run again, gave turns a p95 of 685 ms where it had been 173. Only the ratios mean anything.
- The harness hands card choice the reply itself, so no monster moves on its opening boards. For card choice it is only an estimate.

**Decisions.**
1. *Only a summon's attacks are passed on.* A character can lose a card instead of taking damage and carry on, so the attacks on it keep coming (§3j, decision 4).
2. *What the summon takes doesn't change:* never more than the health it has left, retaliate wear included, as the cap has it.
3. *Whether it dies is judged after shields,* both the turn's cards' and the songs'. Judged before, a shield that keeps a summon alive would be worth less than it is.
4. *How many attacks it takes to kill it:* its health left divided by the average attack, plus a half. At least one, and never more than it faces.
   - With equal attacks, the number needed is health ÷ attack, rounded up. Averaged over where the health runs out, rounding up comes to adding a half.
   - Rounding up itself would jump. With 3 attacks on a summon with 4 health, 11.9 damage takes two attacks to kill it and 12.1 takes one. A 0.2 change would move a whole attack to someone else, and tiles that are nearly equal would swing.
5. *With one attack or fewer, nothing is passed on:* what's over belongs to the killing attack. A summon already gone is the exception: it passes on all of them.
6. *The later attacks are what the monsters do on the board without the dead summons.* It uses the same forecast and the same views (thinned, after the lead, given the initiative), with the same stuns and casualties. There is no new solver. The forecast is cached by where the figures stand, so boards that differ only in health share it. Only monsters whose forecast attacks a doomed summon change.
7. *The whole board is forecast again,* through the reply the question already uses, not only the attacking monsters. It needs no new plumbing, and the upper bound fits gate 2. Gate 2 gives the fallback.
8. *The monsters' order isn't used.* Each is as likely as any other to attack after the death. Using initiative would mean splitting every monster by card.
9. *Retaliate wear passes on too.* A summon that retaliate may have killed passes on all its attacks for that chance. This replaces counting what comes to it by the chance it is still there (`Coming.Counting`).

**How it is priced.** For each summon figure `i` of a class with `n` figures on the board:
- `P` and `A` are the damage after shields and the attacks the forecast has for the class, before any wear. So `D = P / n`, `N = A / n`, and `h` is its health on the board.
- `S(r)` is the share of its `N` attacks that come while it lives, with `r` health left. Check in this order:
  1. `r ≤ 0`: 0.
  2. `N ≤ 1` or `D ≤ 0`: 1.
  3. Otherwise `min(N, max(1, r·N/D + ½)) / N`.

  This order matters: a summon the board has as dead (`SummonWear.Spent`) passes on even a single attack.
- `sᵢ` = the sum over its retaliate wear of `p · S(h − t)`, where `p` is the chance it has taken `t` and is still there. The chance it is gone counts 0. When the line gives no health, `S` is 1 for the part still there.
- A figure is **doomed** when `sᵢ < 1` (with a tolerance of 1e-9).
- A monster's attacks on figure `i` are its attacks on the class ÷ `n`. Its weight is `w = Σ aᵢ(1 − sᵢ) / Σ aᵢ` over the doomed figures, where `aᵢ` is its attacks on figure `i`. It is 0 when it attacks none of them.
- **The landed forecast** has each monster as `(1 − w)·m + w·m⁻`. Here `m⁻` is the same monster (by key) in the forecast of the board without all the doomed figures, or nothing if it isn't there. This covers the damage by class and the attacks by class and distance. Both use the same chance the monster is alive.

Then:
- A party class that is not a summon takes `max(0, ratio · landed damage − off · landed attacks)`. `ratio` is the disadvantage ratio and `off` the shield per attack, with Poison's 1, as today.
- A summon class takes what the cap gives it: each figure's `wear.Takes(P / n, h)`. A class with a doomed figure takes it from the forecast **before** passing on, and a class that lives from the **landed** one. *(Changed in the build, with your agreement: as first written, every summon class took from before; see "As built".)*
- Retaliate songs and curses read the landed forecast.

*What must hold:*
- With no doomed summon, nothing changes, and the board without one is never asked about.
- No summon takes more than the health it has left. A doomed one takes what the cap gives it.
- When no one else is in reach, the total is the cap's.
- Dying to retaliate never leaves less to take, provided the monsters without the summon do at least as much to the others.

**Build plan.** Tests first, as everywhere. Each item names its tests. A fake reply in these tests must follow the board: one that attacks a summon that isn't on it gives nonsense.
- **K1.** *The share that comes while it lives:* `SummonWear.LivingShare(double damage, double attacks, int health)`.
  - Tests:
    - `h` 1, `D` 9, `N` 3 gives 1/3.
    - `h` 4, `D` 19.91, `N` 5.4 gives 0.2935 (±0.0005).
    - `h` 4, `D` 6, `N` 2 gives 0.9167. No passing on starts until `D > h·N/(N − ½)`, which is 5.33 here.
    - `N` of 1 or less gives 1, whatever the health.
    - `Gone` gives 0. `Spent(h)` on a summon with `h` health gives 0, even with one attack.
    - A line with no health gives 1 when unhurt.
    - After two retaliates on 4 health (the existing `AfterTwoRetaliates`), with `D` 10 and `N` 2: 0.0225·0.65 + 0.255·0.5 = 0.142125.
    - Theory over a grid: it never rises with `D` and never falls with health. It has no step at `D = h·N/(N − ½)`.
- **K2.** *A forecast that can be made again without a figure.* `MonsterComing` keeps its key and its damage by class. `Coming` gets `Without(ImmutableArray<int> figures)`: the same forecast made on the board without those figures.
  - Every place that makes a `Coming` from a reply and a board sets it, through the same steps (`Disables`, monsters a Wound takes, the casualties' chance alive): `Expected.With`, both branches of `ExposureCache.ComingAfter`, `RoundAhead` (`_before`, `After`, `Conditioned`), and the damage before the lead in `LeadStarts.Make` (the same `Thinned(…).Before(lead)` on the reply for that board).
  - Figures are named by index. Only a monster is ever taken off a board, and monsters come after the summons, so a summon keeps its index.
  - Pairs share these across threads, so whatever it keeps must be concurrent.
  - A reply without `ByMonster` gets no `Without`, and then nothing is passed on.
  - Tests: for each of these places, `Without` equals what the same place makes on the board with the figures taken off. A stun in one is a stun in the other, and a casualty's chance applies to both.
- **K3.** *Passing the attacks on* (new, `Advisor/Summons/LaterAttacks.cs`): from a `Coming` and each doomed figure's share, the landed `Coming`. When nothing is doomed it returns the same one and never calls `Without`.
  - Tests:
    - One doomed summon: the weight is `1 − s`.
    - Two doomed: both are removed together, and each monster is weighted by its attacks on each.
    - Two of one class with one doomed: only that one is removed, and the weight is `1 − s` of it.
    - A monster found only without them adds nothing.
    - A monster that attacks no doomed summon is unchanged.
    - A casualty keeps its chance.
    - Nothing doomed: the same instance, and `Without` is never called.
- **K4.** *The damage still to take.* `SongPricing.TakenByClass` finds the doomed figures after shields (`off` and the disadvantage ratio, cured and new Poison included) with each summon's wear (none for next round, as today). A party class counts from the landed forecast, and a summon class as today. Remove `Coming.Counting`, `Coming.Whole` and `ExposureCache.CountingSummons`.
  - Tests, with a fake that follows the board. With the Bear on it, the monster makes 3 attacks doing 9 on the Bear. Without the Bear, it makes the same 3 attacks on the knight.
    - Bear on 1: the Bear takes 1 and the knight 6.
    - No one else in reach: 1, as with the cap.
    - One attack of 9 on a Bear on 1: 1, with nothing passed on.
    - A Shield 2 on the knight takes 2 off each of the 2 attacks passed on, so the knight takes 2.
    - A Bear on 4 with Shield 2 has 3 coming, so it lives. Nothing is passed on, and the board without it is never asked about.
    - A heal of 2 on a Bear on 3: the total stays 7.5, with the Bear taking 5 and the knight 2.5. So the heal is worth all it heals.
    - After two retaliates the knight takes 9·(1 − `s`). This replaces `Its_share_of_the_monsters_reply_counts_for_the_chance_it_is_there`.
  - The existing health-cap tests keep their values, since their fakes give the others the same damage either way. The tie rule (`HelpUsed`) stays: with one attack coming, help on a doomed summon is still worth 0.
- **K5.** *Retaliate songs and curses read the landed forecast* in `GreedyTurn.Finish`, `Benefit` and `ConditionPricing`. Each uses the same shields, health and wear as the damage beside it. Curses for next round read next round's forecast as it is.
  - Tests: a retaliate song counts attacks passed on to an ally it covers. When no one else is in reach, it doesn't count attacks that come after the summon died. A curse counts the attacks as landed.
- **K6.** *Next round and card choice.* `RoundAhead.Standing` passes attacks on using the health at the time of asking (`_board`), with no wear. In `LeadStarts`, the damage before the lead is passed on, so it adds to the party's `Hurt`. A summon marked `Spent` passes on every attack after the lead.
  - Tests: next round, killing a monster that mostly hits a doomed summon is worth what that monster would then do to the others. At a card choice, a summon that the damage before your lead takes out has its later attacks go to someone else. The attacks before your lead that come after its death hurt the party.
- **K7.** *On the journals* (skipped without them): in 13808 round 9, the Summoner's (8,5) is not counted as less damage still to take than (9,4). In 13808 round 12, with the Beast Tyrant staying put, the count includes the damage passed on to the Summoner. Pin the values the build gives, after reading them. *(With the songs up, (8,5) counts 0.13 less; see "As built".)*
- **K8.** *Docs:* §3j's cap section, and "as built" here.

**Measurement gates**, before it ships:
1. Everything passes in Release and Debug. (The card-choice timing check can fail in a full Debug run; see the cap section.)
2. *Time:* five alternating Release runs against today's cap build. The p95 of turns, card choices and Ask moments must each be at most 20% above it, and no more pairs may be cut short or left unweighed. If it misses: forecast again only the monsters that attack a doomed summon (the forecast's `only`, passed through the views as `Alone` is), and measure again.
3. *Changes,* on the 12 journals, against both today's cap build and the Step 2 build before it. Read the largest 6 changed top turns, card choices and Ask moments each. Each should be explained by attacks moving from a dead summon to someone the monsters reach.
4. *Your pairs:* their mean place is no more than 0.1 worse than the cap build's 5.94. Report the Step 2 build's too (5.89).

**Left out.**
- A monster that attacks no doomed summon keeps its plan, even if the death would change its focus (for example, if the summon was its focus but out of reach).
- The order the monsters act in (decision 8).
- Attacks are taken to be the same size. A summon whose expected damage is below the threshold passes nothing on, even though a good draw could kill it.
- Next round is forecast from the board at the time of asking, so a summon likely to die this round is still there next round.
- Next round's curses read next round's forecast as it is.
- *Found in the build:* summons of one class share the class's figures. When one of them is doomed, they all count from the forecast before passing on, so a surviving one doesn't take what's passed to its class.
- *Found in the build:* attacks passed on aren't passed on a second time. If they kill the summon they reach, the damage beyond its health is lost, as with the cap.

**When the first three are covered** (you asked on 2026-11-27). *Designed on 2026-11-28 as §3n, "Monsters in order", of [phase-3-completion-plan.md](phase-3-completion-plan.md). It comes after the plugin change §3m, not after Part C. You agreed it on 2026-11-28 (decision 6 there).* The proposal below is what it grew from.
- *One step, "monsters in order", after §3j Part C.* Part C already needs a plugin change and a new installer (C4). The same change can write each monster class's card once it is drawn, which every player sees ("Later" in §3i).
- *In a turn, the order is then known.* The cards give the order between monster kinds. Within a kind it follows standee numbers, which the journal lacks, so the same change should write those too. The monsters are forecast one after another. Each one after the summon's likely death is forecast without it, whether or not it attacked it before. That covers the first two limits.
- *The third:* the forecast already works out each attack's full damage odds (`ThreatForecaster`, `Pmf`, which the Threat tile uses), but the advisor keeps only the averages. Keeping the odds gives the chance the summon is dead before each monster acts, which replaces the half-attack rule (decision 4). It would also let a Shield come off each attack rather than off the average. Off the average, as today, a Shield can only look as good as it is or better.
- *At a card choice* nobody knows the monsters' cards yet, so the order stays unknown there and the first two limits remain.

**As built (2026-11-27; in the installer of 2026-11-28; no code-reviewer run).** K1 to K7 were built test-first, as designed apart from the change below. The new code is `Summons/LaterAttacks.cs`, `SummonWear.LivingShare`, `Coming.Without` and `SongPricing.Landed`. `Coming.Counting`, `Coming.Whole` and `CountingSummons` are gone, and the retaliate test of K4 replaced the old one.

*One change, with your agreement: a summon that lives takes the attacks passed to it.* As first written, every summon class counted from the forecast before passing on. But when one summon dies, the monsters often switch to another, and that damage was then counted nowhere. A monster could also turn from a character to a summon, which lowered the character's count with nothing added back. So a death could leave less to take than under the cap. One board that the Summoner's turn weighs in 13808 round 4, with the Healing Sprite expected to die (damage by class, before shields):

| | Healing Sprite | Nail Sphere | Bear | Plagueherald |
|---|---|---|---|---|
| Before passing on | 13.10 | 2.77 | 0.00 | 1.20 |
| After | 5.33 | 11.00 | 1.19 | 0.96 |

As first written, the Summoner's turn there counted 3.89 damage still to take; with the change it counts 9.55. Now a class with no doomed summon counts from the landed forecast, up to its health. A doomed one counts as the cap does.

*K7.* Without the songs, the advisor gives the design's figures exactly: in round 9 both tiles count 10.75, and in round 12 the count is 22.50, with 18.50 on the Summoner. In your game the Soothsinger's Shield 1 and Disadvantage songs were up. With them, (8,5) counts 5.58 and (9,4) 5.71; the cap had counted (8,5) as 4.36. The average attack on the 1-health Bear then comes to 1.68, so decision 4 takes it as 1.1 attacks to kill it and passes on a little less than one. So K7's "not counted as less" holds only without the songs, and in that turn the advice still moves the Summoner to (8,5), where Step 2 moved it to (9,4). The rule was kept, and the tests pin both sets of figures.

*Gate 1.* In Release, 2,631 of 2,636 tests passed, with 5 skipped. In Debug with the whole suite running, only the card-choice timing check failed (p95 3,175 ms); run alone it passes (2,665 ms). Line coverage of the changed files is 99% to 100%.

*Gate 2: missed for turns, and you accepted it.* Each moment's median over five alternating Release runs, against the cap build. That build was rebuilt from the same source before this work, and it gives the cap's mean place of 5.94.

| p95 | Cap | Built | Change |
|---|---|---|---|
| Turns | 173 ms | 220 ms | +27% (limit +20%) |
| Card choices | 1,439 ms | 1,515 ms | +5% |
| Ask moments | 284 ms | 293 ms | +3% |

- *Cut short:* card choices cut 85 to 107 pairs a run on both builds (93 on average before, 98 after), which is within the spread between runs. Ask moments cut 3 or 4 on both, turns none, and none were left unweighed. Before the change above, turns measured 178 → 230 ms (+29%).
- *Cause:* the forecasts of the board without a dead summon. On the slowest turn (1712 round 3, Beast Tyrant), 18 of them took 207 ms, beside 247 ms for the turn's own 18. Blending took 13 ms and finding the doomed summons 0.2 ms.
- *The fallback wasn't built,* because it can't pass the gate. On six slow turns, 68 of 79 monsters on the boards forecast again attacked a doomed summon, so forecasting only those would save at most about 14% of the extra time.
- *Skipping small pass-ons,* under ¼ or ½ of an attack, was tried in a scratch copy. At ½ it took one slow turn from 298 to 174 ms but the slowest only from 481 to 444 ms. It would also add the step that decision 4 avoids.
- *What you chose (2026-11-27):* accept the slower turns. They are still far under the 3 s limit.

*Gate 3.* Against the cap, 5 of 148 top turns, 6 of 168 card choices and 1 of 60 Ask moments changed. Against the Step 2 build, 6, 3 and 3 did. All come from the new count:
- A doomed summon's later attacks reach a character or another summon, so staying near it looks worse. In 1712 round 2 and 13808 round 5 the Plagueherald now moves away. In 13808 round 4 the Summoner's turn counts 9.55 where the cap counted 3.95.
- A retaliate song no longer counts attacks that come after a summon's death (1712 round 3, 13808 round 10).
- What a shield or heal is worth changes with who is attacked, this round and next. In 1712 round 3 the Soothsinger's shield song is worth more next round. In 29868 round 2 the Plagueherald's pair that heals the Bear is now on top.
- Against Step 2, which had no health limit on summons, the differences mostly come from that limit. The one change against the design's aim is 13808 round 9 (K7 above).
- Two exact ties came out in the other order between two runs of the same code, with the same scores.

*Gate 4: passes.* Your pairs (167 compared): mean place 5.94 under the cap → 5.92 (Step 2: 5.89), first or tied 64 → 65, top three 95 → 96; 4 better, 3 worse and 160 the same.

### 3l. Both starting positions at a card choice (designed 2026-11-27; built 2026-11-28; in the installer of that day)
This is the design, with how it was built at the end ("As built"). §3i Step 2 starts each lead from one board, by the likelier case. On 2026-11-27 you chose to check both positions when it can't tell which comes first.

**The idea.** Sometimes monsters may or may not act before your lead, and would stand somewhere else if they did. Then the turn is searched from both boards. You see what they did before you play, so each board gets its own best turn, and the pair is worth their average, weighted by the chances.

**What is wrong today** (§3i, "What Step 2 leaves out"):
1. A deck more likely than not to come first is always moved. Your attacks reach its monsters even when they come first only 6 times in 8. A deck at even chance or below never moves, even when it comes first half the time.
2. A moved deck can attack again after your turn, from where it moved, with its cards at or above your lead. An unmoved deck's earlier attacks come from where it stood.

**What the journals show.** A throwaway count over the 168 card choices of the 12 journals: one search for each pair and each way its two leads split the decks, 4,584 today. A deck is *unsure* when some, but not all, of its cards come before the lead. It *moves* when a monster of it would stand somewhere else had it come first (judged from the starting board alone, so the count is approximate).
- In 1,920 searches (42%) an unsure deck moves: one deck in 1,528, two in 392, never more.
- Checking both positions of every moving deck makes 1.59 times as many searches. Splitting every unsure deck, moving or not, would make 3.03 times as many.

**Decisions.**
1. *Only decks whose monsters would move are checked both ways.* An unsure deck that moves no one starts the same either way, and keeps today's average.
2. *Two moving decks make four boards.* Each deck draws its own card, so a board's chance is the product of its decks' chances. At most 2 decks are split. With more, they are the 2 whose chance is closest to a half (then by deck name). The journals never had more.
3. *Each board gets its own best turn, and the pair is worth their average.* You choose how to play after seeing what the monsters did. So the best turn is picked on each board before averaging, not one turn judged against the average.
4. *On each board, a split deck draws only the cards that agree with it.*
   - Where it came first: its cards below your lead, averaged. Its monsters have acted, and nothing of theirs comes after your turn.
   - Where it didn't: its cards at or above your lead, averaged. Nothing of theirs comes before.
   - Weighted by the chances, each card counts as often as it does today. What differs is the board each is judged on.
5. *Other decks are as today.* A certain deck goes by its cards. An unsure deck that moves no one is averaged over all its cards, with the likelier case for whether it has acted.
6. *The tile shows averaged figures:* damage, kills, healing, damage still to take, next round and score. The score still adds up from them.
   - The steps are the likeliest board's turn (today's board). Lost cards (stamina), the condition the sentence names and tie-breaks come from that turn too.
   - When another board's best turn reads differently, one more step line gives the likeliest such board's turn.
7. *No change to turn advice,* where who has acted is known. No wire change: steps and the sentence are text.

**How it is priced.**
- For lead `L`, deck `d` comes first with chance `p_d`, the share of its remaining cards below `L`. `M` is the decks with `p_d > ½` (today's rule).
- A deck with `0 < p_d < 1` is split when the opening boards for `M ∪ {d}` and `M − {d}` place any figure differently.
- Each case gives every split deck a side, first or later. Its opening board moves the decks of `M`, with each split deck on its side. Its weight `w` is `Π (p_d if first, else 1 − p_d)`.
- In a case, a split deck keeps only its cards below `L` (first) or at or above `L` (later). That restricted forecast then goes through today's steps: other summons taking monsters out, the damage before the lead, the reply after it, `Spent` summons, your summons' turns, and next round.
- Each case is searched as a pair is today. `V = Σ w × (turn score − damage before)`, and every other figure is weighted the same way. The pair keeps the better lead, as today.

**Build plan.** After §3k, whose K6 changes the same part of `LeadStarts`. Tests first, as everywhere. Each item names its tests.
- **L1.** *A reply with one deck's cards cut down:* `MonsterReply.Keeping(string deck, Func<CardPart, bool> keep)`. It has `Thinned`'s shape: it works out `ToParty`, `ByMonster` and `Attacks` again, keeps `Cards`, and cuts `Alone` the same way.
  - Tests:
    - Cut to below `L`, `Before(L)` is those cards' average, and `After(L)` has nothing of the deck. Cut to at or above `L`, it is the other way round.
    - Weighted by `p` and `1 − p`, the two give the whole reply's `Before` and `After`.
    - Other decks are unchanged. With `Thinned`, either order gives the same.
    - A reply without `Cards` is unchanged. `Alone` is cut too.
- **L2.** *`OpeningBoard.For` can be told which decks come first.* When it isn't told, today's rule (more than a half) applies.
  - Tests: today's `OpeningBoard` tests pass unchanged. In round 1 of the 2026-11-25 journal (a real-journal test), Hounds told to come first at lead 8 stand where their card 6 or 7 takes them. Told to come later at lead 27, they stay put.
- **L3.** *The cases of a lead* (new, `Advisor/Timing/LeadCases.cs`): the split decks, and each case's sides, weight and opening board, likeliest first.
  - Tests:
    - A certain deck is never split, nor is an unsure deck that moves no one.
    - Two moving decks give four cases whose weights add up to 1. Three give four, split by the two closest to a half.
    - At exactly a half, the likeliest case has the deck later.
    - With nothing split there is one case: today's board, weight 1.
- **L4.** *`LeadStarts` makes a `LeadStart` for each case.* `LeadStart` gets `Weight` (1 by default) and `Splits` (each split deck, and whether it came first). `AtChoice` returns them as a list, likeliest first, each cached by its signature. The forecast and `After` both go through L1 first.
  - Tests:
    - With a made-up deck that attacks only with cards below the lead, the first case's damage before is those cards' average, and the later case's is 0 for it.
    - Weighted, the damage before equals today's when no summon is involved and no shield song is up.
    - A summon that only the first case's damage takes out is `Spent` there only.
    - Other characters' summons play on each case's board.
- **L5.** *`CardSelection.RankByLead` searches every case* and combines them. A pair is weighed once for each distinct set of case signatures its two leads have. A pair is cut when any case's search is. `CardPair` gets `Cases` (weight, splits, turn, damage before), likeliest first.
  - Tests:
    - A deck comes into reach only when it comes first, with chance `p`: a pair that attacks it counts `p` of the damage, not all of it.
    - On such a board, a lead that waits no longer beats an early lead only because the monsters were moved.
    - The score is still damage + healing − damage still to take + next round.
    - A pair is cut if any case is.
    - With nothing split, the results are exactly today's (a real-journal test with no time limit).
- **L6.** *Text.*
  - When split, the sentence adds "The figures average 2 boards (or 4); the steps are for the likeliest."
  - A step line such as "If the Hounds act after you (25% of the time): …" is added only when another case's half lines differ. It gives the likeliest such case and names each deck whose side differs.
  - `advise --select` prints every case with its weight, score and halves.
  - Tests: `PlayText` and `PlayWhy`. The lines appear only when they should, naming the right decks and chances.
- **L7.** *On the journals* (skipped without them): for round 1 of the 2026-11-25 journal, print each character's top three and where your pair ranks. Pin them after reading.
- **L8.** *Docs:* "as built" here, and §3i's "What Step 2 leaves out".

**Measurement gates,** before it ships:
1. Everything passes in Release and Debug. `CardSelectionRealTests` requires card choice p95 within 3 s on whatever build runs it, and it already fails in a full Debug run (it passes alone). If the extra searches make it fail on Debug even alone, check that time in Release only, and say so.
2. *Time:* five alternating Release runs against the build before this one. Turns stay within 10%. Card choice and Ask p95 stay at or under 3 s. If they don't, split only decks whose chance is from a quarter to three quarters, and measure again.
3. *Cut searches:* report the pairs cut before and after. For each card choice with a cut pair, compare its top three and top score with a full search.
4. *Changes:* read the 6 largest changed top pairs. Each should come from monsters that are now in reach only sometimes, or now come to you only sometimes.
5. *Your pairs:* their mean place is no more than 0.1 worse than the build before's. Report how often your lead and the advised one fall on the same side of each deck (85% before Step 2, 82% with it). Step 2 guessed that moving the likelier case is why it fell, and this measures it.

**Left out.**
- An unsure deck that moves no one is still averaged, so your turn doesn't change with whether it has acted.
- On a board where a deck came first, its monsters still stand where its cards most often take them, not one board per card.
- With more than 2 moving decks, the others go by the likelier case.

**As built (2026-11-28; in the installer of that day; no code-reviewer run).** L1 to L7 were built test-first, except L2: its test and code went in together, so the test was never seen to fail. The new code is `Timing/LeadCases.cs`, `MonsterReply.Keeping`, the `comesFirst` choice of `OpeningBoard.For`, `PairCase` with `CardPair.Cases`, and `PlayText.OtherBoardLine` and `BoardLines`. The wire is unchanged.

*Two changes from the design:*
- *Only decks from ¼ to ¾ likely to come first are split.* This is gate 2's fallback. As designed, every unsure deck whose monsters would move is split, and the narrower range is used only if card choice misses 3 s. Splitting them all does miss it: in three runs of the card-choice timing check, alone in Release, p95 was 3,033, 3,031 and 3,025 ms. With the narrower range it was 2,389 ms. The cost is that a deck which comes first 1 time in 8, or 7 times in 8, still goes by the likelier case.
- *Each monster is solved once on each board in a choice* (`LeadStarts.OncePerBoard`). The design doesn't have this. The cases move the same monsters over many of the same boards. In a profile of the slowest choice, preparing its boards before any search took 719 ms without the cache and 82 ms with it.

*A bug of the build, found at gate 4 and fixed.* The build also kept each board's forecast for the choice, on a key that left out the monsters' conditions. A disadvantage song is priced by forecasting the same board with every monster muddled. So it got the plain forecast back and was worth nothing. `TurnAdvisor.MonstersReply` already keeps forecasts, on a key that has the conditions in it, so the second cache saved nothing. It is gone, the solve cache uses that same key (`ForecastKey`), and a test that asks about a muddled board holds this. Every figure below is from the fixed build.

*L7.* The first card choice of the 2026-11-25 journal reads right, with each board getting its own turn. For example, the Plagueherald's top pair attacks with Blistering Vortex when the Hounds came first, and moves and shields with it when they didn't. Each character's top three, weighed with no time limit, are pinned in `FirstPlayCasesRealTests`. Your pair's place, with a tie given as its range:

| Round 1 | §3k | §3l | Top pair now |
|---|---|---|---|
| Beast Tyrant | 7th of 45 | 3rd | Howling Bolts and Energizing Strike |
| Plagueherald | 18th to 19th of 55 | 22nd to 23rd | Blistering Vortex and Spreading Scourge |
| Soothsinger | 2nd of 36 | 6th to 8th | Echoing Aria and Provoke Terror |
| Summoner | 16th to 33rd of 36 | 16th to 35th | Unwavering Hand and Biting Wind (two heals on the Bear) |

*Gate 1.* Each full run failed only the card-choice timing check, and that check passes alone. In Release it took 3,084 ms in the full run and 2,389 ms alone. In Debug it took 3,306 ms and 2,994 ms, which alone is only just inside. The other tests passed, with 5 skipped (2,685 in all). §3k passed a full Release run, so failing there is new. **The user accepted this on 2026-11-28.** Line coverage of the changed engine files is 94% to 100%.

*Gate 2: passes.* Each moment's median over five alternating Release runs, against §3k:

| p95 | §3k | Built | Change |
|---|---|---|---|
| Turns | 236 ms | 224 ms | −5% (limit +10%) |
| Card choices | 1,529 ms | 1,881 ms | +23% (limit 3 s) |
| Ask moments | 292 ms | 297 ms | +2% (limit 3 s) |

- The median card choice went from 180 to 195 ms. In a single run, the slowest went from 2.0 to 4.0 s.
- *Cut short:* card choices cut 89 to 104 pairs a run on §3k and 342 to 362 now, about 3.5 times as many. Ask moments cut 3 to 5 on both, and turns cut none.

*Gate 3.* 20 card choices had pairs cut short (313 pairs), against 12 (84 pairs) on §3k. Against a full search, all 20 have the same top pair with the same score, and 18 have the same top three. The other two, the Beast Tyrant's and the Plagueherald's round 1 choices in 13808, differ below the first.

*Gate 4: passes.* 9 of 168 top pairs changed, and no Ask moment. The six largest all come from monsters that are now in reach only sometimes, or come to you only sometimes. On a board where a deck came first, it also no longer attacks again after your turn.

| Choice | Top pair's score | Why |
|---|---|---|
| 13808 round 4, Plagueherald | −6.36 → −3.57 | The Spitting Drakes come to you only sometimes. When they came first, more damage lands before your turn, so there is more to heal, and they don't attack again after it. |
| 13808 round 1, Plagueherald | −4.85 → −2.99 | The same, with the Spitting Drakes and Sun Demons both split (4 boards). |
| 2026-11-25 round 1, Plagueherald | +0.30 → −0.91 | If the Hounds haven't come (25%), the old top pair hits nothing. |
| 2026-11-25 round 1, Soothsinger | +0.38 → +1.08 | The Hounds, 2 in 8 to come first, were never moved. Now they are in reach 25% of the time. |
| 29868 round 1, Beast Tyrant | −1.11 → −1.47 | If the Bandit Guards haven't come (25%), the old top pair scores much worse. |
| 1712 round 3, Summoner | −19.46 → −19.14 | The Inox Archers no longer attack again from where they moved, so two moves tie. |

One top turn also changed, in 1712 round 3: the Soothsinger's two halves come in the other order, with the same score. This isn't from §3l. The two orders tie exactly, and which comes first changes between runs on both builds (on §3k, 51 and 9 of 60 runs).

*Gate 5: passes.* Your pairs (167 compared): mean place 5.92 → 5.96 (limit 6.02), first or tied 65 → 64, top three 96 → 92; 13 better, 17 worse and 137 the same. By class: Beast Tyrant 6.04 → 5.79, Plagueherald 7.83 → 7.78, Soothsinger 4.05 → 4.23, Summoner 5.47 → 5.78.

*Your leads don't match any better.* For each deck at each card choice, your lead and the advised one fell on the same side, judged by the likelier case, in 78% of 288 (§3k: 80%; §3i's figures were 85% before Step 2 and 82% after it). Judged by the card then drawn, it was 81% (84%). The advised pair is yours 55 times (57), with your lead 42 times (46). The advised lead is the pair's higher card in 38 of 168 choices (27). Where you went before a deck, the advice waits for it 43 times (38). Where you waited, it goes first 20 times (19). So §3i's guess that one board per lead is why the advice waits more than you do isn't supported. One possible reason, not measured: a monster that came first no longer attacks twice, which makes waiting cheaper.

## 4. Rules for the whole phase
- **Honest mode.** Nothing reads an undrawn card or the random number generator. The monsters' next card is a draw from the cards the deck still has, never the one on top.
- **No second source of truth.** Card numbers come from the export; positions from `live` and `map`; the outcome from the game's finished event.
- **Latency.** The search has a time budget (target p95 ≤ 3 s, from the roadmap's exit gate) and returns the best plays found when it runs out, saying so.
- **Test first**, as everywhere. Golden turns come from the saved journals: each recorded turn is a test that the played action is in the legal list, and (later) that the advisor does no worse than a greedy baseline on recorded scenario starts, which is the phase's second exit gate.

## 5. Risks
| Risk | What we do |
|---|---|
| Card text is richer than the typed reader (augments, songs, doom, item-granted effects) | M1 keeps `Raw` for every effect and reports what it could not type; the advisor skips what it can't price and says so |
| The search is too slow | Greedy baseline first; prune plays that are dominated; budget with an early return. Measured (§3c): the monster forecast is the cost, so it is asked about as few boards as possible; the cases of a forecast now share the board's grid, sight and travel (§3d, 134 ms to 40 ms on a made-up busy board), and what is left is the solver's own work per monster |
| V(s) is uncalibrated, so deltas mislead | Say "estimate" on the tile; use the same V(s) as the Win chance so the two agree; calibrate in Phase 5 |
| Loot and goal hexes missing from the map line | Done in the plugin on 2026-11-22 (the `map` line's `loot`, the reach-position objectives' `positions`); one reinstall, then a scenario played to check them. Loot was checked on a real journal on 2026-11-22, and the goal hexes on 2026-11-24 (an `ActorReachPosition` objective, target 4: `positions` is `[]` while the room is unrevealed, then five hexes from round 8, all on the map the journal had, read the same by `LiveObjectives`) |

## 6. Done when
The roadmap's gate: p95 ≤ 3 s, and on recorded scenario starts the advisor beats the greedy baseline on win rate. Self-play is built as §3x of [phase-3-party-plan.md](phase-3-party-plan.md) (2026-12-18, and the gate is met), on room starts (decision 4 in §0 of [phase-3-completion-plan.md](phase-3-completion-plan.md)).
