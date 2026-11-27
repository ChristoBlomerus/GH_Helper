# Rules oracle (dev tool, not shipped)

Runs the game's own rules code (`ScenarioRuleLibrary`) outside Unity, as a **reference to check the engine against**. It answers "what does the game really do?" without launching the game.

**What it needs from your install** (copied by `fetch-libs.ps1`, never committed): the game's `GH_Data\Managed` rules assemblies and your own Modding export. It also builds a small stand-in for `UnityEngine.CoreModule` (22 members), so the real Unity player isn't needed.

```powershell
.\fetch-libs.ps1 -Managed '<...>\GH_Data\Managed' -Export '<...>\ModdingExport'
dotnet run --project .          # runs the ladder of steps and the modifier-draw experiments
dotnet run --project . -- refs UnityEngine.CoreModule   # which Unity members the rules assemblies use
```

Steps it runs, each reported OK or FAIL: load the assemblies, `ScenarioRuleClient.Initialise()`, load the whole export through the game's own parsers (in the game's order, scenarios eager), `LoadData()`, build a character class and a player actor, apply damage, and run the attack-modifier draw and expression on hand-built decks. Findings: [docs/game-internals.md §7](../../docs/game-internals.md#7-rules-oracle-feasibility).

Licensing: this is for local use against your own copy of the game. Do not redistribute the game assemblies or the export.
