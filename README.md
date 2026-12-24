# Scritchy Scratchy — WebGL rebuild sources (private)

Tooling and source fragments used to rebuild the full desktop game **Scritchy Scratchy v1.2.98d** as a WebGL build.

Game assets, scenes, binaries and the game assembly are **not** in this repository. They belong to Lunch Money Games / Funday Games. Keep this repository private.

## Contents

- `game_patch/` — `ScritchyPatches.cs` (runtime helpers compiled into `ScritchyPatches.dll`), `PatchGame.cs` (Mono.Cecil patcher for `ScritchyGame.dll`) and `apply_patch.ps1` (compiles and applies the patches).
- `unity/` — `FullGameBootstrap.cs` (localization seeding at startup), `BuildWebGL.cs` and `BuildAddressablesWebGL.cs` (editor build entry points).
- `scripts/` — Bun/TypeScript scripts that restore lost serialized fields in `Game.unity` (`fix_scenes.ts`, `fix_scenes2.ts`, `fix_scenes3.ts`, `fix_scenes4.ts`) and scan scenes/prefabs for hollow components (`hollowall2.ts`).

## Build notes

1. Run `game_patch/apply_patch.ps1` against the Unity project to produce the patched `Assets/Plugins/ScritchyGame.dll` and `ScritchyPatches.dll`.
2. Run `scripts/fix_scenes4.ts` (and the earlier `fix_scenes*.ts`) on the project copy of `Assets/Scenes/Game.unity`.
3. Build Addressables for WebGL with `BuildAddressablesWebGL.Build`, then the player with `BuildWebGL.Build` (Unity 6000.0.83f1).
4. Copy `Builds/WebGL/Build/WebGL.*` and `Builds/WebGL/StreamingAssets` into the web folder, and raise `cacheBust` in `app.js`.

The full build and setup notes are in the web folder's `README.md` (not part of this repository).
