using static Simulation.Core.FacilityKind;
using static Simulation.Core.ResearchTrack;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ProgressionDecisionTests
{
    internal static readonly EntityId Academy = new("archetype:tests/academy");
    internal static readonly EntityId House = new("archetype:tests/house");
    internal static readonly EntityId Family = new("family:tests/river");
    internal static readonly EntityId Canal = new("research:tests/canal");
    internal static readonly Capability Permit = new(CapabilityKind.Building, ProgressionSystem.IrrigationPermit);
    internal static readonly ResearchNode Water = new(Canal, new("loc:tests/canal"), Academy,
        Institutional, 2, 191, CountyOffice, [], [Permit]);
    internal static readonly ResearchNode Drills = Node("drills", CapabilityKind.Formation);
    internal static readonly ResearchNode Heritage = Node("heritage", CapabilityKind.Tradition) with
        { Track = Legacy, ArchetypeId = House };

    internal static ResearchNode Node(string key, CapabilityKind kind, params EntityId[] prerequisites) =>
        new(new($"research:tests/{key}"), new($"loc:tests/{key}"), Academy, Institutional, 1, 191, null,
            prerequisites, [new(kind, new($"{kind.ToString().ToLowerInvariant()}:tests/{key}"))]);

    internal static CampaignSimulation Open(WorldSnapshot snapshot, ResearchNode[] nodes, params ResearchOwner[] owners) =>
        new(WorldState.Restore(snapshot with
        {
            Progression = ProgressionWorldSnapshot.Open(snapshot.Calendar, new(1, nodes), owners),
        }));

    internal static CampaignSimulation Create()
    {
        var sim = Works.Create(true, true, CountyOffice);
        Econ.Close(sim);
        return Open(sim.World.CaptureSnapshot(), [Water], new ResearchOwner(War.A, Academy, Pop.L1));
    }

    internal static OwnerProgress At(CampaignSimulation sim, EntityId owner) =>
        Assert.IsType<OwnerProgress>(sim.World.Progression.GetOwner(owner));

    internal static ResearchStatus Status(CampaignSimulation sim, EntityId owner, EntityId node) =>
        Assert.Single(At(sim, owner).Nodes, s => s.Node.NodeId == node);

    internal static CampaignCommand Request(CampaignSimulation sim, EntityId owner, EntityId actor, EntityId node,
        string tag = "study") => CampaignCommand.Create(
            new($"command:research/{owner.Value.Replace(':', '/')}/{tag}/{sim.World.Calendar.TurnIndex}"),
            actor, sim.World.Calendar.Date, new StudyCommandPayload(owner, node, At(sim, owner).Revision));

    internal static CampaignCommand Order(CampaignSimulation sim, string tag = "study") =>
        Request(sim, War.A, War.RulerA, Canal, tag);

    internal static ResearchAdvancedEventPayload Study(CampaignSimulation sim, string tag = "study") =>
        Advance(sim, Order(sim, tag));

    internal static ResearchAdvancedEventPayload Advance(CampaignSimulation sim, CampaignCommand order)
    {
        var turn = sim.World.Calendar.TurnIndex;
        War.Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        var result = Assert.IsType<ResearchAdvancedEventPayload>(item.Payload);
        Assert.Equal(ProgressionSystem.CommandType, order.CommandType);
        Assert.Equal(ProgressionSystem.EventType, item.EventType);
        Assert.Equal(ProgressionSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        Assert.Equal(ProgressionSystem.Version, result.ContractVersion);
        Assert.Equal(order.CommandId, result.CommandId);
        Assert.Equal(order.IssuingActor, result.ActorId);
        Assert.Equal(order.IssuedDate, result.Date);
        Assert.Equal(order.Priority, result.Priority);
        Assert.Equal(turn, result.TurnIndex);
        Assert.Equal(order.Payload, result.Request);
        Assert.Equal(result.Request.ExpectedRevision + 1, result.Revision);
        var owner = At(sim, result.Request.OwnerId);
        Assert.Equal(result.Revision, owner.Revision);
        Assert.Equal(turn, owner.LastStudyTurn);
        var status = Status(sim, result.Request.OwnerId, result.Request.NodeId);
        Assert.Equal(result.Sessions, status.Sessions);
        Assert.Equal(result.Completed, status.Completed);
        if (result.Completed) Assert.Equal(status.Node.Unlocks.ToArray(), result.Unlocked.ToArray());
        else Assert.Empty(result.Unlocked);
        return result;
    }

    internal static CampaignSimulation Replay(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var restored = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(restored.World.CaptureSnapshot()));
        return restored;
    }

    [Fact]
    public void EmptyWorldHasNoImplicitKnowledgeOrResearchAuthority()
    {
        var sim = War.Initial();
        var query = sim.World.Progression;
        Assert.Empty(sim.World.CaptureSnapshot().Progression.Owners);
        Assert.Null(query.GetOwner(War.A));
        Assert.False(query.CanDirect(War.A, War.RulerA));
        Assert.False(query.HasCapability(War.A, Permit));
        Assert.False(sim.Submit(Order(Create())).IsValid);
    }

    [Fact]
    public void CatalogRejectsInvalidIdsTermsAndGrantsBeforeOpening()
    {
        var alternative = Node("altered", CapabilityKind.Perk);
        ResearchNode[] faults =
        [
            null!, Water with { NodeId = default }, Water with { NodeId = Permit.Id },
            Water with { NameKey = Canal }, Water with { ArchetypeId = Canal },
            Water with { Track = (ResearchTrack)99 }, Water with { SessionsRequired = 0 },
            Water with { SessionsRequired = 105 }, Water with { EarliestYear = 0 },
            Water with { EarliestYear = 10_000 }, Water with { RequiredFacility = (FacilityKind)99 },
            Heritage with { RequiredFacility = CountyOffice }, Water with { Prerequisites = null! },
            Water with { Unlocks = null! }, Water with { Unlocks = [] }, Water with { Unlocks = [null!] },
            Water with { Unlocks = [Permit, Permit] }, Water with { Unlocks = [Permit with { Id = default }] },
            Water with { Unlocks = [Permit with { Kind = (CapabilityKind)99 }] },
            Water with { Unlocks = [Permit with { Kind = CapabilityKind.Policy }] },
        ];
        foreach (var node in faults)
            Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(1, [node]).Validate());
        Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(2, [Water]).Validate());
        Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(1, null!).Validate());
        Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(1, []).Validate());
        new ProgressionCatalog(1, [alternative with { SessionsRequired = 104, EarliestYear = 9_999 }]).Validate();
    }

    [Fact]
    public void PrerequisitesAreAcyclicAndScopedToOneArchetype()
    {
        var market = Node("market", CapabilityKind.Institution, Canal);
        var bank = Node("bank", CapabilityKind.Policy, market.NodeId);
        ResearchNode[][] invalid =
        [
            [Water, Water], [Water, market with { Unlocks = Water.Unlocks }],
            [Water, market with { Prerequisites = [Canal, Canal] }], [market], [Water with { Prerequisites = [Canal] }],
            [Water with { Prerequisites = [bank.NodeId] }, market, bank],
            [Water, market with { ArchetypeId = new("archetype:tests/other") }],
            [Water, Heritage with { ArchetypeId = Academy }],
            [Water, Heritage with { Prerequisites = [Canal] }],
        ];
        foreach (var nodes in invalid)
            Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(1, nodes).Validate());
        new ProgressionCatalog(1, [bank, Heritage, market, Water]).Validate();
    }

    [Fact]
    public void DeepValidChainHasABoundAndReversingInputDoesNotChangeIt()
    {
        ResearchNode[] chain = Enumerable.Range(0, 1025).Select(i =>
            Node($"rank{i}", CapabilityKind.Doctrine, i == 0 ? [] : [new($"research:tests/rank{i - 1}")])).ToArray();
        Assert.Throws<SimulationValidationException>(() => new ProgressionCatalog(1, chain).Validate());
        var start = War.Initial().World.CaptureSnapshot();
        var sim = Open(start, chain[..1024].Reverse().ToArray(), new ResearchOwner(War.A, Academy));
        Assert.Equal(1024, At(sim, War.A).Nodes.Count);
        Assert.Equal(ResearchBlock.Prerequisite, Status(sim, War.A, chain[1023].NodeId).Block);
        Assert.Equal(ResearchBlock.None, Status(sim, War.A, chain[0].NodeId).Block);
        var forward = Open(start, chain[..1024], new ResearchOwner(War.A, Academy));
        Assert.Equal(SimulationChecksum.Compute(forward.World.CaptureSnapshot()),
            SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void EachOwnerMustExistAndChooseOneCompatibleArchetypeAndSite()
    {
        var start = Works.Create(true, true, CountyOffice).World.CaptureSnapshot();
        var owner = new ResearchOwner(War.A, Academy, Pop.L1);
        ResearchOwner[][] invalid =
        [
            [], [null!], [owner, owner], [owner with { OwnerId = default }],
            [owner with { OwnerId = new("family:tests/missing"), ArchetypeId = House, LocalityId = null }],
            [owner with { OwnerId = new("faction:tests/missing") }],
            [owner with { OwnerId = new("subfaction:tests/missing") }], [owner with { OwnerId = War.RulerA }],
            [owner with { ArchetypeId = new("archetype:tests/missing") }],
            [owner with { ArchetypeId = House, LocalityId = null }], [owner with { LocalityId = Pop.L2 }],
            [owner with { LocalityId = null }],
        ];
        foreach (var owners in invalid)
            Assert.Throws<SimulationValidationException>(() => Open(start, [Water, Heritage], owners));
        Assert.Throws<SimulationValidationException>(() => Open(start, [Drills], owner));
    }

    [Fact]
    public void GraphInputsAreCopiedAndUnrelatedOwnersKeepTheirCachedSummaries()
    {
        var initial = War.Initial().World.CaptureSnapshot();
        var grant = Assert.Single(Drills.Unlocks);
        Capability[] grants = [grant];
        EntityId[] requirements = [Drills.NodeId];
        var line = Node("line", CapabilityKind.Unit) with { Prerequisites = requirements };
        ResearchNode[] nodes = [line, Drills with { Unlocks = grants }];
        ResearchOwner[] owners = [new(War.A, Academy), new(War.B, Academy)];
        var sim = Open(initial, nodes, owners);
        var previous = At(sim, War.A);
        var other = At(sim, War.B);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        owners[0] = owners[1];
        grants[0] = Permit;
        requirements[0] = Canal;
        nodes[1] = Water;
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Same(previous, At(sim, War.A));
        Assert.Equal(ResearchBlock.Prerequisite, Status(sim, War.A, line.NodeId).Block);
        Assert.False(sim.Submit(Request(sim, War.A, War.RulerA, line.NodeId)).IsValid);
        Advance(sim, Request(sim, War.A, War.RulerA, Drills.NodeId));
        Assert.NotSame(previous, At(sim, War.A));
        Assert.Same(other, At(sim, War.B));
        Assert.All(previous.Nodes, status => Assert.Equal(0, status.Sessions));
        Assert.True(sim.World.Progression.HasCapability(War.A, grant));
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
        Assert.False(sim.World.Progression.HasCapability(War.B, grant));
        Assert.Equal(ResearchBlock.None, Status(sim, War.A, line.NodeId).Block);
        Replay(sim);
    }

    [Fact]
    public void MalformedUnauthorizedAndFutureRequestsCannotOccupyTheTurn()
    {
        var sim = Create();
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var order = Order(sim);
        var r = Assert.IsType<StudyCommandPayload>(order.Payload);
        CampaignCommand[] invalid =
        [
            order with { IssuingActor = War.RulerB }, order with { IssuingActor = War.CommanderA },
            order with { IssuingActor = default }, order with { Phase = ResolutionPhase.BackgroundCommit },
            order with { Phase = ResolutionPhase.Economy }, order with { IssuedDate = sim.World.Calendar.NextTurn().Date },
            order with { Payload = r with { OwnerId = default } }, order with { Payload = r with { NodeId = default } },
            order with { Payload = r with { OwnerId = War.B } }, order with { Payload = r with { NodeId = Heritage.NodeId } },
            order with { Payload = r with { ExpectedRevision = -1 } }, order with { Payload = r with { ExpectedRevision = 1 } },
        ];
        foreach (var bad in invalid) Assert.False(sim.Submit(bad).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Study(sim);
        Assert.False(sim.Submit(order with { IssuedDate = sim.World.Calendar.Date, CommandId = new("command:tests/stale") }).IsValid);
        Assert.False(sim.Submit(Order(sim) with { CommandId = order.CommandId }).IsValid);
    }

    [Fact]
    public void CompetingOrdersAcrossDifferentDaysUseOneSessionPerOwnerInEitherInputOrder()
    {
        SimulationChecksum Run(bool reverse)
        {
            var sim = Create();
            var first = Order(sim, "first") with { IssuedDate = sim.World.Calendar.Date.AddDays(1) };
            var late = Order(sim, "late") with { IssuedDate = sim.World.Calendar.CurrentTurnDays().Last(), Priority = -10 };
            Econ.Close(sim, reverse ? [late, first] : [first, late]);
            var advanced = Assert.Single(sim.RecentEvents, e => e.CausalId == first.CommandId);
            Assert.Equal(first.IssuedDate, advanced.ResolutionDate);
            Assert.False(Assert.IsType<ResearchAdvancedEventPayload>(advanced.Payload).Completed);
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == late.CommandId).Payload);
            Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
            var replay = Replay(sim);
            Assert.Equal(1, Status(replay, War.A, Canal).Sessions);
            var learned = Study(replay);
            Assert.Equal(Permit, Assert.Single(learned.Unlocked));
            Assert.False(replay.Submit(Order(replay)).IsValid);
            return SimulationChecksum.Compute(Replay(replay).World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void ABranchRequiresEveryParentAndGrantsEachTypedCapabilityExactlyOnce()
    {
        Capability[] all = Enum.GetValues<CapabilityKind>().Select(kind =>
            new Capability(kind, new($"{kind.ToString().ToLowerInvariant()}:tests/grant"))).ToArray();
        Assert.Equal(10, all.Length);
        var manual = Node("manual", CapabilityKind.Technology);
        var combined = Node("combined", CapabilityKind.Doctrine, Drills.NodeId, manual.NodeId) with { Unlocks = all };
        SimulationChecksum Run(bool reverse)
        {
            var sim = Open(War.Initial().World.CaptureSnapshot(), [manual, Drills,
                reverse ? combined with { Unlocks = all.Reverse().ToArray(),
                    Prerequisites = combined.Prerequisites.Reverse().ToArray() } : combined], new ResearchOwner(War.A, Academy));
            CampaignCommand Read(ResearchNode n) => Request(sim, War.A, War.RulerA, n.NodeId);
            Advance(sim, Read(Drills));
            var waiting = Status(sim, War.A, combined.NodeId);
            Assert.Equal(ResearchBlock.Prerequisite, waiting.Block);
            Assert.Equal(manual.NodeId, waiting.BlockingNodeId);
            Assert.False(sim.Submit(Read(combined)).IsValid);
            Advance(sim, Read(manual));
            Assert.All(all, c => Assert.False(sim.World.Progression.HasCapability(War.A, c)));
            var learned = Advance(sim, Read(combined));
            Assert.Equal(all.Length, learned.Unlocked.Count);
            Assert.All(all, c => Assert.True(sim.World.Progression.HasCapability(War.A, c)));
            Assert.False(sim.World.Progression.HasCapability(War.A, all[0] with { Kind = CapabilityKind.Policy }));
            Assert.False(sim.Submit(Read(combined)).IsValid);
            return SimulationChecksum.Compute(Replay(sim).World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void CalendarGateOpensWhenTheRequiredYearBegins()
    {
        var initial = War.Initial().World.CaptureSnapshot();
        var start = initial with { Calendar = new(new(191, 12, 30), 0) };
        var future = Drills with { EarliestYear = 192 };
        var sim = Open(start, [future], new ResearchOwner(War.A, Academy));
        var previous = At(sim, War.A);
        Assert.Equal(ResearchBlock.TooEarly, Assert.Single(previous.Nodes).Block);
        Assert.False(sim.Submit(Request(sim, War.A, War.RulerA, future.NodeId)).IsValid);
        sim.ResolveTurn();
        Assert.NotSame(previous, At(sim, War.A));
        Assert.Equal(ResearchBlock.None, Status(sim, War.A, future.NodeId).Block);
        Assert.True(Advance(sim, Request(sim, War.A, War.RulerA, future.NodeId)).Completed);
        Replay(sim);
    }

    [Fact]
    public void ForgedResultAndBackgroundProposalsCannotAwardASecondSession()
    {
        var sim = Create();
        Study(sim);
        var before = sim.World.CaptureSnapshot();
        var completed = Study(sim);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == completed.CommandId);
        var replay = WorldState.Restore(before);
        foreach (var altered in new[]
        {
            item with { Priority = -1 }, item with { CausalId = null }, item with { AffectedIds = [] },
            item with { Payload = completed with { TurnIndex = completed.TurnIndex - 1 } },
            item with { Payload = completed with { Sessions = 1 } },
            item with { Payload = completed with { Completed = false } },
            item with { Payload = completed with { Revision = completed.Revision + 1 } },
            item with { Payload = completed with { Unlocked = [] } },
            item with { Payload = completed with { Unlocked = Drills.Unlocks } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(altered));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        var target = new CampaignSimulation(replay);
        Assert.Throws<SimulationValidationException>(() => target.ResolveTurn([item with { Phase = ResolutionPhase.BackgroundCommit }]));
        Assert.Empty(target.RecentEvents);
        replay.Apply(item);
        Assert.True(replay.Progression.HasCapability(War.A, Permit));
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
    }
}
