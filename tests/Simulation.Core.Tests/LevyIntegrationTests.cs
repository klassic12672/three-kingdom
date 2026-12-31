using static Simulation.Core.LevyAction;
using static Simulation.Core.Tests.LevyDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Spy = Simulation.Core.Tests.EspionageDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class LevyIntegrationTests
{
    private static LocalLevy Garrison(CampaignSimulation sim) =>
        Assert.IsType<LocalLevy>(sim.World.Levies.GetLocality(Pop.L2));

    private static void AssertAccounted(CampaignSimulation sim)
    {
        var people = Pop.At(sim, Pop.L1);
        var port = Pop.At(sim, Pop.L2);
        var home = Seat(sim);
        var other = sim.World.Levies.GetLocality(Pop.L2);
        long absent = home.Active + home.Captives + home.Killed
            + (other?.Active ?? 0) + (other?.Captives ?? 0) + (other?.Killed ?? 0);
        Assert.Equal(140, people.People + port.People + absent);
        Assert.Equal(80, people.MilitaryAge + port.MilitaryAge + absent);
        Assert.Equal(50, people.SkilledLabor + port.SkilledLabor + absent);
        Assert.Equal(30, people.LocalElites + port.LocalElites);
        Assert.True(people.Groups.Concat(port.Groups).All(g => g.RegisteredHouseholds >= 0 && g.RefugeeHouseholds >= 0));
    }

    [Fact]
    public void EightRecruitsRemoveEightWorkersButLeaveTheirFamiliesAtHome()
    {
        var control = Seed();
        var sim = Seed();
        var original = Pop.At(sim, Pop.L1);
        var first = Assert.Single(original.Groups);
        Econ.Close(control);
        Decide(sim, Raise, 8);
        var census = Pop.At(sim, Pop.L1);
        Assert.Equal(original.Revision + 1, census.Revision);
        Assert.Equal(20, census.RegisteredHouseholds);
        Assert.Equal(92, census.People);
        Assert.Equal(52, census.MilitaryAge);
        Assert.Equal(32, census.SkilledLabor);
        Assert.Equal(20, census.LocalElites);
        Assert.Equal(first with { RegisteredHouseholds = 12 }, Assert.Single(census.Groups, g => g.GroupId == Pop.Group));
        var home = Assert.Single(census.Groups, g => g.GroupId == LevySystem.Dependants(Pop.Group));
        Assert.Equal(first with { GroupId = home.GroupId, RegisteredHouseholds = 8, MembersPerHousehold = 4,
            MilitaryAgePerHousehold = 2, SkilledPerHousehold = 1 }, home);
        Assert.Equal(100, original.People);
        Assert.Equal(30, Econ.Last(control, Pop.L1).Harvest);
        Assert.Equal(120, Econ.Last(control, Pop.L1).Crafts);
        var after = Econ.Last(sim, Pop.L1);
        Assert.Equal(18, after.Harvest);
        Assert.Equal(96, after.Crafts);
        Assert.Equal(27, after.Consumed);
        Assert.Equal(6, Econ.Account(sim, Pop.L1).DemandRemainder);
        Assert.Equal(10_000 - 6 + 18 - 27, after.ClosingStores);
        AssertAccounted(sim);

        sim = Replay(sim);
        Decide(sim, Disband);
        Assert.Equal(original.Groups.ToArray(), Pop.At(sim, Pop.L1).Groups.ToArray());
        Econ.Close(sim);
        Assert.Equal(30, Econ.Last(sim, Pop.L1).Harvest);
        Assert.Equal(120, Econ.Last(sim, Pop.L1).Crafts);
        AssertAccounted(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MigrationAndRecruitmentCompeteAgainstTheSameCensusRevision(bool migrationFirst)
    {
        var sim = Create();
        var move = Pop.Order(sim, Pop.Migration(15), priority: migrationFirst ? -1 : 1);
        var raise = Order(sim, Raise, 10);
        Econ.Close(sim, raise, move);
        var cancelled = Assert.Single(sim.RecentEvents, e => e.Payload is CommandCancelledEventPayload);
        Assert.Equal(migrationFirst ? raise.CommandId : move.CommandId, cancelled.CausalId);
        Assert.Equal(migrationFirst ? 0 : 10, Seat(sim).Active);
        Assert.Equal(migrationFirst ? 115 : 40, Pop.At(sim, Pop.L2).People);
        Assert.Equal(migrationFirst ? 10_000 : 9_993, Econ.Last(sim, Pop.L1).OpeningStores);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void DemobilizationCannotRecallFamiliesThatAlreadyMovedAway()
    {
        var sim = Create();
        Decide(sim, Raise, 10);
        var id = LevySystem.Dependants(Pop.Group);
        var move = Pop.Migration(4) with { GroupId = id, ExpectedRevision = Pop.At(sim, Pop.L1).Revision };
        Pop.Execute(sim, move);
        sim = Replay(sim);
        Assert.Equal(74, Pop.At(sim, Pop.L1).People);
        Assert.Equal(56, Pop.At(sim, Pop.L2).People);
        Decide(sim, Disband);
        var local = Pop.At(sim, Pop.L1);
        var away = Pop.At(sim, Pop.L2);
        Assert.Equal(84, local.People);
        Assert.Equal(4, local.Refugees);
        Assert.Equal(4, Assert.Single(local.Groups, g => g.GroupId == LevySystem.Returnees(Pop.Group)).RefugeeHouseholds);
        Assert.Equal(16, Assert.Single(local.Groups, g => g.GroupId == Pop.Group).RegisteredHouseholds);
        Assert.Equal(4, Assert.Single(away.Groups, g => g.GroupId == id).RegisteredHouseholds);
        Assert.Equal(56, away.People);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void PendingMovementOfDependantsSurvivesRestoreThenCancelsAfterReunion()
    {
        var sim = Create();
        Decide(sim, Raise, 5);
        var request = Pop.Migration(5) with
        {
            GroupId = LevySystem.Dependants(Pop.Group), ExpectedRevision = Pop.At(sim, Pop.L1).Revision,
        };
        var pending = Pop.Order(sim, request) with { IssuedDate = sim.World.Calendar.NextTurn().Date };
        Econ.Close(sim, pending, Order(sim, Disband));
        var replay = Replay(sim);
        var item = Assert.Single(replay.ResolveTurn(), e => e.CausalId == pending.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(item.Payload);
        Assert.Equal(100, Pop.At(replay, Pop.L1).People);
        AssertAccounted(Replay(replay));
    }

    [Fact]
    public void ARealShipmentCanSpendTheLastSurplusBeforeMuster()
    {
        var sim = Seed(stores: 37);
        Assert.Equal(10, Limits(sim).CanRaise);
        var order = Order(sim, Raise, 10);
        var send = CampaignCommand.Create(new("command:levy/transfer"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.A, Map.B, [Map.RoadAb], TransportMode.Foot, 7), priority: -5);
        Econ.Close(sim, order, send);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId).Payload);
        Assert.Equal(30, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(1_007, Econ.Last(sim, Pop.L2).OpeningStores);
        Assert.Equal(0, Seat(sim).Active);
        Assert.Equal(0, Last(sim).StoresSpent);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void ResupplyRequiresSurplusAfterTheCurrentCivilianReserve()
    {
        var sim = Seed(stores: 70, plots: 0);
        Decide(sim, Raise, 10);
        Assert.Equal(36, sim.World.Geography.StoresAt(Map.A));
        Assert.Equal(36, Limits(sim).CivilianReserve);
        Assert.Equal(0, Limits(sim).CanResupply);
        Assert.False(sim.Submit(Order(sim, Resupply, 1)).IsValid);
        var receive = CampaignCommand.Create(new("command:levy/receive"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.B, Map.A, [Map.RoadAb], TransportMode.Foot, 31));
        Econ.Close(sim, receive);
        Assert.Equal(27, Limits(sim).CivilianReserve);
        Assert.Equal(4, Limits(sim).CanResupply);
        Decide(sim, Resupply, 4);
        Assert.Equal(27, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).Shortfall);
        Assert.Equal(10, Seat(Replay(sim)).Ready);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SameDaySabotageOnlyBlocksDispatchesThatFollowIt(bool sabotageFirst)
    {
        var network = Spy.Active();
        Spy.Decide(network, Spy.Agent, SpyAction.Invite, contact: Spy.Contact);
        Spy.Decide(network, Spy.Contact, SpyAction.Join);
        var initial = network.World.CaptureSnapshot();
        var hill = new EntityId("locality:test/c");
        var group = new EntityId("population:test/hill");
        var army = Map.Army("levy_watch", War.B, Map.C) with { DailySupplyDemand = 0 };
        var geography = initial.Geography with
        {
            Armies = [army],
            Locations = initial.Geography.Locations.Select(l => l.StopId == Map.C
                ? l with { ControllerId = War.B, Occupied = false, Stores = 1_000 } : l).ToArray(),
        };
        var seat = PopulationSeat.From(geography.Locations.Single(l => l.StopId == Map.C));
        var census = PopulationWorldSnapshot.Open(initial.Calendar.Date, [new(hill, seat, 800, 800,
            [new(group, new("culture:test/hill"), 10, 0, 5, 2, 1, 0)])]);
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Geography = geography, Population = census,
            Crises = new(1, [new(1, army.ArmyId, War.B, Spy.Contact, Map.C)], []),
        }));
        var post = new LevySite(hill, group, army.ArmyId, 10);
        sim = Enable(Econ.Enable(sim, new EconomySite(hill, 10, 10, 0)), post);
        var muster = Request(sim, post, War.RulerB, War.B, Raise, 10);
        var sabotage = Spy.Order(sim, Spy.Agent, SpyAction.DisruptSupply, priority: sabotageFirst ? -1 : 1);
        Econ.Close(sim, muster, sabotage);
        Assert.Equal(SpyStatus.Completed, Spy.Mission(sim).Status);
        var result = Assert.Single(sim.RecentEvents, e => e.CausalId == muster.CommandId);
        if (sabotageFirst) Assert.IsType<CommandCancelledEventPayload>(result.Payload);
        else Assert.IsType<LevyDecidedEventPayload>(result.Payload);
        Assert.Equal(sabotageFirst ? 1_000 : 993, Econ.Last(sim, hill).OpeningStores);
        sim = Replay(sim);
        var limits = sim.World.Levies.Options(hill, War.RulerB)!;
        Assert.True(limits.Disrupted);
        Assert.Equal(0, limits.CanRaise);
        Assert.Equal(0, limits.CanResupply);
        Econ.Close(sim);
        Assert.False(Replay(sim).World.Levies.Options(hill, War.RulerB)!.Disrupted);
    }

    [Fact]
    public void OnlyAServingTributaryLeaderCanDirectTheBlocsLevy()
    {
        var sim = Enable(Admin.Create(), Valley);
        Assert.False(sim.Submit(Order(sim, Raise, 5)).IsValid);
        Admin.Appoint(sim);
        var leader = War.CommanderA;
        CampaignCommand Local(LevyAction action) => Order(sim, action, 5) with { IssuingActor = leader };
        Assert.False(sim.Submit(Local(Raise)).IsValid);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Grant, kind: GrantKind.Personal);
        Assert.False(sim.Submit(Local(Raise)).IsValid);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Revoke);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Grant, kind: GrantKind.Tributary);
        Assert.Equal(Admin.Bloc, sim.World.Levies.Options(Pop.L1, leader)!.SubfactionId);
        var decision = Execute(sim, Local(Raise));
        Assert.Equal(Admin.Bloc, decision.SubfactionId);
        Assert.Equal(5, Seat(sim).Ready);
        sim = Replay(sim);
        var supply = Local(Resupply);
        var revoke = Admin.Order(sim, War.RulerA, AdministrationAction.Revoke) with { Priority = -1 };
        Econ.Close(sim, supply, revoke);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == supply.CommandId).Payload);
        Assert.Null(sim.World.Levies.Options(Pop.L1, leader));
        Assert.Equal(0, Limits(sim).CanResupply);
        Assert.Equal(0, Last(sim).StoresSpent);
        Assert.True(Limits(sim).CanDisband);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void SuspendingTheOfficePreventsTheLevyUntilOperationsResume()
    {
        var sim = Enable(Works.Create(true, true, FacilityKind.CountyOffice), Valley);
        Assert.Equal(0, Limits(sim).CanRaise);
        Econ.Close(sim);
        var order = Order(sim, Raise, 10);
        Econ.Close(sim, order, Works.Order(sim, ConstructionAction.Suspend) with { Priority = -1 });
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId).Payload);
        Assert.Equal(0, Limits(sim).CanRaise);
        Works.Decide(sim, ConstructionAction.Authorize);
        sim = Replay(sim);
        Decide(sim, Raise, 20);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).Harvest);
        Works.Decide(sim, ConstructionAction.Build, FacilityKind.Irrigation);
        Assert.Equal(0, Works.Report(sim).WorkerDays);
        Assert.Equal(FacilityReason.NoWorkers, Works.Report(sim).BlockedBy);
        Decide(sim, Disband);
        Econ.Close(sim);
        Assert.True(Works.Report(Replay(sim)).WorkerDays > 0);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void HistoricalExecutiveIsCheckedAtTheCoupBoundary(int priority)
    {
        var seed = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var sim = Enable(Econ.Enable(Pop.Open(seed), Econ.Valley, Econ.Port), Valley with { ArmyId = Crisis.Army });
        var order = Order(sim, Raise, 6);
        Econ.Close(sim, order, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch, priority));
        Assert.Equal(Crisis.Leader, sim.World.Wars.GetExecutive(War.A));
        var result = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        if (priority < 0) Assert.IsType<CommandCancelledEventPayload>(result.Payload);
        else Assert.IsType<LevyDecidedEventPayload>(result.Payload);
        sim = Replay(sim);
        Assert.Null(sim.World.Levies.Options(Pop.L1, Crisis.Ruler));
        Assert.NotNull(sim.World.Levies.Options(Pop.L1, Crisis.Leader));
        Assert.Equal(priority < 0 ? 0 : 6, Seat(sim).Active);
        AssertAccounted(sim);
    }

    [Fact]
    public void ADefectingCommanderCannotHandOverThePreviousSponsorsRecruits()
    {
        var seed = Crisis.Ready(CrisisKind.Defection).World.CaptureSnapshot();
        var sim = Enable(Econ.Enable(Pop.Open(seed), Econ.Valley, Econ.Port), Valley with { ArmyId = Crisis.Army });
        Decide(sim, Raise, 10);
        int remaining = Seat(sim).RationTenths;
        var loss = Crisis.Decide(sim, Crisis.Commander, CrisisAction.Launch);
        Assert.Equal(CrisisStatus.Defected, loss.Result.Status);
        Assert.Equal(LevyRelease.ControlLost, Last(sim).Release);
        Assert.Equal(10, Last(sim).Returned);
        Assert.Equal(0, Seat(sim).Active);
        Assert.Equal(0, Seat(sim).Ready);
        Assert.Equal(0, Seat(sim).RationTenths);
        Assert.Equal(remaining, Last(sim).RationsLostTenths);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        Assert.Equal(50, Pop.At(sim, Pop.L1).Refugees);
        Assert.Null(sim.World.Levies.Options(Pop.L1, Crisis.Ruler));
        Assert.Equal(10, sim.World.Levies.Options(Pop.L1, Crisis.Receiver)!.CanRaise);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void TheIssuersCaptureInvalidatesAnUnresolvedOrderWithoutCost()
    {
        var sim = Create();
        var pending = Order(sim, Raise, 10);
        var custody = CampaignCommand.Create(new("command:levy/custody"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(new EnterCharacterCustodyAction(
                War.RulerA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB)), priority: -1);
        Econ.Close(sim, custody, pending);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.Equal(10_000, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(0, Seat(sim).Active);
        Assert.Null(Replay(sim).World.Levies.Options(Pop.L1, War.RulerA));
    }

    // Each base force retains its own geography and stores. Only a paid
    // county contribution can break the five-person gap in the default case.
    internal static CampaignSimulation Battle(int attack = 1_495, int attackers = 20, int defenders = 10,
        bool withdraw = false, bool supply = true)
    {
        var initial = Pop.Open(War.Initial(attack).World.CaptureSnapshot());
        var sim = Enable(Econ.Enable(initial, Econ.Valley, Econ.Port), Valley, Port);
        if (attackers > 0) War.Submit(sim, Order(sim, Raise, attackers));
        if (defenders > 0) War.Submit(sim, Request(sim, Port, War.RulerB, War.B, Raise, defenders));
        War.Declare(sim);
        if (supply)
        {
            if (attackers > 0) War.Submit(sim, Order(sim, Resupply, Limits(sim).CanResupply));
            if (defenders > 0) War.Submit(sim, Request(sim, Port, War.RulerB, War.B, Resupply,
                sim.World.Levies.Options(Pop.L2, War.RulerB)!.CanResupply));
        }
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, withdraw ? WarAction.Withdraw : WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        AssertAccounted(sim);
        return sim;
    }

    [Theory]
    [InlineData(false, false, WarSide.Defense, 1495, 1500)]
    [InlineData(true, false, WarSide.Attack, 1515, 1510)]
    [InlineData(true, true, WarSide.Defense, 0, 1510)]
    public void PaidContingentsChangeTheOutcomeOnlyWhenTheyActuallyFight(
        bool supply, bool withdraw, WarSide victor, int attack, int defense)
    {
        var sim = Battle(withdraw: withdraw, supply: supply);
        var setup = War.Current(sim).Setup!;
        Assert.Equal(supply ? 1515 : 1495, setup.Contingents.Single(c => c.ArmyId == War.ArmyA).Strength);
        Assert.Equal(supply ? 1010 : 1000, setup.Contingents.Single(c => c.ArmyId == War.ArmyB).Strength);
        var replay = Replay(sim);
        foreach (var run in new[] { sim, replay })
        {
            var before = run.World.Geography.StoresAt(Map.B);
            var resolution = War.Decide(run, War.A, WarAction.Resolve);
            var result = resolution.Result.Result!;
            var force = resolution.Decision.Evidence.Forces.Single(f => f.ArmyId == War.ArmyA);
            Assert.Equal(supply ? new LevySupport(1, Pop.L1, 20) : null, force.Levy);
            Assert.Equal(1495, force.Strength);
            Assert.Equal(attack, result.AttackStrength);
            Assert.Equal(defense, result.DefenseStrength);
            Assert.Equal(victor, result.Winner);
            Assert.True(run.World.Geography.TryGetArmy(War.ArmyA, out var standing));
            Assert.Equal(1495, standing.Strength);
            Assert.Equal(10_000, standing.Supply);
            var bill = Garrison(run).LastStatement!;
            if (victor == WarSide.Attack)
            {
                Assert.Equal(result.BattleId, Last(run).BattleId);
                Assert.Equal(2, Last(run).Killed);
                Assert.Equal(18, Seat(run).Active);
                Assert.Equal(3, bill.Killed);
                Assert.Equal(2, bill.Captured);
                Assert.Equal(5, bill.Returned);
                Assert.Equal(LevyRelease.ControlLost, bill.Release);
                Assert.Equal(0, Garrison(run).Active);
                Assert.Equal(2, Garrison(run).Captives);
                Assert.Equal(War.Id, Garrison(run).CaptiveWarId);
                Assert.Equal(35, Pop.At(run, Pop.L2).People);
                Assert.Equal(10, bill.StoresRaided);
                var economy = Econ.Last(run, Pop.L2);
                Assert.Equal(before, economy.OpeningStores);
                Assert.Equal(economy.OpeningStores - 10 + economy.Harvest - economy.Consumed, economy.ClosingStores);
                Assert.Equal(economy.ClosingStores, run.World.Geography.StoresAt(Map.B));
                Assert.NotNull(bill.DisplacedGroupId);
                Assert.Equal(bill.DisplacedGroupId, Econ.Last(run, Pop.L2).DisplacedGroupId);
                Assert.True(Econ.Last(run, Pop.L2).Occupied);
                Assert.Null(run.World.Levies.Options(Pop.L2, War.RulerA));
                Assert.Null(run.World.Levies.Options(Pop.L2, War.RulerB));
            }
            else
            {
                Assert.Equal(0, Last(run).Killed);
                Assert.Equal(0, Last(run).Captured);
                Assert.Equal(0, bill.StoresRaided);
                Assert.Null(bill.DisplacedGroupId);
                Assert.Equal(before, Econ.Last(run, Pop.L2).OpeningStores);
                Assert.False(Econ.Last(run, Pop.L2).Occupied);
                Assert.Null(Last(run).BattleId);
            }
            AssertAccounted(Replay(run));
        }
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 5)]
    public void AFailedHarvestAndRaidCannotDisplaceTheLastHouseholdTwice(int stores, int raided)
    {
        var war = War.Engaged();
        War.Decide(war, War.A, WarAction.Fight);
        var snapshot = war.World.CaptureSnapshot();
        var map = snapshot.Geography with
        {
            Locations = snapshot.Geography.Locations.Select(l => l.StopId == Map.B ? l with { Stores = stores } : l).ToArray(),
        };
        var census = Pop.Open(snapshot with { Geography = map },
            new(Pop.GroupB, new("culture:test/port"), 1, 0, 4, 2, 1, 1));
        var sim = Enable(Econ.Enable(census, Econ.Valley, Econ.Port with { FarmPlots = 0 }), Port);
        War.Decide(sim, War.B, WarAction.Fight);
        Assert.Equal(1, Pop.At(sim, Pop.L2).RegisteredHouseholds);
        War.Decide(sim, War.A, WarAction.Resolve);
        var report = Garrison(sim).LastStatement!;
        Assert.Equal(raided, report.StoresRaided);
        Assert.Equal(Pop.GroupB, report.DisplacedGroupId);
        Assert.Equal(0, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, Pop.At(sim, Pop.L2).RegisteredHouseholds);
        Assert.Equal(1, Pop.At(sim, Pop.L2).RefugeeHouseholds);
        Assert.Equal(4, Pop.At(Replay(sim), Pop.L2).People);
    }

    [Fact]
    public void ADefeatLimitsTheCampStoreToTheSurvivingSoldiers()
    {
        var sim = Battle(attack: 1000);
        var initial = Seat(sim).RationTenths;
        var replenish = Limits(sim).CanResupply;
        War.Submit(sim, Order(sim, Resupply, replenish));
        War.Decide(sim, War.A, WarAction.Resolve);
        var bill = Last(sim);
        Assert.Equal(5, bill.Killed);
        Assert.Equal(4, bill.Captured);
        Assert.Equal(11, Seat(sim).Active);
        Assert.Equal(11 * 28, Seat(sim).RationTenths);
        Assert.Equal(0, Limits(sim).CanResupply);
        Assert.True(bill.RationsLostTenths > 0);
        Assert.Equal(initial + replenish * 10, Seat(sim).RationTenths + bill.RationsConsumedTenths + bill.RationsLostTenths);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void AReleaseOrderCannotAvoidLossesForTroopsAlreadySentToBattle()
    {
        var sim = Battle(attack: 1000);
        War.Submit(sim, Order(sim, Disband) with { Priority = -10 });
        var result = War.Decide(sim, War.A, WarAction.Resolve).Result.Result!;
        Assert.Equal(1020, result.AttackStrength);
        Assert.Equal(5, Last(sim).Killed);
        Assert.Equal(4, Last(sim).Captured);
        Assert.Equal(11, Last(sim).Returned);
        Assert.Equal(LevyRelease.Ordered, Last(sim).Release);
        Assert.Equal(91, Pop.At(sim, Pop.L1).People);
        Assert.Equal(0, Seat(sim).Active);
        Assert.Equal(0, Limits(sim).CanRaise);
        sim = Replay(sim);
        War.Decide(sim, War.A, WarAction.ProposePeace, terms: PeaceTerms.KeepControl);
        Assert.Equal(0, Last(sim).Killed);
        Assert.Equal(0, Last(sim).Repatriated);
        Assert.Equal(4, Seat(sim).Captives);
        War.Decide(sim, War.B, WarAction.AcceptPeace);
        Assert.Equal(4, Last(sim).Repatriated);
        Assert.Equal(95, Pop.At(sim, Pop.L1).People);
        Assert.Equal(0, Seat(sim).Captives);
        Assert.Null(Seat(sim).CaptiveWarId);
        Assert.Equal(5, Seat(sim).Killed);
        AssertAccounted(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreeingTheCommanderDoesNotReleaseHisFourLeviesOrOpenAnotherFront(bool settle)
    {
        var sim = Battle(attack: 1000);
        War.Decide(sim, War.A, WarAction.Resolve);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var prisoner));
        Assert.Equal(CharacterCustodyStatus.Captive, prisoner.Condition.CustodyStatus);
        Assert.Equal(5, Seat(sim).Killed);
        Assert.Equal(4, Seat(sim).Captives);
        Assert.Equal(11, Seat(sim).Active);
        Assert.Equal(0, Seat(sim).Ready);
        Assert.Equal(0, Seat(sim).UnfedDays);
        var release = CampaignCommand.Create(new("command:levy/free_commander"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ReleaseCharacterCustodyAction(War.CommanderA, prisoner.Condition)));
        Econ.Close(sim, release);
        sim = Replay(sim);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var commander));
        Assert.Equal(CharacterCustodyStatus.Free, commander.Condition.CustodyStatus);
        Assert.Equal(War.Id, Seat(sim).CaptiveWarId);
        Assert.Equal(4, Seat(sim).Captives);
        Assert.Equal(0, Seat(sim).Ready);
        Assert.Equal(0, Last(sim).Repatriated);
        AssertAccounted(sim);
        if (settle)
        {
            War.Decide(sim, War.A, WarAction.ProposePeace, terms: PeaceTerms.KeepControl);
            Assert.Equal(0, Seat(sim).Ready);
            War.Decide(sim, War.B, WarAction.AcceptPeace);
            Assert.Equal(WarStatus.Settled, War.Current(sim).Status);
        }
        else
        {
            while (War.Current(sim).Active && sim.World.Calendar.TurnIndex < 30)
            {
                Assert.Equal(11, Seat(sim).Active);
                Assert.Equal(0, Seat(sim).Ready);
                Assert.Equal(4, Seat(sim).Captives);
                Assert.Equal(0, Seat(sim).UnfedDays);
                Decide(sim, Resupply, 4);
                AssertAccounted(sim);
            }
            Assert.Equal(WarStatus.Lapsed, War.Current(sim).Status);
            Assert.Equal(WarExit.Expired, War.Current(sim).Exit);
        }
        Assert.Equal(4, Last(sim).Repatriated);
        Assert.Equal(0, Seat(sim).Captives);
        Assert.Null(Seat(sim).CaptiveWarId);
        Assert.Equal(11, Seat(sim).Ready);
        Assert.Equal(84, Pop.At(sim, Pop.L1).People);
        AssertAccounted(Replay(sim));
        Decide(sim, Disband);
        Assert.Equal(95, Pop.At(sim, Pop.L1).People);
        Assert.Equal(0, Last(sim).Repatriated);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void RaisingDuringResolutionCannotRetroactivelyWinOrLoseSoldiers()
    {
        var sim = Battle(attackers: 0, defenders: 0);
        War.Submit(sim, Order(sim, Raise, 20) with { Priority = -1 });
        var result = War.Decide(sim, War.A, WarAction.Resolve).Result.Result!;
        Assert.Equal(WarSide.Defense, result.Winner);
        Assert.Equal(1495, result.AttackStrength);
        Assert.Equal(20, Seat(sim).Ready);
        Assert.Equal(0, Last(sim).Killed);
        Assert.Equal(0, Last(sim).Captured);
        AssertAccounted(Replay(sim));
    }

    [Fact]
    public void AYearOfWarOccupationAndResettlementConservesPeopleAcrossReplay()
    {
        var sim = Battle();
        War.Decide(sim, War.A, WarAction.Resolve);
        Assert.Equal(35, Pop.At(sim, Pop.L2).People);
        Assert.True(Pop.At(sim, Pop.L2).Refugees > 0);
        AssertAccounted(sim);
        Decide(sim, Disband);
        Assert.Equal(98, Pop.At(sim, Pop.L1).People);
        while (sim.World.Calendar.TurnIndex < 20)
        {
            Econ.Close(sim);
            Assert.True(War.Current(sim).Active);
            Assert.Equal(2, Garrison(sim).Captives);
            Assert.Equal(0, Garrison(sim).LastStatement!.StoresRaided);
            Assert.Equal(3, Garrison(sim).Killed);
            AssertAccounted(sim);
        }
        var replay = Replay(sim);
        foreach (var run in new[] { sim, replay })
        {
            War.Decide(run, War.A, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
            War.Decide(run, War.B, WarAction.AcceptPeace);
            Assert.Equal(WarStatus.Settled, War.Current(run).Status);
            Assert.Equal(2, Garrison(run).LastStatement!.Repatriated);
            Assert.Equal(0, Garrison(run).Captives);
            Assert.Equal(37, Pop.At(run, Pop.L2).People);
            Assert.Equal(War.B, run.World.Geography.ControllerAt(Map.B));
            var occupiedLabor = Econ.Last(run, Pop.L2).Harvest;
            foreach (var g in Pop.At(run, Pop.L2).Groups.Where(g => g.RefugeeHouseholds > 0))
            {
                var settle = new PopulationCommandPayload(PopulationAction.Settle, War.B, Pop.L2,
                    g.GroupId, g.RefugeeHouseholds, Pop.At(run, Pop.L2).Revision);
                var order = Pop.Order(run, settle, "restore") with { IssuingActor = War.RulerB };
                Econ.Close(run, order);
                Assert.IsType<PopulationMovedEventPayload>(Assert.Single(run.RecentEvents, e => e.CausalId == order.CommandId).Payload);
                AssertAccounted(run);
            }
            Assert.Equal(0, Pop.At(run, Pop.L2).Refugees);
            Assert.Equal(7, run.World.Levies.Options(Pop.L2, War.RulerB)!.CanRaise);
            while (run.World.Calendar.TurnIndex < 104)
            {
                Econ.Close(run);
                Assert.Equal(0, Garrison(run).LastStatement!.Repatriated);
                Assert.Equal(3, Garrison(run).Killed);
                Assert.Equal(2, Seat(run).Killed);
                AssertAccounted(run);
            }
            Assert.True(Econ.Last(run, Pop.L2).Harvest > occupiedLabor);
            Assert.Equal(0, Pop.At(run, Pop.L2).Refugees);
        }
        Assert.Equal(104, sim.World.CaptureSnapshot().Economy.Closings.Count);
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        Assert.Equal(Econ.Close(Replay(replay)), Econ.Close(sim));
    }
}
