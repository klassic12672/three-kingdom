# SP-05 completion — political authority and campaign war

**All seven [SP-05 acceptance criteria](../plans/SP-05-factions-court-emperor-diplomacy-espionage.md#acceptance-criteria) are met.** [SP-05H](SP-05H-EXACT-SHA-51c5a52.md) closes the final criterion at `51c5a522ea9666bd576770e918b9d4dd68791730`. M2 remains active. The [SP-06 plan](../plans/SP-06-population-economy-administration-technology.md) now has all its dependencies.

## Acceptance

| Criterion | Observable result | Implementation evidence |
|---|---|---|
| 1. Personal ties and faction service | A retinue leader can serve another faction without moving their private followers, personal assets or territorial allegiance. | [SP-05A · 3ad52ca](SP-05A-EXACT-SHA-3ad52ca.md) |
| 2. Internal factions | A steward independently accepts office and decides whether to endorse aid. Recognition changes spending discretion over a finite treasury. | [SP-05B · e4a6243](SP-05B-EXACT-SHA-e4a6243.md) |
| 3. Courts | Independent officeholders, review, appeal and executive decisions determine whether a reserve binds subsequent grants. | [SP-05C · af18ea0](SP-05C-EXACT-SHA-af18ea0.md) |
| 4. Imperial grants | Witness, delivery and compliance can establish a territorial claim while a rival keeps control. | [SP-05D · 7a18194](SP-05D-EXACT-SHA-7a18194.md) |
| 5. Treaties and coalitions | Signatories negotiate terms, pay contributions, answer defaults, leave coalitions, pass obligations to successors and vote on peace. | [SP-05E · b0454f9](SP-05E-EXACT-SHA-b0454f9.md) |
| 6. Character intelligence | Agents can make mistakes or send deliberate falsehoods. An insider can interrupt supply and a patrol can expose the operation. | [SP-05F · 26c581e](SP-05F-EXACT-SHA-26c581e.md) |
| 7. Political conflict and war | A coup changes authorization. A prepared garrison defection changes the force balance during an engagement. Participation, withdrawal, custody, occupation and signatures affect the campaign. | [SP-05G · 34dd12b](SP-05G-EXACT-SHA-34dd12b.md) and [SP-05H · 51c5a52](SP-05H-EXACT-SHA-51c5a52.md) |

## Verification

Each report identifies its own implementation, native Mac and Windows checks and downloaded packages. The seven earlier implementations are ancestors of SP-05H. The final implementation passed 1,870 Release tests on local Apple Silicon and on each hosted platform. The tests include the historical save chain through schema 37. Earlier reports describe the status and performance observed at their respective revisions.

The [field tests](../../tests/Simulation.Core.Tests/WarConsequenceTests.cs), [integration tests](../../tests/Simulation.Core.Tests/WarIntegrationTests.cs), [save tests](../../tests/Simulation.Core.Tests/WarSaveTests.cs) and [observer tests](../../tests/Game.Application.Tests/WarQueryTests.cs) exercise the political boundary in both directions. The [workload](../../tests/Game.Application.Tests/WarPerformanceTests.cs) verifies the same final checksum after reversing simultaneous inputs. See the [exact implementation report](SP-05H-EXACT-SHA-51c5a52.md) for measurements and limitations.

## Remaining boundaries

- The [political rules](../POLITICS.md#sp-05h-campaign-wars) describe a single-objective campaign engagement with explicit command decisions. SP-07 owns persistent unit contributions and casualties. SP-08 owns real-time tactics and final tactical results.
- The political fixtures use fictional participants. A complete playable 191 campaign, scenario assignments and dedicated player interfaces remain future work.
- The overall five-second save target needs continued monitoring under load. A passing workload does not guarantee every campaign size or background load.
- SP-06 is ready. SP-07 and SP-08 remain blocked. Physical Windows playtesting and release certification retain their [separate gates](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
