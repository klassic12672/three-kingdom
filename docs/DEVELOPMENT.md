# Development Environment

## Pinned tools

| Tool | Required version |
|---|---|
| Godot .NET editor | `4.6.1.stable.mono.official.14d19694e` |
| Godot .NET export templates | `4.6.1.stable.mono` |
| .NET SDK | `10.0.301` |
| Git LFS | `3.7.1` or newer |

The SDK is pinned by [`global.json`](../global.json). Engine and template versions are recorded in [`build/toolchain.json`](../build/toolchain.json). The preflight scripts reject a different SDK, engine, or template version with an actionable message. Install the .NET-enabled Godot editor and its matching templates from the [Godot download archive](https://godotengine.org/download/archive/4.6.1-stable/), and install the SDK from the [.NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0).

The documented editor is Visual Studio Code with the recommendations in [`.vscode/extensions.json`](../.vscode/extensions.json). A paid IDE is not required. The shared settings intentionally contain no machine-local editor path; configure such a path in VS Code user settings if the extension cannot discover Godot.

On macOS, install Xcode command-line tools and accept the Xcode license. On Windows, put PowerShell 7 (`pwsh`) on `PATH` for the scripts and repository tests. Install a current Windows 11 SDK for release signing with `signtool.exe`. Git LFS must be installed before checkout so binary objects are materialized.

## Repository layout

| Path | Purpose |
|---|---|
| `src/` | Pure simulation, application, content, and optional platform assemblies |
| `game/` | Godot project, presentation assembly, scenes, and imported game assets |
| `data/` | Authored data, schemas, localization, content manifest, and provenance registers |
| `tools/` | Headless content-pipeline, simulation/replay, and repository validation tools |
| `tests/` | Automated repository, architecture, simulation, save, and build-manifest tests |
| `scripts/` | Local/CI validation, build, export, smoke, signing, and packaging entry points |
| `build/` | Version and toolchain pins |
| `artifacts/` | Ignored exports, derived templates, packages, and manifests |

The Godot project needs its adjacent classic [`Game.Presentation.sln`](../game/Game.Presentation.sln) for .NET export. The repository-wide [`ThreeKingdom.slnx`](../ThreeKingdom.slnx) is the normal CLI and VS Code entry point.

## Individual commands

Choose the command for the check you need. For a full development build, run the native export followed by smoke as in the [quick start](../README.md#quick-start). Export already runs the Release test script and headless import. The test script builds the solution, including validation and locked restore.

### macOS and Unix shell

```bash
./scripts/preflight.sh --require-templates
./scripts/validate.sh
./scripts/build.sh Release
./scripts/test.sh Release
./scripts/import.sh
./scripts/export.sh macos development
./scripts/export.sh windows development
./scripts/smoke.sh macos
```

### Windows PowerShell

```powershell
./scripts/preflight.ps1 -RequireTemplates
./scripts/validate.ps1
./scripts/build.ps1 -Configuration Release
./scripts/test.ps1 -Configuration Release
./scripts/import.ps1
./scripts/export.ps1 -Platform windows -Flavor development
./scripts/smoke.ps1
```

### Development exports

The macOS export script derives an arm64-only template from the pinned Universal 2 template using `lipo`. The generated archive stays under `artifacts/`. The macOS development preset uses Xcode `codesign` with the ad-hoc identity `-`. Both export scripts check the architecture and verify the development bundle signature. This requires no certificate or Apple account. [Release signing and notarization](RELEASE.md) remain separate.

Open `artifacts/exports/macos-arm64-development/ThreeKingdom.app` directly in Finder or run `open artifacts/exports/macos-arm64-development/ThreeKingdom.app`. For an automated check, `./scripts/smoke.sh macos` runs the executable named by the exported app's `Info.plist` in place, without copying or re-signing it. Both platforms fail the smoke check if the native export is missing. Run the corresponding export command to create it.

For deterministic simulation soaks, replay/checksum comparison, and save inspection, use `Tools.Simulation` as described in the [simulation guide](SIMULATION.md). The standard test scripts run its golden checksum and save-compatibility suite on both CI platforms.

Content validation is part of every `validate`, `build`, and `test` invocation. Direct validation, normalization, report, and fixture commands are documented in the [content pipeline guide](CONTENT_PIPELINE.md); normalized outputs belong under ignored `artifacts/`.

The scripts resolve a symlinked Godot command to the real application-bundle executable so the editor can find its bundled `GodotSharp` assemblies. Set `GODOT_BIN` only when automatic discovery does not find the pinned editor. Set `GODOT_EXPORT_TEMPLATES_DIR` only for a nonstandard templates location; neither value belongs in source control.

## Dependency locks and clean checkout

Every project commits `packages.lock.json`. Normal restore uses `--locked-mode`; a dependency change requires an intentional `dotnet restore ThreeKingdom.slnx --use-lock-file --force-evaluate` followed by review of every lock-file change. Platform export restores use ignored intermediate lock files so an export cannot mutate the committed cross-platform locks.

For a clean-checkout verification:

1. Clone the repository with Git LFS installed.
2. Run `git lfs pull` and `git lfs fsck`.
3. Install only the pinned SDK, Godot editor, and matching templates.
4. Run the native development export and smoke commands from the [quick start](../README.md#quick-start).

Repository validation rejects broken local documentation links, missing required layout files, signing material in tracked paths, common machine-local absolute paths, missing LFS rules, malformed LFS pointers, and missing LFS objects. CI uses the same scripts.

Before the first commit exists, validation audits cached and nonignored untracked candidate files. For every working-tree LFS pointer it requires valid OID and size fields, verifies the object byte count, and recomputes SHA-256. History-dependent `git lfs fsck` begins once `HEAD` exists; the absence of `HEAD` alone is not a validation failure. This pre-HEAD mode establishes baseline readiness but is not clean-checkout or same-revision evidence.

## CI behavior

[`ci.yml`](../.github/workflows/ci.yml) runs on a macOS 15 arm64 runner and a Windows Server 2025 x64 runner. Each job checks out LFS objects, installs the pinned tools, and calls the native export script once. That script runs validation, locked restore, the Release build and test suite, and one explicit headless import before export. A separate smoke step launches the resulting build. Upload requires both steps to pass. The `-unsigned` artifact names identify development builds without release credentials, including the ad-hoc macOS app.

Build-manifest schema 2 records the canonical top-level pack checksum as `contentManifestChecksum` and the aggregate validated registry checksum as `contentRegistryChecksum`. Both must match the same source revision before an artifact can support acceptance evidence.

## Platform development policy

Under [ADR-0001](adr/0001-mac-first-development-deferred-physical-windows-verification.md), Apple Silicon macOS is the primary local development, interactive testing, visual-review, and profiling platform through M3. This does not make the project Mac-only: hosted Windows x64 validation, build, tests, import, export, automated smoke, manifests, and artifacts remain required for accepted revisions.

Hosted Windows smoke proves the automated build path, not physical hardware behavior. Before M4 closes or a public demo ships, record physical Windows x64 smoke, input/display, packaged-save, and representative-playtesting evidence. Keep OS-specific APIs isolated behind presentation or platform assemblies so simulation, application, content, and save behavior remains portable.

Production Developer ID signing/notarization, Authenticode, Steam, clean-install/update, and release-candidate validation are deferred from M0 to SP-15. They remain mandatory before public promotion.

## Character register checks

The Debug editor build and development exports include the [191 register](CHARACTERS.md#sp-04x1-character-register). After `./scripts/build.sh Debug` and `./scripts/import.sh`, run the two input checks on macOS.

```sh
GODOT_REAL="$(realpath "$(command -v godot)")"
"$GODOT_REAL" --headless --path game -- --check-characters --locale=ko-KR
"$GODOT_REAL" --headless --path game -- --check-characters --locale=en-US
```

Use `--character=character:year191/cao_cao` after the Godot argument separator to open a subject directly. `--character-scale=140` selects enlarged text for rendered checks. The smoke run opens the development register and reports `CHARACTER_INSPECTOR_READY`. Release exports omit the development pack. See [campaign staging](CONTENT_PIPELINE.md#sp-04x1-development-data).
