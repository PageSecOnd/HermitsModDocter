# Hermit's Mod Doctor

A code-only, non-gameplay Slay the Spire 2 diagnostic mod. Press **F8** at any time, or run `moddoctor` in the developer console.

## Included in v0.1.0

- Scans current loaded mods through the game's `ModManager` using a compatibility-oriented reflection layer.
- Scans local `mods/`, Steam Workshop content for app `2868840`, and optional extra roots.
- Validates manifest JSON, IDs, versions, declared DLL/PCK files, nesting, game minimum versions, dependencies, and dependency versions.
- Detects duplicate mod IDs and same-named DLL collisions; hashes active DLLs to distinguish identical copies from conflicting builds.
- Audits Harmony shared targets and raises severity only for higher-risk combinations such as multiple transpilers or multiple prefixes capable of skipping the original.
- Reads the tail of the latest `godot.log` and captures live Godot/.NET errors for the current session.
- Scores likely log suspects using mod IDs, display names, assembly names, and folder names. Scores are evidence, not proof.
- Records unhandled .NET exceptions and detects likely unclean prior shutdowns.
- Exports Markdown, JSON, and plain-text summaries with personal-path redaction enabled by default.
- Generates a `--nomods` launcher and a dependency-aware local-mod bisection PowerShell helper.
- Optional ModConfig integration through reflection. ModConfig is not required.
- English and Simplified Chinese UI, with all runtime data stored outside the mod folder.

## Installation

Build output requires only:

```text
Slay the Spire 2/mods/HermitsModDoctor/
├── HermitsModDoctor.dll
└── HermitsModDoctor.json
```

No PCK and no BaseLib dependency are required.

## Build

1. Install the .NET 9 SDK and Godot .NET SDK used by the current STS2 mod template.
2. Copy `local.props.template` to `local.props`.
3. Change `Sts2Dir` to your game installation.
4. Build:

```powershell
dotnet build -c Release
```

The project copies its DLL and manifest into `mods/HermitsModDoctor/` after a successful build.

## Optional extra scan roots

After the first launch, edit:

```text
%APPDATA%/SlayTheSpire2/HermitsModDoctor/settings.json
```

Add absolute paths under `ExtraModRoots` to scan mod folders managed outside the game and Workshop directories.

## Commands

```text
moddoctor open
moddoctor scan
moddoctor export
moddoctor tools
moddoctor clear
```

## Recovery tools

The in-game **Recovery tools** button writes files under:

```text
%APPDATA%/SlayTheSpire2/HermitsModDoctor/tools/
```

- `Start-STS2-NoMods.ps1` launches the game with `--nomods`.
- `ModDoctor.Bisect.ps1` moves local mod folders between `mods` and `mods.__moddoctor_disabled`.
- The bisection helper never changes Steam Workshop subscriptions.

Close the game before every bisection command:

```powershell
powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 start
powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 bad
powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 good
powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 status
powershell -ExecutionPolicy Bypass -File .\ModDoctor.Bisect.ps1 restore
```

`bad` means the original failure still occurred. `good` means it did not occur.

## Important limitations

- A running mod cannot be safely unloaded from inside the game. File-moving tools affect the next launch only.
- Removing a content mod during an important run can invalidate that run. Back up saves first.
- Harmony collision scoring cannot prove incompatibility. Multiple ordinary postfixes are intentionally informational.
- Log attribution is heuristic. The first mod-owned stack frame is usually more useful than the final exception line.
- Binary isolation can miss failures that require interactions between mods split into different halves.
- Workshop mods must be disabled through Steam or tested in a controlled local copy.
- Mod Doctor cannot intercept a failure that occurs before its own initializer runs. It can still analyze the previous `godot.log` on the next successful launch.

## User data

Settings, reports, crash markers, and generated tools are stored in the game's Godot user-data directory under `HermitsModDoctor/`.

## Verified build

The v0.1.0 release was compiled against current user-supplied `sts2.dll` and `0Harmony.dll` with .NET 9 / Godot.NET.Sdk 4.5.1. The build completed with zero warnings and zero errors. Core scanner, log-attribution, report, embedded-tool, Harmony collision, and PowerShell parser smoke tests passed. See `VALIDATION.md` for the exact test record and checksum.

## In-game test matrix

1. Launch with only Mod Doctor enabled; verify the startup scan completes and F8 opens/closes the window.
2. Install ModConfig and change every mirrored setting from both UIs; restart and verify persistence.
3. Place a malformed single JSON beside a test DLL; verify `INVALID_MANIFEST_JSON` appears.
4. Duplicate a test mod ID in a second folder; verify `DUPLICATE_MOD_ID` appears.
5. Declare a missing dependency; verify installed-vs-loaded states are distinguished.
6. Trigger a controlled logged exception; verify the specific signature is reported without a duplicate generic exception.
7. Export a report and verify personal paths are redacted.
8. Generate recovery tools; test `status`, `start`, `good`, `bad`, final-candidate confirmation, and `restore` on disposable test folders.
9. Test with a real Workshop subscription and confirm its manifest is discovered from app `2868840`.
10. Test a clean shutdown and a forced termination to verify session-marker behavior.
