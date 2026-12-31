# Construction and local institutions

[SP-06D](plans/SP-06-population-economy-administration-technology.md#sp-06d-construction-and-institutions) adds public works to the [civil register](ADMINISTRATION.md). The rules and costs below are provisional game mechanics. The 191 bookmark receives no new historical buildings, population estimates or assignments.

## Sites and orders

A scenario opens a [ConstructionWorldSnapshot](../src/Simulation.Core/ConstructionContracts.cs) on a campaign turn boundary at selected civil localities. Each locality uses its existing census seat, workers, economic capacities and physical stock. A site may start with completed facilities and an explicit authorization. An occupied or uncontrolled seat cannot start authorized.

Only a free, capable current executive of the controlling faction may change the policy or queue at an unoccupied seat. A tax delegate has no independent spending authority over these works. Each decision names the locality and expected construction revision. An order that loses its mandate cancels without a material charge.

| Decision | Result |
|---|---|
| Authorize | Permit operation, maintenance and work under the current controller. |
| Suspend | Stop operations, upkeep and building work. Preserve facilities, damage and progress. |
| Build | Schedule an absent facility at a suitable authorized site. |
| Repair | Schedule a damaged facility at an authorized site. Its stable building ID survives. |
| Cancel | Remove the named project, including during suspension. Previously used materials stay spent. |

[SP-06E research](PROGRESSION.md#capabilities-and-institutions) can require a faction to learn an irrigation or market building permit. This applies only when that permit appears in the faction’s selected branch. Queue admission checks active knowledge, including on replay. Previously admitted work and repairs retain the rules below.

A facility has one building ID per locality and kind. Every new attempt gets a distinct project ID derived from the order. The queue can contain at most one job for each kind. A county office can be scheduled before its dependents. Removing it from the queue leaves waiting projects in place. County office construction or repair has first priority. Other repairs precede ordinary building work. Submission order after deterministic campaign resolution breaks ties inside each class.

## Facilities

| Facility | Site requirement | Build costs in worker-days | Operational effect |
|---|---|---:|---|
| County office | A civil seat | 14 | Coordinates the other institutions. Its absence or failure suspends their operation and progress. |
| Irrigation | Farm plots and a county office | 21 | Opens the full field capacity. Without working irrigation, half the plots rounded up can be worked. |
| Market hall | Market stalls, a paired foot route and a county office | 14 | Allows formal sales when the other endpoint can trade. A closed market stops both endpoints' sales and associated tax receipts. |

A repair takes seven worker-days. Ordinary crop, craft, commercial and relief limits continue to use the [economic rules](ECONOMY.md). A participating locality without an operating hall cannot trade even if its partner is outside the construction register. An unconfigured partner retains its existing market access. A closed market does not itself prevent an emergency shipment on an open road.

## A turn at the works

At the final economic close of each three- or four-day turn, the simulation uses the closing census, stock, control, local cooperation and connection. It calculates all sites before applying any effects.

1. **Check authority.** The seat needs permission, a serving administrator, no occupation and effective acceptance of at least 300 per thousand. A vacancy preserves the queue. Low acceptance, lack of staff and suspension each have a distinct reason.
2. **Reserve provisions.** Reserve enough opening stock to cover all residents' current food demand, including the outstanding fraction rounded up. Work cannot consume this reserve, an expected harvest or a relief delivery that has yet to arrive.
3. **Pay upkeep.** Each otherwise operational facility consumes one provision per day. Pay for the full turn or leave it idle. The county office has priority, then irrigation, then the market. Two unpaid eligible closes without a successful payment damage the facility. A successful payment clears the missed count. Suspension, occupation, a missing prerequisite, lack of authority or a disconnected market pause the count.
4. **Assign labor.** Up to two registered households with skilled workers can supply one crew each. Each worker-day occupies one household and one skilled worker for that day and costs one provision. Only the front project progresses. Work starts no earlier than the current project's arrival at the front, resumption of authorization and the administrator's acceptance. A day-three order cannot draw labor from the prior two days.
5. **Settle production.** Remaining household-days can farm. Remaining skilled worker-days can produce crafts. The market draws offers from remaining household-days and actual craft output. A new or repaired facility enters commissioning at this close and can first operate at the next close.

For a participating locality, closing stores equal opening stores plus harvest and incoming relief, less outgoing relief, food consumed, upkeep and construction materials. The [construction statement](../src/Simulation.Core/ConstructionClose.cs) records both debits separately. Receipts include the queue, progress, completion, facility status, authorization and authority history. A changed controller, accepted decision, completion or new maintenance damage advances the construction revision. Ordinary progress alone keeps the revision.

## Occupation and recovery

Entering military occupation damages a completed county office. Subsequent occupied turns do not repeat the damage. A peaceful handover preserves building condition. Both a new controller and a change of occupation status revoke the previous authorization. The buildings, remaining queue, invested labor and local stores stay at the seat. Control changes preserve private estate ownership. No construction debt or prepaid labor moves between treasuries.

After peace the current holder must authorize the site again and provide an accepted administrator. The executive can prioritize a repair of the same office. The earlier dependent project keeps its ID and work count through capture, restoration of title or ratification of the new holder, repair and reopening. [Integration tests](../tests/Simulation.Core.Tests/ConstructionIntegrationTests.cs) cover both settlements from a real SP-05H battle.

## Worked examples

In the three-day valley fixture, 20 registered households provide 40 skilled workers. Building a market alongside an operating office and irrigation consumes six worker-days and six provisions for work plus six for upkeep. With the same fields, workshops and administration, harvest falls from 30 to 27 and craft output from 120 to 114. The second turn finishes the market. The third can earn revenue.

A separate example with 20 workshops and 50 stalls compares three otherwise identical localities at a 250 per thousand tax rate.

| Local facilities and access | Three-day sales | Tax remitted |
|---|---:|---:|
| Operating office, irrigation and market, open road | 120 | 30 |
| Same facilities, blockaded road | 0 | 0 |
| Office only, open road | 0 | 0 |

The blockade leaves the irrigation benefit intact. A different test reduces local acceptance to 250 and closes the institutions. A grant holder invests ten retained coins, raising effective acceptance to 300. The office, irrigation and market resume while base acceptance remains 250.

## Information and persistence

The [construction query](../src/Game.Application/ConstructionQuery.cs) rechecks current player control, executive or administrative authority and occupation on each read. It exposes geographic name and label keys, facilities, work, status reasons and permissions. An appointment permits inspection. Nomination and estate income alone do not. A functioning hall can report a missing trading partner without showing the other locality's private records. Dedicated player controls and new historical placements are outside this package.

[Schema 41](SIMULATION.md#save-behavior) adds the opening sites, ordered decisions and availability transitions for historical authority. Restoration interleaves work orders with population, administration, control and economic events. Earlier fiscal and civil receipts keep their previous representation. The register is empty on migration. The cost of replay grows with the number of participating sites and recorded periods.

## Verification

[SP-06D verification](evidence/SP-06D-EXACT-SHA-441de53.md) passed at `441de53` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report includes the nine-turn workload, separate local 52-week comparisons and both downloaded packages.

After locked restore, run the [decision](../tests/Simulation.Core.Tests/ConstructionDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/ConstructionIntegrationTests.cs), [save](../tests/Simulation.Core.Tests/ConstructionSaveTests.cs), [query](../tests/Game.Application.Tests/ConstructionQueryTests.cs) and [performance](../tests/Game.Application.Tests/ConstructionPerformanceTests.cs) tests.

```bash
dotnet test tests/Simulation.Core.Tests -c Release --no-restore --filter FullyQualifiedName~Simulation.Core.Tests.Construction
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~Game.Application.Tests.Construction --logger 'console;verbosity=detailed'
```

The nine-turn workload covers 1,160 localities, 116,000 residents, 1,000 characters, 20 factions, 200 serving administrators and 600 projects. It compares both orderings, reconciles provisions and verifies the next close after restore. The separate 52-week integration test holds staffing, land, stocks and orders constant while changing local acceptance.
