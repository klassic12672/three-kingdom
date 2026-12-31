# SP-07B verification — general command and recruitment permissions

**SP-07B accepted.** Hosted verification finished on 2026-12-31 UTC. The [second workstream](../plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07b-command-capacity-and-recruitment-permissions) meets criterion 3. Criteria 1 and 3 are met. SP-07 and M2 remain active.

| Revision | Identity |
|---|---|
| Implementation | [`50f8d4582b8d7e65f46379369223b8edaca53119`](https://github.com/klassic12672/three-kingdom/commit/50f8d4582b8d7e65f46379369223b8edaca53119) |
| Parent | `ebc95bb019028a1c6815d5a9fcf8efcd375e6366` |
| Tree | `603c321246f614d3962b221af29fd24b8f8b2fb8` |
| SHA-256 of `git diff --binary 50f8d45^ 50f8d45` | `026b70cb914c61120ff93ef8cb9c968b0cc35b0e302fee93fd097984f4702ea6` |
| Push to `main` | [CI run 52918264754](https://github.com/klassic12672/three-kingdom/actions/runs/52918264754), attempt 1, 06:46:20–06:52:59 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [recruitment rules](../RECRUITMENT.md) evaluate a specific unit type for a general at the army’s current station. A successful forecast gives a training duration. It reserves no people, money, equipment or food. Individual command ceilings also constrain actual standing transfers and exchanges.

| Gate | Evidence |
|---|---|
| Rules | [Decision cases](../../tests/Simulation.Core.Tests/RecruitmentDecisionTests.cs) exercise four access modes, all 16 categories, unit and personnel ceilings, immutable rules, duplicate or unknown references, canonical ordering and the absence of side effects. |
| Ownership | [Integration cases](../../tests/Simulation.Core.Tests/RecruitmentIntegrationTests.cs) exercise personal aptitude, family tradition, the serving faction and the contingent’s own bloc. A defection loses access to former sponsors. Revolt interrupts access until the bloc has a recognized sponsor. |
| Context | Registration, migration, levy service, war commitment, command availability, marching, local facilities and suspended studies change decisions. A larger unit cannot enter in an exchange if it would increase a command excess. |
| Content | [Pack and scenario cases](../../tests/Game.Content.Tests/RecruitmentContentTests.cs) validate the closed v1 schema, scoped grants, 24 keys in two languages, mod ordering, invalid override rollback and restored use after an interruption. |
| Knowledge | [Private reports](../../tests/Game.Application.Tests/RecruitmentQueryTests.cs) recheck the executive or commander, continuity and eligibility at each read. Reports explain a missing requirement without exposing another owner’s study history. |
| Persistence | [Save cases](../../tests/Simulation.Core.Tests/RecruitmentSaveTests.cs) cover old and current ceilings, a pending exchange, delayed transfers, altered history, missing fields, backup recovery and revalidation of a queued assignment. |

### Criterion 3. General-specific permissions

In a fictional 1,800-person standing force, a ten-person spear unit takes 14 days for the commander and 21 for the deputy. A general already leading three units of 300 needs both a fourth slot and a ceiling of at least 910 people to add this type. The eligibility check returns both reasons when neither limit allows it. A lower ceiling leaves the existing units intact and permits reductions.

The [river catalog](../../tests/Game.Content.Tests/Fixtures/Recruitment/catalog.json) connects actual authored rules to the earlier [study graph](../../tests/Game.Content.Tests/Fixtures/Progression/catalog.json). The watch general takes 23 days for archers and the scout 18. The watch general cannot recruit light cavalry. The scout needs an operating market for that type. For ford marines the ferry tradition opens the category. The faction’s guard grant and the owning bloc’s doctrine are both needed at a working county office. The 16-day option survives a save and load, disappears when public works stop and returns after reauthorization. No unit is added in this scenario.

### Compatibility

The [exact schema-44 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-44-sp07a-history-backed.json) has 35,379 bytes with SHA-256 `1e471e4aed316933883eef91abcdb955561c9c48e2e11c804061ef59c7d0f8b4`. The parent saved a completed transfer and a pending exchange. Schema 45 adds empty recruitment rules. The exchange reaches revision two once and reproduces assignment checksum `5fd97a88c4b84d119c1ca6a01257b90dd61fb82b15897dc73f0787802e6a8576`. The resulting world projected to schema 44 also matches the parent at `0d443c66443245e68ab1c055ba784f6353b8e3d401ab30d91ae2f022035da953`.

Before updating expected values, a separate run projected the ten-year soak, council, relationship, diplomacy, intelligence, crisis, war, population, two economic, civil administration, construction, progression, levy and army organization workloads back to schema 44. All fifteen matched their earlier assertions. The 52-week economy reproduced `8a74577bb967c89f174ab7e944afaab2b82f1df8d123bc52895ff79266119696`.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release`, `git diff --check` and `git lfs fsck`. The focused selection passed 1,955 cases. The package adds 80 simulation tests, 30 content tests and 14 application tests. The 68 implementation files matched their hashes before and after the gates. Local suite runs and export used `DOTNET_PROCESSOR_COUNT=6` to limit competing .NET work on the development Mac. The test cases and thresholds were unchanged.

## Local performance and replay

The [six-turn workload](../../tests/Game.Application.Tests/RecruitmentPerformanceTests.cs) covers 1,160 economic localities, 1,000 characters and 20 armies in 20 factions. Ten armies have 17 units each and ten have 18, for a total of 350 units. Each turn checks 960 forecasts across 60 generals. Each ordering executes 120 study orders and 120 standing assignments. The 10 generals with room gain access to spears on the final turn. The forward and reversed runs both assert `d725bba514d62e9a5cbdc3ffff620df31b25d88411fc9095e092418ba5bc29ff` on each platform. After loading the forward run, the reports and the following 20 assignments agree. Read times are the highest per-general readings in each turn.

The separate local measurements below used the default processor count.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RecruitmentPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Fresh read (ms) | Cached read (ms) |
|---|---|---:|---:|---:|---:|
| Forward | 1 | 40 | 110.716 | 9.248 | 0.756 |
| Forward | 2 | 40 | 42.375 | 0.436 | 0.031 |
| Forward | 3 | 40 | 34.567 | 0.160 | 0.081 |
| Forward | 4 | 40 | 45.468 | 0.153 | 0.071 |
| Forward | 5 | 40 | 46.974 | 0.189 | 0.173 |
| Forward | 6 | 40 | 46.828 | 0.238 | 0.153 |
| Reversed | 1 | 40 | 26.980 | 0.146 | 0.028 |
| Reversed | 2 | 40 | 30.187 | 0.198 | 0.077 |
| Reversed | 3 | 40 | 39.335 | 0.169 | 0.083 |
| Reversed | 4 | 40 | 42.553 | 0.172 | 0.057 |
| Reversed | 5 | 40 | 32.242 | 0.148 | 0.151 |
| Reversed | 6 | 40 | 45.315 | 0.408 | 0.105 |

The six-turn workload round-tripped through a 149,502-byte compressed save in 778.645 ms for `SaveAtomic` and 476.875 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load budgets. Fresh and cached reads stayed below 50 ms.

### Separate war timing

The existing [ten-engagement war test](../../tests/Game.Application.Tests/WarPerformanceTests.cs) uses the previous aggregate forces without levies or detailed rosters. The comparison used Release builds on the same machine and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~WarPerformanceTests` with detailed console output. The prior [SP-06E report](SP-06E-EXACT-SHA-0deb2c1.md#separate-war-timing) records two time overruns under concurrent load. The isolated samples here cover only the resolution turn in milliseconds.

| Revision | Forward | Reversed |
|---|---:|---:|
| SP-07B | 417.941 | 287.337 |
| SP-07A parent | 464.646 | 223.750 |
| SP-07B repeat | 513.640 | 273.832 |

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-07B | 4,504.261 | 2,197.057 |
| SP-07A parent | 4,279.696 | 2,044.120 |
| SP-07B repeat | 3,970.250 | 2,161.649 |

Of these three samples, 0 saves and 0 loads exceeded five seconds. All three functional checks and expected checksums passed. The [previous SP-07A measurements](SP-07A-EXACT-SHA-eaa51f7.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `DOTNET_PROCESSOR_COUNT=6 ./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163831943607](https://github.com/klassic12672/three-kingdom/actions/runs/52918264754/job/163831943607) | macOS 15.8.3 arm64, `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Windows job 163831943241](https://github.com/klassic12672/three-kingdom/actions/runs/52918264754/job/163831943241) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each successful native export at `50f8d45` ran **2,735 Release tests** once across Simulation.Core (2,402), Game.Content (129), Game.Application (169) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `9882fe573f2585e5560ad12fd3aa9de164d9d15127fba2dbe646826d87274976` and manifest SHA-256 was `33529b156bb8900472d782e8b6e924aa2d3c7c35d5b2f6263103f031dde045c8`.

The local implementation import and export completed without Godot error diagnostics.

The hosted Mac logged one Godot error after importing and loading the editor layout, before the manifest was written. The message was `EditorSettings not instantiated yet when getting setting "export/android/android_sdk_path".` A separate strict check flagged the line. Independent log inspection confirmed that export, launch and upload all succeeded. No runtime error appeared. The local Mac and hosted Windows logs had no such diagnostic. GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52918264754/artifacts/18310303983) | 18310303983 | 207 | 86,732,468 | `01d25cff9eef0892f762b37b06b21e061a27ba8b82f6548726bcab4ee40c4f02` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52918264754/artifacts/18310858959) | 18310858959 | 203 | 92,529,841 | `ce89709cf340ed81ad9646b4c5f560bb170b0636c774eb4fdcd052588a89fc42` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `81c3e33f3c3aaa21b1d7474eda91cb001d4730698b1c8851c0b5ab967ea218c2` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `666aed38355559f385f822b7a29f04d164abdf86bb5ec6f5c99722388fca6259` | `2c24be479510552bd88102a2103c84a81baf923f567adaf16eefe4cf657d0c81` |
| `Game.Application.dll` | `265175effb89c3aea0195d964dc42fd249119aea608d82c60c6b8177ab8d899d` | `f758b8adfbd44359685c05b86b49e10e23667cab592adacf00b604e652a03186` |
| `Game.Content.dll` | `9016ad5311871fdf4b8c1a4a24026fdd2a422aafcacff70a90acc4ac02095ce1` | `d5291b76a103a9c84720b28e8f13afa03110182e5f15ae12a6904a63a351616e` |
| Godot PCK | `0dfa49d297439ef4eb7d5b873697665481cbb20758eb3cc2e7cbd6fb99e49d39` | `fb2ae8d02c8e00406d3e474eaaff06fd179c1498af1ac7d6f3f77824b1051bc2` |
| Build manifest | `33529b156bb8900472d782e8b6e924aa2d3c7c35d5b2f6263103f031dde045c8` | `3da677524202a76ad7280c3c3940e967888769523a14be798667733c651aae6c` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the recruitment register, general profiles, category rules, scoped requirements, assessments and schema 44→45 migration. Both content assemblies included recruitment and research catalog loaders. Application assemblies contained the recruitment query and private general and unit-type reports alongside the standing army and levy queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The forecasts check for an eligible recruiting culture. They do not guarantee enough people or resources to fill the requested unit. Recruitment spending, training, replacement and disbandment are future work. Dedicated controls and historical assignments have not been added to the 191 bookmark. Reference-machine performance, manual Windows playtesting and production signing remain separate checks under [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
