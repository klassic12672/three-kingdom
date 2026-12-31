# SP-06B verification — local economy

**SP-06B accepted.** Hosted verification finished on 2026-12-31 UTC. The [economic workstream](../plans/SP-06-population-economy-administration-technology.md#sp-06b-local-economy) meets criteria 1 and 7 of SP-06 for the bounded M2 simulation. SP-06 and M2 remain active. Criteria 2 through 6 are open. SP-07 and SP-08 still depend on future work.

| Revision | Identity |
|---|---|
| Implementation | [`0485e2a01671af604fc28b52d30a8bc47a96a629`](https://github.com/klassic12672/three-kingdom/commit/0485e2a01671af604fc28b52d30a8bc47a96a629) |
| Parent | `69130c5fd97770ea0af55748268caaeda2130071` |
| Tree | `d411d4ab04abaebe619c82bce30863ac0bc133b1` |
| SHA-256 of `git diff --binary 0485e2a^ 0485e2a` | `9d5d1135eac234890703c60fcb9a92bcc87390d09e8835b1b91835f2c13b8757` |
| Push to `main` | [CI run 52883938627](https://github.com/klassic12672/three-kingdom/actions/runs/52883938627), attempt 1, 02:08:15–02:13:23 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [economic rules](../ECONOMY.md) connect household labor and supplies to field control, trade access, tax policy, hunger and relief. Each example uses fictional data. No historical population or production figure was added to the 191 campaign.

| Gate | Evidence |
|---|---|
| Production and policy | [Decision tests](../../tests/Simulation.Core.Tests/EconomyDecisionTests.cs) check declared capacity, work and sales limits, carry over alternating turns, policy authority, separate fiscal funds and atomic close. |
| Territorial effects | [Integration tests](../../tests/Simulation.Core.Tests/EconomyIntegrationTests.cs) exercise a real battle, occupation, restoration, coup, market closure, depot disruption, competing civilian traffic, famine, relief and recovery. |
| Information | [Observer tests](../../tests/Game.Application.Tests/LocalityEconomyQueryTests.cs) cover access after succession, captivity, war and a coup, immutable reports and shared treasury changes. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/EconomySaveTests.cs) cover historical input, queued decisions under tier changes, elapsed periods, missing or altered closes, independent diagnostic windows, backup recovery and more than two years at two seats. |

### Criterion 1. Persistent residents and supplies

In the port test both branches start with 40 residents and three provisions at the battle objective. After a week the defender retains ten provisions and all ten registered households when the attacker withdraws. A successful attack puts the port under military occupation. Its store reaches zero and a household of four becomes refugees. The restored branches retain 40 residents each.

The tax test starts with 20 households and no grain at the valley. At zero tax all households remain registered. At 500 per thousand without relief, the first two periods leave eight and ten units unmet. A five-person household becomes refugees. A shipment and a subsequent paid settlement restore registration. A separate relief case checks that the first 60 coins cannot be spent immediately. The next close draws 40 grain from the other store, adds 80 in new taxes and leaves 100 coins.

### Compatibility

The [exact schema-38 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-38-sp06a-history-backed.json) contains 31,129 bytes with SHA-256 `145da9223e7d4dd2cc42b0a77d3ba290568f9cf0bf347212dfc668f536e3e4e2`. Parent binaries produced the evacuation and shipment. The pending settlement executes once, leaving 1,080 provisions and ten refugees. Migration to schema 39 adds an empty economic register. It applies no retroactive taxes or harvests.

Before updating the expected checksums a separate run projected the ten-year soak and the council, relationship, diplomacy, intelligence, crisis, war and population workloads back to schema 38. All eight matched their parent assertions.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 1,280 cases. The suite adds 94 simulation and 14 application cases.

## Criterion 7. Combined population and economic performance

The [workloads](../../tests/Game.Application.Tests/EconomyPerformanceTests.cs) use 1,160 localities, 116,000 residents, 1,000 characters and 20 factions. The first test combines 580 fiscal decisions with 1,740 household orders across migration, evacuation and settlement. It checks population, food, tax receipts and demand remainders at each close. Both input orders reproduce the asserted checksum `91a66c1ab4f2c203218224d0454aa08da29b84db7f84d01331dba2698b054528` on every tested platform.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~EconomyPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | 1 | 1160 | 253.125 | 4.882 |
| Forward | 2 | 580 | 95.201 | 0.009 |
| Forward | 3 | 580 | 109.474 | 0.011 |
| Reversed | 1 | 1160 | 200.831 | 0.014 |
| Reversed | 2 | 580 | 129.163 | 0.011 |
| Reversed | 3 | 580 | 112.951 | 0.013 |

The three-turn workload round-tripped through a 134,102-byte compressed save in 1141.473 ms for `SaveAtomic` and 663.598 ms for `Load`. Save timing excludes envelope creation.

The 52-week test on the same number of sites covers 104 consecutive closes. It issued 580 policies on the first turn, then advanced with no further manual orders. The slowest turn took 79.490 ms. Saving took 1710.868 ms and loading took 749.638 ms for 412,100 bytes. All 1,160 accounts, 116,000 residents and the next close matched after restore. The asserted checksum was `7fd9a61f2c39766ebb038f886f4d8375c16b3b95fcff7fcc0722410300576154`.

Both samples met the local three-second turn and five-second save and load targets. Cached readings in the first test stayed below 100 ms. Earlier decisions are replayed during restore. These results do not establish sustained performance for arbitrarily long campaigns, future systems, or the M2 Pro reference hardware.

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06B | 5,347.244 | 2,798.173 |
| SP-06A parent | 5,373.831 | 2,864.189 |
| SP-06B repeat | 5,136.412 | 2,646.217 |

All three saves exceeded five seconds. All three loads finished within the target. All three functional checks and expected checksums passed. The [previous SP-06A measurements](SP-06A-EXACT-SHA-e7f64de.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163719194177](https://github.com/klassic12672/three-kingdom/actions/runs/52883938627/job/163719194177) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163719193653](https://github.com/klassic12672/three-kingdom/actions/runs/52883938627/job/163719193653) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `0485e2a` ran **2,065 Release tests** once across Simulation.Core (1,866), Game.Content (74), Game.Application (90) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `9a48c5e0244b455534021631108193bad3f919d4f681d0a027463afb5c5bb95b` and manifest SHA-256 was `a35911149bf22e3c74fca80302f3134ef7c9b2d35e03aeb41fb4f7136b036255`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52883938627/artifacts/18296641261) | 18296641261 | 207 | 86,536,549 | `03f95f8738df7fd82d6a225a694be776c49ee00acd50c291157556ec431ed53b` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52883938627/artifacts/18296003369) | 18296003369 | 203 | 92,333,882 | `5d7f1dae855618057cd3025126270c96171d19d22eb8a2c03976446fa9ef14dc` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `e6295d267dec512bad0560a700dfdec8b0715c60380ebf2766ff05d3fea602ab` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `3720b385d2466d316a2822d052815c77627944996781092de719b6fb46ab1049` | `3f645c352f4ef57936a7c4a8bc33fb08aad70e454426d5a95482070904b26b0e` |
| `Game.Application.dll` | `278a4d73d6c3cca117d559337d7fcd899b5ded314451ee490df22332502c2f66` | `1fc1cf3f40e06cc9cf897892b5f3ca2b263aac981555ad80905b2719302198a7` |
| Godot PCK | `c09f41a1acd90ca4b6302beaa2f21b3a52e236c17982e8310c73354348f22568` | `ef12670b7b8d02c48c4f1f56e1416a1ec588e566011d71b56fea5f15124c2dd5` |
| Build manifest | `a35911149bf22e3c74fca80302f3134ef7c9b2d35e03aeb41fb4f7136b036255` | `30dcf653c012a7813d1d479db9391106a110b691f14b74394a60972a639d00fd` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the census, economic capacities, policy command and event, automatic close command and receipt, locality statement and schema 38→39 migration. The application assemblies included the locality economy query and view, population query, war query and character adapter. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The package includes no dedicated economic screen or historical household assignments. Administration, grants, construction, military recruitment, research and longer trade networks remain open. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
