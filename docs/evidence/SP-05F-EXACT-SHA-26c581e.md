# SP-05F verification — espionage and counterintelligence

**SP-05F accepted on 2026-12-30 UTC.** The [sixth SP-05 criterion](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) passes. Six of the seven criteria are met. Political conflict and campaign warfare still need full integration. SP-05 and M2 remain active.

| Revision | Identity |
|---|---|
| Implementation | [`26c581eda63d5d0aa7c750bfce4da6b7dd3e33ec`](https://github.com/klassic12672/three-kingdom/commit/26c581eda63d5d0aa7c750bfce4da6b7dd3e33ec) |
| Parent | `c082c18111a52b1339687860efe60c1ae6166d83` |
| Tree | `8f8adbc9ba984e0d1668769f9079f1dabceb533c` |
| SHA-256 of `git diff --binary 26c581e^ 26c581e` | `34f9c516ac10f33f3a4bded01488dab3ec57bd8573d616dd3064e2ba0d5dd142` |
| Push to `main` | [CI run 52860513694](https://github.com/klassic12672/three-kingdom/actions/runs/52860513694), attempt 1, 23:17:24–23:23:09 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Gate | Evidence |
|---|---|
| Recruitment | [Field decisions](../../tests/Simulation.Core.Tests/EspionageDecisionTests.cs) exercise the sponsor’s offer, the agent’s consent, service revision, directional trust, a voluntary approach to the defender, independent acceptance and the loss of people or cover. Distinct sponsors cannot use their own offers to discover another operation. |
| Intelligence | The tests reproduce accurate, partial and mistaken observations across seeds. Double service produces a deliberately false claim. The handler receives the recorded claim even if shipments changed the stores between observation and delivery. |
| Counterintelligence | [Disruption tests](../../tests/Simulation.Core.Tests/EspionageDisruptionTests.cs) cover contact consent and denunciation, empty patrols, competing orders, direct replay and an attempted dispatch under another faction’s name. Only an exposed operation adds diplomatic risk for the affected faction. |
| Knowledge | [Observer tests](../../tests/Game.Application.Tests/IntelligenceQueryTests.cs) check the list of disclosed missions, aging in transit, transfer of control, private activity counters, hidden allegiance, closed service and ended control. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/EspionageSaveTests.cs) verify a pending double-agent dispatch, tier changes, delayed orders, action chronology, diagnostic eviction, rehashed invalid records, recovery and prior source bytes. |

### Two outcomes at a depot

An agent invites a contact, who agrees. The invitation adds 15 suspicion and an attempt to interrupt supplies adds 45. In the unguarded case the total is 60. The pending 75-unit shipment cancels, stocks stay intact and dispatches can resume after seven days. Under a watch the detection check reaches 110. The spy is exposed before the interruption and the same shipment delivers 75. Separate tests verify that an incident raises the targeted ruler’s assessment risk by 15 without creating a treaty breach.

### What the handler could see

A separate local probe against the committed Release assembly used the three-faction test world with the two rulers, agent and storehouse from `EspionageDecisionTests`. For each root seed from 0 through 127 it ran a courier with and without an accepted offer of double service. The recruitment command was `command:test/spy/pass`. Each decision used its own turn. The ordinary path was recruit, accept, observe stores and send. The second path added offer and acceptance by the target before observation. The depot held 1,000 units, in the moderate band.

| Assignment | Reported band | Runs | First example seed |
|---|---|---:|---:|
| Ordinary, accurate | Moderate | 70 | 0 |
| Ordinary, partial | Unknown | 30 | 3 |
| Ordinary, mistaken | High | 28 | 4 |
| Double service, fabricated | Low | 128 | 0 |

In all 256 cases, displayed confidence fell from 61 to 47 over seven days. Reading the report after snapshot restoration produced the same view. A repeat of the local probe gave identical results. These are counts for the specified seeds and assignments. The role and accuracy labels are verification data hidden from the handler.

### Compatibility

Before editing, the parent generated the [27,057-byte schema-34 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-34-sp05e-history-backed.json) with SHA-256 `219dbe642bd3c926dfd0471a6c4d7c60dffe698c7b58372215a5d170768d89c6`. Schema 35 adds an empty espionage journal. All parties and signatures remain in place. The queued pledge transfers 40 units exactly once. In a separate local comparison during development, the ten-year soak, council, relationship and diplomatic workloads reproduced their prior schema-34 checksums before the expected schema-35 values were recorded.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 878 cases. The 83 new simulation tests and 15 application tests are included in the full suite.

## Local performance and replay

The [Release workload](../../tests/Game.Application.Tests/IntelligencePerformanceTests.cs) ran ten simultaneous missions with 1,000 fictional people in 20 factions. The four turns cover recruitment, consent, observation and delivery. A second simulation reverses the input order. The test asserts a common checksum on every platform, `c86fc7253a82113682925b7a16b6037f677291367818a6abe57cc9f3d345a314`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~IntelligencePerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Commands | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | Recruit | 10 | 19.487 | 0.048 |
| Forward | Accept | 10 | 12.101 | 0.016 |
| Forward | ObserveStores | 10 | 13.442 | 0.017 |
| Forward | Send | 10 | 9.122 | 0.018 |
| Reversed | Recruit | 10 | 8.256 | 0.020 |
| Reversed | Accept | 10 | 8.986 | 0.016 |
| Reversed | ObserveStores | 10 | 7.070 | 0.016 |
| Reversed | Send | 10 | 9.019 | 0.017 |

The local implementation sample stayed below three seconds per turn and 100 ms per cached view. The 40-entry intelligence journal round-tripped through a 29,031-byte compressed save in 178.143 ms for `SaveAtomic` and 65.546 ms for `Load`. Save timing excludes envelope creation.

### Separate large-save comparison

The [relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) had exceeded five seconds in an [earlier SP-05E run](SP-05E-EXACT-SHA-b0454f9.md#local-performance-and-replay). The following local samples all came in under five seconds. The parent run used an isolated copy of its two production projects and application tests from Git. All three ran `dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output and passed their respective checksum assertions. The implementation runs reused the existing Release build.

| Sample in execution order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-05F | 3,274.654 | 1,593.924 |
| Parent, extracted from Git | 3,407.640 | 1,656.977 |
| SP-05F, repeat | 3,282.048 | 1,573.585 |

These runs do not establish the cause of earlier slowdowns or guarantee whole-campaign performance under load. Compression, the five-second goal and atomic readback validation remain unchanged.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163640545661](https://github.com/klassic12672/three-kingdom/actions/runs/52860513694/job/163640545661) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163640546013](https://github.com/klassic12672/three-kingdom/actions/runs/52860513694/job/163640546013) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `26c581e` ran **1,663 Release tests** once across Simulation.Core (1,510), Game.Content (74), Game.Application (44) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `37a911b78dc7818ad4ac14a89290d222b59424dcd170b6c656c2a3cc5ea74093` and manifest SHA-256 was `3821fea70f37269f99cc622e3a4a04bedb317a44d9a9a6955cebf0f0fa3a9449`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52860513694/artifacts/18286936553) | 18286936553 | 207 | 86,360,820 | `4dcb780376320f4c5167f890982e779cd615a51673f1a1b7d95d62222c4a3f82` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52860513694/artifacts/18286384070) | 18286384070 | 203 | 92,158,178 | `d279fb57dea513af6ab1714a2e9cae8f04539703b08f17e49b12244ac2fe8150` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `0beca504b93924b4045a6b6834224db49864ed2e4ade527af0fd7ace2674bb65` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `272a5209a609526aa84390061a35ff1e22b917f13965de47d658a83233565336` | `c03dcc486f6d15d4b0accf07ccfcb35f5c2f439419fa3ad777cff709dd1ea0cd` |
| `Game.Application.dll` | `11bde3b172b9c44c3803e1ebe945cbe75d564a77de415da9da7b7eb379665f76` | `237e01b82ffa88b15c6107330b9355c18fbc5cd7134ee61245aa6484a8a55ec8` |
| Godot PCK | `381a1f916471fb8f1f74392b8f9213713391be1ff6e8cfa49bdf282d5d01b520` | `b3d4e839a0e027716e71768ef9d4d23bb34aa2670132330582ed582c03e64fa6` |
| Build manifest | `3821fea70f37269f99cc622e3a4a04bedb317a44d9a9a6955cebf0f0fa3a9449` | `d63dcb75932bb54367ec0c5eb012797ec4f15d55367caa84bc84a2e03a29297a` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies contained the espionage command, event, mission, observation, dispatch, counterintelligence watch and schema 34→35 migration. Both application assemblies included the intelligence query, report and role-specific views. Each PCK had 26 checked entries and an embedded manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The [rules](../POLITICS.md#sp-05f-espionage-and-counterintelligence) cover the simulation and controlled reads. The 191 data and map received no new characters or espionage UI. The authoritative journal grows with successful decisions. Coups, defections and the remaining political integration with warfare are later work. Physical Windows playtesting and production release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
