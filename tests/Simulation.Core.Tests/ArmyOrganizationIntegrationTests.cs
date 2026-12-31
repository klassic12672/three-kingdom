using static Simulation.Core.ArmyOrganizationAction;
using static Simulation.Core.ReadinessIssue;
using static Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Levy = Simulation.Core.Tests.LevyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ArmyOrganizationIntegrationTests
{
    private static CampaignCommand Condition(CampaignSimulation sim, ICharacterConditionAction action, int priority = -1) =>
        CampaignCommand.Create(new($"command:army/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action), priority: priority);

    private static CampaignSimulation Campaign(CrisisKind kind, bool bloc = false)
    {
        var sim = Crisis.Ready(kind);
        var army = Build(Crisis.A, 3000, 2, 2, 1);
        var groups = army.Contingents;
        var owner = bloc ? Crisis.Bloc : Crisis.A;
        return Enable(sim, army with
        {
            ArmyId = Crisis.Army, CommanderId = Crisis.Commander,
            Contingents = [
                groups[0] with { GeneralId = Crisis.Commander },
                groups[1] with { GeneralId = Crisis.Leader, OwnerId = owner },
                groups[2] with { GeneralId = Crisis.Steward, OwnerId = owner },
            ],
        });
    }

    [Fact]
    public void SubfactionControlSurvivesInternalAssignmentsAndCannotBeBypassedByAnExecutive()
    {
        var sim = Campaign(CrisisKind.Coup, bloc: true);
        var initial = sim.World.Armies.GetArmy(Crisis.Army)!;
        var wrong = initial.Contingents[0] with { OwnerId = Crisis.Bloc };
        Assert.Throws<SimulationValidationException>(() => Enable(sim, initial with
            { Contingents = [wrong, .. initial.Contingents.Skip(1)] }));
        foreach (var actor in new[] { Crisis.Ruler, Crisis.Commander })
        {
            Assert.False(sim.Submit(Request(sim, initial, actor, Crisis.A, Transfer)).IsValid);
            Assert.False(sim.Submit(Request(sim, initial, actor, Crisis.A, Exchange)).IsValid);
        }
        Assert.False(sim.Submit(Request(sim, initial, Crisis.Leader, Crisis.A, Transfer, from: 1, to: 2)).IsValid);
        Execute(sim, Request(sim, initial, Crisis.Ruler, Crisis.A, Transfer, from: 1, to: 2));
        var after = Replay(sim).World.Armies.GetArmy(Crisis.Army)!;
        Assert.Equal(new[] { 2, 1, 2 }, after.Contingents.Select(c => c.Units.Count));
        Assert.Equal(new[] { Crisis.A, Crisis.Bloc, Crisis.Bloc }, after.Contingents.Select(c => c.OwnerId));
        Assert.Equal(Inventory(initial), Inventory(after));
    }

    [Theory]
    [InlineData(CrisisKind.Coup, -1)]
    [InlineData(CrisisKind.Coup, 1)]
    [InlineData(CrisisKind.Defection, -1)]
    [InlineData(CrisisKind.Defection, 1)]
    public void ExecutiveAndMilitaryTransfersApplyAtTheirExactCampaignPosition(CrisisKind kind, int priority)
    {
        var sim = Campaign(kind);
        var initial = sim.World.Armies.GetArmy(Crisis.Army)!;
        var order = Request(sim, initial, Crisis.Ruler, Crisis.A, Transfer);
        War.Submit(sim, order);
        var transition = Crisis.Decide(sim, Crisis.Organizer(kind), CrisisAction.Launch, priority);
        var result = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        if (priority < 0) Assert.IsType<CommandCancelledEventPayload>(result.Payload);
        else Assert.IsType<ArmyReorganizedEventPayload>(result.Payload);

        bool defected = kind == CrisisKind.Defection;
        Assert.Equal(defected ? CrisisStatus.Defected : CrisisStatus.CourtSeized, transition.Result.Status);
        var current = defected ? Crisis.Receiver : Crisis.Leader;
        var flag = defected ? Crisis.B : Crisis.A;
        var snapshot = Replay(sim);
        var report = snapshot.World.Armies.GetStatus(Crisis.Army)!;
        Assert.Equal(flag, report.FactionId);
        Assert.Equal(Crisis.A, report.Roster.OriginFactionId);
        Assert.All(report.Roster.Contingents, c => Assert.Equal(Crisis.A, c.OwnerId));
        Assert.Equal(priority < 0 ? 0 : 1, report.Roster.Revision);
        Assert.Equal(Inventory(initial), Inventory(report.Roster));
        Assert.False(snapshot.World.Armies.CanInspect(Crisis.Army, Crisis.Ruler));
        Assert.True(snapshot.World.Armies.CanInspect(Crisis.Army, current));
        Assert.True(snapshot.World.Armies.CanInspect(Crisis.Army, Crisis.Commander));
        Assert.False(snapshot.Submit(Request(snapshot, report.Roster, Crisis.Ruler, Crisis.A, Exchange)).IsValid);
        if (defected)
            Assert.False(snapshot.Submit(Request(snapshot, report.Roster, Crisis.Commander, Crisis.A, Exchange)).IsValid);
        Execute(snapshot, Request(snapshot, report.Roster, current, flag, Exchange));
        Assert.Equal(Inventory(initial), Inventory(Replay(snapshot).World.Armies.GetArmy(Crisis.Army)!));
    }

    [Theory]
    [InlineData(true, -1)]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    [InlineData(false, 1)]
    public void IncapacityAffectsOnlyTheRelevantChainAndRecoveryPreservesTheRoster(bool commander, int priority)
    {
        var sim = Create();
        var initial = Roster(sim);
        var subject = commander ? War.CommanderA : War.Witness(War.A);
        var order = Order(sim, Exchange);
        War.Submit(sim, order);
        War.Submit(sim, Condition(sim, new IncapacitateCharacterAction(subject, CharacterConditionState.Default), priority));
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        if (priority < 0) Assert.IsType<CommandCancelledEventPayload>(item.Payload);
        else Assert.IsType<ArmyReorganizedEventPayload>(item.Payload);
        sim = Replay(sim);
        var status = Status(sim);
        Assert.Equal(priority < 0 ? 0 : 1, status.Roster.Revision);
        Assert.Equal(!commander, status.CommanderAvailable);
        Assert.Equal(subject, Assert.Single(status.UnavailableGenerals));
        Assert.False(sim.Submit(Order(sim)).IsValid);
        Assert.True(sim.World.Armies.CanInspect(War.ArmyA, War.RulerA));
        Assert.Equal(!commander, sim.World.Armies.CanInspect(War.ArmyA, War.CommanderA));
        foreach (var group in status.Roster.Contingents)
        {
            foreach (var unit in group.Units)
            {
                var row = status.Readiness.Single(r => r.UnitId == unit.UnitId);
                Assert.Equal(commander, row.Issues.HasFlag(NoCommander));
                Assert.Equal(group.GeneralId == subject, row.Issues.HasFlag(NoGeneral));
                Assert.Equal(commander || group.GeneralId == subject ? 0 : 1000, row.ReadinessPermille);
            }
        }
        var other = Request(sim, status.Roster, War.RulerA, War.A, Transfer, to: 2);
        if (commander) Assert.False(sim.Submit(other).IsValid);
        else Execute(sim, other);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(subject, out var person));
        War.Submit(sim, Condition(sim, new RestoreCharacterCapacityAction(subject, person.Condition)));
        sim.ResolveTurn();
        Assert.Empty(Status(sim).UnavailableGenerals);
        Assert.Single(status.UnavailableGenerals);
        Decide(sim, Exchange);
        Assert.Equal(Inventory(initial), Inventory(Roster(Replay(sim))));
    }

    [Fact]
    public void CommandDeathLeavesEighteenUnitsIntactButNoActingCommander()
    {
        var sim = Create(full: true);
        Decide(sim, Exchange);
        var prior = Status(sim);
        War.Submit(sim, Condition(sim, new ResolveCharacterDeathAction(War.CommanderA, CharacterConditionState.Default)));
        sim.ResolveTurn();
        var restored = Replay(sim);
        var after = Status(restored);
        Assert.True(prior.CommanderAvailable);
        Assert.False(after.CommanderAvailable);
        Assert.Equal(18, after.Readiness.Count);
        Assert.All(after.Readiness, u => Assert.Equal(0, u.ReadinessPermille));
        Assert.Equal(Json(prior.Roster), Json(after.Roster));
        Assert.False(restored.Submit(Order(restored, Exchange)).IsValid);
        Assert.False(restored.World.Armies.CanInspect(War.ArmyA, War.CommanderA));
        Assert.True(restored.World.Armies.CanInspect(War.ArmyA, War.RulerA));
        Assert.Throws<SimulationValidationException>(() => Enable(restored, Build(War.A, 1800, 6, 6, 6)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void PrincipalCommitmentLocksTheRosterUntilTheActualStandDown(int priority)
    {
        var sim = Create();
        War.Declare(sim);
        var change = Order(sim, Exchange);
        War.Submit(sim, change);
        War.Decide(sim, War.A, WarAction.Commit, War.ArmyA, priority: priority);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == change.CommandId);
        if (priority < 0) Assert.IsType<CommandCancelledEventPayload>(item.Payload);
        else Assert.IsType<ArmyReorganizedEventPayload>(item.Payload);
        sim = Replay(sim);
        var prior = Status(sim);
        Assert.True(prior.Committed);
        Assert.Equal(priority < 0 ? 0 : 1, prior.Roster.Revision);
        Assert.False(sim.Submit(Order(sim, Exchange)).IsValid);
        War.Decide(sim, War.A, WarAction.StandDown);
        Assert.False(Status(sim).Committed);
        Assert.True(prior.Committed);
        Decide(sim);
        var reopened = Replay(sim);
        Assert.Equal(prior.Roster.Revision + 1, Roster(reopened).Revision);
        Assert.Equal(Inventory(prior.Roster), Inventory(Roster(reopened)));
    }

    [Fact]
    public void AlliedJoinAndWithdrawalOnlyLockTheCommittedAlly()
    {
        var initial = War.Initial();
        War.Alliance(initial);
        var sim = Enable(initial, Build(War.A, 2000, 3, 2), Build(War.C, 800, 3, 2));
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.CallAlly, ally: War.C, treaty: War.Treaty);
        Assert.False(sim.World.Armies.GetStatus(War.ArmyC)!.Committed);
        War.Decide(sim, War.C, WarAction.Join, War.ArmyC, aim: WarAim.Assist);
        var ally = sim.World.Armies.GetArmy(War.ArmyC)!;
        Assert.True(sim.World.Armies.GetStatus(War.ArmyC)!.Committed);
        Assert.False(sim.Submit(Request(sim, ally, War.RulerC, War.C, Transfer)).IsValid);
        War.Decide(sim, War.C, WarAction.StandDown);
        sim = Replay(sim);
        Assert.False(sim.World.Armies.GetStatus(War.ArmyC)!.Committed);
        Assert.True(Status(sim).Committed);
        Execute(sim, Request(sim, ally, War.RulerC, War.C, Transfer));
        Assert.Equal(1, Replay(sim).World.Armies.GetArmy(War.ArmyC)!.Revision);
        Assert.Equal(0, Roster(sim).Revision);
    }

    [Fact]
    public void PoliticalBattleCountsStandingPersonnelOnceAndChargesOnlyTheSeparateLevy()
    {
        var initial = Pop.Open(War.Initial(1495).World.CaptureSnapshot());
        var economy = Econ.Enable(initial, Econ.Valley, Econ.Port);
        var posts = Levy.Enable(economy, Levy.Valley, Levy.Port);
        var sim = Enable(posts, Build(War.A, 1495, 6, 6, 6), Build(War.B, 1000, 6, 6, 6));
        War.Submit(sim, Order(sim, Exchange));
        War.Submit(sim, Levy.Order(sim, LevyAction.Raise, 20));
        War.Submit(sim, Levy.Request(sim, Levy.Port, War.RulerB, War.B, LevyAction.Raise, 10));
        War.Declare(sim);
        var a = Roster(sim);
        var b = sim.World.Armies.GetArmy(War.ArmyB)!;
        Assert.Equal(1, a.Revision);
        Assert.Equal(1495, Status(sim).StandingStrength);
        Assert.Equal(20, Levy.Seat(sim).Ready);
        War.Submit(sim, Levy.Order(sim, LevyAction.Resupply, Levy.Limits(sim).CanResupply));
        War.Submit(sim, Levy.Request(sim, Levy.Port, War.RulerB, War.B, LevyAction.Resupply,
            sim.World.Levies.Options(Pop.L2, War.RulerB)!.CanResupply));
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        Assert.True(Status(sim).Committed);
        Assert.False(sim.Submit(Order(sim, Exchange)).IsValid);
        var forces = War.Current(sim).Setup!.Contingents;
        Assert.Equal(1515, forces.Single(f => f.ArmyId == War.ArmyA).Strength);
        Assert.Equal(1010, forces.Single(f => f.ArmyId == War.ArmyB).Strength);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        var loaded = Replay(sim);
        foreach (var run in new[] { sim, loaded })
        {
            var result = War.Decide(run, War.A, WarAction.Resolve).Result.Result!;
            Assert.Equal(WarSide.Attack, result.Winner);
            Assert.Equal(1515, result.AttackStrength);
            Assert.Equal(1510, result.DefenseStrength);
            Assert.Equal(2, Levy.Last(run).Killed);
            Assert.Equal(3, run.World.Levies.GetLocality(Pop.L2)!.Killed);
            Assert.Equal(War.CommanderB, result.Capture!.PrisonerId);
            Assert.Equal(Json(a), Json(Roster(run)));
            var loser = run.World.Armies.GetStatus(War.ArmyB)!;
            Assert.Equal(Json(b), Json(loser.Roster));
            Assert.False(loser.Committed);
            Assert.False(loser.CommanderAvailable);
            Assert.Equal(1000, loser.StandingStrength);
            Assert.All(loser.Readiness, u => Assert.True(u.Issues.HasFlag(NoCommander)));
            Assert.False(run.World.Armies.CanInspect(War.ArmyB, War.CommanderB));
            Assert.False(run.Submit(Request(run, b, War.RulerB, War.B, Exchange)).IsValid);
            Assert.False(Status(run).Committed);
            Decide(run, Exchange);
            Assert.Equal(Inventory(a), Inventory(Roster(run)));
        }
        Assert.Equal(SimulationChecksum.Compute(Replay(sim).World.CaptureSnapshot()),
            SimulationChecksum.Compute(Replay(loaded).World.CaptureSnapshot()));
    }

    [Fact]
    public void PreparednessReportsTheWeakestLimitAndAnEmptyPrimaryLoad()
    {
        var initial = War.Initial(1800);
        var army = Build(War.A, 1800, 3, 2, 1);
        UnitReadiness Get(Func<UnitState, UnitState> alter)
        {
            var changed = ChangeFirst(army, alter);
            var id = changed.Contingents[0].Units[0].UnitId;
            return Assert.Single(Status(Enable(initial, changed)).Readiness, u => u.UnitId == id);
        }
        Assert.Equal(1000, Get(u => u).ReadinessPermille);
        Assert.Equal(388, Get(u => u with { Equipment = u.Equipment with { Condition = 388 } }).ReadinessPermille);
        Assert.Equal(410, Get(u => u with { Training = 410 }).ReadinessPermille);
        Assert.Equal(222, Get(u => u with { MoraleBaseline = 222 }).ReadinessPermille);
        Assert.Equal(540, Get(u => u with { Cohesion = 540, Fatigue = 301 }).ReadinessPermille);
        Assert.Equal(625, Get(u => u with { Fatigue = 375 }).ReadinessPermille);
        Assert.True(Get(u => u with { Fatigue = 1000 }).Issues.HasFlag(Exhausted));
        var partial = Get(u => u with { AuthorizedStrength = 400, Equipment = u.Equipment with { Equipped = 101 } });
        Assert.Equal(252, partial.ReadinessPermille);
        Assert.True(partial.Issues.HasFlag(Understrength));
        Assert.True(partial.Issues.HasFlag(MissingEquipment));
        var empty = Get(u => u with { Ammunition = [u.Ammunition[0] with { Remaining = 0 }, u.Ammunition[1]] });
        Assert.Equal(0, empty.ReadinessPermille);
        Assert.True(empty.Issues.HasFlag(EmptyAmmunition));
    }

    [Fact]
    public void ActualMarchAndArrivalRefreshReadinessWithoutMovingUnitsBetweenRosters()
    {
        var sim = Create(full: true);
        var initial = Status(sim);
        Assert.Same(initial, Status(sim));
        var late = sim.World.Calendar.CurrentTurnDays().Last();
        War.Submit(sim, CampaignCommand.Create(new("command:army/road"), sim.World.Entities.Single().Id, late,
            new MovementOrderPayload(War.ArmyA, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal,
                late, MovementFallback.Wait)));
        sim.ResolveTurn();
        var onRoad = Status(sim);
        Assert.True(onRoad.Marching);
        Assert.All(onRoad.Readiness, u =>
        {
            Assert.Equal(0, u.ReadinessPermille);
            Assert.True(u.Issues.HasFlag(Marching));
        });
        Assert.False(initial.Marching);
        sim = Replay(sim);
        sim.ResolveTurn();
        var arrived = Status(sim);
        Assert.False(arrived.Marching);
        Assert.Equal(Map.B, arrived.CurrentStopId);
        Assert.All(arrived.Readiness, u => Assert.Equal(1000, u.ReadinessPermille));
        Assert.Equal(Json(initial.Roster), Json(Status(Replay(sim)).Roster));
    }

    [Fact]
    public void LiveFoodUsesTheExistingThreeDayThresholdWithoutDuplicatingStores()
    {
        var opening = War.Initial(1800).World.CaptureSnapshot();
        var geo = opening.Geography;
        var army = Build(War.A, 1800, 6, 6, 6);
        CampaignSimulation WithRations(long supply, long daily) => Enable(new(WorldState.Restore(opening with
        {
            Geography = geo with { Armies = geo.Armies.Select(a => a.ArmyId == War.ArmyA
                ? a with { Supply = supply, DailySupplyDemand = daily } : a).ToArray() },
        })), army);
        foreach (var (stock, demand) in new[] { (6L, 2L), (long.MaxValue, long.MaxValue / 3) })
        {
            Assert.All(Status(WithRations(stock, demand)).Readiness, u => Assert.Equal(1000, u.ReadinessPermille));
            Assert.All(Status(WithRations(stock - 2, demand)).Readiness, u => Assert.True(u.Issues.HasFlag(InsufficientSupply)));
        }
        Assert.All(Status(WithRations(0, 0)).Readiness, u => Assert.True(u.Issues.HasFlag(InsufficientSupply)));
        var sim = WithRations(11, 2);
        var before = Status(sim);
        sim.ResolveTurn();
        var depleted = Status(Replay(sim));
        Assert.Equal(11, before.Supply);
        Assert.Equal(5, depleted.Supply);
        Assert.Equal(2, depleted.DailySupplyDemand);
        Assert.Equal(1800, depleted.StandingStrength);
        Assert.All(depleted.Readiness, u => Assert.True(u.Issues.HasFlag(InsufficientSupply)));
        Assert.Equal(Json(before.Roster), Json(depleted.Roster));
    }
}
