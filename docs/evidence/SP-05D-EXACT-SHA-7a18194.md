# SP-05D verification — imperial authority and legal grants

**SP-05D accepted on 2026-12-30.** The fourth [SP-05 criterion](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) passes. A recipient’s compliance can create an imperial right while an existing local appointee and a rival controlling faction stay in place. M2 and SP-05 remain active with three criteria open.

| Revision | Identity |
|---|---|
| Implementation | [`7a181949fdc0049d955f9d0b659d5b7bbfae9ce6`](https://github.com/klassic12672/three-kingdom/commit/7a181949fdc0049d955f9d0b659d5b7bbfae9ce6) |
| Parent | `c754013f2fc21e616f1d51a71639eb5e436d1bb1` |
| Tree | `0e01451b0cf7d57ee6f925b79c8b8a6115fbe823` |
| SHA-256 of `git diff --binary 7a18194^ 7a18194` | `c776da18f085470c6b84a2e6dfbf2b77e3905aa56c94182b076643bed95ac288` |
| CI triggered by push to `main` | [CI run 52765734991](https://github.com/klassic12672/three-kingdom/actions/runs/52765734991), attempt 1, 14:03:25–14:08:37 UTC |
| Tools | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Gate | Result |
|---|---|
| Authority and procedure | [Decision tests](../../tests/Simulation.Core.Tests/ImperialDecisionTests.cs) exercise direct and proxy issuance, custody, seat control, seal challenge and recovery, limits on trust and credibility, witness replacement, delivery, rejection and disputed impressions. |
| Legal effect | The same tests cover noble titles, civil offices, military honors and territorial appointments. Only an accepted edict grants a right. The tests compare geography (including armies), political membership, service, court, treasury, personal resources and relationships before and after acceptance. |
| Information | [Observer tests](../../tests/Repository.Tests/ImperialViewTests.cs) cover witness, courier, recipient and outsider visibility, custody and transfer of control. A public award can identify a legal claimant without disclosing custody or confidential proceedings. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/ImperialSaveTests.cs) cover pending compliance, grant replacement after death, diagnostic eviction, invalid sources, backup recovery, tier changes and both same-day dispute checks. Loss, recapture and loss of the seat produce distinct automatic review identities. |

The [earlier local report](SP-05D-LOCAL-2026-12-30/README.md) records 701 focused tests and identifies the parent in its working-tree manifest. All 35 files in the [input inventory](SP-05D-LOCAL-2026-12-30/inputs.json) match the implementation commit. The SHA-256 of that inventory is `91cfd007611bfb50417d15881c55efbcd7a4c293ca6feb76ca4b6418972e42eb`.

The territorial probe was repeated locally against the committed Release assembly. All [ten saved outcomes](SP-05D-LOCAL-2026-12-30/cases.json) matched their earlier checksums. Both accepted appointments produced claims. A refusal by the recipient or witness, an incorrect seal impression or a challenge to the seal prevented a claim. The rival controller and local appointee were unchanged, and local acceptance remained 520 of 1,000. The probe used fictional test assignments.

The [frozen schema-32 input](../../tests/Simulation.Core.Tests/Fixtures/save-schema-32-sp05c-history-backed.json) contains 45,630 bytes with SHA-256 `0b38bf1d7bdd753547860fbce64dea11e56cc3faeb75d7f27a6b03405726d7f2`. Schema 33 preserves the two occupied offices and pending reserve ruling while adding an empty imperial register. No emperor, seal or grant is inferred during migration.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163317524398](https://github.com/klassic12672/three-kingdom/actions/runs/52765734991/job/163317524398) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163317524852](https://github.com/klassic12672/three-kingdom/actions/runs/52765734991/job/163317524852) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `7a18194` ran **1,502 Release tests** once across Simulation.Core (1,374), Game.Content (74), Game.Application (19) and Repository (35). The .NET builds reported zero warnings and errors. There were no failed or skipped cases. Both hosted jobs completed Godot import, export, launch and upload. The runtime manifests identify the correct commit, tools, architecture and registry. The smoke logs include `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed ad hoc signature verification with `codesign --verify --deep --strict artifacts/exports/macos-arm64-development/ThreeKingdom.app`. The existing inspector passed `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight people, four sections, keyboard focus and 140% scale. The local PCK SHA-256 was `7a0a5ea8d378b2d0729e4211caa3930db6ffadbbfbe8c6724c5cb059bd552f6e` and the manifest SHA-256 was `a6e1e99498066f83f0f75a8efb04632ecda2e435d06512aec31c34f0270dfa94`.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Both downloaded ZIPs matched the run and artifact records for ID, implementation, size and SHA-256. Both archives passed CRC, path and duplicate-name checks. The file counts agreed with the upload logs. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52765734991/artifacts/18246852612) | 18246852612 | 207 | 86,285,160 | `00e7ded53cc2a2ed6d2f86df8f6d389ca5bf08c9b2a37d382372666de7237462` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52765734991/artifacts/18246628608) | 18246628608 | 203 | 92,082,464 | `eef6f4c85cb568f72183e7cacdcb74330f5643dbae7c15332d4913c2832b6fae` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `97b515664ea63702f394ec13a09af521299785eda1fbeb3650aae3bb37e47294` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `b994afc73f8ca015cc75527af931eb097884fd0661879b52490ebbdfebe60cb6` | `7730d9c3768845d0bddc4bd86c594c39dbbe7bf6b284fa5ffacbf1a7c2ad23bd` |
| `Game.Application.dll` | `cea84fa6dd49af126d5a9ee52daa5a8f912ce8d4bbeb6b40b17517b7b4d23db7` | `66a9460b8e68a12a1261b1c98a40a2d3668a69184ac1a579f7bc6e77ba142dfd` |
| Godot PCK | `07564f7580f578a74e216cb1387a80aa9d5db47fb7f4b08fc547e1b3cd2e8f2d` | `595e03ee56bf3cec22c1a4346f5ec678bfdd8f81c993a097c30ca2a1988b9de7` |
| Build manifest | `a6e1e99498066f83f0f75a8efb04632ecda2e435d06512aec31c34f0270dfa94` | `b653a7388952656dfb17e2955119846c4c0b6fe70f13f1c7b319a5b759fc5e4d` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the imperial institution, edict, command and event payloads, territorial claim and schema 32→33 migration. Both application assemblies contained the imperial query and award view. Each PCK contained 26 entries with valid stored checks. Embedded and external manifests were byte-identical within each package and agreed with the smoke output.

Character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after normalizing Windows line endings. Both packages included the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

This package covers simulation and controlled reads. The game has no new imperial controls or historical assignments. Treaties, espionage and war integration remain open. Physical Windows and production release evidence retain their [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) gates.
