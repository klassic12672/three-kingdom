# SP-05B local verification — subfaction governance

**Local working tree, 2026-12-30.** The base revision is `050fccdac092d729ec9017d2ef09a2d2d1675c43`. The local build manifest records that parent. The uncommitted package is identified by its [29-file SHA-256 inventory](inputs.json), whose own SHA-256 is `fc088f2523006168690d1277eb9dc7e492b1ec40053d3e2e7292b733a95c8722`. The inventory excludes this report. This run supplies no hosted or physical Windows evidence. The [subsequent verification report](../SP-05B-EXACT-SHA-e4a6243.md) covers the committed implementation and both hosted artifacts.

## Scope

[SP-05](../../plans/SP-05-factions-court-emperor-diplomacy-espionage.md) remains active in M2. The [decision rules](../../POLITICS.md#sp-05b-officers-funds-and-internal-autonomy) cover an institutional treasury, consent to serve as steward, political objectives, parent approval and internal financial discretion. The test worlds use synthetic memberships. The 191 scenario, map and user interface are unchanged.

| Check | Local result |
|---|---|
| [Decision authority](../../../tests/Simulation.Core.Tests/SubfactionDecisionTests.cs) | A leader proposes, a distinct officer endorses and the parent rules on a supervised request. The parent cannot approve funding for a bloc the parent leads. Losing eligibility cancels stale decisions. A recognized bloc can pay aid at endorsement. |
| Funds and independence | Approval returns the pledge to reserve. Aid debits and credits the two blocs in one event. Competing grants recheck the reserve. Geography, private accounts, retinues, employment and political affiliations retain their own state. |
| [Read model](../../../tests/Repository.Tests/CharacterInspectorTests.cs) | The parent sees endorsed motions. Nominations and drafts remain restricted. A transferred observer loses prior access and ended control returns no view. |
| [Persistence](../../../tests/Simulation.Core.Tests/SubfactionSaveTests.cs) | Schema 30→31 preserves pending service, adds no funds or privileges and authenticates the historical snapshot. The tests cover independent diagnostic retention, corrupt primary recovery, impossible revisions, replay and tier transitions. The [frozen input](../../../tests/Simulation.Core.Tests/Fixtures/save-schema-30-sp05a-history-backed.json) is 13,423 bytes with SHA-256 `90a659d0483f2e2afc1cf26064493434b9d57da08e7c354eb399f6b52ac840cc`. |

The schema-30 projections of the ten-year soak and integrated character workload matched their previous golden values. The new checksums cover the added empty governance graph and registration. The frozen record and all older fixture bytes were preserved.

## Commands and build

Apple M5 Pro, 64 GiB, macOS 27.2.1 arm64, .NET SDK 10.0.301, Godot 4.6.1 .NET.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~Subfaction|FullyQualifiedName~PoliticalServiceTests|FullyQualifiedName~PoliticalViews|FullyQualifiedName~SaveStoreTests|FullyQualifiedName~SchemaMigrationTests|FullyQualifiedName~ArchitectureBoundariesTests|FullyQualifiedName~RelationshipPerformanceTests'
./scripts/validate.sh
./scripts/test.sh Release
./scripts/import.sh
git diff --check
git lfs fsck
./scripts/export.sh macos development
./scripts/smoke.sh macos
```

The focused run passed 620 tests. The complete Release run and development export each passed 1,421 tests across Simulation.Core (1,298), Game.Content (74), Game.Application (18) and Repository (31), with no .NET build warnings or errors, no failures and no skips. Content validation retained 1,324 records and 2,998 translations. The local Mac export passed ad hoc signature verification and native launch. The existing inspector passed `--headless -- --check-characters --locale=ko-KR` and the equivalent English check for eight people, four sections, keyboard focus and 140% scale.

| Mac export component | SHA-256 |
|---|---|
| Simulation.Core.dll | `c56a1c028e60c3a3c6a44768d54a5c9f58e1b971125a52e163d54de556b57f96` |
| Game.Application.dll | `f9ad609aca535dce13e8a095b6e4c2b82a75f755efe51d7ab2cd18a448ede04e` |
| Godot PCK | `c84584babfa1067e503e6486d9606620bf0bcfd5a41beaf1a1b87c7ef5619678` |
| Build manifest | `3f449b15f5a8f8433025d9ae700e1610b0fa46c5e346d24d3141dd7e30be0850` |

Static inspection found the governance contracts, decision handler, schema migration and controlled view in the packaged assemblies. The embedded manifest and generated character and geography data matched the local inputs.

## Additional local workload

An external Release probe used seed 20261230, starting on 191-01-01 with 1,000 synthetic characters in 20 factions. Each faction had 10 blocs, a budget of 10,000 and a separate ruler. Each bloc received 100, appointed a steward and sought autonomy with a pledge of 25. Every second bloc then sent 15 to its neighbor.

The two runs used opposite command submission orders. Each run submitted 1,400 decisions. Every turn saved and loaded the state and checked the parent reserve plus subordinate balances. All 20 parents ended at 9,250 each with five senders at 60 and five recipients at 90. All eight checksum pairs matched. The timings include submission and resolution and exclude persistence. The slowest separate ruler read was 1.942 ms. This probe covers financial and personnel decisions, with court, military and diplomatic performance remaining open.

| Turn | Decision | Events | Forward ms | Reverse ms | Reloaded checksum |
|---|---|---:|---:|---:|---|
| 1 | Allocate | 200 | 38.425 | 9.485 | `08b3be5e9312ad05abafbce926d11acfec5b22b9f3285babb78ca65e68d7ced3` |
| 2 | Nominate | 200 | 22.538 | 8.258 | `2766e6f479b1c9a4ecbe012ab9318eedeffec4878d85472ec38083616777f6c5` |
| 3 | Accept office | 200 | 23.805 | 6.330 | `3ab4065a1fd6e3d6ab0399307f7b503117aee62bebe2c784fb697b9b1cfb64bb` |
| 4 | Propose autonomy | 200 | 28.241 | 4.816 | `8bf7de2bd31dd1510d7edc59b4435855ae2151b91176ee95ea2bf3d7a01f9a14` |
| 5 | Endorse petition | 200 | 26.236 | 4.775 | `cade3ad44dd68e0dfbe7b9a8511c86c87979166f69059247b252fa2b03b50daa` |
| 6 | Recognize | 200 | 16.378 | 6.473 | `dbc1a9d5fa5ecc5ad3f45e2773a55ef1d93a9d7c6a91d416d8b00933d4753a77` |
| 7 | Propose aid | 100 | 7.591 | 3.191 | `a143370ab52b96ae95865f64d07a097ad110ce636992e81037ba2ef6537436b8` |
| 8 | Endorse and pay | 100 | 8.888 | 3.008 | `d6da1c857a65b61801be4a58bc6c38f4555fa4fae14a0372336340447dd5f760` |

Final checksum for each run was `d6da1c857a65b61801be4a58bc6c38f4555fa4fae14a0372336340447dd5f760`. The separate hosted report records the subsequent decision.
