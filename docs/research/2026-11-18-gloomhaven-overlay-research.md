# Gloomhaven Digital Coaching Overlay: Research Report
*Generated: 2026-11-18 · Sources: 26 web sources + read-only inspection of your install · Confidence: **high** on data access (verified locally), **medium** on simulator/advisor quality (proven in Phases 0–3)*

> Legend: `[n]` = numbered source (bottom). ⓘ = my inference or estimate, not stated by a source.
> Detailed designs: [architecture](../architecture.md) · [metrics](../metrics.md) · [Player.log format](../player-log-format.md) · [roadmap](../roadmap.md).

## Executive summary
- **The combat log exists, but not as an exportable file anymore.**
  - The in-game **Battle Log** (added Sep 2019) is on-screen only [2].
  - Its file output, `Simple.log` (added Jan 2021) [2], was *"removed during the Saber updates"* [5].
  - The same lines survive inside the noisy `Player.log`. On your gaming PC, one session holds **33,287 `[SIMPLE]` lines**, covering attacks, every modifier draw, damage formulas, HP after hits, heals, deaths, XP, rounds, elements, and actor positions with initiatives (verified locally, §1.2).
- **There is no official API.** Modding is YML-only [1].
- **The best alternative is a read-only BepInEx 5 plugin.**
  - The game is Unity 2021.3.5f1 on Mono with *"not obfuscated"* assemblies [6].
  - Several open-source mods already hook it. One of them (GloomhavenPartyAI) plays party members, which proves that hands, piles and the board are all reachable [11].
- **Static rules come from the game's own *Export YML*:** cards, monsters, monster decks, modifier decks, items, scenarios and objectives [1].
- **Recommended split: a deterministic engine computes every tactical number, and Claude only explains and coaches** [20][21].
  - The engine covers exact modifier math, a port of the open-source *gloom* monster-AI solver [13], the stamina model and search.
  - Claude works from engine output via tool use: `claude-sonnet-5-5` explains "what next?", `claude-opus-5-5` handles deep analysis and debriefs, and `claude-haiku-5-5` answers rules questions [22].
- **The metrics that make this insightful:**
  - Win probability added, decision accuracy, threat removed, damage prevented.
  - Kill-before-act, overkill waste, stamina pace, loss-card ROI, exposure.
  - A luck index that keeps dice separate from skill.
  - All of these are weighted by a role profile derived from your class's cards ([metrics](../metrics.md)).

## 1. The combat log, APIs and other data sources

### 1.1 Options compared
| Source | What you get | Verdict |
|---|---|---|
| Official API / SDK | None: *"Modding only supports creating/modifying/removing YML files… Anything that would require additional code is unlikely."* [1] | ✗ |
| In-game Battle Log | Added v.8842 (26 Sep 2019); *"added more events to be tracked"* in v.19233 (Mar 2021) [2]. On-screen only. | ✗ UI only |
| `Simple.log` | Added v.17770 (8 Jan 2021): *"a cleaner version of the actions during gameplay"* [2]. A player reported *"All information is included, unfortunately also a lot of stacktraces"* [3]; also used for multiplayer diagnostics [4]. Removed in the Saber updates [5]. | ✗ gone |
| `Player.log` `[SIMPLE]` lines | Written by `SharedLibrary.SimpleLog.SimpleLog.AddToSimpleLog` [6]. Rich combat narration plus engine and network noise (§1.2). No hands or piles; partial board. | ✓ Phase 1 source and fallback |
| Export YML (*Modding* menu) | Complete static rules: `AbilityCard`, `Character`, `Enemy`, `EnemyCard`, `AttackModifier(Deck)`, `ItemCard`, `Perk`, `Scenario`. Objective types include KillAllEnemies, LootX, ReachRound, DestroyXObjects, … Written to `…\LocalLow\FlamingFowlStudios\Gloomhaven\ModdingExport` [1]. | ✓ static data |
| Save files | `…\Gloomhaven\GloomSaves` [7]. Binary and undocumented. | ◐ campaign state only |
| **BepInEx 5 + HarmonyX plugin** | Full live state from the game's own objects. Proven by GloomSpeed [6], GloomhavenMod [8], More House Rules for Casuals [9], GloomhavenVR [10] and GloomhavenPartyAI [11]. | ✓✓ primary |
| Screen capture + vision model | No install needed, but slow, paid per call, and error-prone ⓘ | ◐ last resort |

### 1.2 What your install shows (read-only inspection, 2026-11-18)
- **Engine:** the `Player.log` header reads `Initialize engine version: 2021.3.5f1`, with Mono loaded from `F:/Games/SteamLibrary2/steamapps/common/Gloomhaven/GH_Data/Managed`. This confirms [6] on your machine.
- **Game assemblies** (all dated 2024-04-11):
  - Game code: `GH.Runtime.dll` (5.5 MB), `ScenarioRuleLibrary.dll` (2.8 MB), `MapRuleLibrary.dll` (0.6 MB), `GH.Runtime.FirstPass.dll`, `SharedLibrary.dll`, `GH.Shared.dll`.
  - Bundled libraries the plugin can reuse without shipping its own: `Newtonsoft.Json.dll`, `websocket-sharp.dll`.
  - Networking and platform: Photon Bolt (`bolt.dll`, `udpkit*`), Facepunch Steamworks, Epic Online Services, and the Hydra SDK (Saber's backend ⓘ).
- **`Player.log`:** 23.7 MB with 33,287 `[SIMPLE]` lines; `Player-prev.log` is 17.8 MB. The observed grammar is in [player-log-format.md](../player-log-format.md). Highlights:
  - Attack: `Redthorn (1) attacks Inox Guard (1) with Attack 3`
  - Modifier draw: `draws a -1 attack modifier` / `draws +1 and [Poison] [Rolling] attack modifiers`
  - Damage formula: `deals 2 damage (3 - 1 = 2) to Inox Guard (1)`
  - HP update: `InoxGuardID takes 2 damage and is now at 11 health`
  - Death and XP: `Inox Guard dies`, `Beast Tyrant gains 1 XP`
  - Heal: `Sawbones heals Berserker with Heal 5`
  - Round and elements: `Round 1`, `[ELEMENTS] Element Board State: …`
  - Board positions: `Possible targets=[InoxGuard at X=9,Y=7,I=70] …`
- **The log leaks hidden information.** It contains `RNG STATES` (seeds) and `ENEMY CARD:… ability deck shuffled: Ability Cards:` blocks (likely the future draw order ⓘ). These must be filtered out before storage or display (honest mode).
- **The log contains sensitive data:** player display names, platform IDs, and a backend title secret logged at startup. Raw lines must never leave the PC, and must never go to an LLM.
- **The sampled session was 3-player online co-op**, with network `GameAction` lines on every step. A plugin must stay read-only to stay sync-safe. GloomSpeed's notes say mods run alongside each other as long as all players are on the same game version [6].
- **No `ModdingExport` folder existed at research time.** *Update 2026-11-18:* exported and catalogued in [yml-export-format.md](../yml-export-format.md).

### 1.3 Game status
- Saber Interactive took over development in late 2023.
- The last published patch notes are v1.1.8307.0 (15 Jan 2024) [12]. Your game files are dated 2024-04-11.
- Mod authors describe the current Steam build as "final" [9].

Together these make a stable target for Harmony hooks; a version guard still protects against surprise patches.

## 2. Prior art you can reuse
| Project | What it proves or provides | License | How to use it |
|---|---|---|---|
| GloomSpeed [6] | Unity/Mono facts. Harmony targets (`Choreographer.SetChoreographerState`, `SimpleLog.AddToSimpleLog`, `DLLDebug.SendMessage`, `GameState` flow). A mod-status handshake over Steam P2P. BepInEx 5.4.23.6. | MIT | Hook reference; co-op etiquette |
| GloomhavenMod [8] | A `.csproj` that references `GH.Runtime`, `ScenarioRuleLibrary` and `SharedLibrary` from `GH_Data\Managed` (net472). Harmony patches on `GameState.PlayerShortRested`/`PlayerLongRested`, `SaveData`, `GHRuleset.CompileRuleset`. | MIT | Build template |
| More House Rules for Casuals [9] | A BepInEx 5 mod that works on the current build in co-op, with host settings synced | Nexus | Proof that co-op mods work |
| GloomhavenVR [10] | A large BepInEx 5 mod (rendering and input) | GPL-3.0 | Reference only (license) |
| GloomhavenPartyAI [11] | Plays offline mercs: card selection plus limited move/attack/heal/rest automation, with "AI HELP" fallback prompts | not inspected (repo returned 404) | Proof of full state access |
| GHEM [5] | Edits game DLLs in place | — | **Don't** copy this approach; source of the `Simple.log` removal note |
| *gloom* Monster Mover [13] | Python monster-AI solver: focus, movement, vertex LOS, AoE rotations, flying/jumping. Rule toggles for Gloomhaven, Jaws of the Lion and Frosthaven. Returns all tied moves; ~180 regression scenarios. A 2026 fork adds a framework-free `solver_api.py`. | MIT (upstream) | Port to C#; reuse scenarios as golden tests |
| Gloomhaven Secretariat [14] | JSON data for all editions | AGPL-3.0 (code) | Cross-check data only; don't link its code |
| Damage simulator, perk calculator [15] | Modifier-deck math; they note reshuffle logic makes the probabilities "non-trivial" | — | Test oracles |
| Stamina analysis [16] | `G(n) = ⌊n/2⌋·⌈n/2⌉` max card-playing turns: 8→16, 9→20, 10→25 | — | Stamina and loss-card cost |
| Monster focus rules [26] | Focus = the enemy reachable with the least movement; ties broken by proximity, then initiative | — | Spec for the monster-AI port |

## 3. What to display
These are the default tiles in the overlay app ([architecture §5](../architecture.md#5-overlay-tiles-and-hotkeys-)). All are movable, resizable and removable, toggled with `F9`.
1. **Party Pace:** per merc, stamina turns left vs. rounds the objective still needs.
2. **Impact:** what your damage and healing *did* — threat removed, damage prevented, overkill waste, heal efficiency — role-weighted and compared to your baseline.
3. **Modifier Odds & Luck:** deck EV, P(miss)/P(crit), bless/curse count, shuffle pending, and a luck index.
4. **Threat:** predicted monster focus and expected incoming damage this round.
5. **Objective:** progress toward the win and lose conditions.
6. **Ask Coach:** `F10` or the button returns the top 3 plays with expected deltas (damage, kills, incoming damage, stamina) and a short explanation. "Why not X?" follow-ups are supported.
7. **Action Feed:** each of your actions graded Excellent → Blunder, with a one-line reason.
8. **Win% & Key Moments:** win probability over time, WPA per merc, and the biggest swings.

The full metric catalogue, with formulas, data sources and the role lens, is in [metrics.md](../metrics.md). The ones that answer *"did it matter?"* rather than *"how much?"*:
- **Threat removed** and **kill-before-act %**: did your kills prevent monster attacks?
- **Overkill waste** and **conversion rate**: did your damage turn into kills?
- **Damage prevented**: what your shields, retaliate and conditions were worth in expected HP.
- **Clutch heals**: heals that prevented an exhaustion.
- **Loss-card ROI**: was burning that card worth the ≈ `G(n) − G(n−1)` turns it cost [16]?
- **Exposure**: the expected damage waiting on the hex where you ended your turn.
- **WPA** and **accuracy**: win% added by your plays, and regret against the engine's best play, mapped Lichess-style [19].
- **Luck index**: actual vs. expected modifier outcomes, so bad draws aren't scored as bad play.

## 4. Algorithms
| # | Algorithm | Purpose | Phase |
|---|---|---|---|
| 1 | Log grammar parser / plugin event tap → one event contract | Live facts | 1 / 2 |
| 2 | **Exact modifier-deck distributions.** The deck is a multiset drawn without replacement, with rolling chains, advantage/disadvantage per the active rule variant, bless/curse, reshuffle flags, shield, pierce and poison. | EV, P(kill), luck index | 2 |
| 3 | **Monster AI** (C# port of *gloom* [13]) driven by plugin state. Unrevealed monster cards are drawn from each deck's remaining composition. | Threat, focus, exposure | 2 |
| 4 | **Threat map:** expected incoming damage per candidate end hex | Exposure, positioning advice | 2 |
| 5 | **Stamina:** `G(n)` [16] plus an exact recursion over hand, discard, lost and rest options | Pace, loss-card ROI, rest quality | 2 |
| 6 | **Objective model:** rounds-to-goal per objective type [1] | Pace, objective weighting | 2 |
| 7 | **Value function V(s) → P(win):** hand-tuned features first, then logistic regression or GBM trained on your journals plus self-play | Win%, WPA, accuracy | 2 → 5 |
| 8 | **Advisor:** turn mode uses enumeration + expectimax. Card-selection mode uses determinized sampling of monster draws plus greedy rollouts, upgraded to **IS-MCTS**, which reduces determinization's "strategy fusion" [17] (cf. MCTS on a co-op card game with random stages [18]). Party mode uses iterative best response; honest co-op mode plans for your merc only. | "What should I do next?" | 3 |
| 9 | **Attribution:** WPA per action; regret by re-running the advisor on the pre-decision snapshot; per-feature counterfactual deltas rendered as templated text | "How did my action influence the outcome?" | 4 |
| 10 | **Baselines:** Bayesian shrinkage per class, level, difficulty and objective type; percentile bands; alerts gated by the luck index | "Am I underperforming?" | 5 |
| 11 | **Role lens:** potential value shares from the class's YML cards set the metric weights | Character-specific evaluation | 4 |

## 5. Where to use AI, and which models
**Rule:** an LLM never produces a tactical number. Engine-grounded commentary works better than free-form generation [20]. Even fluent LLM commentary can be unfaithful, so every claim gets checked against engine tools [21].

| Job | Model (API ID) [22] | Price per MTok in / out [22] | Why |
|---|---|---|---|
| Live toasts, numbers, advice ranking | **No LLM**: engine plus templates | — | Faithful, instant, free |
| "What next?" explanation and "why not X?" chat (tool use) | Claude Sonnet 5.5 (`claude-sonnet-5-5`) | $2 / $10 | Labelled "best combination of speed and intelligence" [22]; ≈ 1–2.5¢ per ask with caching ⓘ |
| "Think harder" toggle | Claude Opus 5.5 (`claude-opus-5-5`) | $4 / $20 | ≈ 3¢ per ask ⓘ |
| Post-scenario debrief; cross-scenario habits per class | Claude Opus 5.5 (Batch API at 50% off) | $2 / $10 via Batch | ≈ $0.11–0.22 per debrief ⓘ |
| Rules and card Q&A, with retrieval over YML and rules text | Claude Haiku 5.5 (`claude-haiku-5-5`) | $0.10 / $0.50 (≤ 100K prompt) | "For high-volume, latency-sensitive tasks" [22] |
| Vision fallback when the plugin is unavailable | Claude Sonnet 5.5 (vision) | $2 / $10 | Last resort |
| — | Claude Fable 5.2 (`claude-fable-5-2`) | $8 / $40 | Not needed by default; for "demanding reasoning… when Opus 5.5 at higher effort still falls short" [22] |

All four current models have a 1M-token context, image input and adaptive thinking (controlled with `effort`). Prompt-cache reads cost 0.05× on Opus and Sonnet 5.5 [22].

**Guardrails:**
- The LLM can call engine tools only: `list_top_plays`, `evaluate_play`, `predict_monster_turns`, `deck_odds`, `stamina_projection`, `history_stats`.
- A post-check confirms every number in the reply matches a tool result [21].
- A cached static block holds the rules digest and class cards.
- Input is anonymized state, never raw logs.
- The API key lives in Windows Credential Manager, and a daily budget cap applies.
- **Non-LLM ML:** win-probability models via ML.NET (Phase 5). There are no other ML dependencies.

## 6. Recommended stack for your setup
- **Topology:**
  - The game, plugin, sidecar and overlay all run on the gaming PC (`REALITYWARP-GAM`).
  - This PC builds, tests, and replays journals from the read-only shares ([architecture §2](../architecture.md#2-deployment-topology)).
- **Plugin:** BepInEx 5.4.23.x + HarmonyX, targeting net472, matching existing mods [6][8].
- **Engine and sidecar: .NET 10 LTS.** .NET 8 and 9 reached end of support on 10 Nov 2026; .NET 10 is supported until Nov 2028 [24].
- **Overlay: Electron + React + TypeScript.**
  - Your preferred UI stack. Electron's `setIgnoreMouseEvents(true, { forward: true })` keeps the window click-through while hovered controls stay clickable [23]. That is the hard part of WPF overlays [25].
  - The game must run windowed or borderless; exclusive fullscreen hides overlays ⓘ.
- **Tiles:** `react-grid-layout` with free placement ⓘ. The layout is persisted per resolution, with reset and an add-back palette.
- **Storage:** SQLite, plus per-scenario NDJSON journals for replay and regression tests.

## Key takeaways
1. **Start log-first.** Phase 1 delivers live, insightful stats from `Player.log` with nothing installed in the game. The plugin follows for hand-, board- and deck-aware advice.
2. **Use the game's own data.** Export YML gives the exact rules data the digital game runs on, so you don't need to transcribe card text.
3. **The engine computes; Claude explains.** That keeps advice correct and cheap (cents per ask), and it still works offline.
4. **Honest mode is non-negotiable.** The log exposes RNG and deck order, and a coach that peeks would make you worse at the real game.
5. **Measure impact, not volume.** WPA, threat removed, damage prevented, pace and accuracy, weighted by your class's role, are what change your decisions.

## Gaps and open questions
- **`[SIMPLE]` coverage is incomplete.** Conditions, rests, lost cards, negation, loot and scenario end aren't observed yet; this is a Phase 0 grep task.
- **Hook signatures and the hex coordinate system** need decompilation (Phase 0).
- **GloomhavenPartyAI's source wasn't readable** (HTTP 404 at fetch time), so its techniques are unverified.
- **Unknown: whether `ScenarioRuleLibrary` can run headless** as a validation oracle (Phase 0 spike).
- **Unknown: how closely the digital game's monster AI and optional rules match the solver.** The plan measures it continuously against recorded monster actions.
- **Model prices were read on 2026-11-18** and may change.

## Sources
1. Flaming Fowl Studios, *Gloomhaven Modding docs* (YML types, Export YML path, objectives, FAQ): https://www.flamingfowlstudios.com/GloomhavenModding/docs-page.html
2. Steam, *Gloomhaven Patch Notes* thread (Battle Log v.8842, Simple.log v.17770, combat-log fixes): https://steamcommunity.com/app/780290/discussions/0/1643169167151064379/
3. Steam, *Combat log Export?* (simple.log location and contents): https://steamcommunity.com/app/780290/discussions/1/5446521858563920417/
4. Steam, *Can't host a session or join multiplayer* (simple.log for diagnostics): https://steamcommunity.com/app/780290/discussions/0/5267542371397644488/
5. GHEM, *Gloomhaven Expanded Modding* (Simple.Log removed in the Saber updates; DLL edit approach): https://github.com/Acenm5/GHEM
6. GloomSpeed (REPORT.md: Unity 2021.3.5f1, Mono, not obfuscated; Patches.cs hook targets): https://github.com/dan-kez/GloomSpeed
7. SteamDB, Gloomhaven cloud/save paths: https://steamdb.info/app/780290/ufs
8. GloomhavenMod (Harmony fixes; csproj referencing game assemblies): https://github.com/Leopard2ARC/GloomhavenMod
9. Nexus Mods, *More House Rules for Casuals* (BepInEx 5 co-op mod; "final" Steam build): https://www.nexusmods.com/gloomhaven/mods/12
10. GloomhavenVR (BepInEx 5 VR mod): https://github.com/McFredward/GloomhavenVR
11. GloomhavenPartyAI (offline party automation; seen via search index and PR #4; 404 when fetched): https://github.com/js-murph/GloomhavenPartyAI
12. Steam news, Gloomhaven announcements (Saber-era patches, v1.1.8307.0 on 15 Jan 2024): https://store.steampowered.com/news/?appids=780290&appgroupname=Gloomhaven&feed=steam_community_announcements
13. *gloom* Monster Mover (MIT) and 2026 fork with `solver_api.py`: https://github.com/AluminumAngel/gloom · https://github.com/Toucan4Life/gloom
14. Gloomhaven Secretariat (JSON data; AGPL code): https://github.com/Lurkars/gloomhavensecretariat
15. Gloomhaven Damage Simulator: https://libraries.io/pypi/gloomhaven · perk calculator: https://github.com/epoblaguev/gloomhaven-perk-calculator
16. P. Collingridge, *Gloomhaven stamina* (G(n) formula and table): https://www.petercollingridge.co.uk/explorations/mathematics-toys-and-games/gloomhaven-stamina/
17. Cowling, Powley & Whitehouse, *Information Set Monte Carlo Tree Search* (2012): https://eprints.whiterose.ac.uk/75048/1/CowlingPowleyWhitehouse2012.pdf
18. *Monte Carlo Tree Search for the Lord of the Rings card game* (arXiv 2109.12112): https://arxiv.org/abs/2109.12112v1
19. Lichess, *Accuracy metric*: https://lichess.org/page/accuracy
20. Kim et al., *Concept-guided Chess Commentary* (arXiv 2410.20811): https://arxiv.org/pdf/2410.20811.pdf
21. *Hallucinations on the Board: Tool-Augmented Evaluation of LLM Chess Commentary* (ACT-Eval, arXiv 2608.04240): https://arxiv.org/pdf/2608.04240
22. Anthropic, *Models overview* and *Pricing* (read 2026-11-18): https://platform.claude.com/docs/en/about-claude/models/overview · https://platform.claude.com/docs/en/about-claude/pricing
23. Electron, *Custom Window Interactions: click-through windows* (`setIgnoreMouseEvents` + `forward`): https://www.electronjs.org/docs/latest/tutorial/custom-window-interactions
24. Microsoft .NET Blog, *.NET 8 and .NET 9 will reach End of Support on November 10, 2026*: https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/
25. Stack Overflow, *Top-most click-through transparent window* (WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST and its limits): https://stackoverflow.com/questions/23503154/top-most-click-through-transparent-window
26. Dized rules, *Monster focus*: https://rules.dized.com/gloomhaven/rule/monster-turns/monster-focus-part-1

## Methodology
- **Sub-questions:**
  1. Does a combat log exist, and where is it written?
  2. Is there an API or a better data source?
  3. What prior art exists (mods, solvers, data sets)?
  4. Which metrics are insightful for Gloomhaven?
  5. Which algorithms fit, where does AI fit, and which models?
- **Web:** ~35 searches. ~15 pages read in full:
  - Patch notes, the modding docs, and 3 Steam threads.
  - GHEM, GloomSpeed's `REPORT.md` and `Patches.cs`, and GloomhavenMod's source.
  - The gloom solver source and its fork.
  - The stamina article, Steam news, and the Claude models and pricing pages.
- **Failed fetches:** Nexus Mods (403), SteamDB patch notes (403), GloomhavenPartyAI (404). Claims from those sources rely on search-index snippets and are marked accordingly.
- **Local:** read-only inspection of `\\REALITYWARP-GAM\Gloomhaven` and `\\REALITYWARP-GAM\GH_Data` (directory listings, `Player.log` header, sampled greps of `[SIMPLE]` lines). Player names and secrets are redacted in all docs.
