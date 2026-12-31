# SP-06 completion — people, government, production and research

**All seven [SP-06 acceptance criteria](../plans/SP-06-population-economy-administration-technology.md#acceptance-criteria) are met for the bounded M2 simulation.** [SP-06F](SP-06F-EXACT-SHA-3480f60.md) closes criterion 2 at `3480f60cc9833e6e3d072f9f3f475781d10dea19`. M2 remains active.

## Acceptance

| Criterion | Observable result | Evidence |
|---|---|---|
| 1. Local population and stores | Migration moves whole households. Taxes and wartime occupation can reduce usable stocks and force people into displacement. | [SP-06A · e7f64de](SP-06A-EXACT-SHA-e7f64de.md), [SP-06B · 0485e2a](SP-06B-EXACT-SHA-0485e2a.md) |
| 2. Recruitment and supply | Recruits leave the census. Field rations draw from stocks after civilian cover. Supplies, combat, captivity, occupation and settlement affect war outcomes and later recruiting capacity. | [SP-06F · 3480f60](SP-06F-EXACT-SHA-3480f60.md) |
| 3. Usable territorial value | A vacancy, poor acceptance, damaged office, absent irrigation or blocked market changes production, construction and taxes. | [SP-06C · d9404ec](SP-06C-EXACT-SHA-d9404ec.md), [SP-06D · 441de53](SP-06D-EXACT-SHA-441de53.md) |
| 4. Land grants | Officers and blocs can invest retained tax. Revocation costs cooperation. Estate inheritance requires a separate grant decision. An appointed tributary holder can direct the local levy. | [SP-06C · d9404ec](SP-06C-EXACT-SHA-d9404ec.md), [SP-06F · 3480f60](SP-06F-EXACT-SHA-3480f60.md) |
| 5. Separate research ownership | Families, factions and blocs have independent editable graphs and progress. Death, allegiance and breakaway government can change authority without duplicating knowledge. | [SP-06E · 0deb2c1](SP-06E-EXACT-SHA-0deb2c1.md) |
| 6. Typed capabilities | Ten kinds of grant and graph prerequisites support branching choices. Irrigation and market permits affect new construction. A lost institution suspends use and preserves study. | [SP-06E · 0deb2c1](SP-06E-EXACT-SHA-0deb2c1.md) |
| 7. Population and economic performance | Combined workloads exercise 1,160 localities, cached queries, save/load, reversed input and a 52-week replay. A separate occupied port comparison accounts for 140 people through 104 turns. | [SP-06B · 0485e2a](SP-06B-EXACT-SHA-0485e2a.md), [SP-06D · 441de53](SP-06D-EXACT-SHA-441de53.md), [SP-06F · 3480f60](SP-06F-EXACT-SHA-3480f60.md) |

## Reports and verification

The seventh workstream includes controlled-character reads for [population](../../src/Game.Application/PopulationQuery.cs), [local economy](../../src/Game.Application/LocalityEconomyQuery.cs), [administration](../../src/Game.Application/AdministrationQuery.cs), [construction](../../src/Game.Application/ConstructionQuery.cs), [progression](../../src/Game.Application/ProgressionQuery.cs) and [levies](../../src/Game.Application/LevyQuery.cs). The queries return private, current information and preserve earlier immutable reports. Dedicated player interfaces and historical 191 assignments remain future work.

Each implementation report identifies the tested revision, commands, local Apple Silicon results and downloaded hosted Mac and Windows packages. SP-06A through E are ancestors of SP-06F. The final implementation passed 2,501 Release tests on the local Mac and on both hosted platforms. [Schema 43](../SIMULATION.md#save-behavior) preserves the prior progression state and queued order.

## Boundaries

- [SP-07](../plans/SP-07-armies-recruitment-equipment-logistics.md) is ready to begin. It owns persistent units, general-specific permissions, training, equipment, replacements, transport and detailed army supply.
- [SP-08](../plans/SP-08-tactical-runtime-command-morale-formations.md) remains blocked by SP-07. SP-06F uses the existing campaign resolution.
- The examples use fictional populations and provisional rates. The measurements cover the tested local workloads. Separate war and large relationship timings remain under observation. Reference-machine performance, historical balance, physical Windows playtesting and production signing require further evidence under the [master plan](../MASTER_PLAN.md) and [ADR-0001](../adr/0001-mac-first-development-deferred-physical-windows-verification.md).
