# Phase 3, completion plan, part 2: the round, the party and the exit gate

> **Written 2026-11-28** at your request: "finish all the design work that's not covered yet". **Built 2026-12-17 and 2026-12-18** (§3u to §3x); each step's "As built" has what changed from the design. None of it is in an installer or has been played.
> [Part 1](phase-3-completion-plan.md) has §3m to §3t. Its §0 has the order to build everything still open in Phase 3, and the decisions for you. This part has §3u to §3x: playing a round forward, the party plan, honest co-op and the phase's exit gate. Part 1's rules and measuring hold here too.
> Game facts come from the decompile in `decompiled/`, cited by file and line. **It is the game's code: never commit, quote at length or share it.**

### 3u. Playing a round forward (designed 2026-11-28; built 2026-12-17)

**Why.** Three later steps need a round played figure by figure, in the game's order. In each, a figure acts on the board the ones before it leave:
- the party plan (§3v), which values your characters' cards together;
- turn advice that sees your allies (§3v decision 4), where an ally's turn after yours changes what yours is worth;
- self-play (§3x), which plays whole rooms.

Today a character's turn is scored against the monsters' reply, and no round is played out. That stays for one character's card choice. It already averages exactly over every card each monster deck may draw, with §3l's two starting positions, which is better than sampling. The roadmap's "sampled monster cards in a greedy round simulation" is this step together with §3v.

**Game facts.**
- **The order** is §3n's (`GameState.cs:50-171`). The next figure is the first in it that hasn't acted (`GameState.cs:1770-1786`).
- **A summon acts just before its owner** (`GameState.cs:100-115`).
- **Elements** are infused at the end of the infuser's turn and wane at the end of the round (`ElementInfusionBoardManager.cs:97-135`).
- **A long rest** acts at 99 (§3r).
- **The monsters' cards** are drawn at the start of the round and shown (§3m P2). At card choice they aren't drawn yet.

**Decisions.**
1. **One playout, two modes.**
   - *Expected*, for advice. There is one board, with §3n's rules for every figure, characters included:
     - each attack's expected damage comes off its target, and a character never goes below 1;
     - a figure leaves the board when its chance of being dead is over ½;
     - a monster ends on its likeliest tile.

     Nothing is drawn: each attack uses its deck as today's advice does.
   - *Sampled*, for self-play. Every draw comes from a random number generator with a seed: modifier cards, monster cards, a monster's "Any" element and the card a short rest loses. The same seed gives the same playout.
2. **Who decides each turn.**
   - A character: `TurnSearch` on the playout's board, with the pair and lead it was given, under a time budget `b`. `b` starts at 100 ms; U5 chooses it.
   - A character that long rests: it rests at 99 (§3r).
   - Its summons: as Part A plays them (§3j A6), just before it.
   - A monster: `MonsterSolver` with its class's card, as `OrderedForecast` plays it (§3n).
3. **The monsters' cards at card choice.**
   - The playout is run on 3 draws of a card for every class, from what each deck still has (`MonsterDeckTracker`), and the values are averaged.
   - Every plan compared is valued on the same 3 draws, so luck in the draws doesn't decide between plans.
   - During a turn the cards are known, and one playout does.
4. **The playout's value**, in health units like every score:
   - the damage the party dealt, with each monster's health counted once however many figures hit it, plus the healing done, minus the damage the party took;
   - plus each character's prices from its turn: stamina, conditions, elements, items, songs and progress;
   - plus next round: the songs and slots left up, minus the damage the monsters still alive are expected to do next round. That damage comes from the reply with every monster acting on the board the round ends with, as `RoundAhead` forecasts it.

   So a kill two characters share counts once, and a monster left alive counts by what it will still do.
5. **The end of the round.**
   - The round's shields and retaliates from cards end, and songs end as their cards say.
   - Elements wane.
   - Played cards go to the discard or lost pile.
   - A modifier deck that drew a ×2 or a miss is reshuffled, and so is a monster deck whose card has the shuffle mark (`MonsterAbilityCard.Shuffle`).
   - Conditions run out as §3h has them.

**Build plan.**
- **U1. `RoundPlayout`** (new, `Advisor/Playout/RoundPlayout.cs`).
  - It takes a board, each character's pair and lead (or its rest), and each class's card.
  - It returns the board before each figure's turn and at the end of the round, and the value (decision 4).
  - Tests:
    - a character at initiative 10 kills a monster at 30, which then doesn't act;
    - a summon acts just before its owner;
    - a shield song played at 20 counts against a monster's attack at 40, not against one at 15;
    - for a monster both characters damage and the second kills, its health is counted once;
    - an element infused at 20 is there for a consume at 40, but not for the infuser's own second half.
- **U2. How close expected mode comes.**
  - On each recorded round of the 12 journals, play the round with two inputs: the halves each character really played (`RecordedHalfExtractor`) instead of `TurnSearch`, and the cards the monsters really played (taken as §3n N5 takes them).
  - Compare the end of the round with the journal's: each figure's health (mean error, and the largest), the monsters' tiles (the share right) and the kills. Print it by journal.
  - This measures the monster model and the expected-damage rule together, before anything relies on them.
- **U3. Sampled mode.** Tests:
  - two runs with one seed give the same playout;
  - another seed changes a draw;
  - a deck's draws come only from its remaining cards, and a reshuffle puts the drawn cards back.
- **U4. Card-choice draws** (decision 3). Tests:
  - the 3 draws come from each deck's remaining cards;
  - every plan is valued on the same 3.
- **U5. Cost.** On the rounds of the 156 selections, measure:
  - the time of a playout (median and p95) with `b` at 50, 100 and 200 ms;
  - how often a character's turn in the playout is the one `TurnSearch` picks with its full budget.

  Choose `b`, and write it and the times here.

**Measured before it ships.** U2's figures and U5's times, printed. The playout changes no advice on its own: §3v and §3x use it.

**What it leaves out.**
- A search over the party's turns together: each character takes its own best turn on the board it finds.
- Monsters a door reveals.
- More than one round.

**As built (2026-12-17).** Code: `Advisor/Playout/` (`RoundPlayout`, `MonsterDraws`), with `RoundPlayoutTests` (10 tests). A character's turn is the one the normal turn search picks on the board it finds, and each monster group plays through the ordered forecast. It changes no advice on its own.

Where it departs from the design:

1. **Sampled mode (U3).**
   - *Design:* every draw comes from the seeded generator: modifier cards, monster cards, a monster's "Any" element and the card a short rest loses.
   - *Built:* monsters' attacks draw real modifier cards, scaled by what shields and songs keep off. A character's attacks are not drawn card by card: a kill is rolled from the turn's chance of killing, and health takes the expected damage. The "Any" element and the short rest's card are not rolled.
   - *Why:* a turn records each attack's expected damage and chance to kill, not its attack value, so there is nothing to draw it from.
2. **Summons leaving the board.**
   - *Design:* a figure leaves when its chance of being dead is over ½.
   - *Built:* a summon leaves when the expected damage taken reaches its health.
   - *Why:* this path of the forecast gives damage by class, not a chance per figure.
3. **What next round counts.**
   - *Design:* "the songs and slots left up, minus the damage the monsters still alive are expected to do".
   - *Built:* the monsters' damage, less what shield, retaliate and disadvantage songs take off it. Heal and attack-bonus songs' next round and an extra song slot are not counted.
   - *Why:* the existing next-round pricing measures a turn against the start of that turn, not a board at the end of a round.
4. **Your retaliates** count in the value but take no health off the monster on the board: the pricing gives a total, not a figure per monster.

**Measured,** on the 12 journals with a throwaway tool, not kept in the repo.
- **U2,** 54 recorded rounds with your halves and the monsters' real cards. The replay picked its own targets.
  - Monster health ended 1.55 off on average (largest 15; 75 of 137 exact).
  - Monsters ended on the right hex 85 times of 114.
  - Kills: 37 in the playout and 40 real, 27 of them the same monster.
  - Party health ended 0.96 off (118 of 194 exact).
- **U5,** the same rounds:

  | Turn budget `b` | Playout median / p95 | Same turn as with 5 s |
  |---|---|---|
  | 50 ms | 74 / 254 ms | 162 of 167 |
  | 100 ms | 80 / 342 ms | 165 of 167 |
  | 200 ms | 74 / 354 ms | 165 of 167 |

  `b` = 100 ms is kept.

---

### 3v. The party plan (designed 2026-11-28; built 2026-12-17; not yet checked in the game)

**Why.** Today each character's advice is its own. In solo play you choose every character's cards, and the best choices often come as a set. On 2026-11-25:
- you led the Plagueherald late, after the Hounds, so Vile Pestilence poisoned all six;
- Echoing Aria's Shield 2 went on the Bear;
- both round-2 heals went to the Bear.

This step is the roadmap's "party mode for solo play: iterative best response across mercs".

**Game facts.**
- In solo play every character's cards are on the live line (§3m P5, offline).
- Card choice is a pause: the round starts once every character has chosen (`SelectAbilityCardsOrLongRest`).
- The order and the playout are §3n's and §3u's.

**Decisions.**
1. **Iterative best response.**
   - The plan starts as each character's own best pair and lead, which is today's card choice.
   - Then each character, in the order of the plan's initiatives, tries its top 3 pairs from its own advice, each with its lead, while the others keep theirs. Each plan is valued by the expected playout (§3u) on the 3 draws of the monsters' cards. The character keeps the pair that makes the plan best.
   - A second pass runs if the first changed anything and time is left.
   - The plan is never worth less than the own bests, because it starts from them.
   - When a change moves one character's lead, the playout is run again only from the first figure it can touch: the earlier of the character's old and new places in the order.
2. **When it answers** ([decision 1 for you](phase-3-completion-plan.md#decisions-for-you)).
   - F10 at card choice first answers with each character's own advice, as now, within 3 s.
   - The plan follows as a second answer, `plan`, within 10 s (p95).
   - The tile shows the plan in place of the own advice, with what it gains over it.
3. **Threads.** The plan's playouts run on at most half the logical processors, below normal priority, so the game keeps its frames. Card choice is a pause in the game, so the cost falls while the game is idle.
4. **Turn advice that sees your allies.**
   - During a turn in solo play, the top 4 turns are played out from yours to the end of the round: the allies after you by `TurnSearch` with their chosen cards, and the monsters in order.
   - The 4 are ranked by the playout's value and sent as `plan` after the first answer, within 3 s.
   - So a kill that an ally after you would make anyway is worth less, and a shield that comes before a monster attacks is worth more.
5. **Opening a door** (§3s decision 2) counts only for the first of the party to act this round. So the plan gives the door to the one who acts first, or picks pairs that let the one nearest the door act first.
6. **The text** names what the plan changes from the own advice, and why: "Party plan: the Plagueherald leads at 27, after the Hounds, so Vile Pestilence reaches all six; the Soothsinger's Echoing Aria shields the Bear before the Hound Elites attack it. Worth 3.4 more than each character's own best."

**How long it takes,** before U5 measures it.

| Step | Time |
|---|---|
| One pass: 4 characters × 3 pairs × 3 draws = 36 playouts | |
| One playout of 4 character turns, `b` = 100 ms | about 0.4 s |
| Two passes, one thread | about 29 s |
| Re-running only from the changed character | about half that |
| On 4 threads | about 3.6 s |

If the p95 is over 10 s, cut these in turn: one pass only, then 2 pairs per character, then `b` = 50 ms.

**Build plan.**
- **V1. `PartyPlan`** (new, `Advisor/Party/PartyPlan.cs`), decisions 1, 3 and 5. Tests:
  - two characters whose own bests both attack the one monster the first one kills: the plan gives the second a pair that hits another monster;
  - an ally's shield that comes before a monster's attack is worth more in the plan than in that ally's own advice;
  - two characters so far apart that their plays can't touch: the plan is the own bests;
  - at its time limit, the plan returns the best found so far and says so;
  - a door with two characters next to it: the one with the lower lead opens it.
- **V2. Turn advice that sees your allies** (decision 4), in `TurnAdvisor`.
  - Test: a turn that kills a monster the ally after you would kill anyway ranks below a turn that kills another.
- **V3. Wire and tile.**
  - A `plan` message (`docs/overlay-protocol.md` §2) with:
    - each character's pair, lead and steps;
    - the plan's value, and that of the own bests;
    - the sentence;
    - whether time ran out.
  - The zod schema and the golden fixture.
  - The *What next?* tile shows the own advice until the plan comes. Then it shows the plan, marked as the party's, one line per character.
  - An end-to-end test with the stand-in host.
- **V4. `advise --select --plan`** prints, for each recorded card choice, the plan beside the pairs the party took.

**Measured before it ships.**
- On the rounds of the 156 selections (one plan per round), measure:
  - how often the plan differs from the own bests;
  - what it gains in playout value;
  - its time: the median, and a p95 at or under 10 s with decision 3's threads.
- How often the plan's pairs are the ones the party took, compared with how often the own advice's are.
- Round 1 of the 2026-11-25 journal, printed for all four characters.
- Turns: the p95 of the second answer at or under 3 s.
- No frame hitches, checked in your next test.

**What it leaves out.**
- Co-op (§3w).
- A search of the party's turns together.
- Plans over more than one round.

**As built (2026-12-17).** Code: `Advisor/Party/` (`PartyPlan`, `PartyTurn`, `PartyFollowUp`, `PartyText`) and `Advisor/Live/LivePlan`. It reaches the tile as a `plan` message after the `advice` ([overlay-protocol.md](overlay-protocol.md)), and `advise --select --plan` prints it. A rest among a character's top choices is valued with what it costs or gains after the round.

Where it departs from the design:

1. **A changed plan is checked on further draws.**
   - *Design:* each plan is valued on 3 draws of the monsters' cards, and the plan is never worth less than the own bests.
   - *Built:* the picks are chosen on those 3. Then they and the own bests are played on 6 other draws. The gain the tile shows is read there, and when there is none the own bests are kept.
   - *Why:* the best of a dozen plans on 3 draws is partly the lucky one. On 12 draws that neither step had seen, the changed plans gained 4.9 health on average where the 3 draws had said 6.7, and 3 of 41 were worse than the own bests. With the check it is 5.9 against 6.2 shown, and 1 of 35 worse.
2. **The steps at a card choice.**
   - *Design:* "each character's pair, lead and steps", without saying which turn the steps are of.
   - *Built:* as the character's own advice writes the same cards.
   - *Why:* a turn from a round played forward is of one draw of the monsters' cards. It was built that way first. On round 1 of 2026-11-25 the draw was one where the Hounds never close in, so the plan showed the Summoner doing nothing where their own advice heals.
   - *Cost:* the steps don't show what the allies do first, so they can name a monster an ally will have killed by then. The turn advice reads the board as it is.
3. **A change needs 0.05 health.**
   - *Design:* never worth less than the own bests.
   - *Built:* a pair changes only when the round gains at least 0.05.
   - *Why:* a tie would swap a character's cards for nothing.
4. **The turns compared on your turn.**
   - *Design:* "the top 4 turns are played out".
   - *Built:* the best 4 that leave things differently, taken from every turn the search finished, not just the ones it ranked. On a second half, only the ways of playing the half left. The check runs after the first answer (`PartyTurn`), not inside `TurnAdvisor`.
   - *Why:* the search ranks one turn per combination of card halves, and each attack takes the first of equally good targets. So "kill the one your ally can't reach" was never among the ranked turns, which is V2's own test.
5. **The door needs no code (decision 5).**
   - *Design:* the door counts only for the first of the party to act, so the plan gives it to that character.
   - *Built:* nothing. The playout already does it: a turn only offers to open a door when the others are within their usual move of it, and then they have nothing to gain by walking closer. A test holds this in both orders.
6. **No partial re-run (decision 1).**
   - *Design:* a changed lead re-plays the round only from the first figure it can touch.
   - *Built:* the whole round every time.
   - *Why:* the p95 is 4.2 s against a limit of 10 s.
7. **The tile** shows the plan in place of the own advice only when the plan changes something. Otherwise the own advice stays, with a line saying the own bests are also the best together. The full view shows both.
8. **The text** names each change, whether the character then acts before or after the monsters, and the gain. It does not say which effect brings the gain (the design's "so Vile Pestilence reaches all six"): the playout gives one figure for the round, and a wrong reason is worse than none.

**Measured,** on the recorded journals with a throwaway tool, not kept in the repo. The older journals don't list the hands, which leaves 55 card choices.
- The plan changed 33 of the 55, gaining 6.1 health on average when it did (median 3.9, largest 20.4). That is the playout's own estimate; whether the picks win more is §3x's question.
- Its time: median 1.8 s, p95 4.2 s, largest 4.5 s, and none ran out.
- The party took the own advice's pair in 41 of 174 character-rounds, and the plan's in 42.
- On your turns: 140 of 194 asks had a second answer and 30 changed the top turn. Median 0.11 s, p95 0.37 s, largest 0.98 s.
- Round 1 of 2026-11-25: the plan keeps all four own bests. It does not pick a late Vile Pestilence as you did; that pair is the Plagueherald's third choice and did not make the round better in the playout.
- Frame hitches: not checked, which needs your next play.

**Also fixed here:** moving an enemy with none in reach read "skip the controlactor", and now reads "move no enemy".

---

### 3w. Honest co-op (designed 2026-11-28; built 2026-12-17; not yet checked in a co-op game)

**Why.** In co-op you see only your own cards. Today `ShowAllPlayersCards = false` hides every character's cards, yours too, so the advisor has nothing to work with in co-op. Two roadmap items are this gap: Phase 2's "Honest-mode export" and Phase 3's "Honest co-op mode". §3m P5 makes the plugin write only your cards, plus your allies' initiatives once they are shown.

**Game facts.**
- Your characters are the ones where `CActor.IsUnderMyControl` is true (`CActor.cs:751`). Online, the game lets you choose cards only for those (`CPlayerActorExtensions.cs:9, 16-24`).
- Every character's initiative is shown once all have chosen.
- An ally's position, health, conditions and items are on the board for everyone (§3m P3).

**Decisions.**
1. **Advice for your characters only.**
   - A character whose cards are on the live line is yours. F10 and the tile cover only those, and card choice shares its 3 s among them.
   - The advisor already skips a character whose cards aren't listed.
2. **When allies act.**
   - Until their initiatives are shown (at card choice), each ally's lead is taken as the initiative of one card from its class's cards at its level, each card equally likely. The monsters' timing cases (§3i Step 2, §3l) include whether that ally acts before you.
   - Once shown (§3m P5), the ally's initiative is known.
3. **What allies do.**
   - An ally's cards aren't known, so its turn isn't played. It stays where it is, as today, and in a playout it acts at its initiative with no ability.
   - Its summons act as Part A plays them, since their stats are public.
4. **No party plan in co-op.** §3v needs everyone's cards.
5. **Privacy.** The plugin fails closed (§3m P5), and nothing reads an ally's hand.

**Build plan.**
- **W1.** Once `LivePlayer.Initiative` (§3m P7) is on the line, it is used as the ally's lead in the timing.
  - Tests: an ally with initiative 27 acts at 27; an ally without one gets decision 2's prior.
- **W2. `AllyTiming`** (new, `Advisor/Timing/AllyTiming.cs`), the prior.
  - Tests: a class whose cards are all above 50 never acts before a lead of 20; the chances add up to 1.
- **W3. A co-op journal for tests**: one character with cards, two with counts only.
  - Tests: F10 answers only for the one with cards, and its timing uses the prior for the others.

**Measured before it ships.**
- Every test is green.
- Then a real co-op session, when a friend is available (the roadmap's Phase 1 "Left" item):
  - the plugin writes only your cards;
  - F10 advises only your characters;
  - the allies' initiatives come in once shown.

**What it leaves out.**
- Guessing an ally's hand from what it has played.
- An ally's turn in your forecast.

**As built (2026-12-17).** Code: `Advisor/Timing/AllyTiming` (decision 2's prior) and `BoardFigure.ShownInitiative` (W1, used by `FigureInitiative` and by who acts first in a turn), with `AllyTimingTests`. Decisions 1, 4 and 5 needed nothing new: only a character whose cards are listed is advised, no party plan follows in co-op, and the plugin (§3m P5) writes only your cards.

Where it departs from the design:

1. **What the prior changes.**
   - *Design:* "the monsters' timing cases include whether that ally acts before you".
   - *Built:* the prior sets the chance that each ally's summons act before you, in place of a flat half. At card choice the monsters' choice between you and an ally still has the ally last, as it has every character who has not chosen yet.
   - *Why:* initiative is the monsters' last tie-break, after path and distance. A case for each initiative each ally might have would multiply the searches for a rare effect.
2. **No playout in co-op (decision 3).** A round is played forward only for the party plan and the turn check, which need everyone's cards. So nothing was added to `RoundPlayout`.

**What co-op still counts as nothing:** a Bless or a Strengthen on a hidden ally, since its attacks aren't known.

**Measured:** every test is green. The real co-op session waits for a friend.

---

### 3x. Self-play, the phase's exit gate (designed 2026-11-28; built and run 2026-12-18: the gate is met)

**Why.** The roadmap's second exit gate is "in self-play on recorded scenario starts, the advisor beats a greedy baseline on win rate". It has never been measured, because it needs a round simulator. §3u's sampled mode is that simulator.

**Game facts.**
- **What the live line gives.** At each card choice it holds the board, hands, discards, health and decks.
- **A scenario's first card choice.** The map line comes after the live line there, so both are read.
- **Doors.** What's behind a closed door isn't known (§3s).
- **Exhaustion.** A character is exhausted at 0 health, or when at a card choice it can't play two cards and can't rest.
- **Negating damage.** A character may lose one card from its hand, or two from its discard, to negate one source of damage.

**Decisions.**
1. **Rooms, not whole scenarios** ([decision 4 for you](phase-3-completion-plan.md#decisions-for-you)).
   - An episode starts at a room start: each scenario's first card choice, and the first card choice after each door opening. The 12 journals have 6 door openings.
   - Doors stay shut. The room is won when every monster on the board is dead, and lost when every character is exhausted or after 15 rounds.
   - Why rooms: in honest mode, what's behind a door is unknown, and the journals only show the rooms you opened. A room is what the engine can play.
2. **The world** is §3u's sampled mode with a seed. The seed shuffles every deck, and no policy sees the order.
3. **Rules the episode adds,** the same for every policy:
   - *Negating damage.* When a source of damage would bring a character to 0, it loses the card in its hand worth least (`CardValues`). If its hand is empty, it loses the two cards in its discard worth least instead. If it has neither, it is exhausted.
   - *Exhaustion.* A character is exhausted at 0 health, or when at a card choice its hand has fewer than 2 cards and its discard has too few to rest.
4. **The policies.**
   - *Advisor:*
     - card choice by the party plan (§3v), one pass with `b` = 50 ms;
     - turns by `TurnSearch` with every price, at 100 ms;
     - rests as §3r offers them.

     The budgets are cut so that the episodes run in about an hour (decision 6). X4 checks that the cut doesn't change the result much.
   - *Greedy:* a fixed naive player.
     - It scores a play by the damage it deals and the healing it does this turn, and nothing else: no damage still to take, no next round, no prices. It uses whatever adds to those this turn: items, consumes, commands.
     - It picks each half in turn, as §3c does. It takes the pair whose greedy turn scores most, and leads with its lower initiative.
     - It long rests when its hand has fewer than 2 cards.

     Because it is fixed, later steps don't move the baseline.
   - *Greedy search:* today's card choice with §3c's greedy turn as built (`advise --greedy`). It shares the advisor's prices but not its search across both halves. It is printed for comparison and not gated.
5. **The test.**
   - Each room start is played with 20 seeds by every policy, and a seed gives each policy the same decks.
   - Each pair of a room start and a seed gives the advisor and greedy one outcome each.
   - The gate is met when the advisor wins more of these pairs than greedy, and a one-sided exact McNemar test on the pairs where only one of the two won is significant at 5%.
6. **Time.** At decision 4's budgets, an advisor round takes about 9 s:
   - 36 playouts for the party plan at 0.2 s each, about 7.2 s;
   - 4 characters' own card choices at 0.4 s, 1.6 s;
   - 4 turns at 0.1 s, 0.4 s.

   A room takes 6 to 8 rounds, and there are up to 18 room starts, each with 20 seeds. That is 5 to 7 hours on one thread, or about an hour on 8. It runs offline, never during play. X4 prints the real time.

**Build plan.**
- **X1. Room starts.** `GhCoach.Host selfplay --list` finds them in the journals and prints each with its board.
  - Test: a journal with one door opening gives two.
- **X2. `Episode`** (new, `Advisor/SelfPlay/Episode.cs`) plays a room start to its end with a policy and a seed (decisions 1 to 3). Tests:
  - one seed gives the same episode twice;
  - the room is won when its last monster dies;
  - it is lost after 15 rounds, or when every character is exhausted;
  - a character facing a killing hit loses its least valued card instead;
  - a character with 1 card in hand and 1 in its discard is exhausted at the card choice.
- **X3. The policies** (decision 4). Each has two tests:
  - it plays a legal pair and turn;
  - it never sees the world: two worlds with different deck orders and the same board give the same choice.
- **X4. `GhCoach.Host selfplay --rules <export> --journals <dir> --seeds 20`** runs every policy on every room start, in parallel.
  - It prints, for each room start and in total:
    - rooms won;
    - rounds to win;
    - health and cards left at a win;
    - the test's result;
    - the time.
  - It also plays 3 room starts with the advisor at the advice's own budgets and prints both results side by side.
- **X5.** The result goes into this doc and into the roadmap's exit gate.

**Measured before it ships.** X4 is the measurement. If the advisor doesn't beat greedy, print the room starts where greedy wins more, and read them: they are where the advice goes wrong in the engine's own game.

**What it leaves out.**
- **The real game.** The episode is played in the engine's model of the game, so the gate shows that the advisor plays that model better than a naive player does. Where the model is wrong (what's behind doors, scenario rules, effects not modelled), every policy plays the same wrong game. The check against the real game stays your play and the journals.
- Rooms behind doors, whole scenarios, and co-op.

**As built (2026-12-18; not in an installer; no code-reviewer run). The gate is met.** X1 to X5 are built, with tests.

Code: `Advisor/SelfPlay/` (`RoomStarts`, `Episode`, `CardPiles`, `MonsterPiles`, `SelfPlayer`, `AdvisorPlayer`, `NaivePlayer`, `SelfPlayRun`, `SelfPlayReport`), the command `GhCoach.Host selfplay` (`SelfPlayCommand`), and the world's rules in `RoundPlayout`. Tests: `RoomStartsTests` (4), `EpisodeTests` (10), `SelfPlayerTests` (7), `SelfPlayReportTests` (6), `SelfPlayCommandTests` (11). The full suite is green: 3304 tests, 7 skipped, none failed.

```
GhCoach.Host selfplay --rules <export> --journals <dir> [--list] [--seeds 20] [--parallel n]
    [--players advisor,greedy,greedy-search,advisor-in-full] [--room <part of a name>,...]
```

Progress goes to stderr and the report to stdout. For each room start and for all of them, the report has the rooms won, the median rounds to a win, the health and cards left at a win, the characters exhausted, the time an episode takes, and the test.

**Result.** 11 room starts, 20 seeds each, 660 episodes in 25.4 minutes with 16 at once, on the final build. Wins of 20:

| Room start | Advisor | Greedy | Greedy search |
|---|---|---|---|
| 2026-11-20 journal 1712, round 1 | 18 | 1 | 16 |
| 2026-11-20 journal map, round 1 | 20 | 20 | 20 |
| 2026-11-20 journal map, round 5 | 20 | 10 | 12 |
| 2026-11-20 journal map, round 14 | 4 | 0 | 4 |
| 2026-11-21 journal 13808, round 1 | 14 | 0 | 5 |
| 2026-11-21 journal 13808, round 5 | 20 | 8 | 20 |
| 2026-11-21 journal 13808, round 12 | 18 | 3 | 9 |
| 2026-11-22 journal 29868, round 1 | 20 | 20 | 20 |
| 2026-11-22 journal 36792, round 3 | 20 | 20 | 20 |
| 2026-11-22 journal 36792, round 4 | 20 | 20 | 20 |
| 2026-11-25 journal 23744, round 1 | 20 | 20 | 20 |
| **All 220** | **194** | **122** | **166** |

- **Advisor against greedy:** 194 wins to 122. The advisor alone won 72 pairs and greedy alone won none. One-sided exact test, p = 2×10⁻²². The gate is met.
- **Against greedy search** (printed, not gated): 194 to 166, the advisor alone 33 pairs and greedy search alone 5, p = 2×10⁻⁶.
- **The advisor's cut budgets against its own** (X4's second check): three room starts, 10 seeds each, at the advice's budgets (card choice 750 ms, turns 2 s, the plan on two passes and half the machine). Both won 21 of 30; each won 2 pairs the other lost, p = 0.69. The cut doesn't change the result much. The three rooms were the ones with room to move: journal map round 14 (1 and 3 of 10), 13808 round 5 (10 and 10) and round 12 (10 and 8).
- **Time.** The advisor takes 78 s an episode (a round is 4 to 8 s, 8 s for the first with four characters), greedy search 26 s, greedy 2 s. At the advice's budgets an episode took 11 s, since the card choice runs on 12 threads.

**What the gate found.** This is the part it is for. The first run already met the gate (171 against 122), but it beat greedy search only narrowly (p = 0.07), and greedy search won more in two rooms of 13808. The advisor lost those rooms on the 15-round limit with no one exhausted. The trace showed why: in the last rounds the plays were "skip the attack" and "stay put". Only sleeping Spitting Drakes and two Ancient Artillery were left, and neither kind ever comes to the party. §3s's walk was off whenever an enemy was in view, so nothing drew the party to them. In real play that is advice to do nothing for the rest of the scenario.

The fix is in §3s (departure 6): when no enemy in view can come to the party, each character heads for the nearest. Wins went from 171 to 182 of 220 with sleepers only, and to 194 with the kinds that never move as well. Two first versions were wrong, and the self-play and the tests showed it:
- Ending the walk beside every such monster paid a move-and-attack twice, and failed three `PartyPlanTests`, whose dummy monsters have a move of 0.
- Ending it a move short of every one took 13808's first room from 11 wins in 20 to 2. Attacking a sleeper wakes it, so standing a move away always looked better than going in.
They are now two ends: beside a sleeper, short of a kind that shoots already. `PartyPlanTests`' dummy now has a move of 1 that its card takes off, so it stands still without being a kind that never moves; no assertion changed.

**Where it departs from the design.**
1. **Room starts.**
   - *Design:* up to 18, from the 12 journals' first card choices and 6 door openings.
   - *Built:* 11: journal 1712 round 1; journal map rounds 1, 5 and 14; 13808 rounds 1, 5 and 12; 29868 round 1; 36792 rounds 3 and 4; 23744 round 1.
   - *Why:* 6 of the 12 journals have no map line (recorded before the plugin wrote it), so a room in them has no walls. A start also needs an enemy on the board and every hand listed, and one with the same figures, hands and hexes as another is counted once.
2. **Decks and dice.**
   - *Design:* "the seed shuffles every deck".
   - *Built:* the monsters' ability decks are shuffled by the seed, reshuffled on a shuffle mark or when empty, and the advisor sees only the cards already drawn, as a player does. Their attack modifiers are not a shuffled deck: each attack draws from the deck's printed odds. A character's attacks are not drawn card by card: a kill is rolled from the turn's chance and the monster takes the turn's expected damage.
   - *Why:* §3u's own departure 1. A turn records its expected damage and chance to kill, not an attack value to draw from. Every policy meets the same rule.
3. **The naive player's two open choices.**
   - *Design:* it picks by damage and healing, takes the best pair, leads with the lower initiative, and long rests with fewer than 2 cards in hand.
   - *Built:* as designed. Of plays that score the same, it takes the one that ends nearest an enemy. Its long rest loses the card worth least (`CardValues`), and it never short rests.
   - *Why:* with every move tied it stood still whenever nothing was in reach, which nobody plays; the gate would have beaten a figure of straw. A long rest has to lose some card.
4. **A short rest's redraw.** *Built:* the card it loses is picked at random, and when it is one the character meant to play and it has more than 1 health, it picks again for 1 damage. *Why:* the game allows that once, and §3r prices it so. The design says only "the card a short rest loses".
5. **Rules the world has that §3u's estimate does not** (in a played round only; the estimate the advice uses is unchanged, and its tests still pass):
   - each attack on a character is its own source of damage, so each may be met with a lost card;
   - a character's Wound ticks at the start of its turn, a monster's at the start of its own, and a monster's conditions end after its turn;
   - a summon is placed on the board when its card is played, and a monster's retaliate hurts the figure that attacked it;
   - items used are marked used, a long rest brings them back, and songs stay up while their cards say so.

   *Why:* without them the world differs from the game exactly where the advisor's prices are about: a Wound that never ticks, summons that never stand on the board. The Wound tick was found by tracing the hound room, where the party starts Wounded.
6. **X4's three room starts at the advice's budgets.**
   - *Design:* part of the one run, printed side by side.
   - *Built:* a second run, `--players advisor,advisor-in-full --room <three parts>`, with 10 seeds.
   - *Why:* it keeps the gate's run and report as they are, and the question is whether the budget changes the result, which 30 pairs answer. It took 9 minutes.
7. **Time.** *Design:* about 9 s a round, 5 to 7 hours on one thread. *Built:* 4 to 8 s a round; 660 episodes are about 6.8 hours of one thread, 25 minutes on 16.

**What the world still leaves out,** so what the gate does not show:
- A monster that survives its kill roll still takes the turn's expected damage, a small overcount that every policy shares.
- The conditions monsters put on characters (Stun, Poison, Muddle) are not applied, a monster's summons, heals and spawns are not played, and your retaliate takes no health off the monster on the board (§3u, departure 4).
- A character's modifier deck is not drawn, so Bless, Curse and perks play no part.
- Doors stay shut, scenario rules are not played, and a room ends at 15 rounds: 13808's first room takes 13 rounds at a win, so it is partly a test of the limit.
- All of it is the engine's model of the game. The gate shows that the advisor plays that model better than a naive player. The check against the real game stays your play and the journals.

**To watch when you play.** The advisor short rests early when the scenario's pace allows it, as §3r prices it: a lost card costs nothing while the cards outlast the rounds the room needs (in the trace, a Summoner with two cards in its discard in round 2). In self-play the room is the whole game, so that is right. In a real scenario with rooms behind doors it counts only the monsters in view. Check that it doesn't leave a character short of cards by the last room.

---

## What Phase 3 still leaves out

These remain once §3a to §3x are built, each with its reason:
- **Search over more than one round.** The rounds after next are valued by `nextRound` and Step 3's prices, not searched. The research report's IS-MCTS (§2.4, item 6) would search them.
- **Scoring by the change in V(s)** (the roadmap's "Next"). The score stays in health units. V(s) v1 is a hand-tuned damage race that isn't calibrated, and steering by it would follow its errors. Phase 5 calibrates it. Self-play can then compare a V(s) score with this one, as a third policy.
- **Health by risk** (§3i, "Later"). That is Phase 5.
  - It includes damage from the monsters' attacks that would exhaust a character. D1 charges a lost card for a retaliate that would do that.
  - The same rule isn't applied to the monsters' attacks. Step 3's price is 0 while stamina is spare, so it would make a big hit on a weak character look free.
- **What's behind a door,** scenario rules and spawns.
- **Allies' hands in co-op.**
- **The monsters' cards at card choice in the party plan.** It uses 3 draws, not an average over every card.
- **Campaign choices:** items bought, perks and cards at a level up. They belong to the coaching of Phases 4 and 5.
