using System.Diagnostics;
using System.Text.Json;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;

namespace Game.Application.Tests;

public sealed class PopulationPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private static readonly int[] Sources = Enumerable.Range(0, Localities).Where(i => i / Factions % 2 == 0).ToArray();

    [Fact]
    public void CensusReplaysSimultaneousMigrationEvacuationAndSettlementAcrossAllLocalities()
    {
        var initial = Start(Localities, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, initial.Politics.Factions.Count);
        Assert.Equal(Localities, initial.Population.Registers.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"population_checksum={forward.Value}");
        Assert.Equal("347311bf6f0997eede3708dc699b6244f732e538ea22de21337e813619a72eef", forward.Value);
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var population = sim.World.Population;
        var query = new PopulationQuery(sim.World, Person(0));
        foreach (var action in new[] { PopulationAction.Migrate, PopulationAction.Evacuate, PopulationAction.Settle })
        {
            var orders = Sources.Select(i => Move(sim, i, action)).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var validation = sim.Submit(order);
                Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(Localities / 2, events.Count);
            Assert.All(events, item => Assert.IsType<PopulationMovedEventPayload>(item.Payload));
            var result = query.Read(County(Factions))!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(County(Factions));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(result, cached);
            Assert.Equal(action == PopulationAction.Migrate ? 120 : 135, result.People);
            Assert.Equal(action == PopulationAction.Evacuate ? 21 : 6, result.Refugees);
            Assert.Equal(100L * Localities, population.GetLocalityIds().Sum(id => population.GetLocality(id)!.People));
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} action={action} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Population turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached register took {read}.");
            }
        }
        foreach (int i in Sources)
        {
            var origin = population.GetLocality(County(i))!;
            var receiver = population.GetLocality(County(i + Factions))!;
            Assert.Equal(65, origin.People);
            Assert.Equal(135, receiver.People);
            Assert.Equal(7, receiver.Groups.Single(g => g.GroupId == Group(i)).RegisteredHouseholds);
            Assert.Equal(985, population.GetSeat(receiver.LocalityId)!.Stores);
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var directory = Directory.CreateTempSubdirectory("population-workload-");
        try
        {
            var store = new SaveStore();
            var path = Path.Combine(directory.FullName, "census.gz");
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"population_save_ms={save.TotalMilliseconds:F3} population_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(3 * Localities / 2, loaded.Snapshot.Population.Movements.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            var json = SimulationJson.CreateOptions();
            foreach (int i in new[] { 0, Factions, Localities - 1 })
            {
                var actor = Person(i % Factions);
                var before = new PopulationQuery(sim.World, actor).Read(County(i));
                var after = new PopulationQuery(restored, actor).Read(County(i));
                Assert.NotNull(before);
                Assert.Equal(JsonSerializer.Serialize(before, json), JsonSerializer.Serialize(after, json));
            }
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Population save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Population load took {load}.");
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
