# SP-05A verification — political membership and faction service

**SP-05A accepted on 2026-12-30.** [SP-05](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md) remains active in M2. Its first criterion covers a character leading a personal retinue while serving a different faction. This package proves that behavior in the simulation and controlled read model. It adds no historical allegiances or player controls to the existing map.

| Identity | Value |
|---|---|
| Implementation | [`3ad52ca87ad9cad0c699b2195541829341046f34`](https://github.com/klassic12672/three-kingdom/commit/3ad52ca87ad9cad0c699b2195541829341046f34) |
| Parent | `ca7d7b8d1b38f41dba706291dd95bf85510c33a4` |
| Tree | `894e5a43e0a93aa6c438fe3f28d57e6b588147a8` |
| SHA-256 of `git diff --binary 3ad52ca^ 3ad52ca` | `2dc7bfc1bc7b7c01f39da3ffdff22a46aaf6096bfe9eee8169abd0f2a7f45440` |
| Automatic push workflow | [CI run 52732525627](https://github.com/klassic12672/three-kingdom/actions/runs/52732525627), `main`, attempt 1, 10:38:16–10:44:07 UTC |
| Tools | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Check | Observed result |
|---|---|
| Retinue, service and control | [Domain tests](../../tests/Simulation.Core.Tests/PoliticalServiceTests.cs) establish personal employment and an active retinue with a follower’s trust, respect and obligation. The bloc leader accepts another faction’s offer. Career, character, relationship and geographic snapshots remain unchanged. |
| Authority and conflict | Missing leadership mandates, duplicate or incompatible primary affiliations and unauthorized decisions fail. Competing acceptances resolve deterministically by campaign priority and only one service can be active. Decline, withdrawal, resignation, dismissal and re-offer all advance the pair revision. |
| Failure handling | Custody, incapacity and death invalidate stale replies. A dead leader's pending invitation cannot be accepted or declined. The deceased officer's records remain historical. Reusing another service's retained source, changing event IDs, editing results or altering affected IDs cannot commit a partial change. |
| Knowledge | The [repository test](../../tests/Repository.Tests/CharacterInspectorTests.cs) overlays fictional political groups on the X1 fixture. An officer sees only their own service. The hiring leader sees their faction's two invitations. An unrelated leader sees neither. Control transfer recomputes the view and ended control hides it. |
| Persistence | [Schema and save tests](../../tests/Simulation.Core.Tests/PoliticalServiceSaveTests.cs) cover exact legacy authentication, missing or premature state, manifest-independent political records, pending replay, tier changes, episode continuity, command eviction, recomputed false revisions and recovery without overwriting the primary. |
| Platform | Both native jobs completed the full suite, import, development export, smoke and artifact upload. Both downloaded packages passed inspection. |

[SP-03](../plans/SP-03-campaign-map-regions-routes-supply.md) and [SP-04](SP-04X2-COMPLETION.md) supplied the geographic and character foundations. Independent reviews identified cross-pair command reuse, replies after leader death, legacy standalone registration and inconsistent retained diagnostics. Each correction has regression coverage. No locked rule or ADR changed.

## Save compatibility

The [frozen schema-29 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-29-x2-history-backed.json) was generated before the code change on the clean parent using the schema-28 F9 fixture, its pending condition step, a resolved wound and a pending relationship action. The 13,464-byte file has SHA-256 `33b928c6fb875e4bc310138e0a7af38dfa94d4ad3d6e6525f9de44469d1c2f81`. Its snapshot checksum is `6a032ed9213dbe983551df9456f03bd5bb849f907bea54ddf922c34f466f7a0e`. Migration to schema 30 adds an empty `politics` graph and one `simulation.politics@1` entry. The source, diagnostics and pending order are preserved.

During development a separate local harness projected the two golden workloads into the schema-29 checksum format. Both matched their previously committed values. The unfiltered tests assert the new checksums on both hosted platforms.

| Workload | Schema 29 projection | Schema 30 |
|---|---|---|
| Ten-year, 1,000-entity soak | `d3b27aa7c4349a025f274e2386143af8d9ee4fa3fc2c5a8c6941b4d51d261799` | `35e3150a3007d5790e4c6ab1cb780ed380b4ff9973ec6ea024a205f3fbfe2351` |
| SP-04 integrated character fixture | `8e370d5455153888d804760671cd63254ba28d6e5a38ad4d7675e53db35e4c21` | `a71abfdf78c38c9cb903d7224dedf20305a16a3cc540f648ccb91116d34e2fde` |

## Local verification

Local checks ran on an Apple M5 Pro with 64 GiB on macOS 27.2.1 arm64. Before commit, `./scripts/validate.sh`, `./scripts/test.sh Release`, `./scripts/import.sh`, `git diff --check` and `git lfs fsck` passed. The final focused run passed 590 cases including 29 political service and migration cases.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~PoliticalServiceTests|FullyQualifiedName~PoliticalViews|FullyQualifiedName~SchemaMigrationTests|FullyQualifiedName~SaveStoreTests|FullyQualifiedName~RelationshipPerformanceTests|FullyQualifiedName~ArchitectureBoundariesTests'
```

At the committed revision, `./scripts/export.sh macos development` repeated the full suite, import and export. `./scripts/smoke.sh macos` launched the delivered executable. Local ad hoc signature verification passed. The 207-file app export had PCK SHA-256 `441a668ce0f3aaeb6444d7336ceb55f8ae498f1b330c64af6fac83158c543790` and manifest SHA-256 `d0473c1d303df558c50fa55d336355658b7e833029797784b68433e2ee6d7e45`. Both `--headless -- --check-characters --locale=ko-KR` and the equivalent `en-US` probe passed for eight people, four sections, keyboard focus and 140% scaling. These checks exercise the existing inspector.

### Additional service workload on this Mac

A local Release probe referenced the committed application and simulation assemblies. It used seed 20261230 and 1,000 synthetic characters across ten factions with one bloc each. From 191-01-01 the next faction in a ring offered service to each of the 990 non-leaders, who accepted in the next turn. In turn three, even-indexed officers resigned and odd-indexed officers were dismissed. Each turn saved and loaded the world and checked all 990 pair revisions. Reversing submission order produced the same checksum after every turn.

| Action count per turn | Ordered ms | Reverse ms | Checksum after reload |
|---|---:|---:|---|
| 990 offers | 254.688 | 52.083 | `373d43119329820c9cbbb6642df9042993525dc7a828c7584f8b0fd1779ba1cf` |
| 990 acceptances | 408.137 | 70.826 | `06e86e317f3851217534f4e21220c25dc042c0030e8c069104b51391249c78ac` |
| 990 resignations or dismissals | 73.486 | 66.243 | `b0cf436f483bb376e3692aee55cde05aef33ef3a55fb6c8237920ec56b5b5f3e` |

Timing includes command submission and turn resolution. It excludes persistence. The slowest separate read of a faction leader’s political situation took 8.319 ms. These samples cover the current service workload only. Court and diplomatic performance remain open.

## Hosted verification

| Job | Environment | Commands | Result |
|---|---|---|---|
| [163205362011](https://github.com/klassic12672/three-kingdom/actions/runs/52732525627/job/163205362011) | macOS 15.8.3 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [163205361379](https://github.com/klassic12672/three-kingdom/actions/runs/52732525627/job/163205361379) | Microsoft Windows Server 2025 10.0.26100 x64 | `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export ran **1,391 tests** once across Simulation.Core (1,269), Game.Content (74), Game.Application (18) and Repository (30). Both .NET builds reported zero warnings and errors. There were no failures or skipped tests. Each smoke log reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities. Both manifests identify the implementation and correct platform. The registry retained 1,324 records and 2,998 translations with checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

### Downloaded artifacts

Both ZIPs matched the upload logs and Actions API for name, workflow, revision, ID, size and digest. The archives passed CRC and duplicate-name checks. GitHub recorded expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52732525627/artifacts/18233831065) | 18233831065 | 207 | 86,196,101 | `64ac13a1cfc87cbda49c431145a91b4f4ed8f26f375ebb0720c09fc437a078d2` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52732525627/artifacts/18234091016) | 18234091016 | 203 | 91,993,430 | `7272efee62a20f11fd71135c16e4c66d18e6cbc804c8b346277ad35497a70b50` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `c3c7b0e8c83e4c5b6ff6b0f811bb7360d4522ad93cc454fe0badb0fddf357202` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `a091b85c6b025f0eb9fff9567e11e94817ea203dcb578d23dedf9dfbda4045dc` | `7790d8401979e32cc4c439587d42f87246f63e17b67b7da3c04a91496ee7600a` |
| `Game.Application.dll` | `04413da5ed5d5122fcf1fe0b01c3bbdd070b14113c5621dce6a981b4fce08c74` | `eb5bb53cc9a1cd3d5a488904767ba07b267b7799503c785316e26b7946ffc274` |
| Godot PCK | `aaba440ff48ffd7c9eba906a3c8c6209c7f17b647ad7072292e52428d5097e20` | `cdb0dff751c5eda660c763519d4ad9841bec0579e4857794484cbd308170dd13` |
| Build manifest | `d0473c1d303df558c50fa55d336355658b7e833029797784b68433e2ee6d7e45` | `5ed17448abe41e7670f8efd948b68f3477c19453d302d7c4ae7fb0b3bbb2242f` |

Static inspection confirmed native Mach-O arm64 and PE x64 headers. Both `Simulation.Core.dll` files contain the service contracts, political state and 29→30 migration. Both application assemblies contain the political query and view. All 26 PCK entries passed their stored checks. Embedded and external manifests matched byte for byte within each package. Character and geography JSON matched the existing [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after Windows line-ending normalization.

## Boundary

The remaining six SP-05 criteria stay open. No treasury, agenda, autonomy, court, imperial, treaty, spy, coup or war system has been accepted here. SP-06 remains blocked. Physical Windows and release gates retain their [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) requirements.
