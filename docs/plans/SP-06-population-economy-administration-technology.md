# SP-06 — Population, Economy, Administration, and Technology

## Metadata

| Field | Value |
|---|---|
| Status | Complete |
| Master-plan version | [0.2.0](../MASTER_PLAN.md) |
| First required milestone | M2 |
| Dependencies | [SP-03](SP-03-campaign-map-regions-routes-supply.md), [SP-04](SP-04-characters-family-marriage-succession.md), [SP-05](SP-05-factions-court-emperor-diplomacy-espionage.md) |
| Affected ADRs | [ADR index](../adr/README.md) |

The [SP-05 completion matrix](../evidence/SP-05-COMPLETION.md) closes the last dependency. The [SP-06 completion matrix](../evidence/SP-06-COMPLETION.md) records all seven verified criteria.

## Goal

Make territory valuable through people, production, institutions, local cooperation, delegated government, and long-term progression rather than uniform building slots or abstract income alone.

## Non-goals

- Individual civilian simulation.
- A modern industrial supply-chain economy.
- Identical administration for every culture.
- Technology dominated by repeated small percentage bonuses.

## Requirements

- Track locality-level registered households, refugees, military-age population, local elites, cultural groups, skilled labor, public order, health, and food security at an aggregate level.
- Recruitment, casualties, migration, captivity, famine, raids, taxation, and settlement change real population pools.
- Model agriculture, commerce, crafts/resources, treasury, stored grain/supplies, and transport constraints.
- Territory provides limited value without an accepted administrator, functioning institutions, local cooperation, and connected routes.
- Support direct rule, appointed administrators, personal estates, land grants, hereditary expectations, autonomous tributaries, and recognized local rulers.
- Administrative titles use the geographic system's localized names while mapping to universal authority responsibilities.
- Buildings/institutions require location, labor, resources, time, policy permission, and maintenance where applicable.
- Separate family legacy progression from faction/subfaction institutional research.
- Research branches unlock formations, units, equipment, buildings, institutions, policies, perks, and further research.
- Distinguish technology, institution, building, policy, doctrine, perk, and tradition.
- Historical families may have unique legacy branches; custom families choose and develop equivalent archetypes without permanent inferiority.

## Public contracts

- Extends `EntityId` for population groups, economic stores, administrators, estates, buildings, institutions, research nodes, policies, doctrines, perks, and traditions.
- Administrative, economic, construction, tax, migration, grant, policy, and research actions extend `CampaignCommand`.
- Production, shortage, migration, unrest, construction, appointment, grant, and unlock results extend `CampaignEvent`.
- `LocalityEconomyView`, `PopulationView`, `AdministrationView`, and `ProgressionView` expose knowledge-appropriate read models.
- Population/economy/technology state persists in `WorldSnapshot` and supplies recruitment/logistics consumers.

## Data flow

```text
Population + land/resources + administrator + institutions + routes + policies
→ daily/turn production and demand
→ stores, taxes, migration, order, construction, and research
→ recruitment/supply capacity and political satisfaction
→ campaign events and player-facing reports
```

## Implementation workstreams

1. Define aggregate population groups, household accounting, demographics, migration, public order, and health/food state.
2. Implement production, consumption, local stores, taxation, trade hooks, treasury, and shortages.
3. Implement administrator authority, competence, corruption/loyalty hooks, local acceptance, delegation, estates, and land grants.
4. Implement buildings/institutions, prerequisites, construction queues, damage, maintenance, and capture behavior.
5. Implement family legacy and faction/subfaction research graphs with typed unlocks.
6. Connect population/economy to recruitment, supply, war damage, refugees, occupation, and subfaction power.
7. Build locality, administration, construction, and progression reports for the 191 slice.

## SP-06A locality population

The first package establishes [household registers, movement and settlement](../POPULATION.md). A scenario can open a register at a designated seat without changing the geographic source data. Earlier saves keep their wars, orders and stores. All numerical examples are fictional.

| Gate | Required evidence |
|---|---|
| Census | One register per locality, separate cultures, whole households, overlapping demographic counts, bounded totals and immutable reads. |
| Decisions | Live executive control, direct foot access and capacity, voluntary moves, evacuation, local settlement and atomic payment. |
| Interaction | Preserve people and elites through occupation and peace. Check contested authority, concurrent transfers and daily production over alternating turns. |
| Knowledge | Check the controlled character after a coup, succession, custody or loss of a seat. Limit public stop totals by intelligence. |
| Persistence | Migrate exact schema-37 inputs, preserve pending actions, reproduce earlier checksums, reject altered registers and recover from backups. |
| Performance | Run 1,160 synthetic registers with 20 factions and 1,000 characters in both submission orders. Verify identical state, turns below three seconds, cached reads below 100 ms and save and load below five seconds on the local Mac. |
| Platform | Pass repository gates and local Apple Silicon export and smoke. Verify hosted Mac and Windows tests, import, native export, launch and downloaded packages at the same implementation. |

[SP-06A verification](../evidence/SP-06A-EXACT-SHA-e7f64de.md) passed at `e7f64de4b4144589917a3418aa22df1c1b86742b` on local Apple Silicon and hosted macOS arm64 and Windows x64. Household movement, stock payments, authority and migration meet the first package contract. The performance sample covers population processing only.

## SP-06B local economy

The second package connects the [economic rules](../ECONOMY.md) to SP-06A households, SP-03 stores and routes, SP-05 executive authority, espionage and occupation. It targets the first and seventh acceptance criteria for the bounded M2 simulation.

| Gate | Required evidence |
|---|---|
| Production | Replace fixed daily output at participating seats only. Bound crops and crafts by labor and capacity, account for actual elapsed days, and retain fractional grain, tax and consumption. |
| Finance | Check rates, controller changes and available actors. Collect tax only on realized sales and fund relief from prior receipts. Keep other budgets separate. |
| Transport | Respect paired road access, season, disruption, household traffic, the supplier's needs, warehouse space and an interrupted depot. |
| Consequences | Compare actual withdrawal with occupation, and high taxation with no tax. Verify displacement, provisions, post-shortage recovery and restored state in those cases. |
| Knowledge and saves | Check a live private report, immutable earlier reads, expiring authority, exact schema-38 migration, event chronology, replay and backup recovery. |
| Performance | Exercise 1,160 active localities with population and economic processing together. Check order independence, three-second turns, 100 ms cached reads, five-second save and load operations and 52 weeks of replay. |
| Platform | Pass local gates and native Apple Silicon checks, plus hosted macOS arm64 and Windows x64 tests, export, launch and inspection of both packages on the same revision. |

[SP-06B verification](../evidence/SP-06B-EXACT-SHA-0485e2a.md) passed at `0485e2a01671af604fc28b52d30a8bc47a96a629` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 1 is met through persistent effects of a real occupation and a separate tax decision on households and supplies. Criterion 7 is met for the bounded M2 population and economic workloads, including 52 weeks across 1,160 localities. The report treats the separate large relationship save and reference hardware as outstanding performance checks.

## SP-06C civil administration

The third workstream adds [civil appointments, delegated taxation and land revenue](../ADMINISTRATION.md) at economic localities. It addresses criterion 4. SP-06D connects civil effectiveness and acceptance to functioning institutions for criterion 3.

| Gate | Required evidence |
|---|---|
| Mandate | Verify executive nomination, local acceptance, independent consent, exclusive posts, active service, resignation, dismissal and interim authority after death, capture or loss of allegiance. |
| Delegation | Test fiscal caps, recall, pending commands, coups, recognized breakaways, occupation, restoration and separation of civil office from legal title. |
| Effects | Compare direct government, competence, integrity, commitment and vacancy. Conserve gross tax across leakage, retained income and remittance. |
| Land grants | Bind existing private estates, enable independent spending by officers and blocs, verify revocation costs, real SP-04 succession, confirmation, disputes and absence of an heir. |
| Information and persistence | Check live role-based reports, old and new fiscal receipts, exact schema-39 migration, authority and estate history, replay, rejection of altered records and backup recovery. |
| Performance | Verify 200 officials, 1,160 participating localities, 1,000 characters and 20 factions in both input orders. Measure three-second turns, 100 ms cached reads and five-second save and load budgets. |
| Platform | Pass repository gates and Apple Silicon export and launch, then verify the same revision in hosted macOS arm64 and Windows x64 tests, import, native export, launch and both downloads. |

[SP-06C verification](../evidence/SP-06C-EXACT-SHA-d9404ec.md) passed at `d9404ecaf61580c982808bcf30469056300df61a` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 4 is met. An officer or bloc can retain and invest real tax revenue. Revocation changes cooperation and future receipts. Inheriting an estate requires separate confirmation of a hereditary grant.

## SP-06D construction and institutions

The fourth workstream connects [public works and maintained institutions](../CONSTRUCTION.md) to civil authority, local production, road access and military control. It targets criterion 3 at participating M2 sites.

| Gate | Required evidence |
|---|---|
| Decisions | Check explicit location suitability, executive permission, prerequisites, queue priority, cancellation, partial work and commissioning. |
| Resource costs | Reserve food, charge each worker-day once and reconcile maintenance, stores, farm labor, skilled labor, output and taxes over three- and four-day turns. |
| Usable value | Compare a serving officer with a vacancy, low acceptance with local investment, cultivated land with and without irrigation and a working market with a missing or disconnected partner. |
| Damage and control | Check missed maintenance, an actual wartime transfer, both peace outcomes, recovery of the same building, reauthorization and preserved projects. |
| Information and saves | Verify role restrictions, prior fiscal receipts, the exact schema-40 input, pending authority before and after a coup or capture, rejection of altered work and backup recovery. |
| Performance | Exercise 1,160 sites, 200 administrators and 600 projects with reversed inputs. Measure three-second turns, cached reports below 100 ms and save and load below five seconds on the local Mac. |
| Platform | Run repository gates, native Apple Silicon export and smoke, hosted Mac and Windows tests, import, export, launch and inspection of both downloads at the implementation revision. |

[SP-06D verification](../evidence/SP-06D-EXACT-SHA-441de53.md) passed at `441de5339400941d351a5746bccd16e0412d071d` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 3 is met for the bounded M2 simulation. Administrative vacancy, local cooperation, working irrigation and market connections affect real harvests, tax receipts, stocks and ongoing work.

## SP-06E family legacy and institutional research

The fifth workstream adds [family and institutional branches](../PROGRESSION.md) and targets criteria 5 and 6. It leaves the historical 191 owner assignments, dedicated screen, recruitment and tactical use of military grants to later work.

| Gate | Required evidence |
|---|---|
| Authored data | Validate the v1 catalog, Korean and English names, prerequisites, typed grants, equivalent family choices, valid overrides, failed overrides and required manifests. |
| Ownership | Verify eligibility, partial progress, succession, simultaneous studies, competing orders, coups, defection, separation, recognition, suppression and occupation. |
| Consequences | Exercise all ten grant types, nested prerequisites, dates, real irrigation and market admission, suspended capabilities and recovery without relearning. |
| Knowledge and persistence | Test controlled-character access, cache invalidation, immutable earlier reports, exact schema-41 migration, replay, pending orders, diagnostic eviction, tamper rejection and backup recovery. |
| Performance | Compare five turns of study by 200 families, 20 factions and 20 blocs across 1,160 localities in both orders. Measure three-second turns, 100 ms cached reads and five-second save and load budgets. |
| Platform | Pass repository gates and local Apple Silicon export and launch. Inspect hosted macOS arm64 and Windows x64 tests, import, export, smoke and both packages on the implementation revision. |

[SP-06E verification](../evidence/SP-06E-EXACT-SHA-0deb2c1.md) passed at `0deb2c1dd44e9ebde516ec2149739c858cb0d025` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criteria 5 and 6 are met for the bounded M2 simulation. Families, factions and blocs have separate, configurable research histories. Study grants typed capabilities and opens further study. New irrigation and market projects can require active knowledge. A missing institution suspends dependent use without erasing progress.

## SP-06F local levies and field provisions

The sixth workstream connects [levies and field provisions](../LEVIES.md) to census groups, economic seats, tributary authority, regional shipments and the campaign war. It targets criterion 2. The seventh workstream uses the locality, civil, construction, progression and levy reports delivered with their systems. A dedicated campaign interface and historical placements remain outside these simulation gates.

| Gate | Required evidence |
|---|---|
| Recruitment | Debit eligible people and labor, preserve dependants and overlapping traits, honor mandate, institution, population and supply limits, and cancel superseded orders. |
| Provisions | Reserve civilian needs, pay from real stock, count field fractions, cover alternating turns, test interrupted deliveries, shortfalls, demobilization and recovery. |
| Campaign | Compare supply and withdrawal decisions, levy losses, capture, occupation, displacement, grant authority, defection and peace. Conserve people through 104 turns and restore the next close. |
| Knowledge and saves | Verify private live reports, prior readings, the exact schema-42 input, preexisting and pending orders, replay, corruption rejection and backup recovery. |
| Performance | Compare six turns of levy and regional decisions in both orders over 1,160 localities, 20 garrisons and 1,000 characters. Check three-second turns, 100 ms cached reads and five-second saves and loads. |
| Platform | Pass repository gates, local Apple Silicon export and launch, and hosted Mac and Windows tests, import, export, smoke and package inspection on the implementation revision. |

[SP-06F verification](../evidence/SP-06F-EXACT-SHA-3480f60.md) passed at `3480f60cc9833e6e3d072f9f3f475781d10dea19` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 2 is met. Raising a levy debits civilian manpower and seat stores. Provisions, battlefield losses, captivity, occupation and settlement affect subsequent economic and military capacity. SP-06 is complete. M2 remains active and SP-07 is ready.

## Edge cases and failure handling

- Population values cannot become negative; unresolved fractional changes use deterministic remainder accounting.
- Occupation does not instantly convert acceptance, taxation, institutions, or local elites.
- Administrator death/capture leaves a vacancy and defined interim authority rather than deleting queues/resources.
- Territory transfer specifies ownership of local stores, personal estates, debts, and ongoing construction.
- Research unlocks remain tied to their owning family/faction/subfaction and do not duplicate on allegiance change without an explicit transfer rule.
- A missing required institution disables dependent capability with a clear explanation instead of deleting progress.

## Performance budget

- Batch-resolve locality production/population using data-oriented arrays inside the overall 3-second turn budget.
- Opening an economy or technology view returns within 100 ms from cached summaries.
- Research prerequisite evaluation is cached and invalidated only by relevant changes.

## Tests

- Population conservation, migration, casualty, refugee, famine, and recovery tests.
- Production, consumption, tax, store, transport, and shortage tests.
- Administrator vacancy, competence, land grant, inheritance expectation, autonomy, and occupation tests.
- Construction prerequisite, capture, damage, cancellation, and completion tests.
- Family versus faction/subfaction research ownership and unlock tests.
- Long-war depopulation and post-war restoration soak scenarios.

## Acceptance criteria

- [x] Localities contain persistent population and stores that warfare and policy can change.
- [x] Recruitment and supply draw from real local/regional capacity.
- [x] Administration, acceptance, institutions, and connections determine usable territorial value.
- [x] Land grants empower officers/subfactions and create meaningful revocation/inheritance consequences.
- [x] Family legacy and faction/subfaction technology are distinct and data-driven.
- [x] Research unlocks typed capabilities rather than relying primarily on flat modifiers.
- [x] Economy and population processing meet campaign performance targets.

## Risks

| Risk | Mitigation |
|---|---|
| Economic detail creates repetitive micromanagement | Delegate routine policy, surface exceptions, and make administrators meaningful. |
| Population data implies false precision | Use households/groups, uncertainty where appropriate, and documented historical estimates. |
| Technology becomes ahistorical progression fantasy | Gate content by date, culture, institutions, teachers, captured knowledge, and scenario configuration. |
| Land grants produce unstoppable vassals | Balance satisfaction and administrative value against autonomy, inheritance, and military power. |

## Deferred work

- Fully simulated trade markets and price arbitrage.
- Epidemic system beyond initial health hooks.
- Detailed religion/philosophy institutions.
- Post-1.0 economic content for later bookmarks.
