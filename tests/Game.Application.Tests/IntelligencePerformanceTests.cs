using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.IntelligenceExample;
using static Simulation.Core.SpyAction;

namespace Game.Application.Tests;

public sealed class IntelligencePerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public void TenConcurrentMissionsReplayAcrossTwentyFactionsAndOneThousandPeople()
    {
        var forward = Run(reverse: false);
        Assert.Equal(forward, Run(reverse: true));
        output.WriteLine($"intelligence_checksum={forward.Value}");
        Assert.Equal("c86fc7253a82113682925b7a16b6037f677291367818a6abe57cc9f3d345a314", forward.Value);
    }

    private SimulationChecksum Run(bool reverse)
    {
        var sim = Start(factions: 20, peoplePerFaction: 50);
        var query = new IntelligenceQuery(sim.World, Person(0));
        foreach (var action in new[] { Recruit, Accept, ObserveStores, Send })
        {
            var orders = Enumerable.Range(0, 10).Select(i => FieldOrder(sim, action, i, 20 * (i + 1))).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
                Assert.True(sim.Submit(order).IsValid);
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(orders.Length, events.Count);
            Assert.All(events, e => Assert.IsType<EspionageResolvedEventPayload>(e.Payload));
            var expected = query.Read(Mission(0))!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(Mission(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(expected, cached);
            Assert.Equal(action == Recruit ? SpyStatus.Offered : SpyStatus.Active, expected.Status);
            Assert.Equal(action == Send, expected.Delivered is not null);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} action={action} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
#if !DEBUG
            if (OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Intelligence turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached report took {read}.");
            }
#endif
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifyStoredReports(sim, checksum);
        return checksum;
    }

    private void VerifyStoredReports(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var store = new SaveStore();
        var directory = Directory.CreateTempSubdirectory("intelligence-workload-");
        try
        {
            string path = Path.Combine(directory.FullName, "reports.gz");
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            Assert.Equal(checksum.Value, loaded.Checksum);
            Assert.Equal(40, loaded.Snapshot.Espionage.Operations.Count);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            var before = new IntelligenceQuery(sim.World, Person(0));
            var after = new IntelligenceQuery(restored, Person(0));
            for (int i = 0; i < 10; i++)
            {
                var report = after.Read(Mission(i))!;
                Assert.NotNull(report.Delivered);
                Assert.Equal(before.Read(Mission(i)), report);
                Assert.Null(report.Agent);
            }
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"intelligence_save_ms={save.TotalMilliseconds:F3} intelligence_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
