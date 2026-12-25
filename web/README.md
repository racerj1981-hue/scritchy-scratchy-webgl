# Scritchy Scratchy — Full WebGL Game

Browser build of the full desktop game **Scritchy Scratchy v1.2.98d** (Lunch Money Games / Funday Games), rebuilt to Unity WebGL.

This build is for personal, self-hosted use. All game content and trademarks belong to their creators. Do not publish or redistribute it publicly.

## Run

Requirements: [Bun](https://bun.sh/) on Windows, macOS or Linux.

```sh
cd web
PORT=8093 bun run serve.ts
```

Open `http://127.0.0.1:8093/`. The server binds to localhost only.

The page needs WebGL 2. Saves are stored automatically in the browser (IndexedDB via Unity PlayerPrefs) every 2 minutes. Clearing site data resets progress. Settings → Language switches between all 17 desktop languages.

Music tracks that have an intro and a loop now play the intro to its end, then the loop. Before, the loop started about 0.5–1 s after the intro began, so both tracks played at the same time and the music sounded doubled. On WebGL a clip's audio is decoded when it is first needed (the long loop clips take about 1 s), `AudioClip.samples` and `frequency` read 0 until then, and the scheduled `AudioSource.PlayScheduled` start is ignored. The patched `MusicManager.StartMusic` now loads the intro and loop clips with `AudioClip.LoadAudioData()`. It waits until the intro clip is loaded, plays the intro, waits until the end of the intro in real time (from `samples / frequency`; `Time.unscaledTime` does not track real time in this build, so it uses `Time.realtimeSinceStartup`), then starts the loop with `Play()`. The loop clip loads in the background while the intro plays. If the track changes or stops during the intro, the wait is cancelled. Every start path uses this code: `MusicManager.StartMusic` is patched to `Patches.StartMusicManager`, and the two inline start copies in `MusicManager` (`OnTicketUnlocked` for a Final Chance unlock, and the `OnGameSceneLoaded` handler) call `MusicPlayer.DoStartMusic`, which is patched to `Patches.StartTrackFixed`. If the intro clip cannot be loaded, the intro plays alone and the loop does not start.

Every scene change (Play, Main Menu, a new challenge or a prestige) shows a short animated loading cover (logo, spinner, "Loading…") while the WebGL scene loads. The browser cannot draw game frames while a WebGL scene loads (about 1.4 s on the test PC, up to 3 s on slower PCs), so the cover is a page element that keeps moving during the wait. It fades in at the end of the in-game scene fade and hides when the new scene is ready.

Main loop works: buy a ticket, open it, scratch the coating away, cash out, and keep progress after reload. The pause menu, settings (gameplay, graphics, audio, save data), the wrist protection popup, the prestige tree with its upgrade info panel, the Challenges tab with its side info panel, and the save export/import popups open and work as in the desktop game. Night market and badge collection are restored too (all scene references are present), but they open only after the normal in-game unlocks, so they were not opened in the browser test.

The `ChallengeInfoPanel`, `LoanGroup` and `PlayerCashOut` scene components also lost their serialized fields in the export. Their fields (labels, lock icon, localized strings, pay-off button, jackpot and total-bankruptcy popups) are now restored in `Game.unity`. The challenge side panel was checked in the browser (locked challenges show their lock icon and unlock reason); the loan panel and jackpot popups were not reached in the browser test.

All 17 languages of the desktop game are included (English, Simplified Chinese, Traditional Chinese, Czech, Dutch, French, German, Japanese, Korean, Polish, Brazilian Portuguese, Romanian, Russian, Spanish, Turkish, Ukrainian, Vietnamese). The language starts from the system or saved locale, switches with the arrows in Settings, and is kept after reload. Some labels in the side panel refresh a moment after a fast series of language changes. English strings are used when a key is missing in another language.

The main menu logo now uses the default logo sprite and is visible; previously a localized-logo event hid it because the localized logo sprites are not in the WebGL bundles. The pause menu has a `Logo` object, but it is inactive in the original scene as well, so no logo is shown there.

Known limits in the browser build:

- Save export/import needs the Unity cloud service and a network connection. Without it the popup opens and shows "Failed to upload save" or "Failed to import save data".
- Restore progress and Deleted saves stay hidden in the browser because they need the Steam client. The Export save / Import save popup titles are plain English labels because the localization table has no entries for them.
- The browser console has no null-reference errors and no "Duplicate asset name" messages on load or during play. The duplicate messages were fixed by importing the PNG files as plain textures, since every sprite is loaded from its extracted Sprite `.asset` file; the PNG-generated sprites are no longer created. Only two Steamworks init errors from the WebGL build remain. Exporting a save without a network connection logs the caught upload error in the console and shows "Failed to upload save" in the popup.
- Late-game paths were run in the browser with prepared saves: taking a loan, unlocking and starting a challenge, cashing a jackpot, The Machine panel (buying an upgrade and feeding a soul), Super Two Win (win and loss) and the ending sequence up to its final screen. The restored scene fields of `EndingManager`, `TheMachine` and `SuperJackpotManager` work in these paths. Their sound clips and colours, and the ending cursor and scratch-slot values, are still best-effort guesses and were not compared with the desktop game. Night market and badge collection still open only after the normal in-game unlocks, so they were not opened in the browser test.

Cash-out works repeatedly in one session (tested with 10 Day Job tickets, no console errors). Reaching the $3 goal shows the "Unlocked" popup for the Trash Can. The $10 goal puts the Act 1 Catalog item on the table and unlocks the Two Win ticket.

## Files

- `index.html`, `style.css`, `app.js` — page shell, loading screen, scene loading cover (`#sceneLoader`), help dialog and fullscreen button.
- `TemplateData/` — page icons/logo and style assets.
- `Build/` — Unity WebGL output (`Scritchy Scratchy.loader.js`, `.data`, `.framework.js`, `.wasm`) and `.br` Brotli sidecars of the `.data`, `.framework.js` and `.wasm` files. `serve.ts` sends a `.br` file with `Content-Encoding: br` when the browser accepts Brotli; this cuts the download from about 200 MB to about 58 MB. After replacing build files, regenerate the sidecars: `brotli -q 11 -f -o "<file>.br" "<file>"`.
- `StreamingAssets/` — Unity StreamingAssets: the WebGL Addressables catalog and bundles (`aa/`) and the Unity Services configuration. The player loads these over HTTP at runtime.
- `serve.ts` — small static file server with the correct `.wasm` / `.js` headers and Brotli sidecar support.

## Rebuild from source

The Unity project is in `../unity-project` (Unity **6000.0.83f1** with the WebGL Build Support module). Open it once in Unity so the `Library` folder exists, then build with `BuildWebGL.Build`, either from the Unity menu or from a terminal:

```sh
"C:/Users/JWT05/UnityEditors/6000.0.83f1/Editor/Unity.exe" -batchmode -nographics -quit \
  -projectPath "<path to ScritchyScratchy_FullUnityProject>" \
  -executeMethod BuildWebGL.Build -logFile build.log
```

Unity writes `Builds/WebGL/Build/WebGL.*` inside the project. Copy those four files into this `Build/` folder renamed to `Scritchy Scratchy.*`:

- `WebGL.loader.js` → `Scritchy Scratchy.loader.js`
- `WebGL.data` → `Scritchy Scratchy.data`
- `WebGL.framework.js` → `Scritchy Scratchy.framework.js`
- `WebGL.wasm` → `Scritchy Scratchy.wasm`

Copy the whole `Builds/WebGL/StreamingAssets` folder into `ScritchyScratchy_FullWeb/StreamingAssets` too.

Increase `cacheBust` in `app.js` after replacing build files so browsers fetch the new version, and regenerate the `.br` sidecars as noted under Files.

Pages hooks for the loading cover: the patched `SceneTransitionManager.LoadScene` and `OnSceneLoaded` call `SS_ShowLoader(delay)` and `SS_HideLoader()` from `Assets/Plugins/WebGL/ScritchyWeb.jslib` (Unity WebGL JS plugin). Those functions call `window.__ssSceneLoaderShow` and `window.__ssSceneLoaderHide` defined in `app.js`. Keep `ScritchyWeb.jslib` in `Assets/Plugins/WebGL` with its `.meta` file, or the player build fails to link `Patches.SS_ShowLoader` / `Patches.SS_HideLoader`.

Keep the plugin files in `Assets/Plugins` as they are in the project. `Unity.Purchasing*.dll`, `Unity.Services.*.dll`, `Unity.VisualScripting.Core.dll`, `Unity.2D.*.Runtime.dll` and `unity-websocket-sharp.dll` are placeholder stub assemblies with empty method bodies. Their static constructors and `[RuntimeInitializeOnLoadMethod]` methods were changed from `throw null` to a plain return, so they do not throw at startup. If you replace them with the original stubs (or real packages), make those startup methods no-ops again or the null-reference errors return. The restored scene fields (`Game.unity`, `Persistent.unity`, `Main Menu.unity`) and `Assets/Bootstrap/FullGameBootstrap.cs` are saved in the project itself.

Addressables content is not rebuilt by the player build (`DoNotBuildWithPlayer`). Build it for WebGL before the player build with the editor script `Assets/Editor/BuildAddressablesWebGL.cs`. It writes the WebGL catalog and bundles to `Library/com.unity.addressables/aa/WebGL`; the player build then copies that output into `StreamingAssets/aa`. Do not copy it into `Assets/StreamingAssets/aa` yourself, because the player build fails when both are present:

```sh
"C:/Users/JWT05/UnityEditors/6000.0.83f1/Editor/Unity.exe" -batchmode -nographics -quit -buildTarget WebGL \
  -projectPath "<path to ScritchyScratchy_FullUnityProject>" \
  -executeMethod BuildAddressablesWebGL.Build -logFile addr.log
```

Then run `BuildWebGL.Build` as shown above.
