# SP-07C verification — recruitment and training

**SP-07C accepted.** Hosted verification finished on 2026-12-31 UTC. The [third workstream](../plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07c-recruitment-and-training) meets criterion 4. Criteria 1, 3 and 4 are met. SP-07 and M2 remain active.

| Revision | Identity |
|---|---|
| Implementation | [`3381db145217994486de4a561629cd6e1c917e18`](https://github.com/klassic12672/three-kingdom/commit/3381db145217994486de4a561629cd6e1c917e18) |
| Parent | `d167145ae1d66c615bee2b5c13b37d041f36de6b` |
| Tree | `3b9d316d239f64b25656510c94f3b8651b946cdf` |
| SHA-256 of `git diff --binary 3381db1^ 3381db1` | `2ade7e370bdd6d08921c8d3365bd11ddd5a4668db729466075be6b3816c7181a` |
| Push to `main` | [CI run 52924008868](https://github.com/klassic12672/three-kingdom/actions/runs/52924008868), attempt 1, 07:31:14–07:37:57 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

[Training](../TRAINING.md) charges actual households, local kits, treasury money and grain at enrollment. Capacity counts everyone in the queue. The standing army receives the people only after sufficient eligible days.

| Gate | Evidence |
|---|---|
| Enrollment | [Decision tests](../../tests/Simulation.Core.Tests/TrainingDecisionTests.cs) check authority, first-day orders, command limits, eligibility, civilian reserves, finite kits, shared capacity, competing revisions, preflight and cancellations. |
| Queue and returns | [Integration tests](../../tests/Simulation.Core.Tests/TrainingIntegrationTests.cs) cover household competition with levies, migration, occupation, command absence, war commitments, same-day depot sabotage, disrupted facilities, return from a march, follow-up transfers, integration and disbandment. |
| Campaign | The six-person graduation changes the outcome against a 1,500-person defense. After disbandment and reload the victory remains. The coup cases distinguish serving troops from enrolled recruits at the moment of the contest. |
| Content | [Catalog tests](../../tests/Game.Content.Tests/TrainingContentTests.cs) load the [fictional river stock](../../tests/Game.Content.Tests/Fixtures/Training/catalog.json) with recruitment rules, validate a closed v1 schema, check 18 Korean and English messages and reject invalid mod overrides. The scenario also demonstrates that a compatible kit alone cannot pay a recruit. |
| Reports | [Application tests](../../tests/Game.Application.Tests/TrainingQueryTests.cs) exercise immutable reports, current authority, movement, control of the seat, queue privacy, preview and resumption after save. |
| Persistence | [Save cases](../../tests/Simulation.Core.Tests/TrainingSaveTests.cs) exercise an outstanding cancellation, assignments on both sides of activation, integration after load, recovery, damaged receipts, invalid strength changes and contradictory diagnostics. A further 260 turns remove the original diagnostics and still reproduce the roster. |

### Criterion 4. Real costs and elapsed time

A seven-day order for six spear recruits lowers the civilian register from 100 to 94, the treasury from 30 to 24 and kits from 40 to 34. Fourteen places remain. Five grain cover 42 soldier-days. After issue, the seat opens with 9,991 grain, harvests 21 and consumes 28. Three days leave all six in training and the standing army at 1,800. Four more days bring it to 1,806. A cancellation after the first close or disbandment after graduation restores six people and six kits. The issued grain and pay remain spent.

Replacements preserve the unit identity, dilute cohesion and experience and complete integration after seven additional eligible days. The save case takes a 300-person unit to 306, saves with seven and four integration days remaining, then disbands the unit. The 300 original veterans return as displaced individuals. For both spears and bows, adding a single new kit to 300 broken ones yields only one recoverable kit.

### Compatibility

The [exact schema-45 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-45-sp07b-history-backed.json) has 37,100 bytes with SHA-256 `b34af98307e624cea2412022f0630d5a5d16e1b87ca7f0463a58f608808e3abc`. Its snapshot checksum is `7f5e62d494c1e345f9ac3a2f1bf004f46649525d55257e9076bc97921f899e83`. Schema 46 adds an empty training register and one system registration. The pending last-day transfer reaches revision two and the former roster checksum `56ae19da7ea583a5bd66b3f7705fb19da610c6fcbc177aa429673f82076ac62e`. The next world projected to schema 45 matches `405502b73149f1f7ba260096b955c3d3a7b9a2a676f7749a383b170377403fd5`.

Before updating the expected checksums, a separate run projected the ten-year soak, council, relationship, diplomacy, intelligence, crisis, war, population, two economic, civil administration, construction, progression, levy, army organization and recruitment workloads to schema 45. All sixteen matched the earlier assertions. The 52-week economy reproduced `497aa5428f2a7127b8c881d0e30539b163531d8b14b29233262974d84021befd`.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release`, `git diff --check` and `git lfs fsck`. The focused selection passed 2,131 cases. The package adds 121 simulation, 36 content and 19 application cases. All 89 implementation inputs retained their hashes through the gates. Local suite runs and export used `DOTNET_PROCESSOR_COUNT=6` to limit competing .NET work. Test thresholds were unchanged.

## Local performance and replay

The [six-turn workload](../../tests/Game.Application.Tests/TrainingPerformanceTests.cs) covers 1,160 economic localities, 1,000 characters, 20 armies in 20 factions, 116,000 residents and 40,000 standing soldiers. Each run uses 20 orders per turn, including enrollment, tax policy, disbandment and cancellation. Every turn checks conservation of money, grain, kits and people. Each ordering produces 60 distinct unit identities and checksum `76e0a11d9c135366f5cf9f555b37ba4e914cb43fded7bb223ec043e1c484fc59`. On reload, each of the 20 active orders has four days of training. The continuing and restored campaigns both reach 40,200 standing soldiers and return to 40,000 after disbandment. Read times show the slowest report of each type per turn.

The separate local measurements below used the default processor count.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~TrainingPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Fresh read (ms) | Cached read (ms) |
|---|---|---:|---:|---:|---:|
| Forward | 1 | 20 | 35.245 | 0.290 | 0.029 |
| Forward | 2 | 20 | 48.360 | 0.156 | 0.039 |
| Forward | 3 | 20 | 33.329 | 0.096 | 0.027 |
| Forward | 4 | 20 | 39.131 | 0.210 | 0.050 |
| Forward | 5 | 20 | 27.226 | 0.075 | 0.022 |
| Forward | 6 | 20 | 28.479 | 0.126 | 0.024 |
| Reversed | 1 | 20 | 35.234 | 0.114 | 0.025 |
| Reversed | 2 | 20 | 33.455 | 0.091 | 0.050 |
| Reversed | 3 | 20 | 32.725 | 0.087 | 0.024 |
| Reversed | 4 | 20 | 39.035 | 0.141 | 0.102 |
| Reversed | 5 | 20 | 33.261 | 0.081 | 0.023 |
| Reversed | 6 | 20 | 37.931 | 0.117 | 0.057 |

The six-turn workload round-tripped through a 154,678-byte compressed save in 917.990 ms for `SaveAtomic` and 532.087 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Fresh and cached reads stayed below 50 ms.

### Separate war timing

The existing [ten-engagement war test](../../tests/Game.Application.Tests/WarPerformanceTests.cs) uses the previous aggregate forces without levies or detailed rosters. The comparison used Release builds on the same machine and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~WarPerformanceTests` with detailed console output. The prior [SP-06E report](SP-06E-EXACT-SHA-0deb2c1.md#separate-war-timing) records two time overruns under concurrent load. The isolated samples here cover only the resolution turn in milliseconds.

| Revision | Forward | Reversed |
|---|---:|---:|
| SP-07C | 490.432 | 311.208 |
| SP-07B parent | 481.333 | 303.435 |
| SP-07C repeat | 420.205 | 246.977 |

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-07C | 4,399.592 | 2,142.533 |
| SP-07B parent | 4,448.385 | 2,197.026 |
| SP-07C repeat | 4,222.267 | 2,240.096 |

All three samples finished within the five-second save and load budgets and reproduced the expected checksums. The slowest save took 4.45 seconds. In the [previous comparison](SP-07B-EXACT-SHA-50f8d45.md#separate-large-relationship-save), the slowest took 4.50 seconds. The small margin warrants continued measurement under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163850647514](https://github.com/klassic12672/three-kingdom/actions/runs/52924008868/job/163850647514) | macOS 15.8.3 arm64, `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Windows job 163850647879](https://github.com/klassic12672/three-kingdom/actions/runs/52924008868/job/163850647879) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each successful native export at `3381db1` ran **2,911 Release tests** once across Simulation.Core (2,523), Game.Content (165), Game.Application (188) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `31b32150ddf64bbb456e5b369695a298efee801b0b47f760fab84ec819abd671` and manifest SHA-256 was `fd61131b831d3431f6c7e5015f40af528dc0cf531ad1b496540c7a1fe643cfa9`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52924008868/artifacts/18313171733) | 18313171733 | 207 | 86,785,636 | `94e1f5b6d9a92f31299b40f1e6258cbf28ee2a3e8acaf4d18dfb1ef6427958fd` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52924008868/artifacts/18313660241) | 18313660241 | 203 | 92,583,005 | `8bf8f48c51257223bb88368deff2d470b4ed4dcf35ef8e3c65a5d0edc06e3f1d` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `df662d0a201a6f3a35a7c47542cb1d6dae1e4a2b77a651b389c538cde32000d5` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `0bdf71933cd69a65625b3453c041eeba6ba61a3243b658a9ee56b67439075a9b` | `2e9a24e46d3ac8f2077e15c622be6d160c9936d8c0121df04c69cc000724f0a3` |
| `Game.Application.dll` | `ab7390945bf984304ad801e538e6ce8cd90a6caff0c12fafad400d2c3bcac5da` | `9686920225c628e46566acdd30f4b40efe81405b3c7ecbaf2bbf688f9ac70d4b` |
| `Game.Content.dll` | `f73c36e968c5e1122985342e2a1c4db755ba0f9b495bf043960dc1a5340ad7fe` | `8cf2f27f54a4c6b48cb77d25da54d5dc04eb5c7222d7c4f4b52067fa96d17429` |
| Godot PCK | `7db9cd7a4ed50d92b6d007f461ebbbdda3d73e7fee572bd203792e71d646c4d9` | `44d729eecc53bbbfa0a93cfd5c37606b285d5253655b71dd8251c36987e7e791` |
| Build manifest | `fd61131b831d3431f6c7e5015f40af528dc0cf531ad1b496540c7a1fe643cfa9` | `e5af55f3e4b0091ce119a5d932be835e7bd4fbf5faacc45102a1e3d274a52bac` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the training register, orders, decisions, jobs, equipment stock and schema 45→46 migration. Content assemblies included the training and recruitment catalog loaders. Application assemblies included the training query, site report and job view alongside the recruitment and army reports. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The new sites, units and balance values are fictional test data. The 191 bookmark still needs historical assignments and dedicated controls. The campaign battle resolver continues to use aggregate forces. Tactical results for individual units, splits and mergers, operational supply and reinforcements remain open. Reference-machine measurements, manual Windows playtesting and production signing are separate checks under [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
