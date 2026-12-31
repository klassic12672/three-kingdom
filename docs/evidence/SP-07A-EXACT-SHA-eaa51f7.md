# SP-07A verification — standing army organization

**SP-07A accepted.** Hosted verification finished on 2026-12-31 UTC. The [first workstream](../plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07a-standing-army-organization) meets criterion 1. SP-07 and M2 remain active, with six SP-07 criteria open.

| Revision | Identity |
|---|---|
| Implementation | [`eaa51f7609133eb26cf263e035b58e17533ff91d`](https://github.com/klassic12672/three-kingdom/commit/eaa51f7609133eb26cf263e035b58e17533ff91d) |
| Parent | `33aa0b971919e63a6dd7ffdd6df765005a23f416` |
| Tree | `b1d34674e47ba17408575c3d79ecf9ba1bc7437f` |
| SHA-256 of `git diff --binary eaa51f7^ eaa51f7` | `866854a84e0637ea8f151a04f94f932499fdcdff4c9bb34b7746cfb79dffaf78` |
| Push to `main` | [CI run 52910508016](https://github.com/klassic12672/three-kingdom/actions/runs/52910508016), attempt 1, 05:43:11–05:49:39 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [standing army register](../ARMIES.md) binds three levels of identity to a geographic force and its original garrison. Its unit manpower must total the standing strength already on the map.

| Gate | Evidence |
|---|---|
| Structure | [Decision cases](../../tests/Simulation.Core.Tests/ArmyOrganizationDecisionTests.cs) cover exact capacity, empty and oversized groups, owners, repeated generals, overlapping equipment and unit IDs, provenance, interchangeable input order and malformed states. |
| Organization | A transfer requires an open slot and at least two units in its source. A full exchange changes both assignments together. Competing orders leave one revision and move each item with its unit. |
| Command | [Integration cases](../../tests/Simulation.Core.Tests/ArmyOrganizationIntegrationTests.cs) exercise a coup, defection, incapacitation, recovery, death, mobilization, allied withdrawal, battle and capture. A commitment at an earlier priority blocks the order even when both share a day. |
| Readiness | [Private reports](../../tests/Game.Application.Tests/ArmyOrganizationQueryTests.cs) recheck the controlled character and command. Supply, marching, casualties among commanders, equipment, primary ammunition, training and fatigue affect the report. The report does not grant battle strength. |
| Persistence | [Save cases](../../tests/Simulation.Core.Tests/ArmyOrganizationSaveTests.cs) exercise a real schema-43 source, pending orders, 260 exchanges beyond both diagnostic windows, changed rosters or instructions, campaign captivity after diagnostic eviction and backup recovery. |

### Criterion 1. Command limits and identity

The tests reject a fourth general, a seventh unit in any contingent, and a nineteenth unit even when the standing force has the expected manpower. Each of 20 full benchmark armies has three distinct generals and 18 persistent units. Every recorded exchange preserves the inventory sorted by unit ID, including experience, service, formations, equipment and ammunition.

Two full rosters also entered an existing campaign engagement with 1,495 standing attackers and 1,000 standing defenders. Twenty and ten paid levies brought field strength to 1,515 and 1,010. Local acceptance added 500 to defense. The actual campaign outcome charged the two attacking and three defending levy deaths once. Both standing rosters retained their original unit data. The defeated commander lost access and the ruler saw the unavailable command. This establishes the standing-force and levy accounting boundary. The future unit-level battle result remains open.

### Compatibility

The [exact schema-43 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-43-sp06f-history-backed.json) has 31,206 bytes with SHA-256 `7c0ea78557fd62a6904cc17995f9fd0afa914d39c543259264c3555efa5c21bd`. The parent saved a standing garrison, ten active levies and a pending resupply. Schema 44 adds an empty organization register. The resupply consumes seven stores once and leaves 70 field tenths. The subsequent fiscal digest reproduces `46cf18edb649c3208ff4d16ece558afe406515e46f5600cd97bd31de9d70fecf`.

Before changing expected values, a separate run projected the ten-year soak, council, relationship, diplomacy, intelligence, crisis, war, population, two economic, civil administration, construction, progression and levy workloads back to schema 43. All fourteen projections matched the earlier assertions. The 52-week economic projection reproduced `79487ddb828b660cb6ae76b5c1ffe22f4c07f6d4e8e9bf783935a7a7b8bf504c`.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release`, `git diff --check` and `git lfs fsck`. The focused selection passed 1,831 cases. There are 97 new simulation tests and 13 application tests. The same 61 implementation files were checked before and after the gates. Local suite runs and export used `DOTNET_PROCESSOR_COUNT=6` to limit competing .NET work on the development Mac. The test cases and thresholds were unchanged.

## Local performance and replay

The [six-turn workload](../../tests/Game.Application.Tests/ArmyOrganizationPerformanceTests.cs) covers 1,160 economic localities, 1,000 characters, 20 factions, 60 generals and 360 standing units. Each run resolves 120 exchanges and 120 competing orders. Reversing roster and submission order yields the asserted checksum `26d834424fa14bb83e888e6cb3e05a5918590a013da19358f3456dd54c306eb3` on each platform. After loading the forward run, all 20 reports match and a further 20 exchanges reproduce the same state on both copies. The read columns are maxima across 20 reports per turn.

The separate local measurements below used the default processor count.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~ArmyOrganizationPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Fresh read (ms) | Cached read (ms) |
|---|---|---:|---:|---:|---:|
| Forward | 1 | 40 | 70.775 | 3.555 | 0.117 |
| Forward | 2 | 40 | 34.676 | 0.099 | 0.038 |
| Forward | 3 | 40 | 32.435 | 0.081 | 0.044 |
| Forward | 4 | 40 | 40.869 | 0.074 | 0.017 |
| Forward | 5 | 40 | 41.952 | 1.517 | 4.126 |
| Forward | 6 | 40 | 44.385 | 0.131 | 0.077 |
| Reversed | 1 | 40 | 28.986 | 1.563 | 0.026 |
| Reversed | 2 | 40 | 32.139 | 1.248 | 0.022 |
| Reversed | 3 | 40 | 29.182 | 0.154 | 0.023 |
| Reversed | 4 | 40 | 35.087 | 0.073 | 0.015 |
| Reversed | 5 | 40 | 28.271 | 0.057 | 0.012 |
| Reversed | 6 | 40 | 35.533 | 0.073 | 0.034 |

The six-turn workload round-tripped through a 143,819-byte compressed save in 753.396 ms for `SaveAtomic` and 470.883 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Fresh and cached reads stayed below 50 ms.

### Separate war timing

The existing [ten-engagement war test](../../tests/Game.Application.Tests/WarPerformanceTests.cs) uses the previous aggregate forces without levies or detailed rosters. The comparison used Release builds on the same machine and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~WarPerformanceTests` with detailed console output. The prior [SP-06E report](SP-06E-EXACT-SHA-0deb2c1.md#separate-war-timing) records two time overruns under concurrent load. The isolated samples here cover only the resolution turn in milliseconds.

| Revision | Forward | Reversed |
|---|---:|---:|
| SP-07A | 485.217 | 275.274 |
| SP-06F parent | 483.023 | 408.067 |
| SP-07A repeat | 489.489 | 479.620 |

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-07A | 3,818.370 | 1,860.226 |
| SP-06F parent | 4,150.662 | 2,058.059 |
| SP-07A repeat | 3,631.648 | 1,865.603 |

Of these three samples, 0 saves and 0 loads exceeded five seconds. All three functional checks and expected checksums passed. The [previous SP-06F measurements](SP-06F-EXACT-SHA-3480f60.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163806561054](https://github.com/klassic12672/three-kingdom/actions/runs/52910508016/job/163806561054) | macOS 15.8.3 arm64, `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Windows job 163806560682](https://github.com/klassic12672/three-kingdom/actions/runs/52910508016/job/163806560682) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each successful native export at `eaa51f7` ran **2,611 Release tests** once across Simulation.Core (2,322), Game.Content (99), Game.Application (155) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `efa014595767f9d35bacd0293dd54671447aa82703aae182b42354a35b481fb1` and manifest SHA-256 was `fedeaf6a311603354b1ba1b353730215d7652c7831c94df2ca5f82ebc3ee233b`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52910508016/artifacts/18307827360) | 18307827360 | 207 | 86,705,505 | `a0d19d5b031ffc72d7020a00359b76874abdd40929571752c0adb0a2a5932f22` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52910508016/artifacts/18307822576) | 18307822576 | 203 | 92,502,825 | `61ffd492d2def4b2ab510c95547eda56bf744761857d5948f89b65c651cd383c` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `9f67b1f36285697ba8d69ac65f1adaa01f42ac7f7f301cb69611797aa40cceee` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `bace193ac1fa75f8c8984dceb588500b76f81174e4abd717416e7c97276ac99a` | `e6d29bb93561a9aee405a835d22f565b1cffc718e96926311b47f71eb51972b1` |
| `Game.Application.dll` | `7a47d81aee703921c32997d96f9c50a90a58b169e9a469ac53b6f4d821d39cdf` | `3aa4ad882171254d50c9577cb938253d5ca88086eb3f956554fdcbf71fabb5b0` |
| `Game.Content.dll` | `7afa8bbe75654c0513c425308cc66fbb12a5a4b4e7e12cf90ada5d4e4f2f9698` | `da2bcf0286c7e47cab2268144fc26b91f4861bfb2f1cad462ee9503a70eb629e` |
| Godot PCK | `a632149b4025f70b61797ed80b3ef73d652ce4c36de9ff6fc79fa77c3a6dfdcc` | `aafc21fef260112fca8772d78be587a5c61a43e0aff3062a097d5bd278cbdf0c` |
| Build manifest | `fedeaf6a311603354b1ba1b353730215d7652c7831c94df2ca5f82ebc3ee233b` | `663b3c2e27c269acf1168346351cf94994dfa13091720639cb49fee31f84c59e` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the army register, army, contingent, unit, equipment, ammunition, transport, readiness, assignment, event and schema 43→44 migration. Both content assemblies included the catalog loader. Application assemblies contained the army organization query, private view and contingent summary, alongside earlier levy and economy queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The simulation tests use fictional forces. The next workstream addresses general-specific recruitment access. Dedicated player controls, historical 191 assignments, automatic command succession, recruitment, equipment consumption, operational army logistics and tactical participation remain open. These results do not establish reference-machine performance, physical Windows playtesting or production signing. The [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) gates still apply.
