# Hermit's Mod Doctor v0.2.0 validation

Validation date: 2026-06-25

## Build inputs

- User-supplied `sts2.dll`
- User-supplied `0Harmony.dll`
- .NET SDK 9.0.315
- Godot.NET.Sdk 4.5.1
- Target framework: `net9.0`

## Release build

```text
Build succeeded.
0 Warning(s)
0 Error(s)
```

The project was built against the supplied game and Harmony assemblies rather than placeholder API definitions.

## Automated smoke tests

Passed:

- Embedded English localization resource is present and loadable.
- Embedded Simplified Chinese localization resource is present and loadable.
- English and Chinese catalogs contain matching key sets.
- Manual language switching returns localized diagnostic titles.
- A disabled installed mod with a missing required dependency is classified as `Error`.
- A loaded mod with a missing required dependency is classified as `Critical`.
- Plain-text reports contain localized cause and impact sections.
- Markdown reports contain localized structured explanations and collapsible technical evidence.
- Harmony target names are humanized and omit raw parameter lists in the default presentation.
- Raw Harmony method/patch names remain available as technical data.
- The generated no-mod launcher supports `WaitForPid` for direct restart from the in-game button.
- The embedded bisection helper supports `WaitForPid` before moving mod folders.
- PowerShell parsed both generated scripts successfully with `[scriptblock]::Create(...)`.
- ZIP structure, manifest JSON, localization JSON, and project XML validation passed.

## Manual in-game verification still required

The container cannot launch the full Steam/Godot game process. The following require an actual game session:

1. F8 opens and closes the window.
2. Harmony table selection populates the explanation panel.
3. Low-risk Harmony rows are hidden until the toggle is enabled.
4. Language changes redraw all tabs and queue a fresh scan.
5. Confirmation dialogs appear before no-mod restart and bisection.
6. Direct Windows restart launches the helper, closes the current game, and relaunches with `--nomods`.
7. Direct bisection launches PowerShell, waits for the current game process, and begins the first test.

## Release DLL

The final SHA-256 is recorded after packaging in the delivery response.
