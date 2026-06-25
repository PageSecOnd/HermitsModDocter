# Validation status — v0.1.0

Validated on 2026-06-25 against the user-supplied game assemblies:

- `sts2.dll`
  - Assembly version: `0.1.0.0`
  - References `GodotSharp 4.5.1.0`
  - References `0Harmony 2.4.2.0`
- `0Harmony.dll`
  - Assembly version: `2.4.2.0`

## Real build

The exact project was compiled with:

- .NET SDK `9.0.315`
- MSBuild `17.14.43`
- Godot.NET.Sdk `4.5.1`
- Configuration: `Release`

Result:

```text
Build succeeded.
0 Warning(s)
0 Error(s)
```

The post-build copy target produced the expected two-file mod directory, and the copied DLL was byte-identical to the compiler output.

Final DLL SHA-256:

```text
69a84e302cfa40bf298e37cf019213023be650f5f85053a95cc000bf1122ddfe
```

## Assembly checks

- Output assembly version is `0.1.0.0`, matching manifest `v0.1.0`.
- `ModEntry` contains `MegaCrit.Sts2.Core.Modding.ModInitializerAttribute("Initialize")`.
- `ModDoctorCommand` derives from the current `AbstractConsoleCmd` in the supplied `sts2.dll`.
- `DoctorRoot` derives from `Godot.Node`.
- The output references the supplied STS2/Harmony API versions and `GodotSharp 4.5.1.0`.
- `HermitsModDoctor.Tools.ModDoctor.Bisect.ps1` is embedded in the DLL.

## Executed smoke tests

All passed:

- Semantic-version parsing and normalization.
- Manifest discovery and validation on disposable test directories.
- Detection of malformed JSON.
- Detection of duplicate Mod IDs.
- Detection of declared-but-missing DLLs.
- Detection of missing dependencies.
- Detection of minimum-game-version mismatches.
- Recognition of `ReflectionTypeLoadException` and missing-assembly log signatures.
- Probabilistic attribution of a synthetic error block to the matching Mod ID/assembly.
- Plain-text diagnostic report generation.
- Embedded bisection script extraction and game-path replacement.
- Harmony scan with no patches.
- Harmony scan with two independently owned boolean prefixes on one target; correctly reported `HARMONY_HIGH_RISK_COLLISION`.
- PowerShell parser validation of `ModDoctor.Bisect.ps1` using PowerShell 7.6.2.
- Manifest JSON parsing.
- Source and install ZIP integrity.

## Fixes found by real compilation

- Changed unsupported `LangVersion` value `14` to `latest`.
- Disambiguated `Godot.Logger` from the game's logging `Logger`.
- Disambiguated `Godot.Environment` / `System.Environment`.
- Disambiguated `Godot.FileAccess` / `System.IO.FileAccess`.
- Disambiguated the game's `ModDependency` from Mod Doctor's diagnostic model.
- Adapted `CheckButton.Toggled` to the actual Godot delegate type.
- Synchronized assembly/file version with manifest version.

## Remaining boundary

The code has been compiled and its non-visual core executed against the supplied assemblies. A complete in-game validation still requires launching the actual Godot game process to exercise rendering, input, Steam Workshop paths, and real startup order. No claim is made that the game itself was launched in this container.
