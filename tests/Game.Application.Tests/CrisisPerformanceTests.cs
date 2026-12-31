using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.CrisisExample;
using static Game.Application.Tests.DiplomaticExample;
using static Simulation.Core.CrisisAction;

namespace Game.Application.Tests;

public sealed class CrisisPerformanceTests(ITestOutputHelper output)
{
    private const int ConcurrentPlans = 10;

    [Fact]
    public void TenConcurrentDefectionsReplayAcrossTwentyFactionsAndOneThousandPeople()
    {
        var initial = Start(count: ConcurrentPlans, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(20, initial.Politics.Factions.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"crisis_checksum={forward.Value}");
        Assert.Equal("b89f99c499037b831f045fa6c259f8d36e02230c7c166c0208951bdf47560b1d", forward.Value);
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var query = new PoliticalCrisisQuery(sim.World, Commander(0));
        var firstId = Id(0);
        foreach (var action in new[] { Organize, OpenGate, Attest, Admit, Launch })
        {
            var orders = Enumerable.Range(0, ConcurrentPlans).Select(i => CrisisOrder(sim, action, i)).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var check = sim.Submit(order);
                Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(i => i.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(ConcurrentPlans, events.Count);
            Assert.All(events, e => Assert.IsType<CrisisResolvedEventPayload>(e.Payload));

            var first = query.Read(firstId)!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(firstId);
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(first, cached);
            var expected = action switch
            {
                Launch => CrisisStatus.Defected,
                Admit => CrisisStatus.Ready,
                _ => CrisisStatus.Preparing,
            };
            Assert.Equal(expected, first.Status);
            Assert.Equal(action == Launch ? ConcurrentPlans : 1, query.ReadKnown().Count);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} action={action} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
#if !DEBUG
            if (OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Crisis turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached crisis read took {read}.");
            }
#endif
        }
        for (int i = 0; i < ConcurrentPlans; i++)
        {
            Assert.Equal(Faction(i + 10), sim.World.Crises.GetMilitaryAllegiance(Commander(i)));
            var seat = Assert.Single(sim.World.Geography.Locations, x => x.StopId == Stop(i));
            Assert.Equal(Faction(i + 10), seat.ControllerId);
            Assert.Equal(Gatekeeper(i), seat.LegalAppointeeId);
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifyStoredCrises(sim, checksum);
        return checksum;
    }

    private void VerifyStoredCrises(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var store = new SaveStore();
        var directory = Directory.CreateTempSubdirectory("crisis-workload-");
        try
        {
            string path = Path.Combine(directory.FullName, "crises.gz");
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            Assert.Equal(checksum.Value, loaded.Checksum);
            Assert.Equal(5 * ConcurrentPlans, loaded.Snapshot.Crises.Decisions.Count);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            var before = new PoliticalCrisisQuery(sim.World, Person(0));
            var after = new PoliticalCrisisQuery(restored, Person(0));
            Assert.Equal(before.ReadKnown().ToArray(), after.ReadKnown().ToArray());
            Assert.All(after.ReadKnown(), view => Assert.Null(view.Participation));
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"crisis_save_ms={save.TotalMilliseconds:F3} crisis_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
