# SP-03 county-level boundary follow-up

This local M2 presentation change extends the [relief refresh](../SP-03-relief-working-tree-2026-12-30/README.md) with inferred county-rank areas. See the [source, projection and inference notes](../../content/CAMPAIGN_RELIEF.md#county-level-subdivision). The 191 scenario, route graph and original anchors are unchanged.

The local checkout is based on `f3916a6ba01d67afa2ccc7bad3c0641e534f43d9` with uncommitted CI, export and campaign map changes. The manifest identifies that base revision. This report does not establish a new hosted run, native Windows execution, owner acceptance or historical reconstruction.

## Local checks

- On macOS 27.2.1 with Apple M5 Pro, Godot 4.6.1 .NET and .NET SDK 10.0.301, `./scripts/validate.sh` retained 1,295 records, 2,820 translations and registry checksum `b04754a678bbb971045e4b2d602df5bf5c48fe26fc606b595449391e54d6b2a0`.
- `./scripts/export.sh macos development` ran `./scripts/test.sh Release` and import. All 1,351 tests passed with zero warnings, errors or skips. The exported arm64 app passed strict signature verification and `./scripts/smoke.sh macos`.
- The packaged `--check-map` probe passed for ko-KR and en-US. It checked all 1,160 display sites against their assigned locality and parent, including 69 adjusted placements. It verified ground preview and clicked two distinct exposed interiors in the same district. Both resolve to that district at 3×. The probe also checked water exclusion, stop membership, eight stop clicks, ten route midpoints, pan, zoom and overview reset.
- Every active locality has a distinct display site. This does not imply every marker is readable simultaneously at every zoom. Markers and labels are decluttered and some strategic pins are intentionally offset from their administrative homes.
- The first capture pass used the working-tree app through macOS LaunchServices. App file hashes were unchanged by the tests and captures.

## Visual samples

| Scene | SHA-256 |
|---|---|
| [02-counties-ko](02-counties-ko.png) | `9ffc681a5bb2c3966a85d12e376fa59b27bd88f2dbbcfaa403133c80e4e382c2` |
| [12-luoyang](12-luoyang.png) | `ef361643ab135d9bfeb44db2aee798f5de0b63e89c5dde4be74c2b07da9c34a3` |
| [03-east-en](03-east-en.png) | `cac6e573ad176ae6287fcf28fd425d417e09cd8270e962fe395d576d26f25132` |

The default overview matched the [previous Korean opening frame](../SP-03-relief-working-tree-2026-12-30/01-overview-ko.png) byte for byte.

## Rendered mode changes

Nine changes per camera position at 1280×720 with `--benchmark-modes`. The timer measures the mode setter through submission of draw commands. These local observations exclude startup, GPU completion and the project's M2 Pro reference machine.

| Zoom | Fastest | Slowest |
|---|---|---|
| 1× | 1.181 ms | 2.948 ms |
| 4.8× | 3.294 ms | 36.432 ms |
| 10× | 6.174 ms | 18.825 ms |
| 17× | 3.616 ms | 9.240 ms |

[Presentation source inventory](inputs.sha256) SHA-256 `1d72c9656652252a6fc9bba256e5c4c46cff6f27d1aa08261e639af1cbee0674`. The Mac executable SHA-256 is `8449c15716ab81b325ec47864f2e8e61be006943650728d33a09911ea82c2059` and its pack SHA-256 is `f8e44845203ec045d87e40a408f4806e6512d978e38779183a3ceb13fa85c1b6`.

## Capture and platform limits

- Four of the 13 initial automated window captures returned black frames. Each was repeated by launching the packaged executable directly. The final retained set was checked for nonempty pixel content and hashes. The two nonstandard window requests yielded 1656×932 and 1024×576 viewport captures. The examples above are 1280×720.
- Four strategic pins fall outside their assigned locality in the visual approximation. Luoyang's inspector and map highlight both the city and Mengjin Port using the authored membership even though the port is drawn upstream. Such display offsets do not change jurisdiction, movement or supply.
- The Mac cross-export command `./scripts/export.sh windows development` produced a PE x64 executable. The expected map resources, geography payload and Windows build manifest were present in the pack with SHA-256 `69c0b5d3ef550f3e728e14a2949e8e5a0d8891bc8c244643552e993869111767`. Both builds include the updated source notice. The Windows executable was not run.
