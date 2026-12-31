using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;
using static Simulation.Core.Tests.ConstructionDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ConstructionIntegrationTests
{
    private static CampaignSimulation Seed(FacilityKind[] existing, long stores = 10_000,
        int workshops = 20, int fields = 20, bool blockade = false, int skilledHouseholds = 20)
    {
        var initial = Pop.Domestic();
        var map = initial.Geography;
        var census = Pop.Open(initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == Map.A ? l with { Stores = stores } : l).ToArray(),
                Routes = map.Routes.Select(r => r.RouteId == Map.RoadAb && blockade ? r with
                    { ControlState = RouteControlState.Blockaded, ControllerId = War.B } : r).ToArray(),
            },
        }).World.CaptureSnapshot();
        if (skilledHouseholds != 20)
        {
            var valley = census.Population.Registers.Single(r => r.LocalityId == Pop.L1);
            var original = Assert.Single(valley.Groups);
            List<PopulationGroup> groups =
            [
                original with { RegisteredHouseholds = 20 - skilledHouseholds, SkilledPerHousehold = 0 },
            ];
            if (skilledHouseholds > 0)
                groups.Add(original with { GroupId = new("population:test/builders"), RegisteredHouseholds = skilledHouseholds });
            census = census with
            {
                Population = census.Population with
                {
                    Registers = census.Population.Registers.Select(r => r == valley ? r with { Groups = groups } : r).ToArray(),
                },
            };
        }
        var economic = Econ.Enable(new(WorldState.Restore(census)),
            Econ.Valley with { Workshops = workshops, FarmPlots = fields }, Econ.Port);
        var sim = Admin.Open(economic.World.CaptureSnapshot());
        Admin.Appoint(sim);
        return Enable(sim, new ConstructionSite(Pop.L1, existing, true));
    }

    private static CampaignCommand Ship(CampaignSimulation sim, long amount) => CampaignCommand.Create(
        new($"command:works/deliver/{sim.World.Calendar.TurnIndex}"), sim.World.Entities.Single().Id,
        sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.B, Map.A, [Map.RoadAb], TransportMode.Foot, amount));

    private static CampaignCommand Change(CampaignSimulation sim, EntityId controller, int acceptance, bool occupied = false)
    {
        var seat = sim.World.Geography.WarSeat(Map.A);
        return CampaignCommand.Create(new($"command:works/authority/{sim.World.Calendar.TurnIndex}"),
            sim.World.Entities.Single().Id, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, controller, seat.LegalAppointeeId, acceptance, seat.Claims, occupied),
            priority: -10);
    }

    private static void CheckStock(CampaignSimulation sim)
    {
        var bill = Econ.Last(sim, Pop.L1);
        var works = Report(sim);
        Assert.Equal(bill.Period, works.Period);
        Assert.Equal(works.WorkerDays, works.Materials);
        Assert.Equal(bill.OpeningStores + bill.Harvest + bill.ReliefReceived - bill.ReliefSent
            - bill.Consumed - works.Upkeep - works.Materials, bill.ClosingStores);
        Assert.Equal(bill.ClosingStores, sim.World.Geography.StoresAt(Map.A));
        Assert.True(bill.ClosingStores >= 0);
    }

    [Fact]
    public void WorkerDaysCompeteWithFieldsAndCraftsAndCompletionWaitsOneClose()
    {
        var idle = Seed([CountyOffice, Irrigation], workshops: 40);
        var busy = Seed([CountyOffice, Irrigation], workshops: 40);
        Econ.Close(idle);
        var order = Decide(busy, Build, MarketHall);
        var report = Report(busy);
        Assert.Equal(6, report.WorkerDays);
        Assert.Equal(6, report.Upkeep);
        Assert.Equal(30, Econ.Last(idle, Pop.L1).Harvest);
        Assert.Equal(27, Econ.Last(busy, Pop.L1).Harvest);
        Assert.Equal(120, Econ.Last(idle, Pop.L1).Crafts);
        Assert.Equal(114, Econ.Last(busy, Pop.L1).Crafts);
        Assert.Equal(0, Econ.Last(busy, Pop.L1).MarketSales);
        Assert.Equal(100, Pop.At(busy, Pop.L1).People);
        Assert.Equal(40, Pop.At(busy, Pop.L1).SkilledLabor);
        CheckStock(busy);

        Econ.Close(busy);
        Assert.Equal(order.ProjectId, Report(busy).CompletedProjectId);
        Assert.Equal(FacilityReason.Commissioning, Facility(busy, MarketHall).Reason);
        Assert.Equal(0, Econ.Last(busy, Pop.L1).MarketSales);
        CheckStock(busy);
        busy = Restore(busy);
        Econ.Close(busy, Econ.Policy(busy, Pop.L1));
        Assert.Equal(9, Report(busy).Upkeep);
        Assert.Equal(0, Report(busy).WorkerDays);
        Assert.True(Facility(busy, MarketHall).Operational);
        // Twenty households and forty workshops fill all fifty stalls each day.
        Assert.Equal(150, Econ.Last(busy, Pop.L1).MarketSales);
        Assert.Equal(37, busy.World.Economy.GetTreasury(War.A));
        Assert.Equal(500, Econ.Account(busy, Pop.L1).TaxRemainder);
        CheckStock(busy);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 3)]
    [InlineData(2, 6)]
    [InlineData(20, 6)]
    public void CrewsComeFromDistinctRegisteredHouseholds(int skilledHouseholds, int labour)
    {
        var sim = Seed([], skilledHouseholds: skilledHouseholds);
        Decide(sim, Build, CountyOffice);
        Assert.Equal(labour, Report(sim).WorkerDays);
        Assert.Equal(labour, Assert.Single(Seat(sim).Queue).WorkDone);
        if (labour == 0) Assert.Equal(FacilityReason.NoWorkers, Report(sim).BlockedBy);
        Assert.Equal(20, Pop.At(sim, Pop.L1).RegisteredHouseholds);
        CheckStock(sim);
        Restore(sim);
    }

    [Fact]
    public void ConstructionCannotUseAStoredUnitCoveringAFractionOfCivilianDemand()
    {
        var sim = Seed([], stores: 44);
        var migrant = new PopulationCommandPayload(PopulationAction.Migrate, War.A, Pop.L2,
            Pop.GroupB, 1, 0, Pop.L1, 0, Map.RoadAb);
        Econ.Close(sim, Pop.Order(sim, migrant), Order(sim, Build, CountyOffice));
        var bill = Econ.Last(sim, Pop.L1);
        Assert.Equal(36, bill.OpeningStores);
        Assert.Equal(104, Pop.At(sim, Pop.L1).People);
        Assert.Equal(31, bill.Demand);
        Assert.Equal(2, Econ.Account(sim, Pop.L1).DemandRemainder);
        Assert.Equal(4, Report(sim).Materials);
        Assert.Equal(0, bill.Shortfall);
        Assert.Equal(bill.Harvest + 1, bill.ClosingStores);
        CheckStock(sim);
        Restore(sim);
    }

    [Fact]
    public void OfficeMaintenancePrecedesDependentBuildingsAndUsesOnlyOpeningStocks()
    {
        var sim = Seed([MarketHall, Irrigation, CountyOffice], stores: 44);
        Econ.Close(sim);
        var bill = Econ.Last(sim, Pop.L1);
        Assert.Equal(36, bill.OpeningStores);
        Assert.Equal(30, bill.Consumed);
        Assert.Equal(6, Report(sim).Upkeep);
        Assert.True(Facility(sim, CountyOffice).Operational);
        Assert.True(Facility(sim, Irrigation).Operational);
        Assert.Equal(1, Facility(sim, MarketHall).MissedUpkeep);
        Assert.Equal(FacilityReason.InsufficientStores, Facility(sim, MarketHall).Reason);
        Assert.Equal(0, bill.MarketSales);
        CheckStock(sim);
        sim = Restore(sim);
        Econ.Close(sim, Ship(sim, 200));
        Assert.Equal(0, Facility(sim, MarketHall).MissedUpkeep);
        Assert.True(Facility(sim, MarketHall).Operational);
        Assert.Equal(12, Report(sim).Upkeep);
        CheckStock(sim);
    }

    [Fact]
    public void TwoUnpaidClosesDamageTheOfficeAndRepairRestoresItsExistingIdentity()
    {
        var sim = Seed([CountyOffice, MarketHall], stores: 40);
        var building = Facility(sim, CountyOffice).BuildingId;
        var project = Decide(sim, Build, Irrigation);
        Assert.Equal(0, Report(sim).Upkeep + Report(sim).Materials);
        Assert.Equal(1, Facility(sim, CountyOffice).MissedUpkeep);
        Assert.False(Facility(sim, CountyOffice).Damaged);
        Assert.Equal(FacilityReason.Prerequisite, Facility(sim, MarketHall).Reason);
        Assert.Equal(0, Facility(sim, MarketHall).MissedUpkeep);
        Assert.False(sim.Submit(Order(sim, Repair, CountyOffice)).IsValid);
        var failed = Assert.Single(Seat(sim).Queue);
        Assert.Equal(0, failed.WorkDone);
        Econ.Close(sim);
        Assert.True(Facility(sim, CountyOffice).Damaged);
        Assert.False(Facility(sim, MarketHall).Damaged);
        Assert.Equal(project.Revision + 1, Seat(sim).Revision);
        Assert.Equal(failed, Assert.Single(Seat(sim).Queue));
        CheckStock(sim);

        sim = Restore(sim);
        var repair = Order(sim, Repair, CountyOffice);
        Econ.Close(sim, repair, Ship(sim, 300));
        var head = Seat(sim).Queue[0];
        Assert.True(head.Repair);
        Assert.Equal(7, head.WorkRequired);
        Assert.Equal(6, head.WorkDone);
        Assert.Equal(failed, Seat(sim).Queue[1]);
        Assert.False(sim.Submit(Order(sim, Repair, CountyOffice)).IsValid);
        CheckStock(sim);

        Econ.Close(sim);
        Assert.Equal(1, Report(sim).Materials);
        Assert.Equal(head.ProjectId, Report(sim).CompletedProjectId);
        Assert.True(Report(sim).Repaired);
        Assert.Equal(FacilityReason.Commissioning, Facility(sim, CountyOffice).Reason);
        Assert.Equal(building, Facility(sim, CountyOffice).BuildingId);
        Assert.False(Facility(sim, CountyOffice).Damaged);
        Assert.Equal(failed, Assert.Single(Seat(sim).Queue));
        Assert.Equal(0, Econ.Last(sim, Pop.L1).MarketSales);
        CheckStock(sim);

        sim = Restore(sim);
        Econ.Close(sim);
        Assert.True(Facility(sim, CountyOffice).Operational);
        Assert.True(Facility(sim, MarketHall).Operational);
        Assert.True(Econ.Last(sim, Pop.L1).MarketSales > 0);
        Assert.Equal(6, Assert.Single(Seat(sim).Queue).WorkDone);
        CheckStock(sim);
        Restore(sim);
    }

    [Theory]
    [InlineData(VacancyReason.Dismissed)]
    [InlineData(VacancyReason.Unavailable)]
    [InlineData(VacancyReason.Death)]
    public void OfficerVacancyPreservesPartialWorkAndReappointmentResumesIt(VacancyReason reason)
    {
        var sim = Create(true, true, CountyOffice);
        Decide(sim, Build, Irrigation);
        var paused = Assert.Single(Seat(sim).Queue);
        Assert.Equal(6, paused.WorkDone);
        var prior = Admin.Seat(sim).Mandate.Appointment!.AppointmentId;
        if (reason == VacancyReason.Dismissed) Admin.Decide(sim, War.RulerA, AdministrationAction.Dismiss);
        else
        {
            ICharacterConditionAction loss = reason == VacancyReason.Death
                ? new ResolveCharacterDeathAction(War.CommanderA, CharacterConditionState.Default)
                : new EnterCharacterCustodyAction(War.CommanderA, CharacterConditionState.Default,
                    CharacterCustodyStatus.Captive, War.RulerB);
            Econ.Close(sim, CampaignCommand.Create(new("command:works/vacate"), CharacterConditionSystem.AuthoritativeActorId,
                sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(loss)));
        }
        Assert.Equal(reason, Admin.Seat(sim).Mandate.Vacancy);
        Assert.Equal(FacilityReason.NoAdministrator, Report(sim).BlockedBy);
        Assert.Equal(FacilityReason.NoAdministrator, Facility(sim, CountyOffice).Reason);
        Assert.Equal(0, Report(sim).Upkeep + Report(sim).Materials);
        Assert.Equal(paused, Assert.Single(Seat(sim).Queue));
        CheckStock(sim);
        sim = Restore(sim);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Nominate, Admin.Heir);
        Assert.Equal(paused, Assert.Single(Seat(sim).Queue));
        Admin.Decide(sim, Admin.Heir, AdministrationAction.Accept);
        Assert.NotEqual(prior, Admin.Seat(sim).Mandate.Appointment!.AppointmentId);
        Assert.Equal(paused.WorkDone + 8, Assert.Single(Seat(sim).Queue).WorkDone);
        Assert.Equal(4, Report(sim).Upkeep);
        CheckStock(sim);
        Restore(sim);
    }

    [Fact]
    public void EffectiveAcceptanceControlsOperationsAndARealGrantInvestmentCanRestoreThem()
    {
        var sim = Create(true, true, CountyOffice, Irrigation, MarketHall);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Grant, kind: GrantKind.Personal);
        Econ.Close(sim, Econ.Policy(sim, Pop.L1, 250));
        Assert.Equal(10, sim.World.Administration.GetBalance(War.CommanderA));
        Econ.Close(sim, Change(sim, War.A, 250));
        Assert.Equal(FacilityReason.LowAcceptance, Facility(sim, CountyOffice).Reason);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).MarketSales);
        Assert.Equal(0, Report(sim).Upkeep);
        Assert.True(Seat(sim).Authorized);
        Assert.NotNull(Admin.Seat(sim).Mandate.Appointment);
        var blocked = Econ.Last(sim, Pop.L1);
        Admin.Decide(sim, War.CommanderA, AdministrationAction.Invest);
        Assert.Equal(250, sim.World.Geography.AcceptanceAt(Map.A));
        Assert.Equal(300, Admin.Statement(sim).EffectiveAcceptance);
        Assert.True(Facility(sim, CountyOffice).Operational);
        Assert.True(Facility(sim, Irrigation).Operational);
        Assert.True(Facility(sim, MarketHall).Operational);
        Assert.True(Econ.Last(sim, Pop.L1).MarketSales > 0);
        Assert.True(Econ.Last(sim, Pop.L1).Harvest > blocked.Harvest);
        CheckStock(sim);
        Restore(sim);
    }

    [Fact]
    public void BlockadePreventsCommerceWithoutBlockingLocalIrrigation()
    {
        var open = Seed([CountyOffice, Irrigation, MarketHall]);
        var closed = Seed([CountyOffice, Irrigation, MarketHall], blockade: true);
        var missing = Seed([CountyOffice]);
        foreach (var sim in new[] { open, closed, missing }) Econ.Close(sim, Econ.Policy(sim, Pop.L1));
        var productive = Econ.Last(open, Pop.L1);
        var isolated = Econ.Last(closed, Pop.L1);
        var dry = Econ.Last(missing, Pop.L1);
        Assert.Equal(120, productive.MarketSales);
        Assert.Equal(30, productive.TaxCollected);
        Assert.Equal(0, isolated.MarketSales);
        Assert.Equal(0, isolated.TaxCollected);
        Assert.Equal(0, dry.MarketSales);
        Assert.Equal(FacilityReason.Disconnected, Facility(closed, MarketHall).Reason);
        Assert.Equal(FacilityReason.Disconnected, Report(closed).TradeBlockedBy);
        Assert.Equal(FacilityReason.NotBuilt, Report(missing).TradeBlockedBy);
        Assert.Equal(FacilityReason.None, Report(open).TradeBlockedBy);
        Assert.Equal(0, Facility(closed, MarketHall).MissedUpkeep);
        Assert.Equal(6, Report(closed).Upkeep);
        Assert.Equal(productive.Harvest, isolated.Harvest);
        Assert.True(isolated.Harvest > dry.Harvest);
        foreach (var sim in new[] { open, closed, missing }) Restore(sim);
    }

    [Fact]
    public void UnirrigatedOddSizedLandKeepsTheLastPartialPlot()
    {
        var dry = Seed([CountyOffice], fields: 7);
        var wet = Seed([CountyOffice, Irrigation], fields: 7);
        var carry = Econ.Account(dry, Pop.L1).HarvestRemainder;
        Assert.Equal(carry, Econ.Account(wet, Pop.L1).HarvestRemainder);
        foreach (var sim in new[] { dry, wet })
        {
            Econ.Close(sim);
            var plots = sim == dry ? 4 : 7;
            Assert.Equal(plots * 3L * 500 * 2_000 + carry,
                Econ.Last(sim, Pop.L1).Harvest * 2_000_000 + Econ.Account(sim, Pop.L1).HarvestRemainder);
            CheckStock(sim);
        }
    }

    [Fact]
    public void BothParticipatingEndpointsNeedTheirOwnMarket()
    {
        var sim = Admin.Create();
        Admin.Appoint(sim);
        foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
        {
            var request = new AdministrationCommandPayload(action, War.A, Pop.L2,
                sim.World.Administration.GetLocality(Pop.L2)!.Mandate.Revision,
                action == AdministrationAction.Nominate ? Admin.Heir : null);
            Econ.Close(sim, CampaignCommand.Create(new($"command:works/port/{(int)action}"),
                action == AdministrationAction.Nominate ? War.RulerA : Admin.Heir, sim.World.Calendar.Date, request));
        }
        sim = Enable(sim, new(Pop.L1, [CountyOffice, MarketHall], true), new(Pop.L2, [CountyOffice], true));
        ConstructionStatement PortReport() => sim.World.Construction.GetLocality(Pop.L2)!.LastStatement!;
        Econ.Close(sim);
        Assert.True(Facility(sim, MarketHall).Operational);
        Assert.Equal(FacilityReason.PartnerUnavailable, Report(sim).TradeBlockedBy);
        Assert.Equal(FacilityReason.NotBuilt, PortReport().TradeBlockedBy);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).MarketSales);
        Assert.Equal(0, Econ.Last(sim, Pop.L2).MarketSales);
        var order = CampaignCommand.Create(new("command:works/port/market"), War.RulerA, sim.World.Calendar.Date,
            new ConstructionCommandPayload(Build, War.A, Pop.L2, 0, MarketHall));
        Econ.Close(sim, order);
        Econ.Close(sim);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).MarketSales);
        Assert.Equal(FacilityReason.PartnerUnavailable, Report(sim).TradeBlockedBy);
        Assert.Equal(FacilityReason.Commissioning, PortReport().TradeBlockedBy);
        sim = Restore(sim);
        Econ.Close(sim);
        Assert.Equal(FacilityReason.None, Report(sim).TradeBlockedBy);
        Assert.Equal(FacilityReason.None, PortReport().TradeBlockedBy);
        Assert.True(Econ.Last(sim, Pop.L1).MarketSales > 0);
        Assert.True(Econ.Last(sim, Pop.L2).MarketSales > 0);
        Restore(sim);
    }

    [Fact]
    public void ADisconnectedMarketCanRemainQueuedWithoutEitherSpendingOrReceivingFreeWork()
    {
        var sim = Seed([CountyOffice], blockade: true);
        var started = Decide(sim, Build, MarketHall);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(FacilityReason.Disconnected, Report(sim).BlockedBy);
            Assert.Equal(0, Report(sim).Materials);
            var job = Assert.Single(Seat(sim).Queue);
            Assert.Equal(started.ProjectId, job.ProjectId);
            Assert.Equal(0, job.WorkDone);
            Assert.True(Facility(sim, CountyOffice).Operational);
            CheckStock(sim);
            Econ.Close(sim);
        }
        Restore(sim);
    }

    [Fact]
    public void ACoupCancelsAnOrderByTheFormerExecutiveAtResolution()
    {
        var ready = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var economic = Econ.Enable(Pop.Open(ready), Econ.Valley, Econ.Port);
        var civil = AdministrationWorldSnapshot.Open(economic.World, [new(Pop.L1)], [new(Crisis.Gatekeeper, 800, 900)]);
        var governed = new CampaignSimulation(WorldState.Restore(economic.World.CaptureSnapshot() with { Administration = civil }));
        var sim = Enable(governed, new ConstructionSite(Pop.L1, [], false));
        var pending = Order(sim, Authorize);
        Econ.Close(sim, pending, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch, priority: -1));
        Assert.Equal(Crisis.Leader, sim.World.Wars.GetExecutive(War.A));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.False(Seat(sim).Authorized);
        Assert.False(sim.Submit(Order(sim, Authorize)).IsValid);
        Econ.Close(sim, Order(sim, Authorize) with { IssuingActor = Crisis.Leader });
        Assert.True(Seat(Restore(sim)).Authorized);
    }

    [Fact]
    public void PeacefulHandoverInvalidatesAuthorityButDoesNotDamageStructures()
    {
        var sim = Create(true, true, CountyOffice);
        Decide(sim, Build, Irrigation);
        var queue = Assert.Single(Seat(sim).Queue);
        var pending = Order(sim, Cancel, project: queue.ProjectId);
        var revision = Seat(sim).Revision;
        Econ.Close(sim, Change(sim, War.B, 500), pending);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.Equal(War.B, sim.World.Geography.ControllerAt(Map.A));
        Assert.False(Seat(sim).Authorized);
        Assert.False(Facility(sim, CountyOffice).Damaged);
        Assert.Equal(0, Report(sim).Materials + Report(sim).Upkeep);
        Assert.Equal(queue, Assert.Single(Seat(sim).Queue));
        Assert.Equal(revision + 1, Seat(sim).Revision);
        Assert.False(sim.Submit(Order(sim, Authorize)).IsValid);
        var approve = Order(sim, Authorize) with
        {
            IssuingActor = War.RulerB,
            Payload = new ConstructionCommandPayload(Authorize, War.B, Pop.L1, Seat(sim).Revision),
        };
        Econ.Close(sim, approve);
        Assert.Equal(FacilityReason.NoAdministrator, Report(sim).BlockedBy);
        Assert.Equal(queue, Assert.Single(Seat(sim).Queue));
        Restore(sim);
    }

    [Theory]
    [InlineData(PeaceTerms.KeepControl)]
    [InlineData(PeaceTerms.RestoreDefender)]
    public void BattleDamagesTheOfficeOnceAndPeaceAllowsTheCurrentHolderToRecoverTheSameWorks(PeaceTerms terms)
    {
        var economy = Econ.Enable(Pop.Open(War.Initial().World.CaptureSnapshot()), Econ.Valley, Econ.Port);
        var civil = AdministrationWorldSnapshot.Open(economy.World, [new(Pop.L2)],
            [new(War.CommanderB, 1_000, 1_000), new(War.Gatekeeper(War.B), 900, 900), new(War.Gatekeeper(War.A), 900, 900)]);
        var sim = new CampaignSimulation(WorldState.Restore(economy.World.CaptureSnapshot() with { Administration = civil }));
        LocalConstruction Port() => sim.World.Construction.GetLocality(Pop.L2)!;
        FacilityState Office() => Port().Facilities.Single(f => f.Kind == CountyOffice);
        CampaignCommand Works(EntityId faction, ConstructionAction action, FacilityKind? kind = null) =>
            CampaignCommand.Create(new($"command:port/works/{sim.World.Calendar.TurnIndex}"), War.Ruler(faction),
                sim.World.Calendar.Date, new ConstructionCommandPayload(action, faction, Pop.L2, Port().Revision, kind));
        void Appoint(EntityId faction, EntityId official)
        {
            foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
            {
                var request = new AdministrationCommandPayload(action, faction, Pop.L2,
                    sim.World.Administration.GetLocality(Pop.L2)!.Mandate.Revision,
                    action == AdministrationAction.Nominate ? official : null);
                Econ.Close(sim, CampaignCommand.Create(new($"command:port/appoint/{sim.World.Calendar.TurnIndex}"),
                    action == AdministrationAction.Nominate ? War.Ruler(faction) : official, sim.World.Calendar.Date, request));
            }
            Assert.Equal(official, sim.World.Administration.GetLocality(Pop.L2)!.Mandate.Appointment!.CharacterId);
        }
        void Reload()
        {
            var snapshot = sim.World.CaptureSnapshot();
            sim = new CampaignSimulation(WorldState.Restore(snapshot));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        }

        Appoint(War.B, War.CommanderB);
        sim = Enable(sim, new ConstructionSite(Pop.L2, [CountyOffice], true));
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Submit(sim, Works(War.B, Build, Irrigation));
        War.Decide(sim, War.B, WarAction.Fight);
        var job = Assert.Single(Port().Queue);
        Assert.True(job.WorkDone > 0);
        var id = Office().BuildingId;
        Assert.True(Office().Operational);
        long stock = sim.World.Geography.StoresAt(Map.B)!.Value;
        long revision = Port().Revision;
        var victory = War.Decide(sim, War.A, WarAction.Resolve);
        Assert.Equal(WarSide.Attack, victory.Result.Result!.Winner);
        Assert.Equal(War.CommanderB, victory.Result.Result.Capture!.PrisonerId);
        Assert.True(sim.World.Geography.WarSeat(Map.B).Occupied);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.B));
        Assert.Null(sim.World.Administration.GetLocality(Pop.L2)!.Mandate.Appointment);
        Assert.Equal(revision + 1, Port().Revision);
        Assert.Equal(stock, Econ.Last(sim, Pop.L2).OpeningStores);
        Assert.True(Office().Damaged);
        Assert.False(Port().Authorized);
        Assert.Equal(job, Assert.Single(Port().Queue));
        Assert.False(sim.Submit(Works(War.A, Authorize)).IsValid);
        Assert.False(sim.Submit(Works(War.B, Authorize)).IsValid);
        Assert.Equal(FacilityReason.Occupied, Port().LastStatement!.BlockedBy);
        Reload();

        War.Decide(sim, War.A, WarAction.ProposePeace, terms: terms);
        Assert.Equal(revision + 1, Port().Revision);
        War.Decide(sim, War.B, WarAction.AcceptPeace);
        var holder = terms == PeaceTerms.KeepControl ? War.A : War.B;
        Assert.Equal(holder, sim.World.Geography.ControllerAt(Map.B));
        Assert.False(sim.World.Geography.WarSeat(Map.B).Occupied);
        Assert.Equal(revision + 2, Port().Revision);
        Assert.True(Office().Damaged);
        Assert.Equal(id, Office().BuildingId);
        Assert.Equal(job, Assert.Single(Port().Queue));
        Assert.False(Port().Authorized);
        Reload();

        Appoint(holder, War.Gatekeeper(holder));
        Assert.Equal(FacilityReason.Unauthorized, Port().LastStatement!.BlockedBy);
        Econ.Close(sim, Works(holder, Authorize));
        Assert.Equal(FacilityReason.Prerequisite, Port().LastStatement!.BlockedBy);
        Assert.Equal(job, Assert.Single(Port().Queue));
        Econ.Close(sim, Works(holder, Repair, CountyOffice));
        if (Office().Damaged) Econ.Close(sim);
        Assert.True(Port().LastStatement!.Repaired);
        Assert.Equal(CountyOffice, Port().LastStatement!.CompletedKind);
        Assert.Equal(FacilityReason.Commissioning, Office().Reason);
        Assert.Equal(job, Assert.Single(Port().Queue));
        Reload();
        Econ.Close(sim);
        Assert.Equal(id, Office().BuildingId);
        Assert.True(Office().Operational);
        var resumed = Assert.Single(Port().Queue);
        Assert.Equal(job.ProjectId, resumed.ProjectId);
        Assert.True(resumed.WorkDone > job.WorkDone);
        Reload();
    }

    [Fact]
    public void SustainingTheSameWorksForFiftyTwoWeeksDependsOnLocalAcceptance()
    {
        CampaignSimulation Year(int acceptance)
        {
            var sim = Seed([], stores: 1_000);
            var first = sim.World.Calendar.Date;
            var tasks = new[] { CountyOffice, Irrigation, MarketHall };
            for (int i = 0; i < 104; i++)
            {
                if (i == 0) War.Submit(sim, Change(sim, War.A, acceptance));
                if (i < tasks.Length) Decide(sim, Build, tasks[i]);
                else Econ.Close(sim);
                CheckStock(sim);
                if (i == 8) Assert.All(Seat(sim).Facilities, f => Assert.True(f.Operational));
                if (i == 51) sim = Restore(sim);
            }
            Assert.Equal(first.AddDays(364), sim.World.Calendar.Date);
            Assert.Equal(100, Pop.At(sim, Pop.L1).People);
            return Restore(sim);
        }

        var strained = Year(500);
        var sustained = Year(800);
        Assert.Equal(3, Seat(strained).Facilities.Count);
        Assert.Equal(3, Seat(sustained).Facilities.Count);
        Assert.True(Facility(strained, CountyOffice).Damaged);
        Assert.Equal(FacilityReason.Prerequisite, Facility(strained, Irrigation).Reason);
        Assert.Equal(0, Econ.Last(strained, Pop.L1).ClosingStores);
        Assert.Equal(0, Econ.Last(strained, Pop.L1).MarketSales);
        Assert.All(Seat(sustained).Facilities, f => Assert.True(f.Operational));
        Assert.True(Econ.Last(sustained, Pop.L1).ClosingStores > 1_000);
        Assert.True(Econ.Last(sustained, Pop.L1).MarketSales > 0);
    }
}
