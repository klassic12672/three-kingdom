# SP-05G verification — coups, defections and independence

**SP-05G accepted.** Hosted verification finished on 2026-12-30 UTC. The [sixth workstream](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#sp-05g-coups-defections-and-independence) covers political challenges and their consequences. SP-05 remains at six of seven acceptance criteria. Integrating political conflict with the wider campaign war is still open. M2 remains active.

| Revision | Identity |
|---|---|
| Implementation | [`34dd12b57d8f74f21d98d4d9cbb8f9c19549a7ea`](https://github.com/klassic12672/three-kingdom/commit/34dd12b57d8f74f21d98d4d9cbb8f9c19549a7ea) |
| Parent | `b8839d50e89c6d83e205d969c265684a966adf2d` |
| Tree | `38e86cc0d791bde096d9a0989dec267d91c58ef0` |
| SHA-256 of `git diff --binary 34dd12b^ 34dd12b` | `c4f6e6cbe75fe8829bc6d65c5c7705c7187aeda43bef6fafad75abe7723e516e` |
| Push to `main` | [CI run 52865428392](https://github.com/klassic12672/three-kingdom/actions/runs/52865428392), attempt 1, 23:51:20–23:55:37 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Gate | Evidence |
|---|---|
| Preparation | [Decision tests](../../tests/Simulation.Core.Tests/CrisisDecisionTests.cs) exercise incompatible roles, missing and competing commitments, stale orders, changed access, death, imprisonment, reappointment and expiry. |
| Authority | [Consequence tests](../../tests/Simulation.Core.Tests/CrisisConsequenceTests.cs) replace court authority while retaining earlier rulings. A queued vote from the outgoing ruler cancels. The new executive adopts a reserve floor that constrains later allocations. |
| Military control | The named garrison and actual control of its station transfer together. Legal appointees, political service, personal property, local acceptance, stores and other stops retain their original values. Rival forces elsewhere do not defend this seat. |
| Recognition | A successful rebellion separates the bloc budget. The outside executive can recognize the new power only while the rebels still hold the seat with their garrison. Recapture before recognition suppresses the revolt. Admitting a defecting force or recognizing a breakaway increases the former parent’s treaty risk assessment. |
| Knowledge | [Observer tests](../../tests/Game.Application.Tests/PoliticalCrisisQueryTests.cs) cover undisclosed preparations, role-limited invitations, changed player control and outside authority. Public reports omit private evidence. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/CrisisSaveTests.cs) cover delayed orders, succession of court authority, an executive’s death, an unrecognized revolt losing its leader, recomputed invalid histories, replay, tier changes, recovery and diagnostic eviction. |

### Contests at one seat

A separate local Release probe used `CrisisDecisionTests.Ready` with each plan and the six strengths below. The fictional seat started at 500 local acceptance with no additional defenders, political standing, witness trust or imperial backing. The designated foreign ruler recognized each successful revolt in a subsequent turn.

| Troops | Support | Resistance | Coup | Defection | Rebellion |
|---:|---:|---:|---|---|---|
| 10 | 0 | 90 | Failed | Failed | Failed |
| 1,799 | 89 | 90 | Failed | Failed | Failed |
| 1,800 | 90 | 90 | Failed | Failed | Failed |
| 1,819 | 90 | 90 | Failed | Failed | Failed |
| 1,820 | 91 | 90 | Court seized | Defected | Recognized |
| 3,000 | 150 | 90 | Court seized | Defected | Recognized |

Each attempt ran from both the live preparation and a restored pre-launch snapshot. The paired simulations agreed on final checksums and authority. A repeat gave identical results for all 18 cases. The local appointee, acceptance and stores were unchanged. Only the defection and revolt transferred the army and the seat. These thresholds describe this fixture alone.

The independent decision tests also vary political and military support. With 1,800 troops, trust of 90 from the witness lifts the challenger’s score by 18. Reversing the direction of trust leaves the tie in place. At 1,600 troops an active imperial territorial appointment for the organizer at the contested stop adds 20 points. An appointment elsewhere adds none. Denunciation costs two prestige and one legitimacy. Those three lost points can reverse the outcome of a later challenge.

### Compatibility

Before editing, the parent produced the [27,584-byte schema-35 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-35-sp05f-history-backed.json) with SHA-256 `3062c84a9d2feaf285313d18ebb2a913c2a008ebb39bd08e188303baa0ea2a46`. Schema 36 adds an empty crisis register and system registration. The queued courier dispatch delivers its existing observation exactly once. In a separate comparison during development, the ten-year soak, council, relationship, diplomatic and intelligence workloads reproduced their prior schema-35 checksums before the expected schema-36 values were recorded.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 970 cases. The full suite includes 81 new simulation tests and 11 new application tests.

## Local performance and replay

The [Release workload](../../tests/Game.Application.Tests/CrisisPerformanceTests.cs) ran ten simultaneous defections with 1,000 fictional people in 20 factions. Five turns cover organization, access, attestation, admission and the attempt. A second simulation reverses the input order. The test asserts a common checksum on every platform, `00a2c146928ae22acd3aaba4d605f816e0a1301e807157fead401b98660e9512`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~CrisisPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Commands | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | Organize | 10 | 41.187 | 0.791 |
| Forward | OpenGate | 10 | 13.594 | 0.012 |
| Forward | Attest | 10 | 8.388 | 0.011 |
| Forward | Admit | 10 | 11.704 | 0.011 |
| Forward | Launch | 10 | 14.034 | 0.092 |
| Reversed | Organize | 10 | 12.518 | 0.014 |
| Reversed | OpenGate | 10 | 10.881 | 0.012 |
| Reversed | Attest | 10 | 10.320 | 0.015 |
| Reversed | Admit | 10 | 16.631 | 0.013 |
| Reversed | Launch | 10 | 13.540 | 0.015 |

The local implementation sample stayed below three seconds per turn and 100 ms per cached view. The 50-entry crisis journal round-tripped through a 37,187-byte compressed save in 479.491 ms for `SaveAtomic` and 149.227 ms for `Load`. Save timing excludes envelope creation.

### Separate large-save comparison

The [large relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) exceeded the five-second save target in these local samples. Load time stayed under five seconds. Each run passed its functional and checksum assertions. The parent run used its two production projects and application tests extracted from Git. All three used `dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output. The implementation runs reused the existing Release build.

| Local sample in execution order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-05G | 5,120.034 | 3,042.828 |
| SP-05F parent, extracted from Git | 5,500.166 | 3,240.204 |
| SP-05G, repeat | 5,895.921 | 3,477.628 |

[Earlier SP-05F measurements](SP-05F-EXACT-SHA-26c581e.md#separate-large-save-comparison) were below five seconds. The current samples leave the overall save performance issue open. They do not establish a cause. Compression, atomic readback checks and the five-second target remain unchanged.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163657321375](https://github.com/klassic12672/three-kingdom/actions/runs/52865428392/job/163657321375) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163657321887](https://github.com/klassic12672/three-kingdom/actions/runs/52865428392/job/163657321887) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `34dd12b` ran **1,755 Release tests** once across Simulation.Core (1,591), Game.Content (74), Game.Application (55) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `a6a952817a945bacb8262bc31ac05b66760bcfc41dbc00afbbbf12c49d853416` and manifest SHA-256 was `15a9e79a18c016914fd79076cc121e6d3cd9c57b4334ddda1ff8f6ddffab75e8`.

The first two local export attempts emitted the [known Godot Android SDK setting error](M0-EXACT-SHA-7f62a97.md) after editor import. The second also logged it after the export completion marker. The extra log check flagged both attempts. The export scripts, development signature checks, application launches and both language checks succeeded. A third run of the same scripts finished without the error. All three runs produced the same PCK and core application assembly checksums. Neither hosted implementation job emitted this error.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52865428392/artifacts/18288673009) | 18288673009 | 207 | 86,404,206 | `eb6ba285e78c1d4ec607f0eed4229364d70e912c70bd51020fbce309b977bbb3` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52865428392/artifacts/18288398904) | 18288398904 | 203 | 92,201,547 | `9cf048d687c6bbab44afc72165610755168bd8ea9f4165e7708fe7a80ef29e9e` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `4df85c736e151e29281acbabf94edb9002715332b76e8436f1c6505081f8f565` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `43704409788b94420091e16325599f7f5c7bce171731657e652eb0b0f82bd61c` | `ca7ba146a62888671cc181b0ce4639acd27874963a59bfae7ea25725b7b5bc78` |
| `Game.Application.dll` | `0303d84fcc417425da4f907629e2e5b0b1a9d8b0160add5b1cd9bb94e5210e5e` | `243cdf9be182d6549d6412b23a30d161eb234cde8246055674e10951b54a282a` |
| Godot PCK | `52cb2c435a23bcd74aa193105207aa708596558f1816826f17e9fc465ed50b49` | `cbd5d75e7ec4e2395a264107a080d42349eb3cfd8cfe8c23bff5974fc53dfb00` |
| Build manifest | `15a9e79a18c016914fd79076cc121e6d3cd9c57b4334ddda1ff8f6ddffab75e8` | `32304e2c3505cf9d174ea19ce4bc2e1ffa528ab7e0fbc23462cf5ba6c886fb37` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. The simulation assemblies included the crisis command and event, garrison mandate, provincial recognition, political aftermath and schema 35→36 migration. The application assemblies contained the crisis query, participation and recognition views. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The [political rules](../POLITICS.md#sp-05g-coups-defections-and-independence) distinguish the acting court executive from the formal roster and military allegiance from personal service. The fixture uses fictional participants. The 191 campaign map has no new historical assignments or crisis controls. Journal size grows with political decisions and contested-seat transfers. Physical Windows testing and release certification remain subject to [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
