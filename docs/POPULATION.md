# Locality population

[SP-06A](plans/SP-06-population-economy-administration-technology.md#sp-06a-locality-population) covers the opening census, household movements and local conditions in M2. All example counts are fictional. The 191 map retains its existing source data. Its 1,160 locality population fields contain zero and supply no historical household estimates.

## One register per locality

A scenario can pass a [PopulationWorldSnapshot](../src/Simulation.Core/PopulationContracts.cs) to the simulation. `Open` takes a date and a set of registers. Each register binds one locality to one existing route stop inside it. That stop is the census seat. A locality with multiple stops has one population and one designated source of administrative control, local acceptance and stores. Other stops still have their own military control and supplies. An empty registered locality can receive migrants. A locality without a register has no simulated households.

A group ID in the `population:` namespace identifies a single opening lineage. Each group records its culture, registered households, refugee households and the number of members, military-age people, skilled workers and local elites per household. The last three counts can overlap. Each is bounded by the household size, from one to 100 members. A move takes whole households and preserves their profile. Reuniting a group adds to the existing holding at its destination. When the last household departs, the opening record keeps the lineage identity.

Total people are the sum of household size times the sum of registered and refugee households in each group. The simulation bounds the combined opening population by the range of a signed 64-bit integer using wider intermediates. Transfers preserve all five counts of households, people, military-age residents, skilled workers and elites across localities. No fractional person is generated or discarded. The SP-01 synthetic tier ledger remains independent.

## Movement and settlement

A living, free, capable acting executive issues a `population_movement.v1` order. The simulation checks the acting mandate, control, current register revisions and household availability on submission and again at execution. A coup, a defeat or a competing order can invalidate a decision. Invalidated orders cancel without partial costs. Settlement and movement costs come from the simulation. The caller supplies no resulting population or store balance.

| Action | Eligibility | Effect |
|---|---|---|
| Migrate | Both designated seats under the same executive's faction and unoccupied | Move registered households to the other register. |
| Evacuate | Same control requirement. The origin may be occupied. The destination must be unoccupied. | Move registered households into the destination's refugee count. |
| Settle | Local refugees at a controlled, unoccupied seat with at least 400 of 1,000 acceptance and sufficient stores | Pay one unit of SP-03 stores per person and register the households in place. |

Each move between localities names one direct foot route between census seats. The route must permit transit under SP-03 control, weather and seasonal rules. The number of people travelling in both directions shares a daily civilian limit equal to the effective route capacity after modifiers and disruption. Military supply throughput remains separate. Same-locality transfers, multi-hop travel in one order and provisional settlements at another seat are unavailable. A stock shipment cannot have the same source and destination.

A decision increments the revision of each touched register once. The resulting `population_moved.v1` event identifies the executive, order, people moved, cost and both final totals. For a local settlement both totals refer to the same locality. An occupation changes authority and public order immediately. It preserves the register, cultures, elite counts, appointee, stocks and local acceptance. Securing an occupied stop alone cannot settle its refugees.

### Worked example

In the [two-county fixture](../tests/Simulation.Core.Tests/PopulationDecisionTests.cs) the valley has 20 registered households of five. The port has ten registered households of four, 1,000 stores and 500 local acceptance. Both have a baseline order and health of 800.

| Decision | Valley residents | Port residents | Port registered households | Port refugee households | Port stores |
|---|---:|---:|---:|---:|---:|
| Opening | 100 | 40 | 10 | 0 | 1,000 |
| Evacuate six valley households | 70 | 70 | 10 | 6 | 1,000 |
| Settle four households | 70 | 70 | 14 | 2 | 980 |
| Settle the remaining two | 70 | 70 | 16 | 0 | 970 |

All 140 people remain accounted for. If another shipment spends the necessary provisions first, settlement cancels and the displaced households remain refugees.

## Indicators and information

[LocalityPopulation](../src/Simulation.Core/PopulationWorldState.cs) provides an immutable summary. The following provisional gameplay rules use integer division rounded down. Ratios only affect readings. Costs and population transfers use exact whole numbers.

- Food security is the smaller of 1,000 and 1,000 times current seat stores divided by people. An empty locality has no uncovered demand and reads 1,000.
- Refugee pressure is 1,000 times displaced people divided by people. An empty locality has zero pressure.
- Public order starts at the lower of baseline order and local acceptance. Subtract one quarter of pressure and an additional 250 during occupation. Clamp at zero.
- Health starts at baseline health. Subtract half the food-security shortfall from 1,000 and one eighth of pressure. Clamp at zero.

The [private view](../src/Game.Application/PopulationQuery.cs) checks the current controlled character on every read, including succession and an ended campaign. Only the available acting executive at the designated seat can read that register. The cached view expires when the seat, register or reader changes. Rejected movement submissions use the same diagnostic for unknown and unauthorized household groups.

The existing map's stop read model reveals live total population from Observed intelligence onward. Other observers receive a hidden value. The non-null geography context falls back to the static geographic figure below that threshold. The geographic graph and culture overlay retain their authored values. This package adds no dedicated census interface.

## Persistence and scope

Schema 38 introduced the register. The population snapshot stores the frozen opening census and chronological movement and external seat records. Restoration replays decisions against historical executives, verifies revisions and paired shipments, and reconciles seat control, acceptance, occupation and stocks against SP-03. It accounts for daily production on the actual elapsed days, including the order of same-day events. It never pays settlement costs twice. The journal grows with decisions and external seat changes. Unchanged days require no extra entries. See [save compatibility](SIMULATION.md#save-behavior).

The food indicator measures current cover. [SP-06B](ECONOMY.md) adds harvests, consumption, tax policy, relief and shortage-driven displacement for participating localities. A shortage can change a register revision and invalidate a queued household order. Initial registers, chronological movements and the economic receipts reconstruct this change together. [Local levies](LEVIES.md) can remove one worker per eligible registered household. The remaining family profile stays in the census and can move independently. [Training](TRAINING.md) draws from the same eligible households. Conservation across a campaign includes enrolled recruits, serving soldiers, prisoners and deaths alongside civilian residents. A playable historical census remains open.

## Verification

[SP-06A verification](evidence/SP-06A-EXACT-SHA-e7f64de.md) passed at `e7f64de` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report includes both downloaded packages and the measured synthetic workload.

Run the dedicated [decisions](../tests/Simulation.Core.Tests/PopulationDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/PopulationIntegrationTests.cs), [persistence](../tests/Simulation.Core.Tests/PopulationSaveTests.cs), [permissions](../tests/Game.Application.Tests/PopulationQueryTests.cs) and [performance](../tests/Game.Application.Tests/PopulationPerformanceTests.cs) tests after locked restore.

```bash
dotnet test tests/Simulation.Core.Tests -c Release --no-restore --filter FullyQualifiedName~Population
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~Population --logger 'console;verbosity=detailed'
```
