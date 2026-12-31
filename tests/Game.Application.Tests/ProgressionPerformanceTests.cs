using System.Diagnostics;
using System.Text.Json;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.ProgressionExample;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class ProgressionPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private const int Families = 200;
    private const int Owners = Families + 2 * Factions;
    private static readonly EntityId[] LegacyPlan = [Tradition, Tradition, Mentor, Tactics, Practice];
    private static readonly EntityId[] CivilPlan = [Register, Register, Tax, School, Charter];

    [Fact]
    public void IndependentBranchesAgreeAcrossCatalogOwnerAndSubmissionOrders()
    {
        var world = EconomyExample.OpenEconomy(Localities, peoplePerFaction: 50).World;
        var indexes = Enumerable.Range(0, Factions).ToArray();
        var houses = Enumerable.Range(0, Families).Select(i =>
            Enumerable.Range(0, 5).Select(k => Person(i + k * Families)).ToArray()).ToArray();
        var people = world.CaptureSnapshot().Characters;
        Assert.Equal(1_000, people.CharacterDefinitions.Count);
        Assert.Equal(Localities, world.Population.GetLocalityIds().Count);
        var sim = new CampaignSimulation(WorldState.Restore(world.CaptureSnapshot() with
        {
            Characters = WithFamilies(people, houses),
            Administration = AdministrationWorldSnapshot.Open(world,
                indexes.Select(i => new AdministrativeSite(County(i))).ToArray(),
                indexes.Select(i => new OfficerProfile(Officer(i), 800, 900)).ToArray()),
            Construction = ConstructionWorldSnapshot.Open(world.Calendar,
                indexes.Select(i => new ConstructionSite(County(i), [FacilityKind.CountyOffice], true)).ToArray()),
        }));
        foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
            Post.SubmitAll(sim, indexes.Select(i => Decision(sim, action, i)));

        var owners = houses.Select((members, i) => new StudyPlan(new(Family(i), Lineage), members[0], LegacyPlan))
            .Concat(indexes.Select(i => new StudyPlan(new(Faction(i), Civil, County(i)), Person(i), CivilPlan)))
            .Concat(indexes.Select(i => new StudyPlan(new(Bloc(i), Civil, County(i)), Post.BlocLeader(i), CivilPlan)))
            .ToArray();
        Assert.Equal(Owners, owners.Length);
        var initial = sim.World.CaptureSnapshot();
        var forward = Run(initial, owners, reverse: false);
        Assert.Equal(forward, Run(initial, owners.Reverse().ToArray(), reverse: true));
        output.WriteLine($"progression_checksum={forward.Value}");
        Assert.Equal("0f1e508de1d21d0b9df8fbe3560d2a141de8ed8d53dd99e4c040a7421168a09b", forward.Value);
    }

    private sealed record StudyPlan(ResearchOwner Owner, EntityId Actor, EntityId[] Steps);

    private SimulationChecksum Run(WorldSnapshot initial, StudyPlan[] owners, bool reverse)
    {
        var catalog = reverse ? Catalog with { Nodes = Catalog.Nodes.Reverse().ToArray() } : Catalog;
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar, catalog, owners.Select(o => o.Owner).ToArray()),
        }));
        var reader = new ProgressionQuery(sim.World, Person(0));
        for (int turn = 0; turn < CivilPlan.Length; turn++)
        {
            var orders = owners.Select(o => StudyOrder(sim, o.Owner.OwnerId, o.Actor, o.Steps[turn], turn)).ToArray();
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var result = sim.Submit(order);
                Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
            Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            var studies = events.Select(e => e.Payload).OfType<ResearchAdvancedEventPayload>().ToArray();
            Assert.Equal(Owners, studies.Length);
            Assert.Equal(turn == 0 ? 0 : Owners, studies.Sum(s => s.Unlocked.Count));
            var report = Assert.IsType<ProgressionView>(reader.Read(Faction(0)));
            start = Stopwatch.GetTimestamp();
            var cached = reader.Read(Faction(0));
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(report, cached);
            Assert.Equal(turn + 1, report.Revision);
            Assert.Equal(turn, report.Nodes.Count(n => n.Active));
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Progression turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached branch took {read}.");
            }
        }

        foreach (var plan in owners)
        {
            var branch = Assert.IsType<OwnerProgress>(sim.World.Progression.GetOwner(plan.Owner.OwnerId));
            Assert.Equal(plan.Owner, branch.Owner);
            Assert.Equal(plan.Steps.Length, branch.Revision);
            Assert.Equal(4, branch.Nodes.Count);
            Assert.All(branch.Nodes, n => Assert.True(n.Active));
        }
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum, owners);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum, StudyPlan[] owners)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("progression-workload-");
        try
        {
            var path = Path.Combine(folder.FullName, "research.gz");
            var store = new SaveStore();
            long start = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(start);
            start = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(start);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"progression_save_ms={save.TotalMilliseconds:F3} progression_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(Owners * CivilPlan.Length, loaded.Snapshot.Progression.Decisions.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            var options = SimulationJson.CreateOptions();
            foreach (var plan in owners)
            {
                var before = new ProgressionQuery(sim.World, plan.Actor).Read(plan.Owner.OwnerId);
                var after = new ProgressionQuery(replay.World, plan.Actor).Read(plan.Owner.OwnerId);
                Assert.NotNull(before);
                Assert.Equal(JsonSerializer.Serialize(before, options), JsonSerializer.Serialize(after, options));
            }

            foreach (var session in new[] { sim, replay })
            {
                Post.SubmitAll(session, [ConstructionExample.Order(session, 0, ConstructionAction.Suspend)]);
                var reader = new ProgressionQuery(session.World, Person(0));
                Assert.Equal(Register, Assert.Single(reader.Read(Faction(0))!.Nodes, n => n.Active).NodeId);
                Assert.All(reader.Read(Family(0))!.Nodes, n => Assert.True(n.Active));
                Assert.All(session.World.Progression.GetOwner(Faction(1))!.Nodes, n => Assert.True(n.Active));
                Assert.Single(session.World.Progression.GetOwner(Bloc(0))!.Nodes, n => n.Active);
            }
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Progression save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Progression load took {load}.");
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
