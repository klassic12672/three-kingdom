using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.DiplomaticExample;
using Act = Simulation.Core.DiplomaticAction;

namespace Game.Application.Tests;

public sealed class DiplomaticPerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public void TenConcurrentNegotiationsReplayAcrossTwentyFactionsAndOneThousandPeople()
    {
        var forward = Run(reverse: false);
        Assert.Equal(forward, Run(reverse: true));
        Assert.Equal("34df1f08e378d4e30d9bd034863faa9411b620226e3b86aa6c340ef648e841d1", forward.Value);
        output.WriteLine($"diplomatic_checksum={forward.Value}");
    }

    private SimulationChecksum Run(bool reverse)
    {
        var sim = Create(factionCount: 20, peoplePerFaction: 50);
        var query = new DiplomaticOfferQuery(sim.World, Person(0));
        foreach (var action in new[] { Act.Propose, Act.Ratify, Act.Pay })
        {
            var orders = Enumerable.Range(0, 10)
                .Select(i => Order(sim, i, action == Act.Ratify ? i + 10 : i, action, i + 10)).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                Assert.True(sim.Submit(order).IsValid);
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(orders.Length, events.Count);
            Assert.All(events, e => Assert.IsType<DiplomaticResolvedEventPayload>(e.Payload));
            var expected = query.Read(Treaty(0))!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(Treaty(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(expected, cached);
            Assert.Equal(action == Act.Propose ? TreatyStatus.Offered : TreatyStatus.Active, expected.Status);
            Assert.Equal(action == Act.Pay ? 80 : 100, expected.Balance);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} action={action} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
#if !DEBUG
            if (OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Diplomatic turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached diplomatic read took {read}.");
            }
#endif
        }
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(80 + i, sim.World.Diplomacy.GetBalance(Faction(i)));
            Assert.Equal(130 + i, sim.World.Diplomacy.GetBalance(Faction(i + 10)));
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifyStoredTreaties(sim, checksum);
        return checksum;
    }

    private void VerifyStoredTreaties(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var store = new SaveStore();
        var directory = Directory.CreateTempSubdirectory("diplomatic-workload-");
        try
        {
            string path = Path.Combine(directory.FullName, "diplomacy.gz");
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            Assert.Equal(checksum.Value, loaded.Checksum);
            Assert.Equal(30, loaded.Snapshot.Diplomacy.Ledger.Count);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            Assert.Equal(80, restored.Diplomacy.GetBalance(Faction(0)));
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"diplomatic_save_ms={save.TotalMilliseconds:F3} diplomatic_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
