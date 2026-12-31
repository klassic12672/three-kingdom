# Political membership and service

[SP-05](plans/SP-05-factions-court-emperor-diplomacy-espionage.md) is complete in M2. The [completion matrix](evidence/SP-05-COMPLETION.md) links all seven criteria to implementation evidence. [SP-05A](evidence/SP-05A-EXACT-SHA-3ad52ca.md) is accepted at `3ad52ca` for political membership and service. The development map and 191 character register keep their previous content. All faction examples in the automated tests are fictional.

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

The [decision contracts](../src/Simulation.Core/SubfactionContracts.cs) implement negotiated financial autonomy within one major faction. A scenario initializes a finite `FactionBudget` per participating faction. Its unallocated reserve is the total minus the sum of balances held by its subfactions. An omitted budget has zero funds. Institutional balances never draw from private character accounts. These decisions are available through simulation and application queries. The 191 map keeps its existing controls and alignments.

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

Decision makers must be living, capable and free. Endorsement and approval also recheck the proposing leader and steward. An interrupted order cancels. An unspent motion can still be withdrawn, rejected or cleared through staff replacement by an eligible actor. The historical record does not give a dead officer authority or transfer the office to an heir.

`SubfactionSituationQuery.Read()` resolves the controlled character anew. An available ruler sees the parent reserve, subordinate balances and endorsed motions. Bloc leaders and confirmed stewards see their own drafts and eligible aid targets. A nominee can answer without seeing the treasury. Ordinary members can see their leader, confirmed steward and autonomy status. A role change, incapacitation, captivity or ended control restricts the view. Raw command IDs and decision history stay inside the simulation.

[Schema 31](SIMULATION.md#save-behavior) records the budgets, current mandates and approval evidence. Load validation checks retained events in reverse against a private copy, then replans each decision using the recorded authority and balances. Later injuries and deaths cannot change past decisions.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Subfaction
```

## SP-05C faction courts and council decisions

[SP-05C verification](evidence/SP-05C-EXACT-SHA-af18ea0.md) passed at `af18ea0` on local Apple Silicon and hosted macOS arm64 and Windows x64.

A scenario can define one court per faction. Its two offices have distinct `office:` IDs. Both officers can propose a policy, but only the other officer can review it. A ruler cannot sit in either seat. The model concerns the faction's internal reserve. Imperial grants, territorial appointment and recognition remain separate.

### Appointment and audience

The ruler nominates an explicit primary member of the faction to a vacant office. The candidate must accept before gaining powers. The candidate can decline, the ruler can withdraw the nomination or dismiss an officer, and a holder can resign. A departure clears the open proposal. There is at most one outstanding nomination and one proposal per court.

A decision maker must be living, capable and free. Submission, resolution and event application check the office, actor and court revision. Death, captivity or incapacity suspends authority and invalidates a queued vote or ruling that needs the affected participant. Both officers must be available for a scored decision. The ruler can dismiss an unavailable holder and appoint a replacement. Replacing a holder confers no new title, territory or service and does not repeal an existing ruling.

| Step | Actor | Consequence |
|---|---|---|
| File | Either sitting officer | Propose a new nonnegative reserve floor within the unallocated balance. A second occupied seat is required. |
| Support | Other officer | The proposal reaches the ruler. |
| Object | Other officer | Ruler access closes until the sponsor successfully appeals. |
| Appeal | Sponsor | Spend influence to obtain an audience despite the objection. The ruler retains the final decision. |
| Withdraw | Sponsor | Clear the proposal. Spent influence stays spent. |
| Adopt or reject | Ruler | Close a supported or appealed proposal. Only adoption changes the floor. |

A new tenure starts with 1 influence and 0 satisfaction. An appeal costs 2 influence, plus 1 if the sponsor is dissatisfied and minus 1 if the sponsor specifies an active SP-04 patronage bond from the ruler. Ending the bond before resolution invalidates the discounted request. A later termination leaves an already heard appeal intact. Each officer gains one point of influence and satisfaction when the final decision agrees with their position and loses one otherwise. Influence stays within 0–3 and satisfaction within −2–2. An officer without enough influence can still file a proposal and obtain support through ordinary review.

### Binding effect

With 100 unallocated units, a proposal for a 40-unit floor has no effect until adoption. After adoption, a new request for 61 fails at submission. If the request was already queued, it cancels at resolution. A request for 60 can still pass. Another ruling can lower the floor, including to zero. Existing balances remain with their owners. The SP-05B budget system alone transfers money. If an earlier grant leaves insufficient reserve for the proposed floor, adoption fails without charging either officer.

### Knowledge and persistence

`CouncilQuery.Read()` checks the controlled person on each call before reusing a cached immutable `CouncilView`. People outside the faction have no view. Members can see living holders and the adopted floor. The ruler and nominee can see the nomination. Officers see the proposal, while the ruler sees it only after support or appeal. Standing and the applicable appeal discount are private to the holder. Loss of eligibility or control, changes in patronage and new spending all affect reads independently of the court revision.

The [v1 court contracts](../src/Simulation.Core/CourtContracts.cs) register `court_decision.v1` and `court_decided.v1`. [Schema 32](SIMULATION.md#save-behavior) preserves prior government decisions and starts older worlds with no courts. Validation walks retained financial and council events in reverse to check rulings against the reserve available at that time.

The following checks use fictional test assignments. The 191 map and register retain their previous content and have no council controls.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~Court|FullyQualifiedName~Council'
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~CouncilPerformanceTests --logger 'console;verbosity=detailed'
```

## SP-05D imperial edicts and legal grants

[SP-05D verification](evidence/SP-05D-EXACT-SHA-7a18194.md) passed at `7a18194` on local Apple Silicon and hosted macOS arm64 and Windows x64.

A scenario can attach one imperial institution to an emperor character, a host faction court, an existing route stop and a seal. The scenario declares its legal instruments in advance. The [simulation contracts](../src/Simulation.Core/ImperialContracts.cs) keep the seal, court, emperor and actual territorial controller separate. The existing 191 development map receives no new historical assignments or controls.

### Authority and resistance

The emperor starts with the unchallenged seal, trust 3 and credibility 3. A free, capable emperor can issue an edict while the host holds the imperial seat. A host ruler can seize the seal only when available, in physical custody of a capable emperor and in control of that seat. Seizure spends one trust point. Each proxy issue spends another and needs positive trust and at least two credibility. The ruler can therefore issue at most two consecutive proxy edicts from the initial state. Compliance does not replenish proxy trust.

The emperor can challenge the seal even in captivity. An available sitting officer can also contest it. A challenge blocks new issuance and disputes any outstanding edict. After release a free emperor at the controlled seat can recover the seal. Releasing the emperor ends proxy authority even if the ruler still possesses the seal. A compliant response to the emperor's own edict restores one trust point. Every acceptance adds one credibility, while refusal and dispute subtract one. Both measures stay between zero and three.

### Document procedure

| Decision | Who may act | Result |
|---|---|---|
| Issue | Authorized emperor or controller | Open one identified document for a vacant legal slot. Name a distinct recipient, sitting witness and host-faction courier. |
| Attest or refuse | The named officer in the recorded tenure | Confirm the document or close it as disputed. Reappointment never revives an earlier witness mandate. |
| Deliver | The named available courier | Submit the seal impression. A mismatch closes the edict as disputed. A successful delivery remains valid if the courier dies later. |
| Comply or refuse | The named recipient after delivery | Accept the grant or decline it without changing the legal register. |
| Review | Simulation only | Close an invalid pending document once with a recorded reason. A cancelled order cannot confer a grant. |

Orders use `imperial_action.v1` and events use `imperial_action_resolved.v1`. The simulation binds decisions to the institution revision, document, seal generation, issuer, witness appointment, messenger and recipient. It checks eligibility again at resolution and event application. The Systems review follows the ordinary decisions. A separate system-only review after EndOfDay covers late changes to the seat. Their identities are distinct even if both reviews occur on the same date.

### Rights and knowledge

The four kinds are noble title (작위), imperial civil office (관직), military honor (군호) and territorial appointment. An accepted territorial instrument creates a typed `TerritorialClaim` with a document ID, appointee, effective date and stop. The grant leaves the SP-03 controller, local appointee, claims, acceptance, occupation, roads and armies untouched. No civil or military distinction automatically seats a faction councillor, commands a unit, changes personal service or transfers assets. A living holder cannot be displaced. Death ends the active right. A replacement needs a new accepted edict.

One pending document, one latest outcome, checked totals and one retained award per scenario slot bound the record. `ImperialQuery.Read()` resolves current control on each read. Chamber access, court testimony, courier handoff and recipient disclosure are separate. Recipient status alone reveals the edict after delivery. Independent access as the host ruler still applies before delivery. Other observers see active awards and public credibility without private custody or trust details.

The [save guide](SIMULATION.md#save-behavior) covers schema 33. The following command checks imperial decisions, persistence and role-specific views after locked restore.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Imperial
```

The seal comparison and witness procedure are the bounded document-dispute rules. A document-forgery minigame, succession to the throne, relocation of the court, sovereign diplomacy, automatic obedience and military control are outside this package.

## SP-05E treaties and coalitions

[SP-05E verification](evidence/SP-05E-EXACT-SHA-b0454f9.md) passed at `b0454f9` on local Apple Silicon and hosted macOS arm64 and Windows x64.

The [diplomatic contracts](../src/Simulation.Core/DiplomaticContracts.cs) model negotiated obligations between two to six factions. The 191 data and campaign map are unchanged. The examples below use fictional parties.

### Negotiating an agreement

A free, capable ruler proposes a `treaty:` ID and up to 16 distinct `clause:` entries. Every party must grant or receive something. The proposal counts as that ruler’s signature. Each other ruler ratifies separately. A rival can counter up to three times in total. A counter keeps the parties, needs a different bargain and clears every signature except its author’s. A changed clause requires a new ID. The offer expires at the close of the day 30 days after the latest proposal. Any party can reject it.

Only the final signature activates the agreement. An unavailable representative cancels a pending negotiation at daily review. Each command carries the expected treaty revision. Orders compete in campaign order and a stale decision cancels. A third party cannot sign for an ally. Captivity or incapacity suspends the representative’s ability to act on an active treaty while its deadlines continue.

| Clause | Effect while binding |
|---|---|
| Peace, non-aggression, alliance | A directional commitment between two parties. Reciprocal promises need both directions. |
| Military access, supply access, claim recognition | A legal right at a named stop. Existing route, supply, claim and control records stay independent. |
| Vassalage | The obligor recognizes one overlord. Circular and competing allegiances fail, including at final ratification. |
| Marriage, hostage, prisoner exchange | The recipient can acknowledge a personal undertaking involving named members of the factions. Marriage and exchange require two people. These promises cannot change marital status, consent or captivity. |
| Tribute | The debtor pays a fixed amount into the beneficiary’s diplomatic balance. |
| War contribution | An ally pays a fixed amount into the coalition fund. |
| Guarantee | A third faction backs one specific payment to the same beneficiary for the same amount. It owes payment only if that promise is breached. |
| No separate peace | A signatory breaks this promise by concluding separate peace. |

The authoritative `HasRight` query tests direction, kind and optional stop or subject. A recognized legal claim confers no physical control. SP-05H applies the relevant peace, alliance, coalition and non-aggression rules to campaigns.

### Contributions, breach and peace

Scenarios provide finite `DiplomaticFund` balances. An omitted balance starts at zero. Funds are separate from personal holdings and the court’s closed internal budget. The domain pays one outstanding amount in full or changes no balances. Signing creates an obligation without reserving cash. Two simultaneous payments cannot spend the same funds. A `coalition:` charter specifies the objective stop, leader, intended territorial beneficiary, prisoner policy and exit rule. Every nonleader must pledge a contribution to the common fund. The charter records agreed disposition without assigning troops, prisoners or occupied land.

Payments fall due 14 days after activation, with the whole due day available. A default or explicit repudiation marks a promise breached once. A guarantee then has its own 14-day payment window. A paid or released principal releases its contingent guarantee. A guaranteed contribution goes into the common fund. Breach counts affect the assessment of future offers. Cohesion starts at 100 and falls by 30 per breach and 20 per departure. Zero cohesion, the coalition leader’s departure or fewer than two remaining members dissolves the agreement.

A charter can allow free departure, require prior contribution or require joint peace. A separate peace can explicitly break a prohibition and unpaid pledges. The remaining parties may continue their coalition. Joint peace requires every remaining representative’s vote. Settlement releases outstanding promises and preserves the ledger of completed transfers and breaches.

For example, the river coalition starts with 30, 50 and 80 units for factions A, B and C. B pledges 40 and C pledges 10. C guarantees B’s 40. If C pays 10 and B concludes separate peace in breach of both its pledge and a separate-peace prohibition, cohesion drops to 20. C can pay the guaranteed 40. The fund then holds 50 and A, B and C retain 30, 50 and 30. The total remains 160. The [decision tests](../tests/Simulation.Core.Tests/DiplomaticDecisionTests.cs) also cover voluntary exit, peace, expiry, refusal and competing payments.

### Succession and knowledge

On a signatory’s death, personal obligations involving that faction lapse. Institutional obligations remain with the faction and retain their deadlines. The selected SP-04 successor receives the treaty mandate only for a same-faction resolution without a regency. Dispute, absence of a successor, a foreign heir or regency leaves a vacancy. The heir must be free and capable to act. The handoff resets that party’s peace vote and leaves the political roster and other offices unchanged. See the [succession cases](../tests/Simulation.Core.Tests/DiplomaticSuccessionTests.cs).

[DiplomaticOfferQuery](../src/Game.Application/DiplomaticOfferQuery.cs) rechecks player control, membership, availability and representation on every read. A participant sees terms, signatures, performance, cohesion, the shared fund and their own balance. The cached view omits private funds of other parties, command and succession evidence. The [observer tests](../tests/Game.Application.Tests/DiplomaticOfferTests.cs) cover changes of control, departure and cache invalidation.

The offer assessment scores one proposed set of clauses. Payment value equals face value, vassalage 60, alliance and claim recognition 30, peace and non-aggression 20, other clauses 10. The score adds incoming benefits and subtracts outgoing costs and five points per prior counterparty breach on each incoming clause, capped at ten breaches per counterparty per clause. Aggregate breach counts inform risk without revealing other negotiations. Affordability compares the party’s own balance with total exposure including guarantees. Neither a high score nor a positive balance signs an offer.

### Verify diplomacy

The [save guide](SIMULATION.md#save-behavior) covers schema 34. After locked restore, run the decisions, migration, succession, access and performance cases together.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Diplomatic
```

## SP-05F espionage and counterintelligence

[SP-05F verification](evidence/SP-05F-EXACT-SHA-26c581e.md) passed at `26c581e` on local Apple Silicon and hosted macOS arm64 and Windows x64.

The [espionage contracts](../src/Simulation.Core/EspionageContracts.cs) use existing campaign characters and stops. The [application query](../src/Game.Application/IntelligenceQuery.cs) separates private operational facts from what a character has learned. The 191 scenario and map have no new assignments or espionage controls.

### Recruiting an agent

A ruler offers a named member of their own faction a mission at a stop held by another faction. The ruler cannot appoint themselves. Only the recruit can accept or decline. An unanswered offer expires at the end of the seventh day after the offer. Acceptance sets a new deadline 42 days later. The agent may quit and the handler may recall them. Closing the operation releases its participants. The `mission:` ID is derived by `EspionageSystem.MissionId` from the sponsor and recruitment command. A new assignment requires a fresh command. A rival cannot register an operation under a guessed foreign ID.

A courier has access 1. A clerk needs an active term of service with the target faction and starts at access 2. The mission records the service revision. A dismissal followed by another appointment cannot restore that cover. Recruitment never changes personal employment, faction membership or service. Losing the stop, either ruler’s availability, the agent, an invited contact or the required service ends an open mission at daily review. Death, incapacity and captivity all prevent action.

At acceptance the simulation reads the agent’s directional trust and resentment toward each ruler. Affinity equals trust minus resentment. Loyalty begins at 50 plus half the difference between affinity toward the sponsor and affinity toward the target, truncated toward zero and clamped to 0–100. The ruler’s opinion of the agent cannot stand in for the agent’s loyalty.

### Reports and divided loyalties

The agent observes first and sends later. Only one unsent note can be held. The latest delivered report stays available while a new note is pending. Observing the target’s unallocated internal reserve requires access 2 or higher. A courier can observe the stores at the assigned stop without help.

| Reported quantity | Empty | Low | Moderate | High |
|---|---:|---:|---:|---:|
| Local stores | 0 | 1–999 | 1,000–3,999 | 4,000 or more |
| Faction reserve | 0 | 1–24 | 25–99 | 100 or more |

Confidence starts at 40, adds 15 per access level and one fifth of loyalty, and subtracts one fifth of accumulated suspicion after observation. Both divisions use integer arithmetic. The result is clamped to 15–90. The campaign seed, mission, revision and topic determine a reproducible draw from 0 to 99. A draw below confidence yields an accurate band. A draw below the integer midpoint of confidence and 100 in the remaining range yields an incomplete report with an unknown quantity. Other draws yield a mistaken adjacent band. Validation and replay leave the campaign’s random streams unchanged.

An agent with loyalty at most 60, no pending note and no local contact can approach the target ruler. The ruler can expose the agent or accept their double service. A double agent deliberately reports a false band and receives protection from the target’s patrols. The handler sees no truth label, turncoat flag or private revision counter. A confident report can still be false.

Reports retain their observation and delivery dates, original claim and access at observation. Displayed confidence falls by two points per campaign day since observation, including time in transit, down to zero. A delayed report is never refreshed from live stocks.

### Collusion and counterintelligence

An agent can invite one distinct member of the target faction other than its ruler. That person must consent before access increases by one or a depot can be disrupted. A contact whose resentment toward the agent exceeds their trust cannot agree. They can denounce the operation. Invitations and offers do not reserve a contact. Accepting an assignment or agreeing to collude requires the person to have no other active intelligence duty. Declining one offer cannot release an unrelated duty.

| Action | Suspicion added |
|---|---:|
| Invite a contact | 15 |
| Observe stores | 20 |
| Observe the reserve | 30 |
| Send a report | 10 |
| Disrupt dispatches | 45 |

A defending ruler can order a seven-day watch at a controlled stop without naming a suspect. A watch cannot overlap another watch for the same faction and stop. It adds 50 to the detection check while active. Suspicion itself accumulates across actions. A total of at least 100 exposes an unprotected agent before that action takes effect.

For example, a courier recruits a contact and receives consent. The invitation added 15 suspicion. An attempt to disrupt the depot adds 45. With no patrol the total is 60 and dispatches stop for seven days. Under a watch the total is 110. The agent is exposed and the convoy can proceed. The [disruption tests](../tests/Simulation.Core.Tests/EspionageDisruptionTests.cs) exercise both outcomes.

Successful disruption closes the operation. The effect applies to outbound shipments at that stop while the affected faction controls it, from the day of disruption through the next six days. Orders already waiting are checked again before dispatch. Changing an order’s faction label does not change who controls the stores. Other depots and a new controller retain their normal permissions. No stores, appointments or territory change hands automatically.

An exposed operation adds 15 risk points to the target faction’s assessment of a treaty involving the sponsor, capped at 45 per sponsor. This is independent of treaty breach counts. Undiscovered assignments and unexposed double agents have no diplomatic penalty.

### Access to intelligence

`IntelligenceQuery.ReadKnown()` lists only operations available to the currently controlled person. `Read(missionId)` checks the same authority before returning a cached view. `ReadWatch(stopId)` reports the defending ruler’s own patrol without disclosing hidden missions.

| Observer | Information available |
|---|---|
| Handler | Assignment, status, a revision for recall and the last delivered claim |
| Agent | Own cover, access, suspicion, loyalty, contact, allegiance, pending and delivered claims |
| Invited contact | Location and invitation or participation status while the mission remains open |
| Defending ruler | The lead once approached or after exposure, and the opportunity to answer a pending approach |
| Other characters | No mission view |

Campaign control, living status, freedom, capacity and live cover are rechecked. Answering one invitation uses a single-use revision. A handler’s counter advances on acceptance, delivery or closure. Field activity does not advance it. The [observer tests](../tests/Game.Application.Tests/IntelligenceQueryTests.cs) cover aging, secrecy, changes of control and ended control.

After locked restore, run the [field decisions](../tests/Simulation.Core.Tests/EspionageDecisionTests.cs), [persistence cases](../tests/Simulation.Core.Tests/EspionageSaveTests.cs), role checks and [performance workload](../tests/Game.Application.Tests/IntelligencePerformanceTests.cs) together.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~Espionage|FullyQualifiedName~Intelligence'
```

## SP-05G coups, defections and independence

[SP-05G verification](evidence/SP-05G-EXACT-SHA-34dd12b.md) passed at `34dd12b` on local Apple Silicon and hosted macOS arm64 and Windows x64.

A [garrison mandate](../src/Simulation.Core/CrisisContracts.cs) binds a named faction member, an existing army and one stop. The scenario supplies these assignments. The historical 191 bookmark has no new mandates, characters or crisis controls.

### Preparing a political challenge

The organizer creates a proposal with a fresh ID derived from the organizer and source command. A ruler cannot appoint themselves as their own challenger. Gate access belongs to the actual local appointee. A sitting officer at the parent court must attest the document during the same tenure. Reappointment does not restore an old witness mandate.

| Plan | Organizer | Required commitments | Successful outcome |
|---|---|---|---|
| Coup | A bloc leader outside the council seats | The commander pledges troops, the local appointee opens access and a court officer attests | The organizer exercises executive authority in the faction court. |
| Defection | The garrison commander | The commander pledges by organizing. The gatekeeper and officer must agree and the receiving executive must admit the force. | The named army and actual control of its station pass to the receiving faction. |
| Rebellion | A bloc leader outside the council seats | A troop pledge, gate access, attestation and the confirmed steward’s backing | The force and seat pass to a new breakaway identity. External recognition requires a later decision. |

The commander, gatekeeper, witness, incumbent and steward where required have distinct roles. A rebellion requires at least 20 units in the bloc treasury and no pending financial motion. The steward backs the plan at a specific mandate revision. This pledge commits political support without transferring funds.

A named supporter can refuse or denounce the plan. The organizer can withdraw. A denunciation becomes public and damages the organizer’s standing. A pending plan expires at the end of the day 28 days after organization. Death, incapacity, capture, replacement of a witness, loss of authority, a change at the gate, loss of the required treasury mandate or a marching garrison can invalidate earlier preparations. The simulation rechecks them on execution and at the end of the day.

### Resolving the attempt

Only the organizer can launch a ready plan. The army must still be at the named seat under its original flag, have no active or planned route and hold positive supplies covering at least three days of demand. The [contest rules](../src/Simulation.Core/CrisisTransitions.cs) use integer arithmetic. Ties favor the incumbent.

| Support for the challenger | Points |
|---|---|
| Committed strength | One per 20 troops, up to 150 |
| Witness’s trust in the organizer | One per five points of directional trust |
| Active imperial territorial claim | 20 for the organizer at that exact seat |
| Political standing | Prior prestige plus legitimacy, limited to −10 through +10 |

Resistance starts at 40. Add one point per ten points of local acceptance and one per 20 troops in other stationary forces of the incumbent at the contested stop, up to 150 military points. For example, 1,800 committed troops against local acceptance of 500 and no other defenders produce a 90–90 tie. With trust of 90 from the witness, the same force scores 108 and prevails. Reversing the trust direction does not help.

### Authority and consequences

After a coup, court nominations, dismissals and final council decisions belong to the acting executive. The court records which revision was in force at the transfer. Earlier rulings keep the original issuer. A pending order from the displaced executive can be loaded but will cancel if that person has lost authority. The formal faction roster, service, imperial custody, existing treaties and personal employment keep their own sources of authority. If the acting executive dies, a recorded review ends the temporary mandate and restores the formal ruler’s court authority. The restored ruler still needs to be alive, free and capable to act. This process does not select a new dynastic heir.

A successful defection or rebellion moves one army and changes the controller of one stop. It preserves appointments, claims, local acceptance, occupation, stores, personal wealth, service, faction membership, routes and neighboring stops. A rejected attempt transfers nothing. The current garrison model supports a single military transfer per mandate. The geography system can subsequently change control of the seat.

A rebel bloc’s treasury stays separate from further parent allocations and sibling aid. The designated outside faction’s current executive can recognize it while the new power holds the seat with its committed garrison. The decision names the province, seat, recognizing faction and ruler. It does not transfer any other territory. If the organizer dies before recognition, the revolt has no eligible claimant. It retains actual control until displaced. Loss of the seat before recognition suppresses the revolt and ends the separation of the internal budget. The new polity’s military identity and recognition are recorded independently of the original bloc roster.

Public outcomes leave political memories. A failed or exposed attempt costs two prestige and one legitimacy. Seizing the court adds two prestige and one legitimacy. A defection or open revolt adds one prestige and costs one legitimacy. Recognition adds one prestige and two legitimacy. Suppression costs two prestige and one legitimacy. Each accepted defection or recognition increases the former parent’s assessment of treaty risk with the supporting faction by ten, up to 30 per counterpart.

### Who can see a plot

The [crisis query](../src/Game.Application/PoliticalCrisisQuery.cs) checks current player control, life, capacity and freedom on each read. A participant can discover the plan and their own commitment. The organizer sees the accumulated backing. An incumbent receives no private view merely because their authority is threatened. A receiving executive learns of a defection invitation. An outside ruler can consider recognition only once a rebellion becomes public. Public reports omit private commitments, source documents, troop evidence and individual witness identities.

Run the [decision tests](../tests/Simulation.Core.Tests/CrisisDecisionTests.cs), [consequences](../tests/Simulation.Core.Tests/CrisisConsequenceTests.cs), [save cases](../tests/Simulation.Core.Tests/CrisisSaveTests.cs), [observer tests](../tests/Game.Application.Tests/PoliticalCrisisQueryTests.cs) and [performance workload](../tests/Game.Application.Tests/CrisisPerformanceTests.cs) after locked restore.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Crisis
```

SP-05H uses the current executive, garrison mandates and changes of allegiance when resolving a campaign.

## SP-05H campaign wars

[SP-05H verification](evidence/SP-05H-EXACT-SHA-51c5a52.md) passed at `51c5a52` on local Apple Silicon and hosted macOS arm64 and Windows x64.

The [campaign contracts](../src/Simulation.Core/WarContracts.cs) connect political authority to one military objective, one engagement and a negotiated settlement. A campaign has two principals and up to four additional factions. Each faction commits at most one existing SP-03 army with a named SP-05G commander. All examples use fictional characters. The 191 bookmark and map have no new historical assignments or war controls.

### Declaration and mobilization

An available court executive declares war against the current controller of a stop. A recognized breakaway can act through its organizer. A rival cannot use the old court roster to override a coup. A declaration names its own source and one of the following grounds.

| Ground | Required backing |
|---|---|
| Conquest | No claim required. The aggressor loses two legitimacy points. |
| Territorial claim | A pressed or strong SP-03 claim belonging to the attacker at this exact stop. |
| Imperial mandate | An accepted, active imperial appointment for the issuing executive at this stop. |
| Retaliation | The defender has been exposed spying against the attacker, admitted its defectors or recognized its breakaway. |

A supported declaration adds one legitimacy point. An existing conflict over the same objective, opposing membership in another war, a truce, an alliance, peace or the aggressor’s non-aggression promise can prevent a declaration. A defensive non-aggression promise does not prevent the defender from resisting. The player must resolve conflicting treaty obligations through SP-05E.

Each principal commits its own force. A call requires a live alliance from the invited faction toward the caller or a matching coalition led by the caller with the ally’s contribution already paid. Only one coalition charter may govern each side. An ally can accept, refuse, or later stand down before battle. The caller can retract an unanswered request or release a contingent whose pledge has ended. Refusal adds ten risk points to the caller’s future evaluation of the ally, up to 30. The refusal leaves the treaty ledger intact.

### Command and resolution

[PoliticalBattleSetup](../src/Simulation.Core/PoliticalBattle.cs) retains separate commanders, army and faction IDs, side, objective, coalition, strength, supply, terrain, weather, fronts and reinforcement routes. Each army must be stationary, have a capable free commander and hold positive supplies covering at least three days of demand. Its permitted approach must cost at most 10,000 campaign route units. Another mobilization or active battle cannot reuse the same army.

After all calls have been answered or released, either principal can open the engagement. Only the named commander can order that contingent to fight or withdraw. An unanswered order contributes no force once the 14-day order period has elapsed. Leaving the field does not sign a separate peace. A lost mandate, broken alliance, inaccessible approach or unavailable commander can remove a force from the calculation. An actual SP-05G defection can move an explicitly committed fighting force to the receiving side. An uncommanded defector contributes zero. No caller supplies a winner.

The campaign calculation adds each eligible force once. A defending force at the objective receives the stop’s local acceptance as additional resistance. Ties favor the defender. For example, an attacker with 1,100 troops and an ally with 800 can overcome 1,000 defenders at 500 local acceptance. If the ally withdraws, the same attacker loses. [Integration cases](../tests/Simulation.Core.Tests/WarIntegrationTests.cs) also exercise a prepared defection after muster and a recognized rebel executive.

`PoliticalBattleResult` records each commander’s original and fighting side, disposition, committed strength, prestige and memory identity. A winning fighter gains two prestige, a losing fighter or withdrawal costs one, and defection costs two. The winning principal receives one legitimacy point. A defeated principal commander who fought can be taken captive. The SP-04 custody transition also creates the corresponding relationship memory. A coalition can specify the leading force, the strongest participating captor or immediate exchange. An exchange leaves no prisoner in this bounded result.

[SP-06F](LEVIES.md#campaign-consequences) adds paid local levies to an eligible garrison’s contribution. The war brief shows the standing army. Muster and battle resolution use the additional local strength when available. Only the original resolution charges levy losses and a successful seizure can raid local stores. [Standing army organization](ARMIES.md#transfers-and-exchanges) locks a committed roster during mobilization and engagement. Capture and defection affect command and access. [Training](TRAINING.md) changes standing strength on graduation and disbandment. War and coup histories use the strength at the time of the decision. Unit-level casualty accounting remains later work. SP-08 will supply the 20 Hz tactical simulation. The [existing character adapter](../src/Game.Application/CharacterBattleBoundaryAdapter.cs) continues to contribute character facts without owning the campaign or changing its public types.

### Occupation and peace

Victory gives the attacker military control unless a participating charter beneficiary claimed the objective and actually fought for it. The transfer preserves the local appointee, acceptance, claims, stocks and personal service. The losing commander’s captivity and the change of control belong to the same validated resolution. Later transfers supersede occupation in the live map and preserve the earlier outcome in history.

Either principal can propose peace outside combat. The parties can keep control or return the stop to the defender. The current executives must agree, including the holder of an allied award even after leaving the charter. Rejection clears all signatures. Loss of a signing executive’s authority or availability requires fresh signatures. Peace clears the military occupation imposed by the campaign and establishes a 28-day truce.

A treaty between the principals can end hostilities. If allies still have settlement rights, the campaign enters an armistice pending their decision. A third party taking the objective ends the earlier campaign without assigning it another owner. Unresolved campaigns lapse at the 84-day limit without forcing a victory.

### Information and verification

[WarQuery](../src/Game.Application/WarQuery.cs) resolves the current controlled character on each read. Public news covers the principals, objective, grounds, status, victor and current occupation. An eligible executive and their commander can inspect their own force. The inviting ruler sees responses on their side. Other participants’ private orders, treaty references, source evidence and strength remain hidden. A change of control, allegiance, custody or agreement invalidates cached permissions.

After locked restore, run the [declaration](../tests/Simulation.Core.Tests/WarDecisionTests.cs), [battle and settlement](../tests/Simulation.Core.Tests/WarConsequenceTests.cs), [integration](../tests/Simulation.Core.Tests/WarIntegrationTests.cs), [persistence](../tests/Simulation.Core.Tests/WarSaveTests.cs), [observer](../tests/Game.Application.Tests/WarQueryTests.cs) and [performance](../tests/Game.Application.Tests/WarPerformanceTests.cs) cases.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter 'FullyQualifiedName~WarDecisionTests|FullyQualifiedName~WarConsequenceTests|FullyQualifiedName~WarIntegrationTests|FullyQualifiedName~WarSaveTests|FullyQualifiedName~WarQueryTests|FullyQualifiedName~WarPerformanceTests'
```
