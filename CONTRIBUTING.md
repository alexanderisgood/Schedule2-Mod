# Contributing to Schedule 2

## 1. Getting started

Clone the repository or download the GitHub source archive. All artwork is stored directly in Git, including the prebuilt Windows asset bundle.

```bash
git clone https://github.com/alexanderisgood/Schedule2-Mod.git
cd Schedule2-Mod
```

The public source includes the Unity project, Blender sources, exports, textures and generation scripts. Keep temporary Unity files, Blender backups, Python caches and .NET build outputs out of commits.

## 2. Making changes

Base your branch on `main` and keep each pull request focused on one change. Run the checks below before submitting.

## 3. Architecture Rules & Module Isolation

1. **Zero Cross-Module Edit Collisions:**
   - All runtime features implement `Schedule2.ISchedule2Module` (`Order`, `Initialize()`, `OnPreLoad()`, `OnLoadComplete()`, `OnPreSceneChange()`).
   - `Schedule2Mod` auto-discovers concrete `ISchedule2Module` types via reflection at startup — **do not** register features by editing `Schedule2Mod.cs` for every subsystem.
2. **Keep Domain Logic Pure C#:**
   - Put economy formulas, clinic memory, and minigame state machines in `src/Schedule2.Core/` with **no** `UnityEngine`, `MelonLoader`, or `S1API` references.
   - This keeps `dotnet test` fast and runnable headless on macOS and Linux CI without *Schedule I* installed.
3. **S1API.Forked 3.2.5 Conventions:**
   - Override `public override bool IsSupplier => true;` on `DrVanceNPC` (never call obsolete `EnsureSupplier()`).
   - Register presentation profiles with explicit `ownerId = "schedule2"`.
   - Use `S1API.Law.LawController.ChangeIntensity(float)` directly (never touch `.Internal`).
   - Do not instantiate `S1API.Doors.DoorController` on mod-created GameObjects; use `InteractionPrompt.CreateBuilder`.

---

## 4. Pull Request & Testing Checklist

Before opening a PR targeting `main`:

1. Run the full restore, build, and test checks locally:
   ```bash
   dotnet restore Schedule2.sln
   dotnet build Schedule2.sln --configuration Release --no-restore
   dotnet test Schedule2.sln --configuration Release --no-build --verbosity normal
   ```
2. If you added or modified assets under `assets/`, run:
   ```bash
   python3 assets/textures/generate_textures.py
   blender -b --factory-startup --python assets/blender/scripts/verify_assets.py
   ```
3. Ensure `git status` contains no untracked Unity `Library/` folders, `.blend1` backups, or `bin/`/`obj/` outputs.
4. Keep PRs focused on your feature branch and verify GitHub Actions (`Build and Test`) turns green before merging.

## 5. Rebuilding the Windows AssetBundle

*Schedule I* v0.4.7f12 uses Unity `2022.3.62f2`. Open `assets/unity` with that editor and its Windows Build Support module installed. Choose **Schedule2 → Build AssetBundle (Win64)**, or run the editor in batch mode from the repository root.

```bash
Unity -batchmode -nographics -quit -projectPath "$PWD/assets/unity" \
  -buildTarget Win64 -executeMethod Schedule2.Editor.BuildAssetBundles.BuildAll
```

The builder copies the bundle to `src/Schedule2/Resources/schedule2.bundle`. Build the .NET solution again to embed the new bundle in `Schedule2.dll`.
