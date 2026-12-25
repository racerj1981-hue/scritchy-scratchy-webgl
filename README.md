# Scritchy Scratchy — WebGL rebuild (private)

Full rebuilt WebGL version of the desktop game **Scritchy Scratchy v1.2.98d** (Lunch Money Games / Funday Games), plus the Unity project and the tools used for the rebuild.

This repository contains game assets, scenes, binaries and the game assembly. All game content and trademarks belong to their creators. Keep this repository private. Do not publish or redistribute it.

## Contents

- `web/` — ready-to-run WebGL game (`index.html`, `app.js`, `style.css`, `serve.ts`, `Build/`, `StreamingAssets/`, `TemplateData/`). Run it with Bun: `cd web && PORT=8093 bun run serve.ts`, then open `http://127.0.0.1:8093/`. See `web/README.md` for details and known limits.
- `unity-project/` — Unity **6000.0.83f1** project (`Assets/`, `Packages/`, `ProjectSettings/`, `AssetRipper/`). Open it in Unity with the WebGL Build Support module. `Library/`, `Temp/`, `Logs/`, `obj/`, `UserSettings/` and `Builds/` are not tracked. `Assets/Plugins/WebGL/ScritchyWeb.jslib` is the small JS plugin used for the page loading cover.
- `game_patch/` — `ScritchyPatches.cs` (runtime helpers compiled into `ScritchyPatches.dll`), `PatchGame.cs` (Mono.Cecil patcher for `ScritchyGame.dll`) and `apply_patch.ps1`. The helpers include the music intro/loop fix (`StartMusicManager`, `StartMusicFixed`, `StartTrackFixed`, `DoStartMusicFixed`) and the scene loading cover hooks (`PrepareSceneLoader`, `EndSceneLoader`).
- `unity/` — `FullGameBootstrap.cs` (multi-language seeding at startup), `BuildWebGL.cs` and `BuildAddressablesWebGL.cs` (editor build entry points).
- `scripts/` — Bun/TypeScript and Python tools used on the scene and asset files:
  - `fix_scenes.ts`, `fix_scenes2.ts`, `fix_scenes3.ts`, `fix_scenes4.ts` — restore lost serialized fields in scenes and prefabs.
  - `fix_scenes5.ts` — remove the components that hid the main menu logo (`LocalizeSpriteEvent` on the main menu logo and the pause logo object). Supports `--check`.
  - `fix_scenes6.ts` — replace guessed serialized fields with values recovered from the desktop build (`EndingManager`, `SuperJackpotManager`, `TheMachine`, `ChallengeInfoPanel`, `PrestigeManager`, `ProgressionManager`) and drop the temporary `finalChanceBaked` placeholder. Supports `--check`.
  - `fix_sprite_imports.ts` — change PNG texture type from Sprite to Default when a matching extracted Sprite `.asset` exists, so `Resources.LoadAll<Sprite>` gets no duplicate names. Supports `--check`.
  - `extract_loc_data.py` — extract all 17 locale tables from the desktop game's Addressables bundles into `Assets/Resources/full_localization.txt`.
  - `hollowall2.ts` — scan scenes/prefabs for hollow components.

Large binary files (`.wasm`, `.data`, `.br`, `.bundle`, images, audio, fonts, `.dll`, `.resS`, `.unitypackage`) are stored with Git LFS. Run `git lfs install` before cloning.

## Build notes

1. Run `game_patch/apply_patch.ps1` against the Unity project to produce the patched `Assets/Plugins/ScritchyGame.dll` and `ScritchyPatches.dll`.
2. Run `scripts/fix_scenes4.ts`, `scripts/fix_scenes5.ts`, `scripts/fix_scenes6.ts` and `scripts/fix_sprite_imports.ts` on the project copy (the earlier `fix_scenes*.ts` scripts were already applied). `scripts/extract_loc_data.py` generates `Assets/Resources/full_localization.txt` from the desktop bundles.
3. Build Addressables for WebGL with `BuildAddressablesWebGL.Build`, then the player with `BuildWebGL.Build` (Unity 6000.0.83f1). Unset `NODE_OPTIONS` for the Unity process if an old Emscripten Node version fails on `??` syntax.
4. Copy `Builds/WebGL/Build/WebGL.*` to `web/Build/Scritchy Scratchy.*`, regenerate the `.br` sidecars for `.data`, `.framework.js` and `.wasm` (`brotli -q 11 -f -o "<file>.br" "<file>"`), and raise `cacheBust` in `web/app.js`.

## Fixes in this rebuild

- All 17 desktop languages work in Settings (system/saved locale start, English fallback, persistence after reload).
- Main menu logo is visible again (removed the localized-logo event that depended on sprites not present in the WebGL bundles).
- Clean console: no null-reference errors, and no Addressables \"Duplicate asset name\" messages (PNG files are imported as plain textures; sprites come from the extracted `.asset` files).
- Runtime field restores for exported components: `Ticket`, `TicketInfoPanel`, `ShopPanelLevelLabel`, `ChallengeInfoPanel`, `LoanGroup`, `PlayerCashOut`, `TheMachine`, `SuperJackpotManager`, `EndingManager`.
- Unused Unity Purchasing, Unity Services and Visual Scripting helper assemblies are no-op stubs so they do not throw at startup.
- Music: tracks with an intro and a loop play the intro completely, then the loop. On WebGL a clip's audio is decoded when first needed (about 1 s for the long loop clips), `AudioClip.samples`/`frequency` read 0 until then, and `AudioSource.PlayScheduled` ignores the scheduled start, so the loop started 0.5–1 s after the intro and doubled the music. The patched `MusicManager.StartMusic` calls `Patches.StartMusicManager` / `StartMusicFixed`: it loads the intro and loop clips with `AudioClip.LoadAudioData()`, waits until the intro clip is loaded, plays the intro, waits until the end of the intro with `Time.realtimeSinceStartup` (`Time.unscaledTime` did not track real time), then starts the loop with `Play()` (cancelled if the track changes or stops). The two inline start copies in `MusicManager` (`OnTicketUnlocked` for a Final Chance unlock, and the `OnGameSceneLoaded` handler) call `MusicPlayer.DoStartMusic`, which is patched to `Patches.StartTrackFixed` → `DoStartMusicFixed`, so they use the same fixed start.
- Scene changes show an animated page loading cover while the WebGL scene loads (about 1.4 s on the test PC, up to 3 s on slower PCs). `Patches.PrepareSceneLoader` / `EndSceneLoader` call `SS_ShowLoader` / `SS_HideLoader` in `ScritchyWeb.jslib`, which toggle `#sceneLoader` in the page. The cover is plain DOM/CSS (opacity + transform), so it keeps moving while the main thread is blocked.
- Faster download: `web/Build` holds Brotli sidecars (`.br`, quality 11) of the `.data`, `.framework.js` and `.wasm` files. `serve.ts` sends them with `Content-Encoding: br` when the browser accepts Brotli. Transfer drops from about 200 MB to about 58 MB. Local load time was about the same (2.9 s with Brotli, 2.6 s uncompressed), and is much faster on a slower network.
- Late-game checks in the browser with prepared saves: loan, challenge unlock/start (Honor System), jackpot cash-out, The Machine (upgrade purchase, soul feed), Super Two Win jackpot (win and loss) and the ending sequence to its final screen.

## Known limits

- Save export/import needs the Unity cloud service and a network connection.
- Restore progress and Deleted saves need the Steam client and stay hidden in the browser.
- Only two harmless Steamworks init errors remain in the browser console.
- The `EndingManager`, `TheMachine` and `SuperJackpotManager` restored fields work in the tested late-game paths, but their sound clips and colours, and the ending cursor and scratch-slot values, are best-effort guesses and were not compared with the desktop game.
- Night market and badge collection still open only after the normal in-game unlocks, so they were not opened in the browser test.

The script paths are for the build PC (`C:/Users/JWT05/...`, `/tmp`); change them for another machine.
