using static Simulation.Core.PopulationAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class PopulationDecisionTests
{
    internal static readonly EntityId L1 = new("locality:test/a");
    internal static readonly EntityId L2 = new("locality:test/b");
    internal static readonly EntityId Group = new("population:test/valley");
    internal static readonly EntityId GroupB = new("population:test/port");
    private static readonly PopulationGroup Valley = new(Group, new("culture:test/han"), 20, 0, 5, 3, 2, 1);
    private static readonly PopulationGroup Port = new(GroupB, new("culture:test/river"), 10, 0, 4, 2, 1, 1);

    internal static CampaignSimulation Create() => Open(Domestic());

    internal static WorldSnapshot Domestic()
    {
        var initial = War.Initial().World.CaptureSnapshot();
        var map = initial.Geography;
        return initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == Map.B ? l with { ControllerId = War.A } : l).ToArray(),
            },
        };
    }

    internal static CampaignSimulation Open(WorldSnapshot initial, PopulationGroup? port = null)
    {
        PopulationSeat Seat(EntityId id) => PopulationSeat.From(initial.Geography.Locations.Single(l => l.StopId == id));
        return new(WorldState.Restore(initial with
        {
            Population = PopulationWorldSnapshot.Open(initial.Calendar.Date,
            [
                new(L1, Seat(Map.A), 800, 800, [Valley]),
                new(L2, Seat(Map.B), 800, 800, [port ?? Port]),
            ]),
        }));
    }

    internal static LocalityPopulation At(CampaignSimulation sim, EntityId id) =>
        Assert.IsType<LocalityPopulation>(sim.World.Population.GetLocality(id));

    internal static PopulationCommandPayload Migration(long households = 2) =>
        new(Migrate, War.A, L1, Group, households, 0, L2, 0, Map.RoadAb);

    internal static CampaignCommand Order(CampaignSimulation sim, PopulationCommandPayload request,
        string tag = "move", int priority = 0) =>
        CampaignCommand.Create(new($"command:population/{tag}/{sim.World.Calendar.TurnIndex}"), War.RulerA,
            sim.World.Calendar.Date, request, priority: priority);

    internal static PopulationMovedEventPayload Execute(CampaignSimulation sim, PopulationCommandPayload request)
    {
        var command = Order(sim, request);
        War.Submit(sim, command);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == command.CommandId);
        var move = Assert.IsType<PopulationMovedEventPayload>(item.Payload);
        Assert.Equal(PopulationSystem.EventId(command.IssuedDate, command.CommandId), item.EventId);
        Assert.Equal(PopulationSystem.Version, move.ContractVersion);
        Assert.Equal(command.CommandId, move.CommandId);
        Assert.Equal(command.IssuingActor, move.ActorId);
        Assert.Equal(request, move.Request);
        return move;
    }

    [Fact]
    public void ALineageCanSplitAndReuniteWithoutChangingTheCultureOrCountingSkillsAsExtraPeople()
    {
        var sim = Create();
        Assert.Equal(new[] { L1, L2 }, sim.World.Population.GetLocalityIds());
        Assert.Null(sim.World.Population.GetLocality(new("locality:test/c")));
        var opening = At(sim, L1);
        Assert.Equal(0, opening.Revision);
        Assert.Equal(100, opening.People);
        Assert.Equal(60, opening.MilitaryAge);
        Assert.Equal(40, opening.SkilledLabor);
        Assert.Equal(20, opening.LocalElites);

        var moved = Execute(sim, Migration(7));
        Assert.Equal(35, moved.People);
        Assert.Equal(0, moved.StoresSpent);
        var from = At(sim, L1);
        var to = At(sim, L2);
        Assert.Equal(1, from.Revision);
        Assert.Equal(1, to.Revision);
        Assert.Equal(65, from.People);
        Assert.Equal(75, to.People);
        Assert.Equal(13, from.RegisteredHouseholds);
        Assert.Equal(17, to.RegisteredHouseholds);
        Assert.Equal(0, to.Refugees);
        Assert.Equal(80, from.MilitaryAge + to.MilitaryAge);
        Assert.Equal(50, from.SkilledLabor + to.SkilledLabor);
        Assert.Equal(30, from.LocalElites + to.LocalElites);
        Assert.Equal(Valley with { RegisteredHouseholds = 7 }, Assert.Single(to.Groups, g => g.GroupId == Group));
        Assert.Contains(Port, to.Groups);
        Assert.Equal(Valley, Assert.Single(opening.Groups));

        Execute(sim, new(Migrate, War.A, L2, Group, 7, 1, L1, 1, Map.RoadAb));
        Assert.Equal(Valley, Assert.Single(At(sim, L1).Groups));
        Assert.Equal(Port, Assert.Single(At(sim, L2).Groups));
        Assert.Equal(2, At(sim, L2).Revision);
    }

    [Fact]
    public void EmptyRegistersCanReceiveAnEntireGroupAndReturnItWithoutAllocatingANewIdentity()
    {
        var initial = Create().World.CaptureSnapshot();
        var rows = initial.Population.Registers.Select(r => r.LocalityId == L2 ? r with { Groups = [] } : r).ToArray();
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Population = PopulationWorldSnapshot.Open(initial.Calendar.Date, rows),
        }));
        Assert.Empty(At(sim, L2).Groups);
        Execute(sim, Migration(20));
        Assert.Equal(0, At(sim, L1).People);
        Assert.Empty(At(sim, L1).Groups);
        Assert.Equal(Valley, Assert.Single(At(sim, L2).Groups));
        Execute(sim, new(Migrate, War.A, L2, Group, 20, 1, L1, 1, Map.RoadAb));
        Assert.Equal(Valley, Assert.Single(At(sim, L1).Groups));
        Assert.Equal(0, At(sim, L2).People);
    }

    [Fact]
    public void EvacuationAndPartialSettlementConserveResidentsAndChargeOnlyNewRegistrations()
    {
        var sim = Create();
        Execute(sim, Migration(6) with { Action = Evacuate });
        var shelter = At(sim, L2);
        Assert.True(shelter.Health < 800);
        Assert.True(shelter.PublicOrder < 500);
        Assert.Equal(10, shelter.RegisteredHouseholds);
        Assert.Equal(6, shelter.RefugeeHouseholds);
        Assert.Equal(30, shelter.Refugees);
        Assert.Equal(70, shelter.People);
        Assert.Equal(70, At(sim, L1).People);
        Assert.Equal(1_000, sim.World.Geography.StoresAt(Map.B));

        var registration = new PopulationCommandPayload(Settle, War.A, L2, Group, 4, 1);
        var result = Execute(sim, registration);
        Assert.Equal(20, result.People);
        Assert.Equal(20, result.StoresSpent);
        var after = At(sim, L2);
        Assert.Equal(14, after.RegisteredHouseholds);
        Assert.Equal(2, after.RefugeeHouseholds);
        Assert.Equal(10, after.Refugees);
        Assert.Equal(shelter.People, after.People);
        Assert.Equal(shelter.MilitaryAge, after.MilitaryAge);
        Assert.Equal(shelter.SkilledLabor, after.SkilledLabor);
        Assert.Equal(shelter.LocalElites, after.LocalElites);
        Assert.True(after.Health > shelter.Health);
        Assert.True(after.PublicOrder > shelter.PublicOrder);
        Assert.Equal(2, after.Revision);
        Assert.Equal(1, At(sim, L1).Revision);
        Assert.Equal(980, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(10_000, sim.World.Geography.StoresAt(Map.A));

        Assert.False(sim.Submit(Order(sim, registration with { ExpectedRevision = 2 })).IsValid);
        Execute(sim, registration with { Households = 2, ExpectedRevision = 2 });
        Assert.Equal(970, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, At(sim, L2).RefugeeHouseholds);
        Assert.Equal(16, At(sim, L2).RegisteredHouseholds);
    }

    [Fact]
    public void RegistrationCannotMoveHouseholdsOrEvacuateTheSameRefugeesTwice()
    {
        var sim = Create();
        Execute(sim, Migration() with { Action = Evacuate });
        var local = new PopulationCommandPayload(Settle, War.A, L2, Group, 1, 1);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        foreach (var bad in new[]
        {
            local with { DestinationId = L1 },
            local with { DestinationRevision = 1 },
            local with { RouteId = Map.RoadAb },
            local with { GroupId = GroupB },
            local with { Action = Evacuate, DestinationId = L1, DestinationRevision = 1, RouteId = Map.RoadAb },
            local with { Action = Migrate, DestinationId = L1, DestinationRevision = 1, RouteId = Map.RoadAb },
        }) Assert.False(sim.Submit(Order(sim, bad)).IsValid);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void InvalidHouseholdCountsAndDemographicBoundsCannotOpenARegister()
    {
        var snapshot = Create().World.CaptureSnapshot();
        var register = snapshot.Population.Registers.Single(r => r.LocalityId == L1);
        PopulationGroup[] invalid =
        [
            Valley with { GroupId = new("character:test/other") }, Valley with { CultureId = default },
            Valley with { CultureId = new("locality:test/another") },
            Valley with { RegisteredHouseholds = -1 }, Valley with { RefugeeHouseholds = -1 },
            Valley with { RegisteredHouseholds = 0 }, Valley with { RegisteredHouseholds = long.MaxValue },
            Valley with { RefugeeHouseholds = long.MaxValue }, Valley with { MembersPerHousehold = 0 },
            Valley with { MembersPerHousehold = 101 }, Valley with { MilitaryAgePerHousehold = -1 },
            Valley with { MilitaryAgePerHousehold = 6 }, Valley with { SkilledPerHousehold = -1 },
            Valley with { SkilledPerHousehold = 6 }, Valley with { ElitesPerHousehold = -1 },
            Valley with { ElitesPerHousehold = 6 },
        ];
        foreach (var group in invalid)
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
            {
                Population = PopulationWorldSnapshot.Open(snapshot.Calendar.Date, [register with { Groups = [group] }]),
            }));
    }

    [Fact]
    public void AFalseSettlementEventCannotPartiallyDebitStoresOrRegisterResidents()
    {
        var sim = Create();
        Execute(sim, Migration() with { Action = Evacuate });
        var before = sim.World.CaptureSnapshot();
        War.Submit(sim, Order(sim, new(Settle, War.A, L2, Group, 2, 1)));
        var change = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<PopulationMovedEventPayload>(change.Payload);
        var world = WorldState.Restore(before);
        CampaignEvent[] forged =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:test/substitute") },
            change with { CausalId = new("command:test/unrelated") },
            change with { Phase = ResolutionPhase.BackgroundCommit },
            change with { Payload = payload with { ActorId = War.RulerB } },
            change with { Payload = payload with { Priority = 2 } },
            change with { Payload = payload with { StoresSpent = 0 } },
            change with { Payload = payload with { People = 15 } },
            change with { Payload = payload with { SourcePopulation = 0 } },
            change with { Payload = payload with { DestinationPopulation = 100 } },
        ];
        foreach (var item in forged)
        {
            Assert.Throws<SimulationValidationException>(() => world.Apply(item));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(world.CaptureSnapshot()));
            Assert.Equal(1_000, world.Geography.StoresAt(Map.B));
            Assert.Equal(10, world.Population.GetLocality(L2)!.Refugees);
        }
        world.Apply(change);
        Assert.Equal(990, world.Geography.StoresAt(Map.B));
        Assert.Equal(0, world.Population.GetLocality(L2)!.Refugees);
    }

    [Fact]
    public void LocalitiesSeatsAndOpeningLineagesAreUniqueAndMatchTheGeography()
    {
        var snapshot = Create().World.CaptureSnapshot();
        var a = snapshot.Population.Registers.Single(r => r.LocalityId == L1);
        var b = snapshot.Population.Registers.Single(r => r.LocalityId == L2);
        void Invalid(params LocalityCensus[] rows) => Assert.Throws<SimulationValidationException>(() =>
            WorldState.Restore(snapshot with { Population = PopulationWorldSnapshot.Open(snapshot.Calendar.Date, rows) }));
        Invalid(a, a);
        Invalid(a with { LocalityId = new("locality:test/missing") });
        Invalid(a with { Seat = b.Seat });
        Invalid(a with { Groups = [Valley, Valley] });
        Invalid(a, b with { Groups = [Valley] });
        Invalid(a with { PublicOrder = -1 });
        Invalid(a with { PublicOrder = 1_001 });
        Invalid(a with { Health = -1 });
        Invalid(a with { Health = 1_001 });
        Invalid(a with { Seat = a.Seat with { Stores = a.Seat.Stores + 1 } });
        Invalid(a with { Seat = a.Seat with { ControllerId = War.B } });
    }

    [Fact]
    public void InvalidOrderShapesActorsUnknownGroupsAndStaleRevisionsLeaveNoPendingActions()
    {
        var sim = Create();
        var request = Migration();
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        foreach (var bad in new[]
        {
            request with { Action = (PopulationAction)99 }, request with { FactionId = War.B },
            request with { LocalityId = L2 }, request with { LocalityId = new("locality:test/c") },
            request with { GroupId = GroupB }, request with { GroupId = new("population:test/missing") },
            request with { Households = 0 }, request with { Households = -1 }, request with { Households = 21 },
            request with { Households = long.MaxValue }, request with { ExpectedRevision = 1 },
            request with { ExpectedRevision = -1 }, request with { DestinationId = null },
            request with { DestinationId = L1 }, request with { DestinationId = new("locality:test/c") },
            request with { DestinationRevision = null }, request with { DestinationRevision = -1 },
            request with { DestinationRevision = 1 }, request with { RouteId = null },
            request with { RouteId = Map.RoadBc }, request with { RouteId = new("route:test/missing") },
        }) Assert.False(sim.Submit(Order(sim, bad)).IsValid);
        var valid = Order(sim, request);
        foreach (var actor in new[] { War.RulerB, War.CommanderA, War.Gatekeeper(War.A), War.Witness(War.A) })
            Assert.False(sim.Submit(valid with { IssuingActor = actor }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.EndOfDay }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.BackgroundCommit }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        War.Submit(sim, valid);
        Assert.False(sim.Submit(valid).IsValid);
        Assert.Single(sim.ResolveTurn());
        Assert.False(sim.Submit(valid with
        {
            IssuedDate = sim.World.Calendar.Date,
            Payload = request with { ExpectedRevision = 1, DestinationRevision = 1 },
        }).IsValid);
    }

    [Fact]
    public void ConflictingMovementsHaveTheSameSingleWinnerInEitherSubmissionOrder()
    {
        static SimulationChecksum Run(bool reversed)
        {
            var sim = Create();
            var first = Order(sim, Migration(15), "first", -1);
            // Enough households remain for the second order. Its revisions are now stale.
            var second = Order(sim, Migration(4) with { Action = Evacuate }, "second");
            War.Submit(sim, reversed ? second : first);
            War.Submit(sim, reversed ? first : second);
            var events = sim.ResolveTurn();
            Assert.Equal(first.CommandId, events[0].CausalId);
            Assert.IsType<PopulationMovedEventPayload>(events[0].Payload);
            Assert.Equal(second.CommandId, events[1].CausalId);
            Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
            Assert.Equal(25, At(sim, L1).People);
            Assert.Equal(115, At(sim, L2).People);
            Assert.Equal(0, At(sim, L2).Refugees);
            Assert.Single(sim.World.CaptureSnapshot().Population.Movements);
            return SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }
}
