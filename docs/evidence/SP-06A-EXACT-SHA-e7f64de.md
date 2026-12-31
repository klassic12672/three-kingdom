# SP-06A verification — locality population

**SP-06A accepted.** Hosted verification finished on 2026-12-31 UTC. This is [the first SP-06 work package](../plans/SP-06-population-economy-administration-technology.md#sp-06a-locality-population) in M2. All seven overall acceptance criteria remain open. SP-07 and SP-08 are still blocked.

| Revision | Identity |
|---|---|
| Implementation | [`e7f64de4b4144589917a3418aa22df1c1b86742b`](https://github.com/klassic12672/three-kingdom/commit/e7f64de4b4144589917a3418aa22df1c1b86742b) |
| Parent | `30b6621ca27b54db8d871cdbb0f6d2b71aac3729` |
| Tree | `a548bddb273d1554fc49a134df568084ec1951a4` |
| SHA-256 of `git diff --binary e7f64de^ e7f64de` | `bf1a3a32d84b79afefc9b051804f3c8499e5040269ebdaa025baae615468b5b7` |
| Push to `main` | [CI run 52879558717](https://github.com/klassic12672/three-kingdom/actions/runs/52879558717), attempt 1, 01:34:03–01:39:05 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [population rules](../POPULATION.md) cover synthetic registers, migration, evacuation and paid settlement. In the [worked example](../POPULATION.md#worked-example) six five-person households leave the valley as refugees. The valley and port each have 70 residents. Registering four households costs 20 provisions. Registering the last two brings the port to 970 stores. The combined population stays at 140. Counts by culture and totals for military-age residents, skilled workers and elites also stay unchanged.

| Gate | Evidence |
|---|---|
| Census | [Decision tests](../../tests/Simulation.Core.Tests/PopulationDecisionTests.cs) cover uniqueness, split and reunited groups, overlapping attributes, bounded arithmetic, empty destinations and immutable summaries. |
| Authority and movement | [Integration tests](../../tests/Simulation.Core.Tests/PopulationIntegrationTests.cs) exercise coups, occupation, peace, a shared locality, seasonal closure, physical capacity and competing stock transfers. |
| Information | [Observer tests](../../tests/Game.Application.Tests/PopulationQueryTests.cs) cover changes of executive, succession, custody, war, supplies and ended control. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/PopulationSaveTests.cs) exercise source authentication, independent diagnostics, competing orders, paired shipments, tier transitions, altered outcomes, atomic readback and backup recovery. |

### Compatibility

The [schema-37 engagement](../../tests/Simulation.Core.Tests/Fixtures/save-schema-37-sp05h-history-backed.json) contains 65,943 bytes with SHA-256 `244bc86e853cf60535ee34d2ef1cf6b9706ecd41cb673ae3d6859f13ff1487e8`. The pending allied field order executes once after migration. The [pending circular shipment](../../tests/Simulation.Core.Tests/Fixtures/save-schema-37-sp05h-pending-supply.json) contains 10,337 bytes with SHA-256 `d8a6efcf8333166a161be1dc0da820aa0d85ac3564955e779ababa12236a7cec`. Both saves came from the parent binaries. The old transfer raised total stores from 13,000 to 13,100. Schema 38 cancels the loop on resolution and preserves 13,000. Both saves receive an empty census.

During development a separate run projected seven workloads back to schema 37 before changing their expected checksums. The ten-year soak, council, relationship, diplomatic, intelligence, political crisis and war workloads reproduced their parent checksums. The unchanged content inventory contains no new historical population figures.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 1,172 cases. The suite adds 76 simulation and 11 application cases. An early local run exceeded the pre-existing 50 ms pathfinding threshold with 57.9651 ms for 100 queries. The isolated case and the final gates passed with the same threshold. Timings vary under load.

## Local performance and replay

The [workload](../../tests/Game.Application.Tests/PopulationPerformanceTests.cs) uses 1,160 synthetic localities with 116,000 residents, 20 factions and 1,000 named characters. Each turn processes 580 orders. The final world retains 116,000 residents after migration, evacuation and settlement. Both submission orders produce the same asserted checksum on every tested platform, `39ef3d883e5bdfdad7e7f8c57b940af31e961ac1cc56c1d849eb8d2b712ad74d`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~PopulationPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Commands | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | Migrate | 580 | 170.096 | 0.080 |
| Forward | Evacuate | 580 | 156.073 | 0.009 |
| Forward | Settle | 580 | 76.568 | 0.009 |
| Reversed | Migrate | 580 | 76.607 | 0.002 |
| Reversed | Evacuate | 580 | 25.576 | 0.002 |
| Reversed | Settle | 580 | 18.187 | 0.002 |

The 1,740-entry register round-tripped through a 119,001-byte compressed save in 1494.575 ms for `SaveAtomic` and 774.723 ms for `Load`. Save timing excludes envelope creation.

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06A | 6,907.412 | 4,324.110 |
| SP-05H parent | 7,565.467 | 4,581.122 |
| SP-06A repeat | 7,009.771 | 3,914.133 |

All three relationship saves exceeded the overall five-second target, as did an earlier instrumented comparison during development. The functional checks and expected checksums passed. The [previous SP-05H measurements](SP-05H-EXACT-SHA-51c5a52.md#separate-large-save-comparison) also show that timings vary. The samples cannot establish the cause. The broader save budget remains open.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163704659404](https://github.com/klassic12672/three-kingdom/actions/runs/52879558717/job/163704659404) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163704659779](https://github.com/klassic12672/three-kingdom/actions/runs/52879558717/job/163704659779) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `e7f64de` ran **1,957 Release tests** once across Simulation.Core (1,772), Game.Content (74), Game.Application (76) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `75b04b50a15794bfa371e159e7627e3a78a9fbdcd8caa084af20745c10c163bb` and manifest SHA-256 was `4e779cdc69db1cb6d1d624f46f79245aae30ad86f4d78238edf73b3758111a3f`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52879558717/artifacts/18294920853) | 18294920853 | 207 | 86,503,319 | `00f948001de370baaa3b07a9af0434926b7b9dfe58bfc205e76fe57ebe371990` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52879558717/artifacts/18295175664) | 18295175664 | 203 | 92,300,651 | `dbf01262f904c7dc3a0af40e20c564a0f0c7455733f4e7aa63f4208ab8ffca95` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `26ece902e8800d80a0f66c8a82d2572231cb9f4c97a21ffe647368588def1a20` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `b5c0f3a9f2228d177d79d15ca420fe139f3fcbb8c51a8880f2db63a0f2d6bb00` | `d8a62d2773a1f582a66de73c1bdca6c210e6efac60815b404b0ce89b5527ae74` |
| `Game.Application.dll` | `0c781511dc170f98b3b4f14dbcaeb98faa3189fd5d4a4cf0ecf27eb2165edbc1` | `1fb1571af062ecb83f5cd7b60a524309e1fb78167189422e63fc7a1a52fe0e53` |
| Godot PCK | `8b20dc2dfcb9a3c6d8e8ba963d3ec7d42f1d7c681b93e7bc3903c1ed6dc0d541` | `be7450beb96bebc7de5d88fc1059bcbd82eafbd19665fbace779a0a7dc212b97` |
| Build manifest | `4e779cdc69db1cb6d1d624f46f79245aae30ad86f4d78238edf73b3758111a3f` | `43e3fb739bf87cba9f230da24d886f64984f6adad694acc41de086d0a630f221` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the census, population groups, movement command and event, seat changes, summary and schema 37→38 migration. The application assemblies included the population query and view, war query and character adapter. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The M2 population package has no census UI or authored 191 household figures. It makes no claims about combined economic performance, taxes, general consumption, military losses or recruitment. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
