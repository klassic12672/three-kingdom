# SP-06D verification — construction and institutions

**SP-06D accepted.** Hosted verification finished on 2026-12-31 UTC. The [fourth workstream](../plans/SP-06-population-economy-administration-technology.md#sp-06d-construction-and-institutions) meets criterion 3 at participating localities. Criteria 1, 3, 4 and 7 are met. SP-06 and M2 remain active. SP-07 and SP-08 remain blocked.

| Revision | Identity |
|---|---|
| Implementation | [`441de5339400941d351a5746bccd16e0412d071d`](https://github.com/klassic12672/three-kingdom/commit/441de5339400941d351a5746bccd16e0412d071d) |
| Parent | `19a9a4b0979391dfb41b2c2137f1d6ea87cad8ed` |
| Tree | `0dcda02b18080fac3dad8b6d0895f1e888f69fad` |
| SHA-256 of `git diff --binary 441de53^ 441de53` | `66599fc50629970acf95478792f2d74004ee243377d0fde765b19ad1883787f1` |
| Push to `main` | [CI run 52898109259](https://github.com/klassic12672/three-kingdom/actions/runs/52898109259), attempt 1, 04:01:35–04:07:03 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [construction rules](../CONSTRUCTION.md) connect the county office, irrigation and market hall to public works permission, households, physical stores, local acceptance and trade routes. All scenarios and balance coefficients are fictional.

| Gate | Evidence |
|---|---|
| Orders | [Decision tests](../../tests/Simulation.Core.Tests/ConstructionDecisionTests.cs) cover explicit sites, location limits, priorities, cancellation, missing prerequisites, suspension, commissioning, simultaneous orders and invalid event proposals. |
| Operation | [Integration tests](../../tests/Simulation.Core.Tests/ConstructionIntegrationTests.cs) check construction labor, maintenance, local food cover, damage, investment, transport, death, custody, a coup, battle and both peace settlements. |
| Information | [Query tests](../../tests/Game.Application.Tests/ConstructionQueryTests.cs) check live executive and civil access, private roles, control and immutable earlier reports. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/ConstructionSaveTests.cs) verify schema 40, delayed authority, project dates, pending orders, queue identity across tiers, independent diagnostics and recovery. |

### Criterion 3. Usable territorial value

All four inputs affect results in the economic simulation.

- An appointed officer's death, captivity or dismissal pauses work. The same project continues after the replacement accepts. The former officer's delegate rights cannot authorize construction.
- At acceptance 250 the institutions stop. Ten retained coins invested by the grant holder raise effective acceptance to 300. Operation resumes without replacing the base geographic value.
- An operating irrigation system restores use of all farm plots. Building a market over three days uses six worker-days. In the 40-workshop comparison, harvest falls from 30 to 27 and crafts from 120 to 114. Four more days complete the project. Its first operating period follows completion.
- A staffed market with 20 workshops and a permitted road realizes 120 in sales and remits 30 in tax over the three-day sample. A blockade eliminates both amounts and leaves local irrigation operational. A missing partner prevents sales even at a functioning market.

One battle branch lets the attacker keep the port and another restores it to the defender. Both preserve the incomplete canal and the damaged county office. The current ruler authorizes public works after peace. Appointing an administrator, repairing the original office and reopening it lets work continue under the same project ID.

### Compatibility

The [exact schema-40 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-40-sp06c-history-backed.json) contains 43,689 bytes with SHA-256 `81768ee0672c6d8b8d7f38552a5a6fff1f96264839461e35aff1eb7812b6eaad`. The parent binaries produced four fiscal receipts, an active hereditary grant and a pending investment. Schema 41 adds an empty construction register. Investment executes once, cooperation rises to 50, the beneficiary retains seven and the faction receives 23. The next receipt reproduces the parent checksum `2a4e0fb7a74a211b0abcfa5ad27a53686053d1948cbd482661ff5ef74e4a87f1`.

Before updating the expected checksums, a separate run projected the ten-year soak, council, relationship, diplomatic, intelligence, crisis, war, population, two economic and civil administration workloads back to schema 40. All eleven matched their parent assertions.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 1,465 cases. The complete suite adds 82 construction simulation and 10 construction application cases.

## Local performance and replay

The [nine-turn workload](../../tests/Game.Application.Tests/ConstructionPerformanceTests.cs) uses 1,160 sites, 116,000 residents, 1,000 characters, 20 factions and 200 appointed officers. After appointment, the executive of each faction orders county offices, irrigation and markets in three waves. All 600 facilities operate at the ninth close. Each developed locality uses 49 worker-days, 49 units of construction materials and 37 for upkeep. Reversing submission produces the same asserted checksum on each tested platform, `923d7b6977ebcf4f6788c206b197cefcc4aea9fc4d4e3ee6390085a9691810a9`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~ConstructionPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | 1 | 200 | 63.959 | 0.563 |
| Forward | 2 | 200 | 55.381 | 0.019 |
| Forward | 3 | 200 | 51.536 | 0.009 |
| Forward | 4 | 0 | 41.721 | 0.009 |
| Forward | 5 | 0 | 31.440 | 0.009 |
| Forward | 6 | 0 | 45.971 | 0.009 |
| Forward | 7 | 0 | 32.526 | 0.030 |
| Forward | 8 | 0 | 38.405 | 0.017 |
| Forward | 9 | 0 | 40.224 | 0.009 |
| Reversed | 1 | 200 | 56.963 | 0.027 |
| Reversed | 2 | 200 | 59.329 | 0.011 |
| Reversed | 3 | 200 | 73.795 | 0.010 |
| Reversed | 4 | 0 | 54.303 | 0.011 |
| Reversed | 5 | 0 | 59.753 | 0.010 |
| Reversed | 6 | 0 | 47.017 | 0.008 |
| Reversed | 7 | 0 | 29.552 | 0.036 |
| Reversed | 8 | 0 | 32.745 | 0.004 |
| Reversed | 9 | 0 | 34.330 | 0.003 |

The nine-turn workload round-tripped through a 191,908-byte compressed save in 962.871 ms for `SaveAtomic` and 578.702 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Cached reads stayed below 100 ms.

### Local 52-week comparison

A separate Release probe extended the nine-turn test setup to 104 construction turns, in addition to the two appointment turns. The baseline used the test's original 16 plots, officer competence 500–699 and acceptance 500. The two matched variants set 20 plots and competence 1,000 before appointing officers, then set acceptance at each of the 200 staffed sites by registered control orders on the first construction turn. The two variants differ only in that acceptance value. No tax or external supply orders followed.

The figures below cover the 200 staffed seats. Each run completed the same 600 projects and spent 9,800 provisions on construction materials. All retained 116,000 residents across all 1,160 sites. A damaged office leaves its two dependent facilities intact but idle.

| Case | Opening stock | Harvest | Upkeep | Consumed | Final stock | First damaged office at turn | Active facilities at end |
|---|---:|---:|---:|---:|---:|---:|---:|
| Original workload | 194,620 | 233,260 | 69,080 | 349,000 | 0 | 39 | 0 |
| Matched, acceptance 500 | 198,400 | 624,600 | 158,600 | 654,600 | 0 | 83 | 0 |
| Matched, acceptance 800 | 198,400 | 1,129,000 | 207,200 | 728,000 | 382,400 | None | 600 |

Each variant restored from a compressed save and reproduced the next settlement. Repeating the probe at the implementation commit gave the same checksums and resource balances as the local working tree.

| Case | Slowest turn (ms) | SaveAtomic (ms) | Load (ms) | Checksum |
|---|---:|---:|---:|---|
| Original workload | 69.642 | 1918.040 | 1076.782 | `94a79161dfcfb3901d2fb1f1ba13f2a9f2ef2141421b4684cf20e24af2f49bab` |
| Matched, acceptance 500 | 76.844 | 2052.866 | 1026.325 | `2def28a68a1aa94f46dff5491b05e466fb5cc2e28af11d91c9028341c0bd9873` |
| Matched, acceptance 800 | 72.951 | 1936.390 | 1026.097 | `b80e2ab1977fadb1093688b02e1e7fe48d8c316b1f241d1c8723663251984022` |

These are local diagnostic samples. The committed 52-week two-locality regression separately tests both acceptance values on each platform. The result demonstrates a sustainability risk at the tested rates. It does not establish historical output or final game balance.

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06D | 4,098.675 | 2,036.821 |
| SP-06C parent | 4,006.340 | 2,053.050 |
| SP-06D repeat | 4,239.475 | 2,266.319 |

Each isolated run saved and loaded in under five seconds and reproduced its expected checksum. During the earlier instrumented comparison of eleven workloads the relationship save took 4,035.674 ms and the load took 2,031.881 ms. The [previous SP-06C measurements](SP-06C-EXACT-SHA-d9404ec.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163766028346](https://github.com/klassic12672/three-kingdom/actions/runs/52898109259/job/163766028346) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163766028060](https://github.com/klassic12672/three-kingdom/actions/runs/52898109259/job/163766028060) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `441de53` ran **2,250 Release tests** once across Simulation.Core (2,026), Game.Content (74), Game.Application (115) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `af46ed576ac662f648a1196ded5df6b98411a0ba39cec7816967f533deabe185` and manifest SHA-256 was `a24a4490c93dbc1ce487dd10cb1e56c9591d3ca1966126fa2bc57cd1d84f3eb3`.

The local implementation import and export completed without Godot error diagnostics.

The hosted Mac emitted the earlier [Android SDK editor settings diagnostic](M0-EXACT-SHA-7f62a97.md) once after Godot reported `[ DONE ] export`. A strict local check for any error line flagged the log. A separate inspection verified the message and its timing. The export script returned success, and the native application launched with the expected manifest and data. The Windows run and the local Mac export had no such diagnostic. GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52898109259/artifacts/18302670989) | 18302670989 | 207 | 86,610,191 | `cc19e8dfd1e3d67de4e6cecc58ebeed17c93f4c23bdc1317d35d0d36d3fdc105` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52898109259/artifacts/18302636293) | 18302636293 | 203 | 92,407,535 | `1cdef549bb7aabeccc588a9c6a216b0ae0d86f7da428ecebbcdaa87bdbef1f18` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `891daf41a1ba892b5103873b4a80f9cb1941085f11de010ae4c6ba642c4eaaf0` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `c3003dd43744bf537e5ff1bcd9990b3aef97f595ebea8c4e460a8a9034c56544` | `bd079cc2f67393fa78ab1b29b5a91ff2846933128aee632ccaee1e956cf5df03` |
| `Game.Application.dll` | `87156803ea00fb4f6dc84139aaba0fd0fb98c46b12bbbf6a093f07f118983027` | `505b81020635709106d32b2b16320ad527cdd71933636ffa1fec07b298721d1d` |
| Godot PCK | `bea7fef57a2f94cdc03ff4fe37d14759c4328cc32e43533cf986b4690e0c7566` | `a1839e7a889786b75a24331f32c85a0e82ac8f6ff33a746373ff0c9d9fc2c139` |
| Build manifest | `a24a4490c93dbc1ce487dd10cb1e56c9591d3ca1966126fa2bc57cd1d84f3eb3` | `6adb68b044aac0a9e5dbd960853c97930812552b97af5d467bbddb2d1d27ce34` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the economic and civil systems, construction project, order, event, facility status, close statement, authority transition and schema 40→41 migration. The application assemblies included the construction query, construction and facility views, and existing administration, economy and population queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

No dedicated construction interface or historical facility placements are included. The tests do not establish long-run campaign balance or performance on the M2 Pro reference hardware. Research and recruitment remain open. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
