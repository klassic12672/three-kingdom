# SP-06E verification — family legacy and institutional research

**SP-06E accepted.** Hosted verification finished on 2026-12-31 UTC. The [fifth workstream](../plans/SP-06-population-economy-administration-technology.md#sp-06e-family-legacy-and-institutional-research) meets criteria 5 and 6 for the M2 simulation. SP-06 remains active. Recruitment and supply still need criterion 2.

| Revision | Identity |
|---|---|
| Implementation | [`0deb2c1dd44e9ebde516ec2149739c858cb0d025`](https://github.com/klassic12672/three-kingdom/commit/0deb2c1dd44e9ebde516ec2149739c858cb0d025) |
| Parent | `d5bd146fc5e1d5a4ce33576258f9b1136e8499b4` |
| Tree | `c8d5f001111001664a5d4e0941c05a788a38db95` |
| SHA-256 of `git diff --binary 0deb2c1^ 0deb2c1` | `0e9a0f705f46296bc478c84249004412546ac30f686ebc27ba450b421e37efc2` |
| Push to `main` | [CI run 52902933406](https://github.com/klassic12672/three-kingdom/actions/runs/52902933406), attempt 1, 04:40:12–04:46:18 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [rules](../PROGRESSION.md) separate the owner of a branch from the person directing a session. One valid study in a turn advances a node. A successful final session grants typed capabilities to the owner.

| Gate | Evidence |
|---|---|
| Data | [Content cases](../../tests/Game.Content.Tests/ProgressionContentTests.cs) exercise a fictional six-node [catalog](../../tests/Game.Content.Tests/Fixtures/Progression/catalog.json), 12 translated entries, the published v1 payload, ten grant kinds and valid and invalid overrides. A mod changes actual study time. A saved campaign requiring the mod rejects a missing manifest. |
| Decisions | [Domain cases](../../tests/Simulation.Core.Tests/ProgressionDecisionTests.cs) cover simultaneous orders, permission, a 1,024-node dependency chain, joins, chronology, invalid graphs, forged results and prior immutable reads. |
| Ownership | [Integration cases](../../tests/Simulation.Core.Tests/ProgressionIntegrationTests.cs) verify selected succession, coup ordering, military defection, occupation, bloc revolt, suppression and recognition using existing character and political systems. |
| Knowledge | [Private reports](../../tests/Game.Application.Tests/ProgressionQueryTests.cs) recheck player continuity, the live director, adulthood, custody, control and functioning institutions. An earlier view keeps its original values. |
| Persistence | [Save cases](../../tests/Simulation.Core.Tests/ProgressionSaveTests.cs) cover the historical input, pending study and construction, active grants, 312 sessions beyond the diagnostic windows, corrupted evidence, backup recovery and replay. |

### Criterion 5. Separate owner histories

Two families choosing the same archetype learn independently under identical rules. A household head outside the family cannot direct it. An eligible heir can finish the family’s study after a death. Altering the sparse condition history cannot move the director’s availability past a recorded succession death.

An executive change transfers authority over the existing faction branch. A departing commander acquires no copies of learned formations for the new faction. An independent bloc keeps its own study history and must establish access to a functioning institution under its new sponsor.

### Criterion 6. Typed unlocks

The tests exercise technology, institution, building, policy, doctrine, perk, tradition, formation, unit and equipment grants. Study requires every parent in the graph. At acceptance 250 the valley office stops operating. Its irrigation permission, a downstream policy and a doctrine become unavailable while an unrelated drill remains usable. When the office resumes, the original grants return without a new completion event.

New irrigation and market projects check the faction’s active permit when the branch teaches it. A bloc’s permit cannot admit a faction project. A delayed order can be valid when issued and cancel after the administrator leaves. When works and study open together, a saved order is rejected if the faction never held its permit during the cited revision. A valid order can also predate study activation. Repairs and previously admitted projects continue under the construction rules. Other grant types expose typed eligibility to future consumers.

### Compatibility

The [exact schema-41 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-41-sp06d-history-backed.json) has 34,229 bytes with SHA-256 `5a288b505278e8014909e7907ede593905794d1c8a2aa64951e7a4fd70badbc2`. The parent serialized an active canal project, three settlements and a pending market order. Schema 42 adds an empty register and one system registration. The pending order enters the queue once, the canal advances from 6 to 14 worker-days and the next settlement reproduces the parent’s `41254a76d1fe334532b16aac8e25eb6eb860350c795b3637f7988c1b845a3d3b` digest.

Before updating assertions, a separate run projected the ten-year soak, council, relationship, diplomatic, intelligence, crisis, war, population, two economic, civil administration and construction samples back to schema 41. All twelve matched the earlier expectations. The 52-week economic result projected to `89e7af5abb279d089acda3e715868c413bf6ec3f5ef93d5369dc361f480e6435`.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release`, `git diff --check` and `git lfs fsck`. The focused selection passed 1,598 cases on rerun. New tests cover 91 simulation, 25 content and 12 application cases.

## Local performance and replay

The [five-turn workload](../../tests/Game.Application.Tests/ProgressionPerformanceTests.cs) uses 1,160 economic sites, 1,000 characters, 200 families, 20 factions, 20 subfactions and 20 operating offices. Each ordering resolves 1,200 study orders and completes 960 nodes. Reversing catalog nodes, owners and submissions produces the same asserted checksum on each platform, `f1698ff4c502a4d4a63408c3dbb63efc988ea63a611fde4b4e3ca21ef611ba25`. After loading, each of 240 reports matches. Suspending one office affects the faction and bloc relying on it. Family research and another faction’s branch remain available.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~ProgressionPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | 1 | 240 | 76.307 | 0.160 |
| Forward | 2 | 240 | 67.175 | 0.009 |
| Forward | 3 | 240 | 48.793 | 0.008 |
| Forward | 4 | 240 | 45.272 | 0.010 |
| Forward | 5 | 240 | 51.679 | 0.007 |
| Reversed | 1 | 240 | 37.804 | 0.004 |
| Reversed | 2 | 240 | 58.448 | 0.004 |
| Reversed | 3 | 240 | 35.838 | 0.003 |
| Reversed | 4 | 240 | 38.615 | 0.005 |
| Reversed | 5 | 240 | 47.839 | 0.004 |

The five-turn workload round-tripped through a 124,557-byte compressed save in 884.957 ms for `SaveAtomic` and 541.063 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Cached reads stayed below 100 ms.

### Separate war timing

One initial focused run exceeded the existing three-second limit for resolving ten simultaneous conflicts. The forward turn took 3,092.057 ms. An immediate isolated repeat of `dotnet test tests/Game.Application.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~WarPerformanceTests` took 463.160 ms forward and 298.763 ms reversed for that step and matched the expected checksum. The same focused selection then passed unchanged. The measurement does not isolate the cause. The original budget remains in force.

The first local export invocation stopped before import when the same war step took 3,303.922 ms. The complete local retry used `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` to limit concurrent .NET work on a busy host. All test cases and time thresholds remained in force. The standalone Release gate had passed at the default processor count.

Additional isolated runs of the same war test used the default processor count and the same projects as the relationship comparison below. Times cover the resolution turn in milliseconds.

| Revision | Forward | Reversed |
|---|---:|---:|
| SP-06E | 644.742 | 326.257 |
| SP-06D parent | 745.197 | 299.716 |
| SP-06E repeat | 573.322 | 280.006 |

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06E | 5,155.718 | 2,647.202 |
| SP-06D parent | 5,843.560 | 2,798.377 |
| SP-06E repeat | 5,952.455 | 3,161.842 |

Of these three samples, 3 saves and 0 loads exceeded five seconds. All three functional checks and expected checksums passed. The [previous SP-06D measurements](SP-06D-EXACT-SHA-441de53.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed on retry |
| [Hosted Mac job 163781817449](https://github.com/klassic12672/three-kingdom/actions/runs/52902933406/job/163781817449) | macOS 15.8.3 arm64, `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Windows job 163781817730](https://github.com/klassic12672/three-kingdom/actions/runs/52902933406/job/163781817730) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each successful native export at `0deb2c1` ran **2,378 Release tests** once across Simulation.Core (2,117), Game.Content (99), Game.Application (127) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `011b513438913dd44756a2e7061382e2f93a585cce6cdeafea7d6f92905f7884` and manifest SHA-256 was `508a5cfd98e6eb260607f5cacecac311f5f746e60619953799d1e518b5565def`.

The local Mac import logged one Godot error after loading the editor layout, before manifest creation. The message was `EditorSettings not instantiated yet when getting setting "export/android/android_sdk_path".` A separate strict log check flagged it. Both repository scripts returned success, the export completed and the packaged application passed launch and both input checks without runtime errors. A separate repeat of `./scripts/import.sh` at the same revision completed without that diagnostic.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52902933406/artifacts/18304641219) | 18304641219 | 207 | 86,641,046 | `cd628813ec4ea61cd831062a490981d8d5704b0bf57cf99da83234fd14181ae2` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52902933406/artifacts/18303384924) | 18303384924 | 203 | 92,438,429 | `4fb5b683f43ddad01897ec00c85824be0a942de46dd26238ddfdaeb8ef844d33` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `f536486ed3774e50d86d3878a3a4912a9bb69b46fed1a1f00063919ab0464043` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `b807b9a1f455edc9503de014dfa70cb834fe4718228aafd552c750e63aa64d45` | `4553ec150c2bd4b6d84187e98e5ad27b6a85e3f351236f819c895902fad8c464` |
| `Game.Application.dll` | `e9335a503f011a2663c868922492808389c73603d9d515ee97c3f3f63f813673` | `b57a2b4c807b7f45241c6d21ec2247892fe8d7d01158681af8eda6918e4700c0` |
| `Game.Content.dll` | `4d0de9a92f749d1e7f4c9d3d1bbe586871ab6c98a858bd5191bb44063279aae8` | `fd215584e038e2c40c698e09ecfdbfdc4862510e149c14aaad952bee5194e741` |
| Godot PCK | `46063da664b2fae10f0a56844d1fd997875cba97413f1ba5fd623557729f9204` | `e76d980306351e7b0811b6154fc2a4012eb046dc7b89484bd0df5a22d21e6614` |
| Build manifest | `508a5cfd98e6eb260607f5cacecac311f5f746e60619953799d1e518b5565def` | `6d78300141fa5afacd14fe817526c665d5d90b2b0d15c7d23dcfd52bad323274` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the progression register, research node, owner, capability kind, study order, advancement event and schema 41→42 migration. Both content assemblies included the catalog loader. Application assemblies contained the progression query, owner and node views and earlier construction, administration, economy and population queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The player-facing research screen and historical 191 assignments are outstanding. The sample graph is a nonshipping test fixture. The tests do not establish long-run campaign balance or performance on the M2 Pro reference hardware. Recruitment and logistics still need their own verification. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
