# SP-05E verification — treaties and coalitions

**SP-05E accepted on 2026-12-30 UTC.** The [fifth SP-05 criterion](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) passes. Four earlier criteria remain accepted. Espionage and political integration with warfare are still open in M2.

| Revision | Identity |
|---|---|
| Implementation | [`b0454f975fc470926fbfa67e067d3823eb323242`](https://github.com/klassic12672/three-kingdom/commit/b0454f975fc470926fbfa67e067d3823eb323242) |
| Parent | `dbe31009fa337ddd8a4efc8a8d27284159e4fb4d` |
| Tree | `48dc7f33ee0d5d7ef832b1b66557e3dc11c05480` |
| SHA-256 of `git diff --binary b0454f9^ b0454f9` | `886d0c938845b84f756c84585bdc52b74d9686ef69412c932ce79d73b6df0841` |
| Push to `main` | [CI run 52785978217](https://github.com/klassic12672/three-kingdom/actions/runs/52785978217), attempt 1, 15:56:34–16:01:42 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Gate | Evidence |
|---|---|
| Negotiation | [Decision tests](../../tests/Simulation.Core.Tests/DiplomaticDecisionTests.cs) exercise counteroffers, fresh signatures, refusal, expiry, the offer limit, legal rights at a stop and the prevention of competing or circular vassalage. |
| Coalition | In the [river example](../POLITICS.md#contributions-breach-and-peace), B breaks its pledge and its separate-peace undertaking. C pays as guarantor. Cohesion falls to 20. The 50 units in the shared fund and 110 in the three balances preserve the initial total of 160. Tests also cover simultaneous payments, missed deadlines, withdrawal and unanimous peace. |
| Authority | [Succession tests](../../tests/Simulation.Core.Tests/DiplomaticSuccessionTests.cs) use SP-04 deaths to verify personal lapse, inherited tribute, the selected representative, a disputed outcome, no heir, a foreign successor and regency. The faction leader record stays separate. Capture and death can cancel a pending offer. |
| Knowledge | [Observer tests](../../tests/Game.Application.Tests/DiplomaticOfferTests.cs) check live control, transfer, loss of authority, private funds and cache invalidation when other agreements change the party's balance or risk. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/DiplomaticSaveTests.cs) cover pending and stale orders, tier changes, diagnostic eviction, modified event identities and decisions, rehashed invalid state, backup recovery and replay. |

Before editing, the parent produced the [32,739-byte schema-33 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-33-sp05d-history-backed.json) with SHA-256 `70435771ba31d0c7d8f5aabca5a7ef2658a1617ffab7159630062c1fee5684bf`. Migration to schema 34 preserves the delivered edict and pending acceptance. The diplomatic ledger and balances start empty. During development, an isolated comparison projected the ten-year soak, council and relationship workloads back to schema 33. All three reproduced their previous checksums before the new expected values were recorded.

## Local performance and replay

The [Release workload](../../tests/Game.Application.Tests/DiplomaticPerformanceTests.cs) ran ten simultaneous negotiations with 1,000 fictional people in 20 factions. The three turns cover proposals, final ratifications and payments. A second simulation reverses the input order. The test asserts a common checksum on every platform, `7daf8eab8b5eeb203b66446b178ce5c17ec4ef82dfcb68367313c98d86b324a9`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~DiplomaticPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Commands | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | Propose | 10 | 142.667 | 0.305 |
| Forward | Ratify | 10 | 19.941 | 0.014 |
| Forward | Pay | 10 | 53.117 | 0.036 |
| Reversed | Propose | 10 | 13.781 | 0.016 |
| Reversed | Ratify | 10 | 18.366 | 0.013 |
| Reversed | Pay | 10 | 12.342 | 0.017 |

The local implementation sample stayed below three seconds per turn and 100 ms per cached view. The 30-entry ledger round-tripped through a 25,350-byte compressed save in 550.634 ms for `SaveAtomic` and 568.044 ms for `Load`. Save timing excludes envelope creation.

**Open performance issue.** The separate [large relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) exceeded the five-second save and load targets on this Mac. The test passed its functional assertions and each revision’s expected checksum. The parent run used an isolated copy of its two production projects and application tests from Git. All three samples used `dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output. The implementation runs reused the existing Release build.

| Local sample in execution order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| Implementation | 10,496.010 | 5,436.536 |
| Parent, extracted from Git | 10,024.893 | 5,158.276 |
| Implementation, repeat | 9,902.773 | 5,271.223 |

Other CPU-intensive jobs were active during the comparison. These samples show the missed target on both revisions. They do not establish a cause or a whole-campaign performance result.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163386688578](https://github.com/klassic12672/three-kingdom/actions/runs/52785978217/job/163386688578) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163386689071](https://github.com/klassic12672/three-kingdom/actions/runs/52785978217/job/163386689071) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `b0454f9` ran **1,565 Release tests** once across Simulation.Core (1,427), Game.Content (74), Game.Application (29) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `ef6b26545affe262b7384f7b1bd9cd87972f5fc77f9f6cc648ea5cf9ed650c38` and manifest SHA-256 was `a15cdec67f7ae273e22b6b9593d524273017934d6416634843d4a8fb34c54cca`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52785978217/artifacts/18254479679) | 18254479679 | 207 | 86,325,870 | `427722305231b549d59da446aae1f7e3431853c0809e1394f618ce28e193db7e` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52785978217/artifacts/18254694620) | 18254694620 | 203 | 92,123,202 | `20158e2458b37cd2ab0875ec3d9fc548dc96b36688f6abaffc3604c541eed6c6` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `a6cea08d856fa47f66e62241cb9ceec7d9a254fd669c2f2731052db65b9fcddc` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `0387cb85f69d37ee514ab5119236e451545819eef8d29de5589747558b95188a` | `1c377af607ac101f909a8553db9da8bd865e166493a407a4a1b2a9fa9bcde462` |
| `Game.Application.dll` | `8492c20f9632fd472fa0141c44366031a099fd3f043caa699356bf6766c6cd0f` | `50fe59fe49d7f01f1efa0af5abee3eabdc2227474b69b05cd352bfcca4cd923c` |
| Godot PCK | `4491c07355386f6251725efc7e8a4f1b8eb8d507861c7b72b17953b161752ed2` | `c8ffd251d78fc2c28db15d06e4b612309ec822370f167799b2c34eea8e1bb913` |
| Build manifest | `a15cdec67f7ae273e22b6b9593d524273017934d6416634843d4a8fb34c54cca` | `ee897605d6eb7a91ce98ed888f67faa581587801d06a184fa258a9e008cbca78` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies contained the diplomatic command, event, treaty, charter, handoff and schema 33→34 migration. Both application assemblies included the diplomatic offer query and view. Each PCK had 26 checked entries and an embedded manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The package covers simulation and controlled reads. No diplomatic UI or new historical assignments were added. The [rules](../POLITICS.md#sp-05e-treaties-and-coalitions) describe the separate fund, legal effect and later war integration. Physical Windows playtesting and production release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
