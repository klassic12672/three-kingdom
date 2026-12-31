using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EconomyDecisionTests
{
    internal static readonly EconomySite Valley = new(Pop.L1, 20, 20, 50, Map.RoadAb);
    internal static readonly EconomySite Port = new(Pop.L2, 10, 10, 50, Map.RoadAb);

    internal static CampaignSimulation Enable(CampaignSimulation sim, params EconomySite[] sites)
    {
        var initial = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(initial with { Economy = EconomyWorldSnapshot.Open(initial.Calendar, sites) }));
    }

    internal static CampaignSimulation Create() => Enable(Pop.Create(), Valley, Port);

    internal static LocalityEconomy Account(CampaignSimulation sim, EntityId id) =>
        Assert.IsType<LocalityEconomy>(sim.World.Economy.GetLocality(id));

    internal static LocalityStatement Last(CampaignSimulation sim, EntityId id) =>
        Assert.IsType<LocalityStatement>(Account(sim, id).LastStatement);

    internal static CampaignCommand Policy(CampaignSimulation sim, EntityId locality,
        int tax = 250, bool relief = false, string tag = "rate") =>
        CampaignCommand.Create(new($"command:economy/{tag}/{locality.Value.Replace(':', '/')}/{sim.World.Calendar.TurnIndex}"),
            War.RulerA, sim.World.Calendar.Date, new EconomicPolicyCommandPayload(
                War.A, locality, Account(sim, locality).Revision, tax, relief));

    internal static EconomyClosedEventPayload Close(CampaignSimulation sim, params CampaignCommand[] orders)
    {
        var period = sim.World.Calendar;
        foreach (var order in orders) War.Submit(sim, order);
        var events = sim.ResolveTurn();
        var closed = Assert.Single(events, e => e.Payload is EconomyClosedEventPayload);
        var receipt = Assert.IsType<EconomyClosedEventPayload>(closed.Payload);
        Assert.Same(events[^1], closed);
        Assert.True(closed.Phase > ResolutionPhase.WarReview);
        Assert.Equal(period.CurrentTurnDays().Last(), closed.ResolutionDate);
        Assert.Equal(EconomySystem.CloseEventId(closed.ResolutionDate), closed.EventId);
        Assert.Equal(EconomySystem.CloseId(closed.ResolutionDate), closed.CausalId);
        Assert.Equal(EconomySystem.CloseEvent, closed.EventType);
        Assert.Equal(EconomySystem.Version, receipt.ContractVersion);
        Assert.Equal(period, receipt.Period);
        Assert.Equal(period.NextTurn(), sim.World.Calendar);
        return receipt;
    }

    [Fact]
    public void EconomicOutputRequiresAnExplicitScenarioAndExactlyOneClosingPerTurn()
    {
        var inactive = Pop.Create();
        Assert.Empty(inactive.ResolveTurn());
        Assert.Null(inactive.World.Economy.GetLocality(Pop.L1));
        Assert.Equal(10_000, inactive.World.Geography.StoresAt(Map.A));

        var sim = Create();
        var first = Close(sim);
        var second = Close(sim);
        Assert.Equal(3, first.Period.DaysInCurrentTurn);
        Assert.Equal(4, second.Period.DaysInCurrentTurn);
        Assert.Equal(45, first.Harvest);
        Assert.Equal(60, second.Harvest);
        Assert.Equal(42, first.Consumed);
        Assert.Equal(56, second.Consumed);
        Assert.Equal(0, first.Shortfall + second.Shortfall);
        Assert.Equal(0, first.TaxCollected + second.TaxCollected);
        Assert.Equal(0, first.DisplacedHouseholds + second.DisplacedHouseholds);
        Assert.NotEqual(first.Checksum, second.Checksum);
        Assert.Equal(10_000, sim.World.Geography.StoresAt(Map.A));
        Assert.Equal(1_007, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, Account(sim, Pop.L1).Revision);
        Assert.Equal(2, sim.World.CaptureSnapshot().Economy.Closings.Count);
    }

    [Fact]
    public void EachSeatMustHaveACensusValidCapacitiesAndAReciprocalMarketLink()
    {
        var census = Pop.Create();
        EconomySite[][] invalid =
        [
            [Valley, Valley, Port], [Valley with { FarmPlots = -1 }, Port],
            [Valley with { Workshops = -1 }, Port], [Valley with { MarketStalls = -1 }, Port],
            [Valley with { FarmPlots = 1_000_001 }, Port], [Valley with { Workshops = 1_000_001 }, Port],
            [Valley with { MarketStalls = 1_000_001 }, Port],
            [Valley with { LocalityId = new("locality:test/c") }, Port],
            [Valley with { TradeRouteId = Map.RoadBc }, Port with { TradeRouteId = Map.RoadBc }],
            [Valley with { TradeRouteId = null }, Port], [Valley with { TradeRouteId = Map.SeasonalAc }, Port],
            [Valley with { TradeRouteId = new("route:test/absent") }, Port],
        ];
        foreach (var sites in invalid)
            Assert.Throws<SimulationValidationException>(() => Enable(census, sites));
        Assert.Throws<SimulationValidationException>(() => Enable(War.Initial(), Valley, Port));

        var remote = Enable(census, Valley with { TradeRouteId = null, FarmPlots = 1_000_000 });
        Close(remote);
        Assert.Equal(30, Last(remote, Pop.L1).Harvest);
        Assert.Equal(0, Last(remote, Pop.L1).MarketSales);
    }

    [Fact]
    public void TaxPolicyUsesRegisteredLabourAndRealizedSalesWithoutCreditingCourtOrTreatyFunds()
    {
        var sim = Create();
        var reserve = sim.World.SubfactionGovernance.GetReserve(War.A);
        var diplomacy = sim.World.Diplomacy.GetBalance(War.A);
        var order = Policy(sim, Pop.L1);
        var receipt = Close(sim, order);
        var accepted = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var policy = Assert.IsType<EconomicPolicySetEventPayload>(accepted.Payload);
        Assert.Equal(EconomySystem.PolicyEventId(order.IssuedDate, order.CommandId), accepted.EventId);
        Assert.Equal(EconomySystem.PolicyCommand, order.CommandType);
        Assert.Equal(EconomySystem.PolicyEvent, accepted.EventType);
        Assert.Equal(order.Payload, policy.Request);
        Assert.Equal(War.RulerA, policy.ActorId);
        var account = Account(sim, Pop.L1);
        var bill = Last(sim, Pop.L1);
        Assert.Equal(1, account.Revision);
        Assert.Equal(250, bill.TaxPermille);
        Assert.Equal(10_000, bill.OpeningStores);
        Assert.Equal(26, bill.Harvest);
        Assert.Equal(500_000, account.HarvestRemainder);
        Assert.Equal(60, bill.Crafts);
        Assert.Equal(120, bill.MarketSales);
        Assert.Equal(30, bill.TaxCollected);
        Assert.Equal(30, receipt.TaxCollected);
        Assert.Equal(30, bill.Demand);
        Assert.Equal(bill.Demand, bill.Consumed);
        Assert.Equal(9_996, bill.ClosingStores);
        Assert.Equal(bill.ClosingStores, sim.World.Population.GetSeat(Pop.L1)!.Stores);
        Assert.Equal(30, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(0, sim.World.Economy.GetTreasury(War.B));

        Close(sim);
        Assert.Equal(35, Last(sim, Pop.L1).Harvest);
        Assert.Equal(70, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(reserve, sim.World.SubfactionGovernance.GetReserve(War.A));
        Assert.Equal(diplomacy, sim.World.Diplomacy.GetBalance(War.A));
        Assert.Equal(1, Account(sim, Pop.L1).Revision);
        Assert.Equal(9_996, bill.ClosingStores);
    }

    [Fact]
    public void FractionalHarvestAndRevenueCarryThroughTheAlternatingCalendar()
    {
        var sim = Create();
        long taxes = 0, grain = 0;
        for (int turn = 0; turn < 20; turn++)
        {
            var receipt = turn == 0 ? Close(sim, Policy(sim, Pop.L1, 333)) : Close(sim);
            var bill = Last(sim, Pop.L1);
            taxes += bill.TaxCollected;
            grain += bill.Harvest;
            Assert.Equal(receipt.TaxCollected, bill.TaxCollected);
            Assert.InRange(Account(sim, Pop.L1).HarvestRemainder, 0, 1_999_999);
            Assert.InRange(Account(sim, Pop.L1).TaxRemainder, 0, 999);
        }
        var account = Account(sim, Pop.L1);
        Assert.Equal(70L * 20 * 500 * 1_667, grain * 2_000_000 + account.HarvestRemainder);
        Assert.Equal(70L * 40 * 333, taxes * 1_000 + account.TaxRemainder);
        Assert.Equal(taxes, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(10_000 + grain - 700, sim.World.Geography.StoresAt(Map.A));
    }

    [Fact]
    public void HouseholdLabourAndMarketCapacityBoundEachComponentIndependently()
    {
        var sim = Enable(Pop.Create(), Valley with { Workshops = 100, FarmPlots = 7, MarketStalls = 5 }, Port);
        Close(sim, Policy(sim, Pop.L1, 500));
        var bill = Last(sim, Pop.L1);
        Assert.Equal(7, bill.Harvest);
        Assert.Equal(1_750_000, Account(sim, Pop.L1).HarvestRemainder);
        Assert.Equal(120, bill.Crafts);
        Assert.Equal(15, bill.MarketSales);
        Assert.Equal(7, bill.TaxCollected);
        Assert.Equal(500, Account(sim, Pop.L1).TaxRemainder);
    }

    [Fact]
    public void EmptyLandDoesNotPayTaxesOrGenerateProductionFromCapacityAlone()
    {
        var sim = Create();
        Close(sim, Policy(sim, Pop.L1), Pop.Order(sim, Pop.Migration(20)));
        var bill = Last(sim, Pop.L1);
        Assert.Equal(0, bill.Harvest);
        Assert.Equal(0, bill.Crafts);
        Assert.Equal(0, bill.MarketSales);
        Assert.Equal(0, bill.Demand);
        Assert.Equal(0, bill.TaxCollected);
        Assert.Equal(10_000, bill.ClosingStores);
        Assert.Equal(0, sim.World.Economy.GetTreasury(War.A));
    }

    [Fact]
    public void InvalidRequestsCannotSetRatesOrForgeAutomaticClosings()
    {
        var sim = Create();
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var order = Policy(sim, Pop.L1);
        var request = Assert.IsType<EconomicPolicyCommandPayload>(order.Payload);
        var calendar = sim.World.Calendar;
        CampaignCommand[] bad =
        [
            order with { Payload = request with { TaxPermille = -1 } },
            order with { Payload = request with { TaxPermille = 501 } },
            order with { Payload = request with { TaxPermille = 0 } },
            order with { Payload = request with { FactionId = War.B } },
            order with { Payload = request with { LocalityId = new("locality:test/missing") } },
            order with { Payload = request with { ExpectedRevision = 1 } },
            order with { Payload = request with { ExpectedRevision = -1 } },
            order with { IssuingActor = War.RulerB }, order with { IssuingActor = War.CommanderA },
            order with { Phase = ResolutionPhase.EndOfDay },
            order with { CommandId = EconomySystem.CloseId(calendar.Date) },
            order with { IssuingActor = EconomySystem.CloseActor, Payload = new EconomyCloseCommandPayload(calendar) },
        ];
        foreach (var invalid in bad) Assert.False(sim.Submit(invalid).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Close(sim, order);
        Assert.False(sim.Submit(Policy(sim, Pop.L1)).IsValid);
        Assert.False(sim.Submit(order with { IssuedDate = sim.World.Calendar.Date,
            Payload = request with { ExpectedRevision = 1, TaxPermille = 100 } }).IsValid);
        Close(sim, Policy(sim, Pop.L1, tax: 0));
        Assert.Equal(0, Account(sim, Pop.L1).TaxPermille);
    }

    [Fact]
    public void CompetingPoliciesAreOrderedBeforeTheSingleReceiptAndTheStaleOrderCancels()
    {
        SimulationChecksum Resolve(bool reverse)
        {
            var sim = Create();
            var earlier = Policy(sim, Pop.L1, 400, tag: "earlier") with { Priority = -1 };
            var later = Policy(sim, Pop.L1, 250, tag: "later");
            var receipt = reverse ? Close(sim, later, earlier) : Close(sim, earlier, later);
            Assert.Equal(48, receipt.TaxCollected);
            Assert.Equal(400, Last(sim, Pop.L1).TaxPermille);
            Assert.Single(sim.RecentEvents, e => e.Payload is EconomicPolicySetEventPayload);
            Assert.IsType<CommandCancelledEventPayload>(sim.RecentEvents.Single(e => e.CausalId == later.CommandId).Payload);
            return SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        }
        Assert.Equal(Resolve(false), Resolve(true));
    }

    [Fact]
    public void ForgedFiscalEventsLeaveTheWholeBatchUnchanged()
    {
        var sim = Create();
        var before = sim.World.CaptureSnapshot();
        var receipt = Close(sim);
        var item = Assert.Single(sim.RecentEvents);
        var replay = WorldState.Restore(before);
        CampaignEvent[] invalid =
        [
            item with { CausalId = null }, item with { EventId = new("event:economy/spoof") },
            item with { Phase = ResolutionPhase.Commands }, item with { Priority = item.Priority + 1 },
            item with { ResolutionDate = before.Calendar.Date },
            item with { Payload = receipt with { Harvest = receipt.Harvest + 1 } },
            item with { Payload = receipt with { Checksum = new string('0', 64) } },
            item with { Payload = receipt with { Shortfall = 1 } },
            item with { Payload = receipt with { ReliefPurchased = 1 } },
            item with { Payload = receipt with { Period = before.Calendar.NextTurn() } },
        ];
        foreach (var fake in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(fake));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(item);
        Assert.Equal(1_003, replay.Geography.StoresAt(Map.B));
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
        Assert.Equal(1_003, replay.Geography.StoresAt(Map.B));
    }

    [Fact]
    public void BackgroundProposalsCannotBypassThePolicyOrClosingPhases()
    {
        var source = Create();
        Close(source, Policy(source, Pop.L1));
        var target = Create();
        War.Submit(target, Policy(target, Pop.L2));
        var before = SimulationChecksum.Compute(target.World.CaptureSnapshot());
        foreach (var item in source.RecentEvents)
        {
            var proposal = item with { Phase = ResolutionPhase.BackgroundCommit };
            Assert.Throws<SimulationValidationException>(() => target.ResolveTurn([proposal]));
            Assert.Equal(before, SimulationChecksum.Compute(target.World.CaptureSnapshot()));
            Assert.Empty(target.RecentEvents);
        }
        Close(target);
        Assert.Equal(0, Account(target, Pop.L1).TaxPermille);
        Assert.Equal(250, Account(target, Pop.L2).TaxPermille);
    }

    [Fact]
    public void TheReservedClosingPhaseCannotBeUsedByAnUnrelatedValidCommand()
    {
        var sim = Create();
        var actor = sim.World.Entities.Single().Id;
        var order = CampaignCommand.Create(new("command:economy/unrelated"), actor, sim.World.Calendar.Date,
            new AdjustResourcesCommandPayload(actor, 0, 0, 1));
        Assert.False(sim.Submit(order with { Phase = ResolutionPhase.Economy }).IsValid);
        Assert.False(sim.Submit(order with { CommandId = EconomySystem.CloseId(order.IssuedDate) }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Close(sim, order);
        Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
    }
}
