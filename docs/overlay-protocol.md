# Overlay protocol v1

How the overlay (Electron) talks to the host sidecar (`GhCoach.Host`). Written for whoever implements the overlay side (`overlay/src/shared/protocol.ts`, zod schemas) or changes the host. The C# records are in `src/GhCoach.Host/Protocol/`; the exact bytes are pinned by the golden files in `tests/fixtures/protocol/`.

## 1. Transport
- The overlay starts the host as a child process and talks to it over **stdin and stdout**. stderr is for diagnostics only; the overlay should log it and never parse it.
- One JSON object per line, UTF-8 without a byte-order mark, lines ended by a single `\n`. A message is never split across lines, and the host flushes after each one.
- Every message has `"v":1` and a `"type"`. A reader **ignores types and fields it doesn't know**; the host does the same with commands. `v` is bumped only for a breaking change, and then the host and overlay are shipped together.
- Property names are camelCase. A missing value is an explicit `null`, never an absent field.

## 2. Messages from the host

| `type` | When | Purpose |
|---|---|---|
| `hello` | once, first | which host, and whether it follows a live game or replays a file |
| `status` | at start, then every second | health of the journal follower and the rules data |
| `state` | at start if there is a scenario, then at most 4 times a second, only when something changed | the whole tile state |
| `pong` | in answer to a `ping` | liveness check |
| `advice` | in answer to an `ask`, when it is worked out | the top plays for what is on now, or why there are none |
| `plan` | after an `advice` that says one follows | the party's plan for the same question |
| `catalogue` | when the rules have loaded and the party is known, and again when either changes; ahead of the `state` that follows | every ability card of the party's classes, drawn as rows of words, icons and numbers |

### `hello`
```json
{"v":1,"type":"hello","host":"0.1.0","mode":"live"}
```
`mode` is `live` or `replay`.

### `status`
```json
{"v":1,"type":"status",
 "journal":{"file":"journal-20261119-100000-1.ndjson","lines":1935,"badLines":0,"lagMs":180},
 "rules":{"state":"loaded","issues":3},
 "error":null}
```
- `journal` is `null` until a journal file is open. `lines` counts every line read from the current file; `badLines` the ones that weren't valid journal lines (or were too long to keep). `lagMs` is the delay between the plugin writing the newest published lines and the host publishing them, or `null` when the lines carry no timestamp. It is meaningful only when the host runs on the same PC as the game, and only in `live` mode: in a replay the timestamps are old, so `lagMs` is huge (the overlay ignores it when `hello.mode` is `replay`).
- `rules.state` is `loading`, `loaded`, `missing` (no export folder) or `failed`. `issues` is the number of problems the importer reported (a few are normal).
- `error` is `null` or `{"code":"…","message":"…"}`:

| `code` | Meaning | The host |
|---|---|---|
| `journal-folder-missing` | the journal folder doesn't exist | retries every 2 s |
| `journal-unreadable` | the journal file couldn't be opened or read | retries every 2 s, re-reading the file from its start |
| `replay-file-missing` | the file given to `replay` doesn't exist | keeps running |
| `replay-file-unreadable` | an `--instant` replay couldn't read its file | exits with code 1 |
| `host-internal` | a background task failed unexpectedly (details on stderr) | keeps running |

"Waiting for a journal" is not an error: it is `journal: null` and `error: null`. The overlay derives "journal quiet for 60 s" from `lines` not changing.

### `state`
```json
{"v":1,"type":"state","seq":17,"scenario":{…},"tiles":{"board":{…},"damage":{…},"support":{…},"pace":{…},"deck":{…},"threat":{…},"win":{…},"cards":{…},"review":{…},"goal":{…},"moments":{…},"records":{…},"team":{…}}}
```
- `seq` rises by one with each `state` the host sends. The state is **complete every time**: a tile is replaced, never patched.
- `scenario`: `segment` (1-based within the journal file), `round`, `phase` (or `null`), `resumedAtRound` (set when the journal began mid-scenario, so totals start there; else `null`), `finished`, `sharing`.
  - `sharing` is whose cards the plugin lists (docs/phase-4-plan.md §4c): `yours`, `all` (every character's, which is how an ally's cards reach the overlay) or `none` (counts only); `null` when the journal does not say (a plugin from before §4c). With `all` the Cards and Deck tiles (and the Cards full view) end with an "All hands shared" note, and the What next? party plan has one of its own; an ally's rows carry an "ally" tag. A host from before this field sends none, and the overlay reads that as `null`.
- Every ratio is a **fraction from 0 to 1**, rounded to four decimals. `null` means "not known yet" (nothing to divide) and is drawn as a dash.
- Rows are party members in order of first appearance in the scenario (the game's own player order changes). `id` is the game's class ID and the row's stable key; `name` is the display name, or the ID until the rules data has loaded. `isSummon` marks a hero summon's row.

**`board`** — `hasLive` (false until the journal has a `live` line), `monsters`: `[{faction, count, health}]` (faction is `enemy`, `ally`, `enemy2` or `neutral`; `health` is the group's total), `strongElements` and `waningElements` (names, sorted).

**`damage`** — also `conditions` and `taken` (Phase 4 §4i): rows `id, name, isSummon, condition, putOn, roundsActive, damage, perRound, cured`, one per applier and condition (`Poison` or `Wound`); `conditions` is what the party's did to monsters, `taken` what the monsters' did to your side. The damage is already in `rows`. `id` is empty and `name` is "Unknown" for a condition already on when the journal began. `rows`: `id, name, isSummon, effectiveDamage, overkill, overkillShare, kills, killsBeforeAct, killsBeforeActShare, conversion, luck, luckAttacks`. Then `firstRound` and `byRound`: effective damage per round (overkill left out) from `firstRound` on, 0 for rounds with none (the sparkline).
- `conversion` is the share of *settled* effective damage that landed on monsters that died in the same or the next round. It is `null` until some damage has settled.
- `luck` is the luck index: the sum over the character's attacks of (final attack − the deck's expected attack), in attack points, rounded to two decimals; positive is lucky. `luckAttacks` is how many attacks it covers. Both are `null` / 0 when no attack could be judged (no live line yet, hidden deck, or no rules data). Only characters get a value; a summon or a monster has none. See [metrics.md](metrics.md).

**`support`** — `rows`: `id, name, isSummon, damageShielded, healingLanded, wastedHeals, cleanses, tankShareHits, tankShareDamage, tankDamage, shieldAssist, healAssist, cleanseAssist`. The tank shares are the member's part of the monster hits the party took, by count and by damage; `tankDamage` is that damage itself (health lost to monster hits, after shields), 0 when none. `shieldAssist`, `healAssist` and `cleanseAssist` are the damage that shields this member gave others absorbed, the healing others did with this member's cards, and the heals with them that took off Poison or a wound (one each, even when no health came back); the others keep those amounts in their own `damageShielded`, `healingLanded` and `cleanses`. All three are 0 when the rules data isn't loaded. The damage row has `damageAssist` (effective damage others dealt with this member's cards) in the same way.

**`pace`** — `rows` for the characters in the live data: `id, name, hand, discard, lost, turnsLeft, lostCardCost, longResting, damageNegated, xp, xpPerRound, active, activeLost, activeBack, activeBurnt`.
- `discard` includes the cards played this round, which are discarded when it ends.
- `turnsLeft` is the most turns the cards can still pay for, assuming no more are lost. `lostCardCost` is what one more lost card would take away.
- `active` is the number of cards on the board (persistent bonuses). They are in none of the piles, so `turnsLeft` doesn't count them until they are back. `activeLost` is how many of them go to the lost pile when their bonus ends (never more than `active`); the rest return to the discard pile. `activeBack` is what `turnsLeft` will gain when the cards that return (`active − activeLost`) are back in the discard pile. `activeBurnt` is what `turnsLeft` would be higher by had the cards that will be lost been in the discard pile: the turns they cost. `turnsLeft` already leaves them out, so it doesn't change when they end. All four are 0 for a journal written before the plugin sent `active`.

**`deck`** — `availability`, `asOfPhase`, `rows`.
- `availability` is `ok`, `no-live` (no `live` line yet), or the reason the odds can't be worked out: `loading`, `missing`, `failed` (the rules data).
- `asOfPhase` is the phase of the `live` line the deck was read from. Cards are drawn between `live` lines, so mid-turn the numbers can be a few cards stale.
- A row: `id, name, hidden, cardsLeft, doubleLeft, nullLeft, bless, curse, shufflePending, unknownCards, afterReshuffle, odds`.
  - `hidden` is true in co-op honest mode, where the plugin writes only a card count: `cardsLeft` is then that count and `odds` is empty.
  - `yours` (default true) says the character is one of yours, not an ally whose cards the sharing choice lists. A host from before §4c sends none, and the overlay reads that as yours.
  - `afterReshuffle` says the draw pile is empty, so everything describes the deck as it will be after the reshuffle.
  - `odds` has one entry per base attack 1 to 6: `{baseAttack, normal, advantage, disadvantage}`, each `{average, chanceOfZero}`.

**`threat`** — `availability`, `round`, `acting`, `modelledShare`, `rows` (P2-M4, [phase-2-plan.md](phase-2-plan.md) §3c).
- What the monsters still to act this round are expected to do to each character and summon, from the monster-AI port: for every monster that has not acted, every card its deck may still draw (the cards played since its last reshuffle are taken off), weighted by the monster attack modifier deck.
- `availability` is `ok`; `no-live` (no `live` line yet); `no-map` (the plugin has written no `map` line); or the rules state that stops it: `loading`, `missing`, `failed`.
- `acting` is the number of monsters still to act; with 0 the rows are all zero and the overlay says so. `modelledShare` (0 to 1) is the share of (monster, card) cases the forecast could model; cards with a summon, a second attack and the like add no damage, so below 1 the damage is an under-estimate.
- A row (characters and hero summons only): `id, name, isSummon, health, expected, chanceHit, chanceDown, sources`. `expected` is the expected damage before shields; `chanceHit` the chance of any damage; `chanceDown` the chance the damage is at least `health` (0 when the health is not known). `sources` lists the monster kinds behind `expected` (`{id, name, expected}`, most damaging first; the normal variant's id, since normal and elite share a deck).

**`win`** — `availability`, `round`, `chance`, `result`, `objectivesKnown`, `firstRound`, `byRound`, `objectives`, `drivers`, `why`, `levers` (P2-M5, [phase-2-plan.md](phase-2-plan.md) §3d; `why` and `levers` are Phase 4 §4h).
- The chance the party wins, from a hand-tuned damage race, with the objectives it is judged against.
- `availability` is `ok`; `over` (the game's finished event is in the journal; `result` is `win` (`chance` 1), `lose` (0) or `resign`, the party quit (`chance` null, and the tile says "Surrendered")); `no-live`; `unmodelled` (a required objective has no model, so there are objectives and no chance); or the rules state that stops it: `loading`, `missing`, `failed`.
- `chance` is 0 to 1, or null when there is none to show. `objectivesKnown` is false when the journal doesn't list objectives (an older plugin), so the usual "kill all enemies" win is assumed.
- `byRound` is the chance at the start of each round from `firstRound`; a round without one repeats the one before.
- An objective row: `type, result, complete, optional, progress, detail, modelled`. `result` is `win` or `lose` (what happens when it is met); `progress` is 0 to 1 or null; `detail` is text such as "round 7 of 10" or "3 of 5"; `modelled` says whether the chance takes it into account.
- `drivers` (null when there is no chance): `damageNeeded, roundsToSurvive, partyDamagePerRound, roundsNeeded, roundsLeft, limitKind, limitedById, limitedByName`. `limitKind` is `cards` or `health` (a character, named), `characters` (enough fall) or `deadline` (a round limit). With `cards`, `roundsLeft` counts the rounds the character's cards pay for, long rests included (P3-M1). `roundsNeeded` is null when the party can't finish in time.
- `why` (null when there is no chance to explain, or once the scenario is over): `need, ends, change`, three short lines. `need` is the deciding need and its margin ("Needs 38 enemy health; the party deals 11.3 a round for about 5.5 rounds: 62 expected, 24 to spare"); `ends` is what ends the race first and for whom; `change` is null unless the chance moved a whole percent since the last round start, and then says which way and which input moved it ("+21% since round 4: the enemy health to remove fell from 56 to 38").
- `levers` (empty when nothing would add a whole percent, and once the scenario is over): at most three `{text, gain}`, best first. `gain` is 0 to 1 (0.09 is nine percentage points), to whole percents: what the chance would rise by with one input changed (a kill, one more round of cards, a heal of 3, a shield of 1, one more damage a round). An overlay that reads a host sending neither takes `why` as null and `levers` as empty.

**`cards`** — `availability`, `characters` (P3-M2, [phase-3-plan.md](phase-3-plan.md)).
- What each card a character holds is worth, both halves, and what losing it costs. The overlay's Cards tile shows each character's best attack and best heal or shield; its full view (`Shift+F9`, then Cards) shows every card.
- `availability` is `ok`; `no-live` (no `live` line yet); or the rules state that stops it: `loading`, `missing`, `failed`.
- A character (in the tiles' member order): `id, name, hidden, yours, deckKnown, unknownCards, cards`.
  - `hidden` is true when the journal doesn't have the character's modifier deck (co-op honest mode: only your own is written); `cards` is then empty.
  - `yours` (default true) is false for an ally whose cards the sharing choice lists; the tiles tag such a character "ally". A hidden hand says "card sharing is off" when `scenario.sharing` is `none`, and "co-op: only your own are shown" otherwise.
  - `deckKnown` says the damage is worked out from the modifier cards left in the deck; false means the printed number.
  - `unknownCards` counts the held cards the rules data doesn't have; they are left out of `cards`.
- A card: `id, name, initiative, inRound, top, bottom, pile`. Every card the character has is listed, by where it is (docs/phase-4-plan.md §4d D6): `pile` is `round` (chosen for this round; `inRound` is true for these alone), `hand`, `discard`, `board` (a persistent bonus on the table) or `lost`, in that order, each group by id. The overlay picks "best attack" and "best heal or shield" from `round` and `hand` only; the full view lists them all with where each is. A host from before §4d D6 sends the round and hand cards only and no `pile`, and the overlay reads `inRound` for it.
- A half: `damage, heal, shield, retaliate, move, lostTurns, pile, unpriced`.
  - `damage` is the expected damage to one target: the attack over the modifier cards left (perks, items and the board are not counted). `heal`, `shield`, `retaliate` and `move` are the printed amounts. Values are rounded to three decimals.
  - `pile` is where the card goes after this half: `discard`, `lost` or `permanently-lost`. `lostTurns` is what losing it costs in card-playing turns (0 for `discard`), from the same hand and discard counts as the Pace tile's `lostCardCost`.
  - `unpriced` names, once each, the effect types on the half that carry no value yet (such as `Wound` or `AddActiveBonus`).

**`review`** — `availability`, `rows`, `line`, `pending` (docs/phase-4-plan.md §4f).
- What the advisor would have said at each of your card choices and turns, set against what you did. The host judges each moment once it is over, in the background, one at a time on a below-normal-priority thread, the latest round first, and stands aside while an `ask` is being answered. The overlay's Review tile shows the latest round; its full view (`Shift+F9`, then Review) shows every round. The tile starts **hidden**: ten tiles do not fit a 1080p screen, so it is shown from the edit bar, or by opening its page.
- `availability` is `ok`, or the rules state that stops it: `loading`, `missing`, `failed`. Only characters whose cards are yours are judged (an ally a sharing choice lists is not).
- A row, the latest round first and, within a round, the characters in order with the choice before the turn: `round, classId, name, kind, verdict, gap, rank, of, advised, played, predicted, actual`.
  - `kind` is `choice` (the cards taken into the round, or a rest) or `turn`.
  - Both sides are scored the same way, by the advisor's own model on the same board (expected health), so `gap` is the advice's score less what was played's. `verdict` is `same` (within 0.05), `advice` (the advice scored higher), `yours` (what was played did: the advisor ran out of time before it found it) or `unweighed` (the advisor never ranked what was played; `gap` and `rank` are 0 and `played` is null).
  - `rank` is where the advisor ranked what was played, 1 being the best, of `of` choices or turns. A turn is compared by its cards and halves, not its aim: an option is the best way to play its halves, so a half played at a worse target scores as its best version.
  - `advised` and `played` are plays: `title, cards, lead, rest, score`. `cards`, `lead` and `rest` are the ones `advice` plays carry (§4e), so the overlay draws them from the catalogue the same way.
  - A round chosen twice (the game went back to card selection after a turn began) is one row, the later choice.
  - A choice that was a **short rest** (the journal's `shortRested`, plugin 0.3.0) is looked up among the short rest the advisor ranked, which is the best pair a short rest opens and no other: the same pair is weighed, any other pair of that rest is `unweighed`. Its `played.rest` is `short`.
  - `predicted` and `actual` (null when not known; an older host sends neither) are `{damage, kills, healing, taken}` to a tenth, for the turn (§4f decision 4). `predicted` is what the advisor expected of the play: the character's own halves' effective damage, kills and healing (not its summons'), and the damage the party was expected to take from the monsters after the turn; null when the play was `unweighed`, and for a long rest. `actual` is what the character did from its turn's first line to the end of the round, from the game's own events (effective damage without overkill, kills, healing given and to itself), and what the monsters did to the party in that stretch; null when it had no turn. A choice carries the figures of its character's turn of the round. Actual less predicted is luck plus the model's error, so it never decides the `verdict`.
- `line` (null while nothing is judged) is the scenario in one line, not a grade: `moments, asAdvised, adviceBetter, yoursBetter, unweighed, gap` (summed over the moments the advice was ahead), `largestGap` and `largestRound`, then `predicted` and `actual`: the same four figures summed over the **turns** that have both (a choice is the same turn again, so it is not added), null when none has.
- `pending` counts moments the journal has shown that are not judged yet.
- Not built (§4f decision 7): a hindsight replay with the monsters' real cards. The advisor's answer for the live line the game is on is made ahead of F10 (a card choice or a turn's `ActionSelection`), so F10 on that line is answered at once; this changes no message (docs/phase-4-plan.md §4f).
- `GhCoach.Host review --journal <file> --rules <folder>` prints the same review of a recorded journal.

**`goal`** — `availability`, `groups` (docs/phase-4-review-plan.md §4j).
- The figures that belong to the scenario's own goal. The tile starts **hidden** like the review: it is shown from the edit bar, or by opening its page.
- `availability` is `ok`; `no-live` (no live line yet); or `no-goal` (the live line lists no win objective that has figures, or the journal is from before the plugin wrote objectives). A host from before the tile sends none, and the overlay reads that as `no-live` with no groups.
- A group, one for each kind of win objective listed (two kill objectives are one group): `kind, title, note, columns, rows`.
  - `kind` is `reach`, `kill`, `loot` or `survive`; an objective with no figures (destroy objects, plates, escape) has no group. `note` is how far the objective has got, or what the figures leave out ("The figures cover every enemy, not only the bosses."); null when there is nothing to add.
  - A column is `key, label, unit`; `unit` is `count`, `signed` (drawn with its sign), `percent` (a fraction from 0 to 1) or `round`. A unit the overlay does not know is drawn as a plain count.
  - A row is `id, name, isSummon, cells`; `cells` are in the order of the columns, and null is "not known" or "never" (drawn as a dash). Every character has a row; a summon only when it has something to show.
  - `reach` has `gained`, `togo` and `round`, rows for the characters only, and no rows at all while no goal hex is revealed (the note says so). `kill` has `share`, `kills` and `damage`. `loot` has `loot`. `survive` has `prevented`, `taken` and `healing`.

**`moments`** — `availability`, `top`, `newest`, `all`, `series` (docs/phase-4-review-plan.md §4k).
- The moments of the scenario that made a difference the stats do not show. The tile starts **hidden** like the review and the goal; its full view (`Shift+F9`, then Key moments) draws the timeline. A host from before the tile sends none, and the overlay reads that as no moments yet.
- `availability` is `ok`, or the rules state that stops the sizing in win chance (`loading`, `missing`, `failed`): the moments are still found from the events, and sized in health.
- A moment, in `top`, `newest` and `all`: `kind, round, text, size, unit, classId`.
  - `kind` is `kept-in` (a heal after which the healed character's lowest health, to the end of the next round, less what the heal restored, would have been zero or below), `kill` (a monster the party killed before the game said it had played, from which the Threat forecast expected 3 damage or more), `shield` or `cards` (a hit a character survived only because of a shield, or the cards they lost), `exhaustion`, or `swing` (a round that moved the win chance by ten points or more).
  - `size` is what the moment changed in the win chance, in `unit` `points`; or, where the chance has no model, what it was worth in health (`unit` `health`): the health restored, shielded or avoided, or the damage expected of the monster. An exhaustion always shows, with a size of 0 when the chance cannot say. A moment shows at 5 points or 5 health. `text` is the moment in a sentence, with names.
  - `classId` is the character it is credited to (the healer, the killer, the one kept in or exhausted); null for a swing.
- `top` is the biggest three (those sized in points before those sized in health); `newest` is the latest moment while it is from the round under way or the one before, else null; `all` is every moment in order of round.
- `series` is the win chance at the start of each round, `{ round, chance }` with `chance` null where the goal has no model; empty without the rules data.

**`records`** — `availability`, `campaignKnown`, `played`, `characters` (docs/phase-4-review-plan.md §4l).
- How each character of the party is doing against its own bests in the campaign. The tile starts **hidden**; its full view (`Shift+F9`, then Records) tables every stat. The same figures put a star beside a damage, kill, shield or heal figure in the Damage and Support tiles, and a "New record" line above the moments in the Key moments tile. A host from before the tile sends none, and the overlay reads that as records off.
- `availability` is `ok`, or `off`: the host was started without `--records-dir` (the overlay passes `<data folder>\records` for a live game and none for a replay), and nothing is kept or compared.
- `campaignKnown` is false when the journal names no campaign (one from before plugin 0.4.0): its scenarios are kept together as "No campaign", apart from every named campaign's, and a scenario cannot be told from another.
- `played` is how many scenarios of the campaign have finished (won or lost) and are in the records.
- A character is `classId, name, figures`; `figures` has one entry for each stat, in the order the page lists them: `stat, now, best, bestScenario, bestHere, isNew`.
  - `stat` is `damage`, `kills`, `killsBeforeAct`, `biggestHit`, `damageInRound`, `healing`, `shielded`, `assists`, `conditionDamage`, `damageTaken` or `xp`. `biggestHit` and `damageInRound` are the largest of something (the biggest effective hit on a monster, the most effective damage done in one round); the rest are totals for the scenario.
  - `now` is this scenario's figure so far (a scenario played over two launches adds the earlier part in).
  - `best` is the best figure of any finished scenario of the campaign, and `bestScenario` the game's ID of the scenario it was set in; both null when the character has none. `bestHere` is the best of an earlier finish of this same scenario; null when there is none, or when the journal did not name the scenario.
  - `isNew` is true when `now` beats `best` and `best` is above zero: a new record needs an earlier figure to beat. A new high of `damageTaken` is flagged like the rest, and the overlay leaves it unmarked.
- Only a win or a lose counts. A scenario the players resigned from keeps nothing; one still going when the host ended is kept as unfinished and counts for nothing until a later launch carries it on to its end.
- **The store.** One file per campaign, `<records folder>\<campaign letters and digits>-<hash>.json`, written aside and moved into place as the session files are: `{ v, campaign, attempts: [{ id, scenarioId, result, when, characters: { <classId>: { <stat>: <figure> } }, continues }] }`. `id` is the journal file and the scenario's index in it, so reading a journal again updates the same attempt. Only class IDs, scenario IDs and the campaign's random run key are written: no player or party name. A file that cannot be read is set aside as `.unreadable` and the records start again.

**`team`** — `availability`, `party`, `judged`, `rows`, `evidence`, `turns`, `pending` (docs/phase-4-play-plan.md §4p).
- How the party played together. The tile starts **hidden**; its full view (`Shift+F9`, then Team) lists every judged turn and every evidence line. A host from before the tile sends none, and the overlay reads that as nothing found yet; a host from before the judged turns sends no `pending`, and no `ownGain` or `aimMatched` on a turn, which read as 0, 0 and true.
- `party` is the party's teamwork, 0 to 1: the sum of the gains of every judged turn over the sum of their ranges (never an average of percentages); null while no turn has been judged. `judged` is how many turns that is. `pending` is how many turns the host knows of and has not judged yet (it judges one at a time, the latest round first, and stands aside while F10 is being worked out).
- A row is `id, name, teamwork, judgedTurns, selfishTurns, helped, heldBack, worstSelfish`. `teamwork` is the character's own score (the same sums over its own turns), null with no judged turn. `helped` has `healingGiven, shieldAssist, damageAssist, healAssist, cleanseAssist, recoverAssist, controlledDamage, killsBeforeAct`, each in its own unit and never added together. `heldBack` counts the evidence lines the character is the first actor of. `worstSelfish` is the sentence for its costliest selfish turn ("Round 4: gained 6.3 more for itself, and the team gave up 3.5"), null when it has none.
- A turn is `round, id, name, played, bestForTeam, gain, cost, selfish, ownGain, aimMatched`, ordered by round and then party order, figures in health rounded to a hundredth. `gain` is what the turn gave the team above the worst turn weighed (all of the range when it was as good as the best); `cost` is what it gave up against the best (0 within the tie); `ownGain` is what it gave the character's own figures against the team's best turn; `selfish` is true when it gained for the character and cost the team more than 1. `aimMatched` is false when the monsters the journal shows hit did not select one of the turns weighed, so the best turn with the same cards was judged in its place.
- An `evidence` line is `kind` (`no-target` or `element`), `round`, `actor`, `other` and `text`: what the journal shows one character may have left another unable to do. It says what was found, not who is at fault.
- `GhCoach.Host team --journal <file> --rules <folder>` prints the same figures for a recorded journal, with the time each turn took.

### `pong`
```json
{"v":1,"type":"pong","id":42}
```

### `advice`
The answer to "what should I do next?" (docs/phase-3-plan.md, P3-M6). It is **not part of `state`**: the tiles are a function of the journal, this is the answer to one question asked at one moment, and it takes seconds (the plan's budget is 3 s, split between the characters advised). Exactly one `advice` comes back for every `ask`, with the same `id`; when its `planFollows` is true a [`plan`](#plan) with that `id` comes after it.
```json
{"v":1,"type":"advice","id":42,"status":"answer","message":null,"advice":{"round":3,"phase":"ActionSelection","provisional":false,"note":null,"millis":812,"characters":[…]}}
{"v":1,"type":"advice","id":43,"status":"busy","message":"The last question is still being worked out.","advice":null}
```
- `status` is `answer`, or why there is none: `busy` (another ask is being worked out; one at a time), `no-scenario`, `rules-loading`, `rules-missing`, `rules-failed`, `failed` (the advisor threw; the details are in the host's stderr, not here). `message` is a plain sentence for every status but `answer`; `advice` is null unless the status is `answer`.
- `advice`: `round`, `phase` (the live line's), `provisional`, `note`, `millis`, `characters`, `planFollows`. A host from before the party plan does not send `planFollows`, and the overlay reads that as false.
  - `provisional` is true when the journal did not name who is acting yet (a character's first turn in a scenario), so the advice is for every character of yours that has cards to play. Once a character has acted once, the game's turn events name it.
  - `note` says what to know about whose advice this is, or why there is none: a monster's turn, a summon's, a character whose cards are not listed to you. `characters` is empty then.
- A character: `classId, name, mode, unavailable, weighed, possible, complete, notPriced, plays`.
  - `mode` is `selection` (which two cards to take into the round: the plays are pairs of cards) or `turn` (how to play the two cards chosen: the plays are orders of halves). It follows the live phase: `SelectAbilityCardsOrLongRest` is a selection, anything else a turn.
  - **Honest mode:** only a character whose cards the live line lists is advised. In co-op the line counts another player's cards and does not list them, so that player never appears here.
  - `unavailable` is why a character has no plays (no map line yet, one card left to play, a card the rules don't have); `plays` is empty then. `weighed` of `possible` turns (or pairs) were weighed before the time ran out; when `complete` is false the best play may be one that was not weighed. `notPriced` names, once each, effects the plays leave out of their price (conditions, summons…): a play that gives these up looks better than it is.
- A play (at most three, best first): `title, steps, damage, kills, healing, damageTaken, nextRound, staminaTurns, score, why, progress, opensDoor, cards, lead, rest`.
  - `title` names the cards and halves in the order played; `steps` has a line for each half and for each summon it commands.
  - `cards` (docs/phase-4-plan.md §4e) is the halves the play uses, in the order played, so the overlay can draw each card from the [`catalogue`](#catalogue): `cardId`, `slot` (`top` or `bottom`: the half played), `order` (1 for the half played first, 2 for the second), `isDefault` (the half is not the card's own: it is the default attack 2 or move 2 of that slot), `loses` (the half sends the card to the lost pile) and `item` (the name of the item that makes the half, or null). A card selection's play has the halves of the best turn of the pair of cards (so both cards, a half of each); a turn has the two halves chosen; the advice for a character's second half is the one half, with `order` 2. A long rest has none.
  - `lead` is the card of the pair whose initiative the character acts at, `{ cardId, initiative }`: sent for a card selection and for a short rest (which plays a pair too), and null otherwise (a turn's initiative was chosen at the card selection already; a long rest has no pair). `rest` is `long` for a long rest, `short` for a short rest, and null for any other play. A host from before §4e sends none of the three, and the overlay reads them as an empty list and nulls, and shows the play's words alone.
  - `damage` and `kills` are expected values; `healing` is health really missing; `damageTaken` is what the party is still expected to take from the monsters after the play, less the shields it gives; `staminaTurns` is what the play's lost cards take away in card-playing turns (0 when every card is discarded). Every figure of a play, `nextRound` and `score` too, is rounded once, to one decimal and away from zero, by the same helper the sentence uses (`Shown`), so a tile shows what `why` says, and a difference in `why` is the difference between the two figures shown.
  - `nextRound` is what the play does for the round after this one (docs/phase-3-plan.md §3g, Step 2): the damage the monsters it kills would have done; what the songs it leaves up take off, deal and heal, less what the songs it replaces would have; and a song slot it takes, when that keeps a song she holds from going unsung. It is measured against the monsters' reply for next round on the board as it stands, with every monster acting. Conditions count here too (§3h): the later hits of a Poison put on a monster, the damage a Wound put on a monster does at its turns this round and next, and a Curse's share of next round, what a cure or a Poison put on the party changes (a cure of an ally's Wound also saves the 1 damage at each of that ally's turns to come), and what a Stun, Disarm, Immobilize or Muddle on a monster that has had its turn saves. It is negative when the play gives up more than it gains: a song replaced by a weaker one, damage to a monster that a retaliate song on the board would have finished anyway, or a stunned monster that would have attacked into a retaliate song. It is 0 when nothing was priced for next round. A host from before Step 2 does not send it, and the overlay reads that as 0.
  - `score` is health traded: `damage` plus `healing`, less `damageTaken`, plus `nextRound`. It ranks the plays. `why` is a template over these figures and the play next to it, so every number in it is on the tile; nothing in it is guessed.
  - `progress` (whole hexes; negative when the play leaves them farther off, and the tile shows it only above 0) is how much nearer the play leaves the acting character to where they are heading (docs/phase-3-completion-plan.md §3s): their own goal hex of a reach objective; else, with no enemy in view, the nearest loot token of a loot objective, or the one door the party goes to. `opensDoor` is true when the play opens that door with the whole party at it. Both are part of `score` at a round of the character (in health) over the hexes they usually move in a turn. A host from before §3s does not send them, and the overlay reads that as 0 and false.

### `plan`
The second answer to an `ask` (docs/phase-3-party-plan.md §3v), when every character's cards are listed and there is more than one character (solo play, or online when the sharing choice lists the allies' cards; docs/phase-4-plan.md §4d D2): at a card choice, the characters' cards chosen together; on a turn, the acting character's best turns weighed with the turns your other characters take after it. A card choice's plan takes up to 10 s; a turn's, well under 3 s.
```json
{"v":1,"type":"plan","id":42,"plan":{"mode":"selection","summary":"The Soothsinger takes … instead of …, and so acts after the Hound. Together that is worth 3.4 more than each character's own best.","value":14.2,"ownValue":10.8,"timedOut":false,"millis":4210,"characters":[{"classId":"SoothsingerID","name":"Soothsinger","changed":true,"title":"…","steps":["…"]}]}}
{"v":1,"type":"plan","id":43,"plan":null}
```
- `plan` is null when there turned out to be none (it failed, or there was nothing to weigh), so nothing waits for one.
- `mode` is `selection` or `turn`. `summary` says what it changes and what that gains. `value` is what the round comes to with the plan and `ownValue` with each character's own best (on a turn: with the advice's first play), both in health and rounded as every figure is. `timedOut` is true when the time ran out before every candidate was tried.
- `characters` is in the order they act: every character the plan chooses for at a card choice, the acting one on a turn. `changed` is true when it differs from that character's own advice; `title`, `steps`, `cards`, `lead` and `rest` are as for a play. `ally` is true for another player's character (its cards are listed, the choice is not yours: what is said for it is a suggestion to pass on), and `fixed` is true for an ally that has chosen its cards already: the plan keeps them and weighs the rest of the party around them, so a fixed seat is never `changed`. A host from before §4d D2 sends neither, and the overlay reads that as your own character. At a card choice they are what the character's own advice writes for the same cards, not a turn from one of the rounds played forward.
- An `ask` sent while a plan is being worked out is taken, and drops that plan: no `plan` comes for the earlier `id`.

### `catalogue`
Every ability card of the party's classes, drawn as data (docs/phase-4-plan.md §4d), so the overlay can show any card the advice names. It is **not part of `state`**: the state is small and goes out four times a second, the catalogue is 100 KB or so and changes only with the rules or the party.
```json
{"v":1,"type":"catalogue","classes":[{"classId":"BeastTyrantID","name":"Beast Tyrant","cards":[{"id":499,"name":"Blood Hunger","level":"6","initiative":42,"top":{"pile":"lost","persistent":true,"round":false,"xp":0,"tracker":5,"rows":[[{"t":"text","v":"After your bear's next five attacks, it performs a \"Heal"},{"t":"icon","v":"Heal"},{"t":"text","v":"2, Self\" action."}]]},"bottom":{"pile":"discard","persistent":false,"round":true,"xp":1,"tracker":0,"rows":[[{"t":"text","v":"Command"}],[{"t":"text","v":"Shield"},{"t":"icon","v":"Shield"},{"t":"amount","v":"1"}]]}}]}]}
```
- It is sent once the rules have loaded and a state names the party's characters, ahead of that state, and again whenever the rules are loaded again or the party's classes change. A scenario with the same party does not send it again. The overlay's main process keeps the latest one and pushes it when the page loads, and the page also asks for it (`getCatalogue`) when it starts listening: a push made while the page was still starting is lost, and unlike the state, which goes out four times a second, the catalogue is not repeated.
- `classes` holds each of the party's character classes the rules know, in the order the characters first appear; a class the rules don't have is left out, and with none there is no message. `cards` is every ability card of the class in card ID order, not only the ones held.
- A card: `id`, `name` (the English name; "Card N" when the language file has none), `level` (`"1"`, `"X"` or a number, as the game writes it), `initiative`, and its two halves.
- A half: `pile` (where the card goes after the half is used: `discard`, `lost` or `permanently-lost`), `persistent` (the half stays on the board: an active bonus, song, doom or augment), `round` (a bonus for the rest of the round), `xp`, `tracker` (the boxes of its XP tracker; 0 for none) and `rows`, from top to bottom. The game's spacer rows and enhancement marks are left out.
- A row is a list of segments: `{"t":"text","v":…}` words, `{"t":"icon","v":…}` an icon named as the game names its sprite (`Attack`, `Range`, `Muddle`, `Fire`), and `{"t":"amount","v":…}` a number the card gives, read from the card's own abilities. A number that could not be found is `"?"`; the real export has none. An overlay that meets a segment kind it does not know draws it as text.
- A summon's row is a summon icon and its name followed by the card's own words about it; the summon's health, move and attack are not on the face.

## 3. Messages to the host
| `type` | Body | Effect |
|---|---|---|
| `ping` | `id` (integer) | the host answers with a `pong` carrying the same `id` |
| `ask` | `id` (integer) | the host works out what to do next from the journal as it stands and answers with an `advice` carrying the same `id`, later, and then a `plan` when the `advice` says one follows. The reading of commands is not held up meanwhile |
| `shutdown` | none | the host writes its session file, then exits with code 0 within a second |

Closing stdin does the same as `shutdown`. A line the host doesn't understand (not JSON, no `type`, a `ping` or `ask` without an `id`, an unknown type) is skipped.

## 4. Starting the host
```
GhCoach.Host live   --journal-dir <dir> [--rules <dir>] [--ruleset campaign|guildmaster] [--sessions-dir <dir>]
GhCoach.Host replay --journal <file> [--instant | --phase-delay-ms <n>] [same options]
```
- `--rules` defaults to the game's `ModdingExport` folder under the user's profile; `--sessions-dir` to `%LOCALAPPDATA%\GhCoach\sessions`.
- `replay` waits 300 ms after each phase line by default, so the overlay moves like a game being played, and stays up after the file ends. With `--instant` it reads the rules first, replays the whole file, sends the final `state` and `status`, writes the session files and **exits by itself**.
- Exit codes: 0 normal, 1 a runtime error (an instant replay's journal couldn't be read), 2 bad command line (the message and usage go to stderr).

## 5. Session files
At the end of each scenario the host writes `<sessions-dir>\<journal name>-s<n>.json`:
```json
{"v":1,"journal":"journal-20261119-100000-1.ndjson","scenario":{…},"tiles":{…}}
```
`scenario` and `tiles` are exactly the shapes in `state`. A file is written when a scenario finishes, again when it ends (the next scenario begins, the journal ends, or the host exits), and replaces the earlier one atomically. Files for scenarios that ended while the rules were still loading wait until they have loaded. A replay writes the same files a live run did, which is how the two are compared. The `review` tile in a file holds what was judged by the time it was written, which is the whole scenario when the player is slow to leave it; an instant replay (`replay --instant`) does no review, so its files have an empty one.

## 6. Keeping both sides in step
`tests/fixtures/protocol/*.json` hold one message each. A C# test regenerates them and fails if the host's output differs (`GHCOACH_UPDATE_GOLDEN=1` rewrites them; review the diff). The overlay's tests parse the same files with the zod schemas, so a change on either side fails a test.
