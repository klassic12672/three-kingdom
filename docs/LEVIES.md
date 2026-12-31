# Local levies and field provisions

[SP-06F](plans/SP-06-population-economy-administration-technology.md#sp-06f-local-levies-and-field-provisions) connects the household register, real grain stores and the existing campaign engagement. The rates and cases below are provisional game rules with fictional populations. They do not estimate historical troop numbers.

## Mandate and decisions

A [v1 levy site](../src/Simulation.Core/LevyContracts.cs) pairs one economic locality and one original census group with its existing home garrison. Each site has an explicit limit of 1 to 1,000,000 people. It can maintain one cohort. Scenarios choose these sites at a turn boundary. Earlier saves and the existing 191 map start with none.

The current executive can issue orders when the faction controls the unoccupied seat and the garrison serves that faction. The appointed administrator can also act when they hold an active tributary grant for their bloc. A private estate, personal grant or tax delegation alone gives no such authority. The issuer must be alive, free and capable.

The site accepts one successful `levy.v1` order on the first day of a turn. Each order requires the current levy and census revisions. It is checked at submission and again in campaign order. A coup, capture, migration, competing allocation, earlier supply shipment or sabotage can invalidate it. A cancellation spends nothing. An accepted `levy_decided.v1` identifies the source group, issuer, garrison, any sponsoring bloc and the stores charged.

| Order | Requirements | Effect |
|---|---|---|
| Raise | An empty post with no outstanding captives, eligible households and provisions | Call up one military-age worker per selected household. Charge seven soldier-days per recruit, rounding the total up to whole stores. |
| Resupply | Active troops and room in the field store | Debit an exact number of whole stores. The resulting balance can cover up to 28 days at the current strength. |
| Disband | Active troops and an amount of zero | Recall survivors at the close after settling any battle fought that turn. |

Raising and resupply require effective acceptance of at least 400 per thousand, a serving officer if the site uses civil administration and an operating county office if it uses public works. An interrupted depot cannot dispatch supplies. Disbandment remains possible during suspension or low acceptance. [Regional shipments](CAMPAIGN_GEOGRAPHY.md#route-graph-and-movement) can replenish the source under existing transport rules. Each dispatch consumes stock where it starts.

## Households and provisions

Reserve current civilian demand before military spending. For residents present when the command runs, round the sum of their person-days and existing tenths of outstanding demand up to the next whole provision. Ignore expected harvest and relief. A draft uses the civilian count before departure for this check. Ordinary turn consumption still uses the closing civilian count.

A registered household with at least one military-age person can provide one recruit. The same household cannot also provide a worker for [standing army training](TRAINING.md). Refugees cannot enlist. Remaining family members keep their culture and a distinct [household profile](../src/Simulation.Core/LevyPopulation.cs) with one fewer member and military-age resident. A recruit takes one skill if available and counts as an elite only if every member did. These categories can overlap. A one-person household leaves in full.

A family missing its field worker contributes no farm labor or construction crew and cannot supply a second recruit. Its remaining skilled members can work in workshops. Dependants can migrate, evacuate and settle. A returning recruit rejoins a matching home household if possible. Already displaced families remain displaced. A recruit whose family has moved away returns as a single refugee. No household is pulled back from another locality. A missing worker who died remains absent.

One provision feeds ten soldier-days. Each [economic close](ECONOMY.md#turn-close) allocates food for the next turn of three or four days. A fully provisioned cohort can support the next turn’s engagement. An incomplete issue consumes the remaining tenths and counts only days that lacked full cover. Seven accumulated uncovered days release the survivors as refugees. Full cover clears the shortage. Excess rations after losses and the unused balance on release leave the field stock without a refund.

The local balance after orders equals opening stock less any raid, upkeep and construction materials, plus harvest and incoming relief, less consumption and outgoing relief. The field balance in tenths equals prior balance plus ten times stores issued, less the next period’s allocation and losses.

## Campaign consequences

A paid levy can supplement its own available, stationary garrison at its home stop. The [campaign battle](../src/Simulation.Core/PoliticalBattle.cs) adds that contribution to the standing force at muster and when computing actual fighting strength. The standing army retains its own strength, supplies and readiness checks. A force that changes allegiance cannot bring its former sponsor’s levy. A new draft cannot join a battle resolving on the day of recruitment.

Only fighters take losses. The [settlement](../src/Simulation.Core/LevyClose.cs) uses the actual fighting side and processes the original resolution once. The winner loses one tenth of its participating levy rounded down. The losing side loses one quarter rounded up. If the commander is captured, one quarter of the surviving levy rounded up becomes captive. Survivors still at home require provisions and guard the post until their cohort’s captives return. Freeing the officer alone cannot free the soldiers. Settlement or lapse of that war returns them as refugees.

A successful hostile transfer at a participating objective raids up to ten remaining stores and displaces one registered household when available. A simultaneous shortage cannot displace the same household twice. Occupation, loss of the home seat or a garrison changing sides releases remaining soldiers as refugees. The occupier receives no automatic recruits.

### Worked comparison

In the [valley case](../tests/Simulation.Core.Tests/LevyIntegrationTests.cs), raising eight costs six stores. Each side of the comparison begins with 20 registered households and 100 people.

| Three-day result | Without a draft | Eight called up |
|---|---:|---:|
| Civilian residents | 100 | 92 |
| Military-age civilians | 60 | 52 |
| Harvest | 30 | 18 |
| Craft output | 120 | 96 |
| Civilian food consumed | 30 | 27 plus six tenths carried |

The battle cases use 1,495 standing attackers, 1,000 standing defenders and 500 local resistance.

| Decision | Attack | Defense | Winner |
|---|---:|---:|---|
| No further food after the initial issue | 1,495 | 1,500 | Defense |
| Supply both levies, 20 attacking and 10 defending | 1,515 | 1,510 | Attack |
| Same supplies, attacker withdraws | 0 | 1,510 | Defense |

The supplied victory kills two attackers and three defenders. Two defenders are taken prisoner and five return displaced. In a 104-turn comparison, peace restores the port, the two prisoners return, and paid settlement restores its households. Both runs finish with 98 valley residents, 37 port residents and five deaths. The port can supply seven new recruits.

## Access and saves

[LevyQuery](../src/Game.Application/LevyQuery.cs) rechecks player continuity and authority on every read. The private report includes current limits, civilian reserve, disruption, field balance, readiness, the current sponsor’s deaths and the most recent permitted statement. A receiving executive cannot read the previous sponsor’s statement after a defection. The existing war brief continues to show standing strength. An engagement records the combined contribution.

[Schema 43](SIMULATION.md#save-behavior) retains opening posts, orders and availability changes alongside the existing household, war and fiscal histories. Replay checks the standing army, then validates each optional v1 levy contribution against the corresponding paid period. It reconstructs casualties, supplies, displacement, authority and balances from that history. The diagnostic window is bounded. The fiscal and decision journals grow with the campaign.

## Verification

[SP-06F verification](evidence/SP-06F-EXACT-SHA-3480f60.md) passed at `3480f60` on local Apple Silicon and hosted macOS arm64 and Windows x64. The [completion matrix](evidence/SP-06-COMPLETION.md) links evidence for all seven SP-06 criteria.

After locked restore, run the [decision](../tests/Simulation.Core.Tests/LevyDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/LevyIntegrationTests.cs), [save](../tests/Simulation.Core.Tests/LevySaveTests.cs), [private report](../tests/Game.Application.Tests/LevyQueryTests.cs) and [performance](../tests/Game.Application.Tests/LevyPerformanceTests.cs) tests.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Levy
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~LevyPerformanceTests --logger 'console;verbosity=detailed'
```

The benchmark combines 20 garrisons and functioning county offices, 20 factions, 1,000 characters and 116,000 residents across 1,160 localities. It compares both orders for six turns and checks the next disbandment after loading. [SP-07A](ARMIES.md) records the standing units, equipment and ammunition separately from these levies. Training, replacement and detailed army logistics remain later SP-07 work. Dedicated player controls, historical 191 assignments and real-time tactical battles remain future work.
