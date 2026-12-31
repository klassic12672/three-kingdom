# Locality economy

[SP-06B](plans/SP-06-population-economy-administration-technology.md#sp-06b-local-economy) connects the [household register](POPULATION.md) to crops, workshops, markets, tax receipts, hunger and relief. The rules and all worked examples are provisional game mechanics with fictional data. The 191 bookmark has no new economic estimates or controls.

## Activating a locality

A scenario opens an [EconomyWorldSnapshot](../src/Simulation.Core/EconomyContracts.cs) at a campaign turn boundary. Each site names one registered locality and gives its farm plots, workshops and market stalls. Each capacity ranges from zero through one million. A participating market names one direct foot route. Its other endpoint must be another participating census seat that names the same route. A locality without a market road can still grow food and produce crafts.

At activation, the seat retains its actual provisions and stops receiving SP-03 fixed daily production. The map reports zero fixed daily production there when that field is visible. Other depots retain the previous rule. The register's designated seat is the only store for the locality's food. Shipments, population settlement costs, crops, civilian demand and relief all change this store. Earlier saves receive an empty economy, preserving their original production and pending orders.

## Institutional sites

[SP-06D construction](CONSTRUCTION.md) uses this same local inventory. At participating sites the close reserves civilian food cover first. It then pays upkeep and charges actual worker-days against remaining provisions. The [construction statement](CONSTRUCTION.md#a-turn-at-the-works) provides the upkeep and material costs needed to reconcile the economic statement. Active irrigation opens the full field capacity. Formal traffic requires an operating market at each participating endpoint. A market outage alone does not prevent emergency relief.

## Fiscal policy

[SP-06C civil administration](ADMINISTRATION.md) extends the rules below at configured localities. A delegated officer can set a bounded rate, but cannot change the faction's relief authorization. The civil factor modifies harvest efficiency. The fiscal treasury receives the net tax after leakage and any grant share. Localities without a civil register keep the original rules.

An available acting executive can set the cash tax between 0 and 500 per thousand and enable or disable purchases for relief. Both settings start at zero or off. The command requires the current policy revision and control of an unoccupied seat. It must change a setting. Decisions execute in campaign order and recheck authority. A stale decision cancels without spending funds.

The fiscal treasury belongs to the faction. It receives taxes on realized sales and pays for incoming relief. The closed SP-05B allocation budget, treaty funds and personal balances keep their own accounting. Tax policy survives a change of executive within the same controlling faction. A change of controller or occupation status clears the rate, relief authorization, fractional tax, and access to the former statement. It advances the policy revision. Unspent receipts remain with the former faction. Grain, fractional harvest, outstanding food demand, hunger and residents remain in the locality.

## Turn close

The [economic calculation](../src/Simulation.Core/EconomyClose.cs) runs once after war review on the final day of every enabled three- or four-day turn. It uses the closing census and seat conditions for the whole period. A household present at the receiving seat contributes demand there once for that period. There is no proration for a move or a change of controller within the turn.

### Output and demand

All divisions below use integer arithmetic. Keep the remainder of each harvest, demand and tax division for the next turn at the same locality.

| Item | Calculation |
|---|---|
| Farm labor | The smaller of registered households and farm plots. Refugees do not farm until registered. |
| Efficiency | The smaller of baseline health and local acceptance, less 250 under occupation, with a floor of zero. |
| Harvest | Divide farm labor × days × efficiency × (2,000 − tax rate) plus carry by 2,000,000. Credit only grain that fits in the store. |
| Crafts | The smaller of workshops and registered skilled workers, multiplied by days. This is the period's saleable output. |
| Food | Divide all resident person-days, including those of refugees, plus carry by ten. Consume up to the available provisions. |
| Tax | Divide realized sales × tax rate plus carry by 1,000. The remainder of gross sales stays outside the public accounts. |

### Commercial access and relief

Both market seats need the same controller, no occupation and an open permitted route. The [route rules](CAMPAIGN_GEOGRAPHY.md#route-graph-and-movement) include disruption, season and weather. For each day, a market can offer up to its stall count from registered households plus workshop output. Sales at either end cannot exceed half the daily foot capacity rounded down times days. Household movements in both directions use the civilian capacity first. Each market is also limited to half of the remaining turn capacity. The military supply channel retains its own throughput.

The faction can use opening cash to purchase surplus grain from the linked seat at one unit of cash per unit of provisions. Current receipts become spendable next turn. Both ends first reserve their own demand, including one unit to cover a fractional requirement when people remain. Unused civilian capacity, the supplier's surplus, the buyer's shortfall and the treasury all bound delivery. Greater uncovered need has priority, with locality ID breaking ties. Each unit delivered leaves the source store. A successful supply disruption blocks outgoing relief at that target faction's depot on the closing date. It does not prevent incoming relief. A new controller does not inherit the old controller's interruption.

### Shortages

A locality with uncovered demand adds the turn's actual days to its shortage counter. Any positive uncovered fraction counts, including in a one-person locality. A fully covered period clears the counter. At seven days, one registered household from the largest registered group becomes a local refugee household, with group ID breaking ties. Subtract seven days and preserve the excess. Reclassification changes the household revision, labor and order. It preserves people, culture, skills and elite counts. Recovery requires adequate food and an explicit [settlement decision](POPULATION.md#movement-and-settlement) to return refugee households to the register.

## Worked outcomes

These [integration cases](../tests/Simulation.Core.Tests/EconomyIntegrationTests.cs) compare otherwise identical branches and restore the resulting state.

| Case | First period | After seven days |
|---|---|---|
| 100 residents, 20 farm plots, 500 efficiency, no opening grain, no tax | Harvest and consumption are both 30. | All 20 households stay registered. |
| Same valley with a 500 per thousand rate and no relief | Harvest is 22 and demand is 30. | A second shortage of ten displaces one five-person household. |
| Port with 40 residents and three provisions, attacker withdraws | The defender retains control. | Ten provisions remain and no residents are displaced. |
| Same port under military occupation | Occupation reduces farm efficiency. | Stores reach zero and one four-person household is displaced. |

In a separate relief test a valley without farms or opening grain collects 60 coins over the first three days. It cannot spend them at that close. Over the next four days the linked port supplies 40 grain after covering its own demand. The faction earns 80 more coins and ends with 100. The valley's shortage counter clears. The port ends with 967 provisions.

## Reports and saves

[LocalityEconomyQuery](../src/Game.Application/LocalityEconomyQuery.cs) checks the current controlled character and the seat mandate on each read. Only the available acting executive can open the private report for an unoccupied locality. Changes in another locality can change the shared treasury and invalidate a cached report. A saved statement shows the rate used at its close, alongside the current policy.

[Schema 39](SIMULATION.md#save-behavior) stores sorted capacities, the opening calendar, policy decisions and one receipt per turn. The receipt records totals and a digest of the ordered locality accounts and faction balances. Restore merges economic history with migration, controller changes and shipments, recomputes each close and checks final stocks and the last event. Costs and receipts are never applied a second time to the saved stores. Storage grows with decisions and periods. Rebuilding the accounts takes work proportional to the sites processed over the recorded turns.

## Verification

[SP-06B verification](evidence/SP-06B-EXACT-SHA-0485e2a.md) passed at `0485e2a` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report covers occupation and tax outcomes, both combined workloads and both downloaded development packages.

Run after locked restore.

```bash
dotnet test tests/Simulation.Core.Tests -c Release --no-restore --filter FullyQualifiedName~Economy
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~Economy --logger 'console;verbosity=detailed'
```

The [combined benchmark](../tests/Game.Application.Tests/EconomyPerformanceTests.cs) covers 1,160 synthetic localities, 116,000 residents, 1,000 characters and 20 factions. It reverses 2,320 player orders over three turns. A separate 52-week test saves and restores 104 closes and compares the following turn. The [save tests](../tests/Simulation.Core.Tests/EconomySaveTests.cs) include an exact SP-06A input, pending work, diagnostic eviction and backup recovery.

The original SP-06B workload remains a regression case. [SP-06E](PROGRESSION.md) adds study evidence to the close for participating periods. [SP-06F](LEVIES.md) draws recruits and provisions from participating localities. [SP-07C](TRAINING.md) debits the faction treasury and local grain at enrollment. Participating periods include training and integration in the closing receipt. Order debits precede the economic statement’s opening stock. A raid then draws from that opening stock before labor, production and consumption. The levy statement reports the raid and field allocation. Households missing their field worker cannot farm or staff construction crews. Unit-level logistics, longer trade networks, historical assignments and a dedicated economy screen remain open.
