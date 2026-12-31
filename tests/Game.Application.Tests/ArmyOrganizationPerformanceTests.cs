using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class ArmyOrganizationPerformanceTests(ITestOutputHelper output)
{
    private const int Turns = 6;
    private static readonly int[] Posts = Enumerable.Range(0, Factions).ToArray();

    [Fact]
    public void FullArmiesRetainTheirUnitsAndEquipmentInBothSubmissionOrders()
    {
        var initial = OpenEconomy(1_160, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_160, initial.Economy.Sites.Count);
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(20, initial.Politics.Factions.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"army_checksum={forward.Value}");
        Assert.Equal("8e165b0b5db527cbb26cf39b168f4fa978acd67f1a3ef53accc15617b19a3571", forward.Value);
    }

    private static CampaignCommand Exchange(CampaignSimulation sim, int i, EntityId id, int turn, bool rival)
    {
        var state = sim.World.Armies.GetArmy(id)!;
        var from = state.Contingents[turn % 3];
        var to = state.Contingents[(turn + 1) % 3];
        return CampaignCommand.Create(new($"command:army/f{i}/t{turn}/p{(rival ? 1 : 0)}"),
            rival ? Post.Commander(i) : Person(i), sim.World.Calendar.Date,
            new ArmyOrganizationCommandPayload(ArmyOrganizationAction.Exchange, id, Faction(i), state.Revision,
                from.ContingentId, to.ContingentId, from.Units[rival ? 1 : 0].UnitId, to.Units[5].UnitId),
            priority: rival ? 1 : 0);
    }

    // Sorting by persistent unit identity ignores assignment changes while
    // retaining the full equipment, ammunition, personnel and service records.
    private static string Inventory(ArmyState army) =>
        Encode(army.Contingents.SelectMany(c => c.Units).OrderBy(u => u.UnitId).ToArray());

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = Open(initial, Posts, reverse);
        var ids = Posts.Select(i => PostArmy(initial, i)).ToArray();
        var inventory = ids.Select(id => Inventory(sim.World.Armies.GetArmy(id)!)).ToArray();
        var readers = Posts.Select(i => new ArmyOrganizationQuery(sim.World, Person(i))).ToArray();
        for (int turn = 0; turn < Turns; turn++)
        {
            var orders = Posts.SelectMany(i => new[] { Exchange(sim, i, ids[i], turn, false),
                Exchange(sim, i, ids[i], turn, true) }).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var validation = sim.Submit(order);
                Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            var successes = events.Select(e => e.Payload).OfType<ArmyReorganizedEventPayload>().ToArray();
            Assert.Equal(Factions, successes.Length);
            Assert.All(successes, s => Assert.Equal(0, s.Priority));
            Assert.Equal(Factions, events.Count(e => e.Payload is CommandCancelledEventPayload));
            Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            TimeSpan fresh = default, cached = default;
            foreach (int i in Posts)
            {
                start = Stopwatch.GetTimestamp();
                var result = readers[i].Read(ids[i]);
                var first = Stopwatch.GetElapsedTime(start);
                if (first > fresh) fresh = first;
                start = Stopwatch.GetTimestamp();
                var next = readers[i].Read(ids[i]);
                var second = Stopwatch.GetElapsedTime(start);
                if (second > cached) cached = second;
                Assert.NotNull(result);
                Assert.Same(result, next);
                Assert.Equal(turn + 1, result.Status.Roster.Revision);
                Assert.Equal(3, result.Contingents.Count);
                Assert.All(result.Contingents, c => Assert.Equal(6, c.UnitCount));
                Assert.Equal(18, result.UnitCount);
                Assert.Equal(inventory[i], Inventory(result.Status.Roster));
                Assert.Equal(result.Status.StandingStrength, result.Equipped);
                Assert.Equal(1_000, result.ReadinessPermille);
                var request = successes.Single(s => s.Request.ArmyId == ids[i]).Request;
                Assert.Contains(result.Status.Roster.Contingents.Single(c => c.ContingentId == request.ToContingentId).Units,
                    u => u.UnitId == request.UnitId);
            }
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={cached.TotalMilliseconds:F3} fresh_ms={fresh.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Army turn took {elapsed}.");
                Assert.True(fresh < TimeSpan.FromMilliseconds(50), $"Fresh army report took {fresh}.");
                Assert.True(cached < TimeSpan.FromMilliseconds(50), $"Cached army report took {cached}.");
            }
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum, ids);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum, EntityId[] ids)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("army-organization-");
        try
        {
            var path = Path.Combine(folder.FullName, "armies.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"army_save_ms={save.TotalMilliseconds:F3} army_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(Factions * Turns, loaded.Snapshot.Armies.Decisions.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            foreach (int i in Posts)
            {
                var before = new ArmyOrganizationQuery(sim.World, Person(i)).Read(ids[i]);
                var after = new ArmyOrganizationQuery(replay.World, Person(i)).Read(ids[i]);
                Assert.NotNull(before);
                Assert.Equal(Encode(before), Encode(after));
            }
            foreach (var session in new[] { sim, replay })
            {
                Post.SubmitAll(session, Posts.Select(i => Exchange(session, i, ids[i], Turns, false)));
                Assert.All(ids, id => Assert.Equal(Turns + 1, session.World.Armies.GetArmy(id)!.Revision));
            }
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Army save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Army load took {load}.");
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
