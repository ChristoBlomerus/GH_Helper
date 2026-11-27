# GhCoach: Gloomhaven Digital coaching overlay

A background app for **Gloomhaven Digital (Steam)**. It overlays movable, hotkey-toggled tiles on the game that show:
- How your actions actually changed the scenario: threat removed, damage prevented, win probability added.
- Whether you are underperforming *for the class you play*.
- An answer to **"What should I do next?"** that weighs your hand, discard and lost piles, the enemies, your allies and the objectives.

**Status (2026-11-24):** Phase 1 is done, Phase 2's engine core is built (the monster AI, the threat forecast, the win chance and the stamina model), and Phase 3, the advisor, has card values, the legal plays of a turn, a turn search, card selection, and the *What next?* tile that `F10` asks (built, not yet played in a real scenario). A read-only BepInEx plugin writes a journal of what happens in the game; the overlay shows eight live tiles from it (Board, Pace, Damage, Support, Deck, Threat, Win chance, Cards) on the gaming PC, and the ninth, *What next?*, answers when you press `F10`; each has a full view, and one Windows installer sets everything up. See the [roadmap](docs/roadmap.md), the [Phase 2 plan](docs/phase-2-plan.md) and the [Phase 3 plan](docs/phase-3-plan.md).

## Installing and running the overlay
1. **Build the installer** on the dev PC: `powershell -File scripts\build-installer.ps1`. It writes `overlay\dist\GhCoach-Setup-<version>.exe` (the app, the host, BepInEx and the plugin; the version comes from `overlay/package.json`). It is unsigned, so Windows SmartScreen asks once: *More info → Run anyway*.
2. **Close the game and the overlay**, copy the file to the gaming PC and run it. It finds the game, keeps an existing BepInEx 5, installs or updates the plugin and moves old stray copies of it out of `BepInEx\plugins` (into `BepInEx\GhCoach\old-plugins\`).
3. **Play** in windowed or borderless fullscreen (exclusive fullscreen hides overlays). Journals appear in `<game>\BepInEx\GhCoach\`.
4. **Use it:** `F9` shows or hides the tiles (they ignore the mouse, so the game keeps its input); `Shift+F9` opens the toolbar and gives the overlay the mouse until you press it again. `F10` asks *What should I do next?*: the *What next?* tile shows the best plays for the character acting, each with its damage, kills, damage taken and stamina, and why. Its *Home* is the tiles: drag one by its title bar, resize it from its corner, ✕ removes it, ＋ in the bottom bar brings it back, and *Reset layout* can be undone. Below Home, each tile has a full view, a see-through page with more room (the Cards view lists every card in hand, both halves). The tray icon has the same, plus the display, opacity, the journal and rules folders and the game plugin.
5. **Uninstall** from Windows Apps. It removes the app, the plugin and its settings file, leaves BepInEx and your journals alone, and keeps the overlay's data folder (layout, settings, session files).

The manual way, with no installer, is in [Gaming PC setup](docs/gaming-pc-setup.md).

## Docs
| Doc | What's in it |
|---|---|
| [Research report](docs/research/2026-11-18-gloomhaven-overlay-research.md) | Combat log, APIs and alternatives; prior art; what to display; algorithms; where to use AI and which models (cited) |
| [Architecture](docs/architecture.md) | Topology (dev PC ↔ gaming PC), plugin / engine / sidecar / overlay, data contracts, tiles and hotkeys, security |
| [Metrics](docs/metrics.md) | Metric catalogue with formulas, role lens, baselines, explanations |
| [Player.log format](docs/player-log-format.md) | Observed `[SIMPLE]` combat-log grammar, honest-mode filters, privacy |
| [Journal format](docs/journal-format.md) | What the game plugin writes (events, phases, saved and live snapshots), honest-mode rules, quirks |
| [YML export format](docs/yml-export-format.md) | What *Modding → Export YML* produces: layout, schemas, field vocabulary, language CSVs, and why `.lvldat` maps must never go through BinaryFormatter |
| [Gaming PC setup](docs/gaming-pc-setup.md) | The installer does this now; these are the manual steps (BepInEx install, the plugin share, display mode, keeping logs) and the rollback |
| [Roadmap](docs/roadmap.md) | Phases with exit gates, your actions, risks |
| [Overlay protocol](docs/overlay-protocol.md) | What the host sends the overlay (hello, status, state with the eight tiles) and accepts, plus the session files |
| [Installer build](docs/phase-1-plan.md) | `powershell -File scripts\build-installer.ps1` builds `overlay\dist\GhCoach-Setup-<version>.exe` (app, host, BepInEx and the plugin; one version from `overlay/package.json`). Licence texts are in `third-party/`. `GhCoach.Host.exe mod status\|install\|remove` is the command behind it |
| [Phase 2 plan](docs/phase-2-plan.md) | The monster-AI port first: what the journals show, why the plugin must write the map before the port can be checked, and the milestones. `GhCoach.Host.exe agree --journal <file> --rules <ModdingExport folder> [--list n] [--boards]` replays a journal's monster turns through the port and prints how many agree with what the game's monsters did (95.5% on the first journal with a map, 100% on the second; 96.8% together). `GhCoach.Host.exe outlook --journal <file> --rules <ModdingExport folder>` prints the win chance at the start of each round of a journal, with its reasons (P2-M5) |
| [Phase 3 plan](docs/phase-3-plan.md) | The advisor ("What should I do next?"): what it answers, what the engine already has for it and what is missing, and the milestones P3-M1 to P3-M6 |
| [Phase 1 plan](docs/phase-1-plan.md) | Overlay, live tiles and installer: decisions, metric definitions, milestones with acceptance checks, and the results of each (done 2026-11-20) |

## Running the tests
From the repo root, with the .NET 10 SDK:

```powershell
# Unit tests. The real-export checks skip.
dotnet test

# Also check your real export (about 45 s over the share):
$env:GHCOACH_EXPORT_DIR = '\\REALITYWARP-GAM\Gloomhaven\ModdingExport'
dotnet test
Remove-Item Env:GHCOACH_EXPORT_DIR

# Coverage of our own code (generated code excluded):
dotnet test --coverage --coverage-settings tests/coverage.settings.xml --coverage-output-format cobertura
```

## Stack at a glance
| Part | Technology |
|---|---|
| In-game data tap (read-only) | BepInEx 5 + HarmonyX plugin, C# net472 |
| Engine and sidecar | .NET 10 |
| Overlay | Electron + React + TypeScript; tray app with `F9` / `Shift+F9` / `F10` hotkeys (show or hide, toolbar and layout, ask "What should I do next?") |
| AI | Claude explains and coaches on top of engine numbers. Sonnet 5.5 by default, Opus 5.5 for deep analysis and debriefs, Haiku 5.5 for rules Q&A. |
