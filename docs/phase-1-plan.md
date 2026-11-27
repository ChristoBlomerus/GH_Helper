# Phase 1 plan: live overlay on the plugin journal

> **Status (2026-11-20): Phase 1 is done.** **D1 confirmed** and **D10 decided** by you on 2026-11-19. M0 to M7 are done: M5's screenshots were approved, and the M7 exit gate was run on the gaming PC (results first below). Open items: co-op with hidden hands (needs a friend), and the stretch items (card value table, facts feed, Steam auto-detect), which wait for your call. The luck index was built on 2026-11-20. The plugin ships inside the installer.
> **Setup file drop location (your instruction, 2026-11-19):** `\\Realitywarp-gam\lan st`. Since 2026-11-20 I copy each rebuilt installer there straight after building it, without asking (your instruction); other share writes still need your OK.

### M7 results (2026-11-20): the exit gate
| Gate item (§6) | Result |
|---|---|
| 1. Live, p95 lag under 1 s | **Met.** 12 of 15 one-minute windows: p50 224 to 330 ms, p95 283 to 433 ms. The other windows were catch-up reads (see below). |
| 2. Replay equals live | **Met.** The live host's session file `journal-20261120-072411-2020-s1.json` and an instant replay of the same journal are identical: scenario header and all five tiles (replayed from this PC with the gaming PC's own rules export). |
| 3. Layout | **Met.** Survives a restart (your check); reset, undo, hide and add-back are covered by the end-to-end tests. |
| 4. Focus and speed | **Met for focus and hotkeys** (your check: the overlay doesn't take the game's focus, `F9` and `Shift+F9` work). FPS was fine on 0.1.1 (M1) and was not measured again on the new build; nothing since added a loop or animation. |
| 5. Co-op, hidden hands | **Not done** (needs a friend). Doesn't block Phase 2. |
| 6. Installer | **Met.** On the gaming PC: install over an existing BepInEx and plugin, update, uninstall (BepInEx, journals and the data folder kept), and a re-install on the cleaned PC (the two DLLs were byte-identical to the bundle, `install.json` correct). The uninstall that deletes the plugin's `.cfg` is tested but has not been run on the real PC. The fresh path with no BepInEx is optional and not run. |

- **Lag log:** `logs/host.log` lines now carry a UTC time, and reads of lines written before the host started (an old journal read from its start, which happens whenever the overlay restarts mid-session) are counted apart instead of inflating p95 (five windows in today's log showed p95 from 28 s up to 53 minutes). If a real lag outlier shows up now, the time says when. Tests: 3 in `StatePublisherTests`.
- **Layout editor "tiles won't move or resize" (your report, 2026-11-20):** it worked again by itself; the cause was not found. I could not reproduce it, and a new end-to-end test (`layoutLive.spec.ts`: drag, hold and resize for seconds while a real journal keeps replaying) passes. Two behaviours that look like a fault and are not: a tile dropped on another leaves its corner under the other tile, and a tile resized past the screen edge snaps back on release. If it comes back, read the edit bar's pointer counters first (down/move/up/cancel).
  - **Cause found (2026-11-22, your counters: `down` stuck while `up` rose):** the overlay window never takes focus, so Chromium answers Windows' "activate on this click?" (`WM_MOUSEACTIVATE`) with `MA_NOACTIVATEANDEAT` when a click lands on the window itself, and Windows drops the button-down while still delivering the moves and the button-up. Chromium's hidden child window (`Chrome_RenderWidgetHostHWND`) answers "don't activate" and lets the click through, and it is there on some runs and not on others, which is why the fault came and went. Reproduced on the dev PC with real mouse input by starting the overlay with `--disable-legacy-window`: `down 0 · up 1`. **Fix:** `renderer/src/input/lostPress.ts` supplies the lost press while the overlay takes the mouse (the first move with the left button held starts the drag right there; a button-up with no press becomes a click). The window stays non-activatable, so the game never loses focus. The counters now also show `recovered N`. Tests: 12 unit tests, an App test, and an end-to-end test that sends only moves and the button-up (it failed on the old build and passes now). **Confirmed on the gaming PC in a real scenario (2026-11-22).**
- **Docs updated for M7:** roadmap (Phase 1 rewritten as done; "why journal-first"; Phase 5), architecture (§2, 3.1, 3.3, 3.4, 5, 8, 9, 10 with "Built in Phase 1" notes), gaming-pc-setup (stray copies, uninstall, shares), metrics (Source column, cards on the board), README (status, installing and running). **Not done:** retaking the screenshots with the active-card indicators (it would overwrite the approved ones).

### M5 results (2026-11-19): core built, waiting for your screenshot OK
- **The five tiles** (`renderer/src/tiles/`): Board, Pace, Damage, Support and Deck, each a ledger table on the slate panel with a title in view mode (edit mode shows the frame's title bar instead). `TileContent.tsx` is now the registry; the M4 one-line stand-ins are gone from the page.
  - **Damage:** effective damage with a bar to scale (overkill as a striped tail), overkill share, kills, kills before act, conversion, and a sparkline of party damage per round (inline SVG, no chart library; readable aloud as "round 3 29, round 4 0, …").
  - **Support:** shield, heal, wasted heals, cleanses, tank share of hits (and of damage).
  - **Pace:** hand/discard/lost as counts and one strip, turns left (the party's lowest is red, only when someone has more), what one more lost card costs, damage negated, XP and XP a round, "long rest" tag.
  - **Deck:** cards left, ×2, ×0, bless, curse, "Shuffle next", the average attack and chance of 0 at base 3 with none, advantage and disadvantage, the unknown-card and after-reshuffle notes, "As of <phase>". The base 1–6 table is in the DOM but shown only when the tile is at least 340 px tall and only when one deck is shown, so it never pushes a second deck out. Another player's deck says "Hidden in co-op".
  - **Board:** round numeral, phase in words, "Joined at round N", "Scenario finished", monsters by side (Enemies, Second enemies, Allies, Neutral), strong and waning elements named in words, and the host line.
  - **Special states:** no first snapshot yet, no live scenario, rules export missing or failed or loading (Deck), host restarting, journal quiet for over a minute (`useJournalQuiet`: live only, never in a replay), an unknown deck availability or faction (shown as sent).
- **Looks:** dark war-table HUD as agreed. Brass headings, parchment text, one colour per meaning (amber effective damage, striped muted overkill, steel shield, green heal, red danger), tabular numerals, two font families. Tokens are in `assets/main.css`; the panel is 92% opaque so the colours keep 4.5:1 even over a white game screen. Column abbreviations (Over, Early, Conv., Per lost, Wasted, Tank) are explained in a footnote, because view mode has no mouse and tooltips never show.
- **Default sizes were retuned on real data** (the M4 sizes cut the last columns off). Tiles now start at 360–448 px wide; on 1080p and 1440p screens the defaults do not overlap. On a 720p screen five tiles of that width overlap; the layout test now checks that only from 1080p up, and the user moves or hides a tile there.
- **Checks:** 571 unit tests (97.6% statements, 93.2% branches, 98.2% lines); lint, typecheck clean; 16 end-to-end tests pass. A skipped e2e spec (`e2e/screenshots.spec.ts`, run with `GHCOACH_SCREENSHOTS=1`) takes the two screenshots from a stand-in host (`e2e/screenshotHost.cjs`) that sends one full snapshot.
- **Reviews:** typescript-reviewer and react-reviewer, no CRITICAL. Fixed: the sparkline had no intrinsic size; the journal-quiet warning flashed when the host came back at the same line count; `enemy2` and `neutral` sides had no names; the full odds table could push a second deck out; the abbreviations were only tooltips; pile counts had no labels for a screen reader; everyone-tied was marked as "fewest"; colours fell below 4.5:1 over a bright backdrop; a Deck `Record` lookup by host string is now a `Map`.
- **Known, not fixed:**
  - A tile cannot scroll, so a party of four with summons in a tile at its default height cuts off the last rows (no "+N more" yet). Resize the tile in edit mode.
  - Quiet mode replaces the host line, so it hides a host error or a missing rules export until the journal moves again.
  - The edit bar still shows the pointer counters (kept from M4 as a diagnostic).
- **Built after M7 (2026-11-20, your call):** the luck index, simple version (below). A real journal (`journal-4`, replayed against the real rules export) gives Berserker +10.85 over 2 attacks, which are two ×2 draws from a deck that averages about +1.
- **Built after M7 (2026-11-20, your call):** assists on the Damage and Support tiles. A character's card played by someone else is credited to its owner as an assist, and the actor keeps the number; the owner comes from the rules export. See [metrics.md](metrics.md).
- **Not started (stretch):** card value table, facts feed, Steam library auto-detect.
- **Installer:** rebuilt with M3, M4, M5 and M6 item 4 (still version 0.2.0, SHA-256 `E60948E39D30E033AE0787D0C707F424FBAF5B5A6501B324F25903CE551D10A9`) and copied, with your OK, to `\\Realitywarp-gam\lan st\GhCoach-Setup-0.2.0.exe`; the hash on the share matches. The older `GhCoach-Setup-0.1.1.exe` is still there, untouched.
- **Screenshots:** you approved them (2026-11-19).
- **Accept check against real journals (2026-11-19): passes.** I replayed all five saved journals in `captures/raw` through the real host (`replay --phase-delay-ms 0`), took the last `state` line, and compared its Damage tile with `GhCoach.Cli journal` and with the raw events:
  - Effective damage and overkill per character and summon are identical in all five (for example journal 3: Plagueherald 34 + 1 overkill, Berserker 14 + 3, Bear 17 + 1; journal 4: Berserker 18 + 8, Bear 1 + 2).
  - The sparkline rounds equal the CLI's per-round totals minus overkill (journal 3: CLI 24, 46 → tile 24, 41; journal 4: CLI 29 → tile 19).
  - Kills match a count taken straight from the raw damage events (victim `Health <= 0`, once per monster): journal 3 Plagueherald 2, Berserker 1, Bear 1; journal 4 Berserker 2, Bear 1; journal 5 Bear 1; journals 1 and 2 none.
  - Not covered: the Deck tile's odds (no rules export was available to the replay), and a replay is not a live game; M7 covers both.
- **Luck index, what the real journals show:** the draw strings in `SEventAttackModifier` are display text (`+2`, `x0`, `<sprite name=Heal> <sprite name=Rolling>`, several per rolling chain), not card names, while the live deck is counted by card name (`AMC_Basic_P1`, `AMC_Heal3_R`, `Curse`). Several cards print the same text, so matching each draw back to a card is ambiguous and the deck between two `live` lines can only be approximated. A simple version (expected attack from the deck at the latest `live` line, minus nothing) is possible; whether that is accurate enough is your call.
- **First live run on the gaming PC (2026-11-19, evening): no journal, stale tiles.**
  - **Cause:** `Player.log` had `TypeLoadException: … 'GhCoach.Contracts.JournalLine'`. Old `GhCoach.Bridge.dll` and `GhCoach.Contracts.dll` (from the earlier manual drops into `plugins\`, 10:30) sat beside Setup's `plugins\GhCoach\` copies. The game loads one assembly per name and took the old Contracts, which has no `JournalLine`, so the new plugin crashed in `Awake` before it logged anything. No new journal was written, and the overlay kept showing the newest older one (hence "Pace shows last round's state").
  - **Fix (with your OK):** the two old DLLs were deleted through `\\REALITYWARP-GAM\plugins` (the `BepInEx` share is read-only). Only `plugins\GhCoach\` remains.
  - **Confirmed (2026-11-20, 07:24):** after a relaunch the BepInEx log shows `Loading [GhCoach Bridge 0.2.0]`, `Journal started in BepInEx\GhCoach` and both hooks, with no TypeLoadException. The journal `journal-20261120-072411-2020.ndjson` (1.34 MB, 1,800 lines, 78 `live` lines) covers round 8 to the card selection of round 9. You then confirmed that Pace showed the right round at card selection. The earlier timing theory (snapshot taken before the round-end card moves) was wrong: the last `live` line already has round 8's hands, discards and reshuffled modifier decks.
- **M7 first results (2026-11-20, installer not yet re-run on the PC):**
  - **Live equals replay:** `sessions\journal-20261120-072411-2020-s1.json`, written by the live host on the gaming PC, is identical to an instant replay of the same journal (all five tiles and the scenario header) when the replay uses the gaming PC's own `ModdingExport` (`--rules \\REALITYWARP-GAM\Gloomhaven\ModdingExport`). Without the rules export only the Deck tile and the display names differ (`SawbonesID` against `Sawbones`); every number matches.
  - **Lag (`logs\host.log`, 15 one-minute windows):** 12 windows have p50 224–330 ms and p95 283–433 ms, so the under-1-s gate holds in steady state. Three windows are far above it: p95 56,796 ms (first window), p95 50,645 ms (2 publishes), and p50 2,953,869 ms (2 publishes, the last line, written when the overlay restarted at 08:17 and re-read the 07:24 journal, so those lines were about 50 minutes old). They match catch-up reads when the host starts or restarts, the effect already noted in §3.1, but the log has no timestamps so the first two aren't proven. Proposed: timestamp the lag lines and leave catch-up reads out of the sample.
  - **Confirmed by you (2026-11-20):** the layout comes back after a restart, and the overlay doesn't take the game's focus.
  - **Uninstall (you ran it 2026-11-20, 08:26; I checked the gaming PC over the shares):** `plugins\GhCoach\` is gone and `plugins` is empty, `BepInEx\GhCoach\install.json` is gone, no `.ghcoach-tmp`/`.ghcoach-bak` files or `old-plugins` folder are left, BepInEx (`core`, `config\BepInEx.cfg`, `cache`) and all nine journals stay, and the overlay's data folder (`layout.json`, `settings.json`, `sessions`, `logs`) stays, as designed. One leftover of ours: `BepInEx\config\dev.ghcoach.bridge.cfg` (the plugin writes it at run time, so the manifest doesn't list it). You confirmed the app was removed. Not checked: the game root (`winhttp.dll`, doorstop files are not shared).
  - **Fixed (2026-11-20, your call): uninstall now deletes that config file.** Two new tests in `ModRemoverTests` (the file goes and another mod's config stays; the file doesn't stop BepInEx going when GhCoach added it). The Setup tests pass (134). The installer is rebuilt; it's not on the share yet.
- **Pace: cards on the board (built 2026-11-20, your idea; not yet seen in a real game):**
  - **Why:** the plugin never read the game's active area (`CharacterClass.ActivatedAbilityCards`), so a persistent card on the board was in none of hand, discard or lost. In journals 4 and 5 a character's piles add up to one card fewer than their deck in 19 and 66 snapshots, which fits that (the latest journal has none).
  - **Plugin:** each player in the `live` line gets `active` (ids of the cards on the board) and `activeLost` (the ones whose played half sends them to the lost pile when the bonus ends, from `SelectedAction.CardPile`, with `LastSelectedAction` as the fallback and "not lost" when unknown). Written even when other players' hands are hidden, because the cards are face up. The journal stays v1; old journals have neither list and show nothing extra.
  - **Host:** `PaceRow` gets `active`, `activeLost` and (first build) `activeHolds`, which was split into `activeBack` and `activeBurnt` the same day (see "Tile reworked" below). `turnsLeft` still doesn't count the active cards until they are back.
  - **Tile:** cards that will come back are an "On board" pile (brass) with a brass strip segment; cards that will be lost are a pending `+N` after the Lost count and a striped segment, so they count towards burnt without hiding that they are still out; the Turns cell shows "N held back"; the legend and footnote mention the new parts only while a character has them.
  - **Checks:** 14 new tests across the plugin snapshot (3), engine reader (2), host builder (2) and tile (7), plus the golden `state.json` fixture (only the pace rows changed); solution 721 tests, 0 failed (22 env-gated skips); overlay 578 unit tests, typecheck, lint and 16 end-to-end tests pass. No separate code-review agent was run (it is a small change). The screenshots in `docs/screenshots` were not retaken (that would overwrite the approved ones).
  - **First real game (2026-11-20, round 11, journal `journal-20261120-093356-3976`):** you played the Berserker's Vengeful Barrage (345) top and ended his turn. The journal shows it: the Berserker's `active` went from `[437, 332]` to `[437, 332, 345]`, and `activeLost` matched in all three. So `SelectedAction` is set while a card is on the board, and the split is right: the card's data says `Discard: [Lost, Discard]` (top is lost), and 332 and 437 are lost on their played halves too.
  - **Found by that run, fixed the same day:** card 437 is the Sawbones' Research the Cure, whose bottom is a persistent buff with `GiveAbilityCardToActor`. The Sawbones gave it to the Berserker, so it sat on the Berserker's board. The Pace tile therefore charged it to the Berserker while the Sawbones was the one a card short. The plugin now credits each active card to the character whose deck it belongs to (`ClassID`), and an unreadable or unknown owner stays with the holder. Two more plugin tests (62 in Contracts). The installer is rebuilt; copying it needs your OK.
  - **Still to check:** that the tile numbers match the table once the fixed plugin is installed (the Sawbones should show one lost-when-ended card, the Berserker two).
  - **Tile reworked after you saw it (2026-11-20, old overlay):** the "+3" had no visible label (the explanation was in a tooltip and the overlay has no mouse in view mode), and "N held back" lumped two different things together: for a card that is lost when it ends it suggested turns that never come back (your Berserker would have read about 14). Now `activeHolds` is split into `activeBack` (turns gained when the cards that return are back; shown "+N when back" in brass) and `activeBurnt` (turns the cards that will be lost cost; shown "−N burnt" in red, and `turnsLeft` already leaves them out, so it doesn't change when they end). The legend says "On board, back when it ends" and "+n on board, lost when it ends", and the footnote explains "When back" and "Burnt", each only while shown. Tests: host 2 changed and 1 added, tile 9, golden fixture regenerated (only the pace rows). Overlay 581 tests, typecheck and lint pass. Card names in the legend were not built (your choice: items 1 to 3).
  - **Description (2026-11-20, your request):** the Pace footnote now always explains the active card indicators (On board, +n, When back, Burnt), not only while a character has them, so the tile teaches them before the first persistent card is played. The footnote grows by three lines, and a tile cannot scroll, so a Pace tile at its default height clips the end of it: make it a little taller in edit mode.
- **Layout editor: "tiles won't move or resize" (your report, 2026-11-20; cause not found):** edit mode opens, but tiles don't move or resize on the gaming PC. I could not reproduce it. `layout.json` there was saved at 10:12 after the overlay restarted at 10:07, so editing worked at least once on this build. A new end-to-end test (`layoutLive.spec.ts`) drags and resizes a tile for several seconds while a real journal keeps replaying, which the older editor tests didn't do, and it passes. While looking I found two things that are not this fault: a tile dropped on top of another one leaves its resize corner (and maybe its title bar) under the other tile's content, and a tile resized past the screen edge snaps back on release (both by design, and noted in M4). To find the cause I need the pointer counters in the edit bar ("pointer: down N · move N · up N · cancel N") before and after you press on a tile's title bar.
  - **Where things are:** `\\REALITYWARP-GAM\ghcoach-overlay` (the overlay's data: `logs\host.log`, `layout.json`, `settings.json`, `sessions`) and `\\REALITYWARP-GAM\BepInEx\GhCoach` (journals).
  - **Setup now cleans up (built 2026-11-20, your design: keep everything of ours in one folder and delete what is not in the manifest, for our own folder):**
    - `BepInEx\plugins\GhCoach\` is made to match the bundle: any file in it that the bundle doesn't have is deleted (backed up until the install commits, restored if it fails).
    - In the rest of `BepInEx\plugins`, which other mods share, a file is moved (never deleted) to `BepInEx\GhCoach\old-plugins\<date-time>\` only when its name is one of ours **and** its assembly name matches (checked by reading the assembly). A file with our name that isn't our assembly, or can't be read, is left alone and named in the result. Other mods' files, including their own libraries, are never touched. Folders that are links are never entered.
    - The result message lists what was moved, removed and left alone. Uninstall still removes only what the manifest lists, so the moved copies stay (with the journals).
    - Reviewed by the C# reviewer: no critical or high findings, no way found to touch another mod's file. Fixed from the review: a link planted at a temp name is replaced instead of written through; an existing backup is never overwritten (a numbered name is used); the dated folder is UTC and never reuses a name, so an earlier moved copy is never replaced; the temporary and backup files of a crashed install are left for you, not deleted as "unlisted"; folders the removal empties are removed, so an uninstall can remove our folder; a manifest entry whose file is already gone is no longer reported. Not changed: unreadable folders are skipped without a message; a stray copy newer than the bundle is still moved (nothing is lost, it is kept); a hard kill mid-install can leave a `.ghcoach-bak` file in `plugins`.
    - Tests (`ModInstallerCleanupTests`, 14 cases): moved from the root and from another mod's folder, the dated folder layout, an earlier moved copy never replaced, another mod's files untouched, look-alike files left alone, own folder mirrored, crash leftovers kept, an existing backup kept, emptied folders removed, cleanup on an already-current install then nothing to do, full rollback when the move fails, uninstall keeps the copies. Not covered by a test: links and junctions (creating them needs rights the test machine may not have). One older test that asserted the previous rule (an install leaves unlisted files in our folder alone) was rewritten: it now checks that uninstall leaves a file added after the install.
    - Not built: a warning in `mod status` while a stray copy exists (it would need the status schema, the zod schema and the tray to change); the install result carries the news instead.
  - **Pace timing:** my first guess (snapshot taken before the round-end card moves) is unconfirmed and probably not the cause; re-check once a real session journal exists.
- **Cleaned up (2026-11-20, with your OK):** the unused `SampleTile.*`, `debug/DebugPanel.*` and `debug/summarizeTiles.*` files and their tests are deleted.

### M4 results (2026-11-19): done
- **Accept checks pass, as Playwright tests against the real built app (14 in all, 6 of them new here):**
  - A tile dragged by its title bar lands on the 8 px grid, is saved to `layout.json` and is in the same place after a restart.
  - A hidden tile stays hidden after a restart, and the edit bar's ＋ buttons bring it back.
  - Reset puts the default layout back; Undo brings the moved one back (one step, 10 s).
  - The tray's Reset opens edit mode and resets.
  - A second display key has its own layout, and switching back finds the first one as it was (test-only display override).
  - The edit bar takes the mouse only on its buttons, so a tile dropped under its text can still be grabbed.
  - Dragging uses a CSS transform; the position is saved on release, not during the drag.
- **Built (all under `overlay/src`):**
  - `shared/layout.ts` (the file's zod schema, strict for what the page may send and forgiving when reading the file; one bad display or tile never loses the rest), `channels.ts`, `ghcoachApi.ts`.
  - `renderer/layout/layout.ts` (pure: default layout, move and resize with 8 px snap, minimum sizes and keep-on-screen, hide and show, per-display layouts) and `useLayout.ts` (loads, applies changes, sends them to be saved, reset with undo).
  - `renderer/tiles/TileFrame.tsx` (react-rnd; in view mode no handles and no mouse), `TileContent.tsx` (a one-line summary per tile until M5), `renderer/edit/EditBar.tsx` (hint, ＋ palette, Reset, Undo, the pointer counters kept as a diagnostic).
  - `main/layoutStore.ts` (`layout.json`: debounced 500 ms, atomic, a damaged file moved aside), `layoutIpc.ts` (three handlers that answer only the overlay page), `displayInfo.ts`, a tray item **Reset layout**, and a flush of a pending save when quitting.
  - The preload bridge gained `onDisplay`, `onCommand`, `getDisplay`, `getLayout` and `saveLayout`. It has no generic send or invoke, validates what it pushes and what it sends, and `getDisplay`/`getLayout` are pulls, which also closes the missed-first-push gap for the display and layouts.
  - The e2e hook (unpackaged and `GHCOACH_E2E=1` only) gained `setMode`, `resetLayout` and `setDisplayKey`.
- **Tested:** 351 Vitest tests, 98.1% line and 92.4% branch coverage; 14 Playwright tests; `scripts/verify.ps1` passes end to end.
- **Reviews (typescript-reviewer, react-reviewer): no CRITICAL or HIGH. Fixed from their MEDIUM findings, each with a test:**
  - A `layout.json` that could not be read (busy, no access) was later overwritten by the first change. Nothing is written now until a load has succeeded.
  - A tray reset arriving before the saved layouts had loaded would have sent main a file holding only this display, dropping the other displays' layouts. Changes are ignored until the layouts are loaded.
  - Windows announcing the same display again, or a second Reset, took away the undo. Undo now goes only when the display really changes, and a Reset of a layout that is already the default does nothing.
  - A click on the resize corner without moving counted as a change (a save, and the undo gone).
  - A tile dropped under the edit bar could not be grabbed; the bar now takes the mouse only on its buttons.
  - `tiles` and `hidden` in a layout are capped at the number of tiles, in the schema and when reading the file.
  - The Undo button no longer says "(10 s)", which read like a countdown it was not.
- **Found by trying it:**
  - In jsdom (no layout) react-rnd measured its own transform twice and drew a controlled tile at double its position; the real browser is right, as the Playwright drag tests show. The unit tests stub the bounding box and sizes the way a browser reports them.
  - The e2e machine's real display is 2560×1440 at scale 1, so a test that forced the key `2560x1440@1` was not a second display; it now uses a key no monitor has.
- **Known and left open:**
  - A monitor that goes away for a moment (sleep, KVM switch) makes the overlay fall back to the primary display and save that choice, so it does not return when the monitor does. (From M1/M3 display handling, not new here.)
  - A tile can be dragged or resized past the display edge while the mouse is down; it snaps back inside on release. (`bounds="parent"` would clamp it in the browser but zeroes every drag in jsdom.)
  - A refused save (`saveLayout` answers false) is neither shown nor logged; a failed write to disk is logged in `logs/host.log` but not shown.
  - `TileFrame` is not memoized, so all five tiles re-render on each 4 Hz state; negligible now, to be looked at if the M5 tiles get heavy.
  - M3's open item about a one-off mode or status push missed by a late subscription is still open (the state heals; mode changes are rare).
  - `SampleTile.tsx` and its test were no longer used by the app and were deleted on 2026-11-20.
  - Not run: two real monitors (the display override stands in for the second).

### M3 results (2026-11-19): done
- **Accept checks pass, as Playwright tests against the real built app and the real host:**
  - A killed `GhCoach.Host` shows "Host restarting…" and a new host is running within 2 s (the first restart delay is 1 s).
  - An invalid host line is logged to `logs/host.log` ("Dropped an invalid line from the host: …") and ignored; the valid lines around it still arrive, and an unknown message type is ignored without a log line.
  - After the app quits, the host's process id no longer exists.
  - Also: the page shows round 6 and phase `Action` from a paced replay of the synthetic journal; the renderer has no Node and only the three listening calls (`onMode`, `onState`, `onStatus`); every permission the page asks about is refused.
- **Built (all under `overlay/src`):**
  - `shared/`: `protocol.ts` (zod schemas and `parseHostLine`, checked against the golden files), `appStatus.ts` (host run state, the tray status line), `channels.ts`.
  - `main/`: `settings.ts`, `hostLaunch.ts`, `hostSupervisor.ts` (restart and stop policy, with injected clock and process, so it is tested without a real process), `hostProcess.ts` (line buffer, the capped 5 MB host log, the `child_process` adapter), `hostRelay.ts` (the role the plan called `ipc.ts`), `errorText.ts`, `trayMenu.ts` (status line, Journal folder…, Rules export folder…, Opacity ▸, Open data folder), `index.ts`.
  - `preload/bridge.ts` (checks every pushed value again), a debug panel in the renderer (round, phase, one line per tile, host state), the synthetic journal `tests/fixtures/journals/synthetic.ndjson` (ASCII ids, six rounds), and `npm run build:host` (run by `predev` and `e2e`).
  - Electron fuses at packaging: `RunAsNode`, Node CLI inspect and `NODE_OPTIONS` off; only `app.asar` is loaded, with asar integrity checked. Read back from the built exe, and the packaged page was loaded and its bridge checked.
- **Tested:** 234 Vitest tests, 97.4% line and 90.7% branch coverage; 8 Playwright tests; `scripts/verify.ps1` passes end to end.
- **Reviews (typescript-reviewer, react-reviewer, security-reviewer): no CRITICAL; the TypeScript review blocked on two HIGH findings, both fixed with tests:**
  - Two overlapping `restart()` calls (two folder dialogs, a double click) started two hosts and orphaned one. A restart in progress is now shared, asking a host to leave twice reuses the first request, and `launch()` refuses to start while a host exists.
  - Settings updates started together (a display change and an opacity change) merged into the same old settings and wrote the same temp file, so one was lost or failed. Updates now run one after the other.
- **Also fixed from the reviews:**
  - A throwing listener (tray, relay) can no longer orphan a running host or crash the main process, and a failing launch decision goes through the restart delays.
  - A live host that exits with code 0 is restarted; only a replay "finishes".
  - A non-fatal child `error` event no longer counts as the host dying.
  - A last line without a line ending is delivered when the host exits; an over-long line is reported as such.
  - The tray menu is rebuilt at most once a second; opacity changes the window only after the setting is saved; folder settings must be drive or network paths that cannot pass for an option; errors in logs and dialogs no longer carry the user's profile path.
  - **`GHCOACH_HOST_PATH`, `GHCOACH_HOST_ARGS`, `GHCOACH_USER_DATA` and `GHCOACH_E2E` work only in an unpackaged app**, so an environment variable cannot choose what an installed app runs. (A packaged check can use Chromium's `--user-data-dir`.)
  - CSP gained `base-uri 'none'; form-action 'none'`; redirects are blocked as well as navigation; the debug panel wraps long text.
- **Found by trying it:** `grantFileProtocolExtraPrivileges: false` (suggested by the security review) leaves the packaged page blank, because a page loaded from `file://` can no longer load its own scripts. That fuse stays at its default.
- **Known and left open:**
  - The zod enums for `hello.mode` and `status.rules.state` are stricter than the host's plain strings, so a new value in a newer host would make that message invalid. The app and host ship in one installer, so their versions match; add a fallback if they are ever updated separately.
  - A page that loads before its first subscription could miss the one-off push of the mode or status (the state is re-pushed four times a second, so it heals). Not seen; the fix is a pull call (`getMode`, `getStatus`), which belongs with M4's other calls.
  - Protocol arrays and strings have no size limits beyond the 4 MB line cap; the host log's write queue is unbounded if the disk stalls; a settings file that cannot be read is replaced by the next save.
  - The host reports a huge `lagMs` in a replay (old fake timestamps); the overlay ignores it when the host says `replay`.
  - Stale tiles stay on screen, unmarked, while the host is restarting or idle.
  - Not run: the tray with the real menu open while the status changes, and the Display menu with two monitors (still untested since M1).
- **Not done here:** M4, M5 and M6 item 4 (done later; see their results). No file was copied to `\\Realitywarp-gam`; the 0.2.0 setup file is still waiting for your OK.

### M6 item 4 results (2026-11-19): done (the first-start dialog and Tray ▸ Game plugin)
- **Built (all under `overlay/src/main`):**
  - `modTool.ts` runs the host's `mod status|install|remove --json` and reads its last JSON line; nothing throws, every failure (host won't start, unreadable answer, timeout) becomes a `Failed` outcome with a message. `modProcess.ts` is the `execFile` adapter (no window, 1 MB output cap, tested against real child processes). `modSchemas.ts` has the zod schemas of the host's JSON (an unknown loader reads as `Other`).
  - `modPrompt.ts` (pure): what to offer from the status and the bundled version (install, update, game running, game not found, blocked, unavailable) and the tray's status lines.
  - `modFlow.ts` is the orchestrator, with everything injected and tested against fakes: the offer at start, the tray actions, choosing the game folder (kept only if `GH.exe` is there), the journal folder default, the one-time Export YML hint. `modDialogs.ts` is the thin Electron message-box layer.
  - Settings gained `gameDir` (drive paths only) and `exportHintShown`; the tray has **Game plugin ▸** (game folder, BepInEx and plugin versions, Install or update plugin, Remove plugin…, Choose game folder…).
- **How it behaves:**
  - **At start (installed app only):** with the plugin missing or older than the bundled one, a dialog shows the game folder and what will be added, with Install (or Update), Choose another folder… and Later. If the game is running, another mod loader is in the way, or the game isn't found, it says so. A run from the repository only reads the status for the tray.
  - **The journal folder** defaults to `<game folder>\BepInEx\GhCoach` as soon as the plugin is installed (also an older one the user said Later to), when none was chosen, and the host is restarted to follow it. The Export YML hint is shown once, if the game's export folder is missing.
  - **Install** goes into the folder the user was shown, not one the host finds again by then. Only one flow runs at a time; a tray click while a dialog waits is ignored.
- **Accept checks:** in Playwright against the real built app and the real host, a game folder without the plugin shows "BepInEx not installed / GhCoach plugin not installed" under Game plugin, and a folder without `GH.exe` says so. The install itself (against a fake game folder) is the C# tests' job (M6); the real one is M7.
- **Tested:** 472 Vitest tests, 98.0% line and 92.5% branch coverage; 16 Playwright tests; `scripts/verify.ps1` passes end to end.
- **Reviews (security-reviewer, typescript-reviewer): no CRITICAL or HIGH. Fixed, each with a test:**
  - A timeout killed an install half-way (the host deliberately ignores Ctrl+C for that reason). Status now has 30 s; install and remove 10 minutes, and a stop says the game folder may be partly changed. Error text no longer carries the command line.
  - A game folder from `settings.json` could be a network or device path, which the host refuses but the folder picker would have touched. `gameDir` is now drive-only.
  - An older plugin with "Later", a running game or another loader in the way left the journal folder unset (an empty overlay); a folder chosen from the tray was not settled. Both now settle.
  - "Blocked" said "not installed" for an installed plugin and repeated at every start; it now appears only when there is something to install or update, and says installed or updated.
  - Remove defaults to Cancel; host text in tray labels has `&` escaped and is cut at 120 characters; a host failure while checking a chosen folder no longer reads as "no game here".
- **Known and left open:**
  - If an install is killed half-way (power loss, task manager), the host does not yet recover leftover `*.ghcoach-bak` and `*.ghcoach-tmp` files at its next run, so the next status can read the half-copied BepInEx as another loader. (C# side.)
  - Plugin files that are damaged while the manifest is intact are not repaired by "Install or update" (it says "up to date"); the host's `--force` is not used by the app.
  - A pre-release tag (`0.3.0-rc1`) compares equal to the release, and an unparsable installed version counts as older.
  - The dialogs are plain message boxes with no parent window. Whether one can sit behind the always-on-top overlay over a fullscreen game is only seen on the gaming PC (M7).
  - `journalDir` and `rulesDir` still accept network paths (the share workflow needs them).

### M6 results (2026-11-19): done except item 4 (the app dialog; its results are above)
- **Built:** `src/GhCoach.Setup` (116 tests, 91% line coverage), the host's `mod` command (17 tests), `overlay/build/installer.nsh`, `scripts/build-installer.ps1`, the bundle allowlist test, and `third-party/` (licence texts and notices). One version now flows from `overlay/package.json` into the app, host and plugin (the plugin generates its `[BepInPlugin]` version from the build). The app is 0.2.0.
- **Accept check passes, with the real files:** the published host and the real BepInEx 5.4.23.6 files, against a fake game folder, go status → install → install again (no change) → remove, and the folder tree comes back identical.
- **Installer:** `overlay\dist\GhCoach-Setup-0.2.0.exe`, about 140 MB (the self-contained host is 71 MB of that). It holds the app, the host, and `game-mod\` (BepInEx, the plugin, the licences). BepInEx is pinned to 5.4.23.6 with a SHA-256 check at build time.
- **Reviews (C# and security) found real problems, all fixed with tests:**
  - A failed upgrade or adoption left a mixed-version plugin while saying it was undone. Replaced and deleted files are now backed up until the manifest is written, and a failure puts them back.
  - Remove could not finish if a folder had been deleted by hand, and left BepInEx's first-run files behind. Both fixed.
  - Remove trusted any path inside the game folder. It now deletes only the kinds of file an install adds (an allowlist), rejects alternate data streams, device names and `..`, and refuses anything reached through a junction or symlink.
  - A manifest with a blank entry crashed `status`; network and `\?\` game folders are refused; the "game is running" check is now whether `GH.exe` is write-locked (it no longer matches any process called `GH`).
  - Installing over the hand-copied plugin on the gaming PC (no manifest) is now an upgrade, not a conflict, and a newer plugin is kept unless `--force`.
- **Known limits:**
  - The installer is **unsigned**, so SmartScreen warns once, and the SHA-256 printed by the build script is the only way to check it.
  - Killing the installer process (not Ctrl+C, which is ignored during `mod`) within the fraction of a second the copy takes could leave BepInEx files with no manifest; a later install would then treat them as yours. A normal failure rolls back fully.
  - BepInEx's first-run files are only cleaned up when GhCoach added BepInEx and no other mod has left files in it.
  - The NSIS hooks compile, but they have not been run: the dev PC has no Gloomhaven. They run for the first time when you install on the gaming PC.
- **Deferred, now done:** item 4 (the first-start dialog and Tray ▸ Game plugin) waited for M3's host supervision and IPC; its results are above.

### M2 results (2026-11-19): done
- **Accept check passes:** `GhCoach.Host replay --journal captures/raw/2026-11-19-journal-4.ndjson --instant` exits 0 in about 1.4 s and prints exactly three valid protocol lines (`hello`, `state`, `status`), with 1,935 lines read and 0 bad. It writes one session file.
- **Built:**
  - Engine: `JournalReader.ParseLine`, `JournalKind.Live` and `Time`, `LiveState`, `ScenarioSegmenter`, the §4.1 metrics (kills, kills before act, conversion, shield/negation split, wasted heals, cleanses, tank hits, XP), `StaminaMath`, `DeckSummarizer`.
  - Host: `LineSplitter`, `JournalFollower`, `JournalReplayer`, `JournalPipeline`, `OverlayStateBuilder`, `StatePublisher`, `ProtocolWriter`, `CommandReader`, `SessionDumper`, `RulesHolder`, `HostOptions`; `DirectoryExportSource` moved into the host.
  - Docs and fixtures: [overlay-protocol.md](overlay-protocol.md), and golden files in `tests/fixtures/protocol/` that a C# test pins (`GHCOACH_UPDATE_GOLDEN=1` rewrites them).
- **Tested:** all .NET tests pass (562, of which 17 are skipped unless the env vars are set). Line coverage of the new code: Host 96%, Engine 99%, Contracts 91% (the only untouched Host file is `Program.cs`). The chunking property test (40 seeded random chunkings and one byte at a time, with multi-byte characters) ends in the same state as reading whole. `scripts/verify.ps1` passes, including the overlay's 49 Vitest tests and 3 e2e tests.
- **Against your five saved journals** (`GHCOACH_JOURNAL_DIR=captures/raw`): every journal replays with 0 bad lines; journal 3 holds two scenarios; 4 of the 8 kills come before the monster acts; damage totals equal the whole-journal stats; and **a live run (following a copy of the file) writes the same session files as an instant replay**, which is the exit gate's comparison.
- **Not checked:** that every modifier-deck card name in the `live` lines exists in the export. That test needs `GHCOACH_EXPORT_DIR`, and the export is on the gaming PC. The Deck tile's odds were therefore only exercised on synthetic decks, and their cost per publish is **not measured** (the replay above ran with the rules missing).
- **Plugin D8:** `JournalLine` in Contracts builds the `start`, `phase` and `event` lines with `t` (Unix ms), with tests; `Plugin.cs` uses it; plugin version is now **0.2.0**. It builds, but **has not been deployed**: that is a copy to the gaming PC and needs your OK. Until then, journals have no `t`, `status.lagMs` is `null`, and nothing else is affected. [journal-format.md](journal-format.md) documents `t` and corrects the `SEventAttackModifier` entry (it does have `ActorType`).
- **Found in the real data:**
  - The game logs some of a summon's own actions (its moves) with the actor type `Player`, so the Bear summon got a second, player row. A class known to be a summon from any event, the live list or the rules now never gets a player row.
  - The journal has only 3 enemy-damage events, all in round 3, so the sparkline of journal 4 is a single bar; that is the data, not a fault.
- **Code review** (csharp-reviewer) found three blocking issues and six more; all nine are fixed with tests:
  - a failed publisher stalled the host silently and skipped the final write at shutdown;
  - the first look at a slow network share ran before stdin was read, so a `shutdown` could wait for it;
  - Ctrl+C couldn't interrupt the stdin read;
  - unknown line kinds were counted as bad lines;
  - instant replay and the session writer caught only I/O errors, and a held-open file could make the atomic replace fail once;
  - a failing consumer ended following for good;
  - a failing change callback turned loaded rules into "failed".
  - Also fixed from the review: the sparkline now charts *effective* damage as §4.2 says (a new `EffectiveDamageByRound`); a launch with no scenario no longer leaves an empty session file; an unfinished last line of a saved file is read; the follower only moves to a newer file; a paced replay writes its last scenario when the file ends.
- **Known and left open (from the review):**
  - After a read error the file is re-read from its start, so for a moment the overlay can show earlier scenarios of the same journal before the current one. Cosmetic.
  - The lag samples include catch-up reads of an old journal at start-up, so the first p50/p95 can be large.
  - A late event carrying the previous round's number, arriving after the next round's phase line, would look like a round drop and open a new scenario. It hasn't been seen in the five journals; check it on a long live session.
  - Following a journal over a network share depends on the SMB client returning appended bytes. If `status.lines` freezes on the share while the game writes, re-opening the file every few seconds is the fix.

### M1 results (2026-11-19): accepted
- **Gaming-PC checks (your report):** all checklist items passed, on the 0.1.1 build, except item 8 (several monitors), which wasn't tested because there's one monitor. FPS was unaffected with the overlay shown; the game never minimized or lost focus. The accept rule (checks 1–4 and 7) is met, so the overlay approach stands and the fallbacks (windowed mode, second monitor, in-game tiles) aren't needed.
- **One unexplained failure:** on the first installed build (0.1.0), edit mode started and the move cursor appeared, but dragging and resizing did nothing. Under a real mouse on the dev PC both builds drag fine, and on the gaming PC 0.1.1 works. 0.1.1 differs from 0.1.0 only by the pointer-event counter line, so the cause of the 0.1.0 failure is not known (it may have been the install itself). The counter line (`pointer: down … · move … · up … · cancel …`) stays in the sample tile for now, to show what the page receives if it recurs; it goes away when the sample tile is replaced in M5.
- **Untested:** the tray's Display menu with more than one monitor (item 8). It only moves the window to another display's bounds; test it the first time a second monitor is connected.

### M1 build notes (2026-11-19)
- **Built:** the overlay window (transparent, frameless, always on top at `screen-saver` level, never focusable, no taskbar button), the tray (Hide/Show overlay, Edit layout, Display ▸, Quit), `F9` and `Shift+F9`, a single-instance lock, and one sample tile that ticks 4 times a second and can be dragged in edit mode. The renderer is sandboxed and context-isolated, with a production CSP and a preload bridge that exposes only `onMode`.
- **Tested:** 45 Vitest tests at 100% line coverage on the logic (mode state machine, window options, hotkey registration, tray menu, hook, tile, App), plus 3 Playwright tests against the real built app (window covers the display and can't take focus; the page starts in view mode and ticks; no Node in the renderer, only the mode bridge, strict CSP). `scripts/verify.ps1` now includes the e2e step, so the first e2e test arrived here, not in M3.
- **Found by running the real app:** Windows clamps a new window to the work area, so the overlay was one taskbar short (1392 px on a 1440 px display). Setting the bounds after creation fixes it, and an e2e test guards it.
- **Setup file:** `overlay/dist/GhCoach-Setup-0.1.0.exe` (115.9 MB, per-user, no admin, unsigned so SmartScreen warns once). It installs the app only; the game setup comes in M6. Dropped on `\\Realitywarp-gam\lan st` (SHA-256 matched). The packaged app was smoke-tested here: it starts, a second launch exits by itself, and quitting leaves no process behind. Renderer libraries are `devDependencies`, so the app archive holds only 23 files.
- **Installed and run on the gaming PC** by you (see the results above). Nothing was installed on the dev PC.
- **Tray icon** is still the template's atom icon; the real icon comes with the installer polish in M6.

### M0 results (2026-11-19)
- **Done:** `src/GhCoach.Host` (a stdin/stdout loop with `hello`, `ping`/`pong` and `shutdown`) with 11 tests; `overlay/` from the electron-vite `react-ts` template; `scripts/verify.ps1` (passes: 286 .NET tests, lint, typecheck, Vitest); the `.gitignore` entries. `npm run dev` opens the template window.
- **D5 passes:** `react-rnd` 10.5.3 renders on React 19.3.1 with no console warnings, and a drag lands on the 8 px grid (`overlay/src/renderer/src/tiles/rndSpike.test.tsx`). `react-rnd` is the tile placement library.
- **Pinned versions:** Electron 45.4.1 (the template shipped 44), React 19.3.1, Vite 8.3.8, Vitest 5.1.1, zod 4.6.7, TypeScript 5.9.x (7.0 was left alone: the lint tooling targets 5.x). Every dependency is exact (`.npmrc`: `save-exact=true`).
- **Not done yet:** a Playwright config and first e2e test, because the first one arrives with M3 (the package is installed).
- **`npm audit`:** 5 moderate findings, all in electron-builder's packaging chain (a minimatch denial-of-service issue). They are build-time only and never ship in the app; the only fix on offer is a breaking downgrade, so they stay until electron-builder updates.
- **Two environment traps, now handled in `scripts/verify.ps1`:**
  - Vitest fails with "failed to find the current suite" when the working directory has a lower-case drive letter (`c:\`). Run overlay commands from `C:\`.
  - This session's shell sets `ELECTRON_RUN_AS_NODE=1` (VS Code's extension host does), which stops Electron from starting. Clear it before launching the app or Playwright.
- **New dev dependency to know about:** `Microsoft.Extensions.TimeProvider.Testing` 11.0.0 (the only current version; NuGet reports it compatible with net10).
> **Audience:** you, and the build session that implements it. It relies on the repo docs, not on chat history.
> **Once confirmed** it replaces the Phase 1 section of [roadmap.md](roadmap.md), and the docs listed in M7 are updated to match.
> Related: [architecture.md](architecture.md) · [metrics.md](metrics.md) · [journal-format.md](journal-format.md) · [gaming-pc-setup.md](gaming-pc-setup.md).
> Spoiler-safe: no boss, scenario or player names.

## 0. What Phase 1 delivers
A tray app on the gaming PC that shows live tiles over the game:
- **Damage:** effective damage, overkill, kills, kills made before the monster acted, and conversion (damage that turned into kills within a round).
- **Support:** damage shielded, healing that landed, heals wasted on full-health targets, cleanses, tank share.
- **Pace:** hand, discard and lost cards; the most turns left; what a lost card costs right now; damage negated by losing cards; XP per round.
- **Modifier deck:** what's left in each deck, and the average attack and miss chance with no advantage, advantage and disadvantage.
- **Board:** round, phase, monsters left and their total HP, elements.

`F9` shows or hides the tiles; `Shift+F9` lets you move, resize, hide and re-add them. The layout is remembered per display resolution.

**One setup file** installs it all on the gaming PC: the app, BepInEx (only if it's missing) and the game plugin. Uninstalling removes what it added.

**Exit gate** (§6): live tiles in a real scenario with p95 lag under 1 s; a replay of the same journal gives identical numbers; the layout survives a restart; the overlay never takes focus from the game; the setup file alone sets up the gaming PC, and uninstalling cleans up after itself.

## 1. Decisions
| # | Decision | Why | Updates |
|---|---|---|---|
| **D1** | **Journal-first (recommended). Needs your OK.** Phase 1 reads the plugin's journal, not `Player.log`. The `Player.log` tailer and `[SIMPLE]` parser become a later fallback, built only if a game patch breaks the plugin. | Log-first was chosen while the plugin was unproven. It has now run six times, and its journal holds everything the log has plus hands, piles, decks, monster health and stable actor IDs. The engine already reads it. A log parser would be new work for a poorer source. | roadmap ("Why log-first", Phase 1); metrics.md (*Source* column) |
| **D2** | The **host runs as a child process of the overlay**, exchanging NDJSON over stdin/stdout. No ASP.NET Core, port or WebSocket. The plugin hands data to the host through the journal file. | Nothing listens on the network, so there's no token or firewall rule. The host exits when the overlay closes its stdin, so it can't be orphaned. A host restart loses nothing: it re-reads the file. Live and replay share one code path. | architecture §3.1 (transport), §3.3, §8 |
| **D3** | The **host builds tile-ready data**; the overlay only renders it and manages the layout. | The logic stays in tested C# next to the engine; the TypeScript side stays thin. | — |
| **D4** | The host sends the **whole tile state** (no diffs), at most 4 times a second, plus a status heartbeat each second. | Simple, idempotent and easy to test; the state is small. Worst-case added lag is about 0.4 s. | — |
| **D5** | **Tile placement:** `react-rnd` with an 8 px snap, if it runs on the pinned React version without console warnings (checked in M0). Otherwise a small drag/resize hook on Pointer Events. Not `react-grid-layout`. | Tiles are free-floating pixel rectangles per display; a grid-unit layout model fights that. `react-rnd` wraps `react-draggable`, which has had React 19 problems. | architecture §5, §10 |
| **D6** | **No SQLite in Phase 1.** When a scenario segment ends, the host saves its final tile state as JSON in the app's data folder (`sessions\`). | Nothing in Phase 1 queries history, and the journal is the raw record. SQLite comes with baselines (Phases 4–5). | architecture §3.3, §5 |
| **D7** | The Electron app lives in **`overlay/`**, with its tests inside it (`src/**/*.test.ts(x)`, `e2e/`). | JS tooling expects tests inside the package. | architecture §9 |
| **D8** | The **plugin adds `"t"`** (Unix time in ms) to `start`, `phase` and `event` lines. The format stays `v: 1`; readers ignore unknown fields. | Measures the lag for the exit gate. | journal-format.md |
| **D9** | **Only `F9` and `Shift+F9`** are registered. `F10` (ask) and `Shift+F10` (mute) wait for Phases 3–4. | Don't take keys from the game before anything uses them. | roadmap Phase 1 |
| **D10** | **One Windows installer. Decided by you, 2026-11-19.** `GhCoach-Setup-<version>.exe` installs the overlay app with its host, then sets up the game: BepInEx 5 only if it's missing, and the GhCoach plugin. The uninstaller removes what it added. Details in §3.4. | One file to run on the gaming PC; no app folders copied by hand or over shares. | architecture §2; gaming-pc-setup.md (the manual steps become the fallback); roadmap Phase 5 (the installer moves to Phase 1) |
| **D11** | **Only `GhCoach.Setup` changes the game folder.** It's tested C#, called by the installer, the uninstaller and the tray through the host's `mod` commands. The installer script stays a few lines. | Installer script is hard to test; C# with temp-folder tests isn't. One code path for install, update, repair and remove. | — |

## 2. Ground rules for the build session
- Read this plan and [journal-format.md](journal-format.md) before coding. Work through the milestones in order. M1 needs the user at the gaming PC; continue with M2 meanwhile. M3 and M4 can start once the protocol (M2 step 4) is fixed.
- Windows. Scripts in PowerShell (`scripts/*.ps1`).
- **TDD.** Write the failing test first.
  - .NET: xunit.v3 on Microsoft.Testing.Platform (`dotnet test --solution GhCoach.slnx`).
  - TypeScript: Vitest, plus Playwright for the Electron end-to-end tests.
  - Line coverage at least 80% on new code, and 90% on pure logic.
- After each milestone, run the reviewer agents (csharp-reviewer, typescript-reviewer, react-reviewer; security-reviewer for M3) and fix CRITICAL and HIGH findings.
- **Never commit, copy or publish game files:** DLLs, the YML export, decompiled code, raw journals or logs. Fixtures are synthetic or redacted. Committed files name no boss, scenario or player.
- **Every copy to a `\\REALITYWARP-GAM` share needs the user's OK at that moment.** Only the plugin's own folder goes into `plugins`.
- **The game folder changes only through `GhCoach.Setup`** (§3.4), which never overwrites or deletes a file it didn't install. The app reaches the gaming PC only as the setup file; the `plugins` share stays for quick plugin test builds.
- **Honest mode.**
  - The overlay shows only what the journal holds; never add reads of RNG state or deck order.
  - With `ShowAllPlayersCards=false` (co-op) the journal holds counts instead of cards. Every tile must then show a clear "hidden" state rather than fail.
- Ask before deleting or overwriting existing files, and before changing the journal format beyond D8.
- No git commits unless asked.
- The host's stdout carries protocol messages only; logs go to stderr.
- Pin exact package versions (`save-exact=true`); use npm (pnpm isn't installed).
- If one bug survives two fix attempts, stop. Write down the hypothesis and the evidence, and hand it to a planning session.

## 3. Architecture for Phase 1
```
Gaming PC
  GH.exe + GhCoach.Bridge ──appends──▶ BepInEx\GhCoach\journal-<launch>.ndjson
                                                     │ polled every 100 ms, read to the end
  GhCoach overlay (Electron)                          ▼
    main ──spawns──▶ GhCoach.Host.exe   follower → line splitter → JournalReader.ParseLine
     ▲  stdout: hello, status (1/s),                 → segmenter → OverlayStateBuilder → publisher
     │          state (≤ 4/s)
     │  stdin:  ping; closing it = quit
    preload (contextBridge; messages validated with zod in main)
    renderer (React): tiles, edit mode, ＋ palette, reset with undo
    tray · global hotkeys · settings.json · layout.json · sessions\ (in the data folder, userData)

Dev PC: the same app, with the host replaying captures/raw journals or synthetic fixtures. Optional live mode over
\\REALITYWARP-GAM\BepInEx\GhCoach (SMB caches directory listings, so a new journal can take about 10 s to appear).
```

Installing on the gaming PC and changing the game folder are covered in §3.4.

### 3.1 Host (`src/GhCoach.Host`, .NET 10 console app)
| Part | Kind | Does |
|---|---|---|
| `JournalFollower` | I/O | Picks the newest `journal-*.ndjson` (by the timestamp in its name) and opens it with `FileShare.ReadWrite \| FileShare.Delete`. Every 100 ms it reads to the end. It never trusts the file length or directory sizes, which SMB caches. When a newer journal appears it finishes the old one, then switches. A missing folder becomes a status error, retried every 2 s. |
| `LineSplitter` | pure | Bytes → complete lines. Splits on the byte `\n` before decoding (UTF-8 never uses 0x0A inside a character), drops `\r`, keeps the partial tail. |
| `JournalReader.ParseLine` | Engine, pure | A public single-line API; `Read` is rebuilt on it. Adds `JournalKind.Live` (the line's object is kept as `Data`) and an optional `Time` from `t`. `ScenarioStats` already skips kinds other than `Event`; add a test that pins this. |
| `LiveState` | Engine, pure | A typed `live` line (fields below). A missing field gets a default, never an exception. |
| `ScenarioSegmenter` | pure | Splits a journal into scenario segments (§4.3). |
| Metric calculators | Engine, pure | §4.1, in `src/GhCoach.Engine/Metrics/`, one small file per metric family. |
| `OverlayStateBuilder` | Host, pure | Segment events + latest `LiveState` + rules data (if loaded) → the `state` message (§3.2, §4.2). It recomputes from the whole segment every time (a few ms), so live and replay give the same result by construction. |
| `StatePublisher` | Host | Uses `TimeProvider`. New lines mark the state dirty; at most every 250 ms it builds and sends `state`; every second it sends `status`. |
| `ProtocolWriter`, `CommandReader` | Host | A single stdout writer, flushed per message, using System.Text.Json source generation and camelCase. stdin: `ping` → `pong`; end of input or `shutdown` → clean exit within 1 s. |
| `DirectoryExportSource` | Host | Moved from `tests/GhCoach.Engine.Tests/RulesData/` (its comment already plans the move). The engine tests reference the host for it. |
| `Program` | Host | Command line, below. |

`LiveState` fields:
- **Players:** class, health, maxHealth, level, conditions, longResting, `hand` or `handCount`, `round` or `roundCount`, `modifierDeck.available`/`discarded` or `modifierDeckCount`, discard, lost.
- **Monsters:** faction, class, health, maxHealth, level, conditions, summon, tile.
- Hero summons and elements.

`Program` command line:
- **Modes:** `live --journal-dir <dir>`, or `replay --journal <file> [--phase-delay-ms 300 | --instant]`. The game setup adds `mod status|install|remove` (§3.4).
- **Options for both:**
  - `--rules <ModdingExport folder>`: default `%USERPROFILE%\AppData\LocalLow\FlamingFowlStudios\Gloomhaven\ModdingExport`.
  - `--ruleset campaign|guildmaster`: default campaign + both DLCs, as in the real-export tests.
  - `--sessions-dir <folder>`: the overlay passes its data folder's `sessions\`; default `%LOCALAPPDATA%\GhCoach\sessions`.
- **Exit codes:** 0 ok, 1 runtime error, 2 usage.
- **Rules data** load in the background. Tiles that need them say "loading" or "rules export not found".

**Lag:** a publish's lag is its time minus the `t` of the oldest line it newly includes. The host reports the latest value in `status` and logs p50/p95 every minute. It's meaningful only when the host runs on the same PC as the game.

**Segment dumps (D6):** the host writes the final `{scenario, tiles}` of a segment to `<sessions-dir>\<journal name>-s<n>.json`. It does so when the segment finishes, when a new segment starts, and on exit (or at the end of the file in replay). Replay writes exactly what live wrote, which is how the exit gate compares them.

### 3.2 Protocol v1
Documented in `docs/overlay-protocol.md`; C# records in `src/GhCoach.Host/Protocol/`; zod schemas in `overlay/src/shared/protocol.ts`. One JSON object per line, each with `"v":1` and a `type`.

| Direction | `type` | Body |
|---|---|---|
| host → overlay | `hello` | `host` (version), `mode` (`live`/`replay`) |
| host → overlay | `status` | `journal` (`file`, `lines`, `badLines`, `lagMs` or null) or null; `rules` (`state`: `loading`/`loaded`/`missing`/`failed`, `issues`); optional `error` (`code`, `message`) |
| host → overlay | `state` | `seq`; `scenario` (`segment`, `round`, `phase`, `resumedAtRound` or null, `finished`); `tiles` (`board`, `damage`, `support`, `pace`, `deck`, per §4.2) |
| host → overlay | `pong` | `id` |
| overlay → host | `ping` | `id` |

**Golden fixtures** in `tests/fixtures/protocol/*.json` keep both sides in step:
- A C# test writes them (regenerate with `GHCOACH_UPDATE_GOLDEN=1`).
- A Vitest test parses them with the zod schemas, so either side drifting fails a test.

Bump `v` only for a breaking change.

### 3.3 Overlay (`overlay/`: Electron, Vite, React 19, TypeScript strict)
- **Skeleton:** electron-vite's `react-ts` template (`npm create @quick-start/electron`) and electron-builder (an `nsis` target for the setup file, `dir` for local runs). Check the current stable versions in M0 and pin them.
- **Window:** transparent and frameless, never focusable, no taskbar button, not resizable, no shadow, always on top at level `screen-saver`.
  - It covers the chosen display, is shown with `showInactive()`, and re-fits on `display-metrics-changed`.
  - **View mode:** `setIgnoreMouseEvents(true)`, so everything clicks through (nothing is clickable in view mode in Phase 1).
  - **Edit mode:** `setIgnoreMouseEvents(false)`, still non-focusable. It's mouse-only and ends with `Shift+F9`.
  - If tiles stop updating while the game has focus, set `backgroundThrottling: false`.
- **Main-process modules** (logic in pure, tested functions):
  - `settings.ts`: zod schema, atomic write (temp file + rename).
  - `hostSupervisor.ts`:
    - Spawns the host with `windowsHide` and validates every stdout line with zod, logging and dropping invalid ones.
    - Sends the host's stderr to `logs/host.log`, capped at 5 MB.
    - Restarts the host after 1, 2, 5, 10, then 30 s, and goes back to 1 s after 60 s of health.
    - On quit, closes stdin and kills the host after 2 s.
  - `overlayWindow.ts`; `hotkeys.ts` (keys from settings; a failed registration shows in the tray tooltip and the log); `trayMenu.ts`; `hostRelay.ts` (what the plan first called `ipc.ts`); `hostLaunch.ts`; `hostProcess.ts`; `preload/bridge.ts`.
  - Developer overrides (`GHCOACH_HOST_PATH`, `GHCOACH_HOST_ARGS`, `GHCOACH_USER_DATA`, `GHCOACH_E2E`) are read only when the app is not packaged.
- **Tray menu:** Show/hide (F9) · Edit layout (Shift+F9) · Reset layout · Display ▸ · Opacity ▸ · Journal folder… · Rules export folder… · Game plugin ▸ (the game folder and the BepInEx and plugin versions, Install or update plugin, Remove plugin…, Choose game folder…) · a status line (journal, lag) · Open data folder · Quit. One instance only.
- **Preload API** (`window.ghcoach`): `onState`, `onStatus`, `onMode`, `onDisplay`, `onCommand`, `getDisplay`, `getLayout`, `saveLayout`.
  - A fixed channel list; no generic `send` or `invoke`.
  - With `GHCOACH_E2E=1` in an unpackaged app, the main process also has a test hook (`setMode`, `resetLayout`, `setDisplayKey`), so Playwright can enter edit mode and stand in for a second monitor without a global hotkey. The page itself has no extra calls.
- **Security:**
  - Context isolation, sandbox, no Node integration.
  - Production CSP: `default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'`.
  - Navigation and `window.open` blocked; fonts bundled (no CDN).
  - Electron fuses set at packaging: no RunAsNode, no Node CLI inspect.
- **Settings** (`settings.json` in the data folder): `{v:1, journalDir, rulesDir, gameDir, exportHintShown, ruleset, displayId, opacity, hotkeys: {toggle: "F9", edit: "Shift+F9", ask: "F10"}}` (`gameDir`: the game folder the user chose, a drive path; null means find it through Steam). With no journal folder set, the Board tile says "Choose the journal folder in the tray menu".
- **Layout** (`layout.json`): `{v:1, displays: {"2560x1440@1.25": {tiles: [{id, x, y, w, h}], hidden: [id]}}, previous?}`, keyed by display size and scale. Main writes it atomically, debounced by 500 ms. A corrupt file is backed up and replaced by defaults.
- **Look:** a dark war-table HUD.
  - **Surfaces and type:** semi-opaque slate panels (backdrop blur can't see through a transparent window), parchment text, brass headings, tabular numerals. At most two bundled font families; text contrast at least 4.5:1.
  - **Colour carries meaning:** effective = amber, overkill = muted and striped, shielded = steel blue, heal = green, danger = red.
  - No animation in view mode beyond numbers changing.

### 3.4 Installer and game setup (D10, D11)
**The setup file:** `GhCoach-Setup-<version>.exe`, built with electron-builder's NSIS target.
- Installs for the current user into `%LOCALAPPDATA%\Programs\GhCoach`: no admin rights, a Start-menu shortcut, an entry in *Apps & features*.
- Contains the overlay app, the self-contained host, and `game-mod\`:
  - BepInEx 5.4.23.6 win_x64 (the version already on your gaming PC), unmodified, with its licence. The download's SHA-256 is checked at build time.
  - The GhCoach plugin (`GhCoach.Bridge.dll`, `GhCoach.Contracts.dll`).
- Unsigned, so Windows SmartScreen warns once.

**Install:**
1. NSIS copies the app, then runs `GhCoach.Host.exe mod install`. That works when the game is found through Steam and isn't running; otherwise it changes nothing and says why (no `--auto` flag: discovery never guesses, so nothing would differ).
2. The app starts.
   - If the plugin is missing or older than the bundled one, a dialog shows the game folder and what will be added, with *Install*, *Choose another folder…* and *Later*.
   - If the game is running, it says so and waits for it to close.
   - If the game's YML export is missing, it asks for *Modding → Export YML* once (the Deck tile needs it).
3. The journal folder defaults to `<game folder>\BepInEx\GhCoach`.
4. Afterwards, Tray ▸ Game plugin shows the game folder and the BepInEx and plugin versions, with *Install or update* and *Remove*.

**Uninstall:** NSIS runs `GhCoach.Host.exe mod remove` before deleting the app, offering *Retry* while the game is running. Settings, layouts and session dumps in the data folder stay.

**`GhCoach.Setup`** (a C# library behind the host's `mod` commands):
- **Find the game:**
  1. Steam's folder from the registry (`HKCU\Software\Valve\Steam\SteamPath`);
  2. `steamapps\libraryfolders.vdf` → the library holding app 780290;
  3. its `appmanifest_780290.acf` → `steamapps\common\<installdir>`, accepted only if `GH.exe` is there.

  Read VDF/ACF with a maintained parser (for example ValveKeyValue, MIT). Registry access sits behind an interface for tests.
- **Status:** game folder; game running (a `GH` process); BepInEx version (`BepInEx\core\BepInEx.dll`); plugin version; YML export present; manifest.
- **Install:**
  - Refuses while the game runs, or when another loader is there (a `winhttp.dll` or `doorstop_config.ini` that isn't BepInEx 5's, or BepInEx 6). It never overwrites a file it didn't install.
  - BepInEx missing → copy the bundled files. BepInEx 5.4 present → leave it as it is, config and other plugins included.
  - Plugin → `BepInEx\plugins\GhCoach\`, replacing only our own files.
    - Files there with our names count as ours even without a manifest (the builds copied over the share).
    - A newer installed plugin, such as a test build, stays unless `--force`.
  - Writes `BepInEx\GhCoach\install.json`: the files added, whether GhCoach added BepInEx, and the versions.
- **Remove:**
  - Refuses while the game runs, then deletes the plugin folder.
  - Removes BepInEx only if the manifest says GhCoach added it and `BepInEx\plugins` holds nothing else.
  - Deletes only manifest entries that resolve inside the game folder and match the bundled file list.
  - Never deletes journals. They stay in `BepInEx\GhCoach`, and that folder stays with them.
  - Also deletes the plugin's own settings file, `BepInEx\config\dev.ghcoach.bridge.cfg` (added 2026-11-20 at your request; exactly that name, other mods' configs are never touched, and it doesn't count as "another mod" when deciding whether to remove BepInEx).
- **Exit codes:** 0 done, 1 other error, 3 game not found, 4 game running, 5 conflict (another loader or unknown files), 6 access denied (the message suggests running Setup as administrator).

**Build:** `scripts/build-installer.ps1`:
1. Takes one version from `overlay/package.json` and passes it to the .NET builds (`-p:Version`), so app, host and plugin match. The plugin reports its assembly version instead of a hard-coded string.
2. Builds the plugin (Release) and publishes the host self-contained (`dotnet publish src/GhCoach.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`).
3. Downloads the pinned BepInEx zip into a git-ignored cache and checks its SHA-256.
4. Stages `overlay/resources/game-mod/` (git-ignored) and runs electron-builder.

A test fails the build if `game-mod\` holds any file outside an allowlist, so no game file can ship.

**Licences:** BepInEx and its libraries ship unmodified. BepInEx, HarmonyX, Harmony, MonoMod and Mono.Cecil are MIT; Unity Doorstop (`winhttp.dll`) is LGPL-2.1, so the notices link its source. The host adds the .NET runtime, ValveKeyValue and YamlDotNet (all MIT). The licence texts and `THIRD-PARTY-NOTICES.txt` live in `third-party/` and ship in `resources\game-mod\licenses`.

## 4. Metrics and tiles v1
All from the journal. The fields used were checked on the five saved journals (Appendix).

### 4.1 Metric definitions (Engine, pure)
| Metric | Definition | Notes |
|---|---|---|
| Effective damage, overkill | as `ScenarioStats` computes them today | — |
| Kills | the first lethal hit (`Health ≤ 0`) per victim `ActorGuid` with `ActorType = Enemy`, credited to `ActedOnByClassID` / `ActedOnType` | 8 in the saved runs |
| Kills before act | kills where the victim's `PlayedThisRound` is false: count and share of kills | 4 of the 8 |
| Conversion | effective damage on victims that died in the same or the next round ÷ all effective damage dealt. Damage from round r counts once round r+1 is over or the victim is dead; when the segment is finished, everything counts. | Rewards focus fire, whoever lands the kill. Shows "—" until some damage counts. |
| Damage shielded | `Shielded + ItemShielded`, per victim | Split `ActorStats.DamagePrevented` into `DamageShielded` and `DamageNegated`, keeping `DamagePrevented` as their sum |
| Damage negated by cards | `Avoided` | A stamina cost, so it's shown on Pace |
| Healing landed | Σ `HealAmount` by healer | `HealAmount` is the heal actually applied, already capped at max HP. The nominal heal isn't logged (`AbilityStrength` is 0), so true overheal waits for Phase 2. |
| Wasted heals | heals with `HealAmount = 0` on a target at `MaxHealth`, removing no poison or wound | count |
| Cleanses | heals with `PoisonRemoved` or `WoundRemoved` | count |
| Tank share | each party member's share (players and hero summons) of enemy hits on the party (`ActedOnType = Enemy`, `CauseOfDamage` not `Self`), by count and by damage | — |
| XP | Σ `XPEarned` of `SEventActorEarnedAbilityXP` per character, total and per round | — |
| Turns left | `G(n) = ⌊n/2⌋·⌈n/2⌉`. With `h` cards in hand and `d` in discard (this round's played cards count as discard): `T = ⌊h/2⌋ + G(h+d−1)` if `h+d ≥ 2`, else 0. While long-resting, `T = G(h+d−1)`. | The maximum: it assumes no more lost cards. Tests: T(8,0)=16, T(9,0)=20, T(10,0)=25, T(5,3)=14, T(3,0)=2, T(2,0)=1, T(1,2)=1, T(0,3)=1, T(0,2)=0, T(1,0)=0 |
| Cost of a lost card | Playing a card to the lost pile this round costs up to `⌊(h+d−1)/2⌋` turns (same `h`, `d`). | Tests: (10,0)→4, (8,2)→4, (6,3)→4, (4,0)→1, (3,0)→1, (2,0)→0. Losing a card unplayed, to negate damage, costs one more when `h` is even; that's Phase 2's negation-cost metric. |
| Deck odds | See below. | Labelled "as of <phase>": draws happen between `live` lines (25 of 41 player draws did), so mid-turn the deck can be a few cards stale. |

**Deck odds, step by step:**
1. **Inputs:** `live` `modifierDeck.available` → `RulesDatabase.Modifiers[name]` → groups of `ModifierCardKind` → `ModifierDeckOdds.Attack`, for base attacks 1–6, with no advantage, advantage and disadvantage.
2. **Outputs:** the average attack and P(0). Also cards left, ×2 and ×0 left, bless and curse in the deck, and "shuffle pending" (a `Shuffle` card in `discarded`).
3. **Edge cases:**
   - An unknown card name is left out and counted.
   - An empty deck gives the odds after the reshuffle (`discarded` minus bless and curse), labelled so.

### 4.2 Tiles
Rows are characters in order of first appearance in the segment, because the `live` player order changes. Names come from the rules data (`DisplayName`), falling back to the class ID. Hero summons get their own rows, marked as summons.

| Tile | Shows | Special states |
|---|---|---|
| **Board** | round · phase · "resumed at round N" · monsters left and their total HP per faction · strong and waning elements | no journal folder; waiting for a journal; journal quiet for 60 s; host restarting; rules missing |
| **Damage** | per row: effective damage, overkill %, kills, kills before act %, conversion %; a party sparkline of effective damage per round | no damage yet |
| **Support** | per row: damage shielded, healing landed, wasted heals, cleanses, tank share % | — |
| **Pace** | per character: hand · discard · lost, turns left (the party's lowest highlighted), cost of a lost card, damage negated by cards, XP and XP per round | co-op counts work the same way |
| **Deck** | per character: cards left, ×2/×0 left, bless/curse, shuffle pending; at base 3, the average with none/advantage/disadvantage and P(0). Expanded: a base 1–6 table. | hidden (co-op honest mode); rules missing; unknown cards |

Default layout: a column at the right edge of the display with 16 px margins, in the order Board, Pace, Damage, Support, Deck, each 320–380 px wide. Tune the sizes on real data.

### 4.3 Scenario segments
A journal covers one game launch. It can hold several scenarios, and usually starts mid-scenario (4 of the 5 saved journals did).
1. **Triggers** for a new segment:
   - the start of a journal file;
   - any line (phase, event, snapshot or live) whose round is lower than the previous line's;
   - a `StartScenarioEffects` phase line;
   - after a segment has finished, its next `SelectAbilityCardsOrLongRest` line.
2. **One restart, one segment.** A trigger opens no new segment while the current one hasn't reached `SelectAbilityCardsOrLongRest`.
   - Seen once: four `SEventActorFinishedScenario` events, then the next event's round dropped from 6 to 1, then `StartScenarioEffects` three phase lines later.
3. **Resumed segments.** `resumedAtRound` is the round of the segment's first line when it's above 1. Totals then start at that round; joining journals together is out of scope.
4. **Finished segments.** `finished` is set by `SEventActorFinishedScenario`.
5. **What's shown.** Tiles show the latest segment.
6. **Known gap:** loading a different save at a higher round, without the scenario ending, isn't detected (not seen yet).

## 5. Milestones
Sizes are relative (S < M < L). Each milestone ends with a review and `scripts/verify.ps1` passing.

### M0 — Tooling and skeletons (S)
1. `src/GhCoach.Host` (console app referencing the Engine) and `tests/GhCoach.Host.Tests` (xunit.v3 with `Microsoft.Extensions.TimeProvider.Testing`), both added to `GhCoach.slnx`. First test: the host prints `hello` and exits when stdin closes.
2. `overlay/` from the electron-vite `react-ts` template:
   - TypeScript strict, ESLint and Prettier;
   - Vitest with Testing Library (jsdom) and v8 coverage;
   - Playwright, electron-builder, and `.npmrc` with `save-exact=true`.

   Check D5 (`react-rnd` on the pinned React) and note the result in this plan.
3. `scripts/verify.ps1`: `dotnet build`; `dotnet test --solution GhCoach.slnx` with coverage; in `overlay/`, lint, typecheck and `vitest run --coverage`. It stops at the first failure.
4. `.gitignore`: add `playwright-report/`, `test-results/` and `overlay/resources/host/` (the published host).

**Accept:** `scripts/verify.ps1` passes; `npm run dev` in `overlay/` opens the template app.

### M1 — Overlay spike on the gaming PC (M, highest risk first)
Build the real window from §3.3 with:
- the tray, `F9`/`Shift+F9` and a single instance;
- one sample tile whose counter ticks 4 times a second and can be dragged in edit mode.

Package it as a setup file (`GhCoach-Setup-<version>.exe`: the app only; the game setup comes in M6). The user copies it to the gaming PC and runs it.

**User checks on the gaming PC**, with the game borderless and in a scenario:
1. The tile shows over the game. Also note what happens in exclusive fullscreen.
2. Clicks pass through the tile to the game.
3. `F9` hides and shows the tile while the game has focus. The game keeps keyboard focus, and nothing flickers or minimizes.
4. `Shift+F9`: the tile can be dragged and the game doesn't minimize. `Shift+F9` again returns to click-through.
5. Neither key is bound in the game (or note which is).
6. FPS with the overlay hidden vs shown (Steam's FPS counter).
7. No taskbar button and not in Alt+Tab; the tray icon's Quit works.
8. With several monitors: it's on the game's monitor.

**Accept:** checks 1–4 and 7 pass; the rest are recorded in architecture §3.4. If any of 1–4 fails, stop and re-plan. The options then are windowed mode, a second monitor, or tiles drawn in-game by the plugin.

### M2 — Host core (L)
1. **Engine:** `JournalReader.ParseLine`, `JournalKind.Live` and `Time`; `LiveState`; the §4.1 metrics; the `DamagePrevented` split.
2. **Host:** the parts in §3.1, with `DirectoryExportSource` moved.
3. **Segments:** the rules in §4.3.
4. **State and protocol:** `OverlayStateBuilder` and the protocol (§3.2), `docs/overlay-protocol.md`, golden fixtures.
5. **Plugin (D8):** `t` on `start`, `phase` and `event` lines, with Contracts tests. Update journal-format.md with `t` and the corrections in the Appendix. Deploy to the gaming PC with the user's OK.

**Tests:**
- **Unit tests** for each pure part, covering:
  - the stamina tables above;
  - conversion settling, kills before act and wasted heals;
  - segments: a start at round 3, `StartScenarioEffects`, and the round drop after `SEventActorFinishedScenario`;
  - deck odds: an unknown card, an empty deck, shuffle pending, co-op counts.
- **Chunking property test:** a synthetic journal fed in seeded random byte chunks, splitting lines and multi-byte characters, ends in the same state as reading it whole.
- **Real-journal tests**, env-gated: `GHCOACH_JOURNAL_DIR` = `captures/raw`, plus `GHCOACH_EXPORT_DIR`.
  - Each journal replays with no new bad lines.
  - Journal 3 has two segments.
  - Damage totals equal the CLI's.
  - 4 of 8 kills come before the monster acts.
  - Every card name in the `live` decks is found in the export.

**Accept:** `GhCoach.Host replay --journal captures/raw/2026-11-19-journal-4.ndjson --instant` prints only valid protocol lines, and the coverage targets are met.

### M3 — Overlay shell, host supervision, IPC (M)
The main-process modules, preload API, security and settings from §3.3. The renderer shows a plain debug list of the `state` tiles. `npm run dev` starts the host in replay mode on a synthetic fixture; `GHCOACH_HOST_ARGS` points it at a real journal or at the share.

**Tests:** Vitest for settings, the restart policy, message validation against the golden fixtures, and the IPC handlers with fakes. Playwright: the app starts with a replaying host and shows its round and phase.

**Accept:**
- Killing `GhCoach.Host` shows "host restarting", and the host is back within 2 s.
- An invalid host line is logged and ignored.
- After Quit, no `GhCoach.Host` process is left.

### M4 — Tile system (M)
1. **A pure `layout.ts`:**
   - a default layout per display key;
   - move and resize (minimum sizes, 8 px snap, kept on screen);
   - hide, and show again at the last or default rectangle;
   - reset with one-step undo;
   - validation and migration of the saved file.
2. **A tile registry:** id, title, component, default rectangle, minimum size, phase.
3. **`TileFrame`:** in view mode, no handles and no pointer events. In edit mode, a drag header, ✕ and a resize corner.
4. **Edit-mode chrome:** light dimming, the ＋ palette of hidden tiles, Reset with a 10 s Undo, and a "Shift+F9 to finish" hint.
5. **Persistence** through main (§3.3).

**Tests:** Vitest for every layout function; Testing Library for `TileFrame` and the palette. Playwright:
- drag → restart → the tile is in the same place;
- hide → palette → add back;
- reset → undo;
- a second display key keeps its own layout (test-only display override).

**Accept:** all pass. Dragging is smooth: a CSS transform during the drag, and the position saved on release.

### M5 — Tiles v1 (M)
Build the five tiles in §4.2 with all their special states, and an inline SVG sparkline (no chart library). Use the frontend-design skill for the visual pass.

**Stretch, in this order:**
1. **Luck index:** actual minus expected modifier effect per attack. **Built (2026-11-20) as the simple version you chose**, not the per-draw tracking below.
   - Built: each `SEventAttackModifier` keeps the latest `live` line before it (`ScenarioSegment.ModifierDraws`); `LuckIndex` computes the exact expected attack from that deck (`ModifierDeckOdds`, with the event's advantage status) and sums final minus expected per character. The Damage tile shows it as a signed column with the attack count; the protocol has `luck` and `luckAttacks` on each damage row.
   - Approximate within a round: cards drawn earlier in the round are still in the snapshot's deck. Exact for one attack per round.
   - Not built: tracking the deck between `live` lines from the `SEventAttackModifier` card strings (the value, plus the `Rolling`, `Bless` and `Curse` sprites). With advantage or disadvantage one drawn card isn't logged, so that tracking would stay approximate too.
2. **Card value table:** per card ID, the rounds played (from `live` `round`), effective damage, healing and kills, with names from the rules export.
3. **Facts feed:** kills before act and big overkills.
4. **Steam library auto-detect** for the journal folder.

**Tests:** Testing Library for each tile with fixture states, including every special state; host tests for each tile's data.

**Accept:** replaying a saved journal shows the CLI's damage numbers, and the user approves screenshots of view and edit mode on the dev PC.

### M6 — Installer with game setup (M)
1. `src/GhCoach.Setup` (class library) and `tests/GhCoach.Setup.Tests`, both in `GhCoach.slnx`.
2. The host's `mod status|install|remove` commands (`--game-dir`, `--bundle`, `--force`, `--json`; no `--auto`).
3. `overlay/build/installer.nsh`: `customInstall` runs `mod install`; `customUnInstall` runs `mod remove`, with *Retry* while the game runs.
4. App: the first-start dialog and Tray ▸ Game plugin (§3.4), both calling the host's `mod` commands.
5. `scripts/build-installer.ps1`, the allowlist test and the licence files; `.gitignore` entries for the BepInEx cache and `overlay/resources/game-mod/`.

**Tests:** Setup tests on temporary folders, with a fake Steam layout, game folder and registry:
- a fresh install;
- BepInEx already there: its config and another plugin stay untouched;
- another loader → conflict;
- game running → refused;
- a newer test build of the plugin → kept;
- remove, both with BepInEx added by Setup and with BepInEx there before;
- journals kept;
- a manifest entry pointing outside the game folder → ignored.

**Accept:** against a fake game folder, install → status → remove leaves the folder exactly as it was (a test compares the file trees). The real setup file is checked in M7.

### M7 — Live on the gaming PC: the exit gate (S)
1. **Install:** build the setup file with `scripts/build-installer.ps1`. The user copies it to the gaming PC and runs it. Setup should find the game, keep the existing BepInEx and update the plugin.
2. **Play:** play a scenario of at least 2 rounds, then run the §6 checks.
3. **Update the docs:**
   - **roadmap:** Phase 1, the "Why log-first" note, and Phase 5 (the installer moved to Phase 1);
   - **architecture:** §2, §3.1, §3.3, §3.4, §5, §8, §9 and §10;
   - **gaming-pc-setup.md:** Setup replaces §1–2; the manual steps stay as the fallback;
   - **metrics.md:** the *Source* column;
   - **README:** installing and running the overlay.

## 6. Exit gate
1. **Live.** Tiles update during a real scenario on the gaming PC. p95 lag, from the plugin's `t` to the host's publish, is under 1 s (from the host log).
2. **Replay equals live.** Close the game first, then quit the overlay, so the host has read the whole journal. Then, on the gaming PC, run `GhCoach.Host.exe replay --journal <that journal> --instant --sessions-dir replay-check` (the host is in `%LOCALAPPDATA%\Programs\GhCoach\resources\host\`). `fc` each file in `replay-check\` against the same file in the data folder's `sessions\`: no differences.
3. **Layout.** It survives a restart; reset and undo work; hide and add back work.
4. **Focus and speed.**
   - `F9` and `Shift+F9` work while the game has focus.
   - The game never loses focus in view mode.
   - FPS stays within about 5% with the tiles shown.
5. **Co-op** with `ShowAllPlayersCards=false`: tiles show their hidden states and nothing breaks. Run it when a friend is available; it doesn't block the Phase 2 engine work.
6. **Installer.** The setup file alone sets up the gaming PC: the app runs, the plugin is installed or updated, BepInEx stays as you installed it, and journals appear. Uninstalling removes the app and the plugin, leaves BepInEx (it was there before) and keeps the journals. The fresh path, with no BepInEx, is optional (§9).

## 7. Risks
| Risk | Impact | Mitigation |
|---|---|---|
| The overlay doesn't show over the game, or takes focus | No overlay | M1 first; borderless. Fallbacks: windowed, a second monitor, in-game tiles |
| Hotkeys clash with the game | Keys don't work | Configurable in settings; M1 check 5 |
| The transparent window costs FPS | A slower game | At most 4 updates a second, no blur, no view-mode animation; M1 check 6 |
| `react-rnd` breaks on React 19 | Tiles can't be moved | D5's fallback hook |
| A game patch changes event shapes | Wrong or empty tiles | Tolerant parsing, bad lines counted in `status`, real-journal tests |
| The deck goes stale between `live` lines | Odds a few cards off mid-turn | "as of <phase>" label; the stretch tracker |
| SMB caching in the dev live-over-share mode | Late updates; new journals show up late | Read-to-the-end polling; dev only, since real use is local |
| Rules export missing, or from another game version | The Deck tile can't map cards | A clear message; unknown cards counted |
| Long sessions make big journals | Slower host restarts | Measure in M2; the saved runs are 1–2 MB each |
| Unsigned app | SmartScreen warning | "Run anyway" once; code signing in Phase 5 |
| Antivirus flags BepInEx's `winhttp.dll` (a proxy DLL) | The plugin doesn't load, or Setup is quarantined | It's BepInEx's standard file: restore it and allow it; signing in Phase 5 |
| Another mod loader in the game folder | Conflict | Setup refuses and explains; it never overwrites unknown files |
| The game is running during install or uninstall | Locked files | Setup refuses; the app waits for the game to close; the uninstaller offers *Retry* |
| No write access to the game folder | Plugin not installed | Exit code 6, with "run Setup as administrator" |
| A game file slips into the setup file | Licence breach | The allowlist test on the staged bundle |

## 8. Moved out of Phase 1
- **Later fallback:** the `Player.log` tailer and `[SIMPLE]` parser, built only if the plugin breaks after a game patch.
- **Phase 2:** threat removed, objective damage, damage prevented by conditions, synergy, true overheal, loss-card ROI, rest quality, negation cost, and the exact stamina recursion.
- **Phases 3–4:** Ask (`F10`), mute (`Shift+F10`) and graded toasts.
- **Phases 4–5:** SQLite, baselines and "underperforming" alerts.
- **Phase 5:** finding the game window automatically, starting with Windows, auto-show when the game runs, auto-update, and code signing.
- **Unscheduled:**
  - joining one scenario across game launches (a resumed save writes a new journal);
  - the monsters' modifier deck, which isn't in the `live` data.

## 9. Your actions
1. **Confirm D1** (journal-first).
2. **Get the setup file to the gaming PC**, one file per version, from `overlay/dist/`.
   - Done: `\\Realitywarp-gam\lan st` is the inbox share, and I copy each rebuilt file there right after building it (your standing OK, 2026-11-20).
   - Close the game and quit the overlay before running a new version.
3. **Set the game to borderless fullscreen** (or windowed) before M1.
4. **Optional:** the npm on this PC is 9.6.7, while Node 24 ships npm 11. Everything here works with either; `npm install -g npm@11` aligns them.
5. **M1 and M7:** run the checklists on the gaming PC.
6. **First run on the gaming PC:** Windows SmartScreen warns about an unsigned app. Choose *More info → Run anyway*.
7. **Optional, M7: test a fresh install.** First copy any journals worth keeping from `BepInEx\GhCoach\` to `captures/raw/`, because the rollback deletes the whole `BepInEx` folder. Then remove BepInEx with the rollback steps in [gaming-pc-setup.md §1](gaming-pc-setup.md) and run the setup file: it should install BepInEx and the plugin.

## Appendix: journal facts checked 2026-11-19
Five saved journals: 12,046 events, 699 phase lines, 188 `live` lines. Only field names and counts were read.
- **Kills before act.** `SEventActorDamaged` carries the victim's `PlayedThisRound`. Lethal hits on enemies: 8, of which 4 came before the monster acted.
- **Stable actor IDs.** Events carry `ActorGuid` and `ActedOnByGUID`, monsters included. All 60 hits on enemies have one: 14 distinct victims, 10 of them hit more than once. Monsters of the same class get different IDs, and no ID took two lethal hits. `live` still has no IDs.
- **Heals.** In `SEventActorHealed`, the target's `Health` rises by exactly `HealAmount` (28 of 29 heals; the other had a stale earlier value), capped at `MaxHealth`.
  - A heal on a full-health target logs 0.
  - `AbilityStrength` is always 0.
  - `PoisonRemoved` and `WoundRemoved` are present.
- **Modifier draws.**
  - `SEventAttackModifier` has `ActorType` (Player 41, HeroSummon 9, Enemy 22). journal-format.md §5 says it doesn't; fix it.
  - Card strings carry the sprites `Rolling`, `Shuffle`, `Bless` and `Curse`, plus effect sprites.
  - 25 of the 41 player draws came after an earlier draw by the same character since the last `live` line.
- **Also available:** `SEventActorEarnedAbilityXP.XPEarned`, `SEventRound.MonsterCount`, and `SEventActorFinishedScenario` (one per character at a scenario's end).
- **Rounds.**
  - The journals start at rounds 1, 3, 6, 3 and 5.
  - On any line kind, round numbers drop only once: on the first event after four `SEventActorFinishedScenario` events (6 → 1), before the next phase line.
  - `StartScenarioEffects` appears once, three phase lines after that drop.
  - No line has a round below 1.
