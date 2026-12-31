# SP-05H verification — campaign warfare

**SP-05H accepted.** Hosted verification finished on 2026-12-31 UTC. The [seventh workstream](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#sp-05h-campaign-wars) completes the [SP-05 acceptance matrix](SP-05-COMPLETION.md) in M2. SP-06 is ready to start. M2 remains active.

| Revision | Identity |
|---|---|
| Implementation | [`51c5a522ea9666bd576770e918b9d4dd68791730`](https://github.com/klassic12672/three-kingdom/commit/51c5a522ea9666bd576770e918b9d4dd68791730) |
| Parent | `1f2c70cee9f91035ae301705187a6f692eed75d8` |
| Tree | `942f8f2a2612c401dd86710d8b9303c5924c8093` |
| SHA-256 of `git diff --binary 51c5a52^ 51c5a52` | `279bdd88879c01e928892cac3448f017fefa80d613cbbb68edbe62775160bd8f` |
| Push to `main` | [CI run 52873547160](https://github.com/klassic12672/three-kingdom/actions/runs/52873547160), attempt 1, 00:49:01–00:55:06 UTC |
| Toolchain | .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e` |

## Acceptance evidence

| Gate | Evidence |
|---|---|
| Political authority | [Declaration tests](../../tests/Simulation.Core.Tests/WarDecisionTests.cs) cover the current executive, ownership, adverse agreements, claims, imperial mandates and exposed intelligence. The actor cannot supply a successful outcome. |
| Coalition participation | [Field tests](../../tests/Simulation.Core.Tests/WarConsequenceTests.cs) exercise directional alliances, paid contributions, charter objectives, voluntary refusal, separate command, access, supply, withdrawal, custody policies, territorial awards and truce. |
| Consequences | [Integration tests](../../tests/Simulation.Core.Tests/WarIntegrationTests.cs) change a contingent’s allegiance with a real SP-05G defection, contest a previously transferred seat, recognize a new belligerent, invalidate a signatory and preserve allied consent during an armistice. |
| Information | [Observer tests](../../tests/Game.Application.Tests/WarQueryTests.cs) verify player control, separate briefs, hidden enemy orders and compatibility with SP-04’s character contributions. |
| Persistence | [Save tests](../../tests/Simulation.Core.Tests/WarSaveTests.cs) cover queued decisions across tiers, participation, custody and later release, political memory, control, tampered results, independent diagnostic windows and backup recovery. |

### Four campaign outcomes

A separate local Release probe resolved four branches of the fictional three-faction fixture, then submitted the principals’ and participating ally’s signatures to restore the objective to the defender. The defender had 1,000 troops and 500 local acceptance throughout. Each branch ran once from the live engagement and once from the restored setup or mid-battle snapshot. Corresponding final checksums matched and a second run reproduced all four results.

| Allied commander | Attack | Defense | Winner | Prisoner |
|---|---:|---:|---|---|
| Fights alongside 1,100 attackers with 800 troops | 1,900 | 1,500 | Attack | Defending commander |
| Withdraws those 800 troops | 1,100 | 1,500 | Defense | Attacking commander |
| Orders 3,000 troops to fight, then defects to the defender | 2,000 | 4,500 | Defense | Attacking commander |
| Defects without having ordered those troops to fight | 2,000 | 1,500 | Attack | Defending commander |

The first pair starts from `WarDecisionTests.Engaged` with an ally. The second uses `WarIntegrationTests.Turncoat` with and without a field order. Both principals fight in every branch. In the two attacking victories occupation changes the controller before peace restores the former holder. The original appointments and claims remain independent. The political outcome records each army once.

### Compatibility

Before editing, the parent produced the [71,196-byte schema-36 save](../../tests/Simulation.Core.Tests/Fixtures/save-schema-36-sp05g-history-backed.json) with SHA-256 `437a724aa2ce45d41138bd8f231de693c8228ab3c6dd9cfe7616d8a8fca8fca6`. Schema 37 adds an empty campaign war register. The queued recognition of the existing rebellion completes exactly once. During development, a separate comparison projected the ten-year soak, council, relationship, diplomatic, espionage and political crisis workloads back to schema 36. All six reproduced their previous checksums.

The working tree passed `./scripts/validate.sh`, `./scripts/test.sh Release` and a focused selection of 1,085 cases. The full suite includes 105 new simulation tests and 10 new application tests.

## Local performance and replay

The [Release workload](../../tests/Game.Application.Tests/WarPerformanceTests.cs) ran ten simultaneous campaigns with 1,000 fictional people in 20 factions. Seven turns cover declaration, both commitments, muster, both field orders and resolution. A second simulation reverses the input order. The test asserts a common checksum on every platform, `dab098c29f008157040dcc3990b1f0cec40653c4a8152deb16936377bb110b96`.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore --no-build --filter FullyQualifiedName~WarPerformanceTests --logger 'console;verbosity=detailed'
```

| Input order | Turn | Commands | Submit and resolve (ms) | Cached read (ms) |
|---|---|---:|---:|---:|
| Forward | Declare (attacker) | 10 | 105.418 | 0.603 |
| Forward | Commit (attacker) | 10 | 22.081 | 0.505 |
| Forward | Commit (defender) | 10 | 9.518 | 0.053 |
| Forward | BeginBattle (attacker) | 10 | 20.027 | 0.022 |
| Forward | Fight (attacker) | 10 | 10.078 | 0.021 |
| Forward | Fight (defender) | 10 | 10.276 | 0.019 |
| Forward | Resolve (attacker) | 10 | 439.590 | 0.183 |
| Reversed | Declare (attacker) | 10 | 5.028 | 0.008 |
| Reversed | Commit (attacker) | 10 | 4.890 | 0.016 |
| Reversed | Commit (defender) | 10 | 2.747 | 0.011 |
| Reversed | BeginBattle (attacker) | 10 | 5.816 | 0.012 |
| Reversed | Fight (attacker) | 10 | 4.255 | 0.020 |
| Reversed | Fight (defender) | 10 | 3.433 | 0.022 |
| Reversed | Resolve (attacker) | 10 | 233.689 | 0.015 |

The local implementation sample stayed below three seconds per turn and 100 ms per cached view. The 70-entry war journal round-tripped through a 58,247-byte compressed save in 277.571 ms for `SaveAtomic` and 110.522 ms for `Load`. Save timing excludes envelope creation.

### Separate large-save comparison

The [large relationship workload](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) was below five seconds in all three local samples. Each run passed its functional and checksum assertions. The parent run used its two production projects and application tests extracted from Git. All three used `dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~RelationshipPerformanceTests` with detailed console output. The implementation runs reused the existing Release build.

| Local sample in execution order | SaveAtomic (ms) | Load (ms) |
|---|---:|---:|
| SP-05H | 3,881.621 | 1,996.375 |
| SP-05G parent, extracted from Git | 3,990.198 | 2,017.817 |
| SP-05H, repeat | 3,578.265 | 1,892.013 |

[Previous SP-05G samples](SP-05G-EXACT-SHA-34dd12b.md#separate-large-save-comparison) exceeded the save target. The current samples do not isolate a cause or establish sustained performance under load. Continue to measure larger campaigns and long histories.

## Native verification

| Platform | Procedure | Result |
|---|---|---|
| Local Apple M5 Pro, macOS 27.2.1 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [Hosted Mac job 163684688788](https://github.com/klassic12672/three-kingdom/actions/runs/52873547160/job/163684688788) | macOS 15.8.3 arm64, same export and smoke commands | Passed |
| [Hosted Windows job 163684688460](https://github.com/klassic12672/three-kingdom/actions/runs/52873547160/job/163684688460) | Microsoft Windows Server 2025 10.0.26100 x64, `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each native export at `51c5a52` ran **1,870 Release tests** once across Simulation.Core (1,696), Game.Content (74), Game.Application (65) and Repository (35). There were no failures or skipped cases. The .NET builds reported zero warnings and errors. Both hosted jobs completed import, native export, automated launch and upload. Runtime manifests confirmed the implementation SHA, tools, architecture and registry. Smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities.

The local Mac app passed `codesign --verify --deep --strict` for its development signature and `--headless -- --check-characters` for `--locale=ko-KR` and `--locale=en-US` with eight characters, four sections, keyboard focus and 140% scale. Its PCK SHA-256 was `6b0080704b62166174bb111cc86b8ea7026c8692b5ed268f9af24fcec5b76643` and manifest SHA-256 was `8d450492c5ecab306d7ae2d7bbde2c2117a73e34efc66a785f159970f3f336c8`.

The local implementation import and export completed without Godot error diagnostics.

GitHub warned that `actions/upload-artifact@v4` targets deprecated Node.js 20 and used Node.js 24. Upload logs also reported deprecations for `url.parse()` and `punycode`. Both uploads succeeded.

## Inspected development packages

Each downloaded ZIP matched the implementation, artifact ID, byte count and SHA-256 in GitHub’s records. Both archives passed CRC, path and duplicate-name checks. File counts matched the upload logs. GitHub reported expiration on 2027-03-31.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52873547160/artifacts/18292281291) | 18292281291 | 207 | 86,472,070 | `3381401217eb291829afa6757b628c3e4a8d625ac99522683cc3bb04a72ae216` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52873547160/artifacts/18291702164) | 18291702164 | 203 | 92,269,418 | `38e6a5805ea65fea21939d4dbdd957bb37d5e68a25b8a1d3e32d3a5d8f0aed05` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `5e8c588bb676fa694f7174fb72e2b5feb1d3d813ffd015b4cdd2b68984101078` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `d3f398c1486b9707012f783f00aa401ddcf169cd510c86d3581ee8dac0b5119c` | `09640b2db70d9635af2a5bbccc5592af22c7a55fc988a90d907b02c22bba5b20` |
| `Game.Application.dll` | `c1a12efce4460620db96da072fd1c4b30ee045ece068615696ff4234f5e8b691` | `ef51574823491c217df944c3acf888e4ec074c0b2d9280f282809667a021e3c0` |
| Godot PCK | `df7f385e68ed55a50325b309c9001243455982d9c843e6fa2a1cd2f0c80a80b6` | `db2a804286f52e7925f765fdae88b9304d12d62539fff17ecd65a0f5ab85b431` |
| Build manifest | `8d450492c5ecab306d7ae2d7bbde2c2117a73e34efc66a785f159970f3f336c8` | `9417c99af3e75e0b8bb92553def8aa877dffa364dbcea3481baf81d47c2186d1` |

Static inspection verified Mach-O arm64 and PE x64 executable headers. Both simulation assemblies included the war command and event, political battle setup and result, contingent performance, officer capture, peace proposal and schema 36→37 migration. The application assemblies included the war query, participation view and existing character adapter. Each PCK had 26 checked entries and a manifest byte-identical to its external manifest.

After normalizing Windows line endings, the character and geography JSON matched the [development inventory](SP-04X1-LOCAL-6b7d853/inventory.json). Both packages contained the map textures, relief shader and map source notice. Content validation retained 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`.

The [rules](../POLITICS.md#sp-05h-campaign-wars) define the campaign-level political calculation. These tests do not establish tactical unit simulation, battle frame rate, final unit losses, a war interface or historical content beyond the existing development data. Physical Windows and release checks retain their [ADR-0001 gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
