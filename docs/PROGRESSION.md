# Family legacy and institutional research

[SP-06E](plans/SP-06-population-economy-administration-technology.md#sp-06e-family-legacy-and-institutional-research) gives each participating family, faction or subfaction its own branch and study time. The 191 bookmark has no new historical assignments. The examples here use fictional families, institutions and dates for testing.

## Who owns the knowledge

| Owner | Track | Who can direct and read the branch | What survives |
|---|---|---|---|
| Family | Legacy | Any available adult member of that family | An heir in the same family can continue a project. A household head from a different family has no special access. |
| Faction | Institutional | Its current executive | A successful coup changes the director. The faction keeps its progress. |
| Subfaction | Institutional | Its own leader | A breakaway preserves the bloc’s work. The parent and the newly recognized ruler receive no copies. |

The actor must be alive, free, capable and at least 18. A service contract, administrative appointment or military command conveys no additional research rights. A single person holding several mandates can direct each owner separately. A branch without an eligible director keeps its progress.

A scenario activates the [v1 register](../src/Simulation.Core/ProgressionContracts.cs) at a turn boundary. Each owner chooses one compatible archetype at initialization. Several owners can choose the same design and receive identical rules, including historical and custom families. A family can also have a dedicated archetype. There is no ancestry multiplier. Changing an army’s allegiance never copies the owner’s studies to its new government.

## A study session

A registered `study.v1` order names the owner, node and expected owner revision. Schedule it for a day of the current three- or four-day turn. The year and age rules use the action date. The private report shows eligibility today.

1. Each owner has one session per turn. An unused session expires. A node costs 1 to 104 sessions. The cost is time, with no automatic treasury or food debit.
2. Every prerequisite must be active. The earliest year and any required facility must also be satisfied. The director can switch topics without losing partial study.
3. Resolution checks direction, capacity, prerequisites and revision again in daily event order. The first valid order uses the session. Other orders that lost eligibility cancel without spending a session.
4. Each successful order advances the revision and emits `research_advanced.v1`. The final session in a node grants its typed capabilities exactly once. It also satisfies one prerequisite for each dependent node. The event lists the owner, actor, node and newly granted IDs.

For example, the [bilingual river catalog](../tests/Game.Content.Tests/Fixtures/Progression/catalog.json) has two branches. A family can learn the ferry tradition and then choose between passing down river charts and managing tolls. Separately, a faction can study irrigation for two turns at a functioning office. Its subfaction must complete its own studies even if both use the same office.

## Capabilities and institutions

The catalog distinguishes technologies, institutions, buildings, policies, doctrines, perks, traditions, formations, units and equipment. Each grant has a type and an ID in that type’s namespace. Graph edges describe further research. The [loader](CONTENT_PIPELINE.md#progression-catalogs) checks the data before a scenario can select a branch.

Two building capabilities have immediate [construction](CONSTRUCTION.md) effects. When a faction’s branch teaches `building:works/irrigation` or `building:works/market_hall`, a new order for that building needs the faction’s active grant. This check applies to new projects throughout the faction. A family or bloc grant cannot substitute. Location suitability, authority and labor rules still apply. Projects already in the queue, repairs and types absent from the branch keep the prior rules. The county office can always be established under the existing civil rules. [SP-07B](RECRUITMENT.md#research-ownership) checks active grants for recruitment exceptions and mandatory type requirements. A forecast spends no resources and creates no unit.

Check the starting institutions when authoring a scenario. For example, a branch that requires working irrigation to learn irrigation construction needs an existing installation or a way to acquire one. Graph validation checks research cycles. It cannot guarantee access to every site in a campaign.

An institutional branch that requires facilities designates one participating construction locality. Its sponsor must control the seat without occupation. The facility must be operational, authorized and staffed, with effective acceptance of at least 300 per thousand. A commissioning facility must complete an operating close first. A bloc uses its parent’s institutions until revolt. Suppression restores the parent as sponsor. Recognition makes the breakaway government the sponsor.

Loss of the required institution suspends the grant and any completed descendants that depend on it. The [status](../src/Simulation.Core/ProgressionBranch.cs) gives the blocking node and missing facility. Reopening restores use without another study or unlock event. Unrelated nodes remain available. In the valley example, reducing acceptance to 250 disables irrigation, a downstream policy and its doctrine while the independent drill remains active.

## Information and saves

[ProgressionQuery](../src/Game.Application/ProgressionQuery.cs) checks the current controlled character and each mandate on every read. It returns an immutable `ProgressionView` with localized name keys, costs, progress, current usability and reasons. Prior reports retain their original values. Each owner caches prerequisite results against its own study progress, relevant operational facilities and year thresholds. The simulation stores no query cache.

[Schema 42](SIMULATION.md#save-behavior) captures the resolved graph, owner choices, study events and changes to director availability. Restoration replays studies together with changes of seat, appointment, construction and economic settlement. A delayed building order needs a possible issue date during its recorded revision and an active grant at execution. The first participating fiscal close covers the graph and earlier sessions. Later closes cover the intervening studies and authority changes. Family study can run before the first census.

## Verification

[SP-06E verification](evidence/SP-06E-EXACT-SHA-0deb2c1.md) passed at `0deb2c1` on local Apple Silicon and hosted macOS arm64 and Windows x64. The report covers replay, both package downloads and separate war and relationship timing overruns.

After locked restore, run the [decision](../tests/Simulation.Core.Tests/ProgressionDecisionTests.cs), [integration](../tests/Simulation.Core.Tests/ProgressionIntegrationTests.cs), [persistence](../tests/Simulation.Core.Tests/ProgressionSaveTests.cs), [content](../tests/Game.Content.Tests/ProgressionContentTests.cs), [query](../tests/Game.Application.Tests/ProgressionQueryTests.cs) and [performance](../tests/Game.Application.Tests/ProgressionPerformanceTests.cs) cases.

```bash
dotnet test ThreeKingdom.slnx -c Release --no-restore --filter FullyQualifiedName~Progression
dotnet test tests/Game.Application.Tests -c Release --no-restore --filter FullyQualifiedName~ProgressionPerformanceTests --logger 'console;verbosity=detailed'
```

The performance comparison uses 1,160 economic localities, 1,000 characters, 200 families, 20 factions, 20 subfactions and 20 offices. It compares opposite catalog, owner and order sequences, then checks the next suspension after load. Separate cases verify a chain of 1,024 nodes and 312 sessions spanning both diagnostic windows. Replay also checks a past director’s availability against recorded succession deaths. Dedicated player controls and the historical 191 research catalog remain future work.
