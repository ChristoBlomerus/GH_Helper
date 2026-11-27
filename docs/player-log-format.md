# Player.log `[SIMPLE]` combat-log format (observed)

> Observed 2026-11-18 from the gaming PC's `Player.log`: a session of 2026-06-16, 23.7 MB, **33,287 `[SIMPLE]` lines**. Game assemblies on disk are dated 2024-04-11, running on Unity 2021.3.5f1 / Mono.
> The format is **undocumented**: it comes from the game's internal `SharedLibrary.SimpleLog.SimpleLog.AddToSimpleLog` logger (see the research report, §1).
> Treat everything here as best-effort and re-verify it whenever the game updates.
> Player display names are redacted as `<P1>`, `<P2>`, `<Me>`.

## 1. Where it lives and how it rotates
| Item | Value |
|---|---|
| Path on the gaming PC | `%USERPROFILE%\AppData\LocalLow\FlamingFowlStudios\Gloomhaven\Player.log` |
| Path from the dev PC | `\\REALITYWARP-GAM\Gloomhaven\Player.log` (read-only share) |
| Previous session | `Player-prev.log`. Unity renames the old log and starts a new `Player.log` on every game launch. |
| Size | ~18–24 MB per session. Most of it is non-`[SIMPLE]` noise: tweens, Photon Bolt, Epic Online Services, Hydra SDK. |
| Encoding | UTF-8 text, line-oriented. Some messages continue on following lines that have no prefix. |

A tailer must handle three events:
- **Truncation:** the file size shrinks, or its creation time changes. Treat that as a new session.
- **Partial last lines:** buffer until a newline arrives.
- **Multi-line blocks:** see §4.

## 2. Line shape
```
[DLL Log] [SIMPLE]: <message>
```
- **Rich text:** messages carry TextMeshPro markup: `<b>`, `<color=#RRGGBB>`, `<font="MarcellusSC-Regular SDF">`.
  - Strip it with `<[^>]+>` before parsing.
  - Keep the color only if useful. In the observed lines, `#A050E0` = negative modifier, `#FFA414` = positive or zero modifier, `#D92727` = x2 or null, `#f76767` = damage value.
- **Sprite tokens:** in-text icons are bracketed tokens such as `[Attack]`, `[Heal]`, `[Shuffle]`, `[Rolling]`, `[Poison]`, `[Bless]`.
- **Most lines are noise.** Engine and network lines dominate the stream (§3, families 2–4). Combat narration is a minority.

## 3. Event catalogue
Every example below is verbatim from the log apart from redacted names.

| # | Family | Example | Fields to extract |
|---|---|---|---|
| 1 | Round start | `<b><font="MarcellusSC-Regular SDF">Round</font></b> 1` | round number |
| 2 | Phase | `Setting Next Phase: SelectAbilityCardsOrLongRest` · `GameState Next Phase called, current phase: Action` | phase name. Seen so far: `StartOfRound`, `SelectAbilityCardsOrLongRest`, `CheckForInitiativeAdjustments`, `ActionSelection`, `Action`. |
| 3 | UI state | `STATE: Halted @ TargetSelection` · `STATE: ProcessFreely @ SecondAction` | interaction step (`MoveTileSelection`, `TargetSelection`, `SecondAction`, …) |
| 4 | Network game action | `[[Received GameAction #1946 (ClickActiveBonusSlot @ MoveTileSelection) initiated by <P2>(PlayerID: 2).]]` · `[[Sending GameAction #1268 (SelectRoundCards @ StartOfRound) to server.]]` | action #, type, step, player id. Types seen: `SelectRoundCards`, `ReadyUpPlayer`, `UnreadyPlayer`, `AllPlayersReady`, `StatesSynchronized`, `ReadyProceed`, `SelectCardAbility`, `ClickActiveBonusSlot`, `SelectTarget`, `ConfirmAction`. |
| 5 | Card used | `Sawbones uses <font="MarcellusSC-Regular SDF"><b><color=#f3ddab>Do No Harm</color></b></font>` | actor class, card display name |
| 5b | Local card UI | `Disable card interaction on Select2ndCard ABILITY_CARD_DoNoHarm` · `ToggleSideInteractivity on Select2ndCard ABILITY_CARD_CurativeMixture action TopAction` · `Set IsInteractable card: ABILITY_CARD_SpreadingScourge to True` | **your own** card IDs, and the top/bottom half chosen |
| 6 | Attack | `Redthorn (1) attacks Inox Guard (1) with <b>Attack [Attack] 3</b>` | attacker (+ standee #), target (+ standee #), attack value before modifier |
| 7 | Modifier draw (1 card) | `Redthorn (1) draws a <b><color=#A050E0>-1</color></b> attack modifier` · `Beast Tyrant's Bear (8) draws a <b><color=#D92727>x2</color></b> [Shuffle] attack modifier` | modifier, shuffle flag |
| 7b | Modifier draw (2+ cards: rolling or adv/disadv) | `Plagueherald draws <b><color=#FFA414>+1</color></b> and [Poison]  [Rolling] attack modifiers` · `Plagueherald draws [Bless] <b><color=#D92727>x2</color></b> and <b><color=#FFA414>+2</color></b> attack modifiers` · `Plagueherald draws <b><color=#FFA414>+0</color></b> and <b><color=#FFA414>+0</color></b> attack modifiers` | the ordered card list. Advantage vs. rolling has to be inferred: the active ability's advantage flag comes from the plugin; from the log alone it can only be guessed from the presence of `[Rolling]`. |
| 8 | Damage result | `Redthorn (1) deals <b><color=#f76767>[Attack] 2</color></b> damage <b><color=#BBBBBB>([Attack] 3 <b><color=#A050E0>- 1 </color></b> = <b><color=#f76767>[Attack] 2</color></b>)</color></b> to Inox Guard (1)` | final damage plus a formula breakdown. Breakdowns can nest, e.g. `(([Attack] 1 + [Attack] 1) + 1 = [Attack] 3)`. |
| 9 | HP update | `InoxGuardID takes 2 damage and is now at 11 health` · `BeastTyrantBearID takes 5 damage and is now at 12 health` | class ID (**no standee #**), damage taken, HP after |
| 10 | Death | `Inox Guard dies` | display name |
| 11 | Heal | `Sawbones heals Berserker with <b>Heal [Heal]5</b>` → `Berserker is healed for <b>[Heal]5</b>` → `Sawbones applies <b>Heal [Heal]</b> to Berserker` | healer, target, amount |
| 12 | XP | `Beast Tyrant gains 1 XP` | character, XP |
| 13 | Elements | `[ELEMENTS] Ending turn - infusing pending elements` · `[ELEMENTS] Element Board State:` (multi-line, §4) · `[ELEMENTS] Consuming Fire` | element board after each turn; consumption |
| 14 | Board positions (partial snapshot) | `Possible targets=[InoxGuard at X=9,Y=7,I=70] [Hound at X=11,Y=8,I=7] … [Sawbones at X=10,Y=2,I=22] [$BeastTyrantBear$ at X=9,Y=4,I=14] [Captive at X=11,Y=11,I=99]` | every actor's key, hex X/Y and initiative. `I=99` marks objects. Summons appear as `$…$`. |
| 15 | Multiplayer sync | `Player <Me> (ID: 3) reached end of ability as a Client, sending EndOfAbilityClientReady to host.` · `End of ability syncing finished. All players ready. Proceeding to the next turn.` | turn boundaries in co-op |
| 16 | Scenario load | `ScenarioRuleClient initialising` · `Reset EnemyIDs for Class InoxGuardEliteID.` | session/scenario start. The `Reset EnemyIDs` list covers **all** monster classes, not just the scenario's. |
| 17 | Conditions (added 2026-11-19) | `[<tag>] Added negative token: Poison to actor: Plagueherald(3)` · `[<tag>] Removed negative token: Wound from actor: Plagueherald(3)` · `[<tag>] Added positive token: Strengthen to actor: …` · `… and removed negative token: Muddle to actor: …` | condition, actor + standee #, added/removed. **Advantage and disadvantage also appear as tokens** (`Added negative token: Disadvantage`), which gives the attack's advantage status in log-only mode. Seen: Poison, Wound, Muddle, Immobilize, Disarm, Disadvantage, Strengthen. The bracket tag is a word not in the game's text; to confirm. |
| 18 | Attack with shield | `Inox Archer Elite (2) deals [Attack] 3 damage ([Attack] 4 + 1 - [Shield] 2 = [Attack] 3) to Berserker` | a `- [Shield] n` term in the formula breakdown. A pierce term has not been seen. |
| 19 | Retaliate and shield | `Inox Guard (1) damages Berserker with Retaliate [Retaliate] 2` · `Plagueherald applies Shield [Shield] to Plagueherald` · `<name> shielded 1 damage` | retaliate source, target, amount; shield application |
| 20 | Heal removing a condition | `Plagueherald is healed for [Heal]3 and removing Wound [Wound]` | heal amount and the condition removed |
| 21 | Damage avoided | `<name> chose to avoid 3 damage` | the player lost a card to negate damage; the card isn't named here ⓘ |
| 22 | Loot | `Sawbones loots Gold Pile` · `Actor <name> dropped <…> Money Token` | looter, what |
| 23 | Rest choice | `LONG REST SELECTED: False` (written for every player each round) | `True` means a long rest. A short rest has not been seen. |
| 24 | Monster card played | `Inox Guard selected card <id>` | monster class and the revealed card. The id's exact form is masked in my review ⓘ. |
| 25 | Monster move and focus | `<monster> moves from X=.. Y=.., to X=.. Y=.., hexes=3, length=.., traps=0, length remaining to target=.., focus=Berserker at X=.. Y=.., distance=..` | the monster's chosen **focus**, path length and destination: ground truth for the monster-AI agreement check |
| 26 | Card piles | `DISCARDED: <card> <…>: 12, <card> <…>: 7` · `BURNED: …` · `ROUND: …` · `ACTIVE: …` (comma-separated `name: number` pairs) | pile contents by name. `BURNED` is the lost pile. Whose hand these are, and what the number means, is unconfirmed ⓘ: check before relying on them (honest mode). |
| 27 | Round end and scenario level | `[ELEMENTS] Ending round - moving element columns down 1` · `End of Round … finished. All players ready.` · `[Scenario Level]: (Loading Scenario State) Current Scenario level is 2` | round boundary; scenario level |
| 28 | Achievements and XP | `Completed achievement for Achievement Type: Trophy, Achievement Name: …` · `Beast Tyrant XP Change: 4 -> 5` | achievement name; XP before and after |

## 4. Multi-line blocks
| Header line | Continuation lines | Handling |
|---|---|---|
| `[ELEMENTS] Element Board State:` | `Fire is Inert`, `Ice is Inert`, … (one per element) | Parse into an element map. |
| `RNG STATES (<context>):` | `ScenarioRNG:<value>`, … | **Drop: hidden information** (§6). |
| `ENEMY CARD:<MonsterClassID> ability deck shuffled:` | `Ability Cards:` and following lines (probably the shuffled order; not yet inspected) | **Drop the card list: hidden information** (§6). Keep only the "deck shuffled" event. |

## 5. Identity resolution
The same actor appears under three spellings:

| Spelling | Example | Seen in |
|---|---|---|
| Display name + standee # | `Inox Guard (1)`, `Beast Tyrant's Bear (8)`, `Redthorn (1)` | narration (families 6–8, 10) |
| Class ID | `InoxGuardID`, `InoxArcherEliteID`, `BeastTyrantBearID` | HP updates (family 9) |
| Target key | `InoxGuard`, `InoxArcherElite`, `$BeastTyrantBear$` | position lists (family 14) |

**Name mapping:** the game's `LanguageExport.csv` maps each class ID to its display name (`InoxGuardID` → `$InoxGuard$` → "Inox Guard"), so all three spellings resolve to one ID. See [yml-export-format.md §6](yml-export-format.md#6-language-csvs).

**Ordering quirk:** the `…ID takes N damage` line is written by the rules thread *before* the queued narration of the same attack. GloomSpeed's analysis notes that `AddToSimpleLog` "queues a second copy" of each line for the main thread.

So the parser resolves the standee in two steps:
1. Hold the HP update.
2. Bind it to the next `deals … to <Name> (<n>)` line with the same class within the same action.

Plugin mode removes this ambiguity, because events come straight from the hooks.

## 6. Honest mode (mandatory filters)
The log leaks information a player can't legitimately know:
- RNG seeds (`RNG STATES`).
- Probably the order of shuffled monster ability decks.

The parser **must drop** these blocks before anything is stored, displayed or sent to an AI model.

The monster deck *composition*, minus the cards already seen, is fair game. That's what a tabletop player can track.

## 7. Not observed yet (Phase 0 checklist)
**Done 2026-11-19** from the saved session (2026-06-16), through a local masking script that showed only line templates, never raw lines: rows 17–28 cover shield and retaliate terms, conditions, monster card reveals, long rest, discarded and lost piles, damage avoided, loot, XP and round ends.

Still not seen in that session. Look for these in the next captured session:
- A pierce term, stun, curse and bless as conditions, invisible.
- A short rest, and which card was lost to a rest.
- Exhaustion, doors opening, spawns, treasure chests, summons dying.
- Scenario won or lost; scenario ID and name; difficulty; party composition.
- Which card was lost to avoid damage (row 21), and what the numbers in the pile lines (row 26) mean.

The plugin's typed events ([game-internals.md §4.4](game-internals.md#44-typed-event-log-sevent)) cover most of these directly, so the log grammar is a fallback, not the main source.

## 8. Privacy
`Player.log` also contains player display names, platform account identifiers, and a backend title secret logged at startup.
- Never upload raw log lines anywhere, including to an LLM.
- The parser emits structured events in which players are mapped to their **class names**.
- Test fixtures committed to the repo must be redacted excerpts.
- Raw captures live in the git-ignored `captures/raw/` folder ([captures/README.md](../captures/README.md)).

## 9. Parser design notes
- Use a line-oriented state machine: one compiled regex per family, plus block handlers for §4.
- Ignore non-`[SIMPLE]` lines, except the Unity header, which identifies the engine version at session start.
- Count unknown `[SIMPLE]` patterns as a metric rather than failing on them, so format drift shows up quickly.
- Emit the shared event contract (see [architecture.md](architecture.md#4-data-contracts)) with `source: "log"`. This lets log-only mode and plugin mode feed the same analytics.
