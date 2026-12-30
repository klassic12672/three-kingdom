# SP-04X2 verification — integrated character simulation

**SP-04 complete on 2026-12-30.** The [completion matrix](SP-04X2-COMPLETION.md) traces the seven criteria to existing and new tests. M2 remains active. SP-05 is unblocked and has not started.

| Item | Identity |
|---|---|
| Implementation | [`ad2e1e8d74c5ec50b817a05f22f2b29b6b5dc74f`](https://github.com/klassic12672/three-kingdom/commit/ad2e1e8d74c5ec50b817a05f22f2b29b6b5dc74f) |
| Parent | `9de2f7c5cd41adc63d1085090d229fcceb313d48` |
| Tree | `7edc5cf94b6b8370d450c7419a8d8c5ca50b4313` |
| `git diff --binary ad2e1e8^ ad2e1e8` SHA-256 | `21199fc49e281dc0bd1ea2d10720c55458eb0e194664f6d7ce0fcc79ec70b9d6` |
| Hosted run | [CI 52727391771](https://github.com/klassic12672/three-kingdom/actions/runs/52727391771), automatic push to `main`, attempt 1, 10:06:22–10:12:33 UTC |
| Toolchain | .NET SDK 10.0.301, Godot `4.6.1.stable.mono.official.14d19694e`, development manifests v2 |

## What changed

Career actions rebuilt the world’s full relationship graph during submission, resolution and event application, including actions without memories. The simulation now prepares the affected subjects together, validates their histories, checks global and staged identities and applies only the prepared updates. A second impact on the same subject sees the first. Unrelated histories keep their existing records. A rejected batch leaves both systems unchanged.

The [regression cases](../../tests/Simulation.Core.Tests/CharacterCareerTests.cs) exercise an empty batch, repeated subjects, another subject’s retained source identity and atomic rollback. The implementation changes no public command, content, query, snapshot or save version.

## Integrated Mac measurement

Measured on Apple M5 Pro, 64 GiB, macOS 27.2.1 arm64, local Release. The fixture uses seed `20260715`, 500 synthetic authored records with historical metadata and 500 generated records. The actual bilingual authored sample is verified separately by X1. The fixture populates 200 families, 100 households, 1,000 accounts, 100 estates, 16,000 directed links and 64,000 memories. Two setup turns establish ten each of principal marriages, retinue memberships, employment tenures and heir designations.

Run the [same test](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) with this command after locked restore.

```bash
dotnet test tests/Game.Application.Tests -c Release --no-restore \
  --filter 'FullyQualifiedName~RelationshipPerformanceTests' --logger 'console;verbosity=detailed'
```

The comparison used archived source for the parent with **only the new test** overlaid and the committed implementation checked out locally. Both used test file SHA-256 `f26e11a6df197fa17d2a0b400245bba1ef0d93bf07aae6849df767eff9499049`. The parent run failed the three-second assertions. Its final checksum was identical to the passing implementation. These wall-clock samples include ordinary development-machine load.

Each of three successive measured turns submits and resolves 1,030 actions. These include 1,000 direct social actions, ten payments, ten declarations of support and ten retinue invitations. Five invitations attach a memory. Each detailed read requests one controlled character's profile, household, succession and relationship summary. The local Release test checks every turn against 3,000 ms and every read against 100 ms. It uses strict less-than comparisons.

| Turn | Parent total ms | Submit ms | Resolve ms | Total ms | Detailed read ms | Folded memories |
|---|---:|---:|---:|---:|---:|---:|
| 1 | 10,176.038 | 29.904 | 169.093 | 198.997 | 4.244 | 0 |
| 2 | 9,394.932 | 10.826 | 126.724 | 137.550 | 0.310 | 0 |
| 3 | 9,463.035 | 10.290 | 129.614 | 139.905 | 0.077 | 1,000 |

The busiest link for each actor starts with 14 memories. The third turn adds the seventeenth and leaves 16 detailed entries plus one folded record. The fixture checks this for all 1,000 actors. The final simulation checksum `8e370d5455153888d804760671cd63254ba28d6e5a38ad4d7675e53db35e4c21` is asserted on both hosted platforms. Hosted jobs enforce the state and bounds. The development Mac supplies the timing evidence.

Outside the timed turns, snapshot plus checksum took 353.802 ms, `SaveAtomic` took 3,544.913 ms after envelope construction and `Load` took 1,875.350 ms. These figures exclude interface and end-to-end campaign costs.

## Verification

- Before commit, `./scripts/validate.sh`, `./scripts/test.sh Release`, `./scripts/import.sh`, `git diff --check` and `git lfs fsck` passed. A focused run passed 409 cases covering career, relationships, expulsion, succession, observer transfer, X1, save recovery and migrations. Three focused career cases passed after strengthening the duplicate-source assertion. The unfiltered suite includes the ten-year, 1,000-entity golden soak.
- On the clean local implementation, `./scripts/export.sh macos development` repeated the Release suite, import and export. `./scripts/smoke.sh macos` launched the exported executable. `codesign --verify --deep --strict` passed for the local ad hoc app. Its 207 files include PCK SHA-256 `704b9fc8c1495db4534450a5b3106b67e9893492fe02e13c461795c110e2d769` and manifest SHA-256 `120603049beb2112dae828df619d1a4094df4857348db515b8ba2a288f42040e`.
- The Mac executable passed `--headless -- --check-characters --locale=ko-KR` and `--headless -- --check-characters --locale=en-US` for eight people, four sections, keyboard focus and 140% scale. Presentation and authored data were unchanged. The [rendered visual evidence](SP-04X1-LOCAL-6b7d853/README.md) belongs to the accepted X1 revision.
- Read-only architecture and verification reviews found no remaining SP-04 blocker. The optional Ponytail skills were unavailable. The reviews checked scope, reuse of the existing performance test, transaction boundaries and simplicity directly.

| Hosted job | Environment | Commands | Result |
|---|---|---|---|
| [163188002550](https://github.com/klassic12672/three-kingdom/actions/runs/52727391771/job/163188002550) | macOS 15.8.3 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [163188003027](https://github.com/klassic12672/three-kingdom/actions/runs/52727391771/job/163188003027) | Microsoft Windows Server 2025 10.0.26100 x64 | `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each .NET Release build reported zero warnings and zero errors. Each platform ran **1,361 tests** once per export with no failures or skips. The suites covered Simulation.Core (1,240), Game.Content (74), Game.Application (18) and Repository (29). Both native jobs completed Godot import, export, smoke and upload. Runtime logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 localities. The runtime and packaged manifests agree on the implementation, target, tools, base pack and registry.

**Hosted Mac diagnostic.** After Godot reported completion of reimport and editor layout, the macOS job logged one error reading `export/android/android_sdk_path` before editor settings were available. The local Mac and hosted Windows runs had no such line. The separate log scan flagged it. Review confirmed the same diagnostic in the [M0 record](M0-EXACT-SHA-7f62a97.md). Import exited successfully, the manifest was written, the native export finished and the packaged app launched. The CI definitions and exit conditions are unchanged.

Both runners used Node.js 24 for `actions/upload-artifact@v4`. The action logged deprecation warnings for Node.js 20, `url.parse()` and `punycode`. Both uploads succeeded.

## Downloaded artifacts

Each downloaded ZIP matched the Actions API and upload logs for ID, size and digest. The run and artifact metadata identify the implementation. Both archives passed CRC and duplicate-name checks. GitHub reported expiration on 2027-03-30.

| Artifact | ID | Files | Bytes | ZIP SHA-256 |
|---|---:|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52727391771/artifacts/18231482915) | 18231482915 | 207 | 86,176,910 | `8e82088596f9ad47666f774bc55dabe131fd5cac465fa570a2f43c5b50479c92` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52727391771/artifacts/18231043958) | 18231043958 | 203 | 91,974,283 | `45363acbf1546c90fc2f76c5c27685b3226c32b87fd250d5cfe45b87f6bfb3de` |

| Raw SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `52b7061c98773710570745e3fa4cf8f5fdb260d2a6f09167ec4d166f51e82de1` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| `Simulation.Core.dll` | `dc8e34db475d5922d755a3170d8670462e5dd42e600e715e37c80174daef2c3b` | `5fc41e0ed6f63729c1b592525479485d779079514581a999aaf116b735621420` |
| PCK | `0bdb0c181020091ad74bb36b5b7c418e58f65c3419e4cd4f5d26e4b9491cc10f` | `d5b1832e9fd48f4f781ddb48451c3e7dc1a04e929fa0004f83ac848c576b14a0` |
| Manifest | `120603049beb2112dae828df619d1a4094df4857348db515b8ba2a288f42040e` | `9ff4aa5e0610f685441564d18227b006a7d952f69dc9cf922891537caa8543c1` |
| `characters-191.json` | `908dc79441af60f3fba18297df21e78ff2d70d6d7c9baabab540e6818127a5ac` | `1a02c85de99cc23dd470f5a06d45d75eefb474393af1904ed4276a56ba10e2db` |
| `geography-191.json` | `9d3a04a4d3328e47cd8df0146f7c21a04438cf676505ac5e4e125e6605eed609` | `d1069adcd728b660ff319f44e0560ea72cb70ca1aa5c6ee2adcf70c5accb6aef` |

Static inspection confirmed Mach-O arm64 and PE x64 executables, the updated relationship methods in `Simulation.Core.dll`, the application query, presentation symbols and `MapSources.txt`. All 26 entries in each PCK passed their stored checks. The map textures and shader were present. Each embedded build manifest matched its external copy byte for byte. The only other generated entries were the character and geography JSON files. Those data files matched the [X1 inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after Windows CRLF normalization.

The base checksum remained `f6024dea64ac6db0ae3af3bdc134a449e6f68223f89e98657e7dab120aa656ef`. Validation reported 1,324 records and 2,998 translations with registry checksum `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`. Physical Windows, public promotion, production signing, notarization and Steam remain subject to [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
