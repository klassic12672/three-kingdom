# SP-05 — Factions, Court, Emperor, Diplomacy, and Espionage

## Metadata

| Field | Value |
|---|---|
| Status | Complete |
| Master-plan version | [0.2.0](../MASTER_PLAN.md) |
| First required milestone | M2 |
| Dependencies | [SP-03](SP-03-campaign-map-regions-routes-supply.md), [SP-04](SP-04-characters-family-marriage-succession.md) |
| Affected ADRs | [ADR index](../adr/README.md) |

## Goal

Model overlapping political authority so personal networks, subfactions, courts, emperors, diplomacy, and espionage can reshape the unification war without replacing it.

## Non-goals

- A single faction-membership flag that owns every character and territory relationship.
- Automatic obedience to imperial edicts or legal appointments.
- Omniscient diplomacy or guaranteed-correct intelligence.
- A separate short-form coup or court game mode.

## Requirements

- Represent states/major factions, subfactions, retinues, court blocs, coalitions, alliances, vassals, tributaries, and imperial institutions independently.
- Subfactions may hold officers, personal troops, estates/territory, treasury, objectives, succession preferences, and a relationship with the parent faction.
- Track personal service, political membership, military command, territorial appointment, and sovereign recognition separately.
- Courts have offices, councils, agendas, proposals, influence, patronage, and access to the ruler/emperor.
- The emperor is a character plus an institution with trust, custody/location, court access, seal/document authority, and directive credibility.
- Support granting 작위, 관직, 군호, and territorial appointments; grants create legal status/claims but do not transfer actual control.
- Treaty clauses include peace, non-aggression, military/supply access, alliance, coalition goal, war contribution, territory/claim recognition, marriage, hostages, tribute, vassalage, prisoner exchange, separate-peace limits, and guarantors.
- Coalitions define objectives, leadership, contributions, territorial division, captured-person handling, cohesion, and withdrawal rules.
- Espionage uses real characters with cover, access, suspicion, information, loyalties, relationships, and possible double-agent behavior.
- Coups and defections depend on prepared networks, access, troops, gates/stops, documents, and recognition; no single button guarantees success.
- Political and military outcomes generate cross-system memories, prestige, legitimacy, claims, and factional power changes.

## Public contracts

- Extends `EntityId` for factions, subfactions, courts, offices, titles, treaties, clauses, coalitions, imperial documents, spy missions, and claims.
- Diplomacy, appointment, council, edict, coalition, coup, and espionage actions extend `CampaignCommand`.
- Treaty, recognition, appointment, betrayal, intelligence, coup, defection, and legitimacy outcomes extend `CampaignEvent`.
- `PoliticalMembership`, `ServiceRelationship`, `OfficeTenure`, `TerritorialClaim`, and `TreatyAgreement` are independent state contracts.
- `PoliticalSituationView`, `CouncilView`, `DiplomaticOfferView`, and `IntelligenceReport` expose only knowledge available to the player character.
- Coalition and allegiance data populate `BattleSetup`; defections, captures, performance, and withdrawals return through `BattleResult`.

## Data flow

```text
Characters + territories + offices + relationships + intelligence
→ political memberships and agendas
→ proposals, edicts, treaties, plots, and orders
→ authority/access/credibility/interest resolution
→ appointments, agreements, claims, defections, coups, and memories
→ campaign ownership, army, economy, and battle systems
```

## Implementation workstreams

1. Define faction, subfaction, membership, service, treasury, agenda, autonomy, and recognition state.
2. Implement offices, councils, proposals, influence, satisfaction/expectation, patronage, and ruler decisions.
3. Implement emperor custody, edicts, seals, appointments, credibility, compliance, forgery/dispute hooks, and 협천자 consequences.
4. Implement clause-based diplomacy, negotiation evaluation, treaties, coalitions, vassalage, and breach consequences.
5. Implement spy recruitment, cover/access, reports, suspicion, missions, double agency, collusion, and counterintelligence.
6. Implement coups, defections, subfaction rebellion/independence, provincial recognition, and political aftermath.
7. Integrate political structures into war declarations, alliance participation, battle command, captured territory, and peace.

## SP-05A political membership and service

The first independently verifiable step covers primary faction affiliation, an optional compatible subfaction, separate faction service and an observer-filtered read model. The [politics guide](../POLITICS.md) defines the v1 contracts, authority checks and service transitions. An existing retinue leader can serve another faction while keeping personal ties, allegiances and geographic state. This package changes no authored 191 alignment.

| Check | Required proof |
|---|---|
| Separate affiliations | Reject incompatible membership and missing leadership mandates. Preserve unaffiliated people, personal employment, retinue ties, trust and geographic control. |
| Decisions | Validate both parties, every exit, competing offers, stale revisions, custody, incapacity, death and event identity. |
| Knowledge | Limit political reads to the controlled person and their own leadership role. Check ended and transferred control. |
| Persistence | Validate canonical state, pending replay, tier transitions, diagnostic evidence, schema 29→30, recovery and historical checksums. |
| Platform | Confirm the same implementation on local Apple Silicon and hosted macOS arm64 and Windows x64, including export, smoke and artifacts. |

[SP-05A verification](../evidence/SP-05A-EXACT-SHA-3ad52ca.md) passed at `3ad52ca87ad9cad0c699b2195541829341046f34` on local Apple Silicon and hosted macOS arm64 and Windows x64. The first acceptance criterion is met through registered decisions, a populated retinue and independent private relationships. These are simulation and application contracts. The game has no faction-service controls yet.

## SP-05B subfaction officers and financial autonomy

This step completes the internal resource and agenda decisions of the first workstream. [The rules and worked example](../POLITICS.md#sp-05b-officers-funds-and-internal-autonomy) specify an independent treasury, appointment by consent, a choice between autonomy and sibling aid, and the decision that changes after parent recognition.

| Gate | Evidence required |
|---|---|
| Officers | Separate leadership, nomination, consent, dismissal, resignation, custody, death and stale decisions |
| Budgets | Finite parent reserve, positive disbursement, atomic transfer, no double spending or self-approval |
| Political choice | Supervised aid, endorsement, withdrawal, rejection, pledge, recognition and delegated aid |
| Information | Recheck control, limit draft, nomination and treasury disclosure to eligible actors |
| Persistence | Schema 30→31, preserved service decisions, replay, tier changes, source authentication and recovery |
| Platform | Local gates and Apple Silicon export plus hosted tests, export, smoke and artifact inspection at the implementation revision |

[SP-05B verification](../evidence/SP-05B-EXACT-SHA-e4a6243.md) passed at `e4a62435333623917b73f6d1feb5a9f6fec221ba` on local Apple Silicon and hosted macOS arm64 and Windows x64. The second acceptance criterion is met through the steward’s consent and endorsement, a finite treasury, competing objectives and the change in approval authority after recognition.

SP-05B recognition grants internal financial discretion. SP-05G covers external recognition of a new political power.

## SP-05C faction court and reserve decisions

The [council rules](../POLITICS.md#sp-05c-faction-courts-and-council-decisions) cover the second workstream. Appointed officers can propose and review an unallocated reserve floor. An objection blocks access to the ruler unless the sponsor can pay for an appeal. The ruler's decision affects both officers’ future standing and the amount available for later grants.

| Gate | Required evidence |
|---|---|
| Offices | Consent, eligibility, separation of decision makers, replacement and stale orders |
| Council | Independent review, opposition, appeal, active patronage, satisfaction, withdrawal and explicit ruler decisions |
| Campaign | Enforce an adopted floor in the existing SP-05B allocation path, including competing and replayed orders. Keep territorial control independent. |
| Information and performance | Verify a role-filtered cached read, loss of authority, sub-three-second routine turns and a cached court view under 100 ms |
| Persistence | Migrate the populated schema-31 fixture, preserve pending orders, verify interleaved grants and rulings, tier changes, recovery and replay |
| Platform | Local Apple Silicon and hosted macOS arm64 and Windows x64 tests, native exports, smoke and artifact checks on the same implementation |

[SP-05C verification](../evidence/SP-05C-EXACT-SHA-af18ea0.md) passed at `af18ea0544d8f61cc3ea79585ab459adfb708bbc` on local Apple Silicon and hosted macOS arm64 and Windows x64. The third acceptance criterion is met. Officeholders control proposal and review access, and the ruler’s decision changes which budget requests can be fulfilled.

SP-05C covers faction offices and the ruler's council. SP-05D covers imperial appointments and directives.

## SP-05D imperial edicts and legal grants

The [imperial rules](../POLITICS.md#sp-05d-imperial-edicts-and-legal-grants) cover the third workstream. The fourth acceptance criterion requires evidence that a grant changes legal standing while territorial control and local acceptance stay independent.

| Gate | Required evidence |
|---|---|
| Authority | An available emperor or an eligible host ruler with custody, seat control and seal access. Test release, challenge, recovery, trust and credibility limits. |
| Procedure | Distinct current witness, messenger and recipient. Test handoff, refusal, seal mismatch, disputed documents and loss of authority. |
| Grants | Four legal categories, territorial claim provenance, exclusive living incumbents, death and reissue. Compare geography, armies, service, court and personal resources before and after. |
| Information | Verify controlled witness, carrier, recipient and observer visibility, including transfer and ended control. |
| Persistence | Migrate the exact schema-32 fixture. Verify canonical order, pending replay, invalid evidence, retained grants, recovery and tier transitions. |
| Platform | Local gates and Apple Silicon development launch plus hosted macOS arm64 and Windows x64 tests, import, native export, smoke and inspected artifacts at the same implementation. |

[SP-05D verification](../evidence/SP-05D-EXACT-SHA-7a18194.md) passed at `7a181949fdc0049d955f9d0b659d5b7bbfae9ce6` on local Apple Silicon and hosted macOS arm64 and Windows x64. The fourth acceptance criterion is met. In the territorial appointment tests, accepting the edict gives the recipient a legal claim. The rival faction retains control and the local appointee remains in office.

## SP-05E treaties and coalitions

The fourth workstream covers the [negotiation and coalition rules](../POLITICS.md#sp-05e-treaties-and-coalitions). The fifth acceptance criterion requires enforceable commitments, independent decisions by each member and a defined outcome when a signatory dies.

| Gate | Required evidence |
|---|---|
| Negotiation | Validate clauses and references, bounded evaluation, competing signatures, counteroffers, rejection, authority loss and expiry. |
| Performance of terms | Show conserved funds, one payment per pledge, vassalage constraints, default, surety, separate peace, withdrawal, cohesion and joint settlement. Keep legal agreements independent of control and custody. |
| Continuity | Distinguish personal and institutional terms. Cover a selected successor, a dispute, vacancy, outside-faction succession and regency with the actual SP-04 resolution. |
| Knowledge and timing | Recheck the controlled signatory before returning a cached offer. Exercise a 1,000-character, 20-faction workload with a turn under three seconds and a cached view under 100 ms on the local Mac. |
| Persistence | Verify the populated schema-33 fixture, registration, canonical ordering, retained diagnostics, stale pending decisions, tier transitions, recovery and deterministic replay. |
| Platform | Verify the same implementation on local Apple Silicon and hosted macOS arm64 and Windows x64 including tests, native import, export, launch and inspection of both packages. |

[SP-05E verification](../evidence/SP-05E-EXACT-SHA-b0454f9.md) passed at `b0454f975fc470926fbfa67e067d3823eb323242` on local Apple Silicon and hosted macOS arm64 and Windows x64. The fifth acceptance criterion is met. Ratified terms govern contributions, surety, breach and peace. A successor’s mandate depends on the actual succession decision and the obligations that survive it.

## SP-05F espionage and counterintelligence

The fifth workstream implements [character-based espionage](../POLITICS.md#sp-05f-espionage-and-counterintelligence). The sixth acceptance criterion requires uncertain reports and consequences for political or military decisions.

| Gate | Evidence required |
|---|---|
| Agency and authority | Offer, consent, refusal, recall, real service cover, loyalty, contact trust, changes of control and loss of cover. |
| Information | Reproduce partial, mistaken and fabricated reports. Verify observation dates, aging, role-specific disclosure and the absence of hidden mission or allegiance leaks. |
| Consequences | Test voluntary double agency, collusion, counterintelligence, exposure changing diplomatic risk, time-limited disruption and competing orders at an actual depot. |
| Persistence | Migrate the populated schema-34 fixture. Verify pending replay, deterministic evidence, invalid histories, tier changes, diagnostic eviction and recovery. |
| Performance | On the local Mac resolve ten concurrent missions in a 1,000-character, 20-faction scenario with turns under three seconds and cached reads under 100 ms. Record save and load costs separately. |
| Platform | Check the same implementation on local Apple Silicon and hosted macOS arm64 and Windows x64 including tests, Godot import, native export, launch and package inspection. |

[SP-05F verification](../evidence/SP-05F-EXACT-SHA-26c581e.md) passed at `26c581eda63d5d0aa7c750bfce4da6b7dd3e33ec` on local Apple Silicon and hosted macOS arm64 and Windows x64. The sixth acceptance criterion is met. Reports can be partial, mistaken or fabricated. An accepted insider can help interrupt supplies. Exposure changes the defending ruler’s assessment of the sponsor.

## SP-05G coups, defections and independence

The sixth workstream covers [political crises and their aftermath](../POLITICS.md#sp-05g-coups-defections-and-independence). SP-05H integrates these consequences with campaign warfare.

| Gate | Required evidence |
|---|---|
| Preparation | Check independent commitments, government and military authority, gate access, supplies, treasury consent, document provenance, competing orders and loss of participants. |
| Execution | Test success and failure, military opposition, local acceptance, directional trust, imperial claims and standing. Distinguish control of the court, defection, rebellion, suppression and recognition. |
| Campaign effects | Exercise new and displaced decision makers, actual control and army allegiance, preserved legal and personal relationships, protected funds and diplomatic risk. |
| Knowledge | Check participant-only preparations, public outcomes, changes of control and the current outside executive’s recognition right. |
| Compatibility | Preserve the populated schema-35 fixture, verify replay, tier transitions, pending decisions, tamper rejection, diagnostic eviction and recovery. |
| Performance | Run ten concurrent defections across 20 factions and 1,000 people. Check the local three-second turn and 100 ms cached read budgets and record save and load timings. |
| Platform | Verify the same implementation on local Apple Silicon and hosted macOS arm64 and Windows x64 with tests, import, export, launch and inspection of both downloads. |

[SP-05G verification](../evidence/SP-05G-EXACT-SHA-34dd12b.md) passed at `34dd12b57d8f74f21d98d4d9cbb8f9c19549a7ea` on local Apple Silicon and hosted macOS arm64 and Windows x64. This completed the sixth workstream. Six of seven criteria were met at that revision.

## SP-05H campaign wars

The seventh workstream connects political decisions to [campaign hostilities](../POLITICS.md#sp-05h-campaign-wars). The seventh criterion requires an observable round trip from authority and agreements through independent field decisions to control, custody, reputation and peace.

| Gate | Required evidence |
|---|---|
| Declaration | Check effective authority, rival ownership, directional non-aggression, peace, truce, claims, imperial appointments and grounds for retaliation. |
| Allies | Require a relevant active agreement, payment when a charter requires it, voluntary acceptance, independent objectives and the right to decline or withdraw. |
| Political battle boundary | Test a multi-faction setup with real mandates, geography, approach routes, supply and independent command. Recheck military allegiance after a prepared defection. Return performance, withdrawal, custody and political memories. |
| Territory and peace | Verify occupation, coalition awards, surviving appointments, preserved stores and claims, external recapture, changed signers, independent votes, restoration and truce expiry. |
| Knowledge and saves | Check current control, separation of private orders and invitations, exact schema-36 migration, deterministic replay, tier transitions, altered evidence, diagnostic eviction and recovery. |
| Performance | Run ten simultaneous campaigns with 20 factions and 1,000 people. Verify the local three-second turn and 100 ms cached view targets. Record save and load times. |
| Platform | Verify the implementation on local Apple Silicon and hosted macOS arm64 and Windows x64 with tests, import, export, launch and inspection of both downloads. |

[SP-05H verification](../evidence/SP-05H-EXACT-SHA-51c5a52.md) passed at `51c5a522ea9666bd576770e918b9d4dd68791730` on local Apple Silicon and hosted macOS arm64 and Windows x64. Political authority and treaties determine participation and command. Military outcomes return to campaign control, custody, political standing and peace. All [seven acceptance criteria](../evidence/SP-05-COMPLETION.md) are met.

SP-05H owns the political contributions to setup and results. SP-07 retains persistent tactical unit preparation and loss accounting. SP-08 retains the real-time battle runtime. SP-06 depends on all seven SP-05 acceptance criteria.

## Edge cases and failure handling

- Conflicting memberships are allowed only when their relationship types permit them; invalid exclusive memberships fail validation.
- Death, deposition, capture, or defection of a negotiator/officeholder triggers defined succession, ratification, or cancellation behavior.
- Treaty clauses specify whether obligations survive ruler/faction succession.
- An edict whose emperor, seal, witnesses, or delivery becomes invalid is disputed rather than silently applied.
- A spy may provide stale, partial, fabricated, or misinterpreted information; reports record confidence and observation date.
- Coalition members may fight on one side while retaining separate objectives and refusing commands outside their obligations.

## Performance budget

- Routine faction/court/diplomacy resolution remains inside the overall 3-second campaign-turn budget.
- Opening a known diplomatic or court view returns within 100 ms from cached read models.
- AI negotiation evaluation uses bounded candidate clauses rather than exhaustive combinatorial search.

## Tests

- Independent service, membership, office, claim, and control state tests.
- Subfaction loyalty, autonomy, succession, rebellion, and transfer tests.
- Imperial grant, compliance, credibility, disputed seal, and forged-document tests.
- Treaty construction, ratification, inheritance, breach, coalition contribution, and peace tests.
- Spy cover, access, uncertainty, double-agent, detection, and collusion tests.
- Multi-faction `BattleSetup` and defection/withdrawal `BattleResult` tests.

## Acceptance criteria

- [x] Characters can lead loyal retinues while serving within another faction.
- [x] Subfactions possess meaningful officers, resources, agendas, and paths to autonomy or control.
- [x] Courts and offices influence decisions rather than acting only as passive bonuses.
- [x] Imperial grants create legal effects without transferring actual control automatically.
- [x] Clause-based treaties and coalitions resolve obligations, contributions, breaches, and succession.
- [x] Espionage is character-based, uncertain, and capable of political/military effects.
- [x] Political conflict remains integrated with the wider campaign war.

## Risks

| Risk | Mitigation |
|---|---|
| Political layers confuse players | Provide relationship/authority views that answer who serves, controls, appoints, claims, and recognizes whom. |
| Diplomacy search becomes expensive or exploitable | Bound clause sets, use transparent valuations, and test adversarial offers. |
| Emperor control becomes an unconditional snowball bonus | Model credibility, court resistance, competing recognition, escape, and abuse consequences. |
| Spies feel random | Expose confidence, access, risk, and causal factors without revealing hidden truth. |

## Deferred work

- Complete 고평릉사변 and 이궁지쟁 bookmarks.
- Full imperial-document forgery presentation and handwriting/seal minigames.
- Multiplayer diplomatic negotiation.
- Additional post-1.0 institutional government forms.
