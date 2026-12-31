# SP-06C verification — civil administration

**SP-06C accepted.** Hosted verification finished on 2026-12-31 UTC. [Civil administration](../plans/SP-06-population-economy-administration-technology.md#sp-06c-civil-administration) meets criterion 4 of SP-06. The accepted criteria are 1, 4 and 7. Criterion 3 still requires functioning institutions. SP-06 and M2 remain active. SP-07 and SP-08 remain blocked.

| Revision | Identity |
|---|---|
| Implementation | [`d9404ecaf61580c982808bcf30469056300df61a`](https://github.com/klassic12672/three-kingdom/commit/d9404ecaf61580c982808bcf30469056300df61a) |
| Parent | `24ea9a65a60eb9848c7e1d4adaf7cee3f1a84052` |
| Tree | `4c7640cf2b1ea64691efed5ef7cec3c48ce585dc` |
| SHA-256 of `git diff --binary d9404ec^ d9404ec` | `c56955c2c9dd9808a0138ae263bea600c1df208bdd79e894183d94d648a7889b` |
| Push to `main` | [CI run 52889831332](https://github.com/klassic12672/three-kingdom/actions/runs/52889831332), attempt 1, 02:54:46–03:00:04 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

The [civil rules](../ADMINISTRATION.md) connect appointments, tax authority, effective local acceptance and land revenue to the campaign. These examples use fictional officers, holdings and coefficients.

| Gate | Evidence |
|---|---|
| Authority | [Decision tests](../../tests/Simulation.Core.Tests/AdministrationDecisionTests.cs) check executive nomination, consent, exclusive appointments, dismissal, resignation, stale orders and invalid event proposals. |
| Campaign effects | [Integration tests](../../tests/Simulation.Core.Tests/AdministrationIntegrationTests.cs) compare direct, appointed and interim output. They exercise military capture, a coup, change of service, occupation, restoration, rebellion and recognition. |
| Private rights | [Succession tests](../../tests/Simulation.Core.Tests/AdministrationInheritanceTests.cs) use actual SP-04 inheritance, custody, disputed succession, absent heirs and an heir outside the civil roster. |
| Information | [Observer tests](../../tests/Game.Application.Tests/AdministrationQueryTests.cs) distinguish executives, nominees, administrators, grant holders and heirs. They check current control, cached report invalidation, appointment labels and private balances. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/AdministrationSaveTests.cs) check the exact schema-39 migration, receipt history, conflicting orders, forged claims, tier transitions, diagnostic eviction and recovery. |

### Criterion 4. Consequences of land grants

In the same four-day valley example, the local market realizes 160 in sales at 250 per thousand. Every row accounts for 40 in gross tax. An additional Release probe reopened a save from just before the tax order and checked the final state against an uninterrupted run.

| Civil arrangement | Leakage | Retained by beneficiary | Remitted to faction |
|---|---:|---:|---:|
| Appointed officer without a grant | 0 | 0 | 40 |
| Personal grant | 0 | 10 | 30 |
| Tributary grant | 0 | 20 | 20 |
| Integrity 250, commitment 700, no grant | 9 | 0 | 31 |

The beneficiary can invest ten coins to raise effective acceptance from 500 to 550. Revocation then reduces it to 450 for a lifetime grant or 350 for a hereditary grant. Future payments stop. The underlying acceptance remains 500. The title and accrued income remain separate from the faction treasury and private wealth.

Selected succession transfers the SP-04 estate. The heir must receive executive confirmation before a hereditary share resumes. A lifetime grant ends. Neither the office nor the former owner's spending balance follows title automatically. A disputed succession, no successor or an unlisted heir leaves an unresolved hereditary right. A queued grant remains loadable across succession and cancels when its old authority is no longer valid.

### Compatibility

The [exact schema-39 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-39-sp06b-history-backed.json) contains 32,963 bytes with SHA-256 `bc1913b2ab66735ff881e0a560b955a7e2f138fb71342b3c36592351e43437df`. It was produced with the parent binaries. Schema 40 adds an empty administration register. The existing two economic receipts, fractional harvest and balance of 70 survive. The pending rate change executes once, bringing the balance to 114. The next economic receipt matches the parent checksum `b69c4d5c1971649ff3e92e33fe517a3910a58659b789237c0cf536a462542b7c`.

Before changing the expected checksums, a separate run projected the ten-year soak, council, relationship, diplomacy, intelligence, crisis, war, population and both economic workloads back to schema 39. All ten reproduced their parent assertions.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 1,373 cases. The suite adds 78 simulation and 15 application cases.

## Local performance and replay

The [workload](../../tests/Game.Application.Tests/AdministrationPerformanceTests.cs) uses 1,160 localities, 116,000 residents, 1,000 characters and 20 factions. Ten officers per faction complete four turns of nominations, acceptances, delegations and rate changes. Both submission orders reproduce the asserted checksum `380088346d18c2e8b3a04e0fb83dc7eddb3be79ed2c5b2796d18e90c9b7a6b51` on each tested platform.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~AdministrationPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Player orders | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | 1 | 200 | 125.684 | 0.556 |
| Forward | 2 | 200 | 54.836 | 0.025 |
| Forward | 3 | 200 | 37.136 | 0.011 |
| Forward | 4 | 200 | 47.017 | 0.009 |
| Reversed | 1 | 200 | 60.567 | 0.014 |
| Reversed | 2 | 200 | 48.260 | 0.013 |
| Reversed | 3 | 200 | 39.815 | 0.011 |
| Reversed | 4 | 200 | 44.320 | 0.009 |

The four-turn workload round-tripped through a 144,080-byte compressed save in 772.968 ms for `SaveAtomic` and 449.177 ms for `Load`. Save timing excludes envelope creation.

The local sample met the three-second turn and five-second save and load targets. Cached readings stayed below 100 ms. The existing 52-week regression covers SP-06B with an empty civil register. The four-turn workload does not establish long-term performance for thousands of active appointments or performance on the M2 Pro reference hardware.

### Separate large relationship save

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) also ran on the same machine. This independent test has no seeded population register. The parent sample used the two production projects and application tests extracted from Git. The three samples used Release builds and `dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output.

| Local sample in order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-06C | 4,619.409 | 2,450.727 |
| SP-06B parent | 4,519.969 | 2,179.620 |
| SP-06C repeat | 4,593.891 | 2,320.616 |

The three isolated samples each saved and loaded in under five seconds and reproduced the expected checksums. During the earlier instrumented comparison of ten workloads the relationship save took 5,802.801 ms and the load took 3,495.585 ms. The [previous SP-06B measurements](SP-06B-EXACT-SHA-0485e2a.md#separate-large-relationship-save) also show substantial variation. The samples do not isolate the cause. The overall save budget still needs monitoring under load.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163738872610](https://github.com/klassic12672/three-kingdom/actions/runs/52889831332/job/163738872610) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163738872414](https://github.com/klassic12672/three-kingdom/actions/runs/52889831332/job/163738872414) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `d9404ec` ran **2,158 Release tests** once across Simulation.Core (1,944), Game.Content (74), Game.Application (105) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `30f7426805eee53810cf5c60d8442b910e49bc51261d373cc21e178c93fd6e40` and manifest SHA-256 was `843207ff32934b817bd3a9fa75d7ec390c0b0139bd6198d4083526643bdb3e26`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52889831332/artifacts/18298772755) | 18298772755 | 207 | 86,577,380 | `07af322e145deb6d854fd38d90943ab47fae1ee7df426088e114cd2596d64094` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52889831332/artifacts/18298458540) | 18298458540 | 203 | 92,374,730 | `23f9c9f5cf0f516b97da49a346ad14ec34cbb5a11050487a67a013bccff067e7` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `04b01308654a540e2d81b267db9e9b8bb240b8fa365934b93b5fc1ff45938a32` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `d0bee1f2e28aec3d7e850aa9519de02477924ed90892d18858bd8def00b4f00b` | `750fadc9af3d2aa67314172fa703c77ea7a5980834f590e702204ede5c393c1a` |
| `Game.Application.dll` | `0537747b3c36dbce69fa8edc8ba5ec97e891b070d3e5ae2b434e6a1a9f13c680` | `89e100994d6e4e4d83adf60d20481350a199b1ee95eca41a9ccdfe270383c1d8` |
| Godot PCK | `c2f35300e14c598e22bfc8055b8c7664ad7484e9a12502b619379534350fdf1d` | `393ddcf35d44974130424b5b7dc0489a625f8c1695aaa922d042541d82ad6b58` |
| Build manifest | `843207ff32934b817bd3a9fa75d7ec390c0b0139bd6198d4083526643bdb3e26` | `d29d74d1f4d6c4ec0aa36ca5c400698964cc76ddcb04e5d9b626c9d5906623b3` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the economy, administrative sites, civil decision command and event, civil mandate, land grant, remittance statement and schema 39→40 migration. The application assemblies included the administration query, civil operations view, administration view and existing economy and population queries. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

This package adds no dedicated administration screen or new historical assignments. Institutions, construction, recruitment and research remain open. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
