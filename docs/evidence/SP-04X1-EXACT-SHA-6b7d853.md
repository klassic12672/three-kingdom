# SP-04X1 verification — 191 character register

**SP-04X1 accepted on 2026-12-30.** The same implementation passed local Apple Silicon review, hosted macOS arm64 and Windows x64 checks, and inspection of both downloaded development builds. SP-04 and M2 remain active.

| Revision | Identity |
|---|---|
| Implementation on `main` | [`6b7d853f1596958dafde0982c4b7c5f3df1b04ef`](https://github.com/klassic12672/three-kingdom/commit/6b7d853f1596958dafde0982c4b7c5f3df1b04ef) |
| Parent | `92a6f543e93d7b93ef58fe0681b227ad281da2b9` |
| Tree | `4b55dd01dd634604425cfd145b9c4661dbe753a9` |
| Parent diff SHA-256, `git diff --binary 6b7d853^ 6b7d853` | `3465be2aa1f7c623e387fe57f25012f548041e984d6d3b60e4eae71e31a9d235` |
| Automatic push workflow | [CI run 52720547518](https://github.com/klassic12672/three-kingdom/actions/runs/52720547518), attempt 1, 09:23:39–09:28:48 UTC |

## Scope and local evidence

The [local report](SP-04X1-LOCAL-6b7d853/README.md) and [capture inventory](SP-04X1-LOCAL-6b7d853/inventory.json) bind the Mac input probes and 18 rendered states to this revision. Seven selected screenshots are in the repository. The review covered both languages, all eight characters, four register sections, hidden information, keyboard navigation, selection across language changes, scrolling at 140% and returning to the map. Persistence tests restored both language views under save schema 29. The development sample keeps its own content manifest and leaves existing saves untouched.

## Hosted checks

Both jobs checked out the implementation with Git LFS and used .NET SDK 10.0.301 and Godot `4.6.1.stable.mono.official.14d19694e`. Each export ran validation, a Release build, one full test pass, Godot import and a native development export. Each smoke step launched that runner’s exported executable.

| Job | Environment | Commands | Result |
|---|---|---|---|
| [163164939697](https://github.com/klassic12672/three-kingdom/actions/runs/52720547518/job/163164939697) | macOS 15.8.3 arm64 | `./scripts/export.sh macos development` and `./scripts/smoke.sh macos` | Passed |
| [163164939079](https://github.com/klassic12672/three-kingdom/actions/runs/52720547518/job/163164939079) | Windows Server 2025 x64 | `./scripts/export.ps1 -Platform windows -Flavor development` and `./scripts/smoke.ps1` | Passed |

Each Release build reported zero warnings and errors. Each job passed **1,358 tests** with zero failures or skips across Simulation.Core (1,239), Game.Content (74), Game.Application (18) and Repository (27). Both smoke logs reported `CHARACTER_INSPECTOR_READY`, 13 regions, 99 districts and 1,160 locality sites. Both runtime manifests matched the corresponding external manifests.

Both upload steps emitted a Node.js deprecation warning for `actions/upload-artifact@v4` running under Node.js 24 and a `url.parse()` warning. Both uploads succeeded.

## Downloaded development builds

The Actions API associated each artifact with run 52720547518 and the implementation SHA. Each downloaded ZIP matched its upload log and API entry for ID, size and SHA-256. All file counts matched the upload logs. Both archives passed CRC checks with unique file names. GitHub reported expiry on 2027-03-30.

| Artifact | ID | Files | ZIP bytes | ZIP SHA-256 |
|---|---|---:|---:|---|
| [macos-arm64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52720547518/artifacts/18228786851) | 18228786851 | 207 | 86,176,820 | `c7802ef50887ef5d1dce0adaca73e9c73355f57146311cda1ce64f2273b1855b` |
| [windows-x64-development-unsigned](https://github.com/klassic12672/three-kingdom/actions/runs/52720547518/artifacts/18228129086) | 18228129086 | 203 | 91,974,176 | `d9b52fae0cba4a8f13e010d805e9a69998ef4c49b5cd7ea0968f54b42a039a66` |

| SHA-256 | macOS arm64 | Windows x64 |
|---|---|---|
| Executable | `d44b7724f85f1aa107152c34be25958f82ab35c9be72428edaad56bda0f94679` | `f7676bbd43ff38cc10debecde6c002fef9a5c8bfab4c5c1d73ce5dbba0f8a235` |
| Godot PCK | `c971ab34cd26cee519d6abc9404eaa1ab8dd4e2ce117345433bda4a736bb458d` | `79ecf9866282995a29369acb0809c8c5322ba6aa800dd34ffbb7a2473cf2079f` |
| Build manifest | `867eabf2ddc96c70f881e19e08a235835b9cdf11446c46da548b1f55c32d3a3a` | `183259ec7291e89e675d852e2841b0208a3296af7b656dc74eec3c5e7234019b` |
| `characters-191.json` | `908dc79441af60f3fba18297df21e78ff2d70d6d7c9baabab540e6818127a5ac` | `1a02c85de99cc23dd470f5a06d45d75eefb474393af1904ed4276a56ba10e2db` |
| `geography-191.json` | `9d3a04a4d3328e47cd8df0146f7c21a04438cf676505ac5e4e125e6605eed609` | `d1069adcd728b660ff319f44e0560ea72cb70ca1aa5c6ee2adcf70c5accb6aef` |

Static inspection confirmed Mach-O arm64 and PE x64 headers, the application query and inspector symbols, and the packaged `MapSources.txt`. Each PCK had 26 entries. Its generated directory held exactly the manifest, geography and character files. The embedded and external manifests matched byte for byte within each build. The three imported map textures and relief shader matched the local exports.

Both character and geography files matched the [local inventory](SP-04X1-LOCAL-6b7d853/inventory.json) after converting Windows CRLF to LF. The raw hashes above preserve that distinction. The PCK files differ from the local exports in generated scene and import metadata as well. The comparison establishes content identity without claiming reproducible whole binaries.

| Development content | Checksum |
|---|---|
| `core:base` 0.2.0 | `f6024dea64ac6db0ae3af3bdc134a449e6f68223f89e98657e7dab120aa656ef` |
| `core:characters_191` 0.1.0 in the local inventory | `503d9509db7c4436abd45ef6d73d83325ccc0ea4bc37b95799257f06b9436047` |
| Combined registry, 1,324 records and 2,998 translations on both runners | `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8` |

## Decision

The [X1 requirements](../plans/SP-04-characters-family-marriage-succession.md#sp-04x1--191-character-register) pass at `6b7d853`. The independent review confirmed the local and hosted evidence. SP-04X2 is next and has not started. Full SP-04 acceptance, including its performance budget, remains open. SP-05, SP-07 and SP-08 remain blocked.

Visual review was local to Apple Silicon. Windows evidence covers hosted automation. Human editorial, translation and rights reviews of the development sample remain pending. Physical Windows testing, production signing, notarization and release checks retain their [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) gates.
