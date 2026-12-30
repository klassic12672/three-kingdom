# SP-05D local verification — imperial authority, edicts and legal grants

**Local working tree on 2026-12-30.** The parent and local build manifest identify `c754013f2fc21e616f1d51a71639eb5e436d1bb1`. The [input inventory](inputs.json) identifies the 35 uncommitted package files. Its SHA-256 is `91cfd007611bfb50417d15881c55efbcd7a4c293ca6feb76ca4b6418972e42eb`. This report and its inventory are excluded from the input list. SP-05 and M2 remain active. Hosted acceptance was pending at the time of this local run. The [subsequent verification report](../SP-05D-EXACT-SHA-7a18194.md) covers the committed implementation at `7a18194`.

## Decisions under test

- [Imperial decision tests](../../../tests/Simulation.Core.Tests/ImperialDecisionTests.cs) exercise the four legal instruments, the free emperor and the host ruler in physical custody of the emperor. The latter must control the seat and take the seal. Seizure and proxy issuance consume trust. Low credibility prevents further proxy issuance, and the emperor can contest the seal while captive.
- The named witness must retain the same appointment. The courier presents the seal, and the recipient decides whether to comply. Loss of authority, loss of the seat, invalid testimony, refusal to witness and a mismatched impression prevent a valid award. A refusal never becomes an appointment.
- An accepted territorial appointment creates a typed claim. An existing local appointment, claims, rival control, acceptance, occupation, routing, armies, personal holdings and faction service keep their prior owners.
- [Role-specific reads](../../../tests/Repository.Tests/ImperialViewTests.cs) use fictional participants and a test overlay on the existing campaign graph. The named courier sees a handoff after testimony. Receipt alone gives access after delivery. Independent chamber privileges and changes of control are tested separately.
- [Persistence tests](../../../tests/Simulation.Core.Tests/ImperialSaveTests.cs) exercise the schema-32 fixture, schema 33, pending and completed actions, tier changes, invalid evidence with recomputed checksums, recovery from backup, reissue after death and a grant surviving the 256-entry diagnostic window. Late seat loss is checked in BackgroundCommit and EndOfDay. A same-day loss, recapture and loss produces two distinct review identities and reloads successfully.

## Local commands and results

Apple M5 Pro, 64 GiB, macOS 27.2.1 arm64, .NET SDK 10.0.301, Godot 4.6.1 .NET.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~Imperial|FullyQualifiedName~Court|FullyQualifiedName~Council|FullyQualifiedName~Subfaction|FullyQualifiedName~PoliticalServiceTests|FullyQualifiedName~PoliticalViews|FullyQualifiedName~SaveStoreTests|FullyQualifiedName~SchemaMigrationTests|FullyQualifiedName~ArchitectureBoundariesTests|FullyQualifiedName~RelationshipPerformanceTests'
./scripts/validate.sh
./scripts/test.sh Release
./scripts/import.sh
git diff --check
git lfs fsck
./scripts/export.sh macos development
./scripts/smoke.sh macos
```

The focused run passed 701 cases. The full Release run and Mac development export each passed 1,502 tests across Simulation.Core (1,374), Game.Content (74), Game.Application (19) and Repository (35). Each .NET build reported zero warnings and errors. No test failed or was skipped. Repository validation retained 1,324 records and 2,998 translations. The exported app passed local ad hoc signature verification, launch and both headless character probes in Korean and English for eight people, four sections, keyboard focus and 140% text.

| Local Mac component | SHA-256 |
|---|---|
| Simulation.Core.dll | `ba8f5b484cffcd12a5ac3c112b1f6c2480db4232f37bbb257d85b9310d1c56b5` |
| Game.Application.dll | `f89d17e089fbb63fca9db3c470765eed94d05037d8a4e3233f6ca0ef6d5f1dc0` |
| Godot PCK | `24a8c54101fa328c5ca7e794ed85417bba527a9188a9be91d1ac6b85c166c300` |
| Build manifest | `78f82a86c5ec34feb7daac2c9301ad88dc7395c4d62c0d826e94887e06a0328c` |

The 207-file export includes the imperial command and event payloads, legal claim record, migration and observer views. The PCK contains the expected build manifest and unchanged generated geography and character data.

## Compatibility and timing

The [frozen schema-32 save](../../../tests/Simulation.Core.Tests/Fixtures/save-schema-32-sp05c-history-backed.json) came from the clean parent before editing. Its 45,630 bytes have SHA-256 `0b38bf1d7bdd753547860fbce64dea11e56cc3faeb75d7f27a6b03405726d7f2`. Migration adds only empty imperial state and the system registration. The pending vote raises the reserve floor from 20 to 30 after load. An isolated comparison verified that the schema-32 projections of the ten-year soak, relationship workload and council workload all retained their prior golden values before the schema-33 assertions were updated.

On the 1,000-character relationship fixture, initial `SaveAtomic` samples took 5,323.875 and 5,203.675 ms. Changing compression alone did not meet the five-second target. The revised current-schema reader reuses parsed UTF-8 after registry validation. Compression, full readback validation and checksums are preserved. The final standalone Release sample took 4,639.815 ms for `SaveAtomic` and 2,579.140 ms for `Load`. The save timing excludes envelope creation. This sample does not establish a full campaign performance guarantee.

## Ten territorial appointment outcomes

A separate local probe used 1,000 synthetic characters in 20 factions and a geographic fixture with a rival-controlled stop. It compared the emperor and a ruler holding the emperor and seal. All ten cases were saved, reloaded and repeated with identical checksums. The [case results](cases.json) include the final state identities. The local appointee and controlling faction remained unchanged, with local acceptance at 520 of 1,000. Only the two accepted appointments created imperial claims.

| Response or interruption | Legal effect | Emperor issue, trust / credibility | Controller issue, trust / credibility |
|---|---|---:|---:|
| Comply | Claim | 3 / 3 | 1 / 3 |
| Refuse | None | 3 / 2 | 1 / 2 |
| Witness declines | None | 3 / 2 | 1 / 2 |
| Wrong seal | None | 3 / 2 | 1 / 2 |
| Emperor contests | None | 3 / 2 | 1 / 2 |

The [rules](../../POLITICS.md#sp-05d-imperial-edicts-and-legal-grants) cover simulation and controlled reads. The development map has no new edict controls or historical assignments. This evidence covers local Apple Silicon only. Physical Windows, signing for distribution and release readiness remain separate gates.
