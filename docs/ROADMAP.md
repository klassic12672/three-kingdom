# Milestone Roadmap

| Field | Value |
|---|---|
| Master-plan version | 0.2.0 |
| Updated | 2026-12-31 |
| Active milestone | **M2 — 191 campaign slice** |
| Scheduling policy | Milestone gates; no public dates before M4 |

## Status legend

- **Active**: the only milestone currently accepting implementation work.
- **Planned**: defined but blocked by earlier gates.
- **Complete**: every exit criterion is verified.

## Milestones

| ID | Milestone | Status | Exit gate summary |
|---|---|---|---|
| M0 | Source of truth and toolchain | **Complete** | Documentation hierarchy, pinned tools, LFS, native macOS local smoke, and exact-SHA hosted macOS/Windows CI/export/automated smoke |
| M1 | Headless simulation foundation | **Complete** | Deterministic commands/events, calendar, stable IDs, validated content, saves/migrations, and ten-year synthetic soak |
| M2 | 191 campaign slice | **Active** | Bounded Central Plains campaign with character play, routes, politics, economy, diplomacy, supply, and faction founding |
| M3 | Tactical battle slice | Planned | RTWP battle from 18 through 54 units with morale, formations, ranged combat, rout, pursuit, and campaign result round-trip |
| M4 | Integrated vertical slice and public demo | Planned | One uninterrupted 191 loop, physical Windows validation, cross-platform demo, onboarding, and performance budgets met |
| M5 | Initial paid Early Access | Planned | Full 191 campaign, world topology, 300–400 historical characters, generated fill, Korean/English, and core combined systems |
| M6 | Early Access expansion | Planned | Regional depth, roster growth, 관도대전, 적벽대전, expanded systems, mod documentation, AI and polish |
| M7 | Version 1.0 | Planned | Three bookmarks, full map, 800–1,000 historical characters, complete localization, regression, migration, and release QA |

## M0 exit criteria

- [x] Master plan and subplan structure defined.
- [x] Godot 4.6.1 .NET and .NET 10 LTS pinned and installed.
- [x] Git LFS patterns and repository conventions configured.
- [x] Exact-SHA macOS and Windows CI runners pass validation, build, tests, import, export, automated smoke, manifest checks, and artifact upload.
- [x] Godot export presets created for Windows x64 and macOS arm64.
- [x] Apple Silicon macOS development export launches locally and records its manifest.
- [x] Signing/notarization and Authenticode workflows are configured, secret-gated, and fail closed; production credential verification is deferred to SP-15.
- [x] Historical-source and AI-asset provenance registers established.

Physical Windows testing and production signing are not M0 exit criteria under [ADR-0001](adr/0001-mac-first-development-deferred-physical-windows-verification.md).

Exact SHA `7f62a97cf880ae6ded8e47af8737a11e53479977` passed both hosted jobs and artifact/manifest inspection. See the [passing report](evidence/M0-EXACT-SHA-7f62a97.md). The earlier [`1ab375a` report](evidence/M0-EXACT-SHA-1ab375a.md) remains the historical failed attempt.

## M1 exit criteria

- [x] Deterministic commands/events, calendar, stable IDs, ordered resolution, isolated random streams, and simulation tiers have automated coverage.
- [x] A ten-year/1,000-entity soak completes with checksum `105da5fd449cc2d00ba1bf979642b22107db5b236eab30baac437f1b9b8bf088` on both hosted platforms.
- [x] Save/load, recovery, migrations, failed-migration preservation, and contract compatibility pass.
- [x] Content schemas, validation, stable IDs, sources/provenance, and Korean/English localization coverage pass.
- [x] Built-in/mod order, overrides, conflicts, save compatibility, and registry checksum pass on both hosted platforms with zero applicable diagnostics.

The simulation checksum is established by the exact-source assertion plus complete hosted suite passes; the registry checksum is directly logged. See the [passing report](evidence/M0-EXACT-SHA-7f62a97.md).

## M2 character simulation

SP-04 is complete. The [completion matrix](evidence/SP-04X2-COMPLETION.md) maps the seven criteria to the tests. The [final report](evidence/SP-04X2-EXACT-SHA-ad2e1e8.md) records the Mac measurements, both hosted jobs and inspection of the two development builds. Earlier entries below preserve the status at the time of each package.

SP-04B-L exact SHA `ff7420fbefb5dcb7d42dcff82746d61c39d02b7a` passed [hosted macOS arm64 and Windows x64 validation, build, complete tests, import, native export, automated smoke, manifest inspection, and artifact verification](evidence/SP-04B-EXACT-SHA-ff7420f.md). This establishes SP-04 criterion B15 only. SP-04 and M2 remain Active, SP-05 remains blocked, and the full SP-04 acceptance criteria remain unchecked.

SP-04C0 descriptor, agency, typed-kinship, authored v1/v2 normalization, and schema-6 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04C0-EXACT-SHA-7d4612d.md) at `7d4612d21784ceebbcd574ea00231785b9408036`. SP-04 and M2 remain Active, SP-05 remains blocked, and the full SP-04 acceptance criteria remain unchecked.

SP-04C1's bounded retinue, patronage, recommendation, employment-history, registered character-action, generic-memory, and schema-7 package has passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04C1-EXACT-SHA-d5d2705.md) at `d5d2705d3516c67a06e127dcfa867a854b37a21f`. Personal resources and every later marriage, lifecycle, succession, faction, battle, content, AI, and presentation package were still pending at C1 acceptance; the full SP-04 three-second turn budget remains unmet.

SP-04C2's abstract personal-wealth accounts, atomic registered transfers, bounded ledger/history, and authenticated schema-7-to-8 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04C2-EXACT-SHA-e2d9590.md) at `e2d9590afc409da30aef86226a8d90a0023fbda3`. Opaque estate holdings are reserved for C3; economy, land, household/faction treasuries, and later character packages remain outside C2. The full SP-04 three-second turn budget remains unmet.

SP-04C3's opaque owner-independent estate identities, defensive character-ownership queries, dead-owner preservation seam, accepted 64-holding bound, and authenticated schema-8-to-9 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04C3-EXACT-SHA-7b9f795.md) at `7b9f795320e5f4c14aa7e14185e7ba035fdf6847`. Physical/economic estates and inheritance behavior remain outside C3. The full SP-04 three-second turn budget remains unmet.

SP-04D0's immutable practice/proposal/betrothal/union/romance/history contracts, exact causal and eligibility validation, bounded canonical queries, and authenticated schema-9-to-10 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04D0-EXACT-SHA-f7fef24.md) at `f7fef247178776d7c6fb1c4bed56f09dece76ff4`. D0 adds no marriage workflow, household decision, relationship effect, lifecycle, succession, content, or presentation behavior. The full SP-04 criteria remain unchecked, and the three-second turn budget remains unmet.

SP-04D1's participant-issued political proposal/response/withdrawal, betrothal cancellation, adult fulfillment, deterministic causal-group retention, registered command/event, pending replay, and authenticated schema-10-to-11 package has passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04D1-EXACT-SHA-653ce71.md) at `653ce71d24bd81435ded9e65022dc29afd8f4810`. D1 adds no adult romance progression, household decision or movement, relationship consequence, lifecycle, succession, content, UI, AI, or platform behavior; the full SP-04 criteria and three-second turn budget remain unchecked.

SP-04D2's mutual-consent adult romance invitation/acceptance, one-step progression, completion/ending, deterministic race handling, bounded retention, legacy-route compatibility, and authenticated schema-11-to-12 package have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04D2-EXACT-SHA-62a5007.md) at `62a50075ca86b3466cca9c05825d4374e6cac366`. The package adds no proposal/union, relationship or memory effect, household decision/movement, coercion consequence, lifecycle, succession, content, UI, AI, or platform behavior. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04D3's narrow head-authorized household decisions, exact-custodian coerced political unions, harmful target-to-actor memories with zero attraction, system-authoritative condition changes, atomic marriage-lifecycle invalidation, internal death preview, and authenticated schema-12-to-13 compatibility package have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04D3-EXACT-SHA-93d3881.md) at `93d38810a87707a7c4c98c7392e2a2f20dc030fb`. Public death, succession/inheritance, later character packages, the full SP-04 criteria, and the three-second turn budget remain pending.

SP-04E0's reserved-system establishment of current legal-adoptive parentage, complete retained-marriage preflight, action-local parent bounds, and authenticated vocabulary-only schema-13-to-14 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E0-EXACT-SHA-30fd0ad.md) at `30fd0ad5f9a47eb15c0af27360ae31d72414a8ed`. It adds no guardianship, residence/family movement, effective-dated adoption history, pregnancy/birth, education, coming of age, inheritance, succession, content, UI, or platform behavior. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E1's bounded primary-guardianship state/query, reserved-system establishment workflow, and authenticated schema-14-to-15 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E1-EXACT-SHA-97b607a.md) at `97b607ae8df77dbd5c6fa5ab6b544000208cdb0e`. It grants no education, residence, custody, inheritance, succession, adult-regency, co-guardian, consent, content, UI, AI, battle, or platform behavior. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E2's reserved-system primary-guardianship ending and atomic replacement workflow, exact state/race revalidation, and authenticated vocabulary-only schema-15-to-16 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E2-EXACT-SHA-7491da8.md) at `7491da89985fedb18e423082a2fd9187b8899e52`. The package reuses guardianship-v1 state, changes no other subsystem, and adds no automatic birthday/death termination, authority/consent, education, pregnancy/birth, inheritance, succession, content, or presentation behavior. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E3's deterministic exact-birthday coming-of-age command/event, atomic `WardCameOfAge` primary-guardianship closure, and authenticated vocabulary-only schema-16-to-17 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E3-EXACT-SHA-59588be.md) at `59588be9d277dc4c4cb7ec98ef99e33591b0eeda`. The package adds no adult flag, birth, education, mutable ability/trait, public death, inheritance, succession, content, or presentation behavior. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E4's active-only, explicit-role, adult union-linked pregnancy registration and authenticated schema-17-to-18 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E4-EXACT-SHA-177346b.md) at `177346b7358e84da358f3bfac8057b6ea70ed412`. The package adds no conception scheduler, birth, child creation, pregnancy loss, death integration, inheritance, education, reproductive descriptors, content, UI, or AI. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E5's deterministic due/overdue pregnancy resolution, generated-child insertion, biological parent links, parental placement/trait validation, and authenticated vocabulary-only schema-18-to-19 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E5-EXACT-SHA-4b28fb7.md) at `4b28fb74bed9181ce021e1c5e32ef9d039b4e2e1`. The package adds no automatic scheduling or naming, pregnancy loss, twins, education, public death, inheritance, content, UI, or AI. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04E6's source-backed primary-guardian education attainment, runtime character-v3 effective abilities, authored v1/v2 separation, and authenticated schema-19-to-20 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04E6-EXACT-SHA-0928e44.md) at `0928e4484ef41da5ac31f5683af5347800a92dec`. The package adds no education scheduler/progress/levels, mutable definitions, relationship effects, public death, inheritance, succession, content, UI, or AI. The full SP-04 criteria and three-second turn budget remain unchecked.

SP-04F0's restricted public-death action/outcome, atomic character/marriage/guardianship/pregnancy lifecycle resolution, explicit household-head/custodian/career/retinue fail-closed seams, dead-owned wealth/estate preservation, and authenticated vocabulary-only schema-20-to-21 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F0-EXACT-SHA-783ccfb.md) at `783ccfb61357248158cf287ee69ba27b56c38f4a`. Inheritance, successor selection, career death closure, household-head/captive disposition, player continuity, full SP-04 acceptance, and the three-second budget remain open.

SP-04F1's atomic career-death proposal invalidation and service closure, retained-retinue preservation, household-head/current-custodian blockers, and authenticated structural schema-21-to-22 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F1-EXACT-SHA-23045a0.md) at `23045a06a39361ecf8d2ef341cc0458590322f0a`. Inheritance, successor selection, retinue succession, household-head/captive disposition, player continuity, full SP-04 acceptance, and the three-second budget remain open.

SP-04F2's non-head custodian-death custody release, canonical death-v3 evidence, unchanged household-head blocker, and authenticated structural schema-22-to-23 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F2-EXACT-SHA-ab8917a.md) at `ab8917a95ea064911a584cd640647374745fd2c7`. Reassignment, inheritance, successor selection, retinue succession, household-head replacement, player continuity, full SP-04 acceptance, and the three-second budget remain open.

SP-04F3's exact reserved-system household-head death handoff, unchanged ordinary death-v3 contract, mandatory head-change-v1 evidence, and vocabulary-only schema-23-to-24 migration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F3-EXACT-SHA-72e5bd3.md) at `72e5bd34f41f068c2e07a580e02522f8222eca30`. Its 50 focused cases and zero-warning full Release gate pass 904 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; validation, diff, LFS, focused formatter checks, and independent architecture/schema/verification reviews also pass. Automatic selection, legal succession, inheritance, claims, regency, retinue succession, player continuity, full SP-04 acceptance, and the three-second budget remain open.

SP-04F4's character-issued explicit heir designation/replacement/revocation intent, exact-current concurrency, bounded topology/overflow-safe lifecycle evidence, schema-25 structural persistence, frozen schema-24 F3 authentication, and deterministic participant-death ordering have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F4-EXACT-SHA-ebde538.md) at `ebde5387ac2d7398105f11043d9cdaeb2c2ae187`. Its 95 focused cases and zero-warning full Release gate pass 1,005 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. A designation grants no legal status and is not consumed by F3, inheritance, claims, regency, retinues, or player continuity. Full SP-04 acceptance and the three-second budget remain open.

SP-04F5's query-only pairwise legal-candidate evaluator, explicit transient rule inputs, typed biological/legal-adoptive/legacy-unknown descendant paths, current-F4-designation basis, canonical issue evidence, and schema/system/persistence neutrality have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F5-EXACT-SHA-bb9dcff.md) at `bb9dcffab8f517e7a2f9cb0b47072bb096fc7725`. Its 105 focused cases and zero-warning full Release gate pass 1,015 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. F5 adds no precedence, claim, selection, mutation, persisted law, inheritance, regency, or player continuity. Full SP-04 acceptance and the three-second budget remain open.

SP-04F6's query-only caller-bounded candidate-set enumeration has passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F6-EXACT-SHA-7e96930.md) at `7e96930d103081e981c0cf1a06736223e222bc07`. It scans every authoritative profile through the accepted F5 rule, returns each eligible candidate once with every recognized basis, orders complete results by canonical ID without implying precedence, and fails closed with an exact total and no partial set when the caller maximum is exceeded. Its 115 focused cases and zero-warning full Release gate pass 1,025 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. Schema 25, succession snapshot/system v1, persistence, commands/events, and F4/F5 behavior remain unchanged. Full SP-04 acceptance and the three-second budget remain open.

SP-04F7's neutral character-issued personal succession claims have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F7-EXACT-SHA-62e03b6.md) at `62e03b6e7d4a3965de4c97ed9b92e03b6d40fbe4`. F7 adds exact assertion/withdrawal, one active ordered-pair claim, 64/64 active capacities, 32 recent withdrawn records per subject with checked folding, subject-bounded authoritative queries, and no eligibility, precedence, selection, or downstream effect. Save schema 26 advances succession snapshot/system to v2 with an authenticated exact-F6 schema-25 migration and frozen fixture from `7e96930d103081e981c0cf1a06736223e222bc07`. Its 167 focused cases and zero-warning full Release gate pass 1,077 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. Full SP-04 acceptance and the three-second budget remain open.

SP-04F8's neutral character-issued succession support has passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F8-EXACT-SHA-c946c87.md) at `c946c8739d29e9f484bc921223e47cb5f24e38ab`. It adds exact declaration/replacement/withdrawal, one active record per ordered subject/supporter pair, 64/64 active capacities, 32 recent terminal records per subject with checked replaced/withdrawn folding, bounded authoritative queries, and no support strength, eligibility, precedence, selection, or downstream effect. Save schema 27 advances succession snapshot/system to v3 with an authenticated exact-F7 schema-26 migration and frozen fixture from `62e03b6e7d4a3965de4c97ed9b92e03b6d40fbe4`. Its 216 focused cases and zero-warning full Release gate pass 1,126 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. Full SP-04 acceptance and the three-second budget remain open.

SP-04F9's deterministic succession-death resolution has passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04F9-EXACT-SHA-d64ab31.md) at `d64ab315a96fda15a2802ebcc687bbf50924fa2c`. One exact reserved-system death workflow freezes explicit precedence over designation, typed descendants/adoption, principal spouse, typed collateral, claims, and support; selects, disputes, or records no successor; atomically composes existing death cleanup with personal-wealth and opaque-estate inheritance; records minimal distinct regency evidence; and transfers or explicitly ends/continues player control. Save schema 28 advances succession snapshot/system to v4 with one authenticated exact-F8 schema-27 migration. Its 307 focused cases and zero-warning full Release gate pass 1,217 Simulation.Core, 73 Game.Content, 6 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. The representative 1,000-character/100-resolution fixture is raw non-threshold evidence and does not establish the full-SP-04 three-second budget. Full SP-04 acceptance remains open.

SP-04G's observer-filtered application queries and minimum character-event integration have passing [exact-SHA hosted macOS arm64/Windows x64 evidence](evidence/SP-04G-EXACT-SHA-4bc88ae.md) at `4bc88aee38bda5cd67902fbb93f8386f5a87f380`. G adds one bounded surface for character, reused relationship, household, and succession views; live controlled-character continuity; one narrow three-type character battle-contribution adapter; and a registered wound action. It adds no final battle/tactical, political, faction, court, diplomacy, office, title, army, AI, content, or UI subsystem. Save schema 29 is vocabulary-only over the exact F9 schema-28 world shape and authenticates a frozen exact-F9 fixture before preserving its snapshot, checksum, diagnostics, pending command, resolution, continuity, and source bytes. Its 329-case focused slice and zero-warning full Release gate pass 1,239 Simulation.Core, 73 Game.Content, 18 Game.Application, and 18 repository tests; both hosted platforms repeat the complete suite during native export/smoke. SP-04/M2 remain Active and SP-05/SP-07/SP-08 remain blocked.

SP-04X1 adds a [bilingual 191 character register](CHARACTERS.md#sp-04x1-character-register) to the development campaign map. The [local Mac review](evidence/SP-04X1-LOCAL-6b7d853/README.md) and [hosted macOS arm64 and Windows x64 checks](evidence/SP-04X1-EXACT-SHA-6b7d853.md) cover the same implementation. The sample includes five historical and three fictional characters. It preserves the observer filters and save schema 29.

## M2 political simulation

[SP-05A](evidence/SP-05A-EXACT-SHA-3ad52ca.md) establishes explicit primary affiliations, internal blocs and faction service. A retinue leader can accept an offer from a different faction without changing personal employment, political allegiance or geographic control. Schema 30 preserves earlier worlds with an empty political registry.

[SP-05B](evidence/SP-05B-EXACT-SHA-e4a6243.md) adds subfaction treasuries, appointment by consent and negotiated financial autonomy. An endorsed request for sibling aid requires the ruler’s approval until the bloc gains internal discretion. Schema 31 preserves existing political memberships and service decisions.

[SP-05C](evidence/SP-05C-EXACT-SHA-af18ea0.md) connects two appointed officers and the ruler to faction budgets. Independent review or a successful appeal brings a proposal to the ruler. An adopted reserve floor binds pending and future grants. Schema 32 preserves earlier worlds without creating courts.

[SP-05D](evidence/SP-05D-EXACT-SHA-7a18194.md) covers imperial titles, civil offices, military honors and territorial appointments. Accepting a territorial appointment creates a legal claim. The existing controller, local appointee and local acceptance stay unchanged. Schema 33 adds an empty imperial register to older saves.

[SP-05E](evidence/SP-05E-EXACT-SHA-b0454f9.md) adds negotiated treaties, coalition funds, guarantors, withdrawal and peace. Every signatory must approve the final terms. Personal promises lapse on death while institutional obligations keep their deadlines. Schema 34 adds an empty diplomatic ledger and funds to earlier worlds.

[SP-05F](evidence/SP-05F-EXACT-SHA-26c581e.md) connects espionage to actual characters, service and relationships. Observations age in transit. Successful collusion can interrupt outgoing supplies at one stop, while exposure changes diplomatic risk. Schema 35 preserves prior obligations and adds an empty espionage journal.

[SP-05G](evidence/SP-05G-EXACT-SHA-34dd12b.md) adds coordinated coups, military defection, rebellion and external recognition. Court authority can change without invalidating earlier rulings. A garrison can change sides with its seat while appointments and personal service remain intact. Schema 36 records these decisions and subsequent transfers of contested seats.

[SP-05H](evidence/SP-05H-EXACT-SHA-51c5a52.md) connects the acting executive, treaties and garrisons to a campaign engagement. Independent field decisions and changes of allegiance affect capture and occupation. Settlement preserves the consent of an allied holder. Schema 37 keeps earlier crises and pending recognitions. The [SP-05 matrix](evidence/SP-05-COMPLETION.md) records all seven criteria.

## M2 population and economy

[SP-06A](evidence/SP-06A-EXACT-SHA-e7f64de.md) adds a household register for each participating locality. Migration and evacuation move whole households. Settlement costs come from the existing seat stores. A change of controller affects who can read the register and issue orders. Schema 38 preserves earlier campaigns without estimating populations.

[SP-06B](evidence/SP-06B-EXACT-SHA-0485e2a.md) connects household labor, harvests, local consumption, market access, taxes and relief. Both war and policy can deplete a store and displace registered households. Schema 39 preserves older settlements without creating economic sites. Combined population and economy workloads cover 1,160 fictional localities and include a 52-week replay.

[SP-06C](evidence/SP-06C-EXACT-SHA-d9404ec.md) adds accepted civil appointments, revocable tax authority and land revenue for officers and blocs. An inherited estate can carry a claim on future receipts, while the post falls vacant. Schema 40 preserves existing economic closes and pending policy orders.

[SP-06D](evidence/SP-06D-EXACT-SHA-441de53.md) adds public works, repair and upkeep. Civil authority and acceptance govern operation. Irrigation opens the full cultivated area and market access depends on an available road and functioning institutions. A hostile takeover damages the office and preserves outstanding work. Schema 41 keeps previous fiscal and civil settlements.

[SP-06E](evidence/SP-06E-EXACT-SHA-0deb2c1.md) separates family legacy from faction and subfaction studies. Research opens typed capabilities. Building permits affect new irrigation and market projects. Loss of a required institution suspends use while preserving learned knowledge. Schema 42 preserves earlier construction and fiscal history.

[SP-06F](evidence/SP-06F-EXACT-SHA-3480f60.md) connects local households and provisions to campaign forces, losses, prisoners and recovery. Schema 43 preserves earlier research, pending orders and fiscal history. The [completion matrix](evidence/SP-06-COMPLETION.md) covers all seven SP-06 acceptance criteria.

## M2 armies and logistics

[SP-07A](evidence/SP-07A-EXACT-SHA-eaa51f7.md) records standing armies, general-led contingents and persistent units. An army has up to three generals and eighteen units. Transfers and exchanges preserve the unit’s identity and equipment. Schema 44 preserves earlier garrisons and levies.

[SP-07B](evidence/SP-07B-EXACT-SHA-50f8d45.md) checks general-specific command limits, recruitment rules and active research. Each forecast returns applicable restrictions or the training duration. Standing transfers and exchanges respect individual ceilings. Schema 45 preserves older army assignments.

[SP-07C](evidence/SP-07C-EXACT-SHA-3381db1.md) charges households, equipment, money and grain at enrollment. Training takes local capacity and calendar time. Graduation, replacement and disbandment update the standing force. Schema 46 preserves earlier orders.

## Platform verification gates

- Through M3, Apple Silicon macOS is the primary interactive and visual development platform.
- Every accepted development revision must keep hosted Windows build/test/export/automated-smoke coverage healthy.
- Before M4 closes or a public demo ships, a physical Windows x64 machine must pass native smoke, input/display, packaged save, and representative playtesting checks.
- Before any public promotion, SP-15 must verify macOS signing/notarization, Windows Authenticode, Steam behavior, clean installs/updates, and release-candidate artifacts.

## Scheduling rule

Before M4, estimates are internal ranges only. After M4, record measured velocity across at least three completed work packages before publishing any Early Access window. If a gate cannot be met solo, reduce content breadth or presentation cost before altering core product pillars.

## Current work order

1. Preserve the completed SP-03 functional-map baseline established by the accepted Later Han Apple Silicon [working-tree presentation evidence](evidence/SP-03-later-han-map-working-tree-2026-07-13/README.md) and exact-SHA [hosted macOS/Windows evidence](evidence/SP-03-EXACT-SHA-f91dfce.md).
2. At the owner’s request, improve the [M2 campaign map presentation](evidence/SP-03-relief-working-tree-2026-12-30/README.md) before SP-04X1. Preserve the accepted SP-03 mechanics. Source refinement of historical boundaries and full-world content remains deferred.
3. Preserve the accepted SP-04A foundations for save integrity/recovery, typed-content validation/schema coverage, authoritative query naming, and evidence traceability at exact revision `eaa3aaf3a0687a231d2a3441e5be4954e905e9ea`, supported by the [passing hosted macOS arm64/Windows x64 report](evidence/SP-04A-EXACT-SHA-eaa3aaf.md).
4. Preserve the locally verified SP-04B-L bounded directional relationship/memory kernel, schema-5 migration chain, observer-filtered summaries, bounded-history evidence, local performance results, and accepted exact-SHA SP-04B-H hosted evidence at `ff7420fbefb5dcb7d42dcff82746d61c39d02b7a`.
5. Preserve the SP-04C0 character-v2 descriptor/condition/typed-kinship contracts, owning-pack override lineage, strict authored v1/v2 normalization, authenticated schema-5-to-6 migration, and exact-SHA hosted evidence at `7d4612d21784ceebbcd574ea00231785b9408036`.
6. Preserve SP-04C1's bounded career/social-action kernel, atomic generic-memory consequences, authenticated schema-6-to-7 migration, independent-remediation record, and exact-SHA hosted evidence at `d5d2705d3516c67a06e127dcfa867a854b37a21f`.
7. Preserve SP-04C2's sparse personal-wealth accounts, registered atomic transfers, bounded ledger/history, authenticated schema-7-to-8 migration, independent-remediation record, and exact-SHA hosted evidence at `e2d9590afc409da30aef86226a8d90a0023fbda3`.
8. Preserve SP-04C3's opaque owner-independent estate identities, dead-owner persistence seam, accepted 64-holding bound, authenticated schema-8-to-9 migration, and exact-SHA hosted evidence at `7b9f795320e5f4c14aa7e14185e7ba035fdf6847`.
9. Preserve SP-04D0's immutable marriage foundation, authenticated schema-9-to-10 migration, independent-remediation record, and exact-SHA hosted evidence at `f7fef247178776d7c6fb1c4bed56f09dece76ff4`.
10. Preserve SP-04D1's political proposal/response/betrothal/union workflow, causal-group retention, authenticated schema-10-to-11 compatibility package, and exact-SHA hosted evidence at `653ce71d24bd81435ded9e65022dc29afd8f4810`.
11. Preserve SP-04D2's adult non-explicit mutual-consent romance workflow, authenticated schema-11-to-12 compatibility package, and exact-SHA hosted evidence at `62a50075ca86b3466cca9c05825d4374e6cac366`.
12. Preserve SP-04D3's household/coercion/condition-lifecycle package, authenticated schema-12-to-13 compatibility, independent-remediation record, and exact-SHA hosted evidence at `93d38810a87707a7c4c98c7392e2a2f20dc030fb`.
13. Preserve SP-04E0's legal-adoptive-parent establishment, authenticated vocabulary-only schema-13-to-14 compatibility, independent-remediation record, and exact-SHA hosted evidence at `30fd0ad5f9a47eb15c0af27360ae31d72414a8ed`.
14. Preserve SP-04E1's primary-guardianship establishment, authenticated schema-14-to-15 compatibility, independent-remediation record, and exact-SHA hosted evidence at `97b607ae8df77dbd5c6fa5ab6b544000208cdb0e`.
15. Preserve SP-04E2's guardianship termination/replacement and schema-15-to-16 compatibility package with exact-SHA hosted evidence at `7491da89985fedb18e423082a2fd9187b8899e52`.
16. Preserve SP-04E3's deterministic coming of age, atomic guardianship closure, schema-16-to-17 compatibility, independent-remediation record, and exact-SHA hosted evidence at `59588be9d277dc4c4cb7ec98ef99e33591b0eeda`.
17. Preserve SP-04E4's active-only pregnancy registration, schema-17-to-18 compatibility, independent-remediation record, and exact-SHA hosted evidence at `177346b7358e84da358f3bfac8057b6ea70ed412`.
18. Preserve SP-04E5's deterministic pregnancy birth resolution, generated-child insertion, schema-18-to-19 compatibility, independent-remediation record, and exact-SHA hosted evidence at `4b28fb74bed9181ce021e1c5e32ef9d039b4e2e1`.
19. Preserve SP-04E6's primary-guardian education attainment, runtime-v3/authored-v1-v2 separation, schema-19-to-20 compatibility, independent-remediation record, and exact-SHA hosted evidence at `0928e4484ef41da5ac31f5683af5347800a92dec`.
20. Complete — SP-04F0 restricted public death is accepted at exact SHA `783ccfb61357248158cf287ee69ba27b56c38f4a` with hosted macOS arm64/Windows x64 evidence.
21. Complete — SP-04F1 career-death obligation closure is accepted at exact SHA `23045a06a39361ecf8d2ef341cc0458590322f0a` with hosted macOS arm64/Windows x64 evidence.
22. Complete — SP-04F2 custodian-death custody release is accepted at exact SHA `ab8917a95ea064911a584cd640647374745fd2c7` with hosted macOS arm64/Windows x64 evidence.
23. Complete — SP-04F3 exact household-head death handoff is accepted at exact SHA `72e5bd34f41f068c2e07a580e02522f8222eca30` with hosted macOS arm64/Windows x64 evidence, without treating the supplied replacement as a legal heir.
24. Complete — SP-04F4 explicit personal heir designation is accepted at exact SHA `ebde5387ac2d7398105f11043d9cdaeb2c2ae187` with hosted macOS arm64/Windows x64 evidence, without granting the designation legal status.
25. Complete — SP-04F5 pairwise legal-candidate eligibility is accepted at exact SHA `bb9dcffab8f517e7a2f9cb0b47072bb096fc7725` with hosted macOS arm64/Windows x64 evidence, without adding precedence, selection, claims, or a persisted law.
26. Complete — SP-04F6 caller-bounded candidate-set enumeration is accepted at exact SHA `7e96930d103081e981c0cf1a06736223e222bc07` with hosted macOS arm64/Windows x64 evidence, without adding precedence, selection, claims, mutation, or persistence.
27. Complete — SP-04F7 neutral personal succession claims are accepted at exact SHA `62e03b6e7d4a3965de4c97ed9b92e03b6d40fbe4` with hosted macOS arm64/Windows x64 evidence, without adding claim strength, precedence, selection, resolution, or downstream effects.
28. Complete — SP-04F8 neutral explicit succession support is accepted at exact SHA `c946c8739d29e9f484bc921223e47cb5f24e38ab` with hosted macOS arm64/Windows x64 evidence, without adding support strength, eligibility, precedence, selection, resolution, or downstream effects.
29. Complete — SP-04F9 deterministic succession resolution, inheritance, minimal regency hooks, and player continuity are accepted at exact SHA `d64ab315a96fda15a2802ebcc687bbf50924fa2c` with hosted macOS arm64/Windows x64 evidence and save schema 28.
30. Complete — SP-04G observer-filtered character/relationship/household/succession queries, minimum battle contribution mapping, registered wounds, and save schema 29 are accepted at exact SHA `4bc88aee38bda5cd67902fbb93f8386f5a87f380` with hosted macOS arm64/Windows x64 evidence.
31. Complete — SP-04X1 is accepted at `6b7d853f1596958dafde0982c4b7c5f3df1b04ef`. Each hosted platform passed 1,358 tests, import, native export and smoke. Both downloaded artifacts passed inspection.
32. Complete — SP-04X2 closes SP-04 at `ad2e1e8d74c5ec50b817a05f22f2b29b6b5dc74f`. The slowest of three measured turns took 198.997 ms and the slowest detailed read took 4.244 ms. Both hosted platforms passed 1,361 tests each and both downloaded artifacts passed inspection.
33. Complete — SP-05A political membership and service is accepted at `3ad52ca87ad9cad0c699b2195541829341046f34`. Both hosted platforms passed 1,391 tests each, import, export and smoke. Both downloaded artifacts passed inspection.
34. Complete — SP-05B subfaction governance is accepted at `e4a62435333623917b73f6d1feb5a9f6fec221ba`. Both native hosted platforms passed 1,421 tests each, import, export and smoke. Both downloaded packages passed inspection.
35. Complete — SP-05C faction courts and council decisions are accepted at `af18ea0544d8f61cc3ea79585ab459adfb708bbc`. Both hosted platforms passed 1,453 tests each, import, native export and smoke. Both downloaded builds passed inspection.
36. Complete — SP-05D imperial edicts and legal grants are accepted at `7a181949fdc0049d955f9d0b659d5b7bbfae9ce6`. Hosted macOS and Windows each passed 1,502 tests, import, native export and smoke. Both downloaded packages passed inspection.
37. Complete — SP-05E treaties and coalitions are accepted at `b0454f975fc470926fbfa67e067d3823eb323242`. Hosted macOS and Windows each passed 1,565 tests, import, native export and smoke. Both downloaded packages passed inspection.
38. Complete — SP-05F espionage and counterintelligence are accepted at `26c581eda63d5d0aa7c750bfce4da6b7dd3e33ec`. Hosted macOS and Windows each passed 1,663 tests, import, native export and smoke. Both downloaded packages passed inspection.
39. Complete — SP-05G coups, defections and independence are accepted at `34dd12b57d8f74f21d98d4d9cbb8f9c19549a7ea`. Hosted macOS and Windows each passed 1,755 tests, import, native export and smoke. Both downloaded packages passed inspection.
40. Complete — SP-05H campaign wars are accepted at `51c5a522ea9666bd576770e918b9d4dd68791730`. Hosted macOS and Windows each passed 1,870 tests, import, native export and smoke. Both downloaded packages passed inspection. SP-05 is complete.
41. Complete — SP-06A locality population is accepted at `e7f64de4b4144589917a3418aa22df1c1b86742b`. Each hosted job passed 1,957 tests, import, native export and launch. Both downloaded packages passed inspection.
42. Complete — SP-06B local economy is accepted at `0485e2a01671af604fc28b52d30a8bc47a96a629`. Each hosted job passed 2,065 tests, import, native export and launch. Both downloaded packages passed inspection.
43. Complete — SP-06C civil administration is accepted at `d9404ecaf61580c982808bcf30469056300df61a`. Each hosted job passed 2,158 tests, import, native export and launch. Both downloaded packages passed inspection.
44. Complete — SP-06D construction and institutions are accepted at `441de5339400941d351a5746bccd16e0412d071d`. Each hosted job passed 2,250 tests, import, native export and launch. Both downloaded packages passed inspection.
45. Complete — SP-06E family legacy and institutional research are accepted at `0deb2c1dd44e9ebde516ec2149739c858cb0d025`. Each hosted job passed 2,378 tests, import, native export and launch. Both downloaded packages passed inspection.
46. Complete — SP-06F local levies and field provisions are accepted at `3480f60cc9833e6e3d072f9f3f475781d10dea19`. Both hosted jobs passed 2,501 tests, import, native export and launch. Both downloaded packages passed inspection. SP-06 is complete.
47. Complete — SP-07A standing army organization is accepted at `eaa51f7609133eb26cf263e035b58e17533ff91d`. Both hosted jobs passed 2,611 tests, import, native export and launch. Both downloaded packages passed inspection.
48. Complete — SP-07B recruitment permissions are accepted at `50f8d4582b8d7e65f46379369223b8edaca53119`. Both hosted jobs passed 2,735 tests, import, native export and launch. Both downloaded packages passed inspection.
49. Complete — SP-07C recruitment and training are accepted at `3381db145217994486de4a561629cd6e1c917e18`. Both hosted jobs passed 2,911 tests, import, native export and launch. Both downloaded packages passed inspection.

M0, M1, SP-03, SP-04, SP-05 and SP-06 are complete. M2 remains active. [SP-07 armies, recruitment, equipment and logistics](plans/SP-07-armies-recruitment-equipment-logistics.md) is active. Three of seven criteria are met. The next workstream covers army splits and mergers, command changes, allegiance and unit identity. SP-08 remains blocked by SP-07.

See the [subsystem plan index](plans/README.md) for dependency status.
