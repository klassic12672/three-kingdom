using static Simulation.Core.TrainingAction;
using static Simulation.Core.Tests.TrainingDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Levy = Simulation.Core.Tests.LevyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Rules = Simulation.Core.Tests.RecruitmentDecisionTests;
using Spy = Simulation.Core.Tests.EspionageDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class TrainingIntegrationTests
{
    private static CampaignCommand Condition(CampaignSimulation sim, ICharacterConditionAction change, int priority = -1) =>
        CampaignCommand.Create(new($"command:training/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(change), priority: priority);

    private static CampaignCommand ChangeControl(CampaignSimulation sim, EntityId stop, EntityId holder, bool occupied,
        int priority = -1)
    {
        var seat = sim.World.Geography.WarSeat(stop);
        return CampaignCommand.Create(new($"command:training/seat/{sim.World.Calendar.TurnIndex}"),
            sim.World.Entities.Single().Id, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(stop, holder, seat.LegalAppointeeId, seat.LocalAcceptance, seat.Claims, occupied),
            priority: priority);
    }

    private static void AssertConserved(CampaignSimulation sim)
    {
        int levy = sim.World.Levies.GetLocality(Pop.L1)?.Active ?? 0;
        Assert.Equal(1940, Pop.At(sim, Pop.L1).People + Pop.At(sim, Pop.L2).People + Strength(sim)
            + Seat(sim).Queue.Sum(j => j.People) + levy);
        Assert.Equal(Strength(sim), Army.Roster(sim).Contingents.SelectMany(c => c.Units).Sum(u => u.Manpower));
        Assert.Equal(40 + 1800, Kits(sim) + Strength(sim) + Seat(sim).Queue.Sum(j => j.People));
    }

    [Fact]
    public void DisbandReturnsTheRecruitsAndKitsOnceAndClosesTheirRosterIdentity()
    {
        var sim = Create();
        var initial = Army.Inventory(Army.Roster(sim));
        var households = Pop.At(sim, Pop.L1).Groups.ToArray();
        var admission = Decide(sim);
        AssertConserved(sim);
        Econ.Close(sim);
        AssertConserved(sim);
        var ready = Army.Roster(sim);
        var result = Decide(sim, Disband, admission.UnitId);
        Assert.Equal(0, result.Coins);
        Assert.Equal(0, result.Provisions);
        Assert.Equal(6, result.People);
        Assert.Equal(24, Coins(sim));
        Assert.Equal(40, Kits(sim));
        Assert.Equal(households, Pop.At(sim, Pop.L1).Groups.ToArray());
        Assert.Equal(1800, Strength(sim));
        Assert.Equal(2, Army.Roster(sim).Revision);
        Assert.Equal(initial, Army.Inventory(Army.Roster(sim)));
        AssertConserved(sim);
        Assert.Contains(ready.Contingents.SelectMany(c => c.Units), u => u.UnitId == admission.UnitId);
        sim = Replay(sim);
        Denied(sim, Order(sim, Disband, admission.UnitId));
        var second = Decide(sim);
        Assert.NotEqual(admission.UnitId, second.UnitId);
        Econ.Close(sim);
        Assert.Equal(1806, Strength(sim));
        Assert.NotEqual(ready.Contingents.SelectMany(c => c.Units).Single(u => u.UnitId == admission.UnitId).Equipment.SetId,
            Unit(sim, second.UnitId).Equipment.SetId);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void DisbandCannotEraseTheLastUnitOrTreatFoundingSoldiersAsLocalHouseholds()
    {
        var sim = Create();
        var first = Veteran(sim);
        Decide(sim, Disband, first.UnitId);
        AssertConserved(sim);
        Assert.Equal(1500, Strength(sim));
        var home = Pop.At(sim, Pop.L1);
        Assert.Equal(400, home.People);
        Assert.Equal(300, home.Refugees);
        Assert.Equal(300, Assert.Single(home.Groups, g => g.GroupId == TrainingSystem.Veterans(Pop.Group)).RefugeeHouseholds);
        Assert.Equal(20, Assert.Single(home.Groups, g => g.GroupId == Pop.Group).RegisteredHouseholds);
        Assert.Equal(340, Kits(sim));
        var second = Veteran(sim);
        Decide(sim, Disband, second.UnitId);
        AssertConserved(Replay(sim));
        Assert.Equal(1200, Strength(sim));

        var roster = HomeRoster();
        var groups = roster.Contingents.ToArray();
        var lone = groups[0].Units[1];
        groups[0] = groups[0] with { Units = [lone] };
        groups[1] = groups[1] with { Units = [.. groups[1].Units, .. roster.Contingents[0].Units.Where(u => u != lone)] };
        var last = Open(Base(), roster with { Contingents = groups }, Catalog());
        Denied(last, Order(last, Disband, lone.UnitId), TrainingIssue.LastUnit);
        AssertConserved(last);
    }

    [Fact]
    public void MovingACompletedUnitChangesItsGeneralButPreservesItsPopulationProvenance()
    {
        var sim = Create(3);
        var admission = Decide(sim);
        var roster = Army.Roster(sim);
        var prior = Unit(sim, admission.UnitId);
        var movement = Army.Order(sim);
        var r = Assert.IsType<ArmyOrganizationCommandPayload>(movement.Payload);
        Army.Execute(sim, movement with { Payload = r with { UnitId = admission.UnitId } });
        sim = Replay(sim);
        Assert.Equal(Army.Json(prior), Army.Json(Unit(sim, admission.UnitId)));
        Assert.Contains(Army.Roster(sim).Contingents[1].Units, u => u.UnitId == admission.UnitId);
        Assert.Equal(roster.Revision + 1, Army.Roster(sim).Revision);
        Denied(sim, Order(sim, Disband, admission.UnitId));
        Execute(sim, Order(sim, Disband, admission.UnitId) with
        {
            Payload = Request(sim, Disband, admission.UnitId) with { GeneralId = Rules.Deputy },
        });
        Assert.Equal(0, Pop.At(sim, Pop.L1).Refugees);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void ReplacementKeepsTheVeteranIdentityAndDilutesUntilSevenSubsequentDaysHaveElapsed()
    {
        var sim = Create(7);
        var target = Veteran(sim);
        var ticket = Decide(sim, Replace, target.UnitId, 6);
        Assert.Equal(target.UnitId, ticket.UnitId);
        Assert.Equal(target, Unit(sim, target.UnitId));
        Assert.Equal(0, sim.World.Training.IntegrationRemaining(target.UnitId));
        AssertConserved(sim);
        Econ.Close(sim);
        AssertConserved(sim);
        var mixed = Unit(sim, target.UnitId);
        Assert.Equal(306, mixed.Manpower);
        Assert.Equal(310, mixed.AuthorizedStrength);
        Assert.Equal(target.Equipment.SetId, mixed.Equipment.SetId);
        Assert.Equal(306, mixed.Equipment.Equipped);
        Assert.Equal(target.Experience * 300 / 306, mixed.Experience);
        Assert.True(mixed.Cohesion < target.Cohesion);
        Assert.Equal(7, sim.World.Training.IntegrationRemaining(target.UnitId));
        Assert.Equal(target.Formations.ToArray(), mixed.Formations.ToArray());
        Assert.Equal(6, Army.Roster(sim).Contingents.Sum(c => c.Units.Count));
        Denied(sim, Order(sim, Replace, target.UnitId, 1));
        sim = Replay(sim);
        Econ.Close(sim);
        Assert.Equal(4, sim.World.Training.IntegrationRemaining(target.UnitId));
        Denied(sim, Order(sim, Replace, target.UnitId, 1));
        var midway = Replay(sim);
        foreach (var run in new[] { sim, midway })
        {
            Econ.Close(run);
            var integrated = Unit(run, target.UnitId);
            Assert.Equal(0, run.World.Training.IntegrationRemaining(target.UnitId));
            Assert.Equal(target.Cohesion, integrated.Cohesion);
            Assert.InRange(integrated.Experience, mixed.Experience + 1, target.Experience);
            Assert.Equal(mixed.Manpower, integrated.Manpower);
            Assert.True(run.Submit(Order(run, Replace, target.UnitId, 4)).IsValid);
            AssertConserved(run);
        }
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(midway.World.CaptureSnapshot()));
    }

    [Fact]
    public void DisbandingAReinforcedVeteranSeparatesTheFoundersFromTheirNewLocalReplacements()
    {
        var sim = Create(3);
        var target = Veteran(sim);
        Decide(sim, Replace, target.UnitId, 6);
        Econ.Close(sim);
        Econ.Close(sim);
        Decide(sim, Disband, target.UnitId);
        var census = Pop.At(sim, Pop.L1);
        Assert.Equal(400, census.People);
        Assert.Equal(300, census.Refugees);
        Assert.Equal(20, Assert.Single(census.Groups, g => g.GroupId == Pop.Group).RegisteredHouseholds);
        Assert.Equal(0, sim.World.Training.IntegrationRemaining(target.UnitId));
        Assert.Equal(340, Kits(sim));
        AssertConserved(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnrollmentAndLevyCompeteForTheSameRegisteredWorkers(bool levyFirst)
    {
        var sim = Open(Base(levy: true), HomeRoster(), Catalog());
        var recruit = Order(sim);
        var levy = Levy.Order(sim, LevyAction.Raise, 20) with { Priority = levyFirst ? -1 : 1 };
        var receipt = Econ.Close(sim, recruit, levy);
        Assert.Equal(0, receipt.TaxCollected);
        Assert.IsType<CommandCancelledEventPayload>(
            Assert.Single(sim.RecentEvents, e => e.CausalId == (levyFirst ? recruit.CommandId : levy.CommandId)).Payload);
        Assert.Equal(levyFirst ? 20 : 0, Levy.Seat(sim).Active);
        Assert.Equal(levyFirst ? 0 : 6, Seat(sim).Queue.Sum(j => j.People));
        Assert.Equal(levyFirst ? 80 : 94, Pop.At(sim, Pop.L1).People);
        Assert.Equal(levyFirst ? 30 : 24, Coins(sim));
        Assert.Equal(levyFirst ? 40 : 34, Kits(sim));
        Assert.Equal(levyFirst ? 9982 : 9991, Econ.Last(sim, Pop.L1).OpeningStores);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void StandingAndLocalForcesCanShareASourceWithoutDuplicatingAnyPerson()
    {
        var sim = Open(Base(levy: true), HomeRoster(), Catalog());
        var admission = Decide(sim);
        Levy.Decide(sim, LevyAction.Raise, 14);
        Assert.Equal(1806, Strength(sim));
        Assert.Equal(14, Levy.Seat(sim).Ready);
        Assert.Equal(80, Pop.At(sim, Pop.L1).People);
        AssertConserved(sim);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).Harvest);
        Denied(sim, Order(sim));
        Levy.Decide(sim, LevyAction.Disband);
        AssertConserved(sim);
        Decide(sim, Disband, admission.UnitId);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        Assert.Equal(20, Assert.Single(Pop.At(sim, Pop.L1).Groups).RegisteredHouseholds);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void TheLastEligibleHouseholdsCanFinishTrainingWithoutASecondDraft()
    {
        var sim = Create(men: 20, kits: 20);
        var ticket = Decide(sim);
        Assert.Equal(0, Seat(sim).FreeCapacity);
        Assert.Equal(0, Kits(sim));
        Assert.Equal(80, Pop.At(sim, Pop.L1).People);
        Assert.DoesNotContain(Pop.At(sim, Pop.L1).Groups, g => g.GroupId == Pop.Group && g.RegisteredHouseholds > 0);
        sim = Replay(sim);
        Econ.Close(sim);
        Assert.Equal(1820, Strength(sim));
        Assert.Equal(ticket.UnitId, Last(sim).UnitId);
        Assert.Equal(0, Kits(sim));
        Assert.Equal(10, Coins(sim));
        Decide(sim, Disband, ticket.UnitId);
        Assert.Equal(20, Kits(sim));
        Assert.Equal(1800, Strength(sim));
        Assert.Equal(20, Assert.Single(Pop.At(Replay(sim), Pop.L1).Groups).RegisteredHouseholds);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void CivilianMigrationAndEnrollmentCompeteAtTheCensusRevision(int migrationPriority)
    {
        var sim = Create();
        var draft = Order(sim);
        var move = Pop.Order(sim, Pop.Migration(16), priority: migrationPriority);
        Econ.Close(sim, draft, move);
        var cancelled = Assert.Single(sim.RecentEvents, e => e.Payload is CommandCancelledEventPayload);
        Assert.Equal(migrationPriority < 0 ? draft.CommandId : move.CommandId, cancelled.CausalId);
        Assert.Equal(migrationPriority < 0 ? 20 : 94, Pop.At(sim, Pop.L1).People);
        Assert.Equal(migrationPriority < 0 ? 40 : 34, Kits(sim));
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void CancellationCannotBringMigratedDependantsBackToTheTrainingSite()
    {
        var sim = Create(days: 12);
        var ticket = Decide(sim);
        var id = LevySystem.Dependants(Pop.Group);
        Pop.Execute(sim, Pop.Migration(4) with { GroupId = id, ExpectedRevision = Pop.At(sim, Pop.L1).Revision });
        Assert.Equal(56, Pop.At(sim, Pop.L2).People);
        AssertConserved(sim);
        sim = Replay(sim);
        Decide(sim, Cancel, ticket.OrderId);
        var valley = Pop.At(sim, Pop.L1);
        Assert.Equal(84, valley.People);
        Assert.Equal(4, valley.Refugees);
        Assert.Equal(4, Assert.Single(valley.Groups, g => g.GroupId == LevySystem.Returnees(Pop.Group)).RefugeeHouseholds);
        Assert.Equal(56, Pop.At(sim, Pop.L2).People);
        AssertConserved(Replay(sim));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void ARealDepotTransferAndRecruitmentCannotSpendTheSameSurplus(int priority)
    {
        var sim = Open(Base(stores: 39), HomeRoster(), Catalog());
        var transfer = CampaignCommand.Create(new("command:training/dispatch"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.A, Map.B, [Map.RoadAb], TransportMode.Foot, 5),
            priority: priority);
        var draft = Order(sim);
        Econ.Close(sim, transfer, draft);
        if (priority < 0)
        {
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == draft.CommandId).Payload);
            Assert.Equal(30, Coins(sim));
            Assert.Equal(40, Kits(sim));
            Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        }
        else
        {
            Assert.Equal(24, Coins(sim));
            Assert.Equal(94, Pop.At(sim, Pop.L1).People);
            Assert.Equal(34, Kits(sim));
        }
        Assert.Equal(priority < 0 ? 30 : 25, Econ.Last(sim, Pop.L1).OpeningStores);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void ReassignmentsCannotBypassABusyWingOrHideInsideItsOldRevision()
    {
        var sim = Create(12);
        var enlist = Order(sim);
        var assignment = Army.Order(sim) with { Priority = 1 };
        Econ.Close(sim, assignment, enlist);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == assignment.CommandId).Payload);
        Assert.False(sim.Submit(Army.Order(sim)).IsValid);
        Assert.False(sim.Submit(Army.Request(sim, Army.Roster(sim), War.RulerA, War.A,
            ArmyOrganizationAction.Exchange, from: 1, to: 0)).IsValid);
        Army.Execute(sim, Army.Request(sim, Army.Roster(sim), War.RulerA, War.A,
            ArmyOrganizationAction.Exchange, from: 1, to: 2));
        Assert.Equal(1, Army.Roster(sim).Revision);
        AssertConserved(Replay(sim));
        var sim2 = Create(12);
        var later = Order(sim2);
        Econ.Close(sim2, later, Army.Order(sim2) with { Priority = -1 });
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim2.RecentEvents, e => e.CausalId == later.CommandId).Payload);
        Assert.Empty(Seat(sim2).Queue);
        AssertConserved(Replay(sim2));
    }

    private static CampaignCommand Captured(CampaignSimulation sim) =>
        Condition(sim, new EnterCharacterCustodyAction(War.CommanderA, CharacterConditionState.Default,
            CharacterCustodyStatus.Captive, War.RulerB));

    [Fact]
    public void EarlierCustodyCancelsAdmissionBeforeItCanDebitAnything()
    {
        var sim = Create();
        var recruit = Order(sim);
        Econ.Close(sim, recruit, Captured(sim));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == recruit.CommandId).Payload);
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(30, Coins(sim));
        Assert.Equal(40, Kits(sim));
        Assert.Equal(9996, Econ.Last(sim, Pop.L1).OpeningStores);
        Denied(sim, Order(sim), TrainingIssue.Unavailable);
        AssertConserved(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CustodyFreezesProgressButTheExecutiveCanCancelOrWaitForRelease(bool cancel)
    {
        var sim = Create();
        var admission = Decide(sim);
        Econ.Close(sim, Captured(sim));
        var job = Assert.Single(Seat(sim).Queue);
        Assert.Equal(3, job.DaysDone);
        Assert.Equal(TrainingIssue.Unavailable, job.BlockedBy);
        Assert.Equal(0, Last(sim).TrainedDays);
        Assert.Equal(1800, Strength(sim));
        sim = Replay(sim);
        if (cancel)
        {
            Denied(sim, Order(sim, Cancel, admission.OrderId) with { IssuingActor = War.CommanderA }, TrainingIssue.NoAuthority);
            Decide(sim, Cancel, admission.OrderId);
            Assert.Equal(40, Kits(sim));
            Assert.Equal(1800, Strength(sim));
        }
        else
        {
            Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var person));
            Econ.Close(sim, Condition(sim, new ReleaseCharacterCustodyAction(War.CommanderA, person.Condition)));
            Assert.Equal(6, Assert.Single(Seat(sim).Queue).DaysDone);
            Econ.Close(sim);
            Assert.Equal(1, Last(sim).TrainedDays);
            Assert.Equal(admission.UnitId, Last(sim).UnitId);
            Assert.Equal(1806, Strength(sim));
        }
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(24, Coins(sim));
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void IntegrationWaitsForTheGeneralAndFollowsTheReinforcedUnitAfterTransfer()
    {
        var sim = Create(3);
        var target = Veteran(sim);
        Decide(sim, Replace, target.UnitId, 6);
        var mixed = Unit(sim, target.UnitId);
        var order = Army.Order(sim);
        var transfer = Assert.IsType<ArmyOrganizationCommandPayload>(order.Payload);
        Army.Execute(sim, order with { Payload = transfer with { UnitId = target.UnitId } });
        Assert.Equal(3, sim.World.Training.IntegrationRemaining(target.UnitId));
        Econ.Close(sim, Condition(sim, new EnterCharacterCustodyAction(Rules.Deputy,
            CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB)));
        Assert.Equal(3, sim.World.Training.IntegrationRemaining(target.UnitId));
        Assert.Equal(mixed.Cohesion, Unit(sim, target.UnitId).Cohesion);
        sim = Replay(sim);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(Rules.Deputy, out var person));
        Econ.Close(sim, Condition(sim, new ReleaseCharacterCustodyAction(Rules.Deputy, person.Condition)));
        Assert.Equal(0, sim.World.Training.IntegrationRemaining(target.UnitId));
        var veteran = Assert.Single(Army.Roster(sim).Contingents[1].Units, u => u.UnitId == target.UnitId);
        Assert.Equal(target.Cohesion, veteran.Cohesion);
        Assert.Equal((target.Experience * 300 + 6 * 100) / 306, veteran.Experience);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void SuspendingARequiredOfficeFreezesTrainingUntilTheOfficeActuallyOperatesAgain()
    {
        var civil = Admin.Open(Base().World.CaptureSnapshot());
        Admin.Appoint(civil);
        var works = Works.Enable(civil, new ConstructionSite(Pop.L1, [FacilityKind.CountyOffice], true));
        Econ.Close(works);
        var type = Rules.Spears with { Manpower = 6, TrainingDays = 14, RequiredFacility = FacilityKind.CountyOffice };
        var sim = Open(works, HomeRoster(), Rules.WithRule(Rules.Standard, type));
        var ticket = Decide(sim);
        var paid = Coins(sim);
        Works.Decide(sim, ConstructionAction.Suspend);
        Econ.Close(sim);
        var paused = Assert.Single(Seat(sim).Queue);
        Assert.Equal(TrainingIssue.Permission, paused.BlockedBy);
        Assert.Equal(0, Last(sim).TrainedDays);
        sim = Replay(sim);
        Works.Decide(sim, ConstructionAction.Authorize);
        for (int i = 0; i < 5 && Seat(sim).Queue.Count > 0; i++) Econ.Close(sim);
        Assert.Equal(ticket.UnitId, Last(sim).UnitId);
        Assert.Equal(1806, Strength(sim));
        Assert.Equal(paid, Coins(sim));
        AssertConserved(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SabotageBlocksLaterEnrollmentAndPausesEarlierEnrollmentUntilTheDepotReopens(bool sabotageFirst)
    {
        var initial = EconomyIntegrationTests.SpyNetwork(outgoing: true).World.CaptureSnapshot();
        var hill = new EntityId("locality:test/c");
        var army = Map.Army("garrison", War.B, Map.C) with { DailySupplyDemand = 0 };
        var funded = new CampaignSimulation(WorldState.Restore(initial with
        {
            Geography = initial.Geography with { Armies = [army] },
            Crises = new(1, [new(1, army.ArmyId, War.B, War.CommanderB, Map.C)], []),
        }));
        var rules = new RecruitmentCatalog(1, Catalog().Types, [new(War.CommanderB, 6, 1800, [Rules.Standard])]);
        var sim = Open(funded, Army.Build(War.B, army.Strength, 1), rules,
            new(hill, new("population:test/hill"), 10, [Spears]));
        LocalTraining School() => sim.World.Training.GetLocality(hill)!;
        TrainingCommandPayload RequestNow() => new(Recruit, War.B, hill, army.ArmyId, War.CommanderB,
            Spears.TypeId, School().Revision, 0, Pop.At(sim, hill).Revision);
        var recruit = CampaignCommand.Create(new("command:training/hill"), War.RulerB, sim.World.Calendar.Date, RequestNow());
        var sabotage = Spy.Order(sim, Spy.Agent, SpyAction.DisruptSupply, priority: sabotageFirst ? -1 : 1);
        var treasury = sim.World.Economy.GetTreasury(War.B);
        var grain = sim.World.Population.GetSeat(hill)!.Stores;
        var paid = Econ.Close(sim, recruit, sabotage);
        Assert.Equal(treasury - (sabotageFirst ? 0 : 6) + paid.TaxCollected - paid.ReliefPurchased,
            sim.World.Economy.GetTreasury(War.B));
        Assert.Equal(grain - (sabotageFirst ? 0 : 5), Econ.Last(sim, hill).OpeningStores);
        Assert.Equal(sabotageFirst ? 50 : 44, Pop.At(sim, hill).People);
        var result = Assert.Single(sim.RecentEvents, e => e.CausalId == recruit.CommandId);
        Assert.Equal(SpyStatus.Completed, Spy.Mission(sim).Status);
        Assert.Equal(sabotageFirst ? 40 : 34, Assert.Single(School().Site.Stock).Kits);
        if (sabotageFirst)
        {
            Assert.IsType<CommandCancelledEventPayload>(result.Payload);
            Assert.Empty(School().Queue);
            Assert.Equal(TrainingIssue.Disrupted, sim.World.Training.Preview(War.RulerB, RequestNow()).Issue);
        }
        else
        {
            Assert.IsType<TrainingDecidedEventPayload>(result.Payload);
            var job = Assert.Single(School().Queue);
            Assert.Equal(TrainingIssue.Disrupted, job.BlockedBy);
            Assert.Equal(0, job.DaysDone);
        }
        Econ.Close(sim);
        Assert.Equal(0, School().LastStatement!.TrainedDays);
        sim = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        if (sabotageFirst) Assert.True(sim.World.Training.Preview(War.RulerB, RequestNow()).Allowed);
        else
        {
            int days = sim.World.Calendar.DaysInCurrentTurn;
            Econ.Close(sim);
            Assert.Equal(days, Assert.Single(School().Queue).DaysDone);
        }
        var snapshot = sim.World.CaptureSnapshot();
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(WorldState.Restore(snapshot).CaptureSnapshot()));
    }

    [Fact]
    public void MarchingAndStationingElsewherePauseTheOrderUntilTheArmyReturns()
    {
        var sim = Create(days: 10);
        var ticket = Decide(sim);
        var late = sim.World.Calendar.CurrentTurnDays().Last();
        Econ.Close(sim, CampaignCommand.Create(new("command:training/away"), sim.World.Entities.Single().Id, late,
            new MovementOrderPayload(War.ArmyA, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal, late, MovementFallback.Wait)));
        Assert.True(Army.Status(sim).Marching);
        Assert.Equal(TrainingIssue.NotStationed, Assert.Single(Seat(sim).Queue).BlockedBy);
        sim = Replay(sim);
        Econ.Close(sim);
        Assert.False(Army.Status(sim).Marching);
        Assert.Equal(Map.B, Army.Status(sim).CurrentStopId);
        Assert.Equal(3, Assert.Single(Seat(sim).Queue).DaysDone);
        Denied(sim, Order(sim), TrainingIssue.NotStationed);
        var depart = sim.World.Calendar.Date;
        Econ.Close(sim, CampaignCommand.Create(new("command:training/home"), sim.World.Entities.Single().Id, depart,
            new MovementOrderPayload(War.ArmyA, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal, depart, MovementFallback.Wait)));
        for (int i = 0; i < 4 && Seat(sim).Queue.Count > 0; i++) Econ.Close(sim);
        Assert.Equal(Map.A, Army.Status(sim).CurrentStopId);
        Assert.Equal(ticket.UnitId, Last(sim).UnitId);
        Assert.Equal(1806, Strength(sim));
        Assert.Equal(24, Coins(sim));
        AssertConserved(Replay(sim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LossOfTheRecruitmentSeatDisplacesHouseholdsAndReleasesTheReservedKits(bool occupied)
    {
        var sim = Create();
        var ticket = Decide(sim);
        Econ.Close(sim, ChangeControl(sim, Map.A, occupied ? War.A : War.B, occupied));
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(6, Last(sim).Released);
        Assert.Equal(6, Last(sim).KitsReturned);
        Assert.Equal(40, Kits(sim));
        Assert.Equal(1800, Strength(sim));
        Assert.Equal(30, Pop.At(sim, Pop.L1).Refugees);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        Denied(sim, Order(sim), TrainingIssue.ControlLost);
        sim = Replay(sim);
        Econ.Close(sim, ChangeControl(sim, Map.A, War.A, false));
        Denied(sim, Order(sim, Cancel, ticket.OrderId));
        Assert.Equal(24, Coins(sim));
        Assert.Equal(0, Last(sim).Released);
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void ACommitmentPreventsNewOrdersAndSuspendsTheOutstandingOrderUntilStandDown()
    {
        var sim = Create(12);
        Econ.Close(sim, ChangeControl(sim, Map.B, War.B, false));
        War.Declare(sim);
        Decide(sim);
        int trained = Assert.Single(Seat(sim).Queue).DaysDone;
        War.Decide(sim, War.A, WarAction.Commit, War.ArmyA);
        Assert.True(Army.Status(sim).Committed);
        Assert.Equal(TrainingIssue.Committed, Assert.Single(Seat(sim).Queue).BlockedBy);
        Denied(sim, Order(sim), TrainingIssue.Committed);
        Denied(sim, Order(sim, Disband, Veteran(sim).UnitId), TrainingIssue.Committed);
        Econ.Close(sim);
        Assert.Equal(trained, Assert.Single(Seat(sim).Queue).DaysDone);
        sim = Replay(sim);
        War.Decide(sim, War.A, WarAction.StandDown);
        Assert.False(Army.Status(sim).Committed);
        Assert.True(Assert.Single(Seat(sim).Queue).DaysDone > trained);
        for (int i = 0; i < 4 && Seat(sim).Queue.Count > 0; i++) Econ.Close(sim);
        Assert.Equal(1806, Strength(sim));
        AssertConserved(Replay(sim));
    }

    [Fact]
    public void SixGraduatesChangeTheWinnerAndLaterDisbandmentDoesNotRewriteTheBattle()
    {
        var sim = Open(Base(1495), HomeRoster(1495), Catalog(3));
        var ticket = Decide(sim);
        Assert.Equal(1501, Strength(sim));
        Econ.Close(sim, ChangeControl(sim, Map.B, War.B, false));
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        Assert.Equal(1501, War.Current(sim).Setup!.Contingents.Single(c => c.ArmyId == War.ArmyA).Strength);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        var loaded = Replay(sim);
        foreach (var run in new[] { sim, loaded })
        {
            var result = War.Decide(run, War.A, WarAction.Resolve).Result.Result!;
            Assert.Equal(1501, result.AttackStrength);
            Assert.Equal(1500, result.DefenseStrength);
            Assert.Equal(WarSide.Attack, result.Winner);
            Decide(run, Disband, ticket.UnitId);
            Assert.Equal(1495, Strength(run));
            Assert.Equal(1501, War.Current(Replay(run)).Result!.AttackStrength);
        }
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(loaded.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(CrisisKind.Defection, 30)]
    [InlineData(CrisisKind.Defection, 1)]
    [InlineData(CrisisKind.Coup, 1)]
    public void TheContestUsesOnlyStandingStrengthAndUnfinishedRecruitsDoNotFollowTheDefector(CrisisKind kind, int days)
    {
        var seed = Crisis.Initial().World.CaptureSnapshot();
        var initial = seed with
        {
            Geography = seed.Geography with
            {
                Locations = seed.Geography.Locations.Select(l => l.StopId == Map.B ? l with { Occupied = false } : l).ToArray(),
            },
        };
        var econ = Fund(Econ.Enable(Pop.Open(initial), Econ.Valley, Econ.Port));
        var roster = HomeRoster(3000);
        var groups = roster.Contingents;
        var army = roster with
        {
            ArmyId = Crisis.Army, CommanderId = Crisis.Commander,
            Contingents = [
                groups[0] with { GeneralId = Crisis.Commander },
                groups[1] with { GeneralId = Crisis.Leader },
                groups[2] with { GeneralId = Crisis.Steward },
            ],
        };
        var type = Rules.Spears with { Manpower = 6, TrainingDays = days };
        var sim = Open(econ, army, new(1, [type], [new(Crisis.Commander, 6, 4000, [Rules.Standard])]));
        var request = new TrainingCommandPayload(Recruit, Crisis.A, Pop.L1, Crisis.Army, Crisis.Commander,
            type.TypeId, Seat(sim).Revision, army.Revision, Pop.At(sim, Pop.L1).Revision);
        var ticket = Execute(sim, CampaignCommand.Create(new("command:training/guard"), Crisis.Ruler, sim.World.Calendar.Date, request));
        Crisis.Submit(sim, Crisis.Opening(sim, kind));
        sim.ResolveTurn();
        Crisis.Decide(sim, Crisis.Gatekeeper, CrisisAction.OpenGate);
        Crisis.Decide(sim, Crisis.Witness, CrisisAction.Attest);
        bool defection = kind == CrisisKind.Defection;
        if (defection) Crisis.Decide(sim, Crisis.Receiver, CrisisAction.Admit);
        else Crisis.Decide(sim, Crisis.Commander, CrisisAction.PledgeTroops);
        sim = Replay(sim);
        var launch = Crisis.Decide(sim, Crisis.Organizer(kind), CrisisAction.Launch);
        Assert.Equal(defection ? CrisisStatus.Defected : CrisisStatus.CourtSeized, launch.Result.Status);
        int effective = days == 1 ? 3006 : 3000;
        Assert.Equal(effective, launch.Decision.Contest!.Troops);
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(days == 1 ? 0 : 6, Last(sim).Released);
        Assert.Equal(days == 1 ? 0 : 30, Pop.At(sim, Pop.L1).Refugees);
        Assert.Equal(days == 1 ? 34 : 40, Kits(sim));
        var status = Replay(sim).World.Armies.GetStatus(Crisis.Army)!;
        Assert.Equal(effective, status.StandingStrength);
        Assert.Equal(defection ? Crisis.B : Crisis.A, status.FactionId);
        var next = request with
        {
            Action = Disband, TargetId = ticket.UnitId, SiteRevision = Seat(sim).Revision,
            ArmyRevision = status.Roster.Revision, CensusRevision = Pop.At(sim, Pop.L1).Revision,
        };
        var disband = CampaignCommand.Create(new("command:training/release"), Crisis.Ruler, sim.World.Calendar.Date, next);
        Denied(sim, disband, TrainingIssue.NoAuthority);
        if (!defection)
        {
            Execute(sim, disband with { IssuingActor = Crisis.Leader });
            Assert.Equal(3000, Replay(sim).World.Armies.GetStatus(Crisis.Army)!.StandingStrength);
            Assert.Equal(40, Kits(sim));
        }
    }
}
