# Standing army organization

[SP-07A](plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07a-standing-army-organization) assigns the standing personnel of an existing campaign army to named contingents and persistent units. A scenario opens the register at a turn boundary. The existing 191 map and older saves receive no invented units, equipment or commanders.

## Roster

The [v1 contracts](../src/Simulation.Core/ArmyContracts.cs) separate current command, original ownership and service. Each registered army must correspond to an existing geographic army and political garrison.

| Record | Constraints |
|---|---|
| Army | One to three contingents. The garrison commander heads one of them. Total manpower equals the geographic army’s standing strength. |
| Contingent | One adult general and one to six units. The owner is the original faction or that general’s registered bloc. Each general can lead only one contingent, including across armies. |
| Unit | Unique identity, type, category, localized name key, culture, home and recruitment localities, service obligation, authorized and present manpower, experience, morale, cohesion, training, fatigue and known formations. |
| Equipment | One set per unit. The number equipped cannot exceed current manpower. Horse units require a mount type. Condition uses a scale of 0 to 1,000. |
| Ammunition | Unique load per ammunition kind within the unit. Archers and horse archers record arrows and crossbowmen record bolts even when the load is empty. |
| Transport | Each entry has its own identity, kind, capacity and current load. Pack animals, wagons, river craft, coastal craft and ocean craft can be recorded. |

The upper bound is 18 units per army. A fourth general or a seventh unit in one contingent is invalid even if the army as a whole has room. A commander of another garrison cannot take a second post. Generals must be available at activation and belong to the original faction. A unit can never occupy two slots. Equipment set, ammunition load and transport instance IDs are also unique across the register. Units can share equipment types. One unit type cannot describe two different categories.

Geography remains authoritative for current location, military flag, travel mode, movement orders, standing strength, supply and demand. [Local levies](LEVIES.md) keep their separate census, provisions and battle losses. In the two-army test, the attackers’ 18 units contain 1,495 people. The garrison contributes 1,515 after 20 paid levies join. The defenders contribute 1,000 standing personnel and ten levies. Local resistance adds 500. Battle resolution charges the levy losses once. Applying individual standing-unit casualties belongs to a later workstream.

## Transfers and exchanges

The current executive or army commander may issue an [organization order](../src/Simulation.Core/ArmyOrganization.cs) for a day of the current turn. The order identifies the current faction, army, expected revision, source and receiving contingent, moving unit and optional exchange unit.

- **Transfer** moves a unit into an open slot. The source must retain at least one unit.
- **Exchange** trades one unit in each direction atomically. Two contingents with six units each can exchange even in a full army.

Both groups must have the same owner and be in the same army. The issuer, commander and both generals must be alive, capable and free. An accepted `army_organization.v1` order is rechecked in date, phase, priority and event-ID order. A successful `army_reorganized.v1` advances the army’s revision by one. A competing order using the previous revision cancels without partial movement. A unit keeps its personnel, experience, formations, service, equipment and ammunition.

[SP-07B](RECRUITMENT.md#command-capacity) adds individual limits to unit count and actual manpower. Neither side of a transfer or exchange may increase an excess. The new-unit eligibility check is separate from the command of existing units.

[SP-07C](TRAINING.md) blocks transfers involving a contingent with unfinished training. Graduation and disbandment update standing strength and revision. Restoration uses the roster at training activation to verify older assignments and replays later changes in event order.

A commitment or allied entry into an active mobilization locks that army through the engagement. Stand-down, release or the end of combat frees the roster. These are internal command assignments. They do not move an army or change a route, and a march alone does not bar reassignment.

A successful coup changes the executive who can give orders. Defection changes the current flag and access, preserving the original owners. If the commander dies or is taken captive, the army retains all its units, loses readiness and cannot reorganize. Losing another general affects that contingent and any orders involving it. Command succession and divisions of loyalty remain future work.

## Private readiness report

[ArmyOrganizationQuery](../src/Game.Application/ArmyOrganizationQuery.cs) resolves the controlled character and checks inspection authority on every read. Only the available current executive or commander can open the report. The executive can inspect a vacant command. The report includes contingent strength, capacity, equipment, unavailable generals, current supplies and per-unit readiness. Cached results keep their original values when the army changes.

The [readiness calculation](../src/Simulation.Core/ArmyReadiness.cs) reports a provisional measure of preparedness. It has no effect on the existing political battle calculation.

1. Equipment coverage is the number equipped times 1,000 divided by authorized strength, rounded down. The count equipped cannot exceed the number of people present.
2. Use the lowest of equipment coverage, equipment condition, training, morale baseline, cohesion and 1,000 minus fatigue.
3. Report zero when the army is marching, lacks a commander, has no provisions or lacks three days of current demand. A missing general or empty primary ammunition load also gives the affected units zero.
4. Weight unit values by actual manpower for each contingent and the whole army. Round only the final quotient.

For example, a unit with an authorized strength of 400 and 101 sets issued can reach at most 252 per thousand. Restoring supplies or releasing a commander updates the report without requiring an organization order.

## Persistence

[Schema 44](SIMULATION.md#save-behavior) records current rosters, successful orders and availability transitions. The [history validator](../src/Simulation.Core/ArmyHistory.cs) reverses each assignment to recover the revision-zero organization and then replays the order sequence. It checks ownership, authority, campaign commitments and the resulting roster checksum at each revision. The war journal independently records captures and releases even after recent diagnostics expire. An army’s current flag cannot retroactively authorize another faction’s earlier command.

The register grows with the roster, orders and changes of availability. It records no daily copies of unchanged armies. The cache and derived commitment index are reconstructed in memory.

## Verification

[SP-07A verification](evidence/SP-07A-EXACT-SHA-eaa51f7.md) passed at `eaa51f7` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report includes capacity, replay and performance results and both downloaded development packages.

After locked restore, run the [decision](../tests/Simulation.Core.Tests/ArmyOrganizationDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/ArmyOrganizationIntegrationTests.cs), [save](../tests/Simulation.Core.Tests/ArmyOrganizationSaveTests.cs), [private report](../tests/Game.Application.Tests/ArmyOrganizationQueryTests.cs) and [performance](../tests/Game.Application.Tests/ArmyOrganizationPerformanceTests.cs) cases.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~ArmyOrganization
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~ArmyOrganizationPerformanceTests --logger 'console;verbosity=detailed'
```

The benchmark opens 20 full armies with 60 generals and 360 units in a world of 1,160 economic localities, 1,000 characters and 20 factions. It checks both input orders, 120 exchanges, 120 competing orders, fresh and cached reports, compressed saves and another exchange per army after load. All assignments and quantities are fictional. This package supplies the private application query. Dedicated player controls, historical assignments and the tactical battle handoff remain future work.
