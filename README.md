# Three Kingdoms Grand Strategy

A character-driven historical grand-strategy RPG spanning late Han China, Manchuria, the Korean Peninsula, and northern/central Vietnam. Players may begin as historical or custom characters, build families and retinues, compete inside layered factions, use imperial authority, command real-time-with-pause battles, and pursue the unification of China.

## Project status

- Master-plan version: `0.2.0`
- Current milestone: **M2 — 191 campaign slice**
- Development model: solo-first, milestone-gated, Mac-first with continuous hosted Windows validation
- Engine: Godot 4.6.1 .NET with C# and .NET 10 LTS
- Release targets: Steam for Windows x64 and Apple Silicon macOS
- Launch languages: Korean and English
- Networking: single-player only

M0, M1 and the SP-03 map baseline are complete. M2 and SP-04 remain active. [SP-04X1](docs/evidence/SP-04X1-EXACT-SHA-6b7d853.md) is accepted. Press `C` on the development campaign map to open the [191 character register](docs/CHARACTERS.md#sp-04x1-character-register). Follow the [roadmap](docs/ROADMAP.md) for current acceptance and dependency gates.

## Quick start

Export a development build and smoke-test the resulting app on macOS.

```bash
./scripts/export.sh macos development
./scripts/smoke.sh macos
```

To play, open `artifacts/exports/macos-arm64-development/ThreeKingdom.app` in Finder. The development preset applies a local ad-hoc signature during export.

Use PowerShell 7 (`pwsh`) on Windows.

```powershell
./scripts/export.ps1 -Platform windows -Flavor development
./scripts/smoke.ps1
```

Each export checks the pinned tools, validates content, builds and runs the Release tests, and imports the Godot project. Smoke tests require an existing export. See the [development guide](docs/DEVELOPMENT.md) for setup and the [release guide](docs/RELEASE.md) for tagged signing and packaging.

The [campaign map](docs/CAMPAIGN_GEOGRAPHY.md) opens in Korean on all 13 Later Han regions. Click Luoyang or press Space to explore the Central Plains. Click the compass or press Home to return. Press L to switch languages and 1–9 to switch map modes.

Open **인물록 / Characters** with C or the top bar. Select a name with the mouse or use ↑/↓ and Enter. L changes the language while preserving the selection. Esc or C closes the register. The eight-person example uses Cao Cao’s perspective and keeps the map camera in place.

## Documentation

- [Master development plan](docs/MASTER_PLAN.md)
- [Milestone roadmap](docs/ROADMAP.md)
- [Subsystem plan index](docs/plans/README.md)
- [Architecture decision records](docs/adr/README.md)
- [Historical and content research rules](docs/content/README.md)
- [Development environment and build commands](docs/DEVELOPMENT.md)
- [Release signing and packaging](docs/RELEASE.md)
- [Simulation, replay, and save guide](docs/SIMULATION.md)
- [Content, localization, modding, and research guide](docs/CONTENT_PIPELINE.md)
- [Character, family, and household foundation](docs/CHARACTERS.md)
- [Codex implementation prompts and agent roster](docs/codex/README.md)

All subsystem work must follow the master plan. Changes to locked product scope, architecture, release targets, or content boundaries require an architecture decision record and a master-plan revision.
