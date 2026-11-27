# Gaming PC setup (REALITYWARP-GAM)

> One-time steps on the gaming PC. Decided 2026-11-18: install BepInEx once, then share **only** `BepInEx\plugins` writable to the dev PC. Everything else stays read-only.
> Related: [roadmap.md](roadmap.md) (Phase 0 hello-world plugin) · [architecture.md](architecture.md).
> **Since the 0.2.0 installer:** `GhCoach-Setup-<version>.exe` installs BepInEx (only if the game has none) and the plugin by itself, and its uninstaller removes them again. Section 1 below is the manual fallback, and the `plugins` share is still how a test build of the plugin gets to the game. The installer keeps a plugin that is newer than its own unless you run `GhCoach.Host.exe mod install --force`.
>
> **Things the installer deals with that bit us (2026-11-19/20):**
> - **Stray copies of the plugin** in `BepInEx\plugins` (for example `GhCoach.Bridge.dll` and `GhCoach.Contracts.dll` left from copying test builds by hand) crash the plugin: the game loads one assembly per name, took the old `GhCoach.Contracts.dll`, and the new plugin failed with a `TypeLoadException`, so no journal was written and the overlay showed an older journal. The installer now moves such copies (only exact names that really are our assemblies) to `BepInEx\GhCoach\old-plugins\<UTC date-time>\` and removes files in `BepInEx\plugins\GhCoach\` that it doesn't ship. If you copy test builds by hand, copy them into `plugins\GhCoach\`, not into `plugins\`.
> - **Uninstall** removes the plugin, `BepInEx\GhCoach\install.json` and the plugin's own `BepInEx\config\dev.ghcoach.bridge.cfg`; it leaves BepInEx (when it was there before), other mods and your journals.
> - **What the dev PC reads** (read-only shares are enough): `BepInEx\GhCoach` (journals; an open journal shows 0 bytes in a folder listing, so read it with a share-friendly open), `BepInEx\LogOutput.log` ("Journal started in BepInEx\GhCoach" means the plugin loaded), and the overlay's data folder `%APPDATA%\ghcoach-overlay` (`logs\host.log`, `layout.json`, `settings.json`, `sessions\`). The installer file goes in `\\Realitywarp-gam\lan st`.

## 1. Install BepInEx 5 (about 5 minutes)
1. Close Gloomhaven.
2. Download `BepInEx_win_x64_5.4.23.6.zip` from the [BepInEx 5.4.23.6 release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6), the latest 5.x on 2026-11-18. Use the **win_x64** build: the game is 64-bit Unity running on Mono.
3. Extract the zip into the game folder `F:\Games\SteamLibrary2\steamapps\common\Gloomhaven`. `winhttp.dll`, `doorstop_config.ini` and the `BepInEx\` folder must end up next to `GH.exe`.
4. Start the game once, wait for the main menu, then close it. That first run creates `BepInEx\config`, `BepInEx\plugins` and `BepInEx\LogOutput.log`.
5. Open `BepInEx\LogOutput.log` and check that it reports `Chainloader ready` and `Chainloader startup complete`, with 0 plugins.

BepInEx on its own changes nothing in the game, and your co-op friends don't need it.

**Rollback:** delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` and the `BepInEx` folder from the game folder. Steam's *Verify integrity of game files* doesn't remove extra files, so delete them by hand.

## 2. Share the plugins folder, writable from the dev PC only
1. In Explorer, right-click `F:\Games\SteamLibrary2\steamapps\common\Gloomhaven\BepInEx\plugins` and choose *Properties → Sharing → Advanced Sharing*.
2. Tick *Share this folder* and name the share. Yours is **`plugins`** (done 2026-11-18).
3. Under *Permissions*, remove *Everyone*, add the Windows account you connect with from the dev PC, and allow *Change* and *Read*.
4. On the dev PC, check that `\\REALITYWARP-GAM\plugins` opens.

Deploys copy only the plugin's own folder (`plugins\GhCoach\`). Claude Code still asks you to approve each write to the share.

**Status (2026-11-18):** BepInEx 5.4.23.6 is installed. The game's `Player.log` shows `Chainloader ready` and `Chainloader startup complete`, and the `plugins` share is reachable and empty.

## 3. Display mode
Run the game **windowed** or **borderless fullscreen**. Overlays can't draw over exclusive fullscreen.

## 4. Keep the logs you want
At every launch, Unity renames `Player.log` to `Player-prev.log`, replacing the previous one. A session's log therefore survives one more launch, and is gone after the second. Copy any session worth keeping into `captures/raw/` on the dev PC before that.
