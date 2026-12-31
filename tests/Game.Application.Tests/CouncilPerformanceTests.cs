using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;
using Act = Simulation.Core.CourtAction;

namespace Game.Application.Tests;

public sealed class CouncilPerformanceTests(ITestOutputHelper output)
{
    private const int Factions = 20;
    private const int PeoplePerFaction = 50;
    private const int BlocsPerFaction = 10;

    [Fact]
    public void CouncilDecisionsConstrainGrantsAndReplayAcrossTwentyFactions()
    {
        var initial = Example();
        var forward = Run(initial, reverse: false);
        var reverse = Run(initial, reverse: true);
        Assert.Equal(forward, reverse);
        Assert.Equal("0ab68f3351b6ed7782ff1599ee0cb9e6ac6c02a0e5d1a770fcd477cf16b006a5", forward.Value);
        output.WriteLine($"court_checksum={forward.Value}");
    }

    private SimulationChecksum Run(WorldSnapshot initial, bool reverse)
    {
        var sim = new CampaignSimulation(WorldState.Restore(initial));
        var query = new CouncilQuery(sim.World, Person(0));
        for (int turn = 0; turn < 8; turn++)
        {
            var orders = Orders(turn, sim.World.Calendar.Date).ToArray();
            if (reverse) Array.Reverse(orders);
            long start = Stopwatch.GetTimestamp();
            foreach (var order in orders)
            {
                Assert.True(sim.Submit(order).IsValid);
            }
            var events = sim.ResolveTurn();
            var elapsed = Stopwatch.GetElapsedTime(start);
            Assert.Equal(orders.Length, events.Count);
            int cancelled = events.Count(item => item.Payload is CommandCancelledEventPayload);
            Assert.Equal(turn == 7 ? 20 : 0, cancelled);

            var expected = query.Read()!;
            start = Stopwatch.GetTimestamp();
            var cached = query.Read();
            var read = Stopwatch.GetElapsedTime(start);
            Assert.Same(expected, cached);
            Assert.Equal(turn >= 6 ? 8_000 : 0, expected.ReserveFloor);
            Assert.Equal(turn == 7 ? 8_000 : 10_000, expected.UnallocatedReserve);
            output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"reverse={reverse} turn={turn + 1} commands={orders.Length} cancelled={cancelled} total_ms={elapsed.TotalMilliseconds:F3} cached_ms={read.TotalMilliseconds:F3}"));
#if !DEBUG
            if (OperatingSystem.IsMacOS() && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(elapsed < TimeSpan.FromSeconds(3), $"Political turn took {elapsed}.");
                Assert.True(read < TimeSpan.FromMilliseconds(100), $"Cached council read took {read}.");
            }
#endif
        }

        for (int f = 0; f < Factions; f++)
        {
            Assert.Equal(f % 2 == 0 ? 8_000 : 7_500, sim.World.SubfactionGovernance.GetReserve(Faction(f)));
        }
        return SimulationChecksum.Compute(sim.World.CaptureSnapshot());
    }

    private static IEnumerable<CampaignCommand> Orders(int turn, CampaignDate date)
    {
        for (int f = 0; f < Factions; f++)
        {
            int leader = f * PeoplePerFaction;
            if (turn == 7)
            {
                for (int b = 0; b < BlocsPerFaction; b++)
                {
                    yield return CampaignCommand.Create(new($"command:council/grant/{f}/{b}"), Person(leader), date,
                        new SubfactionDecisionCommandPayload(Bloc(f, b), SubfactionAction.Allocate, 0, 250));
                }
                continue;
            }

            var action = turn switch
            {
                0 or 2 => Act.Nominate,
                1 or 3 => Act.Accept,
                4 => Act.ProposeReserve,
                5 => Act.Support,
                _ => f % 2 == 0 ? Act.Adopt : Act.Reject,
            };
            int offset = turn switch { 1 or 4 => 1, 3 or 5 => 2, _ => 0 };
            yield return CampaignCommand.Create(new($"command:council/stage/{f}/{turn}"), Person(leader + offset), date,
                new CourtDecisionCommandPayload(Court(f), action, turn,
                    OfficeId: turn is 0 or 2 ? Office(f, turn / 2) : null,
                    CandidateId: turn is 0 or 2 ? Person(leader + turn / 2 + 1) : null,
                    ReserveFloor: turn == 4 ? 8_000 : null));
        }
    }

    private static WorldSnapshot Example()
    {
        var people = Enumerable.Range(0, Factions * PeoplePerFaction).ToArray();
        var groups = Enumerable.Range(0, Factions).ToArray();
        var roster = CharacterWorldSnapshot.Empty with
        {
            CharacterDefinitions = people.Select(i =>
            {
                EntityId name = new($"loc:test/p{i}");
                return new CharacterDefinition(CharacterContractVersions.Definition, Person(i), name, new(150, 1, 1),
                    [], [], [], [], [], new(name, null), new(CharacterOriginKind.Generated,
                        CharacterHistoricalClassification.Fictional, Person(i), null, [], []), null, null, []);
            }).ToArray(),
            CharacterStates = people.Select(i => new CharacterState(CharacterContractVersions.State, Person(i),
                [], [], CharacterConditionState.Default)).ToArray(),
        };
        var politics = new PoliticalWorldSnapshot(1,
            groups.Select(f => new FactionState(1, Faction(f), new($"loc:test/f{f}"), Person(f * PeoplePerFaction))).ToArray(),
            groups.SelectMany(f => Enumerable.Range(0, BlocsPerFaction).Select(b => new SubfactionState(
                1, Bloc(f, b), new($"loc:test/b{f}/{b}"), Faction(f), Person(f * PeoplePerFaction + 3 + b)))).ToArray(),
            people.Select(i =>
            {
                int f = i / PeoplePerFaction;
                int b = i % PeoplePerFaction - 3;
                return new PoliticalMembership(1, Person(i), Faction(f), b >= 0 ? Bloc(f, b % BlocsPerFaction) : null);
            }).ToArray(), []);
        var governance = new SubfactionGovernanceSnapshot(1, groups.Select(f => new FactionBudget(1, Faction(f), 10_000)).ToArray(), []);
        var courts = new CourtWorldSnapshot(1, groups.Select(f => CourtState.Create(new(1, Court(f),
            Faction(f), new($"loc:test/c{f}"), Office(f, 0), Office(f, 1)))).ToArray());
        return WorldState.Create(new(191, 1, 1), 20261230, [], GeographicWorldSnapshot.Empty,
            roster).CaptureSnapshot() with { Politics = politics, SubfactionGovernance = governance, Courts = courts };
    }

    private static EntityId Court(int f) => new($"court:test/c{f}");
    private static EntityId Office(int f, int seat) => new($"office:test/o{f}/{seat}");
    private static EntityId Person(int index) => new($"character:test/p{index}");
    private static EntityId Bloc(int f, int b) => new($"subfaction:test/b{f}/{b}");
    private static EntityId Faction(int f) => new($"faction:test/f{f}");
}
