using static Simulation.Core.PopulationAction;
using static Simulation.Core.Tests.PopulationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class PopulationIntegrationTests
{
    private static WorldSnapshot AtSeat(WorldSnapshot initial, EntityId stop, Func<LocationState, LocationState> change)
    {
        var map = initial.Geography;
        return initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == stop ? change(l) : l).ToArray(),
            },
        };
    }

    private static void CheckRestore(CampaignSimulation sim)
    {
        var before = sim.World.CaptureSnapshot();
        var restored = WorldState.Restore(before);
        Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(restored.CaptureSnapshot()));
        foreach (var id in sim.World.Population.GetLocalityIds())
        {
            var expected = At(sim, id);
            var actual = restored.Population.GetLocality(id)!;
            Assert.Equal(expected.Groups.ToArray(), actual.Groups.ToArray());
            Assert.Equal(expected, actual with { Groups = expected.Groups });
        }
    }

    [Theory]
    [InlineData("blockade")]
    [InlineData("controlled")]
    [InlineData("disrupted")]
    [InlineData("seasonal")]
    [InlineData("horse")]
    public void AdjacentCountiesNeedAPermittedAndOpenWalkingRoute(string obstacle)
    {
        var initial = Domestic();
        var map = initial.Geography;
        var edge = map.Graph.Routes.Single(r => r.Id == Map.RoadAb);
        var state = map.Routes.Single(r => r.RouteId == Map.RoadAb);
        switch (obstacle)
        {
            case "blockade": state = state with { ControlState = RouteControlState.Blockaded, ControllerId = War.B }; break;
            case "controlled": state = state with { ControlState = RouteControlState.Controlled, ControllerId = War.B }; break;
            case "disrupted": state = state with { DisruptionPermille = 1_000 }; break;
            case "seasonal": edge = edge with { Modifiers = [new(map.Season, null, 1_000, 1_000, true)] }; break;
            case "horse": edge = edge with { PermittedModes = [TransportMode.Horse] }; break;
        }
        var sim = Open(initial with
        {
            Geography = map with
            {
                Graph = map.Graph with { Routes = map.Graph.Routes.Select(r => r.Id == edge.Id ? edge : r).ToArray() },
                Routes = map.Routes.Select(r => r.RouteId == state.RouteId ? state : r).ToArray(),
            },
        });
        Assert.False(sim.Submit(Order(sim, Migration())).IsValid);
        Assert.False(sim.Submit(Order(sim, Migration() with { Action = Evacuate })).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
    }

    [Fact]
    public void ATransitPermitRespectsEffectiveCapacityInPeopleAndRefreshesOnALaterDay()
    {
        var initial = Domestic();
        var map = initial.Geography;
        var sim = Open(initial with
        {
            Geography = map with
            {
                Graph = map.Graph with
                {
                    Routes = map.Graph.Routes.Select(r => r.Id == Map.RoadAb ? r with { Capacity = 20 } : r).ToArray(),
                },
                Routes = map.Routes.Select(r => r.RouteId == Map.RoadAb ? r with
                {
                    ControlState = RouteControlState.Controlled, ControllerId = War.B,
                    PermittedFactionIds = [War.A], DisruptionPermille = 500,
                } : r).ToArray(),
            },
        });
        Assert.False(sim.Submit(Order(sim, Migration(3))).IsValid);
        var first = Execute(sim, Migration(2));
        Assert.Equal(10, first.People);
        var second = Execute(sim, Migration(2) with { ExpectedRevision = 1, DestinationRevision = 1 });
        Assert.Equal(10, second.People);
        Assert.Equal(80, At(sim, L1).People);
        CheckRestore(sim);
    }

    [Fact]
    public void TwoStopsInOneCountyShareOneCountButOnlyTheDesignatedSeatCanSendResidents()
    {
        var initial = Domestic();
        var map = initial.Geography;
        var sim = Open(initial with
        {
            Geography = map with
            {
                Graph = map.Graph with
                {
                    Stops = map.Graph.Stops.Select(s => s.Id == Map.C ? s with { LocalityId = L1 } : s).ToArray(),
                },
            },
        });
        Assert.False(sim.Submit(Order(sim, Migration() with { RouteId = Map.RoadBc })).IsValid);
        Assert.False(sim.Submit(Order(sim, Migration() with { RouteId = Map.SeasonalAc, DestinationId = L1 })).IsValid);
        Execute(sim, Migration());
        var geography = sim.World.Geography;
        foreach (var observer in new[] { War.A, War.B })
        {
            var presentation = geography.GetCampaignMapPresentation(observer);
            Assert.Equal(90, presentation.Locations.Single(l => l.StopId == Map.A).Population);
            Assert.Equal(90, presentation.Locations.Single(l => l.StopId == Map.C).Population);
            Assert.Equal(50, presentation.Locations.Single(l => l.StopId == Map.B).Population);
            Assert.Equal(90, geography.GetContext(Map.A, observer).Population);
        }
        Assert.Equal(140, sim.World.Population.GetLocalityIds().Sum(id => At(sim, id).People));
        Assert.Null(geography.GetCampaignMapPresentation(War.C).Locations.Single(l => l.StopId == Map.A).Population);
        // Context has a non-null authored count. No runtime count may cross the visibility threshold.
        Assert.Equal(100, geography.GetContext(Map.A, War.C).Population);
        Assert.Equal(100, geography.Graph.Definition.Localities.Single(l => l.Id == L1).Population);
    }

    [Theory]
    [InlineData("control")]
    [InlineData("custody")]
    [InlineData("death")]
    public void AQueuedOrderIsCancelledIfControlOrTheExecutiveIsLost(string change)
    {
        var sim = Create();
        var movement = Order(sim, Migration());
        War.Submit(sim, movement);
        var actor = change == "control" ? sim.World.Entities.Single().Id : CharacterConditionSystem.AuthoritativeActorId;
        ICampaignCommandPayload payload = change == "control"
            ? new ChangeControlCommandPayload(Map.B, War.B, War.Gatekeeper(War.B), 500, [], false)
            : new CharacterConditionActionCommandPayload(change == "death"
                ? new ResolveCharacterDeathAction(War.RulerA, CharacterConditionState.Default)
                : new EnterCharacterCustodyAction(War.RulerA, CharacterConditionState.Default,
                    CharacterCustodyStatus.Captive, War.RulerB));
        War.Submit(sim, CampaignCommand.Create(new("command:population/disrupt"), actor, sim.World.Calendar.Date,
            payload, priority: -1));
        var cancelled = Assert.Single(sim.ResolveTurn(), e => e.CausalId == movement.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Empty(sim.World.CaptureSnapshot().Population.Movements);
        Assert.Equal(100, At(sim, L1).People);
        Assert.Equal(40, At(sim, L2).People);
        Assert.False(sim.Submit(Order(sim, Migration())).IsValid);
        CheckRestore(sim);
    }

    [Fact]
    public void ASuccessfulCoupReassignsCivilianAuthorityWithoutMovingThePopulation()
    {
        var original = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var sim = Open(AtSeat(original, Map.B, l => l with { Occupied = false }));
        var order = Order(sim, Migration());
        War.Submit(sim, order);
        Crisis.Submit(sim, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch, priority: -1));
        var cancelled = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Equal(Crisis.Leader, sim.World.Crises.GetCourtExecutive(War.A));
        Assert.Equal(100, At(sim, L1).People);
        Assert.False(sim.Submit(Order(sim, Migration())).IsValid);
        War.Submit(sim, Order(sim, Migration()) with { IssuingActor = Crisis.Leader });
        Assert.IsType<PopulationMovedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(90, At(sim, L1).People);
        CheckRestore(sim);
    }

    [Fact]
    public void OccupationPermitsEvacuationButCannotConvertEliteHouseholdsOrAuthorizeSettlement()
    {
        var sim = Open(War.Initial().World.CaptureSnapshot(),
            new(GroupB, new("culture:test/river"), 9, 1, 4, 2, 1, 1));
        var original = At(sim, L2);
        Assert.False(sim.Submit(Order(sim, Migration())).IsValid);
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        War.Decide(sim, War.A, WarAction.Resolve);
        var occupied = sim.World.Geography.Locations.Single(l => l.StopId == Map.B);
        Assert.True(occupied.Occupied);
        Assert.Equal(War.A, occupied.ControllerId);
        Assert.Equal(500, occupied.LocalAcceptance);
        Assert.Equal(War.Gatekeeper(War.B), occupied.LegalAppointeeId);
        Assert.Equal(original.People, At(sim, L2).People);
        Assert.Equal(10, At(sim, L2).LocalElites);
        Assert.Equal(4, At(sim, L2).Refugees);
        Assert.Equal(original.Groups.ToArray(), At(sim, L2).Groups.ToArray());
        Assert.True(At(sim, L2).PublicOrder < original.PublicOrder);
        Assert.False(sim.Submit(Order(sim, Migration())).IsValid);
        Assert.False(sim.Submit(Order(sim, Migration() with { Action = Evacuate })).IsValid);
        Assert.False(sim.Submit(Order(sim, new(Settle, War.A, L2, GroupB, 1, original.Revision))).IsValid);
        var depart = new PopulationCommandPayload(Migrate, War.A, L2, GroupB, 2, original.Revision, L1, 0, Map.RoadAb);
        Assert.False(sim.Submit(Order(sim, depart)).IsValid);
        Execute(sim, depart with { Action = Evacuate });
        Assert.Equal(8, At(sim, L1).Refugees);
        Assert.Equal(32, At(sim, L2).People);
        War.Decide(sim, War.A, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        War.Decide(sim, War.B, WarAction.AcceptPeace);
        Assert.Equal(War.B, sim.World.Geography.ControllerAt(Map.B));
        Assert.Equal(8, At(sim, L1).Refugees);
        Assert.Equal(32, At(sim, L2).People);
        CheckRestore(sim);
    }

    [Theory]
    [InlineData(399, 1_000, false)]
    [InlineData(400, 9, false)]
    [InlineData(400, 10, true)]
    public void SettlementNeedsBothLocalConsentAndOneUnitOfStoresPerPerson(int acceptance, int stores, bool allowed)
    {
        var sim = Open(AtSeat(Domestic(), Map.B, l => l with { Stores = stores, LocalAcceptance = acceptance }));
        Execute(sim, Migration() with { Action = Evacuate });
        var register = new PopulationCommandPayload(Settle, War.A, L2, Group, 2, 1);
        var before = At(sim, L2);
        if (allowed)
        {
            Execute(sim, register);
            Assert.Equal(0, At(sim, L2).Refugees);
            Assert.Equal(0, sim.World.Geography.StoresAt(Map.B));
        }
        else
        {
            Assert.False(sim.Submit(Order(sim, register)).IsValid);
            Assert.Equal(10, At(sim, L2).Refugees);
            Assert.Equal(stores, sim.World.Geography.StoresAt(Map.B));
        }
        Assert.Equal(before.People, At(sim, L2).People);
        CheckRestore(sim);
    }

    private static CampaignCommand Supply(CampaignSimulation sim, EntityId from, EntityId to, long amount) =>
        CampaignCommand.Create(new("command:population/transport"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, from, to, [Map.RoadAb], TransportMode.Foot, amount),
            priority: -1);

    [Fact]
    public void AClosedCircuitCannotSendSuppliesBackToItsOrigin()
    {
        var sim = Create();
        var order = Supply(sim, Map.A, Map.A, 100);
        var loop = (SupplyOrderPayload)order.Payload;
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.False(sim.Submit(order with
        {
            Payload = loop with { RouteIds = [Map.RoadAb, Map.RoadBc, Map.SeasonalAc] },
        }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData("production")]
    [InlineData("control")]
    [InlineData("supply")]
    public void ForgedBackgroundChangesAreRejectedBeforeConsumingPendingOrders(string kind)
    {
        var sim = Create();
        War.Submit(sim, Order(sim, Migration()));
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        ICampaignEventPayload payload = kind switch
        {
            "production" => new SupplyProducedEventPayload(Map.A, 100),
            "control" => new ControlChangedEventPayload(Map.A, War.B, War.C, null, 500, [], true),
            "supply" => new SupplyTransferredEventPayload(War.A, Map.A, Map.B, [Map.RoadBc],
                TransportMode.Foot, 1, 100, 1_000),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        EntityId[] affected = kind == "supply" ? [Map.RoadBc, Map.A, Map.B] : [Map.A];
        var forged = new CampaignEvent(ContractVersions.CampaignEvent, new("event:population/forged"), null,
            sim.World.Calendar.Date, ResolutionPhase.BackgroundCommit, 0, affected, payload);
        Assert.Throws<SimulationValidationException>(() => sim.ResolveTurn([forged]));
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Empty(sim.RecentEvents);
        Assert.IsType<PopulationMovedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        CheckRestore(sim);
    }

    [Fact]
    public void SettlementCannotSpendStoresAlreadySentToAnotherDepotThatMorning()
    {
        var sim = Create();
        Execute(sim, Migration() with { Action = Evacuate });
        var proposal = Order(sim, new(Settle, War.A, L2, Group, 2, 1));
        War.Submit(sim, proposal);
        War.Submit(sim, Supply(sim, Map.B, Map.A, 995));
        var cancelled = Assert.Single(sim.ResolveTurn(), e => e.CausalId == proposal.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Equal(5, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(10_995, sim.World.Geography.StoresAt(Map.A));
        Assert.Equal(10, At(sim, L2).Refugees);
        Assert.Equal(100, At(sim, L2).FoodSecurity);
        CheckRestore(sim);
    }

    [Fact]
    public void ThreeAndFourDayTurnsPreserveProductionAfterSupplyAndRegistration()
    {
        var initial = AtSeat(Domestic(), Map.A, l => l with { DailyProduction = 2 });
        var sim = Open(AtSeat(initial, Map.B, l => l with { DailyProduction = 3 }));
        var start = sim.World.Calendar.Date;
        War.Submit(sim, Supply(sim, Map.A, Map.B, 20));
        Execute(sim, Migration() with { Action = Evacuate });
        Assert.Equal(1_029, sim.World.Geography.StoresAt(Map.B));
        CheckRestore(sim);
        Execute(sim, new(Settle, War.A, L2, Group, 2, 1));
        Assert.Equal(start.AddDays(7), sim.World.Calendar.Date);
        Assert.Equal(9_994, sim.World.Geography.StoresAt(Map.A));
        Assert.Equal(1_031, sim.World.Geography.StoresAt(Map.B));
        CheckRestore(sim);
    }
}
