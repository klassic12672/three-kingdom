# SP-04X1 local verification — 191 character register

**Local verification passed.** Hosted acceptance was pending at the time of this local run. The [subsequent hosted report](../SP-04X1-EXACT-SHA-6b7d853.md) records X1 acceptance at the same revision. M2 and SP-04 remain active. SP-04X2, SP-05, SP-07 and SP-08 have not started.

| Item | Value |
|---|---|
| Local run | 2026-12-30, macOS 27.2.1 arm64, Apple M5 Pro |
| Implementation | `6b7d853f1596958dafde0982c4b7c5f3df1b04ef` |
| Parent | `92a6f543e93d7b93ef58fe0681b227ad281da2b9` |
| Tree | `4b55dd01dd634604425cfd145b9c4661dbe753a9` |
| Parent diff SHA-256 | `3465be2aa1f7c623e387fe57f25012f548041e984d6d3b60e4eae71e31a9d235` |
| Tools | .NET SDK 10.0.301, Godot 4.6.1.stable.mono.official.14d19694e |
| Source state | Existing local checkout, clean tracked and untracked status at both exports |

## Content and application

The development registry has two packs, 1,324 records and 2,998 translations. The original base pack checksum is `f6024dea64ac6db0ae3af3bdc134a449e6f68223f89e98657e7dab120aa656ef`. The non-release character pack checksum is `503d9509db7c4436abd45ef6d73d83325ccc0ea4bc37b95799257f06b9436047`. The combined registry checksum is `dd89eec2bda2ac32ae7548cb428f7f7e43db9387054a277101d9964e17efb3a8`. The generated character and geography payloads were byte-identical between the two local exports. [Artifact and capture inventory](inventory.json) records the implementation SHA, manifests, binary and pack hashes, and hashes for all 18 local captures.

| Local check | Result |
|---|---|
| Content pack and localization | Five published schemas, IDs, sources, exact dependency order, historical and fictional isolation, complete ko-KR and en-US pairs, zero diagnostics |
| Demonstration | Five historical and three custom characters, three families and three households. [Source notes](../../../data/development/characters-191/sources.json) flag assumptions and disputed history. The register uses the controlled character’s knowledge. |
| Visibility | Only participating actors see active service. Public memories survive filtering without revealing private memories or hidden dimensions. Inactive control clears the register. A changed observer gets a different projection. Concubinage is represented separately from courtship. |
| Survival across saves | Schema 29 compressed atomic save/load and restored views for both languages and all eight characters. Repeating the setup yielded the same checksum. A base-only save still loads, and missing or changed required character content fails without rewriting the save. |
| Inspector | Native viewport input in both languages exercised all eight entries, four sections, keyboard focus and activation, language changes preserving selected ID, modal shortcuts, 140% reflow/scroll, close, clear and reopen. |
| Map | The existing native input probe passed in both languages including 13 regions, 99 districts, 1,160 locality sites, 8 strategic stops and 10 route midpoints. |
| Release isolation | A pre-commit Windows release pack probe excluded the character companion, a duplicate development filename and the new translations. The base registry checksum matched. This probe used a data pack export only. |

## Commands and output

- `./scripts/validate.sh`, `./scripts/test.sh Release`, `./scripts/import.sh`, `git diff --check`, `git lfs fsck`.
- `./scripts/export.sh macos development` and `./scripts/export.sh windows development`. Both ran on this Mac. Each export ran the full suite once with zero warnings, errors, failures or skips. Simulation.Core 1,239, Game.Content 74, Game.Application 18 and Repository 27, total 1,358.
- `./scripts/smoke.sh macos` verified the final executable launched. Its output reported the matching manifest and registry and `CHARACTER_INSPECTOR_READY`. The two exported packs were checked for the exact expected manifest, geography and character bytes.
- The Mac executable ran with `--headless -- --check-characters` and `--headless -- --check-map` for each locale. The 1280×720 rendered sweep used `--character=`, `--locale=`, `--character-scale=`, `--capture=` and `--quit-after-capture`. All Mac export file hashes were unchanged by the sweep.

| Local target | Files | Pack SHA-256 | Evidence |
|---|---:|---|---|
| macos arm64 | 207 | `b1036fafe9ab6193bcee537f1ddffc3c15e083fb2731ec8c248f69c6e4e1e763` | Native arm64 smoke, interaction and rendered capture |
| windows x86_64 | 203 | `65b0c548df623546a9427ee61ecc7db3d0e7f51820aa8c409ac2112f6e6cb8fa` | Cross-export and static PE x64 inspection |

## Selected rendered states

- [Cao Cao in Korean](01-cao_cao-ko.png) and [English](01-cao_cao-en.png) show visible memories, a service invitation and employment, a designated heir and separate support.
- [Cao Song](02-cao_song-ko.png) shows a claim, and [Lady Bian](03-lady_bian-en.png) shows a public memory and distinct family and household.
- [Shen An](06-shen_an-ko.png) illustrates withheld information, and [Shen Yue](07-shen_yue-en.png) shows the permitted service relationship.
- [English at 140%](09-large-en.png) uses a single scrolling column.

## Scope at the time of the local run

This local run covered Apple Silicon and a Windows cross-export. The separate hosted report covers native CI and both downloaded artifacts. Physical Windows testing remains pending. The independent local review included application visibility, release staging and rendering. The optional Ponytail skills were unavailable, so the review directly checked reuse of the existing contracts, native controls and scope. Human editorial and rights review of the development sample remains pending. No SP-04 completion or promotion is claimed.
