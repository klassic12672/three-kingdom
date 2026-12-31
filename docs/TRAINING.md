# Recruitment and training

[SP-07C](plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07c-recruitment-and-training) connects [general eligibility](RECRUITMENT.md) to the census, treasury, grain stores and [standing army](ARMIES.md). A forecast costs nothing. A successful enrollment takes people and supplies immediately. Only graduation increases standing strength.

## Opening a site

Call [TrainingWorldSnapshot.Open](../src/Simulation.Core/TrainingContracts.cs) at a turn boundary with a world that already has standing rosters, a recruitment catalog, local population and fiscal accounts. It captures the rosters and current stations. Each site names one census locality, one opening household lineage, a capacity in people and finite stock by unit type. The [fictional catalog](../tests/Game.Content.Tests/Fixtures/Training/catalog.json) is an authoring example. The 191 scenario has no default training sites or invented households.

Each kit equips one person. Its weapon, optional armor, mount and primary ammunition must match the type and the unit receiving it. Cavalry requires mounts. Types requiring ammunition need a positive round count. The source culture must match the type. A kit stays attached to its local stock until enrollment. Replenishment through manufacture or trade remains future work.

## Orders

[TrainingQuery.Read](../src/Game.Application/TrainingQuery.cs) requires current authority over the army and control of an unoccupied seat. A force away from the seat can inspect its own unfinished orders there. The report exposes shared free capacity, local stock, that army’s orders and remaining integration days. It excludes the identities of other armies in the queue. Build a request with the report’s site, army and census revisions. Preview returns a localized reason, underlying permission failures or an exact quote.

The faction executive or army commander issues a first-day `training.v1` order. [Validation](../src/Simulation.Core/TrainingDecisions.cs) runs at submission and again against the state at resolution. A successful `training_decided.v1` event identifies the actor, order, unit and quantities. A stale or invalidated request consumes nothing.

| Action | Target and amount | Effect |
|---|---|---|
| Recruit | No target, zero | Enroll the catalog headcount for one new unit. Reserve its identity, equipment set and applicable load identity. |
| Replace | Existing unit ID, positive number | Fill at most the gap to authorized strength. Match its type, culture, recruitment locality and equipment. Count only the new personnel against the general’s limit. |
| Cancel | Unfinished order ID, zero | Release the full group and return its kits, including while paused. The treasury payment and issued grain remain spent. |
| Disband | Existing unit ID, zero | Remove a compatible unit at its recruiting seat. Keep at least one unit under the general. Return eligible personnel and usable kits. |

New enrollment, replacement and disbandment require the army to be stationary at the seat, free of war commitment and under available command. The current flag must control the seat. Each general can have one unfinished job. Assignments involving that contingent wait until the job ends. New units and replacements must pass the relevant category, capacity, aptitude, institution and research checks. Replacements need no additional unit slot.

## Costs and timing

The following figures are provisional balance rules. Each recruit costs one [treasury](ECONOMY.md) coin and one matching kit. Set aside enough whole provisions for the current turn’s civilian demand before enrollment, including its fractional carry. Charge the ceiling of people × training days divided by ten to the seat’s actual stores. A disrupted depot blocks enrollment. Only one worker per eligible registered household can serve across [local levies](LEVIES.md) and training.

The site counts everyone waiting and training against capacity. At [each fiscal close](../src/Simulation.Core/TrainingClose.cs), evaluate the first job against the closing conditions. Award the lesser of the turn’s three or four days and the remaining training days. No unused days pass to the next job. A departure, mobilization, unavailable commander, disrupted depot or suspended requirement pauses progress. If control is lost, the seat is occupied or the army changes sides, affected recruits become displaced and the local stock recovers their kits. Already graduated units retain their identities.

At graduation the [roster](../src/Simulation.Core/TrainingRoster.cs) and geographic strength change together. A new unit begins with zero experience and fatigue, 700 morale and cohesion, full training and new equipment. Replacement preserves the unit, equipment and ammunition identities. Its experience and cohesion initially include the new personnel at zero. After seven further eligible days under available command, stationary and uncommitted, cohesion returns to the old value and the recruits contribute up to 100 experience each, capped at the veterans’ prior average. Integration follows a transfer. Another replacement for that unit waits until integration ends.

Cancellation and disbandment reunite enrolled personnel with available dependants. A returnee whose household has left becomes a single refugee. Opening veterans enter the census as a distinct group of displaced single people. Disbandment recovers only issued, serviceable sets and requires enough remaining primary rounds for each complete kit. One fresh kit cannot repair a stock of broken weapons.

## Worked example

The [seven-day test](../tests/Simulation.Core.Tests/TrainingDecisionTests.cs) starts with 100 residents, 30 coins from an earlier tax period, 9,996 grain, 40 spear kits, 20 training places and 1,800 standing soldiers. Six recruits need six coins, six kits and five grain for 42 soldier-days.

| Point | Residents | In training | Standing | Treasury | Kits on hand |
|---|---:|---:|---:|---:|---:|
| Preview | 100 | 0 | 1,800 | 30 | 40 |
| First close, three days | 94 | 6 | 1,800 | 24 | 34 |
| Second close, four more days | 94 | 0 | 1,806 | 24 | 34 |
| Disband at home | 100 | 0 | 1,800 | 24 | 40 |

After issuing five grain, the first close starts at 9,991, harvests 21 and consumes 28, leaving 9,984. Cancelling after the first close also restores all six people and kits. In a separate [campaign engagement](../tests/Simulation.Core.Tests/TrainingIntegrationTests.cs), six graduates bring 1,495 attackers to 1,501 against 1,500 defenders. Later disbandment leaves the recorded victory intact. The existing campaign resolver still determines the result. Tactical unit losses, army splits and mergers, operational supply and dedicated recruitment controls remain open.

## Saves and verification

[Schema 46](SIMULATION.md#save-behavior) registers `simulation.training@1`. It stores opening data, successful orders, station changes and dated strength changes. Restoration checks older assignments from the opening roster and replays subsequent transfers and training with census and fiscal history. Period receipts bind the actual costs, stock, queue, graduation and integration. The resulting roster, movement state and strength must agree with the campaign. A pending order is checked again. A backup load preserves both files.

[Save cases](../tests/Simulation.Core.Tests/TrainingSaveTests.cs) cover the last schema-45 transfer, pending cancellation, history after diagnostic eviction and corrupted saves. [Report cases](../tests/Game.Application.Tests/TrainingQueryTests.cs) exercise privacy and control changes. The [performance workload](../tests/Game.Application.Tests/TrainingPerformanceTests.cs) runs 20 armies across 1,160 localities, saves mid-training and compares reversed inputs.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Training
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~TrainingPerformanceTests --logger 'console;verbosity=detailed'
```

[SP-07C verification](evidence/SP-07C-EXACT-SHA-3381db1.md) passed at `3381db1` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report includes the training costs, replay results, timings and both inspected packages.
