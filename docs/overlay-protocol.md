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
{"v":1,"type":"state","seq":17,"scenario":{…},"tiles":{"board":{…},"damage":{…},"support":{…},"pace":{…},"deck":{…},"threat":{…},"win":{…},"cards":{…}}}
```
- `seq` rises by one with each `state` the host sends. The state is **complete every time**: a tile is replaced, never patched.
- `scenario`: `segment` (1-based within the journal file), `round`, `phase` (or `null`), `resumedAtRound` (set when the journal began mid-scenario, so totals start there; else `null`), `finished`.
- Every ratio is a **fraction from 0 to 1**, rounded to four decimals. `null` means "not known yet" (nothing to divide) and is drawn as a dash.
- Rows are party members in order of first appearance in the scenario (the game's own player order changes). `id` is the game's class ID and the row's stable key; `name` is the display name, or the ID until the rules data has loaded. `isSummon` marks a hero summon's row.

**`board`** — `hasLive` (false until the journal has a `live` line), `monsters`: `[{faction, count, health}]` (faction is `enemy`, `ally`, `enemy2` or `neutral`; `health` is the group's total), `strongElements` and `waningElements` (names, sorted).

**`damage`** — `rows`: `id, name, isSummon, effectiveDamage, overkill, overkillShare, kills, killsBeforeAct, killsBeforeActShare, conversion, luck, luckAttacks`. Then `firstRound` and `byRound`: effective damage per round (overkill left out) from `firstRound` on, 0 for rounds with none (the sparkline).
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
  - `afterReshuffle` says the draw pile is empty, so everything describes the deck as it will be after the reshuffle.
  - `odds` has one entry per base attack 1 to 6: `{baseAttack, normal, advantage, disadvantage}`, each `{average, chanceOfZero}`.

**`threat`** — `availability`, `round`, `acting`, `modelledShare`, `rows` (P2-M4, [phase-2-plan.md](phase-2-plan.md) §3c).
- What the monsters still to act this round are expected to do to each character and summon, from the monster-AI port: for every monster that has not acted, every card its deck may still draw (the cards played since its last reshuffle are taken off), weighted by the monster attack modifier deck.
- `availability` is `ok`; `no-live` (no `live` line yet); `no-map` (the plugin has written no `map` line); or the rules state that stops it: `loading`, `missing`, `failed`.
- `acting` is the number of monsters still to act; with 0 the rows are all zero and the overlay says so. `modelledShare` (0 to 1) is the share of (monster, card) cases the forecast could model; cards with a summon, a second attack and the like add no damage, so below 1 the damage is an under-estimate.
- A row (characters and hero summons only): `id, name, isSummon, health, expected, chanceHit, chanceDown, sources`. `expected` is the expected damage before shields; `chanceHit` the chance of any damage; `chanceDown` the chance the damage is at least `health` (0 when the health is not known). `sources` lists the monster kinds behind `expected` (`{id, name, expected}`, most damaging first; the normal variant's id, since normal and elite share a deck).

**`win`** — `availability`, `round`, `chance`, `result`, `objectivesKnown`, `firstRound`, `byRound`, `objectives`, `drivers` (P2-M5, [phase-2-plan.md](phase-2-plan.md) §3d).
- The chance the party wins, from a hand-tuned damage race, with the objectives it is judged against.
- `availability` is `ok`; `over` (the game's finished event is in the journal; `result` is `win` (`chance` 1), `lose` (0) or `resign`, the party quit (`chance` null, and the tile says "Surrendered")); `no-live`; `unmodelled` (a required objective has no model, so there are objectives and no chance); or the rules state that stops it: `loading`, `missing`, `failed`.
- `chance` is 0 to 1, or null when there is none to show. `objectivesKnown` is false when the journal doesn't list objectives (an older plugin), so the usual "kill all enemies" win is assumed.
- `byRound` is the chance at the start of each round from `firstRound`; a round without one repeats the one before.
- An objective row: `type, result, complete, optional, progress, detail, modelled`. `result` is `win` or `lose` (what happens when it is met); `progress` is 0 to 1 or null; `detail` is text such as "round 7 of 10" or "3 of 5"; `modelled` says whether the chance takes it into account.
- `drivers` (null when there is no chance): `damageNeeded, roundsToSurvive, partyDamagePerRound, roundsNeeded, roundsLeft, limitKind, limitedById, limitedByName`. `limitKind` is `cards` or `health` (a character, named), `characters` (enough fall) or `deadline` (a round limit). With `cards`, `roundsLeft` counts the rounds the character's cards pay for, long rests included (P3-M1). `roundsNeeded` is null when the party can't finish in time.

**`cards`** — `availability`, `characters` (P3-M2, [phase-3-plan.md](phase-3-plan.md)).
- What each card a character holds is worth, both halves, and what losing it costs. The overlay's Cards tile shows each character's best attack and best heal or shield; its full view (`Shift+F9`, then Cards) shows every card.
- `availability` is `ok`; `no-live` (no `live` line yet); or the rules state that stops it: `loading`, `missing`, `failed`.
- A character (in the tiles' member order): `id, name, hidden, deckKnown, unknownCards, cards`.
  - `hidden` is true when the journal doesn't have the character's modifier deck (co-op honest mode: only your own is written); `cards` is then empty.
  - `deckKnown` says the damage is worked out from the modifier cards left in the deck; false means the printed number.
  - `unknownCards` counts the held cards the rules data doesn't have; they are left out of `cards`.
- A card: `id, name, initiative, inRound, top, bottom`. The cards played this round come first (`inRound` true), then the hand, each group by id.
- A half: `damage, heal, shield, retaliate, move, lostTurns, pile, unpriced`.
  - `damage` is the expected damage to one target: the attack over the modifier cards left (perks, items and the board are not counted). `heal`, `shield`, `retaliate` and `move` are the printed amounts. Values are rounded to three decimals.
  - `pile` is where the card goes after this half: `discard`, `lost` or `permanently-lost`. `lostTurns` is what losing it costs in card-playing turns (0 for `discard`), from the same hand and discard counts as the Pace tile's `lostCardCost`.
  - `unpriced` names, once each, the effect types on the half that carry no value yet (such as `Wound` or `AddActiveBonus`).

### `pong`
```json
{"v":1,"type":"pong","id":42}
```

### `advice`
The answer to "what should I do next?" (docs/phase-3-plan.md, P3-M6). It is **not part of `state`**: the tiles are a function of the journal, this is the answer to one question asked at one moment, and it takes seconds (the plan's budget is 3 s, split between the characters advised). Exactly one `advice` comes back for every `ask`, with the same `id`.
```json
{"v":1,"type":"advice","id":42,"status":"answer","message":null,"advice":{"round":3,"phase":"ActionSelection","provisional":false,"note":null,"millis":812,"characters":[…]}}
{"v":1,"type":"advice","id":43,"status":"busy","message":"The last question is still being worked out.","advice":null}
```
- `status` is `answer`, or why there is none: `busy` (another ask is being worked out; one at a time), `no-scenario`, `rules-loading`, `rules-missing`, `rules-failed`, `failed` (the advisor threw; the details are in the host's stderr, not here). `message` is a plain sentence for every status but `answer`; `advice` is null unless the status is `answer`.
- `advice`: `round`, `phase` (the live line's), `provisional`, `note`, `millis`, `characters`.
  - `provisional` is true when the journal did not name who is acting yet (a character's first turn in a scenario), so the advice is for every character of yours that has cards to play. Once a character has acted once, the game's turn events name it.
  - `note` says what to know about whose advice this is, or why there is none: a monster's turn, a summon's, a character whose cards are not listed to you. `characters` is empty then.
- A character: `classId, name, mode, unavailable, weighed, possible, complete, notPriced, plays`.
  - `mode` is `selection` (which two cards to take into the round: the plays are pairs of cards) or `turn` (how to play the two cards chosen: the plays are orders of halves). It follows the live phase: `SelectAbilityCardsOrLongRest` is a selection, anything else a turn.
  - **Honest mode:** only a character whose cards the live line lists is advised. In co-op the line counts another player's cards and does not list them, so that player never appears here.
  - `unavailable` is why a character has no plays (no map line yet, one card left to play, a card the rules don't have); `plays` is empty then. `weighed` of `possible` turns (or pairs) were weighed before the time ran out; when `complete` is false the best play may be one that was not weighed. `notPriced` names, once each, effects the plays leave out of their price (conditions, summons…): a play that gives these up looks better than it is.
- A play (at most three, best first): `title, steps, damage, kills, healing, damageTaken, nextRound, staminaTurns, score, why`.
  - `title` names the cards and halves in the order played; `steps` has a line for each half and for each summon it commands.
  - `damage` and `kills` are expected values; `healing` is health really missing; `damageTaken` is what the party is still expected to take from the monsters after the play, less the shields it gives; `staminaTurns` is what the play's lost cards take away in card-playing turns (0 when every card is discarded). Every figure of a play, `nextRound` and `score` too, is rounded once, to one decimal and away from zero, by the same helper the sentence uses (`Shown`), so a tile shows what `why` says, and a difference in `why` is the difference between the two figures shown.
  - `nextRound` is what the play does for the round after this one (docs/phase-3-plan.md §3g, Step 2): the damage the monsters it kills would have done; what the songs it leaves up take off, deal and heal, less what the songs it replaces would have; and a song slot it takes, when that keeps a song she holds from going unsung. It is measured against the monsters' reply for next round on the board as it stands, with every monster acting. Conditions count here too (§3h): the later hits of a Poison put on a monster, the damage a Wound put on a monster does at its turns this round and next, and a Curse's share of next round, what a cure or a Poison put on the party changes (a cure of an ally's Wound also saves the 1 damage at each of that ally's turns to come), and what a Stun, Disarm, Immobilize or Muddle on a monster that has had its turn saves. It is negative when the play gives up more than it gains: a song replaced by a weaker one, damage to a monster that a retaliate song on the board would have finished anyway, or a stunned monster that would have attacked into a retaliate song. It is 0 when nothing was priced for next round. A host from before Step 2 does not send it, and the overlay reads that as 0.
  - `score` is health traded: `damage` plus `healing`, less `damageTaken`, plus `nextRound`. It ranks the plays. `why` is a template over these figures and the play next to it, so every number in it is on the tile; nothing in it is guessed.

## 3. Messages to the host
| `type` | Body | Effect |
|---|---|---|
| `ping` | `id` (integer) | the host answers with a `pong` carrying the same `id` |
| `ask` | `id` (integer) | the host works out what to do next from the journal as it stands and answers with an `advice` carrying the same `id`, later. The reading of commands is not held up meanwhile |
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
`scenario` and `tiles` are exactly the shapes in `state`. A file is written when a scenario finishes, again when it ends (the next scenario begins, the journal ends, or the host exits), and replaces the earlier one atomically. Files for scenarios that ended while the rules were still loading wait until they have loaded. A replay writes the same files a live run did, which is how the two are compared.

## 6. Keeping both sides in step
`tests/fixtures/protocol/*.json` hold one message each. A C# test regenerates them and fails if the host's output differs (`GHCOACH_UPDATE_GOLDEN=1` rewrites them; review the diff). The overlay's tests parse the same files with the zod schemas, so a change on either side fails a test.
