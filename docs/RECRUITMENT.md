# General command and recruitment permissions

[SP-07B](plans/SP-07-armies-recruitment-equipment-logistics.md#sp-07b-command-capacity-and-recruitment-permissions) answers two questions for a general in a standing army. Can this general receive an existing unit? Can this general recruit a particular type at the army’s current seat?

An existing transfer changes the roster. A recruitment forecast is read-only. A permitted forecast means the type, command and local eligibility checks pass. [SP-07C](TRAINING.md) checks actual households, equipment stocks, payment, training capacity and elapsed time before adding soldiers.

## Command capacity

A scenario activates a [v1 catalog](../src/Simulation.Core/RecruitmentContracts.cs) on a campaign turn boundary at or after the opening of the army register. Each participating general has a limit of one to six units and a positive manpower ceiling. The ceilings apply to present strength. The separate [local levy](LEVIES.md) has its own accounting. A proposed new unit requires one free slot and room for its specified manpower.

[Transfers and exchanges](ARMIES.md#transfers-and-exchanges) still require the same army and owner, valid command and an available recipient. For each general involved, compare unit count and manpower independently before and after the order. Neither excess may grow. A general already above a new limit keeps the existing units and can shed the excess or exchange equal forces. Both sides of an exchange must qualify.

For example, three units of 300 leave no room under a three-unit or 900-person ceiling. A general allowed four units and 910 people can accept a new unit of ten. A limit of 909 people blocks that same choice. Neither setting can override the army limit of three generals and eighteen units.

Command limits are attached to the general. Category restrictions govern new recruitment. Losing access to a type does not remove a standing unit or forbid its reassignment. Generals without profiles keep the SP-07A transfer rules and have no recruitment forecast.

## Four kinds of access

A general receives one rule per configured category. An unlisted category is forbidden. The [evaluator](../src/Simulation.Core/RecruitmentEvaluation.cs) distinguishes the authored rule from current access and returns all applicable blocking reasons.

| Rule | Result |
|---|---|
| Normal | Use the type’s base training days. |
| Penalized | Add the specified training days. A listed innate aptitude or an active research exception waives the surcharge. |
| Forbidden | This general cannot recruit the category. An unrelated grant cannot lift the ban. |
| Unlockable | The listed grant or an explicitly accepted innate aptitude opens the category at base training time. |

A training forecast is returned only for an eligible choice. A block can identify a missing aptitude alternative, research requirement, facility, military-age population, authorization or command headroom. The same name, status and reason keys work in Korean and English. All example durations are fictional.

## Conditions at the seat

- The commander and receiving general must be available. A moving army or one committed to mobilization or an engagement cannot recruit.
- The army must be at the current census seat, under its own flag and outside occupation. Another stop in the same locality cannot substitute.
- The rule’s cultural list restricts the type’s recruiting culture. An empty list allows all cultures. The seat needs at least one registered household of the specified culture with military-age residents. Refugees and families already supplying a levy cannot establish eligibility. The forecast does not count this as proof that the whole unit can be filled.
- A required building must actually operate at this seat. A missing, commissioning, damaged, occupied or suspended facility cannot qualify. The existing [civil and construction rules](CONSTRUCTION.md) also require a serving officer and sufficient cooperation.
- Each extra type requirement is mandatory even when an aptitude qualifies the general for the category. An equipment research grant establishes knowledge of the equipment. [Training](TRAINING.md#costs-and-timing) checks local kit stocks and issues the items.

## Research ownership

| Scope | Owner used in the check |
|---|---|
| Faction | The army’s current military faction. A defection cannot borrow the former faction’s knowledge. |
| Subfaction | The bloc owning the contingent, provided its current sponsor is the army’s faction. Membership alone gives no access. Revolt interrupts sponsorship until suppression or recognition. |
| Family | The general’s own family. A commander cannot use another officer’s legacy. |

[Progression](PROGRESSION.md) distinguishes learning a capability from being able to use it. Losing an institution can suspend dependent knowledge. Restoring it reopens access without another study. An explicit research token and a standing unit instance must have different identities. A type definition uses `unit_type:`.

### River example

The [fictional catalog](../tests/Game.Content.Tests/Fixtures/Recruitment/catalog.json) and [bilingual rows](../tests/Game.Content.Tests/Fixtures/Recruitment/localization.csv) accompany the earlier [river research graph](../tests/Game.Content.Tests/Fixtures/Progression/catalog.json).

| Choice | Watch general | Scout general |
|---|---|---|
| Archers | 23 days, including five extra without the archery aptitude | 18 days |
| Light cavalry | Forbidden | 24 days if a market hall operates |
| Ford marines | 16 days after all four requirements below | Forbidden by omission |

Ford marines require the watch general’s family ferry tradition, the serving faction’s guard grant, the owning bloc’s ford-defense doctrine and an operating county office. In the [integrated scenario](../tests/Game.Content.Tests/RecruitmentContentTests.cs), the first study opens the category but two type requirements still block it. Further studies by the faction and bloc open the choice. Disabling public works after saving and reloading closes it. Reauthorization restores the 16-day forecast without adding a unit.

## Access and persistence

[RecruitmentQuery](../src/Game.Application/RecruitmentQuery.cs) checks the currently controlled person’s army access on every read. Only the available army commander and current executive can inspect the report. It includes the authored terms, not the research journals, stock totals or household counts. The executive can see a suspended faction grant when directing that branch. Other readers receive the required capability without its private suspension history. Family and bloc progress stays private. A foreign or occupied seat yields no details of its population or operating buildings.

[Schema 45](SIMULATION.md#save-behavior) stores the resolved catalog and activation date. A transfer or exchange after activation binds the affected command limits into its existing assignment checksum. Earlier commands retain their original representation. Historical replay uses the dated command limits. Current grant and facility checks are evaluated anew for the forecast. An incompatible pending transfer prevents a scenario from opening a new profile over that order. Ordinary migration from schema 44 adds an empty register and preserves outstanding orders.

## Verification

[SP-07B verification](evidence/SP-07B-EXACT-SHA-50f8d45.md) passed at `50f8d45` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report covers the river scenario, command limits, replay, timings and both downloaded packages.

Run after locked restore.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Recruitment
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~RecruitmentPerformanceTests --logger 'console;verbosity=detailed'
```

The [decision cases](../tests/Simulation.Core.Tests/RecruitmentDecisionTests.cs), [integration cases](../tests/Simulation.Core.Tests/RecruitmentIntegrationTests.cs), [save cases](../tests/Simulation.Core.Tests/RecruitmentSaveTests.cs), [private reports](../tests/Game.Application.Tests/RecruitmentQueryTests.cs) and [performance workload](../tests/Game.Application.Tests/RecruitmentPerformanceTests.cs) exercise the same rules. The workload evaluates 16 types for each of 60 generals, including fully staffed armies and armies with one open slot. Historical 191 assignments and dedicated recruitment controls remain future work.
