using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Simulation.Core.AdministrationAction;

namespace Game.Application.Tests;

public sealed class AdministrationPerformanceTests(ITestOutputHelper output)
{
    private const int Localities = 1_160;
    private const int Posts = 200;

    [Fact]
    public void TenOfficialsPerFactionExerciseSimultaneousDelegationsAndRates()
    {
        var world = OpenEconomy(Localities, peoplePerFaction: 50).World;
        var seats = Enumerable.Range(0, Localities).Select(i => new AdministrativeSite(County(i))).ToArray();
        var officers = Enumerable.Range(0, Posts)
            .Select(i => new OfficerProfile(Officer(i), 500 + i, 900 - i)).ToArray();
        var initial = world.CaptureSnapshot() with
        {
            Administration = AdministrationWorldSnapshot.Open(world, seats, officers),
        };
        Assert.Equal(1_000, initial.Characters.CharacterDefinitions.Count);
        Assert.Equal(Factions, initial.Politics.Factions.Count);
        Assert.Equal(Localities, initial.Administration.Sites.Count);
        var forward = Run(initial, reverse: false);
        Assert.Equal(forward, Run(initial, reverse: true));
        output.WriteLine($"administration_checksum={forward.Value}");
        Assert.Equal("7927cba6861067cb0ad7380ff7f3b9745676179aad5252f1d5c66b5c7810c006", forward.Value);
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var reader = new AdministrationQuery(sim.World, Officer(0));
        var authority = new AdministrationQuery(sim.World, Person(0));
        foreach (var action in new AdministrationAction?[] { Nominate, Accept, AdministrationAction.Delegate, null })
        {
            var period = sim.World.Calendar;
            var orders = Enumerable.Range(0, Posts).Select(i => action is { } step
                ? Decision(sim, step, i) : LocalRate(sim, i)).ToArray();
            if (reverse) Array.Reverse(orders);
            var start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                var validation = sim.Submit(order);
                Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(issue => issue.Message)));
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(Posts + 1, events.Count);
            Assert.Equal(Posts, events.Count(e => action is null
                ? e.Payload is EconomicPolicySetEventPayload : e.Payload is AdministrationDecidedEventPayload));
            var close = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
            Assert.Equal(period, close.Period);
            var query = action == Nominate ? authority : reader;
            var id = County(0);
            var report = Assert.IsType<AdministrationView>(query.Read(id));
            start = Stopwatch.GetTimestamp();
            var cached = query.Read(id);
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(report, cached);
            Assert.Equal(action == Nominate ? Officer(0) : null, report.NomineeId);
            var operations = Assert.IsType<CivilOperationsView>(report.Operations);
            Assert.Equal(action == Nominate ? null : Officer(0), operations.AdministratorId);
            Assert.Equal(action is AdministrationAction.Delegate or null ? AdministrationSystem.DelegatedTaxLimit : 0,
                operations.DelegatedTaxLimit);
            Assert.Equal(action is null ? 300 : 0, operations.TaxPermille);
            Assert.Equal(close.TaxCollected, Enumerable.Range(0, Factions).Sum(i => sim.World.Economy.GetTreasury(Faction(i))));
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={period.TurnIndex - initial.Calendar.TurnIndex + 1} commands={orders.Length} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
            if (EnforceLocalBudget)
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Administration turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached report took {read}.");
            }
        }

        long remitted = 0;
        for (int i = 0; i < Posts; i++)
        {
            var admin = sim.World.Administration.GetLocality(County(i))!;
            Assert.Equal(Officer(i), admin.Mandate.Appointment!.CharacterId);
            Assert.True(admin.Mandate.Appointment.Delegated);
            Assert.Equal(300, sim.World.Economy.GetLocality(County(i))!.TaxPermille);
            var statement = Assert.IsType<AdministrationStatement>(admin.LastStatement);
            Assert.Equal(Officer(i), statement.AdministratorId);
            Assert.True(statement.GrossTax > 0);
            Assert.Equal(statement.GrossTax, statement.Leakage + statement.Retained + statement.Remitted);
            remitted += statement.Remitted;
        }
        Assert.True(remitted > 0);
        Assert.Equal(remitted, Enumerable.Range(0, Factions).Sum(i => sim.World.Economy.GetTreasury(Faction(i))));
        Assert.Equal(116_000, sim.World.Population.GetLocalityIds().Sum(id => sim.World.Population.GetLocality(id)!.People));
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        if (!reverse) VerifySave(sim, checksum);
        return checksum;
    }

    private void VerifySave(CampaignSimulation sim, SimulationChecksum checksum)
    {
        var envelope = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var directory = Directory.CreateTempSubdirectory("administration-workload-");
        try
        {
            var path = Path.Combine(directory.FullName, "civil.gz");
            var store = new SaveStore();
            long stamp = Stopwatch.GetTimestamp();
            store.SaveAtomic(path, envelope);
            var save = Stopwatch.GetElapsedTime(stamp);
            stamp = Stopwatch.GetTimestamp();
            var loaded = store.Load(path);
            var load = Stopwatch.GetElapsedTime(stamp);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"administration_save_ms={save.TotalMilliseconds:F3} administration_load_ms={load.TotalMilliseconds:F3} bytes={new FileInfo(path).Length}"));
            Assert.Equal(Localities, loaded.Snapshot.Administration.Sites.Count);
            Assert.Equal(3 * Posts, loaded.Snapshot.Administration.Decisions.Count);
            Assert.Equal(Posts, loaded.Snapshot.Economy.Policies.Count);
            Assert.Equal(4, loaded.Snapshot.Economy.Closings.Count);
            Assert.Equal(checksum.Value, loaded.Checksum);
            var replay = WorldState.Restore(loaded.Snapshot);
            Assert.Equal(checksum, SimulationChecksum.Compute(replay.CaptureSnapshot()));
            for (int i = 0; i < Posts; i++)
            {
                var before = new AdministrationQuery(sim.World, Officer(i)).Read(County(i));
                var after = new AdministrationQuery(replay, Officer(i)).Read(County(i));
                Assert.NotNull(before);
                Assert.Equal(before, after);
            }
            if (EnforceLocalBudget)
            {
                Assert.True(save < TimeSpan.FromSeconds(5), $"Administration save took {save}.");
                Assert.True(load < TimeSpan.FromSeconds(5), $"Administration load took {load}.");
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
