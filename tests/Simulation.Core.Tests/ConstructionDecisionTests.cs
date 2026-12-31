using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ConstructionDecisionTests
{
    internal static CampaignSimulation Enable(CampaignSimulation sim, params ConstructionSite[] sites)
    {
        var snapshot = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(snapshot with
        {
            Construction = ConstructionWorldSnapshot.Open(snapshot.Calendar, sites),
        }));
    }

    internal static CampaignSimulation Create(bool appointed = true, bool authorized = true, params FacilityKind[] existing)
    {
        var sim = Admin.Create();
        if (appointed) Admin.Appoint(sim);
        return Enable(sim, new ConstructionSite(Pop.L1, existing, authorized));
    }

    internal static LocalConstruction Seat(CampaignSimulation sim) =>
        Assert.IsType<LocalConstruction>(sim.World.Construction.GetLocality(Pop.L1));

    internal static ConstructionStatement Report(CampaignSimulation sim) =>
        Assert.IsType<ConstructionStatement>(Seat(sim).LastStatement);

    internal static FacilityState Facility(CampaignSimulation sim, FacilityKind kind) =>
        Assert.Single(Seat(sim).Facilities, f => f.Kind == kind);

    internal static CampaignCommand Order(CampaignSimulation sim, ConstructionAction action,
        FacilityKind? kind = null, EntityId? project = null, string tag = "order") =>
        CampaignCommand.Create(new($"command:construction/{tag}/{(int)action}/{sim.World.Calendar.TurnIndex}"),
            War.RulerA, sim.World.Calendar.Date,
            new ConstructionCommandPayload(action, War.A, Pop.L1, Seat(sim).Revision, kind, project));

    internal static ConstructionDecidedEventPayload Decide(CampaignSimulation sim, ConstructionAction action,
        FacilityKind? kind = null, EntityId? project = null, string tag = "order")
    {
        var order = Order(sim, action, kind, project, tag);
        var revision = Seat(sim).Revision;
        Econ.Close(sim, order);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var result = Assert.IsType<ConstructionDecidedEventPayload>(item.Payload);
        Assert.Equal(ConstructionSystem.CommandType, order.CommandType);
        Assert.Equal(ConstructionSystem.EventType, item.EventType);
        Assert.Equal(ConstructionSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        Assert.Equal(ConstructionSystem.Version, result.ContractVersion);
        Assert.Equal(order.IssuingActor, result.ActorId);
        Assert.Equal(order.CommandId, result.CommandId);
        Assert.Equal(order.Payload, result.Request);
        Assert.Equal(revision + 1, result.Revision);
        if (action is Build or Repair)
            Assert.Equal(ConstructionSystem.ProjectId(Pop.L1, order.CommandId), result.ProjectId);
        return result;
    }

    internal static CampaignSimulation Restore(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var replay = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        var state = Seat(sim);
        var restored = Seat(replay);
        Assert.Equal(state.Facilities.ToArray(), restored.Facilities.ToArray());
        Assert.Equal(state.Queue.ToArray(), restored.Queue.ToArray());
        Assert.Equal(state, restored with { Facilities = state.Facilities, Queue = state.Queue });
        Assert.Equal(sim.World.Population.GetSeat(Pop.L1), replay.World.Population.GetSeat(Pop.L1));
        Assert.Equal(Econ.Account(sim, Pop.L1), Econ.Account(replay, Pop.L1));
        return replay;
    }

    [Fact]
    public void SitesRequireExplicitCivilActivationAndUniqueConsistentBuildings()
    {
        var bare = Econ.Create();
        Assert.Null(bare.World.Construction.GetLocality(Pop.L1));
        Assert.Empty(bare.World.CaptureSnapshot().Construction.Sites);
        var site = new ConstructionSite(Pop.L1, [CountyOffice], true);
        Assert.Throws<SimulationValidationException>(() => Enable(bare, site));

        var civil = Admin.Create();
        ConstructionSite[][] invalid =
        [
            [site, site], [site with { LocalityId = new("locality:test/unknown") }],
            [site with { Existing = [CountyOffice, CountyOffice] }],
            [site with { Existing = [Irrigation] }], [site with { Existing = [MarketHall] }],
            [site with { Existing = [(FacilityKind)99] }], [site with { Existing = null! }],
        ];
        foreach (var sites in invalid)
            Assert.Throws<SimulationValidationException>(() => Enable(civil, sites));

        FacilityKind[] buildings = [MarketHall, CountyOffice];
        var sim = Enable(civil, site with { Existing = buildings });
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        buildings[0] = Irrigation;
        Assert.Equal(checksum, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        var other = Enable(civil, site with { Existing = [CountyOffice, MarketHall] });
        Assert.Equal(checksum, SimulationChecksum.Compute(other.World.CaptureSnapshot()));
        Assert.Equal(ConstructionSystem.BuildingId(Pop.L1, MarketHall), Facility(sim, MarketHall).BuildingId);
        Assert.Null(sim.World.Construction.GetLocality(Pop.L2));
    }

    [Fact]
    public void LocationLimitsApplyToOpeningStructuresAndLaterOrders()
    {
        var valley = Econ.Valley with { FarmPlots = 0, MarketStalls = 0 };
        var sim = Admin.Open(Econ.Enable(Pop.Create(), valley, Econ.Port).World.CaptureSnapshot());
        Admin.Appoint(sim);
        var office = new ConstructionSite(Pop.L1, [CountyOffice], true);
        var enabled = Enable(sim, office);
        foreach (var kind in new[] { Irrigation, MarketHall })
        {
            Assert.Throws<SimulationValidationException>(() => Enable(sim, office with { Existing = [CountyOffice, kind] }));
            Assert.False(enabled.Submit(Order(enabled, Build, kind)).IsValid);
        }
        var noRoad = Admin.Open(Econ.Enable(Pop.Create(), Econ.Valley with { TradeRouteId = null },
            Econ.Port with { TradeRouteId = null }).World.CaptureSnapshot());
        Admin.Appoint(noRoad);
        var isolated = Enable(noRoad, office);
        Assert.False(isolated.Submit(Order(isolated, Build, MarketHall)).IsValid);
        Assert.True(isolated.Submit(Order(isolated, Build, Irrigation)).IsValid);
    }

    [Fact]
    public void OnlyTheCurrentExecutiveCanIssueWellFormedCivilWorksOrders()
    {
        var sim = Create();
        Admin.Decide(sim, War.RulerA, AdministrationAction.Delegate);
        var original = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var valid = Order(sim, Build, CountyOffice);
        var r = Assert.IsType<ConstructionCommandPayload>(valid.Payload);
        CampaignCommand[] invalid =
        [
            valid with { IssuingActor = War.CommanderA }, valid with { IssuingActor = War.RulerB },
            valid with { IssuingActor = Admin.Alternate }, valid with { Phase = ResolutionPhase.BackgroundCommit },
            valid with { Phase = ResolutionPhase.Economy }, valid with { Payload = r with { FactionId = War.B } },
            valid with { Payload = r with { LocalityId = Pop.L2 } }, valid with { Payload = r with { ExpectedRevision = -1 } },
            valid with { Payload = r with { ExpectedRevision = 1 } }, valid with { Payload = r with { Action = (ConstructionAction)99 } },
            valid with { Payload = r with { Kind = null } }, valid with { Payload = r with { Kind = (FacilityKind)99 } },
            valid with { Payload = r with { ProjectId = new("construction:test/unrelated") } },
            Order(sim, Authorize), Order(sim, Suspend, CountyOffice), Order(sim, Repair, CountyOffice),
            Order(sim, Cancel), Order(sim, Cancel, project: new("construction:test/missing")),
            Order(sim, Build, Irrigation), Order(sim, Build, MarketHall),
        ];
        foreach (var order in invalid) Assert.False(sim.Submit(order).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(original, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Econ.Close(sim, valid);
        Assert.Single(Seat(sim).Queue);
    }

    [Fact]
    public void ProgressUsesElapsedDaysAndCompletionDoesNotChargeOrOperateTwice()
    {
        var sim = Create();
        var opening = sim.World.Geography.StoresAt(Map.A)!.Value;
        var project = Decide(sim, Build, CountyOffice);
        var first = Report(sim);
        var halfway = Seat(sim);
        var active = Assert.Single(halfway.Queue);
        Assert.Equal(project.ProjectId, active.ProjectId);
        Assert.Equal(14, active.WorkRequired);
        Assert.Equal(6, active.WorkDone);
        Assert.Equal(3, first.Period.DaysInCurrentTurn);
        Assert.Equal(6, first.WorkerDays);
        Assert.Equal(6, first.Materials);
        Assert.Equal(0, first.Upkeep);
        Assert.Null(first.CompletedProjectId);
        Assert.Equal(project.Revision, halfway.Revision);
        Assert.False(sim.Submit(Order(sim, Build, CountyOffice)).IsValid);
        var balance = Econ.Last(sim, Pop.L1);
        Assert.Equal(opening - 6 + balance.Harvest - balance.Consumed, balance.ClosingStores);

        var restored = Restore(sim);
        Assert.Equal(Econ.Close(sim), Econ.Close(restored));
        var second = Report(restored);
        Assert.Equal(4, second.Period.DaysInCurrentTurn);
        Assert.Equal(8, second.WorkerDays);
        Assert.Equal(8, second.Materials);
        Assert.Equal(0, second.Upkeep);
        Assert.Equal(project.ProjectId, second.CompletedProjectId);
        Assert.Equal(CountyOffice, second.CompletedKind);
        Assert.False(second.Repaired);
        Assert.Equal(FacilityReason.Commissioning, Facility(restored, CountyOffice).Reason);
        Assert.False(Facility(restored, CountyOffice).Operational);
        Assert.Empty(Seat(restored).Queue);
        Assert.Equal(project.Revision + 1, Seat(restored).Revision);
        Assert.Equal(6, Assert.Single(halfway.Queue).WorkDone);
        Assert.False(restored.Submit(Order(restored, Build, CountyOffice)).IsValid);
        Assert.False(restored.Submit(Order(restored, Repair, CountyOffice)).IsValid);

        restored = Restore(restored);
        Econ.Close(restored);
        Assert.True(Facility(restored, CountyOffice).Operational);
        Assert.Equal(3, Report(restored).Upkeep);
        Assert.Equal(0, Report(restored).Materials);
        Assert.Null(Report(restored).CompletedProjectId);
        Assert.Equal(project.Revision + 1, Seat(restored).Revision);
    }

    [Fact]
    public void ACancelledPrerequisiteLeavesItsDependentWaitingAndRebuildingTheOfficeUnblocksIt()
    {
        var sim = Create(appointed: false);
        var office = Decide(sim, Build, CountyOffice);
        var canal = Decide(sim, Build, Irrigation);
        Assert.Equal(new[] { CountyOffice, Irrigation }, Seat(sim).Queue.Select(p => p.Kind));
        Assert.False(sim.Submit(Order(sim, Build, Irrigation)).IsValid);
        Assert.False(sim.Submit(Order(sim, Cancel, Irrigation, canal.ProjectId)).IsValid);
        Decide(sim, Cancel, project: office.ProjectId);
        Assert.Equal(canal.ProjectId, Assert.Single(Seat(sim).Queue).ProjectId);
        Admin.Appoint(sim);
        Assert.Equal(FacilityReason.Prerequisite, Report(sim).BlockedBy);
        Assert.Equal(0, Assert.Single(Seat(sim).Queue).WorkDone);
        var retry = Decide(sim, Build, CountyOffice);
        Assert.NotEqual(office.ProjectId, retry.ProjectId);
        Assert.Equal(retry.ProjectId, Seat(sim).Queue[0].ProjectId);
        Assert.Equal(0, Seat(sim).Queue[1].WorkDone);
        Econ.Close(sim);
        Assert.Equal(retry.ProjectId, Report(sim).CompletedProjectId);
        Assert.Equal(0, Assert.Single(Seat(sim).Queue).WorkDone);
        sim = Restore(sim);
        Econ.Close(sim);
        Assert.True(Assert.Single(Seat(sim).Queue).WorkDone > 0);
    }

    [Fact]
    public void APolicyPausePreservesTheQueueAndCancellationNeverRefundsSpentMaterials()
    {
        var sim = Create(authorized: false);
        Assert.False(Seat(sim).Authorized);
        Assert.False(sim.Submit(Order(sim, Build, CountyOffice)).IsValid);
        Assert.False(sim.Submit(Order(sim, Suspend)).IsValid);
        Decide(sim, Authorize);
        var project = Decide(sim, Build, CountyOffice);
        var worked = Assert.Single(Seat(sim).Queue);
        Assert.Equal(8, worked.WorkDone);
        Decide(sim, Suspend);
        Assert.Equal(FacilityReason.Unauthorized, Report(sim).BlockedBy);
        Assert.Equal(worked, Assert.Single(Seat(sim).Queue));
        Assert.Equal(0, Report(sim).Upkeep + Report(sim).Materials);
        Assert.False(sim.Submit(Order(sim, Build, MarketHall)).IsValid);
        var before = sim.World.Geography.StoresAt(Map.A)!.Value;
        Decide(sim, Cancel, project: project.ProjectId);
        var end = Econ.Last(sim, Pop.L1);
        Assert.Equal(before + end.Harvest - end.Consumed, end.ClosingStores);
        Assert.Equal(0, Report(sim).WorkerDays);
        Assert.Empty(Seat(sim).Queue);
        Decide(sim, Authorize);
        Assert.False(sim.Submit(Order(sim, Cancel, project: project.ProjectId)).IsValid);
        Restore(sim);
    }

    [Fact]
    public void ConflictingRequestsResolveOnceAndIndependentlyOfSubmissionOrder()
    {
        SimulationChecksum Run(bool reversed)
        {
            var sim = Create(true, true, CountyOffice);
            var crop = Order(sim, Build, Irrigation) with { Priority = -1 };
            var market = Order(sim, Build, MarketHall, tag: "late");
            Econ.Close(sim, reversed ? [market, crop] : [crop, market]);
            var started = Assert.Single(sim.RecentEvents, e => e.Payload is ConstructionDecidedEventPayload);
            Assert.Equal(crop.CommandId, started.CausalId);
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == market.CommandId).Payload);
            Assert.Equal(6, Assert.Single(Seat(sim).Queue).WorkDone);
            Assert.Equal(6, Report(sim).Materials);
            Assert.Equal(3, Report(sim).Upkeep);
            return SimulationChecksum.Compute(Restore(sim).World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void AlteredProjectsAndBackgroundOrdersCannotCreateFreeProgress()
    {
        var sim = Create();
        var before = sim.World.CaptureSnapshot();
        var order = Order(sim, Build, CountyOffice);
        Econ.Close(sim, order);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var p = Assert.IsType<ConstructionDecidedEventPayload>(item.Payload);
        var replay = WorldState.Restore(before);
        foreach (var altered in new[]
        {
            item with { Priority = -1 }, item with { CausalId = null }, item with { AffectedIds = [] },
            item with { Payload = p with { Revision = p.Revision + 1 } },
            item with { Payload = p with { ProjectId = new("construction:test/fake") } },
            item with { Payload = p with { Request = p.Request with { Kind = Irrigation } } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(altered));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        var target = Create();
        War.Submit(target, Order(target, Build, CountyOffice));
        var queued = SimulationChecksum.Compute(target.World.CaptureSnapshot());
        Assert.Throws<SimulationValidationException>(() => target.ResolveTurn([item with { Phase = ResolutionPhase.BackgroundCommit }]));
        Assert.Equal(queued, SimulationChecksum.Compute(target.World.CaptureSnapshot()));
        Assert.Empty(target.RecentEvents);
        replay.Apply(item);
        var project = Assert.Single(replay.Construction.GetLocality(Pop.L1)!.Queue);
        Assert.Equal(0, project.WorkDone);
        var close = Assert.Single(sim.RecentEvents, e => e.Payload is EconomyClosedEventPayload);
        var receipt = Assert.IsType<EconomyClosedEventPayload>(close.Payload);
        var afterOrder = SimulationChecksum.Compute(replay.CaptureSnapshot());
        Assert.Throws<SimulationValidationException>(() => replay.Apply(close with
        {
            Payload = receipt with { Harvest = receipt.Harvest + 1 },
        }));
        Assert.Equal(afterOrder, SimulationChecksum.Compute(replay.CaptureSnapshot()));
        replay.Apply(close);
        Assert.Equal(6, Assert.Single(replay.Construction.GetLocality(Pop.L1)!.Queue).WorkDone);
        Assert.Equal(sim.World.Geography.StoresAt(Map.A), replay.Geography.StoresAt(Map.A));
    }
}
