# Phase 4, part 1: predictions, cards and the plugin

> **Written 2026-12-18** at your request ("I need you to plan these changes", then "continue with the design"), from your list: card prediction (predicted against played, the sharing guard, the cards on each play, what a play sets up), statistics (stats for the scenario's goal, Poison and Wound damage), key moments, the Bandits in the Support tile, records per campaign, the win chance's reasons, the home screen's default tile sizes and every character's cards. **Designed only; nothing is built.**
> This part has §0 and §4a to §4g. [Part 2](phase-4-review-plan.md) has §4h to §4l: the win chance's reasons, Poison and Wound, stats for the goal, key moments and records.
> It starts Phase 4's numbering. Phase 3's steps are §3a to §3y ([phase-3-plan.md](phase-3-plan.md), [phase-3-completion-plan.md](phase-3-completion-plan.md), [phase-3-party-plan.md](phase-3-party-plan.md)). `journal-format.md` has its own sections §4 and §4a: it is always named with them. The roadmap's Phase 4 also lists Claude coaching (explanations and debriefs by an LLM); that is not designed here.
> Game facts come from the decompile in `decompiled/`, cited by file and line. **It is the game's code: never commit, quote at length or share it.** Card facts come from the export (`tools/rules-oracle/export`), and play facts from the 12 journals in `captures/raw`. Code facts cite the working tree of 2026-12-18. **Read each cited line before building on it** (the lesson of §3n: a cited fact can be wrong).
> The rules of [phase-3-plan.md §4](phase-3-plan.md) hold for every step: honest mode by default, the latency budget, tests first. A step that changes advice is measured as §3i was: every test green, the top turns that change with the six largest printed, agreement by class, the p95 gates it names, and the printed cases read as right before it ships.

## 0. Where everything stands

### Your question: do the predictions count what a play sets up for later rounds?

**Partly.** Beyond the turn itself, the advisor counts these:
- **Next round** (§3g Step 2, `Advisor/RoundAhead.cs`):
  - the damage a monster the play likely kills would have done;
  - the songs it leaves up;
  - a song slot.
- **Conditions:**
  - Wound and Poison on monsters, until cured, for at most 2 rounds (`Conditions/Horizon.cs`, `K` = 2, §3i item 15);
  - Stun, Disarm, Immobilize and Muddle, for the monster's next turn (§3h).
- **Summons it places:** their turns over the rounds they are expected to live, at most `min(2, R − 1)` (§3q, `Summons/SummonWorth.cs`).
- **Bless and Strengthen on an ally:** that ally's next attack (§3q).
- **Cards:**
  - a lost card costs the turns it takes from the scenario's pace (`ScenarioPace`, §3i Step 3);
  - recovered cards give those turns back.
- **The empty room:** progress toward a goal hex or a door (§3s).

**Not counted: persistent bonuses that fire on later turns.** Two such cards were left on the "not priced" list over your recorded games (§3q's table: `AddActiveBonus (499, 300)`, in 16 turns and 1 card choice):
- **Blood Hunger, top (card 499):**
  - it reads "After your bear's next five attacks, it performs a Heal 2, Self action" (`LanguageExport.csv` key `499_T`; `499_BeastTyrant_BloodHunger.yml`: `Behaviour: DuringActionAbilityOnAttackAbilityFinished`, a tracker of 5);
  - its lost card is charged, but none of its 10 health is counted, so it ranks below what it does.
- **Epidemic, bottom (card 300):** "After each of your Move actions, Poison all adjacent allies and enemies" (`300_B`).

Across all the class cards, the export has many more bonuses with a `Behaviour`. These are counts of `Behaviour:` lines, with round and persistent bonuses together:

| Behaviour | Lines |
|---|---|
| BuffAttack | 40 |
| StartTurnAbility | 9 |
| DuringActionAbilityOnDeath | 9 |
| BuffIncomingAttacks | 8 |
| EndTurnAbility | 7 |
| BuffMove | 6 |
| 24 others | 1 to 3 each |

§4g prices them.

### Found while planning
1. **Co-op:** an ally counts as yours once it has discarded (`LiveAdvisor.cs:346`, `AllyTiming.cs:23`).
   - It then gets rest advice built from its face-up discard pile.
   - Once every ally has discarded, a party plan runs in co-op, against §3w decision 4.
   - Fixed in §4a.
2. **Support:** shields from items are counted twice (`ScenarioStats.cs:158`). The game's `Shielded` already includes `ItemShielded` (`GameState.cs:1313-1320`). Fixed in §4a.
3. **Damage:**
   - an escort's damage (faction Ally) and an Enemy2 monster's damage count as the party's, in the sparkline too (`ScenarioStats.cs:178, 192-196`);
   - the party's damage to Enemy2 monsters isn't counted.
   - Fixed in §4a.
4. **Win tile:** the sentence "(X's cards first)" names the character who lasts *longest* (`LimitedBy`, `PartyOutlook.cs:37-38`), not the first to run out. Fixed in §4h.

### What is covered where

| You asked | Where |
|---|---|
| Compare the prediction with the choice played, per round and per scenario; which was best | §4f |
| Toggle the information-sharing guard so predictions include every ally's choices in multiplayer | §4c (plugin), §4d (engine) |
| Show the actual cards on each option, with the half to play highlighted | §4e |
| Do predictions count future impact, like Blood Hunger's top? | answered above; §4g prices it |
| Load all character cards so the predictions have them | §4d |
| Bandits under the Support stats | §4a |
| Home screen tiles sized to show all their data | §4b |
| Win chance: why it is high or low, and what would improve it | §4h (part 2) |
| Damage full view: Poison and Wound, the damage each caused while active | §4i (part 2) |
| Stats for the scenario's goal, such as assisted movement in an escape | §4j (part 2) |
| Key moments, including impact the stats don't show | §4k (part 2) |
| Records per campaign, with a new record shown | §4l (part 2) |

### The order to build

| # | Step | Size | Needs |
|---|---|---|---|
| 1 | §4a, the bugs | small | nothing |
| 2 | §4b, tiles that fit their data | medium | nothing |
| 3 | §4c, one plugin change (0.4.0) | medium | nothing; checked in the game at your next play |
| 4 | §4d, every character's cards | medium | §4c for allies' cards (older journals read as today) |
| 5 | §4e, the cards on each play | medium | §4d's card faces |
| 6 | §4f, predicted against played | large | §4d, §4e |
| 7 | §4g, what a play sets up | large | §4d's audit of every class |
| 8 | §4h, the win chance's reasons | medium | nothing |
| 9 | §4i, Poison and Wound | small | §4c's condition names (older journals: by pairing events) |
| 10 | §4j, stats for the goal | medium | §4c's move hexes (older journals: positions per phase) |
| 11 | §4k, key moments | large | §4h (its what-ifs), §4i |
| 12 | §4l, records | medium | §4c's campaign key; §4i and §4k for their figures |

Why this order:
- **The bugs come first.** The co-op one would mislead at your first co-op session; the others are wrong numbers today.
- **Fitting tiles comes before the steps that add lines.** Every later step adds rows or sections, and fitting tiles show them without you resizing by hand.
- **The plugin change comes early, in one installer.** Its checks wait for your next play (as §3m's did). Every engine reader also works on older journals, as today.
- **The card steps come before the review**, because the review shows the cards advised and played.
- **The review comes before persistent bonuses**, so the first play with §4g shows its effect round by round.
- **The win chance's reasons come before key moments**, which measure a moment by the same what-ifs.
- **Records come last**, because they collect the figures of the steps before.

### Decisions to agree (my recommendations)
1. **The sharing switch** has three settings:
   - your cards only (the default: today's behaviour);
   - everyone's cards;
   - nobody's.

   You switch it from the tray and the toolbar, and it takes effect at the next phase without restarting the game. While "everyone's" is on, the tiles say so. (§4c)
2. **A prediction every round, without F10.** The host predicts each of your card choices and turns in the background, so the review has a prediction for every round. F10 shows that answer at once when it is ready. (§4f)
3. **"Which was best" uses the advisor's own score of both choices on the same board** (expected values), beside what the played one actually did. A hindsight replay with the monsters' real cards is a second step, once you have seen the first. (§4f)
4. **A tile's height follows its content** until you resize it. Widths are measured on the four-character journals. In a saved layout, the tiles you never resized start fitting. (§4b)
5. **Persistent bonuses are priced over the number of rounds such cards actually stay up in your journals** (their median), not §3i's 2. (§4g)
6. **Records:**
   - they count scenarios that end in a win or a loss;
   - they are kept per campaign, using the game's anonymous campaign ID, and per class;
   - they show each character's best in any one scenario, and their best on each scenario. (§4l)
7. **Key moments:**
   - they are shown in a new tile with the scenario's top three, and a timeline in its full view;
   - there are no pop-ups;
   - a moment's size is the change in win chance it made. (§4k)

---

### 4a. The bugs: monsters in Support, allies counted as yours, shields counted twice, escorts' damage

**Why.** You saw Bandits as rows of the Support tile. Planning found three more faults of the same kind (wrong rows or wrong sums) and one in co-op.

**Game facts.**
- **A command makes its target act as a player.**
  - The game sets `actor.Type = switchType.Value` (`GameState.cs:3445-3449`), and `ControlActorType` defaults to `Player` (`CAbilityControlActor.cs:41`).
  - These events carry the actor's *current* type: moves (`CAbilityMove.cs:1691`), attack modifiers (`GameState.cs:1119`) and conditions (`CAbilityWound.cs:59`).
  - These carry `OriginalType`: damage, heal, XP and end of turn (`GameState.cs:1441-1442, 1464`; `CActor.cs:1711`; `GameState.cs:2418`).
- **Cards that command enemies as `Player`:** the bottoms of the Soothsinger's Throw Voice (354) and Commanding Presence (373), and of the Summoner's Unwavering Hand (237). An area command on a Bandit Guard and a Bandit Archer brings in two bandit classes at once. None of the 12 journals has an enemy under command, so your Bandit journal is the only example.
- **Item shields:** `Shielded` on a damage event already includes the item's part (`GameState.cs:1313-1320` adds the items to `DamageShielded`), and `ItemShielded` repeats that part. All 21 events in the journals with `ItemShielded > 0` have `Shielded` = the card's shield + the item's.

**What the code does.**
- **Rows:** `Members` (`OverlayStateBuilder.cs:59-86`) gives a row to every class that any event types `Player` or `HeroSummon`. It leaves out only classes known to be summons, and never checks monster classes.
  - Damage and Support both use it (`OverlayStateBuilder.cs:127, 162`).
  - The Bandit row is keyed (BanditGuardID, Player) and is all zeros: the monster's own numbers are filed under (BanditGuardID, Enemy).
  - It is named by its ID (`ActorNames.cs:8-11`), and it stays for the rest of the scenario, since the rows are rebuilt from the whole segment at each publish.
- **Shields:** `victim.DamageShielded += Count(entry, "Shielded") + Count(entry, "ItemShielded")` (`ScenarioStats.cs:158`). `CombatMetricsTests.cs:166-172` assumes the two are separate.
- **Party damage:** a hit counts when the victim is `Enemy` and the attacker isn't (`ScenarioStats.cs:178`).
  - So an escort's hits count, and so do an Enemy2 monster's: `CaptiveID` dealt 15 in rounds 12-13 of journal 1027.
  - Hits on Enemy2 monsters don't count.
- **Co-op:**
  - `IsListed` is `HandCards.Length > 0 || RoundCards.Length > 0 || DiscardCards.Length > 0` (`LiveAdvisor.cs:346`; the same test is in `AllyTiming.cs:23`).
  - But the plugin writes every character's discard, lost and active cards, since they are face up (`LiveSnapshot.cs:192-206`; pinned by `LiveSnapshotTests.cs:261-272`).
  - So an ally who has discarded counts as yours:
    - it gets rest advice from its discard pile (`LiveAdvisor.cs:71`, `RestRanking.cs:76-84`);
    - once every ally has discarded, a party plan runs (`LiveAdvisor.cs:127-130`).
  - `LivePlayer.CardsHidden` (`ModifierDeck is null`, `LiveState.cs:35`) is the right test, and nothing uses it.
  - The comments at `LiveState.cs:43, 49` say discard and lost are empty when the cards are hidden. They aren't.

**Built 2026-12-18** (`Host/State/PartyMembers.cs`; the numbers below are as designed, with the one change in decision 1).

**Decisions.**
1. **A row is a party member only.**
   - A class gets a row unless it is known as a monster or a summon. A monster class is one in `rules.Monsters`, one in the live monster list, or one that any event shows typed `Enemy` or `Enemy2` (every other event of a commanded Bandit says what it is).
   - *Changed while building:* the design asked for a class "that the live line lists as a player". That lost the damage of a character the live line no longer lists (the real-journal test `Damage_totals_equal_the_stats_of_the_whole_journal` found 74 points missing), so the live list is not asked.
   - *Why:* an event's type changes under a command; the journal itself shows which classes are monsters.
2. **Shield is `Shielded` alone.**
3. **Party damage is a hit by a party member** (by decision 1's set) on a monster of a hostile faction (`Enemy` or `Enemy2`).
   - An escort's hits are not the party's.
   - *Why:* the tile is the party's.
4. **"Yours" is `!CardsHidden`** until §4c's `yours` flag exists. Then it is `Yours ?? !CardsHidden`.

**Build plan.**
- **A1. `Members` takes the party set** (decision 1).
  - Tests (`OverlayStateBuilderTests`):
    - an `SEventAbilityMove` with `BanditGuardID` typed `Player`, and a `ControlActor` targeting event with `ActedOnType` `Player`, give no row on Damage or Support;
    - the bear test (`:135-151`) still passes;
    - a character with no live line yet gets a row from its events when its class is in `rules.Classes`.
- **A2. The shield sum.**
  - Test: a hit with `Shielded` 3 and `ItemShielded` 1 adds 3.
  - `CombatMetricsTests.cs:166-172` is corrected.
- **A3. Party damage by membership** (decision 3).
  - Tests:
    - an `Ally` escort's hit adds nothing to party damage or the sparkline;
    - a character's hit on an `Enemy2` monster counts;
    - a real-journal test: journal 1027's party total drops by the escort's 15.
- **A4. `IsListed` becomes `!CardsHidden`** in `LiveAdvisor.cs:346` and `AllyTiming.cs:23`, and the comments at `LiveState.cs:43, 49` are corrected.
  - The co-op fixture `Counted(...)` (`LiveAdvisorTests.cs:34-36`) gets a `discard` list.
  - Tests:
    - F10 advises only your character;
    - no party plan follows;
    - the ally's summons use the class prior (`AllyTimingTests.cs:70-79`).
- **A5. A missing actor type.**
  - `Key()` treats a missing type as `Player` (`ScenarioStats.cs:290-291`).
  - Count such events in the 12 journals. If there are none, a missing type gets no key.
  - Test: an event without `ActorType` adds to no row.

**Measured before it ships.**
- Every test green.
- On the 12 journals, Damage and Support have the same rows as before. Their totals differ only by:
  - the item shields (21 events);
  - the escort's 15.
- Once your Bandit journal is copied to `captures/raw`, a test replays it and finds no Bandit row.

**What it leaves out.** A row for an escort; damage the party does to its allies.

---

### 4b. Tiles that fit their data

**Why.** "Default panels on home screen should be sized and fitted to neatly display all the data."
- Today a tile's size is fixed.
- In view mode the content past its edge is cut off, with nothing to show it.
- The Support tile's default height (232) shows four characters and cuts off their summons.

**Built 2026-12-18** (`layout/layout.ts`, `layout/useTileHeights.ts`, `tiles/TileFrame.tsx`, `e2e/tileFit.spec.ts`). Changed while building:
- **The file stays `v: 1`.** `fit` and `placed` are optional fields of a tile; a v1 tile without them is migrated by comparing its size and position with the old defaults (decision 5), so no version bump and no second reader were needed.
- **The title allowance is 40 px** (`HEADER_ALLOWANCE`), plus 22 px of frame, so `tileHeightFor(content)` is the content snapped up to 8 plus 62.
- **The flow pauses while a tile is dragged or resized** (`useTileHeights.hold`). Without it the columns re-laid out under the drag and the dropped tile landed in the wrong place (`layoutLive.spec.ts` found it).
- **The only default width that changed is Damage's: 448 → 528.** Eight rows (four characters and four summons) need 517 px for every column. Every other tile fits at its old width at both sizes, so none was narrowed (a narrower default would only move the tiles of people who have never touched them).
- **The stand-in host repeats its status and state every 250 ms when it is given `--state`,** as the real host does. Said once, they were lost to a page that finished loading after them, and the first test of a run (the slowest start) stayed on "Waiting for the host…". The app itself is not at risk because the real host never stays silent.
- Open: view-mode screenshots read by you, and the re-flow count on a live replay of journal 1712.

**Facts (the overlay).**
- **Defaults:**
  - specs in `layout.ts:43-70`, in multiples of 8;
  - `SNAP` 8, `SCREEN_MARGIN` 16, `TILE_GAP` 16 (`layout.ts:11-15`);
  - `defaultLayout` stacks columns from the right edge, and a tile starts a new column when it would pass the bottom (`layout.ts:92-118`);
  - `fit()` snaps, enforces the minimum and keeps the tile on screen (`:78-89`).
- **Default sizes** (2560×1440, x, y, w×h):

  | Tile | Position and size |
  |---|---|
  | board | 2184, 16, 360×240 |
  | pace | 2032, 272, 512×256 |
  | damage | 2096, 544, 448×288 |
  | support | 1984, 848, 560×232 |
  | deck | 2128, 1096, 416×320 |
  | threat | 1520, 16, 448×288 |
  | win | 1584, 320, 384×312 |
  | cards | 1504, 648, 464×232 |
  | ask | 1488, 896, 480×400 |

  - Column 1 ends at 1416, against a limit of 1424.
  - At 125% and 150% scaling the canvas shrinks and tiles overlap today: 1707×960, 1536×864 and 1280×720.
- **View mode cuts content off:** the panel and body are `overflow: hidden` (`tileFrame.css:6-25`). Edit mode scrolls (`:27-33`).
- **Nothing measures content:** there is no `ResizeObserver` or `scrollHeight` check in the renderer.
- **Saved layouts:**
  - `normalizeLayout` keeps every saved rectangle and adds defaults only for missing tiles (`layout.ts:124-133`);
  - any move, resize or hide saves all nine tiles (`useLayout.ts:79-97, 112-132`);
  - the file is `v: 1` with no migration (`shared/layout.ts:45-50`);
  - so new defaults reach no one who has edited, except through Reset layout.
- **What sets a tile's height:**
  - Damage, Support and Threat: a row per character and per hero summon;
  - Pace: a row per live character;
  - Deck and Cards: a section per character;
  - Win: a row per objective (`OverlayStateBuilder.cs:59-86, 125-181, 183-213`).
- **Deck's base 1–6 table** needs a body of at least 340 px (`tileContent.css:329-338`), so it never shows at the default 320.
- **Tests pin today's flow:** `layout.test.ts:43-53, 57-89, 105-114` and `layoutLive.spec.ts:36-38`.
- **Fixtures:** the golden `state.json` has two characters and a Bear. No fixture has four characters.

**Decisions.**
1. **A tile's height follows its content until you resize it.**
   - Each tile is `fit: 'content'` (the default) or `'fixed'` (once you drag its corner).
   - The width stays the tile's default, or yours.
   - *Why:* rows come and go with the party's size, summons and objectives, so any fixed height is wrong for some party.
2. **Limits:**
   - the content height is clamped between the tile's minimum and the screen's height less its margins;
   - past that, the tile scrolls in view mode as it does in edit mode, with a fade at the bottom edge;
   - nothing is cut off without a sign.
3. **Placement:**
   - tiles you haven't moved (`placed: 'auto'`) flow in the default columns, at their current heights;
   - tiles you moved stay where you put them;
   - the flow runs again only when a height changes by 8 px or more, at most once a second, and never during a drag.
   - *Why:* tiles must not jump at every line.
4. **Default widths are measured,** on the four-character journals (1027 and 1712) at 2560×1440 and 1920×1080. Each width is the smallest multiple of 8 that shows every column.
5. **Layout v2 migration:**
   - a saved v1 tile whose size equals the old default for its display becomes `fit: 'content'`;
   - a saved v1 tile whose position equals the old default becomes `placed: 'auto'`;
   - every other tile keeps its rectangle.
   - *Why:* the tiles you never touched start fitting, and your own arrangement stays.
6. **A Fit button** in the edit-mode title bar, next to ✕, sets a tile back to `fit: 'content'`, `placed: 'auto'` and the default width.
7. **The fit height doesn't change between view and edit mode.** It is measured without the in-tile title, and a fixed allowance is added for it.

**Build plan.**
- **B1. Layout v2** (`shared/layout.ts`). `TileRect` gains `fit` and `placed`; the file becomes `v: 2`; `normalizeLayout` migrates v1 files by decision 5.
  - Tests (`layout.test.ts`):
    - a v1 file at the defaults gives `content`/`auto`;
    - a moved tile gives `user`;
    - a resized tile gives `fixed`;
    - a v2 file round-trips.
- **B2. Measuring** (`TileFrame.tsx`). A `ResizeObserver` watches an inner wrapper with `height: auto` and reports its natural height. When the tile is `fit: 'content'`, `useLayout` makes that the tile's height: rounded up to 8, clamped by decision 2, and the same in both modes (decision 7).
  - Tests (`TileFrame.test.tsx`, observer mocked):
    - a report of 300 sets 304;
    - a fixed tile ignores reports;
    - a report below the minimum gives the minimum;
    - switching modes keeps the height.
- **B3. The flow** (`layout.ts`, `flowLayout(tiles, heights, screen)`). It runs the default columns with the measured heights of `auto` tiles and leaves `user` tiles in place. `useLayout` throttles it (decision 3).
  - Tests:
    - four characters' heights push Deck into column 2 at 1440p;
    - a tile you placed doesn't move;
    - `auto` tiles never overlap at 2560×1440, 1920×1080 or 2048×1152. Overlap at 1707×960 and below is reported, not required to go.
- **B4. View-mode overflow** (`tileFrame.css`): `overflow-y: auto` with the scrollbar hidden, and the class `tile-frame--more` with a bottom fade whenever `scrollHeight > clientHeight`.
  - Test: the class is set only when the content is taller than the tile.
- **B5. Your changes and the Fit button.**
  - A finished resize sets `fit: 'fixed'`; a finished move sets `placed: 'user'` (`TileFrame.tsx:54-69`).
  - The Fit button (decision 6) goes in the edit title bar.
  - Tests in `TileFrame.test.tsx` and `EditBar.test.tsx`.
- **B6. A four-character fixture.**
  - Replay `captures/raw/2026-11-20-journal-1712.ndjson` with `--instant`, and keep the last segment's `tiles` as `tests/fixtures/protocol/state-four.json`.
  - Then edit a copy by hand into `state-four-full.json`, with four characters, two summons and three objectives.
- **B7. Measuring widths**, by a new end-to-end spec `tileFit.spec.ts`.
  - The stand-in host serves `state-four-full.json` at 2560×1440 and at 1920×1080.
  - The spec fails when any `.tile-frame__body` has `scrollWidth > clientWidth`, or a `content` tile under the screen limit has `scrollHeight > clientHeight`.
  - Each tile's default width is set from it (decision 4).
  - `layout.test.ts:57-89` and `layoutLive.spec.ts:36-38` are updated to the new flow.
- **B8. Deck.** A height read from the content can't also depend on the body's height, so the container query at `tileContent.css:329-338` is replaced by today's other rule: the 1–6 table shows when only one deck is visible.
  - Test: one deck shows the table; two don't.
- **B9. Docs:** `architecture.md`'s tile section.

**Measured before it ships.**
- vitest and e2e green; `tileFit.spec.ts` passes at both sizes.
- View-mode screenshots of `state-four-full.json` at both sizes (`GHCOACH_SCREENSHOTS=1`), read as tidy by you.
- A live replay of journal 1712: no tile re-flows more than once per round (re-flows counted in the e2e log).

**What it leaves out.**
- Widths that follow the content: a tile's columns are designed for a width.
- Scaled displays below 2048×1152: they overlap today and still can. The test reports it.
- §4e to §4l add tiles (Review, Goal, Key moments). They flow like the others; on 1080p some columns reach the middle of the screen, and you can hide any tile.

---

### 4c. One plugin change (plugin 0.4.0)

**Why.** Four of your items need facts the journal doesn't carry:
- **the sharing switch**, and which characters are yours once everyone's cards are written (§4d);
- **an ally's cards as soon as it picks them** (§4d, §4f);
- **a key for your campaign and the scenario** (§4l);
- **where a move starts and ends, who a push moved, and which conditions a figure got** (§4i, §4j).

All of it is on the table for everyone, except your allies' hands, which the switch leaves to you. A plugin change needs a new installer, so they all go in one change.

**Built 2026-12-18** (Contracts: `CardSharing.cs`, `SharingFile.cs`, `LineThrottle.cs`, `ScenarioLine.cs`, `CardPrivacy`, `LiveSnapshot`, `ObjectSnapshot`; plugin: `Plugin.cs`; engine: `ScenarioKey`, `LiveState`, `JournalEvent`; overlay: `main/cardSharing.ts`, the tray, `modFlow.pluginFolder`). Version 0.4.0 in `Directory.Build.props` and `overlay/package.json`. C1 to C7 and C9 are done; C8 is done except two parts that move to §4d. Changed while building:
- **The ally-pick postfix only notes the pick.** The game may call `ProxySetStartRoundDeckState` from another thread, so the postfix asks a `LineThrottle` and the plugin's per-frame `Update` (main thread) writes the line. `LineThrottle` keeps the *latest* request instead of dropping the ones inside the 250 ms: a burst of picks ends on the last one, and a phase's own live line settles whatever was owed.
- **`CardPrivacy.ShowCardsOf` has an `out isYours`** that carries the existing "yours now and at the last card choice" rule, so the live line's `yours` and the listing use one source. `All` online lists everyone but still tracks the card-choice set, so switching back to `Yours` in mid-round keeps your own character listed and hides the ally's. A character you control only for a moment is never `yours`, in any mode.
- **A word that is not a mode never turns sharing on** (`CardSharingNames.TryParse` refuses numbers too, which `Enum.TryParse` would take as `All`). An old `ShowAllPlayersCards = false` wins over `CardSharing`: it is the more private reading.
- **The `scenario` line has no `t`** (the plan's example had none), and is written once per `ScenarioState` object and again at `StartScenarioEffects`; the segmenter keeps the latest one per segment. `ScenarioLine.CurrentAdventure` reaches `SaveData.Instance.Global.CurrentAdventureData` inside Contracts because the plugin cannot call the internal member helpers.
- **A push with an unreadable hex keeps its distance** (`[1,null,[4,3]]`) instead of losing the whole list.
- **`LivePlayer.IsMine`** (`Yours ?? !CardsHidden`) is added for §4d; `LiveAdvisor.IsListed` and `AllyTiming` still use `CardsHidden` until §4d switches them over.
- **The overlay's choice is a setting, `cardSharing`,** that the overlay writes to `sharing.json` when it is chosen (file first, then the setting; a failed save puts the old choice back in the file) and puts right whenever a status shows the plugin in place (`sync`). The plugin's folder is `modFlow.pluginFolder`, the same `BepInEx\GhCoach` that `settleJournalFolder` uses; the tray's choices are disabled with a hint while it is unknown.
- **Moved to §4d:** the toolbar's copy of the choice, and the "All hands shared" tile texts. Both need the host to pass `sharing` and each character's `yours` to the overlay, which is §4d's protocol change. *Built since (2026-12-19), see the C8 note under §4d.*

*Still to check:* everything under "Measured before it ships" that needs the game (a play with an installer holding 0.4.0, and co-op with a friend).

**Game facts.**
- **Sharing today:**
  - `ShowAllPlayersCards` is read once, in `Awake` (`Plugin.cs:87-92`).
  - `CardPrivacy.ShowCardsOf` (`CardPrivacy.cs:25-40`) gives everyone's cards offline, only yours online, and nobody's with the setting false.
  - No setting shows an ally's cards online.
- **Your allies' cards are already on your PC.** Online, whenever an ally's start-round card state changes during the card choice, its round cards, hand, discard and lost piles are copied to every player's game:
  - `GHNetworkControllable.cs:561-581` calls `CardsHandManager.ProxySelectRoundCards` (`CardsHandManager.cs:1323-1344`);
  - `CCharacterClass.ProxySetStartRoundDeckState` (`CCharacterClass.cs:1712-1760`) then fills `m_RoundAbilityCards` and `m_HandAbilityCards`.

  So an ally's choice is known before the reveal. The plugin writes lines only at phase changes (`Plugin.cs:138-158`), so today it would show only once everyone has chosen.
- **Campaign key:**
  - `PartyAdventureData.RunSessionID` is a random MD5 made when the party is created (`PartyAdventureData.cs:450, 472`; made on load if missing, `:407-410`) and saved with it (`:289, 373-374`).
  - It is reached through `SaveData.Instance.Global.CurrentAdventureData` (`SaveData.cs:37, 40`; `GlobalData.cs:515-530`).
  - It names no one. `PartyName`, `Owner` and `PartySaveName` (`:68, 130, 221-232`) are personal and stay out.
  - The same object has `GameMode` (`:66`) and `Difficulty` (`:76`).
- **Scenario key:**
  - `ScenarioState.ID` (`ScenarioRuleLibrary/ScenarioState.cs:36`) is set from the scenario definition (`CMapScenarioState.cs:1014`); `Level` is at `:38`.
  - The plugin already reads this object (`Plugin.cs:302`).
  - Only the ID of the scenario being played is written. Names stay out.
- **Online:** `FFSNetwork.IsOnline` (`FFSNetwork.cs:25-39`), already looked up (`Plugin.cs:316-330`).
- **Moves and pushes:**
  - `SEventAbilityMove.MovedFromPoint` and `MovedToPoint` are `TileIndex` values (`SEventAbilityMove.cs:13-23`; `TileIndex.cs:13-17`, fields `X` and `Y`).
  - A push or a pull carries `List<CAbilityPush.PushedActorStats>` (`SEventAbilityPush.cs:15`; `CAbilityPush.cs:33-47`: `Name`, `DistanceMoved`, `MovedFromPoint`, `MovedToPoint`).
  - The plugin's event writer keeps only scalars and lists of scalars (`ObjectSnapshot.cs:72-117`), so all of these are dropped: none appear in the 12 journals.
- **Conditions:**
  - `SEventActor.NegativeConditions` is a `List<NegativeConditionPair>` (`SEventActor.cs:34`; `NegativeConditionPair.cs:15-21`: `NegativeCondition`, `MapDuration`, `ConditionDecTrigger`, `RoundDuration`), dropped by the same rule.
  - So the `ActorApplyNegativeCondition` event keeps only the target's GUID (`CActor.cs:2207-2230`).
  - The applier is on the `SEventAbilityCondition` just before it (`CAbilityPoison.cs:59`, `CAbilityWound.cs:59`).

**Decisions.**
1. **The setting `[Honesty] CardSharing`:**
   - `Yours`, the default: today's behaviour;
   - `All`: every character's cards, online too;
   - `None`: counts only, as `ShowAllPlayersCards = false` is today.

   An old `ShowAllPlayersCards = false` reads as `None`.
2. **Switching without a restart.**
   - The overlay writes `BepInEx\GhCoach\sharing.json` (`{"cardSharing":"all"}`).
   - At each phase change the plugin checks that file's write time, and while the file is there it overrides the cfg. The change takes effect at the next phase line.
   - *Why a file of our own:* the overlay needn't edit BepInEx's cfg format, and the plugin reads it in one place.
3. **Every live line says what was shared, and whose each character is:**
   - the line gets `"sharing": "yours" | "all" | "none"`;
   - each player gets `"yours": true | false`. Online that is `CardPrivacy`'s set; offline every character is yours.
   - *Why:* once allies' cards are written, "listed" no longer means "yours" (§4a A4).
4. **An ally's pick is written when it happens.**
   - A Harmony postfix on `CCharacterClass.ProxySetStartRoundDeckState` writes a live line, with the phase unchanged, while the setting is `All`.
   - At most one line per 250 ms.
   - With `Yours`, nothing new is written.
5. **A `scenario` line, once per scenario** (when the `ScenarioState` object changes, or at the first phase line):

   `{"kind":"scenario","campaign":"<RunSessionID>","mode":"Campaign","difficulty":"Normal","scenario":"<ID>","level":3,"online":false}`

   Any member that can't be read is left out.
6. **Three more shapes in events.** `ObjectSnapshot` writes:
   - a `TileIndex` as `[x,y]`;
   - a `NegativeConditionPair` as its condition's name;
   - a `PushedActorStats` as `[distance,[fx,fy],[tx,ty]]`, without its `Name`.

   Everything else is written as today.
   - *Why these:* positions and conditions are on the table. A pushed figure's name could be a player's name, and the hex it was pushed from identifies it anyway.
7. **Version 0.4.0.** Every new field is optional, and older journals read as before.

**Build plan.**
- **C1. `CardPrivacy.ShowCardsOf(CardSharing mode, …)`:** `All` returns null online (everyone's cards).
  - Tests (`CardPrivacyTests`):
    - `All` online gives everyone;
    - `Yours` online is as today;
    - `None` gives nobody;
    - `Yours` and `All` offline give everyone.
- **C2. `SharingFile`** (Contracts, so it can be tested). It reads `sharing.json`; an unknown or broken file means no override, logged once. The plugin checks `File.GetLastWriteTimeUtc` at each `OnPhase`.
  - Tests:
    - a valid file;
    - a broken file;
    - no file;
    - mode names in any case.
- **C3. `LiveSnapshot.ToJson`** gains `sharing` and `yours`, from a `Func<string, bool>` over `CardPrivacy`'s yours set.
  - Tests (`LiveSnapshotTests`):
    - `yours` true and false online;
    - all true offline;
    - left out when the set can't be read.
- **C4. The ally-pick postfix.** It is found by name with `AccessTools` and fails soft, like `Patch` (`Plugin.cs:98-118`). It runs only in `All` mode, through a rate limiter.
  - The plugin itself has no tests, so the limiter (`LineThrottle`) goes in Contracts, with tests.
- **C5. `ScenarioLine.ToJson(scenarioState, adventureData, isOnline)`** in Contracts, and a new `JournalLine` kind `scenario`.
  - Tests with fake objects:
    - every field;
    - a missing member is left out;
    - never `PartyName`, `Name` or `Owner` (a test sets them and checks they are absent).
- **C6. The `ObjectSnapshot` shapes** (decision 6).
  - Tests:
    - a fake move with two `TileIndex` values;
    - a fake push whose output has no name;
    - a `NegativeConditions` list written as names.
- **C7. Engine readers:**
  - `LiveState.Sharing` and `LivePlayer.Yours` (`bool?`);
  - `JournalKind.Scenario`, read into `ScenarioKey(Campaign, Mode, Difficulty, ScenarioId, Level, Online)`, which `ScenarioSegmenter` keeps per segment;
  - `JournalEvent` accessors for `[x,y]` and for lists.
  - Tests: lines with and without each field.
- **C8. The overlay switch.**
  - `settings.ts` gains `cardSharing: 'yours' | 'all' | 'none'` (`settings.ts:21-56`).
  - The tray's "Game plugin" menu gets a choice "Cards shared: Yours / Everyone's / Nobody's" (`trayMenu.ts:110-117`), and the toolbar gets the same.
  - The overlay writes `<gameDir>\BepInEx\GhCoach\sharing.json`; the choice is disabled, with a hint, while `gameDir` is unknown.
  - When `sharing` is `all`, the co-op texts say so ("All hands shared"): `CardsTile.tsx:61`, `CardsFull.tsx:45`, `DeckTile.tsx:91`, `AskTile.tsx:135`.
  - Tests in `settings.test.ts` and `trayMenu.test.ts`, and the file write next to `modFlow`.
- **C9. Docs:**
  - `journal-format.md` §4 and §6: the new fields, and in the privacy table why each is public or chosen by you;
  - the version becomes 0.4.0;
  - the installer's bundle allowlist is unchanged.

**Measured before it ships.**
- Every test green; the bundle allowlist check passes; the plugin builds in Release with no warnings.
- **At your next play (solo):**
  - a `scenario` line whose campaign key stays the same across one campaign's scenarios and differs between campaigns;
  - moves whose from and to hexes match the live tiles;
  - pushes listed;
  - condition names on `ActorApplyNegativeCondition`;
  - `yours` true for every character;
  - no frame hitches.
- **In co-op (needs a friend):**
  - with `Yours`, only your cards are written;
  - with `All`, everyone's;
  - an ally's cards appear while it picks.

**What it leaves out.**
- Allies' hands without your switch.
- The game's own records (`CPlayerRecords`): they are updated on a results screen, and the object holds the character's name.
- Hexes for escape objectives (`ActorsEscaped`).

---

### 4d. Every character's cards

**Why.** You asked to "load all character cards so that the predictions have them available", and, with the switch on, for predictions to "include all ally card choices even in multi-player games". There are three gaps:
1. **Allies' hands and choices.** With §4c's `All`, the engine must use them. Today "yours" means "listed", and the party plan is for solo play only.
2. **A hidden character's cards.** The engine needs one estimate from its class's cards, used everywhere. Today only `AllyTiming` makes one, and it counts cards already seen.
3. **Classes your recorded games never had.** The advisor's pricing was measured on your four classes (§3q's Q1 ran on your journals). A new campaign brings new classes.

The overlay also has no card text, which §4e needs.

**Facts.**
- **The rules:**
  - every class's cards load at start (`ExportLoader.cs:13-44`), from the base game, `DLC_JoTL` and `DLC_Solo` (`RulesHolder.cs:15-16`): 21 classes, 607 cards;
  - `RulesDatabase.CardsOf(classId)` exists (`RulesDatabase.cs:28-30`), but only tests call it;
  - `CharacterClass.HandSize` is parsed but never read (`CharacterClass.cs:8, 12`).
- **Card text from the export:**
  - The `Layout:` rows. In `499_BeastTyrant_BloodHunger.yml`, for example, there is `Active: { Layout: "$499_T$" }`, `XPTracker: TActive`, and `Row: "<b><size=130%>$Attack$ <sprite name=Attack> *BAllyAttack* …"`.
  - `LanguageExport.csv` holds the words: `499_T` is "After your bear's next five attacks, it performs a "Heal 2, Self" action.", and there are keys such as `Attack`, `Heal` and `Range`.
  - The tokens in a row:
    - `$Key$` is a language key;
    - `*Ability*` and `*Ability.Range*` are amounts;
    - `@Ability@` marks an enhancement slot;
    - `<sprite name=X>` is an icon;
    - the TextMesh tags are `<b>`, `<size>`, `<voffset>` and `<nobr>`.
- **The Cards tile** lists round and hand cards only (`CardsTileBuilder.cs:38-39`). A short-rest pair includes a discard card (`RestRanking.cs:224`), which then has no row.
- **A card the rules don't know** fails the character's whole card choice: "card N is not in the rules" (`CardSelectionAdvisor.cs:101-102`).
- **The party plan:**
  - it runs only when every player is listed (`LiveAdvisor.cs:126-130`);
  - `PartyFollowUp.Allies` already uses allies' `RoundCards` on your turn (`PartyFollowUp.cs:107-124`).

**Decisions.**
1. **Yours is `LivePlayer.Yours ?? !CardsHidden`.** It decides whom F10 and the review advise.
   - Allies whose cards are listed (`All`) aren't advised by F10, but their cards are used:
     - chosen cards fix their turns;
     - before they choose, their hand gives their likely play.
2. **The party plan in co-op with `All`:**
   - it runs;
   - an ally who has chosen keeps those cards (a fixed seat);
   - an ally who hasn't gets a suggestion, marked "ally".
   - *Why:* the plan already works in seats, and you can pass the suggestion on.
3. **`KnownDeck`** (`Advisor/Decks/KnownDeck.cs`):
   - **listed:** hand + round + discard + lost + active;
   - **hidden:** the candidates are the class's cards at or below its level (`Level` "1", "X" or a number up to its level), less the cards seen in its face-up piles; the hand size comes from `CharacterClass.HandSize`.
   - Users: `AllyTiming`, `AllyAttacks`, `ElementWorth` and `ProgressSetup.Usual`.
4. **Card faces** (`RulesData/CardFaces.cs`) are built once per class from the export and the language file. Each card has:
   - its name, level and initiative;
   - for each half: its pile (discard or lost), whether it is persistent or a round bonus, its XP, its tracker size, and rows of segments (text, icon, amount).

   They are sent once per scenario, all of each party class's cards, in a new `catalogue` message, and sent again when the party changes.
   - *Why all of a class's cards:* about 30 cards × 4 classes is 100 to 150 KB once, and the overlay can then draw any card the advice names.
5. **The Cards tile lists every card of a listed character, by pile:** this round, hand, discard, on the board, lost.
6. **Every class is audited.**
   - A test (`AllClassesAuditTests`) plays every half of every class's cards on a small fixed board, through `LegalPlays` and `PlayValues`. The board: the character, enemies at 1 and 3 hexes, an ally, room for a summon.
   - It lists, per class, the effect types left "not priced" and the cards that fail to read. The list sets §4g's order.
   - A card the rules don't know no longer fails the whole choice: the pairs with it are left out, and the note names it.

**Build plan.**
- **D1. `LiveAdvisor`'s yours** (decision 1). `Solo` stays "every player listed", for the party plan.
  - Tests (`LiveAdvisorTests`):
    - an ally with `yours` false and its cards listed isn't advised, and its round cards are its turn;
    - with `All` online and an ally who hasn't chosen, the party plan suggests a pick for it.
- **D2. Fixed seats** in `PartyPlan` and `PartyFollowUp` (decision 2).
  - Tests:
    - an ally with round cards keeps them in every pass;
    - the plan's gain counts changes to unfixed seats only.
- **D3. `KnownDeck`** (decision 3) and its four users.
  - Tests:
    - a listed character gives its five piles;
    - a hidden level-3 Beast Tyrant gives its level 1, X, 2 and 3 cards, less those in its discard;
    - `AllyTiming` no longer counts cards already seen.
- **D4. `CardFaces`** (decision 4).
  - Tests:
    - Blood Hunger's top reads "After your bear's next five attacks, it performs a "Heal 2, Self" action." with a 5-box tracker;
    - a plain attack row reads Attack, its icon, 3;
    - enhancement marks are gone;
    - a real-export test builds all 607 cards without an exception.
- **D5. The `catalogue` message** (`ProtocolMessages.cs`, `protocol.ts`, a new golden `catalogue.json`):

  `{v:1, type:"catalogue", classes:[{classId, name, cards:[{id, name, level, initiative, top:{pile, persistent, round, xp, tracker, rows:[[seg…]]}, bottom:{…}}]}]}`

  - Each `seg` is `{t:"text",v}`, `{t:"icon",v}` or `{t:"amount",v}`.
  - It is sent after `hello` once the rules are loaded, and at each new scenario, with the party's classes.
  - The overlay keeps the latest one (`hostRelay.ts`) and sends it again to a reloaded page, on a new channel in `ghcoachApi.ts`.
  - Tests: the golden bytes; the overlay keeps it.
- **D6. The Cards tile by pile** (decision 5). `CardsTileBuilder` adds the discard, on-board and lost groups, and the tile and its full view show the piles.
  - Tests: `CardsTileBuilderTests`, `CardsFull.test.tsx`.
- **D7. The audit and the unknown-card rule** (decision 6; `CardSelectionAdvisor.cs:101-102`).
  - Test: a hand with one unknown id still advises the other pairs, and names the card.
  - The audit's list is printed into §4g.
- **D8. DLC folders.** The rules load every `DLC_*` folder of the export, instead of the fixed list (`RulesHolder.cs:16`).
  - Test: a fake export with `DLC_X` loads it.
- **D9. Docs:** `overlay-protocol.md` (`catalogue`) and `architecture.md`.

**Built 2026-12-18** (all of D1 to D9 except the two parts of C8 that move here, see the last bullet). Changed while building:
- **D1:** `LiveAdvisor` advises the characters that are `IsMine`; `Solo` (the party plan) still needs every player listed. On an ally's turn the note says "… is another player's character: its cards are listed and count in the plans, but its turn is not yours to play."
- **D2:** `PartyFollowUp.AtChoice` takes the other players' listed characters and gives each a seat when the plan is worked out (so the first answer is not slowed): one that has chosen is **fixed** (its two cards are its whole hand for that question, led by the card it chose first, rests off), one that has not is advised as any character is, from a quarter of the plan's time shared between the allies (500 ms at least). `LivePlanSeat` has `Ally` and `Fixed`; both go on the wire (`plan.characters[].ally`, `.fixed`) and the tile tags them ("ally", "ally, chosen"). A fixed seat has one candidate, so it can never change, and the plan's gain is only from the seats that can. The turn's plan (`PartyTurn`) already took allies' chosen cards, so it needed nothing.
- **D3:** one `KnownDeck` (`Advisor/KnownDeck.cs`, not `Advisor/Decks`) with `Held` (hand and chosen, or the candidates), `InHand`, `Candidates` (class cards up to its level, less the discard, lost, board and chosen cards), `Everything` and `ChanceInHand` (hand count over candidates). `AllyTiming` and `AllyAttacks` use `Held`, `ElementWorth` (next round) uses `InHand` scaled by `ChanceInHand`, and `ProgressSetup.Usual` uses `Everything`. A hidden ally now has an attack strength and attacks a turn from its candidates, where it had none. `CharacterClass.HandSize` is not used: the line's own hand count says it.
- **D4, D5, D8:** as written; the catalogue is sent when the rules have loaded and the party or the rules change (not at every scenario), ahead of the state; the page also *asks* for it (`getCatalogue`), because the push at page load can come before the page listens and the host sends it once. Summon stats are not on a face.
- **D6:** `CardRow.pile` (`round`, `hand`, `discard`, `board`, `lost`), in that order, each by id. The compact tile picks its best attack and heal from `round` and `hand` only (`isPlayable`); the full view tags the rest. A discard or lost id the rules lack now counts in `unknownCards`, like a hand's.
- **D7:** a card the rules lack leaves out the pairs it would be in and is named in the advice's `note`; the choice fails only when too few known cards remain for a pair (then "card N is not in the rules", as before). `AllClassesAuditTests` runs the audit on the real export (21 classes, 607 cards, 1,214 halves, 0.2 s): nothing fails to read, and the list is in §4g.
- **C8, built 2026-12-19 (the leftovers of §4c):**
  - *Wire:* `scenario.sharing` (`yours`, `all`, `none` or null) from `LiveState.Sharing`, and `yours` on each deck row and each cards character from `LivePlayer.IsMine`. Both default (null, true) for a host from before them.
  - *Texts* (`tiles/sharingText.ts`, `SharingNote` in `parts.tsx`): with `all`, the Cards tile, its full view, the Deck tile and the What next? party plan carry an "All hands shared" footnote (the plan's says it keeps the cards an ally has already chosen and suggests only the rest); an ally's row or heading is tagged "ally"; a hidden hand says "card sharing is off" when the choice is `none` and "co-op: only your own are shown" otherwise.
  - *Toolbar:* a "Cards shared" group (Yours, Everyone's, Nobody's, one pressed) under the page list. It is the tray's choice through two calls and a push (`getCardSharing`, `setCardSharing`, `onCardSharing`; channels `CARD_SHARING_*`; `main/sharingIpc.ts`): the page asks main, main saves the choice and tells the plugin as the tray does (the same `chooseSharing`, the same error dialog, the same tray refresh), and the page shows what main pushes back, not the click, so the toolbar and the tray cannot disagree. The three buttons are disabled with the tray's hint ("Needs the game plugin: install it first") while the plugin's folder is unknown, and the group is not drawn until main has said. A sender that is not the overlay page is answered null / false and changes nothing; a value that is not one of the three is refused in both the bridge and main.

**Measured before it ships.**
- Tests green.
- The audit's list is printed in §4g, by class: the types not priced, with counts.
- The 12 journals' turns and card choices are unchanged (the same top plays and scores), since every card there is listed.
- The catalogue for a four-class party is at most 200 KB, and goes out within 1 s of the rules loading.

**What it leaves out.**
- Guessing which cards a hidden ally holds from its plays (§3w left this out too).
- Card art: the game's images aren't in the export.

---

### 4e. The cards on each play

**Why.** "For each option/play show actual cards and highlight the selection to be made top/bottom."
- Today a play is a title and steps, in text.
- Top or bottom shows only in the steps.
- On the tile, the steps show for the first play only.

**Facts.**
- **The engine knows the halves:**
  - `TurnOption.Halves` lists them in the order played, each a `TurnHalf(CardId, Slot, IsDefault, Loses, …, Item)` (`GreedyTurn.cs:27-48, 59-63`);
  - a card choice is a `CardPair(First, Second, Best, Lead, Initiative, Cases)` (`CardSelection.cs:13-32`);
  - a rest is a `RestOption` (`RestOption.cs:20-63`).
- **None of it is sent:**
  - `AdvicePlay` has no card ids or slots (`ProtocolMessages.cs:48-60`);
  - `PlanCharacter` has none either (`:102`);
  - `AdviceBuilder` drops the plan's `Cards` (`AdviceBuilder.cs:24-40`).
- **Tile limits:**
  - steps show for rank 1 only (`AskTile.tsx:119`);
  - when several characters have plays, each gets one (`AskTile.tsx:79-89`).
- **A pair weighed on several boards** shows the likeliest board's halves (`CardSelection.cs:272-293`). The others show as one "If … (N%)" step (`PlayText.cs:83-97`).

**Decisions.**
1. **Each play carries its cards:**
   - `cards`: the halves in the order played, each `{cardId, slot: "top" | "bottom", order, isDefault, loses, item}`;
   - `lead`: the initiative card's id, with its `initiative`;
   - for a rest: `rest: "long" | "short"`, and the halves of the pair that follows a short rest.
2. **They are drawn as cards** (from §4d's faces):
   - each card shows its name, its initiative, and its two halves' rows;
   - the half to play is outlined in the accent colour, with a 1 or 2 badge for its order, and the other half is dimmed;
   - a default action is marked "default", and a lost half carries the lost mark;
   - the lead card's initiative is circled.
3. **Where:**
   - on the What next? tile, every play it lists gets its two cards in a compact form: the half to play in full, the other folded to one dimmed line;
   - the full view shows both halves in full, with the steps;
   - a pair weighed on several boards shows its likeliest board, and the steps say how the others differ, as today.
4. **The party plan's rows show their cards too.**

**Build plan.**
- **E1. The halves on the wire.**
  - `LivePlay.Cards` (engine) is filled from `TurnOption.Halves`, `CardPair` and `RestOption`.
  - The host sends it as `AdvicePlay.cards` and `PlanCharacter.cards`, with zod schemas to match.
  - Tests:
    - a turn gives two halves, in order, with their slots;
    - a second half gives one;
    - a card choice gives the lead and the likeliest board's halves;
    - a long rest gives no halves;
    - the golden `advice.json` and `plan.json` are updated.
- **E2. `CardFace`** (`tiles/CardFace.tsx`, `cardFace.css`).
  - It renders a catalogue card, given `{card, play?: {slot, order, isDefault, loses}, size: 'compact' | 'full'}`.
  - Icons are glyphs and CSS badges for:
    - Attack, Move, Heal, Range, Target, Shield, Retaliate, Jump, Push, Pull, Pierce;
    - the conditions and the six elements;
    - lost, persistent and round.
  - Tests (`CardFace.test.tsx`):
    - the played half is outlined;
    - the order badge shows;
    - the other half is dimmed;
    - the lost mark shows;
    - Blood Hunger's text renders;
    - an unknown icon falls back to its name.
- **E3. `AskTile`** shows the cards on each play (decision 3), and the full view shows them in full.
  - Tests (`AskTile.test.tsx`):
    - three plays, each with two cards;
    - several characters, each with one play's cards;
    - the content's height grows, which §4b fits.
- **E4. End to end:** `ask.spec.ts`, with the stand-in host's golden advice, finds two `.card-face` per play, each with one outlined half.
- **E5. Docs:** `overlay-protocol.md` (`advice.cards`, `plan.cards`).

**Built 2026-12-18** (E1 to E5). Changed while building:
- `LivePlay` carries `Cards`, `Lead` and `Rest` (`"long"` or `"short"`; a short rest also carries its pair's halves and lead). A card selection's `lead` is the pair's lead card; a turn's has none, as its initiative was chosen at selection. The second half of a turn is one card with `order` 2.
- The overlay draws a `CardFace` for each card of a play (`tiles/CardFace.tsx`, `cardIcons.ts`, `catalogue.ts`, `CatalogueProvider.tsx`): the played half is outlined with its order badge, the other half dims (a single folded line when compact), and default, "via item", lost, stays, this round and the XP tracker are marked. A card the catalogue lacks (it has not arrived) is left out; the title and steps still name it.
- `e2e/ask.spec.ts` checks it with the stand-in host's golden advice and catalogue. The stand-in host (`fakeHost.cjs`) now repeats its status in every mode, as the real host does: said once, a page that loaded after it never got it, which made three fake-host tests fail one run in three.

**Measured before it ships.**
- Tests green.
- With §4b, the What next? tile at its fitted height shows three plays and their cards at 2560×1440 without anything cut off. **Not yet looked at: needs a screenshot read by you.**
- You read a screenshot of it.

**What it leaves out.**
- Your enhancement stickers: the journal doesn't say which slots you enhanced.
- Card art.

---

### 4f. Predicted against played

**Why.** "Compare outcome of prediction vs choice played per round and game. Indicate which was best, played vs predictions made."

**Facts.**
- **Predictions are made only on F10** (`hotkeys.ts:11`; `index.ts:346-349`), and nothing is kept:
  - the host keeps only the answer in progress (`AdviceService.cs:30-31`);
  - session files hold the final tiles (`ProtocolMessages.cs:129`);
  - the overlay keeps the latest view (`askController.ts:45`).
- **What was played is in the journal:**
  - **each round's choice:** `RecordedSelections` gives, per class, the two card ids, the first being the initiative card, and long rests. It doesn't recognise short rests (`RecordedSelection.cs:6-20, 65-77`); plugin 0.3.0's `shortRested` covers that.
  - **each turn's halves:** card and slot, from `RecordedTurns`, `RecordedHalf` and `RecordedHalfCheck.SlotPlayed` (`RecordedHalfCheck.cs:126-142`);
  - **the legal play each half matches:** `RecordedHalfCheck.cs:54-82, 270-315` (private).
- **Scoring a given pair:** `CardSelection.RankPairs` can weigh a list of pairs it is given (`CardSelection.cs:165-185`, internal; `RestRanking.cs:171-178` uses it that way).
- **The rank of the pair taken exists offline only:**
  - `AdviseCommand.PrintSelection` ranks pairs and rests together, with ties within 0.05 (`AdviseCommand.cs:172-215`);
  - `CardSelectionRealTests.cs:180-227` ranks among pairs only.
- **What actually happened:**
  - per-actor totals, and the party's damage by round (`ScenarioStats.cs:31-93`);
  - each hit's damage, health after and attacker are in the events;
  - `RecordedVictim` has no amounts (`RecordedHalf.cs:15-18`).
- **Budgets:**
  - F10 shares 3 s among your characters, at least 750 ms each (`LiveAdvisor.cs:25, 31, 348-353`);
  - the CLI gives each character 3 s.
- **Building a turn's option:** `GreedyTurn.cs:554-570` builds the `TurnOption` from the halves' values. Scoring the played turn uses the same builder.

**Decisions.**
1. **Predict every round.**
   - **At the first card-choice line of each round:** the host predicts each of your characters' choices in the background, one after another, 3 s each, below normal priority.
   - **At the first line of each of your characters' turns:** its turn.
   - **Between its halves:** its second half.
   - F10 at the same line shows that answer once it's finished. Otherwise F10 asks as today and cancels the background work.
   - The prediction kept for a moment is the last one shown or finished before the moment passed.
2. **What was played:**
   - **after the card choice:** the pair and lead (from the round cards on the first line after the choice), or the rest (long: `longResting`; short: `shortRested`);
   - **after each turn:** its halves, in order, with their slots.
3. **Both choices are scored the same way.**
   - The played pair is looked up in the prediction's ranked list. If time cut it out, `RankPairs` weighs it alone on the same question (in the background, at most 1 s).
   - The played turn's halves are matched to legal plays (`RecordedHalfCheck`'s matching, made shared). The turn is then valued on its starting state the way the search values a turn, and built into a `TurnOption` by the same builder.
4. **Which was best, per moment:**
   - The gap is the advised score minus the played score: the same board, the same model, expected values.
   - **Within 0.05:** "the same".
   - **Above:** "advice better by …".
   - **Below:** "your play better by …", with the rank the advisor gave it, or "not weighed".
   - **Beside it:** what the played choice actually did, against what was predicted for it: damage dealt (effective), kills, healing, and damage taken by the character until the round ends. For example, "dealt 7 (predicted 5.4)".
   - Actual minus predicted is luck plus the model's error, so it doesn't decide "best".
5. **Per scenario:**
   - how many rounds were played as advised (the same pair; the same turn);
   - the sum of the gaps (positive: the advice was ahead);
   - each verdict's count;
   - the largest gap, with its round;
   - your plays' actual totals against what was predicted for them.

   It is shown as one line, not a grade.
   - *Why no letter grade* (`metrics.md`'s Lichess-style accuracy): the score is in health, not win chance, and V(s) isn't calibrated until Phase 5.
6. **Where:**
   - **A new Review tile (`review`):**
     - for each of your characters, this round's moments: the advised and played cards side by side, small (§4e);
     - the verdict;
     - the predicted and actual figures;
     - the scenario's line at the bottom.
   - **Its full view:** every round of the scenario.
   - **Kept:** the session file keeps the review, and §4l keeps the scenario's line per campaign.
7. **Step 2, hindsight** (after you have seen Step 1).
   - After the round, both choices are played forward through §3u's playout, with the monsters' real cards (each monster's `card` in plugin 0.3.0 journals), and compared.
   - It is not part of Step 1.

**Build plan.**
- **F1. `PredictionService`** (host, `State/Predictions.cs`).
  - It watches the pipeline's lines (`JournalPipeline.cs:136-152`) and starts the background predictions of decision 1, each with its own cancellation token.
  - It stores `Prediction(MomentKey, ClassId, LiveCharacter, Millis, Shown)`, where `MomentKey = (segment, round, phase, lineIndex, classId)`.
  - Tests:
    - a card-choice line starts one prediction per character of yours;
    - a later line in the same phase starts none;
    - a turn line starts one, for the acting character;
    - F10 at the same line answers from the store;
    - F10 at another line asks as today and cancels.
- **F2. `PlayedMoves`** (engine, `Advisor/Review/PlayedMoves.cs`). It reads the chosen pair, lead or rest per character per round, and each turn's halves (card, slot, order, the legal play it matched). It also totals what actually happened, the way `TurnOption` counts it (damage, kills, healing, damage taken by the character), from the turn's first event to the end of the round.
  - Tests:
    - real rounds of journal 1712;
    - hand-written events for a long rest, a short rest (`shortRested`), and a second half played as a default action.
- **F3. Scoring what was played** (decision 3).
  - `RankPairs` weighs a missing pair.
  - `TurnScore.Of(state, halves)` (new, internal) values a turn's matched legal plays the way the search does.
  - Tests:
    - a pair present in the list keeps its own score;
    - a pair absent gets a score from `RankPairs`;
    - on the 148 recorded turns, a played turn that the search ranked first scores the same, within 1e-6.
- **F4. The `Review` record** (engine). Per moment it holds:
  - `{round, classId, kind: choice | turn | second}`;
  - `advised`: the `LivePlay`;
  - `played`: `{cards, score, rank, of}`;
  - `gap` and `verdict`;
  - `actual`: `{damage, kills, healing, taken}`.

  It also holds the scenario's summary.
  - Test: the verdict rules, ties included.
- **F5. On the wire:** `state.tiles.review` holds the whole scenario, latest round first (`Tiles.cs`, `protocol.ts`, golden `state.json`). The session file keeps it.
- **F6. `ReviewTile.tsx`** and its full view.
  - For each character:
    - the advised and played cards (`CardFace`, compact, halves outlined);
    - a verdict chip: "same", "advice +gap" or "yours +gap";
    - predicted against actual.
  - The bottom line reads, for example, "As advised 5 of 9 · advice ahead by 6.2 in all · your plays ahead twice".
  - The full view has a table per round.
  - Tests: `ReviewTile.test.tsx`, plus an end-to-end run with the stand-in host's state.
- **F7. The game must not stall.**
  - Background work runs on below-normal-priority threads, with at most half the cores.
  - F10 cancels it and goes first.
  - Tests: a cancelled prediction stores nothing; F10's answer comes first.
- **F8. An offline report:** `GhCoach.Host review --journal <f> --rules <d>` prints a scenario's review with the same code, so the 12 journals can be read without the game.
- **F9. Docs:** `overlay-protocol.md` (the `review` tile); `metrics.md` (the review's figures stand in for "Accuracy" until Phase 5).

**Measured before it ships.**
- **Tests green.**
- **On the 12 journals:**
  - `review` finds the played pair for all 168 recorded choices and the played turn for all 148 recorded turns, with no error;
  - "first" and "top 3" agree with `CardSelectionRealTests` within the budget's noise.
- **Timing:**
  - background predictions are done within 15 s of the card-choice line for four characters (p95, the journals replayed in real time with `--phase-delay-ms`);
  - F10 at a predicted line answers in 100 ms or less;
  - the host uses at most half the cores while it predicts.
- **At your next play:**
  - the Review tile fills every round;
  - the verdicts read right to you on three rounds you pick.

**What it leaves out.**
- Hindsight (Step 2).
- A grade by win chance (Phase 5).
- Predictions for allies while sharing is off: their cards aren't known.
- Rounds before the plugin started, in a resumed scenario.

**Built 2026-12-18 (a lean first pass; read the deviations before judging it).**
- **What exists.**
  - *Engine* (`Advisor/Review/`): `ReviewMoments.Due` lists every choice and two-half turn of your characters that is over, one per `MomentKey(round, class, kind)`; `Choice` and `Turn` judge each against the advisor's ranked list; `Judge` reads a gap within 0.05 as "the same"; `Summarize` makes the scenario's line.
  - *Host*: `JournalPipeline` keeps the scenario's every line (the segment keeps only the latest live and map line); `ReviewStore` holds the judged moments; `ReviewService` judges them on a thread of its own at below-normal priority, 2 s at most for each, the latest round first, and stands aside while F10 is being answered (`AdviceService.IsWorking`); `state.tiles.review` and the session files carry it; `GhCoach.Host review --journal <file> --rules <folder>` prints it.
  - *Overlay*: a `review` tile (`ReviewTile.tsx`, its full view on the toolbar's Review page) draws the advice and the play side by side with the cards of §4e (`PlayCards.tsx`, taken out of the What next? tile), a verdict chip (`same`, `advice +gap`, `yours +gap`, `not weighed`) and the scenario's line.
- **Deviations from the design above.**
  1. **No stored predictions.** The review is worked out from the scenario's lines after each moment, not from an answer made at the moment, so F10 does not answer from a store (decision 1's last two lines, F1's "F10 at the same line answers from the store"): it asks as it always did. The advisor sees the same board either way, since the lines it reads come before the moment.
  2. **A played turn is scored as the best option that has the same cards and halves in the same order** (`TurnOption` with the same `(CardId, Slot)` sequence), not by building the option from the halves actually played (F3's `TurnScore`). It measures the choice of cards and halves, not the aim: a half played at a worse target counts as its best version. A played turn the search never reached is `unweighed`, and a played pair it did not rank is `unweighed` too; there is no separate `RankPairs` for it (decision 3).
  3. **Not built in the first pass: "actual against predicted"** (decision 4's last bullet, decision 5's last), the hindsight step (decision 7), and short rests (they need plugin 0.3.0's `shortRested`, which the segmenter did not read yet). *Short rests and actual against predicted were built later, see "Built 2026-12-19" below; hindsight is not built.*
  4. **The tile starts hidden.** Ten tiles do not fit a 1080p screen (`layout.test.ts` checks that none overlap), and the review is read between rounds. It is shown from the edit bar, or from the Review page of Shift+F9; a layout saved before it existed starts it hidden too.
  5. **One moment per key.** The game can go back to card selection after a turn has begun (journal `2026-11-25-journal-23744`, round 2), so a round is chosen twice; the later choice is the one that stood and is the only one kept.
- **Measured on the 12 journals** (`ReviewRealTests`, 100 ms a moment; `GhCoach.Host review` agrees at 500 ms):
  - 354 moments are over: 226 choices and 128 two-half turns. **312 were judged and none threw**: 202 choices and 110 turns.
  - 42 had no advice (24 choices, 18 turns): they are in the three journals from 2026-11-19/20 that have no map line or hand list, and in a few rounds without a hand.
  - 59 turns have one half or three and are left out (the extractor found one half, or items made a third); they are not compared.
  - Judged: **choices** 146 advice better, 44 the same, 12 not weighed; **turns** 29 advice better, 56 the same, 25 not weighed. **No moment had your play better than the advice.**
  - So most choices (146 of 202) were not the pair the advisor ranks first, against about a third of the turns (29 of 110 judged).
  - **The largest gaps** are 22.7 (Beast Tyrant, round 5, a choice, in both `1712` and `13808`: the two journals hold the same scenario), 22.0 (Plagueherald, round 4, a choice), 21.2 and 18.9 (Plagueherald, rounds 1 and 2 of `1712`), 19.9 (Summoner, round 7, a **turn**) and 18.4 (Plagueherald, round 7). Five of the six biggest are card choices, and the Beast Tyrant and the Plagueherald lead them, as the plan expected of §4g.
  - The plan's "168 choices and 148 turns" counted the journals that have the data and every turn with a half or more; this count is by moment, and it does not match that one.
- **How to read it.** The score is the advisor's, not the game's, in health: it does not price everything a card does (the audit's "not priced" list in §4g is what it leaves out, so a pair that sets up a persistent bonus the advisor cannot price scores lower than it is worth). Do not read a gap as a mistake until you have read the two plays; the tile shows both for that. Why the largest gaps are the Beast Tyrant's and the Plagueherald's has **not** been read yet: it is the first thing to check when you look at them, since §4g is expected to move them.
- **Open:** the verdicts read right to you on three rounds you pick (needs your next play); a screenshot of the tile for you to read.
- **Built 2026-12-19 (the two parts of deviation 3 that did not need your play):**
  - **Short rests.** `RecordedSelection.ShortRested` lists the characters whose closing line says `shortRested` (plugin 0.3.0). `ReviewMoments.Choice(..., shortRested)` then looks the pair up among the short rest the advisor ranked (`RestKind.Short`, whose `Pair` is the best pair the rest opens), where it used to look among the hand's pairs and say `unweighed` for a pair that needed the discard pile. **The limit:** the advisor ranks one short rest, the best pair, and no other (`RestRanking.ShortRest`; it also refuses a pair that holds the whole discard pile), so a short rest taken with another pair is `unweighed`. Decision 3's `RankPairs` for a missing pair is not built. None of the 12 saved journals has a short rest with the field (no `"shortRested":true`), so this is tested on written lines only.
  - **Actual against predicted** (decision 4's last bullet, decision 5's last). `ReviewActuals.Of(events, from, round, classId)` runs `ScenarioStats` over the lines from the turn's first live line to the end of the round and reads the character's effective damage (overkill out), kills, healing (given and to itself) and the party's damage taken from the monsters; `ReviewActuals.Predicted(option)` sums the played option's own halves' `PlayValue` (damage, kills, healing; not the summons it commands) and takes the option's `Exposure` as the damage expected. `ReviewMoment.Predicted/Actual`, `ReviewSummary.PlayedPredicted/PlayedActual` (turns only, with both figures: a choice is the same turn again), wire `rows[].predicted/actual` and `line.predicted/actual` to a tenth, an "Did: dealt 7 (expected 5.4) · kills 1 (1.2) · healed 0 (0) · party took 3 (2.1)" line under a moment and "Your turns: ..." under the scenario's line, and the same two lines in `GhCoach.Host review`.
  - **Deviations.** (1) The damage taken is the **party's** (`PartyEnemyDamageTaken` over the stretch), because the advisor's `Exposure` is the party's, not the character's; the plan said "damage taken by the character". (2) A summoner's damage is the character's own, not its summons', on both sides, since no link from a summon to its owner is in the events. (3) The stretch for a choice is its character's turn of the round (found from `RecordedTurns`), so a choice and its turn show the same figures; a long rest and a round the character fell in have none.
  - **Read on `2026-11-20-journal-1712`:** attack turns land near what was expected (dealt 5 against 5.2, 9 against 9.1), a support turn is 0 against 0, and a turn the advisor did not weigh shows what was done alone. The party's damage taken is the noisiest figure (41 against 32.5 in round 1): it is the whole party's, after every shield, from the turn's first line to the end of the round, so it also holds what the other characters' turns let through.
- **F10 answers from a prediction made ahead of it (decision 1, F1, F7), built 2026-12-19.**
  - *What exists.* `Host/State/PredictionService.cs`: one thread at below-normal priority looks at the latest line every 250 ms; for a live line of the `SelectAbilityCardsOrLongRest` or `ActionSelection` phase that nothing has been made for, it calls the same `LiveAdvisor.Ask` that F10 calls and keeps the answer (`Find(input)`, a `Task` that is done or still running). `AdviceService.Answer` takes the prediction when there is one for exactly that input, waits for it up to 5 s when it is still under way (so the search is not made twice), and otherwise asks the advisor as it always did, also when the prediction failed.
  - *Order of work.* F10 first, then the prediction, then the review: the prediction does not start while F10 is being answered, and the review stands aside for either (`HostSession`). The advisor's own search keeps to half the cores (`CardSelection.DefaultWorkers`), which is F7's "at most half the cores".
  - *Deviations from F1.* (1) One prediction for each **live line**, for the whole answer (every character of yours at a card choice, as F10 gives it), not one for each character, and not "between halves" as a separate kind: each half's `ActionSelection` line is a line of its own. (2) It is not cancelled when F10 comes: F10 waits for it, or, when F10 was first, the prediction does not start. (3) The prediction is not used by the review: the review is worked out after the moment from the lines (deviation 1 of the first pass), so a prediction never becomes a review figure. (4) An input is "the same" when it has the same live line and the same number of lines: what the game writes after the line (a half's events) tells who is acting, so F10 after the half began is another question and is asked afresh.
  - *Real host, replayed at 1.5 s a phase* (`replay --phase-delay-ms 1500` on `2026-11-20-journal-1712`, 14 asks 2.75 s apart, no stderr): every ask was answered; an ask on an `ActionSelection` line came back in 16 ms, and the one before it, on a line that was not yet predicted, in 438 ms; the lines of other phases (`Action`, `StartTurn`) are asked afresh, 360 to 1,900 ms.
  - *Not measured:* the gate "background predictions done within 15 s for four characters (p95)", which needs a four-character journal in real time, and the load on the gaming PC while the game runs. **Watch for this at your next play:** if the game stutters at the start of a round, `PredictionService` is the first thing to switch off (take it out of `HostSession`'s background list; F10 then asks as before).
- **Still not built:** the hindsight replay (decision 7). It waits for you to have read this first step, as the plan says.

---

### 4g. What a play sets up for later rounds

**Why.** "Does predictions factor in the future impact of the play options, eg. setting up a heal for the next rounds like the beast tyrant's blood hunger top?" The answer is in §0: not for persistent bonuses.

**Facts.**
- **Blood Hunger (499), top:**
  - `AddActiveBonus: Heal 2, Filter Self`;
  - `ActiveBonus: Duration Persistent, Behaviour DuringActionAbilityOnAttackAbilityFinished, XPTracker [1,0,1,0,1], IsAura True`, with `Filter` and `AuraFilter` `HeroSummonClasses: [BeastTyrantBearID]`;
  - `Discard: [Lost, Discard]`;
  - text `499_T`: "After your bear's next five attacks, it performs a "Heal 2, Self" action."
- **Epidemic (300), bottom:**
  - `AddActiveBonus: Poison, Range 1, Target -1, Filter [Enemy, Ally]`;
  - `ActiveBonus: Persistent, Behaviour EndActionAbility, ValidAbilityType Move`;
  - text `300_B`: "After each of your Move actions, Poison all adjacent allies and enemies." So it poisons your own side too.
- **Samples per family, for the tests:**

  | Family | Cards |
  |---|---|
  | BuffAttack | Brute Frenzied Onslaught (026), Tinkerer Enhancement Field (040) |
  | StartTurnAbility | Cragheart Lumbering Bash (143), Berserker Blood Pact (324) |
  | DuringActionAbilityOnDeath | Doomstalker Rain of Arrows (376), Felling Swoop (378) |
  | BuffIncomingAttacks | Berserker Reckless Offensive (332) |
  | EndTurnAbility | Tinkerer Gas Canister (053), Auto Turret (054) |

- **What is already priced over rounds:**
  - songs (§3g Step 2);
  - summons, `min(K, R − 1)` (§3q);
  - Wound and Poison, `Horizon.Cap` = 2 (§3i item 15);
  - prevention trackers on an `ActiveBonus` with no `Behaviour` and no `Consuming` (`RoundGuards.PreventionsOf`, `RoundGuards.cs:43-50`).
- **`RoundAhead`** values next round only, against the monsters' reply on the board as it is (`RoundAhead.cs:10-19`).
- **`ScenarioPace`** gives `R`, the rounds the scenario still needs (`ScenarioPace.cs:103-105`).
- **The stand-ins:** each ally's attacks per round, `a` (§3q, departure 5), and the forecast's attacks on each class (`MonsterShare.Attacks`, `ThreatForecast.cs:31-39`).

**Decisions.**
1. **A bonus is worth what it does each time it fires, for the rounds it is expected to stay up.**
   - That is `L = min(uses ÷ fires per round, R − 1, P)`, with no discount.
   - `P` is the median number of rounds a persistent card stays on the board in your journals (G1 measures it from the live lines' `active` lists), and at least 2 (§3i's `K`).
   - *Why:* it is §3q's summon pattern, with a cap measured the way §3i measured `K`.
2. **Worth per fire, by family.** G2 reads each family's trigger in the game before this table is final:

   | Family | Worth each time it fires |
   |---|---|
   | Heal X after a covered figure's attacks (Blood Hunger, `DuringActionAbilityOnAttackAbilityFinished`) | `min(X × attacks a round, d)`, where `d` is the damage the forecast says the figure takes a round (this round's forecast as the stand-in), 0 when nothing reaches it. (`BuffHealPerAction` is a different thing, found in G2: it adds to the strength of the heals a character gives. It is named, not priced.) |
   | A condition on figures (Epidemic: EndActionAbility on Move) | §3h's price for the condition, on the figures within its range of the end hex: a gain for enemies, a cost for allies (Poison on your own side is already a cost, §3h Step 1) |
   | Attack bonus (BuffAttack) | as Power Ballad (§3q): each covered figure's `a` attacks a round × the bonus |
   | Extra target (BuffTarget) | one average hit for each covered attack, when another enemy is in range of the end hex |
   | Range or move bonus (BuffRange, BuffMove) | progress out of combat (§3s); in combat named, not valued (as Song of Speed) |
   | An ability at the start or end of the turn or round (StartTurnAbility, EndTurnAbility, DuringTurnAbility, EndRoundAbility) | that ability played once a round from the character's position, priced as the same ability in a turn |
   | Defence (BuffIncomingAttacks, ShieldIncomingAttacks, Retaliate, PreventAndRetaliate, BuffRetaliate) | for each forecast attack a round on the covered figures, as `RoundGuards` prices shield and retaliate; limited by the tracker |
   | On a death (DuringActionAbilityOnDeath) | written after G2 reads its trigger |
   | The rest (OverrideAbility, OverrideMoveAbility, MultiplyAddedConditions, DamageOnCurseModApplied, CastAbilityFromSummon, …, one to three cards each) | named "not priced" |

3. **Where the worth goes:**
   - fires in the rest of this round go into this round's figures: the Bear's attack later this turn heals now;
   - the first round after this one goes into `nextRound`;
   - rounds 2 to `L` go into a new `later` figure, shown in the why sentence as "+N over the next rounds", as §3q's summons are.
4. **The card's lost half stays charged** (Step 3's price), so a bonus is advised only when its uses outweigh the card.

**Build plan.**
- **G1. Measure `P`.** For each persistent card in the 12 journals' live `active` lists, count the rounds it stayed listed. Leave out the songs: they have their own price. Print the median by behaviour and overall, here, together with the audit list from §4d D7 (behaviours by class).
- **G2. Read the triggers.** For each family in decision 2, read the game's trigger code (the `ActiveBonus` behaviour classes in `decompiled/ScenarioRuleLibrary`) and write here what fires it and how its uses count, before pricing it. (The lesson of §3n.)
- **G3. A reader, `PersistentBonuses`** (`Advisor/Bonuses/PersistentBonuses.cs`). From `CardEffect.Raw` (`ActiveBonus`, `AddActiveBonus`, `Behaviour`, `XPTracker`/`Tracker`, `Filter`, `AuraFilter`, `ValidAbilityType`), it gives `{family, uses, covers, fires}`. `covers` is self, a summon class, allies or an aura; `fires` is the ability that runs.
  - Tests:
    - Blood Hunger gives heal 2 on the Bear after its attacks, 5 uses;
    - Epidemic gives Poison at range 1 after her moves, on enemies and allies, with no limit on uses;
    - a BuffAttack card with a tracker of 4 gives +N on 4 attacks.
- **G4. `BonusWorth`** (`Advisor/Bonuses/BonusWorth.cs`). The prices of decisions 1 and 2, from `Coming` (the forecast per class), `a`, `R` (`ScenarioPace`) and `P`.
  - Tests:
    - Blood Hunger, with the Bear taking 3 a round and attacking once, is worth 2 a round for `min(5, R − 1, P)` rounds;
    - with the Bear taking nothing, it is worth 0;
    - Epidemic, with two enemies and one ally next to her end hex, is worth two Poison prices less one, a round;
    - a 4-use attack bonus with `a` = 1 is worth the bonus × `min(4, …)`.
- **G5. Wiring.**
  - `PlayValues` gets this round's fires.
  - `RoundAhead` and the score get the later rounds (decision 3), as `TurnOption.Later`.
  - `LivePlay` says it in the why sentence, for example "Blood Hunger: the Bear heals about 2 a round for 4 rounds (+8)".
  - Tests:
    - the Ask text;
    - `unpriced` no longer lists `AddActiveBonus` for 499 and 300.
- **G6. One test for each family** in G2's table.

**Built 2026-12-18 and 2026-12-19 (G1 to G6).** `Advisor/Bonuses/PersistentBonus.cs`, `PersistentBonuses.cs` and `BonusWorth.cs`; wired through `LegalPlays` (`BonusStep`), `PlayValues` (`PlayValue.Bonuses`), `CardValues`, `GreedyTurn` (`TurnOption.BonusNotes`; the worth goes into `later` and `NextRound`), `ConditionPricing.PoisonWorth`, `PlayText.BonusLines`, `LiveAdvisor.Play` and the `advise` command. 46 tests (reader, worth, wiring, on real cards 499, 300, 88, 26, 40, 58) plus the survey and a report-only probe. Changed while building:
- **G1, the survey** (`PersistentLifespanRealTests`). 93 of the 607 cards carry a persistent bonus that is not a song. By behaviour: BuffAttack 22 cards (12 classes), no behaviour 10 (the prevention trackers `RoundGuards` already prices), EndTurnAbility 7, StartTurnAbility 5, BuffTarget 4, Retaliate 4, BuffMove 3, DuringActionAbilityOnMoved 3, OverrideAbility 3, BuffHealPerAction 2, DuringActionAbilityOnAttackAbilityFinished 2 (261 and Blood Hunger 499), and singles after that. Blood Hunger reads as 5 uses. **`P` could not be measured:** the 12 journals hold only 8 persistent runs (3 ended on the board: median 0 rounds, quartiles 0 to 3, longest 3; 5 were still up when the scenario ended: median 2, longest 17). So `P` is §3i's floor, `Horizon.Cap` = 2.
- **G2, the triggers** (read in the decompiled game, written here in my own words). A tracker loses one use each time its trigger fires. A BuffAttack bonus uses one up for each attack it buffs (one for the whole action when it buffs the entire action). StartTurn and EndTurn abilities are run from the active-bonus list and use one up each time they run. Whether a StartTurn bonus fires in the round it is played was not settled, so no fire is counted in that round. `BuffHealPerAction` is a heal-strength buff, not Blood Hunger.
- **What is priced:** a heal after the covered figure's attacks (Blood Hunger), Poison after Move actions (Epidemic), a start- or end-of-turn heal on the character alone or an attack, and a plain BuffAttack on the character alone. **Named, not priced:** everything else with a persistent bonus (BuffTarget, BuffMove, Retaliate, ShieldIncomingAttacks, PreventAndRetaliate, the `DuringActionAbilityOn*` family, StartTurn heals on allies, and fires that are neither a heal nor an attack, such as 53, 187, 219, 416, 277 and 450). The name is the behaviour ("BuffAttack"), not `AddActiveBonus`, so the Cards tile says what is left out.
- **Fires count from the next round only.** The rounds priced are `min(uses ÷ fires a round, Horizon.Cap, rounds the scenario still needs)`. A summon acts just before its owner, so the order of turns inside the round is not weighed. A conditional bonus (a filter beyond the target type) counts half (`ConditionalShare`).
- **Round-duration `BuffAttack` and `BuffMove` abilities are left as printed** (21 effects, e.g. 26, 40, 58, 103): they are priced as the attack or move they say.
- **A fault found on the way** (`PersistentAsAttackProbeTests`). Before this, a persistent `BuffAttack` or `BuffMove` typed as `Attack` or `Move` was played as a real attack or move: card 88's bottom counted 2 damage now, and 40, 58, 69 and 103 the same. Persistent ones are now bonuses.
- **A switch for measuring:** `GHCOACH_NO_BONUSES=1` reads every persistent bonus as before (`PersistentBonuses.Off`).
- **Measured on the 12 journals** (`review --budget-ms 1000`, with the switch and without). The "As advised" counts are the same in all 6 journals that have them (13 of 33, 33 of 115, 32 of 72, 4 of 14, 6 of 14, 3 of 14), and "advice ahead by" moves by at most 1.6. Of 312 advised plays, **3 changed**, all to a pair with Blood Hunger, now priced as a heal for the Bear (scores 8.2 against 7.3, 3.0 against 2.6, and -2.3 against -2.5). The number of plays weighed for some turns falls (for example "played 2 of 14" becomes "2 of 11", and 14 becomes 5 once), which is the persistent buffs no longer fanning out into attack options.
- **Timing gates failed on a slow machine, not because of this.** In the full engine suite on 2026-12-18, `CardSelectionRealTests` (p95 4589 ms against 3000), `LiveAdvisorRealTests` (p95 3561 ms) and `FirstPlayCasesRealTests` ("pairs cut short") failed. `CardSelectionRealTests` alone gave p95 4390 ms with the switch on and 4743 ms with it off, against 3133 ms earlier the same day. **Open:** re-run the three when the machine is quick again.

**The all-class audit, built 2026-12-18 (§4d D7, `AllClassesAuditTests`).** All 21 classes, 607 cards, 1,214 halves were played on a 3 × 9 board (the character, an enemy at 1 hex and one at 3, an ally, room for a summon) through `LegalPlays` and `PlayValues`: **no card fails to read, and every half has a play.** What the Cards tile's pricing (`CardValues`) leaves out, by halves over all classes (`dotnet test ... --filter-class ...AllClassesAuditTests --output Detailed` prints it by class):

| Left out of the price | Halves | Classes | | Left out of the price | Halves | Classes |
|---|---|---|---|---|---|---|
| Loot | 48 | 21 | | Push | 12 | 7 |
| **AddActiveBonus** (§4g) | 39 | 16 | | Strengthen | 11 | 6 |
| Summon | 36 | 9 | | Trap | 11 | 4 |
| Null | 32 | 9 | | Bless | 11 | 4 |
| Kill | 18 | 11 | | Poison | 11 | 5 |
| AddDoom | 18 | 1 (Doomstalker) | | RecoverLostCards | 10 | 6 |
| Stun | 14 | 9 | | PreventDamage | 10 | 7 |
| DestroyObstacle | 13 | 2 | | Immobilize | 10 | 9 |
| Invisible | 13 | 6 | | PlaySong | 10 | 1 (Soothsinger) |
| Curse | 13 | 5 | | the rest | 8 or fewer each | |

Reading it: the tile prices attacks, heals, shields, moves and retaliate only, so the conditions (Stun, Curse, Poison, Bless …) show here, though the advisor itself prices several of them (§3h, §3q). The advisor's own "not priced" lists are on each answer's `notPriced`. **§4g's order from this list:** `AddActiveBonus` first (39 halves, 16 classes, the question you asked), then the families of decision 2 by their count in G2. Loot (48) is a different matter: it is priced by the scenario goals (§3s), not by a card's worth.

**Measured before it ships.** As §3q:
- Every test green.
- Q1's "not priced" lists, before and after, on the 148 turns and 168 card choices.
- The top turns that change, with the six largest printed and read. The Beast Tyrant and the Plagueherald are expected to move most.
- Agreement by class.
- No turn or card choice scores lower, since options only gain worth (§3j's lesson).
- p95, alone, in Release: turns +10% at most; card choice at most 3 s.
- The all-class audit's "not priced" list shrinks by the families built.

**What it leaves out.**
- Bonuses on hidden allies' cards.
- The rare families, beyond naming them.
- A bonus's worth past `P` rounds.
