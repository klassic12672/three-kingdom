# Political membership and service

[SP-05](plans/SP-05-factions-court-emperor-diplomacy-espionage.md) is active in M2. [SP-05A](evidence/SP-05A-EXACT-SHA-3ad52ca.md) is accepted at `3ad52ca` for political membership and service. The development map and 191 character register keep their previous content. All faction examples in the automated tests are fictional.

## Separate sources of authority

| Question | Authoritative state |
|---|---|
| Which major faction and internal bloc does a person belong to? | `PoliticalMembership` |
| Who leads a major faction or a bloc? | `FactionState` and `SubfactionState` |
| Which faction has offered or secured service? | `ServiceRelationship` |
| Who leads a personal retinue or employs the person privately? | SP-04 career membership and employment tenure |
| How does a follower feel about a leader? | SP-04 directional relationship dimensions and individual memories |
| Who occupies a location, has an appointment or makes a claim? | SP-03 geographic state, independent of political service |

A scenario can supply a v1 `PoliticalWorldSnapshot` when constructing a world. Each faction has a `faction:` ID, a localized name key and a leader with explicit membership. Each `subfaction:` belongs to one known major faction. A character can have no affiliation or one primary faction with an optional bloc of that faction. A bloc's leader must explicitly belong to it. Neither family nor a shared employer fills in missing membership. Geography can still reference factions outside this partial political roster.

## Service decisions

`PoliticalServiceCommandPayload` registers as `political_service.v1` in the Commands phase. The issuing actor is always a character. A bloc leader has no automatic authority to hire for the parent faction. A person leading their own retinue can accept service in another faction without changing allegiance, personal ties, offices, assets, route permissions or control.

| Decision | Actor | Required status | Result |
|---|---|---|---|
| Offer | Faction leader | No previous offer or a closed relationship | Offered |
| Accept | Recipient | Offered, no other active faction service | Serving |
| Decline | Recipient | Offered | Declined |
| Withdraw | Faction leader | Offered | Withdrawn |
| Resign | Serving person | Serving | Resigned |
| Dismiss | Faction leader | Serving | Dismissed |

The actor must be alive, capable and free. An offer or acceptance requires both parties to meet those conditions. Each pair of person and faction keeps its latest record. A command carries the expected revision, initially zero. Every successful transition, including a new offer after closure, increments it. Offers can coexist. Competing acceptances are resolved by the normal campaign priority and event order. A stale command cancels without changing the relationship.

The simulation replans at resolution and verifies the result, source, date, actor and affected IDs before applying `political_service_resolved.v1`. An officer's death removes their live membership and service from queries while preserving the historical records. Death of a leader invalidates outstanding invitations. Existing service to the institution continues and the officer may resign. Succession transfers no political role automatically. Captivity and incapacity restrict current decisions without silently changing allegiance.

## Reading and saving

`PoliticalSituationQuery.Read()` rechecks control and life status on every read. The view includes the controlled person's affiliation, active personal retinue members and employers, and current offers and service involving them. Only the leader sees the faction's current invitations and officers in that role. Ended control returns no view. Public rows omit command provenance and unrelated private relationship values. The authoritative query separately retains the latest pair revision for re-offers.

Since [save schema 30](SIMULATION.md#save-behavior), the service graph requires one `simulation.politics@1` registration. The checksum orders political records by stable ID and service by character and faction. Restoring an old world creates no new political obligations. [Migration tests](../tests/Simulation.Core.Tests/PoliticalServiceSaveTests.cs) cover the frozen schema-29 fixture, independent diagnostic retention, stale orders, corruption and recovery.

## Test the package

After locked restore, run the domain and migration cases and the observer example.

```bash
dotnet test tests/Simulation.Core.Tests -c Release --no-restore --filter FullyQualifiedName~PoliticalServiceTests
dotnet test tests/Repository.Tests -c Release --no-restore --filter FullyQualifiedName~PoliticalViews
```

## SP-05B officers, funds and internal autonomy

[SP-05B verification](evidence/SP-05B-EXACT-SHA-e4a6243.md) passed at `e4a6243` on local Apple Silicon and hosted macOS arm64 and Windows x64.

The [decision contracts](../src/Simulation.Core/SubfactionContracts.cs) implement negotiated financial autonomy within one major faction. A scenario initializes a finite `FactionBudget` per participating faction. Its unallocated reserve is the total minus the sum of balances held by its subfactions. An omitted budget has zero funds. Institutional balances never draw from private character accounts. The first package implementing these rules is available through the simulation and application queries. It includes no new player controls or historical alignments.

| Decision | Actor | Effect |
|---|---|---|
| Allocate | Parent ruler | Move a positive amount from the unallocated reserve to one subordinate treasury. |
| Nominate, remove | Subfaction leader | Name an explicit member distinct from both leaders. Removing the nominee or serving steward clears any open motion. |
| Accept, decline, resign | Named officer | Accept or decline a nomination, or resign after confirmation. Resignation clears an open motion. |
| Propose autonomy | Subfaction leader | Request financial discretion in exchange for a positive pledge covered by the treasury. |
| Propose aid | Subfaction leader | Specify a positive amount and a different subfaction under the same parent. |
| Endorse | Confirmed steward | Send the draft for parent review. A recognized subfaction can settle aid immediately on endorsement. |
| Reject, withdraw | Steward for a draft, ruler for an endorsed motion, or the proposing leader for withdrawal | Close the motion without spending money. |
| Approve | Parent ruler | Accept a pledged remittance and recognize autonomy, or authorize both sides of an aid transfer. |

The parent may neither allocate funds to their own bloc nor ratify aid to a bloc they lead. An approved pledge returns to the parent reserve exactly once. Other subfactions remain under supervision. The grant belongs to the institution, so replacing the steward preserves existing recognition while requiring a new officer's consent. No decision changes personal service, allegiance, geographic control, legal title or imperial recognition. Taxation, troop control, rebellion and independence have their own later gates.

**Worked example.** A faction starts with 100 units and assigns 70 to the river bloc and 10 to the hills bloc. The river bloc sends 10 to the hills with the ruler's approval. It then earns financial autonomy by remitting 20 after approval. A further 15 in aid needs just its leader and steward. The final balances are 40 in reserve, 25 at the river and 35 in the hills.

### Revalidation and visibility

`subfaction_decision.v1` commands require the latest source revision. The campaign replans before applying `subfaction_decided.v1`. The authority, amounts, event identity, affected participants and both transfer rows must agree. A transfer increments the two revisions in the same event. Conflicting requests for the same parent reserve compete in ordinary campaign order. A stale or unfunded order cancels without making a partial transfer.

Decision makers must be living, capable and free. Recheck the proposing leader and steward at endorsement and approval. An interrupted order cancels. An unspent motion can still be withdrawn, rejected or cleared through staff replacement by an eligible actor. The historical record does not give a dead officer authority or transfer the office to an heir.

`SubfactionSituationQuery.Read()` resolves the controlled character anew. An available ruler sees the parent reserve, subordinate balances and endorsed motions. Bloc leaders and confirmed stewards see their own drafts and eligible aid targets. A nominee can answer without seeing the treasury. Ordinary members can see their leader, confirmed steward and autonomy status. A role change, incapacitation, captivity or ended control restricts the view. Raw command IDs and decision history stay inside the simulation.

[Schema 31](SIMULATION.md#save-behavior) records the budgets, current mandates and approval evidence. Load validation checks retained events in reverse against a private copy, then replans each decision using the recorded authority and balances. Later injuries and deaths cannot change past decisions.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Subfaction
```
