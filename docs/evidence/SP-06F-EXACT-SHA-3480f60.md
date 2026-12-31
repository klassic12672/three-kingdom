# SP-06F verification — local levies and field provisions

**SP-06F accepted.** Hosted verification finished on 2026-12-31 UTC. The [sixth workstream](../plans/SP-06-population-economy-administration-technology.md#sp-06f-local-levies-and-field-provisions) meets criterion 2. The [completion matrix](SP-06-COMPLETION.md) covers all seven SP-06 criteria for the bounded M2 simulation.

| Revision | Identity |
|---|---|
| Implementation | [`3480f60cc9833e6e3d072f9f3f475781d10dea19`](https://github.com/klassic12672/three-kingdom/commit/3480f60cc9833e6e3d072f9f3f475781d10dea19) |
| Parent | `49e9077eb37584215d17b8d3d300391f1d2b5b9f` |
| Tree | `5865c44a51c8d506092743ce9955275c1f93242b` |
| SHA-256 of `git diff --binary 3480f60^ 3480f60` | `9e972cab2f352a4e7214f7f4cc52ed7ee897ab7ccbe9252944cad5a7efe5966c` |
| Push to `main` | [CI run 52906761931](https://github.com/klassic12672/three-kingdom/actions/runs/52906761931), attempt 1, 05:12:10–05:18:03 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [levy rules](../LEVIES.md) charge real population and stores at the home seat. Each levy supports one existing garrison. The standing army retains its own strength, readiness and supplies.

| Gate | Evidence |
|---|---|
| Recruitment | [Decisions](../../tests/Simulation.Core.Tests/LevyDecisionTests.cs) verify eligible households, overlapping skills, whole-person counts, acceptance thresholds, civilian cover, partial rations, a single allocation per site, reversed submissions and rejection of forged outcomes. |
| Logistics and politics | [Integration cases](../../tests/Simulation.Core.Tests/LevyIntegrationTests.cs) exercise a shipment competing for stores, sabotage before and after dispatch, appointment, grant revocation, office suspension, a coup, captivity, a garrison defection and moving dependants. |
| Campaign | The same cases compare the result of supplying both sides with withholding further supplies and withdrawing from the field. Battle losses occur once. An independent commander release leaves the levy prisoners in custody until peace or the 84-day expiry. |
| Knowledge | [Queries](../../tests/Game.Application.Tests/LevyQueryTests.cs) recheck control, eligibility, private records, succession, occupation and paid capacity. A receiving ruler after a defection cannot inspect the former sponsor’s statement. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/LevySaveTests.cs) exercise the prior schema, pending replenishment, reconstituted households, restoration around a battlefield decision, captives, invalid military evidence, manipulated accounts and backup recovery. |

### Criterion 2. Real recruitment and supply capacity

In the valley fixture, withdrawing eight military-age workers from 20 registered households leaves 92 civilians, including 52 of military age. Eight families keep their dependants. The levy receives six units of stores. Harvest falls from 30 to 18, craft output from 120 to 96, and demand from 30 to 27 with six tenths carried. Disbandment restores the registered workers and the subsequent three-day close again yields 30 grain and 120 crafts.

| Campaign case | Attacking strength | Defending strength including local resistance | Result |
|---|---:|---:|---|
| Initial issue only | 1,495 | 1,500 | Defense |
| Both levies replenished | 1,515 | 1,510 | Attack |
| Replenished attacker withdraws | 0 | 1,510 | Defense |

In the attacking victory, 20 local attackers lose two and ten local defenders lose three. Two surviving defenders become captives and five return displaced. The occupation costs the port ten stores and displaces a household. The occupier receives no levy. The 104-turn test continues from occupation and a restored copy, negotiates peace, returns two prisoners, pays for displaced families to settle and restores the port’s capacity to seven recruits. The valley finishes with 98 civilians and the port with 37. Together with five deaths this accounts for the original 140. Both histories produce the same snapshot checksum and following receipt.

### Compatibility

The [exact schema-42 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-42-sp06e-history-backed.json) has 34,843 bytes with SHA-256 `58bfe552198efbac19a29e94d325d87da505135f721c967026979a435a475856`. The parent produced four closes, one completed study session and a pending follow-up. Schema 43 adds an empty levy register. The pending session grants the irrigation permit once. The next settlement reproduces the parent digest `f0f61b3753086807d53e00fa77bb0d3a7fb2092f8fc5e8937ede6c372aa772e9`.

Before changing regression assertions, a separate run projected the ten-year soak, council, relationship, diplomacy, intelligence, crisis, war, population, two economic, civil administration, construction and progression workloads to schema 42. All thirteen reproduced the previous assertions. The 52-week economy projected to `7712ae969f4d977ba89e125e4121f0b36adc2de90d0e107cc6214aac3e77d9b5`.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release`, `git diff --check` and `git lfs fsck`. The focused selection passed 1,721 cases. There are 108 new simulation tests and 15 application tests. The same 68 implementation files were checked before and after the gates. Local suite runs and export used `DOTNET_PROCESSOR_COUNT=6` to limit competing .NET work on the development Mac. The test cases and thresholds were unchanged.

## Local performance and replay

The [six-turn workload](../../tests/Game.Application.Tests/LevyPerformanceTests.cs) covers 1,160 active economic localities, 116,000 residents, 1,000 characters, 20 factions, 20 functioning offices and 20 levy posts. Each ordering executes 120 levy orders, 40 tax policies, 60 civilian decisions and 20 regional shipments. Every period reconciles residents plus active troops, field ration tenths, civilian supplies and maintenance. The two orderings produce the expected checksum `e3a559d5f9e74fd1dcfabe8fb223d6f889fa7e86c5d8811a95bc1c7dacecce39` on each tested platform. A restored copy also matches the next disbandment.

The separate local measurements below used the default processor count.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~LevyPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | 1 | 40 | 66.433 | 0.186 |
| Forward | 2 | 40 | 84.300 | 0.025 |
| Forward | 3 | 40 | 87.519 | 0.022 |
| Forward | 4 | 40 | 51.854 | 0.017 |
| Forward | 5 | 40 | 49.231 | 0.013 |
| Forward | 6 | 40 | 66.200 | 0.013 |
| Reversed | 1 | 40 | 36.064 | 0.015 |
| Reversed | 2 | 40 | 41.283 | 0.013 |
| Reversed | 3 | 40 | 37.759 | 0.012 |
| Reversed | 4 | 40 | 51.288 | 0.011 |
| Reversed | 5 | 40 | 47.854 | 0.006 |
| Reversed | 6 | 40 | 43.848 | 0.007 |

The six-turn workload round-tripped through a 127,794-byte compressed save in 1265.615 ms for `SaveAtomic` and 725.641 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Cached reads stayed below 100 ms.

### Separate war timing

The existing [ten-engagement war test](../../tests/Game.Application.Tests/WarPerformanceTests.cs) uses standing forces and no levy register. The comparison used Release builds on the same machine and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~WarPerformanceTests` with detailed console output. The prior [SP-06E report](SP-06E-EXACT-SHA-0deb2c1.md#separate-war-timing) records two time overruns under concurrent load. The isolated samples here cover only the resolution turn in milliseconds.

| Revision | Forward | Reversed |
|---|---:|---:|
| SP-06F | 521.392 | 268.386 |
| SP-06E parent | 783.466 | 394.989 |
| SP-06F repeat | 574.571 | 215.807 |

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06F | 5,176.261 | 2,783.445 |
| SP-06E parent | 4,752.657 | 2,385.387 |
| SP-06F repeat | 5,007.752 | 2,947.133 |

Of these three samples, 2 saves and 0 loads exceeded five seconds. All three functional checks and expected checksums passed. The [previous SP-06E measurements](SP-06E-EXACT-SHA-0deb2c1.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163794311703](https://github.com/klassic12672/three-kingdom/actions/runs/52906761931/job/163794311703) | macOS 15.8.3 arm64, `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Windows job 163794312263](https://github.com/klassic12672/three-kingdom/actions/runs/52906761931/job/163794312263) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each successful native export at `3480f60` ran **2,501 Release tests** once across Simulation.Core (2,225), Game.Content (99), Game.Application (142) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `b599b67442c847c351ee1e913ad2b290432266c61c497d92b4d2ac9bd9559fac` and manifest SHA-256 was `81d924dd1801c4dc17e239cd60d01b7f4242e36765cedc1be2d3c31c955d747d`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52906761931/artifacts/18306137536) | 18306137536 | 207 | 86,671,673 | `aa8b20e980b7023f6c20375f598d7c0c1dea94c5e64358ef7cfbcfc604a72cc1` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52906761931/artifacts/18305073532) | 18305073532 | 203 | 92,469,001 | `138e1909e3c08dcc7c3bac9457aef81951ae4120e6dd57778916315818291445` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `59aa3c82abfc357ecc8a7e44a2c906638282d4770a8afaf43ae5d21600df0d4f` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `ef9f38d22ecf5639d5290b340be3626c40e064369a4c974332a94fce4543e91e` | `867469535c3adea9f747e6147c95f40f1145667c440cb1acc16d5fb99708627e` |
| `Game.Application.dll` | `4aecb5290d9c564a57feb2764915f35cfd3251c0556c7f13cdba7094b5abeba1` | `c43640b9b26dd967f809ff52f42c63851d99d37327d9ae7b2332c296ccfe68fa` |
| `Game.Content.dll` | `939c945e5bb446de771123083e319baae7edbff4f8a584c0bf0a2fcef956aaee` | `8dc1ae7ef2ec25f3aeec197f26a9c31e775948bb26147911aeea32532c49a4aa` |
| Godot PCK | `f79d7e48f5526b8dc7ee1b069cbee8f2b4ec12631062d3ac5145f61d39edbe0a` | `2a3aa319dd8d6ab5cf5e9df208a2e52c85337801886b5e1e0b362b1f0f1bedae` |
| Build manifest | `81d924dd1801c4dc17e239cd60d01b7f4242e36765cedc1be2d3c31c955d747d` | `c2276745bdf8ed44a5d0af3ce0df6469f7f41c26cbc6eee547452892bbc993fe` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the levy register, post, local state, battle support, statement, order, decision event and schema 42→43 migration. Both content assemblies included the catalog loader. Application assemblies contained the levy query and statement and post views, alongside earlier progression, construction, administration, economy and population queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The simulation tests use fictional sites. Historical assignments, dedicated player controls, unit training and tactical combat remain future work. These timings do not establish performance on the M2 Pro reference machine or full campaign balance. Physical Windows playtesting and release certification retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
