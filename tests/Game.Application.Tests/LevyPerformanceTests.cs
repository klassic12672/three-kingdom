using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.LevyExample;
using static Game.Application.Tests.PopulationExample;
using static Simulation.Core.LevyAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class LevyPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private static readonly int[] Posts = Enumerable.Range(0, Factions).ToArray();
    private static readonly (LevyAction Action, int Amount, int Active, int Cost)[] Schedule =
    [
        (Raise, 10, 10, 7), (Resupply, 7, 10, 7), (Resupply, 3, 10, 3),
        (Disband, 0, 0, 0), (Raise, 5, 5, 4), (Resupply, 5, 5, 5),
    ];

    [Fact]
    public void SixTurnsOfLocalRecruitmentAndRegionalDeliveriesReconcileInBothOrders()
    {
        var world = OpenEconomy(Localities, peoplePerFaction: 50).World;
        var sim = new CampaignSimulation(WorldState.Restore(world.CaptureSnapshot() with
        {
            Administration = AdministrationWorldSnapshot.Open(world,
                Posts.Select(i => new AdministrativeSite(County(i))).ToArray(),
                Posts.Select(i => new OfficerProfile(Officer(i), 800, 900)).ToArray()),
            Construction = ConstructionWorldSnapshot.Open(world.Calendar,
                Posts.Select(i => new ConstructionSite(County(i), [FacilityKind.CountyOffice], true)).ToArray()),
        }));
        foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
            Post.SubmitAll(sim, Posts.Select(i => Decision(sim, action, i)));

        var initial = sim.World.CaptureSnapshot();
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, initial.Politics.Factions.Count);
        Assert.Equal(Localities, initial.Economy.Sites.Count);
        Assert.Equal(Localities, initial.Population.Registers.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"levy_checksum={forward.Value}");
        Assert.Equal("f787a2f7539bf7394bdd30274b9bd044c0328f1506d52e92f6a830fd7b3c2579", forward.Value);
    }

    // Fiscal orders affect the paired markets. The migrating households travel on
    // a different route. The final shipments draw from each post's own neighbor.
    private static CampaignCommand RegionalOrder(CampaignSimulation sim, int turn, int i) => turn switch
    {
        0 => Policy(sim, i),
        1 => Policy(sim, i + Factions),
        2 => Move(sim, 2 * Factions + i, PopulationAction.Migrate),
        3 => Move(sim, 2 * Factions + i, PopulationAction.Evacuate),
        4 => Move(sim, 2 * Factions + i, PopulationAction.Settle),
        5 => CampaignCommand.Create(new($"command:levy/shipment/{i}"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(Faction(i), Post.Stop(i + Factions),
                Post.Stop(i), [Road(i)], TransportMode.Foot, 5)),
        _ => throw new ArgumentOutOfRangeException(nameof(turn)),
    };

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = Begin(initial, reverse ? Posts.Reverse().ToArray() : Posts);
        var query = new LevyQuery(sim.World, Person(0));
        var population = sim.World.Population;
        var counties = population.GetLocalityIds();
        long Stores() => counties.Sum(id => population.GetSeat(id)!.Stores);
        long Residents() => counties.Sum(id => population.GetLocality(id)!.People);
        long InService() => Posts.Sum(i => (long)sim.World.Levies.GetLocality(County(i))!.Active);
        Assert.Equal(116_000, Residents());
        for (int turn = 0; turn < Schedule.Length; turn++)
        {
            var (action, amount, active, cost) = Schedule[turn];
            var period = sim.World.Calendar;
            var orders = Posts.Select(i => LevyOrder(sim, i, action, amount))
                .Concat(Posts.Select(i => RegionalOrder(sim, turn, i))).ToArray();
            if (reverse) Array.Reverse(orders);
            long stock = Stores();
            var field = Posts.Select(i => sim.World.Levies.GetLocality(County(i))!.RationTenths).ToArray();
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var check = sim.Submit(order);
                Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            Assert.Equal(Factions, events.Count(e => e.Payload is LevyDecidedEventPayload));
            var close = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            var report = Assert.IsType<LevyView>(query.Read(County(0)));
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(County(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(report, cached);
            Assert.Equal(active, report.Ready);
            Assert.Equal(116_000, Residents() + InService());
            Assert.Equal(0, close.Shortfall);
            if (turn == 5)
                Assert.Equal(5L * Factions, events.Select(x => x.Payload)
                    .OfType<SupplyTransferredEventPayload>().Sum(s => s.TransferredAmount));

            long upkeep = 0;
            foreach (int i in Posts)
            {
                var state = sim.World.Levies.GetLocality(County(i))!;
                var statement = Assert.IsType<LevyStatement>(state.LastStatement);
                Assert.Equal(period, statement.Period);
                Assert.Equal(cost, statement.StoresSpent);
                Assert.Equal(active, state.Active);
                Assert.Equal(active, state.Ready);
                Assert.Equal(field[i] + cost * 10,
                    state.RationTenths + statement.RationsConsumedTenths + statement.RationsLostTenths);
                var works = sim.World.Construction.GetLocality(County(i))!;
                Assert.True(Assert.Single(works.Facilities).Operational);
                upkeep += works.LastStatement!.Upkeep;
            }
            long settlements = events.Select(x => x.Payload).OfType<PopulationMovedEventPayload>().Sum(p => p.StoresSpent);
            Assert.Equal(stock + close.Harvest - close.Consumed - upkeep - settlements - cost * Factions, Stores());
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Levy turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached levy report took {read}.");
            }
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("levy-workload-");
        try
        {
            var path = Path.Combine(folder.FullName, "levy.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"levy_save_ms={save.TotalMilliseconds:F3} levy_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(Factions * Schedule.Length, loaded.Snapshot.Levies.Decisions.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            foreach (int i in Posts)
            {
                var before = Assert.IsType<LevyView>(new LevyQuery(sim.World, Person(i)).Read(County(i)));
                Assert.Equal(before, new LevyQuery(replay.World, Person(i)).Read(County(i)));
            }

            foreach (var session in new[] { sim, replay })
            {
                Post.SubmitAll(session, Posts.Select(i => LevyOrder(session, i, Disband)));
                var census = session.World.Population;
                Assert.Equal(116_000, census.GetLocalityIds().Sum(id => census.GetLocality(id)!.People));
                Assert.All(Posts, i => Assert.Equal(0, session.World.Levies.GetLocality(County(i))!.Active));
            }
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Levy save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Levy load took {load}.");
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static bool EnforceLocalBudget =>
#if DEBUG
        false;
#else
        OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
#endif
}
