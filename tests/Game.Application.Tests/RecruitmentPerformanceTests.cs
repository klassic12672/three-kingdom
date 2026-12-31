using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.RecruitmentExample;
using Post = Game.Application.Tests.CrisisExample;
using Study = Game.Application.Tests.ProgressionExample;

namespace Game.Application.Tests;

public sealed class RecruitmentPerformanceTests(ITestOutputHelper output)
{
    private const int Turns = 6;
    private static readonly int[] Posts = Enumerable.Range(0, Factions).ToArray();

    [Fact]
    public void SixtyGeneralsRecomputePermissionsAfterAssignmentAndStudyInEitherOrder()
    {
        var initial = OpenEconomy(1_160, peoplePerFaction: 50).World.CaptureSnapshot();
        Assert.Equal(1_160, initial.Economy.Sites.Count);
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(20, initial.Politics.Factions.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"recruitment_checksum={forward.Value}");
        Assert.Equal("d725bba514d62e9a5cbdc3ffff620df31b25d88411fc9095e092418ba5bc29ff", forward.Value);
    }

    private static CampaignSimulation Begin(WorldSnapshot initial, bool reverse)
    {
        // Half of the armies have an opening. The others must exchange units
        // even though the general's personnel ceiling has room for more.
        var armies = Posts.Select(i => Roster(initial, i, i < 10 ? 17 : 18)).ToArray();
        var owners = Posts.Select(i => new ResearchOwner(Faction(i), Study.Civil)).ToArray();
        var profiles = armies.SelectMany(a => a.Contingents).Select(c => Profile(c.GeneralId)).ToArray();
        var types = Enum.GetValues<UnitCategory>().Select(Template).ToArray();
        if (reverse)
        {
            Array.Reverse(armies);
            Array.Reverse(owners);
            Array.Reverse(types);
            profiles = profiles.Reverse().Select(p => p with { Permissions = p.Permissions.Reverse().ToArray() }).ToArray();
        }
        Assert.Equal(60, profiles.Length);
        Assert.Equal(350, armies.SelectMany(a => a.Contingents).Sum(c => c.Units.Count));
        return new(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, armies),
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar, Research(Turns), owners),
            Recruitment = RecruitmentWorldSnapshot.Open(initial.Calendar, new(1, types, profiles)),
        }));
    }

    private static CampaignCommand Assign(CampaignSimulation sim, int i, EntityId id, int turn)
    {
        var army = sim.World.Armies.GetArmy(id)!;
        var source = army.Contingents[turn % 3];
        var receiver = army.Contingents[(turn + 2) % 3];
        bool exchange = receiver.Units.Count == ArmySystem.UnitsPerGeneral;
        return CampaignCommand.Create(new($"command:recruit/army{i}/turn{turn}"), Person(i),
            sim.World.Calendar.Date, new ArmyOrganizationCommandPayload(
                exchange ? ArmyOrganizationAction.Exchange : ArmyOrganizationAction.Transfer, id, Faction(i), army.Revision,
                source.ContingentId, receiver.ContingentId, source.Units[0].UnitId,
                exchange ? receiver.Units[0].UnitId : null));
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = Begin(initial, reverse);
        var ids = Posts.Select(i => PostArmy(initial, i)).ToArray();
        var readers = Posts.Select(i => new RecruitmentQuery(sim.World, Person(i))).ToArray();
        for (int turn = 0; turn < Turns; turn++)
        {
            var orders = Posts.SelectMany(i => new[]
            {
                Assign(sim, i, ids[i], turn),
                Study.StudyOrder(sim, Faction(i), Person(i), Node, turn),
            }).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var check = sim.Submit(order);
                Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(i => i.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            Assert.Equal(Factions, events.Count(e => e.Payload is ArmyReorganizedEventPayload));
            Assert.Equal(Factions, events.Count(e => e.Payload is ResearchAdvancedEventPayload));
            Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);

            int open = 0, forecasts = 0;
            TimeSpan fresh = default, cached = default;
            foreach (int i in Posts)
            {
                var roster = sim.World.Armies.GetArmy(ids[i])!;
                foreach (var wing in roster.Contingents)
                {
                    start = Stopwatch.GetTimestamp();
                    var report = readers[i].Read(ids[i], wing.GeneralId);
                    fresh = Max(fresh, Stopwatch.GetElapsedTime(start));
                    start = Stopwatch.GetTimestamp();
                    var again = readers[i].Read(ids[i], wing.GeneralId);
                    cached = Max(cached, Stopwatch.GetElapsedTime(start));
                    Assert.NotNull(report);
                    Assert.Same(report, again);
                    Assert.Equal(turn + 1, report.ArmyRevision);
                    Assert.Equal(wing.Units.Count, report.Capacity.Units);
                    forecasts += report.Types.Count;
                    if (report.Capacity.FreeSlots == 0)
                    {
                        Assert.All(report.Types, t => Assert.Contains(t.Blocks, b => b.Issue == RecruitmentIssue.UnitLimit));
                        continue;
                    }
                    open++;
                    Assert.True(Entry(report, UnitCategory.LineInfantry).Permitted);
                    Assert.Equal(10, Entry(report, UnitCategory.ShieldInfantry).TrainingDays);
                    Assert.False(Entry(report, UnitCategory.Siege).Permitted);
                    Assert.Equal(turn == Turns - 1, Entry(report, UnitCategory.SpearInfantry).Permitted);
                }
            }
            Assert.Equal(10, open);
            Assert.Equal(60 * Enum.GetValues<UnitCategory>().Length, forecasts);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={cached.TotalMilliseconds:F3} fresh_ms={fresh.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Recruitment turn took {elapsed}.");
                Assert.True(fresh < TimeSpan.FromMilliseconds(50), $"Fresh recruitment report took {fresh}.");
                Assert.True(cached < TimeSpan.FromMilliseconds(50), $"Cached recruitment report took {cached}.");
            }
        }

        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum, ids);
        return checksum;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum, EntityId[] ids)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("recruitment-");
        try
        {
            var path = Path.Combine(folder.FullName, "catalog.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"recruitment_save_ms={save.TotalMilliseconds:F3} recruitment_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            foreach (int i in Posts)
            {
                var before = new RecruitmentQuery(sim.World, Person(i));
                var after = new RecruitmentQuery(replay.World, Person(i));
                foreach (var wing in sim.World.Armies.GetArmy(ids[i])!.Contingents)
                {
                    var original = before.Read(ids[i], wing.GeneralId);
                    Assert.NotNull(original);
                    Assert.Equal(Encode(original), Encode(after.Read(ids[i], wing.GeneralId)));
                }
            }
            foreach (var session in new[] { sim, replay })
                Post.SubmitAll(session, Posts.Select(i => Assign(session, i, ids[i], Turns)));
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Recruitment save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Recruitment load took {load}.");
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
