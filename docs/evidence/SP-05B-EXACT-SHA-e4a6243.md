# SP-05B verification — subfaction officers, funds and internal autonomy

**SP-05B accepted on 2026-12-30.** The second [SP-05 criterion](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) is met. A recognized subfaction can settle aid with its own leader and steward. The other five criteria remain open. M2 and SP-05 are active.

| Revision | Identity |
|---|---|
| Implementation | [`e4a62435333623917b73f6d1feb5a9f6fec221ba`](https://github.com/klassic12672/three-kingdom/commit/e4a62435333623917b73f6d1feb5a9f6fec221ba) |
| Parent | `050fccdac092d729ec9017d2ef09a2d2d1675c43` |
| Tree | `0a5d74f2e5fb46a9bcba1bf1207ad50ea9d6f5be` |
| SHA-256 of `git diff --binary e4a6243^ e4a6243` | `a1d2fdbb269187d0626a381c90f6a47e0dfc0f727b003938c4b09d1f4cd57e80` |
| Automatic push to `main` | [CI run 52752166746](https://github.com/klassic12672/three-kingdom/actions/runs/52752166746), attempt 1, 12:41:46–12:46:12 UTC |
| Tools | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance

| Gate | Direct evidence |
|---|---|
| Officers and authority | [Decision tests](../../tests/Simulation.Core.Tests/SubfactionDecisionTests.cs) cover nomination, consent, rejection, resignation, dismissal, interruption by death or capture, and the prohibition on self-approval. |
| Budget and political choice | The [worked example](../POLITICS.md#sp-05b-officers-funds-and-internal-autonomy) ends with 40 units in reserve and 25 and 35 in the two treasuries. Before recognition, aid requires parent approval. After the pledge is approved, the steward’s endorsement settles aid. Tests also cover conflicting allocations, stale revisions and atomic rejection of a tampered transfer. |
| Information | The [controlled-view test](../../tests/Repository.Tests/CharacterInspectorTests.cs) limits access to drafts, nominations, balances and aid targets. It checks access again after control changes or ends. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/SubfactionSaveTests.cs) verify the frozen schema-30 input, schema-31 migration, pending approval, both sides of an aid transfer, tier changes, diagnostic eviction and recovery. Existing service orders survive migration. Legacy worlds receive no funds or recognition automatically. |

The [earlier local report](SP-05B-LOCAL-2026-12-30/README.md) records 620 focused cases and a separate eight-turn workload with 1,000 characters and 200 subfactions. The 29 paths and file hashes in its [input inventory](SP-05B-LOCAL-2026-12-30/inputs.json) match the committed inputs. The earlier app manifest identifies the parent. All package identities below belong to `e4a6243`.

On the committed implementation, the local probe ran 1,400 decisions across 20 factions, then repeated the run with reversed command submission. Both runs matched the earlier checksums after every turn. `Tools.Simulation compare` confirmed that the final saves both yielded `d6da1c857a65b61801be4a58bc6c38f4555fa4fae14a0372336340447dd5f760`. These are local workload results. An independent review confirmed the input hashes, test results and downloaded artifact identities.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Mac, Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163271584410](https://github.com/klassic12672/three-kingdom/actions/runs/52752166746/job/163271584410) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163271584079](https://github.com/klassic12672/three-kingdom/actions/runs/52752166746/job/163271584079) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each export validated content, ran **1,421 Release tests** once, imported the Godot project and produced a native development build. The .NET builds reported zero warnings and errors. All suites passed without skips across Simulation.Core (1,298), Game.Content (74), Game.Application (18) and Repository (31). Both hosted jobs uploaded artifacts. The smoke logs identify the implementation, 13 regions, 99 districts, 1,160 localities and `CHARACTER_INSPECTOR_READY`.

The local development app passed ad hoc signature verification. Headless input checks in Korean and English verified eight people, four sections, keyboard focus and 140% scaling in the existing inspector. The local PCK SHA-256 was `9e0c2f53da9775dd293c91e5e2d8abc2bd488122b5a83a9e2928190dc11c7209` and the local manifest SHA-256 was `bcdb0e70d2868bf7c44fcce9bb8672d67ee2e792ec2f2002ae0afe0181af8392`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Downloaded development builds

The run, job logs and artifact API identify the same implementation. Both downloaded ZIP files matched the recorded byte counts and SHA-256 values. Both passed CRC and duplicate-path checks. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52752166746/artifacts/18241213146) | 18241213146 | 207 | 86,218,470 | `e064e89ac4f0a59b6e24a5865c9326b2dbd1df198d7841c84b97c2aed39d7979` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52752166746/artifacts/18241053441) | 18241053441 | 203 | 92,015,800 | `4a964e90dd65f18e0b6e4037ec7088108fcabb52d32785841d3161f49838300a` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `ba29f126d8b8f7c2e3e49fc85d41b809a5c73dec30c6690e2e73f2c6ad82bb0b` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `c0f56fc06dad38a0ce643977f88e061ef3fee064d392932cd9c9924cc8a442a2` | `911c3dc6bf0cd839d7b833dbcd8b4dce5c0edff43d05b32f6e6a9dbdc69022cb` |
| `Game.Application.dll` | `15a38e448a4c69796f78212c4b41e27c76dd3b5087aaa52817c3318049840e27` | `cb50253c84dd3ce7d279be6d549486bf9be368ddb5157a6eb14e652a373ac733` |
| Godot PCK | `772cff1c9aa7f378a4dddf1ad488515703757f8caef5815f8eafb2ad8a545abb` | `d981c8d2d9cf5c7815125d7d0717674480e2b75884031b7df2bc1944384dbbb1` |
| Build manifest | `bcdb0e70d2868bf7c44fcce9bb8672d67ee2e792ec2f2002ae0afe0181af8392` | `b13d6135b4183bddbb8806bc3a5ac2ec18875d0afd53dab607cce3cfdf488129` |

Static inspection verified Mach-O arm64 and PE x64 executables. Both simulation assemblies included the governance state, decision and event payloads, autonomy grant and 30→31 migration. The application assemblies included the controlled query and subfaction brief. All 26 PCK entries in each build passed their stored checks. The embedded and external manifests matched byte for byte in each build and agreed with the runtime log.

The generated character and geography files matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after Windows line-ending normalization. The campaign textures, relief shader and source notice were present. Both jobs validated 1,324 records and 2,998 translations at registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

This evidence covers simulation and controlled reads. It adds no player controls, sovereign recognition or territory transfer. SP-06 remains blocked. Physical Windows testing and release signing retain their [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) gates.
