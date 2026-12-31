using static Simulation.Core.Tests.EconomyDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Spy = Simulation.Core.Tests.EspionageDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EconomyIntegrationTests
{
    private static CampaignSimulation Seed(long valleyStores = 10_000, long portStores = 1_000,
        int plots = 20, int portPlots = 10, int capacity = 5_000, int disruption = 0,
        bool closed = false, bool blockade = false)
    {
        var snapshot = Pop.Domestic();
        var map = snapshot.Geography;
        var geography = map with
        {
            Locations = map.Locations.Select(l => l.StopId == Map.A ? l with { Stores = valleyStores }
                : l.StopId == Map.B ? l with { Stores = portStores } : l).ToArray(),
            Graph = map.Graph with
            {
                Routes = map.Graph.Routes.Select(r => r.Id == Map.RoadAb ? r with
                {
                    Capacity = capacity,
                    Modifiers = closed ? [new(map.Season, null, 1_000, 1_000, true)] : [],
                } : r).ToArray(),
            },
            Routes = map.Routes.Select(r => r.RouteId == Map.RoadAb ? r with
            {
                ControlState = blockade ? RouteControlState.Blockaded : RouteControlState.Open,
                ControllerId = blockade ? War.B : null,
                DisruptionPermille = disruption,
            } : r).ToArray(),
        };
        return Enable(Pop.Open(snapshot with { Geography = geography }),
            Valley with { FarmPlots = plots }, Port with { FarmPlots = portPlots });
    }

    private static CampaignCommand Supply(CampaignSimulation sim, long amount) =>
        CampaignCommand.Create(new("command:economy/shipment"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.B, Map.A, [Map.RoadAb], TransportMode.Foot, amount),
            priority: -1);

    private static CampaignSimulation Restore(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var replay = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        foreach (var id in snapshot.Economy.Sites.Select(site => site.LocalityId))
        {
            Assert.Equal(Account(sim, id), Account(replay, id));
            Assert.Equal(sim.World.Population.GetSeat(id), replay.World.Population.GetSeat(id));
            Assert.Equal(Pop.At(sim, id).Groups.ToArray(), Pop.At(replay, id).Groups.ToArray());
        }
        Assert.Equal(sim.World.Economy.GetTreasury(War.A), replay.World.Economy.GetTreasury(War.A));
        return replay;
    }

    [Fact]
    public void AParticipatingSeatReplacesDailyOutputWhileUncoveredSeatsKeepTheirOwnProduction()
    {
        var snapshot = Pop.Domestic();
        var geography = snapshot.Geography with
        {
            Locations = snapshot.Geography.Locations.Select(l => l with
            {
                DailyProduction = l.StopId == Map.A ? 100 : l.StopId == Map.B ? 2 : 0,
            }).ToArray(),
        };
        var sim = Enable(Pop.Open(snapshot with { Geography = geography }), Valley with { TradeRouteId = null });
        Close(sim);
        Close(sim);
        var output = sim.RecentEvents.Select(e => e.Payload).OfType<SupplyProducedEventPayload>().ToArray();
        Assert.Equal(7, output.Length);
        Assert.All(output, p => Assert.Equal(Map.B, p.StopId));
        Assert.Equal(10_000, sim.World.Geography.StoresAt(Map.A));
        Assert.Equal(1_014, sim.World.Geography.StoresAt(Map.B));
        var visible = sim.World.Geography.GetCampaignMapPresentation(War.A);
        Assert.Equal(0, visible.Locations.Single(l => l.StopId == Map.A).DailyProduction);
        Assert.Equal(2, visible.Locations.Single(l => l.StopId == Map.B).DailyProduction);
        var hidden = sim.World.Geography.GetCampaignMapPresentation(War.C);
        Assert.Null(hidden.Locations.Single(l => l.StopId == Map.A).DailyProduction);
        Restore(sim);
    }

    [Fact]
    public void ActivationAfterAnExistingCensusPreservesEarlierProductionAndShipmentsOnce()
    {
        var snapshot = Pop.Domestic();
        var geography = snapshot.Geography with
        {
            Locations = snapshot.Geography.Locations.Select(l => l.StopId == Map.A
                ? l with { DailyProduction = 7 } : l).ToArray(),
        };
        var census = Pop.Open(snapshot with { Geography = geography });
        War.Submit(census, Supply(census, 20));
        census.ResolveTurn();
        Assert.Equal(10_041, census.World.Geography.StoresAt(Map.A));
        var sim = Enable(census, Valley, Port);
        var first = Close(sim);
        Assert.Equal(4, first.Period.DaysInCurrentTurn);
        Assert.Equal(10_041, Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(10_041, Last(sim, Pop.L1).ClosingStores);
        Assert.Equal(984, Last(sim, Pop.L2).ClosingStores);
        Restore(sim);
    }

    [Fact]
    public void MigrationAffectsBothClosingPopulationsAndFractionalConsumptionStaysAtEachSeat()
    {
        var sim = Create();
        var request = new PopulationCommandPayload(PopulationAction.Migrate, War.A, Pop.L2,
            Pop.GroupB, 1, 0, Pop.L1, 0, Map.RoadAb);
        Close(sim, Pop.Order(sim, request));
        Assert.Equal(104, Pop.At(sim, Pop.L1).People);
        Assert.Equal(36, Pop.At(sim, Pop.L2).People);
        Assert.Equal(31, Last(sim, Pop.L1).Demand);
        Assert.Equal(10, Last(sim, Pop.L2).Demand);
        Assert.Equal(2, Account(sim, Pop.L1).DemandRemainder);
        Assert.Equal(8, Account(sim, Pop.L2).DemandRemainder);
        Assert.Equal(13, Last(sim, Pop.L2).Harvest);
        Assert.Equal(27, Last(sim, Pop.L2).Crafts);
        sim = Restore(sim);
        Close(sim);
        Assert.Equal(41, Last(sim, Pop.L1).Demand);
        Assert.Equal(15, Last(sim, Pop.L2).Demand);
        Assert.Equal(8, Account(sim, Pop.L1).DemandRemainder);
        Assert.Equal(2, Account(sim, Pop.L2).DemandRemainder);
        Restore(sim);
    }

    [Fact]
    public void RefugeesEatButDoNotWorkTheHostCountyUntilTheSeatPaysToSettleThem()
    {
        var sim = Enable(Pop.Create(), Valley, Port with { FarmPlots = 20, Workshops = 30 });
        Close(sim, Pop.Order(sim, Pop.Migration(6) with { Action = PopulationAction.Evacuate }));
        var port = Last(sim, Pop.L2);
        Assert.Equal(70, Pop.At(sim, Pop.L2).People);
        Assert.Equal(21, port.Demand);
        Assert.Equal(15, port.Harvest);
        Assert.Equal(30, port.Crafts);
        Assert.Equal(994, port.ClosingStores);
        var settlement = new PopulationCommandPayload(PopulationAction.Settle, War.A, Pop.L2, Pop.Group, 4, 1);
        Close(sim, Pop.Order(sim, settlement));
        var after = Last(sim, Pop.L2);
        Assert.Equal(974, after.OpeningStores);
        Assert.Equal(28, after.Demand);
        Assert.Equal(28, after.Harvest);
        Assert.Equal(72, after.Crafts);
        Assert.Equal(974, after.ClosingStores);
        Assert.Equal(10, Pop.At(sim, Pop.L2).Refugees);
        Restore(sim);
    }

    [Fact]
    public void ReliefUsesPriorReceiptsAndMovesRealGrainAfterSatisfyingTheDonor()
    {
        var sim = Seed(valleyStores: 0, plots: 0);
        var first = Close(sim, Policy(sim, Pop.L1, 500, relief: true));
        Assert.Equal(60, first.TaxCollected);
        Assert.Equal(0, first.ReliefPurchased);
        Assert.Equal(30, first.Shortfall);
        Assert.Equal(3, Account(sim, Pop.L1).ShortageDays);
        Assert.Equal(60, sim.World.Economy.GetTreasury(War.A));
        sim = Restore(sim);
        var second = Close(sim);
        Assert.Equal(80, second.TaxCollected);
        Assert.Equal(40, second.ReliefPurchased);
        Assert.Equal(0, second.Shortfall);
        Assert.Equal(0, second.DisplacedHouseholds);
        Assert.Equal(0, Account(sim, Pop.L1).ShortageDays);
        Assert.Equal(40, Last(sim, Pop.L1).ReliefReceived);
        Assert.Equal(40, Last(sim, Pop.L2).ReliefSent);
        Assert.Equal(0, Last(sim, Pop.L1).ClosingStores);
        Assert.Equal(967, Last(sim, Pop.L2).ClosingStores);
        Assert.Equal(100, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(1_000 + first.Harvest + second.Harvest - first.Consumed - second.Consumed,
            sim.World.Geography.StoresAt(Map.A) + sim.World.Geography.StoresAt(Map.B));
        Restore(sim);
    }

    [Theory]
    [InlineData(500, 34, 5_000, 6)]   // 34 minus the port's 12 + 16 meals.
    [InlineData(100, 1_000, 5_000, 12)] // Only last turn's 12 coins are available.
    [InlineData(500, 1_000, 21, 4)]     // One remaining unit of shared capacity per day.
    public void ReliefHonoursFoodFiscalAndRouteLimits(int tax, long provisions, int capacity, long delivered)
    {
        var sim = Seed(0, provisions, plots: 0, portPlots: 0, capacity: capacity);
        Close(sim, Policy(sim, Pop.L1, tax, relief: true));
        var available = sim.World.Economy.GetTreasury(War.A);
        var receipt = Close(sim);
        Assert.Equal(delivered, receipt.ReliefPurchased);
        Assert.Equal(delivered, Last(sim, Pop.L2).ReliefSent);
        Assert.Equal(40 - delivered, Last(sim, Pop.L1).Shortfall);
        Assert.Equal(available - delivered + receipt.TaxCollected, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(provisions - 28 - delivered, sim.World.Geography.StoresAt(Map.B));
        Restore(sim);
    }

    [Theory]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(false, false, 1_000)]
    public void ClosedRoutesRemoveCommercialRevenueButLeaveLocalFoodAndCraftProduction(
        bool blockade, bool closed, int disruption)
    {
        var sim = Seed(blockade: blockade, closed: closed, disruption: disruption);
        var receipt = Close(sim, Policy(sim, Pop.L1, 250, relief: true));
        Assert.Equal(0, receipt.TaxCollected);
        Assert.Equal(0, receipt.ReliefPurchased);
        Assert.Equal(0, Last(sim, Pop.L1).MarketSales);
        Assert.Equal(0, Last(sim, Pop.L2).MarketSales);
        Assert.Equal(60, Last(sim, Pop.L1).Crafts);
        Assert.Equal(26, Last(sim, Pop.L1).Harvest);
        Assert.Equal(0, sim.World.Economy.GetTreasury(War.A));
    }

    [Fact]
    public void ADisruptedRouteLimitsBothDirectionsOfMarketTraffic()
    {
        var sim = Seed(capacity: 40, disruption: 500);
        Close(sim, Policy(sim, Pop.L1, 500), Policy(sim, Pop.L2, 500));
        Assert.Equal(30, Last(sim, Pop.L1).MarketSales);
        Assert.Equal(30, Last(sim, Pop.L2).MarketSales);
        Assert.Equal(30, sim.World.Economy.GetTreasury(War.A));
    }

    [Fact]
    public void HighTaxCanDisplaceAHouseholdAndTheNextShipmentSupportsRecovery()
    {
        var untaxed = Seed(valleyStores: 0);
        Close(untaxed);
        Close(untaxed);
        Assert.Equal(20, Pop.At(untaxed, Pop.L1).RegisteredHouseholds);
        Assert.Equal(0, Pop.At(untaxed, Pop.L1).Refugees);

        var sim = Seed(valleyStores: 0);
        var first = Close(sim, Policy(sim, Pop.L1, 500));
        Assert.Equal(8, first.Shortfall);
        Assert.Equal(3, Account(sim, Pop.L1).ShortageDays);
        var second = Close(sim);
        Assert.Equal(10, second.Shortfall);
        Assert.Equal(1, second.DisplacedHouseholds);
        Assert.Equal(Pop.Group, Last(sim, Pop.L1).DisplacedGroupId);
        var hungry = Pop.At(sim, Pop.L1);
        Assert.Equal(19, hungry.RegisteredHouseholds);
        Assert.Equal(1, hungry.RefugeeHouseholds);
        Assert.Equal(5, hungry.Refugees);
        Assert.Equal(100, hungry.People);
        Assert.Equal(1, hungry.Revision);
        sim = Restore(sim);
        var resettle = Pop.Order(sim, new(PopulationAction.Settle, War.A, Pop.L1, Pop.Group, 1, hungry.Revision));
        Close(sim, Supply(sim, 100), Policy(sim, Pop.L1, 0));
        Assert.Equal(0, Account(sim, Pop.L1).ShortageDays);
        Assert.Equal(100, Last(sim, Pop.L1).OpeningStores);
        var before = Last(sim, Pop.L1).ClosingStores;
        Close(sim, resettle with { IssuedDate = sim.World.Calendar.Date });
        Assert.Equal(before - 5, Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(0, Pop.At(sim, Pop.L1).RefugeeHouseholds);
        Assert.Equal(20, Pop.At(sim, Pop.L1).RegisteredHouseholds);
        Restore(sim);
    }

    [Fact]
    public void SustainedScarcityCannotDisplaceTheSameHouseholdTwice()
    {
        var sim = Seed(portStores: 0, portPlots: 0);
        int displaced = 0;
        for (int turn = 0; turn < 24; turn++) displaced += Close(sim).DisplacedHouseholds;
        Assert.Equal(10, displaced);
        Assert.Equal(0, Pop.At(sim, Pop.L2).RegisteredHouseholds);
        Assert.Equal(10, Pop.At(sim, Pop.L2).RefugeeHouseholds);
        Assert.Equal(40, Pop.At(sim, Pop.L2).People);
        Assert.Equal(0, Last(sim, Pop.L2).ClosingStores);
        Assert.Equal(0, Last(sim, Pop.L2).Crafts);
        Restore(sim);
    }

    [Fact]
    public void AQueuedMigrationMayBecomeStaleAfterFamineAndStillRestore()
    {
        var sim = Seed(0, plots: 0);
        var order = Pop.Order(sim, Pop.Migration(20)) with { IssuedDate = sim.World.Calendar.Date.AddDays(7) };
        Close(sim, order);
        Close(sim);
        sim = Restore(sim);
        Close(sim);
        var cancelled = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        Assert.Equal(40, Pop.At(sim, Pop.L2).People);
    }

    [Theory]
    [InlineData("capture")]
    [InlineData("death")]
    [InlineData("transfer")]
    public void AQueuedRateCannotSurviveLossOfAuthority(string cause)
    {
        var sim = Create();
        var order = Policy(sim, Pop.L1);
        var actor = cause == "transfer" ? sim.World.Entities.Single().Id : CharacterConditionSystem.AuthoritativeActorId;
        ICampaignCommandPayload loss = cause == "transfer"
            ? new ChangeControlCommandPayload(Map.A, War.B, null, 500, [], false)
            : new CharacterConditionActionCommandPayload(cause == "death"
                ? new ResolveCharacterDeathAction(War.RulerA, CharacterConditionState.Default)
                : new EnterCharacterCustodyAction(War.RulerA, CharacterConditionState.Default,
                    CharacterCustodyStatus.Captive, War.RulerB));
        Close(sim, order, CampaignCommand.Create(new("command:economy/disrupt"), actor, sim.World.Calendar.Date,
            loss, priority: -1));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId).Payload);
        Assert.Empty(sim.World.CaptureSnapshot().Economy.Policies);
        Assert.Equal(0, Last(sim, Pop.L1).TaxCollected);
        Restore(sim);
    }

    [Fact]
    public void AChangeOfOwnerCannotInheritThePriorTaxOrItsUnspentBalances()
    {
        var sim = Create();
        Close(sim, Policy(sim, Pop.L1, 333, relief: true));
        Assert.Equal(960, Account(sim, Pop.L1).TaxRemainder);
        Assert.Equal(39, sim.World.Economy.GetTreasury(War.A));
        Close(sim, CampaignCommand.Create(new("command:economy/take"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new ChangeControlCommandPayload(Map.A, War.B, War.Gatekeeper(War.B), 500, [], false)));
        var changed = Account(sim, Pop.L1);
        Assert.Equal(0, changed.TaxPermille);
        Assert.False(changed.FundRelief);
        Assert.Equal(0, changed.TaxRemainder);
        Assert.Equal(2, changed.Revision);
        Assert.Equal(0, Last(sim, Pop.L1).MarketSales);
        Assert.Equal(39, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(0, sim.World.Economy.GetTreasury(War.B));
        Assert.False(sim.Submit(Policy(sim, Pop.L1)).IsValid);
        Restore(sim);
    }

    [Fact]
    public void SuccessfulCoupChangesWhoCanSignTheNextEconomicPolicy()
    {
        var original = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var sim = Enable(Pop.Open(original), Valley, Port);
        var pending = Policy(sim, Pop.L1);
        Close(sim, pending, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch, priority: -1));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.Equal(Crisis.Leader, sim.World.Wars.GetExecutive(War.A));
        Assert.False(sim.Submit(Policy(sim, Pop.L1)).IsValid);
        Close(sim, Policy(sim, Pop.L1, 100) with { IssuingActor = Crisis.Leader });
        Assert.Equal(100, Last(sim, Pop.L1).TaxPermille);
        Restore(sim);
    }

    [Fact]
    public void ARealOccupationCurtailsTheHarvestAndSuspendsTaxationUntilANewDecision()
    {
        var sim = Enable(Pop.Open(War.Initial().World.CaptureSnapshot()), Valley, Port);
        var order = Policy(sim, Pop.L2);
        var request = (EconomicPolicyCommandPayload)order.Payload;
        Close(sim, order with { IssuingActor = War.RulerB, Payload = request with { FactionId = War.B } });
        Assert.Equal(250, Account(sim, Pop.L2).TaxPermille);
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        var previous = Account(sim, Pop.L2);
        var days = sim.World.Calendar.DaysInCurrentTurn;
        War.Decide(sim, War.A, WarAction.Resolve);
        var bill = Last(sim, Pop.L2);
        Assert.True(bill.Occupied);
        Assert.Equal(War.A, bill.ControllerId);
        Assert.Equal(0, bill.TaxPermille);
        Assert.Equal(0, bill.TaxCollected);
        Assert.Equal((10L * days * 250 * 2_000 + previous.HarvestRemainder) / 2_000_000, bill.Harvest);
        Assert.Equal(bill.OpeningStores + bill.Harvest - bill.Consumed, sim.World.Geography.StoresAt(Map.B));
        Assert.False(sim.Submit(Policy(sim, Pop.L2)).IsValid);
        sim = Restore(sim);
        War.Decide(sim, War.A, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        War.Decide(sim, War.B, WarAction.AcceptPeace);
        Assert.False(Last(sim, Pop.L2).Occupied);
        Assert.Equal(War.B, Last(sim, Pop.L2).ControllerId);
        Assert.Equal(0, Account(sim, Pop.L2).TaxPermille);
        Restore(sim);
    }

    [Fact]
    public void OnlyTheOccupiedBranchExhaustsThePortGranaryAndDisplacesAHousehold()
    {
        CampaignSimulation Resolve(WarAction order)
        {
            var staged = War.Engaged();
            War.Decide(staged, War.A, order);
            War.Decide(staged, War.B, WarAction.Fight);
            var initial = staged.World.CaptureSnapshot();
            var map = initial.Geography;
            var sim = Enable(Pop.Open(initial with
            {
                Geography = map with
                {
                    Locations = map.Locations.Select(l => l.StopId == Map.B ? l with { Stores = 3 } : l).ToArray(),
                },
            }), Valley, Port);
            War.Decide(sim, War.A, WarAction.Resolve);
            Assert.Equal(0, Pop.At(sim, Pop.L2).RefugeeHouseholds);
            sim = Restore(sim);
            Close(sim);
            return Restore(sim);
        }

        var defended = Resolve(WarAction.Withdraw);
        var occupied = Resolve(WarAction.Fight);
        Assert.Equal(War.B, defended.World.Geography.ControllerAt(Map.B));
        Assert.Equal(War.A, occupied.World.Geography.ControllerAt(Map.B));
        Assert.Equal(10, defended.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, occupied.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, Pop.At(defended, Pop.L2).Refugees);
        Assert.Equal(4, Pop.At(occupied, Pop.L2).Refugees);
        Assert.Equal(9, Pop.At(occupied, Pop.L2).RegisteredHouseholds);
        Assert.Equal(40, Pop.At(occupied, Pop.L2).People);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void ShipmentStopsAtDestinationCapacityAndForgedOvercreditCannotDebitTheSource(int room)
    {
        var sim = Seed(valleyStores: long.MaxValue - room, plots: 0);
        var before = sim.World.CaptureSnapshot();
        var order = Supply(sim, 100);
        Close(sim, order);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var transfer = Assert.IsType<SupplyTransferredEventPayload>(item.Payload);
        Assert.Equal(100, transfer.RequestedAmount);
        Assert.Equal(room, transfer.TransferredAmount);
        Assert.Equal(long.MaxValue, Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(1_000 - room, Last(sim, Pop.L2).OpeningStores);
        Assert.Equal(long.MaxValue - 30, Last(sim, Pop.L1).ClosingStores);

        // This amount is below both the route and source limits. Only the
        // granary's remaining space prevents this additional unit.
        var replay = WorldState.Restore(before);
        var overcredit = transfer with { TransferredAmount = room + 1, BottleneckCapacity = 4_000 };
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item with { Payload = overcredit }));
        Assert.Equal(long.MaxValue - room, replay.Geography.StoresAt(Map.A));
        Assert.Equal(1_000, replay.Geography.StoresAt(Map.B));
        Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        replay.Apply(item);
        Assert.Equal(long.MaxValue, replay.Geography.StoresAt(Map.A));
        Assert.Equal(1_000 - room, replay.Geography.StoresAt(Map.B));
        Restore(sim);
    }

    private static readonly EntityId Hill = new("locality:test/c");

    internal static CampaignSimulation SpyNetwork(bool outgoing)
    {
        var network = Spy.Active();
        Spy.Decide(network, Spy.Agent, SpyAction.Invite, contact: Spy.Contact);
        Spy.Decide(network, Spy.Contact, SpyAction.Join);
        var initial = network.World.CaptureSnapshot();
        var buyer = outgoing ? Map.B : Map.C;
        var map = initial.Geography;
        var locations = map.Locations.Select(l => l.StopId == Map.B || l.StopId == Map.C
            ? l with { ControllerId = War.B, Occupied = false,
                Stores = l.StopId == buyer ? initial.Calendar.DaysInCurrentTurn * 5 : 1_000 }
            : l).ToArray();
        LocalityCensus Census(EntityId id, EntityId stop, EntityId group) =>
            new(id, PopulationSeat.From(locations.Single(l => l.StopId == stop)), 800, 800,
                [new(group, new("culture:test/han"), 10, 0, 5, 2, 1, 0)]);
        var census = PopulationWorldSnapshot.Open(initial.Calendar.Date,
            [Census(Pop.L2, Map.B, Pop.GroupB), Census(Hill, Map.C, new("population:test/hill"))]);
        var sim = Enable(new CampaignSimulation(WorldState.Restore(initial with
        {
            Geography = map with { Locations = locations },
            Population = census,
        })), new(Pop.L2, 0, 10, 20, Map.RoadBc), new(Hill, 0, 10, 20, Map.RoadBc));
        var policy = new EconomicPolicyCommandPayload(War.B, outgoing ? Pop.L2 : Hill, 0, 500, true);
        var first = Close(sim, CampaignCommand.Create(new("command:economy/fund"), Spy.Defender,
            sim.World.Calendar.Date, policy));
        Assert.True(first.TaxCollected >= 20);
        Assert.Equal(0, first.Shortfall);
        Assert.Equal(0, sim.World.Geography.StoresAt(buyer));
        return sim;
    }

    private static CampaignSimulation Reload(CampaignSimulation sim)
    {
        var folder = Directory.CreateTempSubdirectory("economy-disruption-");
        try
        {
            var path = Path.Combine(folder.FullName, "campaign.gz");
            var store = new SaveStore();
            var saved = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
            store.SaveAtomic(path, saved);
            var restored = new CampaignSimulation(WorldState.Restore(store.Load(path).Snapshot));
            Assert.Equal(saved.Checksum, SimulationChecksum.Compute(restored.World.CaptureSnapshot()).Value);
            Assert.Equal(sim.World.Economy.GetTreasury(War.B), restored.World.Economy.GetTreasury(War.B));
            Assert.Equal(Last(sim, Pop.L2), Last(restored, Pop.L2));
            Assert.Equal(Last(sim, Hill), Last(restored, Hill));
            return restored;
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SabotageBlocksOnlyOutgoingReliefFromTheClosingDayUntilTheSeventhDay(bool outgoing)
    {
        var sim = SpyNetwork(outgoing);
        var buyer = outgoing ? Pop.L2 : Hill;
        var supplier = outgoing ? Hill : Pop.L2;
        var start = sim.World.Calendar.CurrentTurnDays().Last();
        var until = start.AddDays(7);
        var stock = sim.World.Economy.GetTreasury(War.B);
        var sabotage = Spy.Order(sim, Spy.Agent, SpyAction.DisruptSupply) with { IssuedDate = start };
        var first = Close(sim, sabotage);
        Assert.Equal(SpyStatus.Completed, Spy.Mission(sim).Status);
        Assert.Equal(start, Spy.Mission(sim).DisruptedOn);
        Assert.Equal(until, Spy.Mission(sim).BlockedUntil);
        Assert.Equal(start, first.Period.CurrentTurnDays().Last());
        Assert.Equal(outgoing ? 0 : Last(sim, buyer).Demand, first.ReliefPurchased);
        Assert.Equal(first.ReliefPurchased, Last(sim, supplier).ReliefSent);
        Assert.Equal(stock + first.TaxCollected - first.ReliefPurchased, sim.World.Economy.GetTreasury(War.B));
        Assert.Equal(outgoing ? Last(sim, buyer).Demand : 0, Last(sim, buyer).Shortfall);
        sim = Reload(sim);
        var second = Close(sim);
        Assert.True(second.Period.CurrentTurnDays().Last().CompareTo(until) < 0);
        Assert.Equal(outgoing ? 0 : Last(sim, buyer).Demand, second.ReliefPurchased);
        Assert.Equal(outgoing ? 1 : 0, second.DisplacedHouseholds);
        var released = Close(sim);
        Assert.Equal(until, released.Period.CurrentTurnDays().Last());
        Assert.Equal(Last(sim, buyer).Demand, released.ReliefPurchased);
        Assert.Equal(released.ReliefPurchased, Last(sim, supplier).ReliefSent);
        Assert.Equal(0, released.Shortfall);
        Reload(sim);
    }

    [Fact]
    public void ANewControllerDoesNotRetroactivelyFreeASabotagedConvoy()
    {
        var sim = SpyNetwork(outgoing: true);
        var blocked = Close(sim, Spy.Order(sim, Spy.Agent, SpyAction.DisruptSupply));
        Assert.Equal(0, blocked.ReliefPurchased);
        Assert.True(blocked.Shortfall > 0);
        var retake = CampaignCommand.Create(new("command:economy/retake"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new ChangeControlCommandPayload(Map.C, War.A, null, 500, [], false));
        Close(sim, retake);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.C));
        var restored = Reload(sim);
        Assert.Equal(blocked, restored.World.CaptureSnapshot().Economy.Closings[1]);
    }

    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(1, false, 0)]
    [InlineData(0, true, 0)]
    public void ASingleResidentNeedsFoodBeforeTheFirstWholeBill(int stock, bool depart, int displaced)
    {
        var initial = Pop.Domestic();
        var map = initial.Geography;
        initial = initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == Map.B ? l with { Stores = stock } : l).ToArray(),
            },
        };
        var port = new PopulationGroup(Pop.GroupB, new("culture:test/river"), 1, 0, 1, 1, 0, 0);
        var sim = Enable(Pop.Open(initial, port), Valley, Port with { FarmPlots = 0 });
        Close(sim);
        Assert.Equal(3, Account(sim, Pop.L2).DemandRemainder);
        Assert.Equal(stock == 0 ? 3 : 0, Account(sim, Pop.L2).ShortageDays);
        if (depart)
            Close(sim, Pop.Order(sim, new(PopulationAction.Migrate, War.A, Pop.L2, Pop.GroupB, 1, 0, Pop.L1, 0, Map.RoadAb)));
        else Close(sim);
        Assert.Equal(displaced, Pop.At(sim, Pop.L2).RefugeeHouseholds);
        Assert.Equal(depart ? 3 : 7, Account(sim, Pop.L2).DemandRemainder);
        Assert.Equal(stock, Last(sim, Pop.L2).ClosingStores);
        Assert.Equal(0, Account(sim, Pop.L2).ShortageDays);
        Restore(sim);
    }

    [Fact]
    public void MigrationsAndBothMarketsShareOneCivilianRouteBudget()
    {
        var sim = Seed(capacity: 10);
        Close(sim, Pop.Order(sim, Pop.Migration(2)));
        // 30 passenger slots minus ten residents leave ten sales at each end.
        Assert.Equal(10, Last(sim, Pop.L1).MarketSales);
        Assert.Equal(10, Last(sim, Pop.L2).MarketSales);
        sim = Restore(sim);
        Close(sim);
        Assert.Equal(20, Last(sim, Pop.L1).MarketSales);
        Assert.Equal(20, Last(sim, Pop.L2).MarketSales);
        Restore(sim);
    }
}
