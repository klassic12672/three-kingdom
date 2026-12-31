using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;

namespace Game.Application.Tests;

public sealed class EconomyPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private static readonly int[] Sources = Enumerable.Range(0, Localities).Where(i => i / Factions % 2 == 0).ToArray();

    [Fact]
    public void EconomicClosingsReplayWithSimultaneousHouseholdMovesAndFiscalOrders()
    {
        var initial = OpenEconomy(Localities, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, initial.Politics.Factions.Count);
        Assert.Equal(Localities, initial.Economy.Sites.Count);
        Assert.Equal(Localities, initial.Population.Registers.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"economy_checksum={forward.Value}");
        Assert.Equal("5992b95fd7f802f24d8b22bcd7fc68b4286959b5dab15c77b92c3e2e849e9ecb", forward.Value);
    }

    [Fact]
    public void FiftyTwoWeeksOfReceiptsReconstructAllMarketsAndTheNextTurn()
    {
        var sim = OpenEconomy(Localities, peoplePerFaction: 50);
        var start = sim.World.Calendar.Date;
        double worst = 0;
        for (int turn = 0; turn < 104; turn++)
        {
            long stamp = Stopwatch.GetTimestamp();
            if (turn == 0)
                foreach (int i in Sources) Assert.True(sim.Submit(Policy(sim, i)).IsValid);
            var events = sim.ResolveTurn();
            worst = Math.Max(worst, Stopwatch.GetElapsedTime(stamp).TotalMilliseconds);
            Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
        }
        Assert.Equal(start.AddDays(364), sim.World.Calendar.Date);
        var saved = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        Assert.Equal("79487ddb828b660cb6ae76b5c1ffe22f4c07f6d4e8e9bf783935a7a7b8bf504c", saved.Checksum);
        var directory = Directory.CreateTempSubdirectory("economic-year-");
        try
        {
            var path = Path.Combine(directory.FullName, "year.gz");
            var store = new SaveStore();
            long stamp = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, saved);
            var save = Stopwatch.GetElapsedTime(stamp);
            stamp = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(stamp);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"weeks=52 worst_ms={worst:F3} save_ms={save.TotalMilliseconds:F3} load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length} checksum={loaded.Checksum}"));
            Assert.Equal(saved.Checksum, loaded.Checksum);
            Assert.Equal(104, loaded.Snapshot.Economy.Closings.Count);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(116_000, replay.World.Population.GetLocalityIds().Sum(id => replay.World.Population.GetLocality(id)!.People));
            foreach (var id in sim.World.Population.GetLocalityIds())
                Assert.Equal(sim.World.Economy.GetLocality(id), replay.World.Economy.GetLocality(id));
            Assert.Equal(sim.ResolveTurn()[^1].Payload, replay.ResolveTurn()[^1].Payload);
            if (EnforceLocalBudget)
            {
                Assert.True(worst < 3_000, $"The slowest of 104 turns took {worst} ms.");
                Assert.True(save < TimeSpan.FromSeconds(5), $"Year save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Year load took {load}.");
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var population = sim.World.Population;
        var economy = sim.World.Economy;
        var query = new LocalityEconomyQuery(sim.World, Person(0));
        var countyIds = population.GetLocalityIds();
        long TotalStocks() => countyIds.Sum(id => population.GetSeat(id)!.Stores);
        long TotalCash() => Enumerable.Range(0, Factions).Sum(i => economy.GetTreasury(Faction(i)));
        long UnbilledDemand() => countyIds.Sum(id => (long)economy.GetLocality(id)!.DemandRemainder);

        long days = 0;
        foreach (var action in new[] { PopulationAction.Migrate, PopulationAction.Evacuate, PopulationAction.Settle })
        {
            var period = sim.World.Calendar;
            var orders = Sources.Select(i => Move(sim, i, action)).ToList();
            if (action == PopulationAction.Migrate) orders.AddRange(Sources.Select(i => Policy(sim, i)));
            if (reverse) orders.Reverse();
            long openingStocks = TotalStocks();
            long openingCash = TotalCash();
            long carry = UnbilledDemand();
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var validation = sim.Submit(order);
                Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            var report = query.Read(County(0))!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(County(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(report, cached);
            Assert.NotNull(report);
            Assert.Equal(orders.Count + 1, events.Count);
            Assert.Equal(Sources.Length, events.Count(e => e.Payload is PopulationMovedEventPayload));
            Assert.Equal(action == PopulationAction.Migrate ? Sources.Length : 0,
                events.Count(e => e.Payload is EconomicPolicySetEventPayload));
            var close = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            Assert.Equal(period, close.Period);
            Assert.Equal(period, report.LastStatement!.Period);
            Assert.Equal(period.DaysInCurrentTurn * 12, report.LastStatement.MarketSales);
            Assert.Equal(0, close.Shortfall);
            Assert.Equal(0, close.ReliefPurchased);
            Assert.Equal(0, close.DisplacedHouseholds);
            Assert.Equal(100L * Localities, countyIds.Sum(id => population.GetLocality(id)!.People));
            Assert.Equal(100L * Localities * period.DaysInCurrentTurn + carry, 10 * close.Consumed + UnbilledDemand());
            Assert.Equal(countyIds.Sum(id => economy.GetLocality(id)!.LastStatement!.Harvest), close.Harvest);
            long registrations = action == PopulationAction.Settle ? 15L * Sources.Length : 0L;
            Assert.Equal(openingStocks + close.Harvest - close.Consumed - registrations, TotalStocks());
            days += period.DaysInCurrentTurn;
            long taxPerSource = days * 12 * 300 / 1_000;
            Assert.Equal(taxPerSource * Sources.Length, TotalCash());
            Assert.Equal(openingCash + close.TaxCollected, TotalCash());
            Assert.Equal(taxPerSource * (Sources.Length / Factions), report.Treasury);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={period.TurnIndex - initial.Calendar.TurnIndex + 1} commands={orders.Count} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Economic turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached report took {read}.");
            }
        }
        foreach (int i in Sources)
        {
            Assert.Equal(65, population.GetLocality(County(i))!.People);
            Assert.Equal(135, population.GetLocality(County(i + Factions))!.People);
            Assert.Equal(300, economy.GetLocality(County(i))!.TaxPermille);
            Assert.Equal(0, economy.GetLocality(County(i + Factions))!.TaxPermille);
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var directory = Directory.CreateTempSubdirectory("economy-workload-");
        try
        {
            var store = new SaveStore();
            var path = Path.Combine(directory.FullName, "economy.gz");
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"economy_save_ms={save.TotalMilliseconds:F3} economy_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(3 * Sources.Length, loaded.Snapshot.Population.Movements.Count);
            Assert.Equal(Sources.Length, loaded.Snapshot.Economy.Policies.Count);
            Assert.Equal(3, loaded.Snapshot.Economy.Closings.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            foreach (int i in new[] { 0, Factions, Localities - 1 })
            {
                var actor = Person(i % Factions);
                var before = new LocalityEconomyQuery(sim.World, actor).Read(County(i));
                var after = new LocalityEconomyQuery(restored, actor).Read(County(i));
                Assert.NotNull(before);
                Assert.Equal(before, after);
            }
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Economy save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Economy load took {load}.");
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static bool EnforceLocalBudget =>
#if DEBUG
        false;
#else
        OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
#endif
}
