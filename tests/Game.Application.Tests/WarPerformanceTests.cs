using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.WarExample;
using static Simulation.Core.WarAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class WarPerformanceTests(ITestOutputHelper output)
{
    private const int CampaignCount = 10;

    [Fact]
    public void TwentyFactionsMusterAndResolveTenContestsInEitherSubmissionOrder()
    {
        var initial = CreateWarWorld(peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(20, initial.Politics.Factions.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"war_checksum={forward.Value}");
        Assert.Equal("31ab2da460d66cc195c6f2173574090646b4f24bc4cb2354c3dd7b32c126fdbc", forward.Value);
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var query = new WarQuery(sim.World, Person(0));
        var id = Conflict(0);
        (WarAction Action, bool Defender)[] turns =
        [
            (Declare, false), (Commit, false), (Commit, true), (BeginBattle, false),
            (Fight, false), (Fight, true), (Resolve, false),
        ];
        foreach (var (action, defender) in turns)
        {
            var orders = Enumerable.Range(0, CampaignCount)
                .Select(i => WarOrder(sim, action, defender ? i + CampaignCount : i, i)).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var command in orders)
            {
                var result = sim.Submit(command);
                Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(i => i.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            Assert.Equal(CampaignCount, events.Count(e => e.Payload is WarResolvedEventPayload));
            var first = query.Read(id)!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(id);
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(first, cached);
            Assert.Equal(CampaignCount, query.ReadKnown().Count);
            Assert.Equal(action switch
            {
                Declare or Commit => WarStatus.Mobilizing,
                BeginBattle or Fight => WarStatus.Engaged,
                _ => WarStatus.Aftermath,
            }, first.Status);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} action={action} defender={defender} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
#if !DEBUG
            if (OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"War turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached war read took {read}.");
            }
#endif
        }
        for (int i = 0; i < CampaignCount; i++)
        {
            var war = sim.World.Wars.GetWar(Conflict(i))!;
            Assert.Equal(WarSide.Attack, war.Result!.Winner);
            Assert.Equal(2, war.Result.Performance.Count);
            Assert.Equal(Post.Commander(i + CampaignCount), war.Result.Capture!.PrisonerId);
            var location = sim.World.Geography.Locations.Single(l => l.StopId == Post.Stop(i + CampaignCount));
            Assert.Equal(Faction(i), location.ControllerId);
            Assert.Equal(Post.Gatekeeper(i + CampaignCount), location.LegalAppointeeId);
            Assert.True(location.Occupied);
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var directory = Directory.CreateTempSubdirectory("war-workload-");
        try
        {
            var path = Path.Combine(directory.FullName, "campaign.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            Assert.Equal(7 * CampaignCount, loaded.Snapshot.Wars.Decisions.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var restored = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()));
            var before = new WarQuery(sim.World, Person(0));
            var after = new WarQuery(restored, Person(0));
            Assert.Equal(before.ReadKnown().ToArray(), after.ReadKnown().ToArray());
            Assert.Single(after.ReadKnown(), view => view.Participation is not null);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"war_save_ms={save.TotalMilliseconds:F3} war_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
