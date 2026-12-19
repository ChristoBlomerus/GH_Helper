# Architecture: GhCoach (Gloomhaven Digital coaching overlay)

> Status: design, 2026-11-18. **Updated 2026-11-20 after Phase 1:** paragraphs starting "**Built in Phase 1:**" say what shipped and where it differs from the design; the rest is still the design for Phases 2 to 5. The detailed Phase 1 design and results are in [phase-1-plan.md](phase-1-plan.md).
> - ✅ = decided with you.
> - ⚙ = decided by design; can be revisited.
> - ❓ = resolved by a Phase 0 spike (see [roadmap.md](roadmap.md)).
>
> Background and sources: [research report](research/2026-11-18-gloomhaven-overlay-research.md).

## 1. Requirements
- ✅ **Data access:** a read-only BepInEx plugin inside the game is acceptable.
- ✅ **Play modes:** solo (you control the whole party) **and** online co-op (you control one merc).
- ✅ **UI:**
  - React + TypeScript.
  - A **background app** whose overlay **tiles** are toggled over the game with a keyboard key.
  - Tiles are shown by default and can be moved, resized and removed.
  - The layout is remembered; reset-to-default and re-adding removed tiles are easy.
- **Coaching:**
  - Live, role-aware stats that show whether you are underperforming.
  - Outcome attribution: how your damage and healing actually changed the scenario.
  - A **"What should I do next?"** button that considers hand, discard and lost piles, enemies, allies and objectives.

## 2. Deployment topology
```
Dev PC (this repo)                              Gaming PC REALITYWARP-GAM (RTX 4070)
c:\personal\GloomHavenOverlay                   F:\Games\SteamLibrary2\steamapps\common\Gloomhaven
  build · tests · journal replays                 GH.exe + BepInEx 5 + GhCoach.Bridge plugin
  read-only shares ───────────────────────────▶   \\REALITYWARP-GAM\Gloomhaven  (= LocalLow\FlamingFowlStudios\Gloomhaven)
                                                  \\REALITYWARP-GAM\GH_Data     (= <game>\GH_Data, incl. Managed DLLs)
  deploy builds ──(write access: ❓)──────────▶   GhCoach app = Electron overlay + .NET sidecar
```
- **Everything that touches the game runs on the gaming PC.** The overlay window must sit on the same machine and display as the game.
- **The dev PC does the rest:** compiling, unit tests, replaying recorded journals, and decompiling assemblies read from the share.
- **Deployment needs write access** to the game root (for BepInEx and the plugin) and to an app install folder. Either share the game root writable, or run a small deploy script on the gaming PC. ❓
- **Built in Phase 1:** neither. One installer, `GhCoach-Setup-<version>.exe`, is run on the gaming PC. It installs the app (Electron overlay plus the .NET host), BepInEx only if it's missing, and the plugin, and it uninstalls what it added. The dev PC drops the file in `\\Realitywarp-gam\lan st` after each build and reads the overlay's data (`\\REALITYWARP-GAM\ghcoach-overlay`: logs, layout, settings, session files) and the journals (`\\REALITYWARP-GAM\BepInEx\GhCoach`) over read-only shares ([gaming-pc-setup.md](gaming-pc-setup.md) for the manual fallback).

## 3. Components

### 3.1 GhCoach.Bridge: BepInEx plugin (C#, net472) ⚙
- **Runtime:** runs inside `GH.exe` (Unity 2021.3.5f1, Mono). Uses BepInEx 5.4.23.x and HarmonyX, the same stack existing Gloomhaven mods use.
- **Strictly read-only:**
  - Never issues game actions, never calls an RNG, never mutates state.
  - Patches are Harmony **postfixes**, or prefixes that always return `true`.
- **Hook targets** (exact signatures and threads: [game-internals.md §3](game-internals.md#3-hook-targets-exact-signatures)):
  - **Typed events (primary):** `SEventLog.AddEvent(SEvent)`. This is the game's own structured event log (damage, heals, modifier draws, discards, losses, phases), and it runs on the game's event-log thread, off the rules thread.
  - **Snapshots:** `PhaseManager.SetNextPhase(CPhase.PhaseType)` at card selection, turn start and end, and round end. It reads `ScenarioManager.CurrentScenarioState`.
  - **Turn and UI context:** `Choreographer.MessageHandler(CMessageData, bool)`.
  - **Fallback:** `SimpleLog.AddToSimpleLog`, the same text stream as `Player.log`.
- **Snapshotter:** serializes state (§4.2) at round start, card selection, turn start and end, and ability resolution. It uses the game's own bundled `Newtonsoft.Json.dll`.
- **Transport:**
  - WebSocket client to the sidecar at `ws://127.0.0.1:<port>`, via the game's bundled `websocket-sharp.dll` or `ClientWebSocket` ❓.
  - Runs on a background queue that drops the oldest messages if the sidecar is down, so it **never blocks the game thread**.
  - Reconnects with backoff.
- **Version guard:** check assembly versions and hashes at load. If an `AccessTools` lookup fails, disable only that feature and report it. Log mode is the fallback.
- **Co-op safety:**
  - No networking changes, and it doesn't set the game's `IsModded` flag.
  - Other players don't need the plugin.
  - In co-op honest mode, only **your** private state is exported.
- **Built in Phase 1:** `GhCoach.Bridge` hooks `SEventLog.AddEvent` (typed events) and `PhaseManager.SetNextPhase` (a phase line and a `live` snapshot of the running actors, read from `ScenarioManager.Scenario`, not the round-start copy). The transport is **a file, not a WebSocket**: the plugin appends NDJSON lines to `BepInEx\GhCoach\journal-<date>-<pid>.ndjson` and the host follows the file, so there is no port, no reconnect and nothing to block the game thread. Format: [journal-format.md](journal-format.md). A hook that can't be found logs a warning and disables only that feature; there is no assembly-hash check yet. In co-op with `ShowAllPlayersCards=false` the other players' hands and modifier decks are written as counts only (not yet tried with a friend). Cards on the board (persistent bonuses) are written as `active`/`activeLost`, credited to the card's owner.

### 3.2 GhCoach.Engine: analytics and advisor (.NET 10 class library) ⚙
.NET 10 is the current LTS, supported until November 2028; .NET 8 and 9 reached end of support on 10 November 2026.

| Module | Responsibility |
|---|---|
| `RulesData` | Imports the game's YML export (`ModdingExport`): classes, ability cards, monsters, monster decks, modifier decks, items, perks, summons, difficulty and text. Pure parsers behind an `IExportSource`, so the engine stays I/O-free. Layering, tolerant parsing and spot checks follow [yml-export-format.md](yml-export-format.md). Data problems become `ImportDiagnostics`, never exceptions. Never deserializes `.lvldat` with BinaryFormatter. A cross-check against Gloomhaven Secretariat JSON is planned. |
| `StateModel` | Immutable game state, built from plugin snapshots or reconstructed from log events. |
| `Math` | Exact attack-modifier and damage distributions, P(kill). |
| `MonsterAI` | C# port of the *gloom* solver: focus, movement, LOS, AoE. Golden-tested against its ~180 scenarios. |
| `Evaluators` | Threat map, stamina (G(n) plus an exact recursion), objective model, value function V(s) → P(win). |
| `Advisor` | Card effects and values (built); legal plays of a card half for a character or a commanded summon (built: `TurnState`, `Reach`, `Targeting`, `LegalPlays`, `Command`, golden-tested on recorded halves); turn mode (enumeration + expectimax); card-selection mode (determinized sampling, IS-MCTS later); party mode. |
| `Analytics` | Metrics in [metrics.md](metrics.md); WPA, regret/accuracy, key moments, role lens, baselines. |

The engine is pure and deterministic, with no I/O, so it can be unit-tested and replayed exactly.

### 3.3 GhCoach.Host: sidecar process (.NET 10, ASP.NET Core minimal host) ⚙
- **Ingest:**
  - Bridge WebSocket endpoint.
  - `Player.log` tailer, used for log-only mode and cross-checks.
  - Honest-mode filters from [player-log-format.md §6](player-log-format.md#6-honest-mode-mandatory-filters) are applied before anything is stored.
- **Journal:** every event and snapshot is appended to a per-scenario NDJSON file, used for replay and regression tests.
- **Store:** SQLite holding scenarios, events, metrics, baselines, graded decisions and layout backups.
- **Overlay API:**
  - WebSocket push for live state, metrics and toasts; HTTP for ask, history and settings.
  - Bound to `127.0.0.1` with a per-launch token.
- **Coach:** Claude client using tool calls over Engine functions (§7).
- **Window tracker:** finds the `GH.exe` window rectangle and monitor via Win32, so the overlay covers the right display.
- **Built in Phase 1:** `GhCoach.Host` is a console app, not an ASP.NET Core host, and the overlay starts and supervises it as a child process. Ingest is the journal follower only (no WebSocket endpoint, no `Player.log` tailer). The host builds the five tiles from the journal, segments it into scenarios, and talks to the overlay over **stdout/stdin in NDJSON** (protocol v1: `hello`, `status`, `state`; [overlay-protocol.md](overlay-protocol.md)), so there is no port or token. A status heartbeat goes out every second and the tile state at most 4 times a second. Each finished scenario is written to `sessions\<journal>-s<n>.json`; a replay writes the same files, which is how live and replay are compared. Every minute `logs/host.log` gets a lag line with a UTC time. No SQLite, Claude client or window tracker yet (Phases 4 and 5; the overlay covers the display chosen in the tray).

- **Built in Phase 4 (§4d, §4e):** the host also sends the overlay a **`catalogue`**: every ability card of the party's classes, drawn as rows of words, icons and numbers (`RulesData/CardFaces.cs` turns the export's `Layout:` block, the card's abilities and the language file into rows), so the What next? tile can draw each card of a play, with the half to play outlined. It is sent once when the rules have loaded and the party is known (and again when the party or the rules change), ahead of the `state`, kept by the overlay's main process, and *asked for* by the page when it starts listening, since a push that comes while the page is loading is lost and the host does not repeat it. Plays carry `cards`, `lead` and `rest`, and the party plan's seats say which characters are another player's (`ally`) and which of those have chosen their cards (`fixed`). The rules load every `DLC_*` folder of the export. **§4f, the review:** `JournalPipeline` keeps every line of the current scenario (the segment keeps only the latest live and map line); `ReviewService` judges each of your finished choices and two-half turns in the background (`Engine/Advisor/Review/ReviewMoments`, one thread at below-normal priority, standing aside while F10 is answered), `ReviewStore` holds the result per scenario, and `state.tiles.review` and the session files carry it; `GhCoach.Host review` prints it for a recorded journal. See [overlay-protocol.md](overlay-protocol.md) and [phase-4-plan.md](phase-4-plan.md).

- **Built in Phase 4 (§4g, §4h):** **persistent bonuses** are read once (`Advisor/Bonuses/PersistentBonuses`: a persistent card's `ActiveBonus` becomes a `BonusStep` in `LegalPlays`, so it is no longer played as the attack or move it is typed as) and priced over the rounds they stay up by `BonusWorth` in `GreedyTurn.Finish`; the worth goes into `later` and `NextRound`, and the play's text says it. **The win chance keeps what it rests on** (`WinOutlook.Race`: each character's rate, cards and health, and when the race ends), so `WinReasons` can say why it is what it is and `WinLevers` can work it out again with one input changed (`WinChance.Of` is pure, so a what-if is the same call on a changed copy). The Win tile shows both. See [phase-4-plan.md](phase-4-plan.md) §4g and [phase-4-review-plan.md](phase-4-review-plan.md) §4h.
- **Built in Phase 4 (§4i, §4j, §4k):** three more views of a scenario that are worked out again from the whole segment at every publish. `Journal/ConditionLedger` pairs each Poison or Wound with whoever put it on and what it did (Damage tile). `Advisor/Progress/ReachProgress` and `Journal/GoalStats` give the Goal tile its figures for the scenario's win objectives, and `State/GoalTileBuilder` groups them by objective; the tile is generic (a group brings its own columns). `Journal/Moments/MomentFinder` finds the moments the events show made a difference, and `Evaluators/MomentImpact` sizes them with the same what-ifs as `WinLevers` (`KillGain`, `ExhaustedLoss`); `State/MomentsTileBuilder` writes them as sentences. The Goal and Key moments tiles start hidden, like the Review. See [phase-4-review-plan.md](phase-4-review-plan.md) §4i, §4j and §4k.
- **Built in Phase 4 (§4l):** the host keeps the first thing that spans scenarios: **records per campaign**. `Journal/RecordStats` gives each character's eleven figures for a scenario, `State/RecordsBook` (pure) decides what an attempt is, which attempts count and how a figure compares with its bests, and `State/RecordsStore` keeps one JSON file per campaign in the folder the overlay passes as `--records-dir` (`<data folder>\records`, a live game only; without it records are off and nothing is written). `JournalPipeline` puts the scenario into the store whenever it writes the scenario's session file (at its finish, at its end and when the host ends), and every state carries the comparison as `tiles.records`; the stars, the Key moments line and the Records tile are drawn from that, so there is no separate message. A journal that names no campaign is filed under "No campaign". See [phase-4-review-plan.md](phase-4-review-plan.md) §4l.

### 3.4 GhCoach.Overlay: background app (Electron + React + TypeScript) ✅
- **Background behavior:**
  - A tray app that can start with Windows.
  - It launches and supervises the sidecar.
  - It can auto-show when `GH.exe` is running.
- **The overlay window:** transparent, frameless, always-on-top and non-activating, covering the game's monitor.
  - **The game must run windowed or borderless ("fullscreen window").** Exclusive fullscreen hides overlay windows.
- **Click-through by default:**
  - `setIgnoreMouseEvents(true, { forward: true })`.
  - Interactive tiles and buttons capture the mouse only while hovered. This is Electron's documented click-through pattern, and the reason for choosing Electron over lighter shells.
- **Doesn't steal focus from the game in view mode:** the window is shown with `showInactive()` and is non-focusable. Edit mode makes it focusable.
- **Built in Phase 1:** the window is transparent, frameless, always on top (level `screen-saver`), never focusable (also in edit mode, which only takes the mouse) and has no taskbar button. View mode calls `setIgnoreMouseEvents(true)`, so everything clicks through and tiles have no hover; edit mode turns the mouse on. Hotkeys: `F9` show/hide, `Shift+F9` the toolbar, with Home (the layout) and each tile's full view, and `F10` asks "What should I do next?" (configurable in `settings.json`). Tray: show/hide, toolbar and layout, reset layout, display, opacity, journal and rules folders, Game plugin (status, install or update, remove, choose the game folder), open the data folder, quit. A single-instance lock, a strict CSP and a sandboxed, context-isolated renderer with a fixed preload bridge. The auto-show when `GH.exe` runs and start-with-Windows are Phase 5.

## 4. Data contracts
- One contract serves both sources (`source: "plugin" | "log"`) and carries a version field (`v`).
- C# DTOs live in `GhCoach.Contracts` (netstandard2.0, shared by the plugin and the host).
- TypeScript types are generated from the same JSON Schema.

### 4.1 Event (example)
```json
{ "v": 1, "source": "plugin", "seq": 812, "scenario": "2026-06-16T15:14Z#1", "round": 3,
  "type": "attack.resolved",
  "attacker": { "id": "char:Plagueherald" },
  "target":   { "id": "mon:InoxGuard#3", "elite": false },
  "attack":   { "base": 2, "modifiers": ["+1", "poison", "rolling"], "mode": "normal" },
  "damage": 3, "hpBefore": 13, "hpAfter": 10, "overkill": 0 }
```
**v1 event types:**
- **Scenario flow:** `scenario.start|end`, `round.start|end`, `phase`, `turn.start|end`.
- **Cards and actions:**
  - `card.selected` (yours only), `card.used` (top|bottom), `move`.
  - `attack.resolved`, `damage`, `heal`, `condition.applied|removed`.
  - `element.infused|consumed`, `summon`, `spawn`, `death`, `xp`, `loot`.
- **Resources:** `rest` (short|long, lost card), `negate` (damage, cards lost), `exhausted`.
- **Monster decks:** `monsterCard.revealed`, and `deck.shuffled`, which never includes the order.

### 4.2 Snapshot (plugin only)
```json
{ "v": 1, "type": "snapshot", "phase": "SelectAbilityCardsOrLongRest", "round": 4,
  "rules": { "game": "GH", "difficulty": "Normal", "options": [] },
  "map": { "hexes": [[9,7],[8,7]], "walls": [], "obstacles": [], "traps": [], "difficult": [], "doors": [] },
  "actors": [ { "id": "mon:InoxGuard#3", "class": "InoxGuard", "elite": false, "hex": [9,7],
                "hp": 10, "maxHp": 13, "shield": 1, "conditions": ["poison"], "initiative": 70 } ],
  "characters": [
    { "id": "char:Sawbones", "local": true, "hp": 8, "maxHp": 10,
      "hand": ["CurativeMixture", "DoNoHarm"], "discard": [], "lost": [], "activeBonuses": [], "items": [],
      "amd": { "remaining": { "+0": 6, "+1": 4, "-1": 4 }, "bless": 0, "curse": 1, "shufflePending": false } },
    { "id": "char:Berserker", "local": false, "hp": 7, "maxHp": 12, "handCount": 6, "discardCount": 2, "lostCount": 1 } ],
  "monsterDecks": { "InoxGuard": { "remainingComposition": ["…"], "discard": ["…"], "current": null } },
  "elements": { "fire": "strong", "ice": "inert" },
  "objectives": [ { "type": "KillAllEnemies", "progress": { "killed": 4, "total": 9 } } ] }
```
**Honest mode is built into the schema:**
- In co-op, other players' characters (`"local": false`) carry **counts only**.
- Monster decks carry **composition, never order**.
- There are **no RNG fields**.

In solo full-information mode, every merc is `local: true`, because every hand is yours.

## 5. Overlay tiles and hotkeys ✅
> **Built in Phase 1:** the tile system and five tiles. Placement uses **`react-rnd`** on an 8 px grid (decision D5, not `react-grid-layout`); the layout is `layout.json` per display (`1920x1080@1` style key) in the app's data folder, with no SQLite backup. Each tile fills in as the host's state arrives. What shipped, against the table below:
>
> | Tile | Shows now |
> |---|---|
> | Board | Round and phase, the enemies by faction with health, the element board |
> | Damage | Per character and summon: effective damage, overkill, kills, kills before the monster acted, conversion; a sparkline per round |
> | Support | Damage shielded, healing landed, wasted heals, cleanses, tank share |
> | Pace (was Party Pace) | Hand, discard and lost cards, turns left, the cost of one more lost card, damage negated, XP per round, and cards on the board with the turns they give back or cost |
> | Deck (was Modifier Odds) | Per character: cards left, doubles, nulls, bless and curse, and the attack odds from the exact deck. The luck index (simple version) is a column of the Damage tile |
>
> Hotkeys built: `F9`, `Shift+F9` and `F10` (ask, P3-M6). `Shift+F10` (mute toasts) is still to come. In view mode a tile has no tooltips or hover (no mouse), so every label is visible text.

**Tile system**
- **Registry:** each tile declares `id`, title, component, default rectangle, minimum size, data subscriptions, and the phase it becomes available in.
- **Layout:**
  - Stored as `{tileId, x, y, w, h, visible, opacity}` per **display resolution** (e.g. `2560x1440`), plus a version number.
  - Persisted as JSON in the app's `userData` folder and backed up to SQLite.
- **Fit to content (Phase 4, §4b):**
  - Each tile rectangle may carry `fit` (`content`, the default, or `fixed`) and `placed` (`auto` or `user`); the file stays `v: 1` and a saved tile without them is migrated by comparing it with the old default size and position.
  - A `ResizeObserver` in `TileFrame` reports the content's natural height; a `content` tile takes it (rounded up to 8, with an allowance for the title, clamped to the screen less its margins), and `auto` tiles flow down the default columns at their measured heights, at most once a second and never while a tile is being dragged or resized.
  - A tile taller than the screen scrolls in view mode, with a fade at its bottom edge; the edit-mode **Fit** button puts a tile back to `content` and `auto`. Resizing a tile makes it `fixed`; moving it makes it `user`-placed.
  - `e2e/tileFit.spec.ts` serves the busiest state there is (four characters, four summons, three objectives) to a stand-in host and fails when any tile cuts its content off at 2560×1440 or 1920×1080. The default widths in `layout.ts` come from it.
- **Edit mode** (hotkey or tray):
  - The window becomes interactive and tiles show drag and resize handles.
  - Placement uses `react-grid-layout` on a fine grid (8 px) with compaction disabled, so tiles can sit anywhere.
  - Each tile shows a **✕** that hides it (`visible: false`); nothing is deleted.
- **Add tile:** a **＋ palette** lists hidden and available tiles; click or drag one to place it at its default rectangle.
- **Reset layout:** available in the palette and the tray menu. It restores the defaults for the current resolution and offers one-step undo.
- **Appearance:** global and per-tile opacity; compact and expanded variants.

**Default tiles**
| Tile | Shows | Available from |
|---|---|---|
| Party Pace | Per merc: HP, stamina turns left, rounds to objective, pace gap | Phase 1 (approximate) → Phase 2 (exact) |
| Impact | Effective damage, overkill, threat removed, damage prevented, heal efficiency; role-weighted, vs. your baseline | Phase 1 |
| Modifier Odds & Luck | Deck EV, P(miss)/P(crit), bless/curse, shuffle pending, luck index | Phase 1 (draw history) → Phase 2 (exact deck) |
| Threat | Predicted monster focus and expected incoming damage per merc this round | Phase 2 |
| Objective | Progress toward win/lose conditions | Phase 2 |
| Ask Coach | "What next?" button → top 3 plays with deltas and an explanation | Phase 3 |
| Action Feed | Graded toasts (Excellent … Blunder) with a one-line reason | Phase 4 (facts-only feed from Phase 1) |
| Win% & Key Moments | Win% sparkline, WPA by merc, biggest swings | Phase 4 |

**Global hotkeys** (Electron `globalShortcut`; configurable, so you can avoid clashes with game bindings)

| Action | Default |
|---|---|
| Show/hide overlay | `F9` |
| Toolbar: Home (move, resize, remove and add tiles) and each tile's full view | `Shift+F9` |
| Ask coach ("What next?") | `F10` |
| Mute toasts | `Shift+F10` |

## 6. Processing pipeline
```
Bridge / Player.log ─▶ Host ingest ─▶ honest-mode filter ─▶ normalize to contract ─▶ journal
                                                                    │
                       Engine.StateModel update ◀───────────────────┘
                                │
           incremental metrics ─┴─▶ overlay push (budget ≤ 250 ms)
           decision grading (regret) ─▶ async, after each decision
           Ask ─▶ Advisor (budget ≤ 3 s) ─▶ engine answer at once ─▶ LLM explanation streamed after
```

## 7. AI integration (Claude)
- **The engine is the source of truth.** The LLM never computes tactical numbers; it explains, answers follow-up questions, and coaches.
- **Model routing** (prices and IDs in the [research report §5](research/2026-11-18-gloomhaven-overlay-research.md#5-where-to-use-ai-and-which-models)):

| Job | Model |
|---|---|
| Explanation for Ask, and "why not X?" chat | `claude-sonnet-5-5` |
| "Think harder" and post-scenario debrief | `claude-opus-5-5` (debriefs via Batch) |
| Rules and card Q&A | `claude-haiku-5-5` |

- **Tools exposed to Claude:**
  - `list_top_plays(k)`, `evaluate_play(play)`, `compare_plays(a, b)`.
  - `predict_monster_turns()`, `deck_odds(actor)`, `stamina_projection(merc)`.
  - `scenario_summary()`, `history_stats(class, metric)`.
- **Prompt layout:**
  1. System instructions: role, honesty constraints, "only cite tool numbers".
  2. A **cached** static block: rules digest, class card texts, scenario objectives.
  3. An anonymized dynamic state summary.
  4. The question.
- **Guardrails:**
  - A numeric-claim verifier: every number in a reply must match a tool result.
  - No speculation about hidden information.
  - Timeouts.
  - An offline fallback to the templated explanation.
- **Cost controls:** prompt caching, the Batch API for debriefs, and a daily budget cap in settings.

## 8. Security and privacy
- **Network exposure:**
  - The sidecar binds to `127.0.0.1` only and rejects non-loopback connections.
  - The overlay and the plugin authenticate with a per-launch random token, read from `%LOCALAPPDATA%\GhCoach\endpoint.json`.
  - **Built in Phase 1:** there is no network at all. The plugin writes a file, the host reads it and talks to the overlay over stdin/stdout, and the renderer is sandboxed with a strict CSP and every permission refused. BepInEx is bundled in the installer (pinned by SHA-256), so Setup downloads nothing. Journals hold class IDs and numbers, not player names (the Phase 0 runs were checked for names and had none).
- **API key:** stored in Windows Credential Manager (DPAPI). Never in files, never in logs.
- **Raw `Player.log` never leaves the machine.** It contains player names, account IDs and a backend secret. The LLM sees structured state only, with players mapped to class names.
- **Honest mode is on by default.** Solo full-information mode uses every party hand (your own information), but still never RNG state or deck order.
- **Game DLLs are never redistributed or committed.** Builds reference them from a local path outside git.

## 9. Repository layout (created in Phase 0/1)
> **Built in Phase 1:** `src/` also has `GhCoach.Cli` (journal and rules tools) and `GhCoach.Setup` (installs, updates and removes the plugin and BepInEx; used by the installer, the tray and the CLI), with `tests/GhCoach.Setup.Tests`; `scripts/` has `verify.ps1` and `build-installer.ps1`; `tools/rules-oracle/` is the dev-time reference ([game-internals.md §7](game-internals.md#7-rules-oracle-feasibility)); `decompiled/` and `captures/raw/` are git-ignored. The host has no SQLite or Claude client yet, and `tests/overlay` is `overlay/` itself (Vitest next to the source, Playwright in `overlay/e2e`).
```
GloomHavenOverlay/
  README.md
  captures/                  raw/ is git-ignored: raw Player.log copies (sensitive); see captures/README.md
  docs/                      research, architecture, metrics, roadmap, player-log-format, journal-format, overlay-protocol, yml-export-format,
                             gaming-pc-setup, game-internals (Phase 0)
  src/
    GhCoach.Contracts/       netstandard2.0: event/snapshot DTOs + JSON Schema
    GhCoach.Bridge/          net472: BepInEx plugin (refs: BepInEx, HarmonyX, game DLLs via local path)
    GhCoach.Engine/          net10.0: rules data, state, math, monster AI, evaluators, advisor, analytics
    GhCoach.Host/            net10.0: sidecar (ingest, journal, SQLite, API, Claude client)
  overlay/                   Electron + React + TS (Vite): tray, hotkeys, tiles, layout persistence
  tests/
    GhCoach.Engine.Tests/    xUnit: monster-AI golden scenarios, exact-vs-Monte-Carlo AMD, stamina, metrics
    GhCoach.Host.Tests/      xUnit: log parser on redacted fixtures, journal replay determinism
    overlay/                 Vitest + Playwright (Electron): layout persist / reset / remove / add-back
  tools/                     deploy script (gaming PC), journal/log redactor
```

## 10. Open decisions (Phase 0)
| Decision | Options | How it gets decided |
|---|---|---|
| Plugin WebSocket client | ✅ Not needed: the plugin writes a journal file and the host follows it (Phase 1) | Done |
| Deploy path | ✅ Decided 2026-11-18: share only `BepInEx\plugins` writable to the dev PC ([gaming-pc-setup.md](gaming-pc-setup.md)) | Done |
| Validation oracle | ✅ Yes, as a dev-time reference only: it needs the player's own game files, so it can't ship ([roadmap.md](roadmap.md), Phase 0) | Done |
| Tile placement library | ✅ `react-rnd` on an 8 px grid (D5), working on the gaming PC | Done |
