using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class PopulationQueryTests
{
    [Fact]
    public void OnlyTheExecutiveCanReadTheCurrentRegisterAndItsOverlappingDemographics()
    {
        var sim = Start();
        var id = County(0);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var ruler = new PopulationQuery(sim.World, Person(0));
        Assert.Null(ruler.Read(default));
        Assert.Null(ruler.Read(new("locality:test/absent")));
        Assert.Null(new PopulationQuery(sim.World).Read(id));
        Assert.Null(new PopulationQuery(sim.World, new("character:test/absent")).Read(id));
        foreach (var actor in new[] { Person(1), Post.Commander(0), Post.Gatekeeper(0), Post.BlocLeader(0) })
            Assert.Null(new PopulationQuery(sim.World, actor).Read(id));

        var view = ruler.Read(id)!;
        Assert.Same(view, ruler.Read(id));
        Assert.Equal(1, view.ContractVersion);
        Assert.Equal(Person(0), view.ControlledCharacterId);
        Assert.Equal(Faction(0), view.FactionId);
        Assert.Equal(Post.Stop(0), view.SeatId);
        Assert.Equal(id, view.LocalityId);
        Assert.False(view.Occupied);
        Assert.Equal(0, view.Revision);
        Assert.Equal(20, view.RegisteredHouseholds);
        Assert.Equal(3, view.RefugeeHouseholds);
        Assert.Equal(100, view.People);
        Assert.Equal(6, view.Refugees);
        Assert.Equal(41, view.MilitaryAge);
        Assert.Equal(23, view.SkilledLabor);
        Assert.Equal(5, view.LocalElites);
        Assert.Equal(1_000, view.FoodSecurity);
        Assert.Equal(485, view.PublicOrder);
        Assert.Equal(793, view.Health);
        Assert.Equal(new[] { Group(0), Visitors(0) }, view.Groups.Select(g => g.GroupId));
        Assert.Equal(2, view.Groups.Select(g => g.CultureId).Distinct().Count());
        Assert.Throws<NotSupportedException>(() => ((IList<PopulationGroup>)view.Groups).Clear());
        Assert.Null(ruler.Read(County(1)));
        Assert.Equal(County(20), ruler.Read(County(20))!.LocalityId);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void SharingALocalityOrSeeingTheMapDoesNotGrantAccessToItsDesignatedSeat()
    {
        var snapshot = Start().World.CaptureSnapshot();
        var map = snapshot.Geography;
        var other = new RouteStop(new("stop:census/ferry"), County(0), new("loc:test/ferry"),
            RouteStopType.Ferry, TerrainType.River, new(-20, 4, 0), [BattleFrontType.RiverCrossing]);
        var occupied = new LocationState(other.Id, Faction(1), Person(1), 500, [], false, [], 0, 0);
        var locations = map.Locations.Select(l => l.StopId == Post.Stop(0)
            ? l with { Intelligence = [new(Faction(1), IntelligenceLevel.Current, 0)] } : l);
        var world = WorldState.Restore(snapshot with
        {
            Geography = map with
            {
                Graph = map.Graph with { Stops = [.. map.Graph.Stops, other] },
                Locations = [.. locations, occupied],
            },
        });
        Assert.Equal(100L, world.Geography.GetCampaignMapPresentation(Faction(1)).Locations
            .Single(l => l.StopId == other.Id).Population);
        Assert.Null(new PopulationQuery(world, Person(1)).Read(County(0)));
        Assert.Equal(Post.Stop(0), new PopulationQuery(world, Person(0)).Read(County(0))!.SeatId);
    }

    [Fact]
    public void EvacuationAndResettlementReplaceBothSummariesAndKeepEarlierReportsFrozen()
    {
        var sim = Start();
        var issuer = new PopulationQuery(sim.World, Person(0));
        var receiving = new PopulationQuery(sim.World, Person(0));
        var original = issuer.Read(County(0))!;
        var prior = receiving.Read(County(20))!;
        Post.SubmitAll(sim, [Move(sim, 0, PopulationAction.Evacuate)]);
        var current = issuer.Read(County(0))!;
        var arrived = receiving.Read(County(20))!;
        Assert.Equal(1, current.Revision);
        Assert.Equal(1, arrived.Revision);
        Assert.Equal(85, current.People);
        Assert.Equal(115, arrived.People);
        Assert.Equal(21, arrived.Refugees);
        Assert.Equal(3, arrived.Groups.Single(g => g.GroupId == Group(0)).RefugeeHouseholds);
        Assert.Equal(100, original.People);
        Assert.Equal(18, original.Groups.Single(g => g.GroupId == Group(0)).RegisteredHouseholds);
        Assert.Equal(2, prior.Groups.Count);
        Assert.DoesNotContain("command:", JsonSerializer.Serialize(arrived, SimulationJson.CreateOptions()));

        Post.SubmitAll(sim, [Move(sim, 0, PopulationAction.Settle)]);
        var settled = receiving.Read(County(20))!;
        Assert.Same(current, issuer.Read(County(0)));
        Assert.Equal(2, settled.Revision);
        Assert.Equal(6, settled.Refugees);
        Assert.Equal(23, settled.RegisteredHouseholds);
        Assert.Equal(21, arrived.Refugees);
        Assert.Equal(arrived.People, settled.People);
    }

    [Fact]
    public void SupplyAndOccupationRecheckConditionsWhenHouseholdRevisionHasNotChanged()
    {
        var sim = Start();
        var query = new PopulationQuery(sim.World, Person(0));
        var id = County(0);
        var original = query.Read(id)!;
        var officer = sim.World.Entities.Single().Id;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:census/drain"), officer, sim.World.Calendar.Date,
            new SupplyOrderPayload(Faction(0), Post.Stop(0), Post.Stop(20), [Road(0)], TransportMode.Foot, 1_000))]);
        var after = query.Read(id)!;
        Assert.Equal(original.Revision, after.Revision);
        Assert.True(original.FoodSecurity > after.FoodSecurity);
        Assert.Equal(0, after.FoodSecurity);
        Assert.True(after.Health < original.Health);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:census/occupy"), officer, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(0), Faction(0), Post.Gatekeeper(0), 500, [], true))]);
        var occupied = query.Read(id)!;
        Assert.True(occupied.Occupied);
        Assert.True(occupied.PublicOrder < after.PublicOrder);
        Assert.False(after.Occupied);
        Assert.Equal(occupied.Revision, original.Revision);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:census/vacate"), officer, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(0), null, Post.Gatekeeper(0), 500, [], false))]);
        Assert.Null(query.Read(id));
    }

    [Fact]
    public void VictoryAndRestitutionMoveAccessWithoutChangingThePriorHouseholds()
    {
        var sim = Start();
        var attacker = new PopulationQuery(sim.World, Person(0));
        var defender = new PopulationQuery(sim.World, Person(10));
        var id = County(10);
        var before = defender.Read(id)!;
        Assert.Null(attacker.Read(id));
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Step(sim, WarAction.Fight, 10);
        Step(sim, WarAction.Resolve);
        Assert.Null(defender.Read(id));
        var captured = attacker.Read(id)!;
        Assert.True(captured.Occupied);
        Assert.Equal(Faction(0), captured.FactionId);
        Assert.Equal(before.LocalElites, captured.LocalElites);
        Assert.Equal(before.Groups.ToArray(), captured.Groups.ToArray());
        Step(sim, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Step(sim, WarAction.AcceptPeace, 10);
        Assert.Null(attacker.Read(id));
        Assert.False(defender.Read(id)!.Occupied);
        Assert.Equal(before.People, defender.Read(id)!.People);
    }

    [Fact]
    public void ACoupReplacesThePrivateReaderWithoutReassigningTheSeat()
    {
        var sim = Start();
        var previous = new PopulationQuery(sim.World, Person(0));
        var replacement = new PopulationQuery(sim.World, Post.BlocLeader(0));
        var original = previous.Read(County(0))!;
        Assert.Null(replacement.Read(County(0)));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(previous.Read(County(0)));
        var next = replacement.Read(County(0))!;
        Assert.Equal(original.FactionId, next.FactionId);
        Assert.Equal(original.Revision, next.Revision);
        Assert.Equal(Post.BlocLeader(0), next.ControlledCharacterId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnavailableExecutiveCannotRetrieveAnEarlierRegister(bool captured)
    {
        var sim = Start();
        var reader = new PopulationQuery(sim.World, Person(0));
        Assert.NotNull(reader.Read(County(0)));
        Condition(sim, captured
            ? new EnterCharacterCustodyAction(Person(0), CharacterConditionState.Default,
                CharacterCustodyStatus.Captive, Person(10))
            : new IncapacitateCharacterAction(Person(0), CharacterConditionState.Default));
        Assert.Null(reader.Read(County(0)));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionOrAnEndedCampaignOverridesTheInitialReader(int? heir)
    {
        var sim = Start(continuity: true, child: heir);
        var query = new PopulationQuery(sim.World, Person(11));
        Assert.Null(query.Read(County(11)));
        Assert.Equal(Person(0), query.Read(County(0))!.ControlledCharacterId);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        Assert.Null(query.Read(County(0)));
        if (heir is int i)
            Assert.Equal(Person(i), query.Read(County(i))!.ControlledCharacterId);
        else
            Assert.Null(query.Read(County(11)));
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:census/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);
}

internal static class PopulationExample
{
    internal const int Factions = 20;
    internal static EntityId County(int i) => new($"locality:census/l{i}");
    internal static EntityId Group(int i) => new($"population:census/lineage{i}");
    internal static EntityId Visitors(int i) => new($"population:census/visitors{i}");
    internal static EntityId Road(int i) => new($"route:census/road{i}");

    internal static CampaignSimulation Start(int count = 40, int peoplePerFaction = 6, bool continuity = false, int? child = null)
    {
        var snapshot = CreateWarWorld(peoplePerFaction, continuity, child).World.CaptureSnapshot();
        var map = snapshot.Geography;
        var graph = map.Graph;
        var ids = Enumerable.Range(0, count).ToArray();
        var name = new EntityId("loc:census/example");
        var first = new EntityId("culture:census/first");
        var second = new EntityId("culture:census/second");
        MapPoint Point(int i) => new(i % Factions * 100, i / Factions * 100, 0);
        var seats = ids.Select(i => new LocationState(Post.Stop(i), Faction(i % Factions),
            i < Factions ? Post.Gatekeeper(i) : null, 500, [], false, [], 1_000, 0)).ToArray();
        var counties = ids.Select(i => new Locality(County(i), graph.Districts[i % Factions].Id,
            name, name, 100, first, TerrainType.Plains, Point(i))).ToArray();
        var stops = ids.Select(i => new RouteStop(Post.Stop(i), County(i), name, RouteStopType.Gate,
            TerrainType.Plains, Point(i), [BattleFrontType.Gate])).ToArray();
        // Each pair links two seats controlled by one faction. The original cross-border war roads stay live.
        var roads = graph.Routes.Concat(ids.Where(i => i / Factions % 2 == 0).Select(i =>
            new Route(Road(i), name, Post.Stop(i), Post.Stop(i + Factions), RouteType.Road,
                4_000, 250, [TransportMode.Foot], 4_000, []))).ToArray();
        var registers = ids.Select(i => new LocalityCensus(County(i), PopulationSeat.From(seats[i]), 800, 800,
            [new(Group(i), first, 18, 0, 5, 2, 1, 0), new(Visitors(i), second, 2, 3, 2, 1, 1, 1)])).ToArray();
        return new(WorldState.Restore(snapshot with
        {
            Geography = map with
            {
                Graph = graph with { Localities = counties, Stops = stops, Routes = roads },
                Locations = seats,
                Routes = roads.Select(r => new RouteState(r.Id, null, RouteControlState.Open, [], 0)).ToArray(),
            },
            Population = PopulationWorldSnapshot.Open(snapshot.Calendar.Date, registers),
        }));
    }

    internal static CampaignCommand Move(CampaignSimulation sim, int i, PopulationAction action)
    {
        int owner = i % Factions;
        var to = County(i + Factions);
        var revision = sim.World.Population.GetLocality(to)!.Revision;
        var request = action == PopulationAction.Settle
            ? new PopulationCommandPayload(action, Faction(owner), to, Group(i), 3, revision)
            : new PopulationCommandPayload(action, Faction(owner), County(i), Group(i),
                action == PopulationAction.Migrate ? 4 : 3, sim.World.Population.GetLocality(County(i))!.Revision,
                to, revision, Road(i));
        return CampaignCommand.Create(new($"command:census/c{i}/a{(int)action}"), Person(owner), sim.World.Calendar.Date, request);
    }
}
