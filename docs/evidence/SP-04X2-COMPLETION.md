# SP-04X2 completion matrix

The [SP-04 plan](../plans/SP-04-characters-family-marriage-succession.md) defines the seven criteria below. The [X2 brief](../codex/prompts/11-sp04-x2-closeout.md) limits the work to existing character rules, demonstrated gaps and one integrated measurement. The [master plan](../MASTER_PLAN.md) governs character control, independent affiliations, consent, deterministic persistence and tier changes.

| Dependency | Verification |
|---|---|
| SP-01 and SP-02 | [M1 baseline](M0-EXACT-SHA-7f62a97.md) and the accepted [package index](../plans/README.md) |
| Succession and controlled views | [F9](SP-04F9-EXACT-SHA-d64ab31.md) and [G](SP-04G-EXACT-SHA-4bc88ae.md) |
| Historical and custom sample | [X1 hosted builds](SP-04X1-EXACT-SHA-6b7d853.md) and [bilingual Mac captures](SP-04X1-LOCAL-6b7d853/README.md) |

The audit started at `9de2f7c`. The [final verification report](SP-04X2-EXACT-SHA-ad2e1e8.md) ties every pass below to `ad2e1e8`. Requirement, workstream, edge and test numbers follow their order in the plan. Test prefixes identify the existing cases in [Simulation.Core](../../tests/Simulation.Core.Tests), [Game.Application](../../tests/Game.Application.Tests) and [Repository](../../tests/Repository.Tests).

## Acceptance

| Criterion | Direct evidence | Result |
|---|---|---|
| 1. Persistent historical and custom characters | `CharacterInspectorTests` checks exact origins, separate IDs, bilingual views and compressed atomic save/load for all eight entries. `CharacterTests` and C1 validate typed descriptors and service. Missing or changed required packs leave the save untouched. | Pass |
| 2. Distinct social consequences | `EveryDimensionChangesIndependentlyAndNeverClamps` exercises nine dimensions. D304C now commits the same expulsion across eight prior relationship states. It checks the actual resulting memory and differences in resentment, fear and trust while preserving attraction. No global loyalty score is used. | Pass |
| 3. Political marriage and consensual adult romance | D104, D106, D204–D208 and D221 cover political-only childhood arrangements, refusal, revalidation, consent, progression and independent legal and emotional states. | Pass |
| 4. Deterministic life cycle | E0–E6 cover adoption, guardianship, maturity, pregnancy, birth and education. F002, F007, F901–F906 cover death races, wealth and estate inheritance, regency, disputes, continuity and recovery. F902 now verifies a last-member family through restoration. | Pass |
| 5. Coercion never advances romance | D302B and D303–D304C exercise custody, expulsion, incorporation and coerced unions. Affected routes invalidate, release does not recreate consent and attraction receives no positive change. | Pass |
| 6. Play continues through a valid successor | F901, F902 and F905–F906 cover a selected successor, a disputed result, no successor, simultaneous deaths and later actions. `ControlledFacadeTracksRealSuccessionAcrossReplayRestoreAndContinuation` tests the same observer facade before and after a real transfer and checks privacy after replay and restore. | Pass |
| 7. Bounded processing and histories | The [integrated test](../../tests/Game.Application.Tests/RelationshipPerformanceTests.cs) measures every turn and complete character read, exercises 1,000 memory folds and pins the checksum. B retention tests exercise 64 detailed links, 128 archives, 16 memories per link and one distant aggregate. F9 verifies the 256-resolution cap. | Pass |

## Contract and edge audit

| Plan coverage | Baseline evidence | X2 decision and verification |
|---|---|---|
| Goal, workstream 1, requirements 1–2, tests 1 | A and C0 structured identities, names, abilities, aptitudes, ambitions, traits, flaws, reputation, typed kinship and conditions | Passed with existing records. Characters remain the controlled actors. Household and family membership are separate. |
| Public IDs, commands and events | Versioned `EntityId` references, registered action payloads for careers, relationships, marriage, household decisions and designation, typed birth, death and succession events | Passed without a new public contract. Career actions with no memories, multiple subjects and repeated subjects use the same event protocol. Duplicate source/index pairs outside the changed group still fail. Overflow leaves career and relationship state unchanged. |
| Workstream 2, requirements 3–5, tests 2 | B observer matrix, decay and retention, G filtered queries and F9 inheritance | Added direct memory ownership evidence. Private memories stay personal. Participants and the public retain their ordinary visibility after succession. An heir's own history and exact dimensions stay independent. |
| Workstream 3, requirements 1, 2 and 6 | C1–C3 invitations, patronage, recommendations, employment including household service, personal accounts, ledgers and opaque estates | Passed. Membership, employment and ownership remain distinct. F1 closes service on death and F9 handles property separately. |
| Workstream 4, requirements 6–10, edges 1–2 and 6, tests 1, 3–4 | A/C0 reject bad parentage, age and self-links. D0 checks kinship, duplicate spouses, cultural limits and widow remarriage. D1–D3 cover political unions, concubinage and consent. F007G covers a competing death. | D106 and D302B verify stale acceptance and custody. A new X1 test removes optional memory descriptions in both languages and verifies localized text and hidden rows. |
| Workstream 5, requirements 7 and 11, tests 5 | E0–E6 legal adoption, guardian changes, maturity, inherited trait subset, generated identity and acquired abilities | Passed. `DueBirthResolvesAtomicallyWithExactAffectedIdsAndQueries` and education replay tests preserve distinct child state. |
| Workstream 6, requirement 12, edges 3–5, tests 5 | F0–F3 public death, head replacement, pregnancy closure and custody. F4–F8 candidates, designation, claims and support. F9 inheritance, regency and control. | F505, F703 and F808 keep custody and claims distinct. F902 preserves the extinct family’s historical membership with no survivor, no inheritance and ended control. A disputed case continues without a controlled character. F903 covers a minor, incapacitated heir. |
| Workstream 7, battle contract, tests 6 | G's bounded participant inputs include abilities and directional modifiers | `CharacterBattleBoundaryAdapterTests` exercises canonical input, wounds, capture, rescue, shared memories and exact succession death through serialized commands. Later consumers can use the resulting events. |
| Read models, persistence, tests 7 | G whitelist for `CharacterProfile`, `RelationshipSummary`, `HouseholdView` and `SuccessionView`. X1 manifest-aware `WorldSnapshot` restores. `SaveStoreTests`, `CharacterObserverIntegrationSchemaMigrationTests` and the golden soak cover migration, recovery and determinism. | Schema 29 unchanged. `TierChangesPreserveThePopulatedCharacterSample` cycles a synthetic entity through all tiers and compares the populated character, relationship, career, marriage and succession snapshots. Earlier schema 1–2 inputs are synthetic. |

## Remaining boundaries

- SP-04 preserves character history and regency evidence. The accepted F9 scope requires an explicit living replacement for a household head. An extinct family and a vacant household are separate cases. Household dissolution and a living incumbent’s transfer of power remain deferred.
- SP-05 owns faction and imperial allegiance, subfactions, offices, titles, sovereign legitimacy, diplomatic consequences and cancellation triggered by future allegiance changes. Current household consequences operate on personal relationships. SP-05 may now start.
- SP-07 and SP-08 own military and tactical consumers. SP-10 owns autonomous political decisions and tier policy. SP-11–SP-13 own expanded interface, creation and roster work. Human review of development content is still required for promotion.
- The measured workload covers routine character processing. Mass succession stress cases, a complete integrated campaign, physical Windows play, production signing and public release keep their own gates under [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md) and the [roadmap](../ROADMAP.md).
