# SP-07 — Armies, Recruitment, Equipment, and Logistics

## Metadata

| Field | Value |
|---|---|
| Status | Active |
| Master-plan version | [0.2.0](../MASTER_PLAN.md) |
| First required milestone | M2 |
| Dependencies | [SP-03](SP-03-campaign-map-regions-routes-supply.md), [SP-04](SP-04-characters-family-marriage-succession.md), [SP-05](SP-05-factions-court-emperor-diplomacy-espionage.md), [SP-06](SP-06-population-economy-administration-technology.md) |
| Affected ADRs | [ADR index](../adr/README.md) |

The [SP-06 completion matrix](../evidence/SP-06-COMPLETION.md) closes the last dependency. The [existing levy register](../LEVIES.md) provides aggregate manpower and field provisions. SP-07A adds the standing army register and a private organizational report.

## Goal

Create persistent armies whose composition, command relationships, recruitment, equipment, readiness, ammunition, transport, and supply determine campaign and tactical capability.

## Non-goals

- Instant recruitment or replenishment detached from people/equipment.
- More than three generals or eighteen units in one army.
- Tactical combat resolution implementation, owned by SP-08/SP-09.
- Individually equipping every soldier.

## Requirements

- An army contains up to three general-led contingents; each general commands up to six units.
- Preserve contingent ownership and identity when armies combine, split, reinforce, retreat, or change allegiance.
- Units have persistent type, culture, home/recruitment source, manpower, experience, morale baseline, cohesion, equipment, ammunition, formation knowledge, and service obligations.
- Unit categories include line/shield infantry, spear/polearm infantry, assault infantry, archers, crossbowmen, light/shock cavalry, horse archers, heavy hybrid cavalry, siege units, naval infantry, ships, militia, and regional units.
- Generals define normal, penalized, forbidden, and unlockable recruitment access by unit category/culture/institution.
- Recruitment consumes eligible population, equipment, money/supplies, authority, location capacity, and time.
- Replacement troops require compatible pools and reduce experience/cohesion until integrated.
- Readiness reflects mobilization, command changes, training, supply, fatigue, losses, weather, and recent movement.
- Track food, fodder, ammunition types, siege stores, transport capacity, and local resupply permissions.
- Support army stances such as march, forced march, encamp, defend, raid, conceal/ambush, besiege, and naval transport.
- Reinforcement eligibility depends on routes, command/coalition relationship, readiness, timing, and battlefield capacity.

## Public contracts

- Extends `EntityId` for armies, contingents, units, equipment sets, ammunition loads, recruitment orders, supply trains, and transports.
- Recruitment, organization, equipment, stance, movement-support, resupply, and reinforcement actions extend `CampaignCommand`.
- Muster, readiness, shortage, attrition, reinforcement, disbandment, and allegiance outcomes extend `CampaignEvent`.
- `ArmyState`, `ContingentState`, and `UnitState` persist in `WorldSnapshot`.
- `ArmyBattleContribution` transforms eligible campaign units into `BattleSetup` entries without losing persistent IDs.
- `BattleResult` updates manpower, morale, cohesion, experience, equipment, ammunition, capture, and commander state.

## Data flow

```text
Population + equipment + authority + general permissions + location
→ recruitment and training
→ persistent units/contingents
→ army organization, stance, movement, readiness, and supply
→ BattleSetup
→ BattleResult
→ replacements, recovery, capture, disbandment, or continued campaign service
```

## Implementation workstreams

1. Define army, contingent, persistent unit, equipment, ammunition, readiness, and transport state.
2. Implement general command capacity and recruitment permission evaluation.
3. Implement recruitment/training queues, population/equipment consumption, replacement integration, and disbandment returns.
4. Implement army composition, split/merge, command changes, allegiance changes, and persistent identity.
5. Implement stores, supply consumption, resupply, transport, shortage, attrition, encampment, and stances.
6. Implement reinforcement eligibility/timing and campaign-to-battle adapters.
7. Build army organization, recruitment, supply, and readiness UI queries for the 191 slice.

## SP-07A standing army organization

This first package implements [army, contingent and unit state](../ARMIES.md) and targets criterion 1. Its internal transfers and exchanges exercise the limits without creating or disbanding units. SP-07B evaluates general-specific recruitment. SP-07C covers training and disbandment. Splits and mergers, operational logistics, reinforcements and unit-level battle results remain open.

| Gate | Required evidence |
|---|---|
| Structure | Enforce one to three distinct generals, one to six units each and eighteen total. Match standing manpower to the geographic army. Validate identities, original owners, equipment, ammunition, transport and readiness inputs. |
| Decisions | Verify same-owner transfers, full exchanges, stale rivals, exact authority, death, captivity, coups, defection, commitment and stand-down. |
| Campaign | Check two full standing rosters through an existing campaign battle with paid levies and verify that each force is counted once. |
| Information and saves | Recheck player control and current authority, preserve immutable reports, restore an exact schema-43 input, replay assignments and custody after diagnostic eviction and reject inconsistent data. |
| Performance | Run 20 full armies and 360 units in both input orders. Measure fresh and cached reports below 50 ms, campaign turns below three seconds and save and load below five seconds. |
| Platform | Pass repository gates and native Apple Silicon export and launch. Verify hosted Mac and Windows tests, import, export, smoke and both downloads at the same implementation revision. |

[SP-07A verification](../evidence/SP-07A-EXACT-SHA-eaa51f7.md) passed at `eaa51f7609133eb26cf263e035b58e17533ff91d` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 1 is met. A standing army has at most three general-led contingents with at most six units each. The campaign engagement cases preserve standing rosters. Unit-level battle contributions and losses still require the later battle interface.

## SP-07B command capacity and recruitment permissions

The second workstream implements [recruitment permissions](../RECRUITMENT.md) and targets criterion 3. It checks whether a particular type is eligible and previews its training duration. It leaves population and equipment debits, payment, queues, replacement and disbandment to SP-07C.

| Gate | Required evidence |
|---|---|
| Command | Enforce separate unit and personnel ceilings in actual transfer and exchange orders. Preserve earlier assignments and allow recovery from an overage. |
| Rules | Validate all four modes, every category, cultural access, real registered households, personal aptitude, operational facilities, mandatory typed grants and suspended knowledge. |
| Authority | Verify family, faction and bloc ownership, allegiance changes, temporary separation, recognition, captivity, war commitment and current station. |
| Content and reporting | Validate the v1 payload, both languages, mod ordering and rollback. Test immutable private reports and a real study sequence from the authored catalogs. |
| Persistence | Migrate a schema-44 input with an outstanding exchange, validate activation and command history, reject damaged data and recover from a backup. |
| Performance | Compare reversed inputs across 20 armies, 60 generals and 16 types each. Measure 50 ms fresh and cached reports, three-second turns and five-second save and load budgets. |
| Platform | Run repository gates, Apple Silicon export and launch and hosted Mac and Windows test, import, export, smoke and package checks on one implementation revision. |

[SP-07B verification](../evidence/SP-07B-EXACT-SHA-50f8d45.md) passed at `50f8d4582b8d7e65f46379369223b8edaca53119` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 3 is met. Unit and personnel limits govern assignments. Each recruitment forecast accounts for the specific general, current flag, local population, institutions and research, and gives reasons for blocked choices.

## SP-07C recruitment and training

The third workstream implements [recruitment, replacement, training and disbandment](../TRAINING.md) and targets criterion 4. Eligibility comes from SP-07B. Local households, finite kits, grain, treasury funds, training places and campaign time limit actual service.

| Gate | Required evidence |
|---|---|
| Enrollment | Verify first-day authority, permission, location, revision races, headcount limits, shared households, actual equipment, payment and civilian food cover. |
| Queue | Check separate site and general limits, waiting orders, three and four day periods, cancellation, disruption, occupation, command changes and return to station. |
| Service | Verify identity, supplied ammunition, replacement deficits, integration, assignments, recoverable equipment, returning families and displaced veterans. |
| Campaign | Measure graduation and disbandment in geographic strength, a real campaign engagement and coup history. Preserve existing levy and campaign results. |
| Content and reporting | Validate the versioned catalog, both languages and invalid overrides. Verify authority, privacy and immutable reports. |
| Saves | Migrate the exact schema-45 transfer. Rebuild after diagnostic eviction, reject changed orders, stations, costs and strength, and recover without rewriting a file. |
| Performance | Run 20 training sites in both orders with 1,160 localities. Measure fresh and cached reports below 50 ms, turns below three seconds and save and load below five seconds. |
| Platform | Run repository gates and native Apple Silicon export and launch. Verify Mac and Windows tests, import, export, smoke and downloaded packages at one implementation revision. |

[SP-07C verification](../evidence/SP-07C-EXACT-SHA-3381db1.md) passed at `3381db145217994486de4a561629cd6e1c917e18` on local Apple Silicon and hosted macOS arm64 and Windows x64. Criterion 4 is met. Recruitment and replacement consume actual households, money, provisions, matching equipment, training places and time. Integration and disbandment preserve unit and population history.

The next workstream covers army splits and mergers, command changes, allegiance and unit identity. Criteria 2 and 5 through 7 remain open.

## Edge cases and failure handling

- A general's death/capture transfers the contingent according to chain of command, relationship, and battle result; units do not vanish.
- Defection may transfer some or all of a contingent based on loyalty and preparation.
- An invalid recruitment order reserves nothing and reports missing population, equipment, institution, permission, or funds.
- Interrupted recruitment returns defined recoverable resources and leaves already trained manpower in an explicit state.
- Over-capacity armies cannot add units but may temporarily carry disorganized survivors pending reorganization.
- Naval transport requires valid ports/ferries, capacity, and route; armies cannot embark from arbitrary shoreline positions.

## Performance budget

- Army organization and readiness queries return within 50 ms for normal UI use.
- Daily supply/readiness processing remains within the overall campaign-turn budget.
- Transforming 54 active units plus reinforcement candidates into `BattleSetup` completes within 200 ms excluding scene loading.

## Tests

- Three-general/eighteen-unit capacity and contingent identity tests.
- Recruitment permission, population/equipment consumption, training, cancellation, and replacement tests.
- Split, merge, commander death, defection, capture, and disbandment tests.
- Food/fodder/ammunition consumption, resupply, shortage, attrition, and forced-march tests.
- Land, river, coastal, and naval transport eligibility tests.
- Reinforcement timing and campaign/battle round-trip tests.

## Acceptance criteria

- [x] Armies enforce three generals, six units per general, and eighteen total units.
- [ ] Units persist across campaigns and battles with manpower, experience, equipment, and identity intact.
- [x] General-specific recruitment permissions and unlocks produce clear valid/invalid outcomes.
- [x] Recruitment/replacement consumes real population, resources, equipment, location capacity, and time.
- [ ] Supply, transport, readiness, stances, and route access affect operational capability.
- [ ] Eligible multi-faction reinforcements enter `BattleSetup` deterministically.
- [ ] `BattleResult` updates the same persistent units without duplication or loss.

## Risks

| Risk | Mitigation |
|---|---|
| Logistics overwhelms players | Provide delegation, forecast days of supply, warnings, and clear route visualization. |
| Unit restrictions feel arbitrary | Show exact cultural, general, institution, technology, and equipment reasons. |
| Persistent units snowball permanently | Model replacements, officer turnover, equipment loss, fatigue, and institutional catch-up. |
| Army split/merge creates state bugs | Preserve stable unit/contingent IDs and test every ownership transition. |

## Deferred work

- Detailed individual weapon inventories.
- Mercenary markets beyond scenario-specific contracts.
- Advanced fleet construction and ship refitting, expanded in SP-09.
- Automated army templates beyond basic saved compositions.
