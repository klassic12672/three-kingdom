# Civil administration and land revenue

[SP-06C](plans/SP-06-population-economy-administration-technology.md#sp-06c-civil-administration) adds local offices and revocable rights to a share of taxes. The 191 bookmark has no new assignments or historical estimates. All example officers, numerical coefficients and grants are fictional gameplay inputs.

## Sources of authority

The [civil register](../src/Simulation.Core/AdministrationContracts.cs) opens at a turn boundary on selected [economic sites](ECONOMY.md). Each site has one existing census seat and may reference one existing SP-04 estate. An estate can be bound only once. The opening records include the officers, their competence and integrity on a 0–1,000 scale, their initial availability and service, and the registered owners of the bound estates.

| Question | Source |
|---|---|
| Who controls the stop and who holds its legal appointment? | SP-03 geographic state. |
| Who can issue a ruling for the faction? | The current executive, including the result of a coup or recognition of a breakaway. |
| Who runs local civil affairs? | A nominated officer who accepted this specific post. |
| Who owns the land? | The current SP-04 holding. Selected succession can change the owner. |
| Who may retain part of the local tax? | The beneficiary of an active land grant. |
| Who may adjust rates? | The executive or an authorized officer acting within their limit. |

A civil appointment, grant or local investment leaves military control, legal title, imperial claims and the underlying SP-03 acceptance unchanged. The grant concerns revenue from the bound holding. It does not create, confiscate or transfer an estate.

## Appointment and vacancy

A free, capable executive can nominate an eligible person other than themselves at an unoccupied seat with at least 300 local acceptance. A candidate must be available, listed in the civil roster and have an appropriate primary allegiance or accepted service. Active service takes precedence. An outstanding offer does not count as service. A separated bloc loses eligibility under the parent faction. After recognition, its available members without conflicting service can serve their new ruler.

Nomination reserves one seat for one person. Only the nominee can accept or decline. Withdrawal or incapacity before acceptance preserves the prior form of government. Each order is checked again at execution, in priority and stable event order. An invalidated order cancels without changing balances or titles.

The executive can dismiss an officer. The holder can resign. Death, capture, incapacity or loss of allegiance vacates the office and removes its tax authority. Release alone cannot reinstate a former administrator. The acting executive retains fiscal authority during the vacancy. A change of controller or occupation status clears the local mandate and grant. Restoring the old controller requires a new appointment and grant. The population, stock, private title and prior receipts survive.

| Arrangement | Harvest efficiency per thousand | Officer tax limit per thousand |
|---|---:|---:|
| Direct government | 750 | No officer |
| Interim administration after vacancy | 500 | No officer |
| Accepted appointment | 500 + half of competence, rounded down | None until delegated |
| Delegated appointment | Same as accepted appointment | 300 |
| Tributary beneficiary currently in office | Same as accepted appointment | 500 |

An officer may change the tax rate within their mandate. Only the executive can change the authorization to spend faction money on relief. Delegating, recalling or losing tax authority advances the fiscal revision. A queued rate cannot outlive the authority that issued it. Previous enacted rates still apply until replaced or cleared by a change of control or occupation.

## Local output and remittance

Effective acceptance is the seat's local acceptance plus local cooperation, bounded from zero to 1,000. The [harvest calculation](ECONOMY.md#output-and-demand) uses effective acceptance and multiplies its efficiency by the civil factor above, rounding down at the per-thousand boundary. The SP-06B rule continues to apply in full at sites outside the civil register.

[Commitment](../src/Simulation.Core/AdministrationRevenue.cs) applies to a specific post. Begin at 500 and add 200 for primary membership, 100 for accepted service to this faction, 150 for the officer's own active grant and the signed cooperation adjustment. Clamp the result to 0–1,000. No global loyalty attribute is added to a character.

At each close the simulation divides gross tax in this order.

1. Leakage is gross tax times (1,000 − integrity) times (1,000 − commitment), divided by 1,000,000. Fractions carry within the appointment.
2. The eligible holder retains one quarter of the remainder for a personal grant, or one half for a tributary grant. Fractions carry within that entitlement.
3. The rest goes to the SP-06B fiscal treasury. The economic statement and closing receipt report this net remittance. The [civil statement](../src/Simulation.Core/AdministrationContracts.cs) also reports gross tax, leakage and retained income.

For example, an honest administrator collecting 40 coins sends all 40 to the treasury without a grant. A personal grant retains 10 and remits 30. A tributary grant retains 20 for the bloc and remits 20. With integrity 250, commitment 700 and no grant, nine coins leak and 31 reach the treasury. These calculations assume no fractional carry from an earlier close.

## Grants and succession

The executive may grant income to the appointed estate owner. A tributary grant also requires leadership of a bloc belonging to the controlling faction. A beneficiary can invest 10 retained coins in a locality covered by their active grant to raise cooperation by 50, up to 200. Each beneficiary's reserve is shared across their eligible grants. It remains separate from personal wealth, court appropriations, subfaction budgets and treaty funds. It cannot be spent twice.

Dismissal ends the office and any delegated policy authority. A separate grant survives while the holder remains eligible. Captivity suspends collection. Revocation ends future payments and reduces cooperation by 100 for an ordinary grant or 200 for a hereditary grant, down to −400. It preserves previously earned balances and ownership.

When SP-04 transfers an estate through a selected succession, a personal lifetime grant ends. A hereditary grant keeps its identity and awaits confirmation for a listed heir. The executive must verify eligibility again, including bloc leadership for a tributary grant. Neither the office nor the former owner's accumulated personal reserve passes to the heir. A dispute, a death without a successor or a new owner outside the roster leaves an unresolved claim that cannot collect. The executive may revoke it. Actual title follows the [character succession record](CHARACTERS.md).

## Visibility and persistence

[AdministrationQuery](../src/Game.Application/AdministrationQuery.cs) resolves the controlled character and current access on every read. It uses the geographic locality's name and administrative label keys. The executive and appointed officer can inspect local operations. The nominee sees their invitation. A holder can inspect their own claim and an active holder can see their beneficiary balance, subject to bloc leadership. These roles do not expose the entire fiscal treasury through the civil report. Occupation, a change of player control or incapacity can end access.

The [save contract](SIMULATION.md#save-behavior) preserves chronological orders, changes of service and availability and estate transfers. A battle can change control and take a prisoner in one event. Geography updates before personnel, and both changes precede the turn close. Each participating receipt covers the civil decisions and external causes since the preceding close. Older receipts keep their exact SP-06B representation. [SP-06D institutions](CONSTRUCTION.md) use the current appointment and effective acceptance to operate, maintain facilities and progress construction. A vacancy pauses work while preserving the queue. The executive retains authority over public works, including during tax delegation. The dedicated administration screen and historical rosters remain open.

## Verification

[SP-06C verification](evidence/SP-06C-EXACT-SHA-d9404ec.md) passed at `d9404ec` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report covers actual succession and revocation, a four-way tax comparison, the combined workload and both downloaded packages.

Run after locked restore.

```bash
dotnet test tests/Simulation.Core.Tests -c Release --no-restore --filter FullyQualifiedName~Administration
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~Administration --logger 'console;verbosity=detailed'
```

The [decision](../tests/Simulation.Core.Tests/AdministrationDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/AdministrationIntegrationTests.cs), [inheritance](../tests/Simulation.Core.Tests/AdministrationInheritanceTests.cs), [save](../tests/Simulation.Core.Tests/AdministrationSaveTests.cs) and [observer](../tests/Game.Application.Tests/AdministrationQueryTests.cs) cases check historical authority and resource conservation. The [workload](../tests/Game.Application.Tests/AdministrationPerformanceTests.cs) exercises 200 officers in 1,160 localities with 1,000 characters across 20 factions, then repeats all four turns in reverse submission order.
