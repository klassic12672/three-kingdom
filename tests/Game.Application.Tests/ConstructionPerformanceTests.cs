using System.Diagnostics;
using System.Text.Json;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.ConstructionExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Simulation.Core.FacilityKind;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class ConstructionPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private const int Posts = 200;
    private static readonly int[] Indexes = Enumerable.Range(0, Posts).ToArray();

    [Fact]
    public void SimultaneousPublicWorksUseTheSameMaterialsAndLabourInEitherOrder()
    {
        var world = OpenEconomy(Localities, peoplePerFaction: 50).World;
        var seats = Enumerable.Range(0, Localities).Select(i => new AdministrativeSite(County(i))).ToArray();
        var officers = Indexes.Select(i => new OfficerProfile(Officer(i), 500 + i, 900 - i)).ToArray();
        var sim = new CampaignSimulation(WorldState.Restore(world.CaptureSnapshot() with
        {
            Administration = AdministrationWorldSnapshot.Open(world, seats, officers),
        }));
        foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
            Post.SubmitAll(sim, Indexes.Select(i => Decision(sim, action, i)));

        var initial = sim.World.CaptureSnapshot() with
        {
            Construction = ConstructionWorldSnapshot.Open(sim.World.Calendar,
                seats.Select(s => new ConstructionSite(s.LocalityId, [], true)).ToArray()),
        };
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, initial.Politics.Factions.Count);
        Assert.Equal(Localities, initial.Construction.Sites.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"construction_checksum={forward.Value}");
        Assert.Equal("206b6528acde8a29599de0abea567ae78aa2f5550c9988b1b9e15c8c546b122d", forward.Value);
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var query = new ConstructionQuery(sim.World, Officer(0));
        var counties = sim.World.Population.GetLocalityIds();
        long Stores() => counties.Sum(id => sim.World.Population.GetSeat(id)!.Stores);
        // Each crew works at most one project per turn. The final turn maintains all three facilities.
        int[] work = [6, 8, 6, 8, 6, 1, 6, 8, 0];
        int[] upkeep = [0, 0, 3, 4, 3, 4, 6, 8, 9];
        FacilityKind?[] completions = [null, CountyOffice, null, null, null, Irrigation, null, MarketHall, null];
        FacilityKind[] queue = [CountyOffice, Irrigation, MarketHall];
        for (int turn = 0; turn < work.Length; turn++)
        {
            var period = sim.World.Calendar;
            long opening = Stores();
            CampaignCommand[] orders = turn < queue.Length
                ? Indexes.Select(i => Order(sim, i, ConstructionAction.Build, queue[turn])).ToArray() : [];
            if (reverse) Array.Reverse(orders);
            var start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var validation = sim.Submit(order);
                Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            Assert.Equal(orders.Length, events.Count(e => e.Payload is ConstructionDecidedEventPayload));
            var close = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            var result = Assert.IsType<ConstructionView>(query.Read(County(0)));
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(County(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(result, cached);
            Assert.False(result.CanIssueOrders);
            Assert.True(result.Authorized);
            foreach (int i in Indexes)
            {
                var statement = Assert.IsType<ConstructionStatement>(sim.World.Construction.GetLocality(County(i))!.LastStatement);
                Assert.Equal(period, statement.Period);
                Assert.Equal(work[turn], statement.Materials);
                Assert.Equal(work[turn], statement.WorkerDays);
                Assert.Equal(upkeep[turn], statement.Upkeep);
                Assert.Equal(completions[turn], statement.CompletedKind);
            }
            Assert.Equal(opening + close.Harvest - close.Consumed - Posts * (work[turn] + upkeep[turn]), Stores());
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Construction turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached construction report took {read}.");
            }
        }
        foreach (int i in Indexes)
        {
            var county = sim.World.Construction.GetLocality(County(i))!;
            Assert.Empty(county.Queue);
            Assert.Equal(queue, county.Facilities.Select(f => f.Kind).Order());
            Assert.All(county.Facilities, f => Assert.True(f.Operational));
        }
        Assert.Equal(116_000, counties.Sum(id => sim.World.Population.GetLocality(id)!.People));
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var directory = Directory.CreateTempSubdirectory("construction-workload-");
        try
        {
            var path = Path.Combine(directory.FullName, "works.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"construction_save_ms={save.TotalMilliseconds:F3} construction_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(3 * Posts, loaded.Snapshot.Construction.Decisions.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            var options = SimulationJson.CreateOptions();
            foreach (int i in Indexes)
            {
                var before = new ConstructionQuery(sim.World, Officer(i)).Read(County(i));
                var after = new ConstructionQuery(replay.World, Officer(i)).Read(County(i));
                Assert.NotNull(before);
                Assert.Equal(JsonSerializer.Serialize(before, options), JsonSerializer.Serialize(after, options));
            }
            Assert.Equal(sim.ResolveTurn()[^1].Payload, replay.ResolveTurn()[^1].Payload);
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Construction save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Construction load took {load}.");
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
