using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.TrainingExample;
using static Simulation.Core.TrainingAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class TrainingPerformanceTests(ITestOutputHelper output)
{
    private static readonly int[] Posts = Enumerable.Range(0, Factions).ToArray();

    [Fact]
    public void TwentySchoolsConservePeopleKitsPayAndGrainInBothOrdersAndReopenMidClass()
    {
        var snapshot = OpenEconomy(1_160, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_160, snapshot.Economy.Sites.Count);
        Assert.Equal(1_000, snapshot.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, snapshot.Politics.Factions.Count);
        var forward = Run(snapshot, reverse: false);
        Assert.Equal(forward, Run(snapshot, reverse: true));
        output.WriteLine($"training_checksum={forward.Value}");
        Assert.Equal("76e0a11d9c135366f5cf9f555b37ba4e914cb43fded7bb223ec043e1c484fc59", forward.Value);
    }

    private static CampaignCommand Instruction(CampaignSimulation sim, TrainingQuery reader, int i, int turn)
    {
        if (turn == 1) return Policy(sim, i + Factions);
        var view = reader.Read(Army(i), County(i))!;
        var request = turn switch
        {
            0 or 3 or 5 => view.Request(Recruit, Post.Witness(i), Line.TypeId),
            2 or 6 => view.Request(Disband, Post.Witness(i), Line.TypeId,
                Assert.Single(sim.World.Armies.GetArmy(Army(i))!.Contingents.SelectMany(c => c.Units),
                    u => u.TypeId == Line.TypeId).UnitId),
            4 => view.Request(Cancel, Post.Witness(i), Line.TypeId, Assert.Single(view.Queue).OrderId),
            _ => throw new ArgumentOutOfRangeException(nameof(turn)),
        };
        Assert.True(reader.Preview(request)!.Allowed);
        return Order(sim, view, request);
    }

    private SimulationChecksum Run(WorldSnapshot snapshot, bool reverse)
    {
        var sim = OpenSchool(snapshot, Posts, reverse);
        Fund(sim, reverse ? Posts.Reverse().ToArray() : Posts);
        var readers = Posts.Select(i => new TrainingQuery(sim.World, Person(i))).ToArray();
        var localities = sim.World.Population.GetLocalityIds();
        long Money() => Posts.Sum(i => sim.World.Economy.GetTreasury(Faction(i)));
        long Stores() => localities.Sum(id => sim.World.Population.GetSeat(id)!.Stores);
        long Residents() => localities.Sum(id => sim.World.Population.GetLocality(id)!.People);
        int Strength() => sim.World.Geography.Armies.Sum(a => a.Strength);
        var standing = Strength();
        Assert.Equal(40_000, standing);
        Assert.Equal(116_000, Residents());
        HashSet<EntityId> created = [];
        for (int turn = 0; turn < 6; turn++)
        {
            var orders = Posts.Select(i => Instruction(sim, readers[i], i, turn)).ToArray();
            if (reverse) Array.Reverse(orders);
            long stock = Stores(), coins = Money();
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var check = sim.Submit(order);
                Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(i => i.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            var closes = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            var decisions = events.Select(e => e.Payload).OfType<TrainingDecidedEventPayload>().ToArray();
            Assert.Equal(turn == 1 ? 0 : Factions, decisions.Length);
            bool admitted = turn is 0 or 3 or 5;
            bool graduated = turn == 1;
            if (admitted)
                Assert.All(decisions, d => Assert.True(created.Add(d.UnitId)));
            int cost = admitted ? Factions * Line.Manpower : 0;
            int food = admitted ? Factions * 7 : 0;
            Assert.Equal(cost, decisions.Sum(d => d.Coins));
            Assert.Equal(food, decisions.Sum(d => d.Provisions));
            Assert.Equal(coins - cost + closes.TaxCollected, Money());
            Assert.Equal(stock - food + closes.Harvest - closes.Consumed, Stores());
            Assert.Equal(0, closes.Shortfall);

            int queue = 0;
            TimeSpan fresh = default, cached = default;
            foreach (int i in Posts)
            {
                var reader = readers[i];
                var army = Army(i);
                var county = County(i);
                start = Stopwatch.GetTimestamp();
                var report = reader.Read(army, county);
                fresh = Max(fresh, Stopwatch.GetElapsedTime(start));
                start = Stopwatch.GetTimestamp();
                var again = reader.Read(army, county);
                cached = Max(cached, Stopwatch.GetElapsedTime(start));
                Assert.NotNull(report);
                Assert.Same(report, again);
                Assert.Equal(admitted ? 1 : 0, report.Queue.Count);
                if (admitted) Assert.Equal(turn == 0 ? 3 : 4, Assert.Single(report.Queue).DaysDone);
                queue += report.Queue.Sum(j => j.People);

                var roster = sim.World.Armies.GetArmy(army)!;
                var units = roster.Contingents.SelectMany(c => c.Units).ToArray();
                Assert.Equal(graduated ? 18 : 17, units.Length);
                int issued = units.Where(u => u.TypeId == Line.TypeId).Sum(u => u.Equipment.Equipped);
                Assert.Equal(graduated ? Line.Manpower : 0, issued);
                Assert.Equal(LineStock.Kits, Kits(report) + issued + report.Queue.Sum(j => j.People));
                Assert.Equal(units.Sum(u => u.Manpower), sim.World.Armies.GetStatus(army)!.StandingStrength);
            }
            Assert.Equal(admitted ? Factions * Line.Manpower : 0, queue);
            Assert.Equal(standing + (graduated ? Factions * Line.Manpower : 0), Strength());
            Assert.Equal(116_000 + standing, Residents() + queue + Strength());
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={cached.TotalMilliseconds:F3} fresh_ms={fresh.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Training turn took {elapsed}.");
                Assert.True(fresh < TimeSpan.FromMilliseconds(50), $"Fresh training report took {fresh}.");
                Assert.True(cached < TimeSpan.FromMilliseconds(50), $"Cached training report took {cached}.");
            }
        }

        Assert.Equal(3 * Factions, created.Count);
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("training-");
        try
        {
            var path = Path.Combine(folder.FullName, "campaign.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"training_save_ms={save.TotalMilliseconds:F3} training_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(checksum.Value, loaded.Checksum);
            Assert.Equal(5 * Factions, loaded.Snapshot.Training.Decisions.Count);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            foreach (int i in Posts)
            {
                var before = new TrainingQuery(sim.World, Person(i)).Read(Army(i), County(i));
                var restored = new TrainingQuery(replay.World, Person(i)).Read(Army(i), County(i));
                Assert.NotNull(before);
                Assert.Equal(4, Assert.Single(before.Queue).DaysDone);
                Assert.Equal(Encode(before), Encode(restored));
            }
            foreach (var run in new[] { sim, replay })
            {
                run.ResolveTurn();
                Assert.Equal(40_200, run.World.Geography.Armies.Sum(a => a.Strength));
                Post.SubmitAll(run, Posts.Select(i => Instruction(run, new TrainingQuery(run.World, Person(i)), i, 6)));
                Assert.Equal(40_000, run.World.Geography.Armies.Sum(a => a.Strength));
                Assert.Equal(116_000, run.World.Population.GetLocalityIds().Sum(id => run.World.Population.GetLocality(id)!.People));
            }
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Training save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Training load took {load}.");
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
