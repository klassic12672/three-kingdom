# SP-05C verification — faction court and reserve decisions

**SP-05C accepted on 2026-12-30.** The [third SP-05 criterion](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) passes. Holding an office grants the authority to propose or review a reserve policy. A ruler’s adoption constrains subsequent budget allocations. M2 and SP-05 remain active with four criteria open.

| Revision | Identity |
|---|---|
| Implementation | [`af18ea0544d8f61cc3ea79585ab459adfb708bbc`](https://github.com/klassic12672/three-kingdom/commit/af18ea0544d8f61cc3ea79585ab459adfb708bbc) |
| Parent | `789d17c44e92eeeb443ea5f2a8dc7f5ebd194562` |
| Tree | `b2151d74f95ef26e668fefc3332921c4301b2818` |
| SHA-256 of `git diff --binary af18ea0^ af18ea0` | `f9edf64da0de57c5d45f8cdb96e6d8f7635c8b7fffb6eddbd618bf6d55b1f49d` |
| Automatic push to `main` | [CI run 52757129554](https://github.com/klassic12672/three-kingdom/actions/runs/52757129554), attempt 1, 13:12:08–13:17:07 UTC |
| Tools | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Decision evidence

| Gate | Results |
|---|---|
| Offices | [Court decision tests](../../tests/Simulation.Core.Tests/CourtDecisionTests.cs) check eligibility, consent, independent review, dismissal, resignation, competing commands and loss of authority. A nominee cannot file before accepting. |
| Deliberation | An objection blocks access to the ruler. With one influence, the sponsor needs explicit active patronage from the ruler to appeal. Higher earned influence permits an ordinary appeal. The ruler may reject either route. Both officers’ standing reflects the result. |
| Campaign effect | A reserve of 100 and adopted floor of 40 allow a grant of 60. An earlier queued grant of 61 cancels at resolution and a new 61 request fails submission. Replaying a formerly valid over-limit grant against the new ruling fails atomically. The [SP-05B treasury](SP-05B-EXACT-SHA-e4a6243.md) remains the single owner of fund movements. |
| Knowledge | [Council view tests](../../tests/Repository.Tests/CouncilViewTests.cs) check nomination privacy, access before and after review, change of control, captivity and cache invalidation when reserve or patronage changes without a court revision. |
| Persistence | [Court save tests](../../tests/Simulation.Core.Tests/CourtSaveTests.cs) cover pending decisions, replay, tier changes, interleaved grants and rulings, retained and evicted diagnostics, corruption and backup recovery. A grant may invalidate a queued adoption. A later loss of patronage preserves a legitimately discounted appeal. |

The [schema-31 fixture](../../tests/Simulation.Core.Tests/Fixtures/save-schema-31-sp05b-history-backed.json) was serialized by the clean parent before editing. The 19,278-byte file has SHA-256 `a44329511c765392760afa67f242439676c0f2a6199da3bab4c93fc55f9ef9d3`. Its stored checksum is `62543a0e89236956adcf5fb5690fbaa7a66224d28813060dbfb80eb7e30d132b`. Migration to schema 32 preserves the pending autonomy approval and existing service and creates only the empty court snapshot and its registration. Approval still remits the promised 20 units from a 70-unit treasury.

An isolated local comparison projected the two legacy workloads to schema 31 before updating current expectations. The existing checksums matched. The full suite verifies the new values.

| Workload | Schema 31 | Schema 32 |
|---|---|---|
| Ten-year soak | `ddc73b6704b7fa8cdeadf92980275344f5af64a8cd3f0954545f3d1054322661` | `dec18a157a295e7d1c125953d3410e0c5f09ce535900739391f47ba4667cb1a1` |
| SP-04 character workload | `56f4d37b65d0aeb2b66461fb325b9a4e37c5bb3a020b1420aed1d49f58dd7879` | `668c653c8bcf664104499a6510cc08e23b76620dd145008a5d4f8db76691464e` |

## Council workload

The [Release test](../../tests/Game.Application.Tests/CouncilPerformanceTests.cs) uses seed 20261230, 1,000 fictional people, 20 courts and 200 subfactions. After two appointments per court and independent review, ten rulers adopt an 8,000-unit floor and ten reject it. Each starts with 10,000 units and receives ten requests for 250 to resolve. Each adopting court cancels two grants, leaving 8,000. Each rejecting court leaves 7,500. Reversing submission order gives the same final checksum `1288ef7b9940efc6b6f6efbe47c70e818215c6da8d189d207634929c07d0f216` in the two runs. The hosted tests assert the same value.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~CouncilPerformanceTests --logger 'console;verbosity=detailed'
```

At the committed revision on an Apple M5 Pro with 64 GiB, macOS 27.2.1 arm64, all 16 turn samples were below 3 seconds and all cached reads below 100 ms. The longest turn took 40.170 ms. The longest cached read took 0.301 ms. Timing covers order submission and resolution. The cached read follows a separate initial access and excludes rendering, persistence and other campaign systems.

## Native verification

Before commit, 652 focused tests passed, followed by `./scripts/validate.sh`, `./scripts/test.sh Release`, Godot import, `git diff --check` and `git lfs fsck`. Independent reviews covered eligibility, revalidation of both ruling outcomes, reserve integrity, privacy and persistence.

| Platform | Procedure | Result |
|---|---|---|
| Local Mac | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163288305392](https://github.com/klassic12672/three-kingdom/actions/runs/52757129554/job/163288305392) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163288304945](https://github.com/klassic12672/three-kingdom/actions/runs/52757129554/job/163288304945) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export ran **1,453 tests** once across Simulation.Core (1,327), Game.Content (74), Game.Application (19) and Repository (33), with zero failures or skips. The .NET builds reported zero warnings and errors. Both hosted jobs imported the project, exported the native development builds, launched their executables and uploaded their artifacts. Runtime logs identified the implementation, 13 regions, 99 districts, 1,160 localities and `CHARACTER_INSPECTOR_READY`.

The first local import and the first local export each logged the previously observed [Android SDK settings diagnostic](M0-EXACT-SHA-7f62a97.md) after the editor step completed. The scripts returned success and the extra log scan flagged the diagnostic. Repeating import and export on the same source produced clean logs. Both local exports produced matching game pack and manifest hashes. The local development app passed ad hoc signature verification. The existing inspector passed `--headless -- --check-characters` with each of `--locale=ko-KR` and `--locale=en-US`, covering eight people, four sections, keyboard focus and 140% text. Local PCK SHA-256 was `7a9143d194b7b06a8cb0e138e40681ba08d39a8d913d3ce364e888ed932c39dd`, and manifest SHA-256 was `d89d15d8244f1b8e564ffd55b39a5e73bb2c0382313ffaea970401d9126177be`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Downloaded artifacts

Both ZIPs matched the Actions API and upload logs for ID, workflow, size and SHA-256. Both passed CRC and duplicate-path checks. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | ZIP bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52757129554/artifacts/18242249430) | 18242249430 | 207 | 86,248,612 | `bf3b8b6090a0da577282496af2cea54851f2c707fe7fcaec54634f145e80ae6e` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52757129554/artifacts/18243354684) | 18243354684 | 203 | 92,045,975 | `42e3f86373a38212b655ab77e16c31a0336c651423b894be8e249038d7d56f89` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `f331fc5c666071aaf36f669e3d7110f25502a3ea7157d8109225e6a2c5ffdff4` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `d7d041688100feec2a5d253cafcf66654f471ba046581fe736200d889d4b294f` | `a171d511d6e3b679cdd102e09d5efd3d567adb3b396f49def90e955f6c270bc9` |
| `Game.Application.dll` | `1c8c9d0d60d2a41a9d28fcbd3d8ad9c74c35b748af37922ede874b01bb765e62` | `7e4868c55e4735851f5f634a2971ca116dcbae0a1b4d859429e282715dee1577` |
| Godot PCK | `e5de4c240c1b5147992368eb0f61ea1905b1d94bd965c8fe8bfc7465e6e99e8e` | `64e984a6161ebbe939f7098a2c8fb89574d58a8bb1d2626869ec164bc1b715fc` |
| Build manifest | `d89d15d8244f1b8e564ffd55b39a5e73bb2c0382313ffaea970401d9126177be` | `756aa06052cc507f4a32aabf4a7ef5091c392d3375b1395f5087e91da251e46e` |

Static inspection confirmed Mach-O arm64 and PE x64 headers, the court state, tenure, proposal, ruling, command, event and migration symbols in `Simulation.Core.dll` and the council read model in `Game.Application.dll`. All 26 PCK entries per platform passed their stored checks. The embedded and external manifests matched byte for byte within each build and agreed with the runtime metadata. The generated character and geography data matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after Windows line-ending normalization. The native jobs reported 1,324 records and 2,998 translations at registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The package implements faction court logic and controlled reads. No new council screen or historical appointments are included. Imperial directives, legal grants, diplomacy, espionage and war integration remain open. The [platform policy](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) retains physical Windows and production release gates.
