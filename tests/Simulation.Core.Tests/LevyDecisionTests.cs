using static Simulation.Core.LevyAction;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class LevyDecisionTests
{
    internal static readonly LevySite Valley = new(Pop.L1, Pop.Group, War.ArmyA, 20);
    internal static readonly LevySite Port = new(Pop.L2, Pop.GroupB, War.ArmyB, 10);

    internal static CampaignSimulation Enable(CampaignSimulation sim, params LevySite[] sites)
    {
        var snapshot = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(snapshot with { Levies = LevyWorldSnapshot.Open(snapshot.Calendar, sites) }));
    }

    internal static CampaignSimulation Create(int capacity = 20) =>
        Enable(Econ.Create(), Valley with { Capacity = capacity });

    internal static CampaignSimulation Seed(long stores = 10_000, int acceptance = 500, int plots = 20,
        Func<PopulationGroup, PopulationGroup>? profile = null)
    {
        var start = Pop.Domestic();
        var geography = start.Geography with
        {
            Locations = start.Geography.Locations.Select(l => l.StopId == Map.A
                ? l with { Stores = stores, LocalAcceptance = acceptance } : l).ToArray(),
        };
        var census = Pop.Open(start with { Geography = geography }).World.CaptureSnapshot();
        if (profile is not null)
        {
            census = census with
            {
                Population = census.Population with
                {
                    Registers = census.Population.Registers.Select(r => r.LocalityId == Pop.L1
                        ? r with { Groups = [profile(Assert.Single(r.Groups))] } : r).ToArray(),
                },
            };
        }
        return Enable(Econ.Enable(new(WorldState.Restore(census)), Econ.Valley with { FarmPlots = plots, Workshops = 40 },
            Econ.Port), Valley);
    }

    internal static LocalLevy Seat(CampaignSimulation sim) =>
        Assert.IsType<LocalLevy>(sim.World.Levies.GetLocality(Pop.L1));

    internal static LevyStatement Last(CampaignSimulation sim) => Assert.IsType<LevyStatement>(Seat(sim).LastStatement);

    internal static LevyOptions Limits(CampaignSimulation sim) =>
        Assert.IsType<LevyOptions>(sim.World.Levies.Options(Pop.L1, War.RulerA));

    internal static CampaignCommand Request(CampaignSimulation sim, LevySite site, EntityId actor, EntityId faction,
        LevyAction action, int amount = 0, string tag = "order") =>
        CampaignCommand.Create(new($"command:levy/{site.LocalityId.Value.Replace(':', '/')}/{tag}/{(int)action}/{sim.World.Calendar.TurnIndex}"),
            actor, sim.World.Calendar.Date, new LevyCommandPayload(action, faction, site.LocalityId,
                sim.World.Levies.GetLocality(site.LocalityId)!.Revision, Pop.At(sim, site.LocalityId).Revision, amount));

    internal static CampaignCommand Order(CampaignSimulation sim, LevyAction action, int amount = 0, string tag = "order") =>
        Request(sim, Valley, War.RulerA, War.A, action, amount, tag);

    internal static LevyDecidedEventPayload Decide(CampaignSimulation sim, LevyAction action, int amount = 0,
        string tag = "order") => Execute(sim, Order(sim, action, amount, tag));

    internal static LevyDecidedEventPayload Execute(CampaignSimulation sim, CampaignCommand order)
    {
        var r = Assert.IsType<LevyCommandPayload>(order.Payload);
        var site = sim.World.Levies.GetLocality(r.LocalityId)!.Site;
        Econ.Close(sim, order);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var result = Assert.IsType<LevyDecidedEventPayload>(item.Payload);
        Assert.Equal(LevySystem.CommandType, order.CommandType);
        Assert.Equal(LevySystem.EventType, item.EventType);
        Assert.Equal(LevySystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        Assert.Equal(LevySystem.Version, result.ContractVersion);
        Assert.Equal(order.IssuingActor, result.ActorId);
        Assert.Equal(order.CommandId, result.CommandId);
        Assert.Equal(order.Priority, result.Priority);
        Assert.Equal(order.IssuedDate, result.Date);
        Assert.Equal(r, result.Request);
        Assert.Equal(r.ExpectedRevision + 1, result.Revision);
        Assert.Equal(site.ArmyId, result.ArmyId);
        Assert.Equal(site.GroupId, result.GroupId);
        return result;
    }

    internal static CampaignSimulation Replay(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var replay = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        foreach (var site in snapshot.Levies.Sites)
        {
            var id = site.LocalityId;
            Assert.Equal(sim.World.Levies.GetLocality(id), replay.World.Levies.GetLocality(id));
            Assert.Equal(Pop.At(sim, id).Groups.ToArray(), Pop.At(replay, id).Groups.ToArray());
            Assert.Equal(sim.World.Population.GetSeat(id), replay.World.Population.GetSeat(id));
            Assert.Equal(Econ.Account(sim, id), Econ.Account(replay, id));
        }
        return replay;
    }

    [Fact]
    public void DeploymentRequiresAnExplicitUniqueGarrisonAndEconomicCensus()
    {
        var bare = Pop.Create();
        Assert.Throws<SimulationValidationException>(() => Enable(bare, Valley));
        var sim = Econ.Create();
        Assert.Empty(sim.World.CaptureSnapshot().Levies.Sites);
        Assert.Null(sim.World.Levies.GetLocality(Pop.L1));
        Assert.Null(sim.World.Levies.Options(Pop.L1, War.RulerA));
        Assert.False(sim.Submit(Order(Create(), Raise, 1)).IsValid);
        LevySite[][] invalid =
        [
            [Valley, Valley], [null!], [Valley with { Capacity = 0 }], [Valley with { Capacity = -1 }],
            [Valley with { Capacity = LevySystem.MaximumCapacity + 1 }],
            [Valley with { GroupId = Pop.GroupB }], [Valley with { GroupId = new("population:test/missing") }],
            [Valley with { ArmyId = War.ArmyB }], [Valley with { ArmyId = new("army:test/missing") }],
            [Valley with { LocalityId = Pop.L2 }], [Valley with { LocalityId = new("locality:test/missing") }],
        ];
        foreach (var sites in invalid)
            Assert.Throws<SimulationValidationException>(() => Enable(sim, sites));
        Assert.Throws<SimulationValidationException>(() => Seed(profile: g => g with { MilitaryAgePerHousehold = 0 }));
        var original = Econ.Enable(Pop.Open(War.Initial().World.CaptureSnapshot()), Econ.Valley, Econ.Port);
        LevySite[] mutable = [Port, Valley];
        var first = Enable(original, mutable);
        var other = Enable(original, Valley, Port);
        mutable[1] = Port;
        Assert.Equal(Valley, Seat(first).Site);
        Assert.Equal(SimulationChecksum.Compute(first.World.CaptureSnapshot()), SimulationChecksum.Compute(other.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReservedGroupIdCannotCollideWithAnyExistingLineage(bool atHome)
    {
        var snapshot = Econ.Create().World.CaptureSnapshot();
        var id = atHome ? LevySystem.Dependants(Pop.Group) : LevySystem.Returnees(Pop.Group);
        var census = snapshot.Population with
        {
            Registers = snapshot.Population.Registers.Select(r => r.LocalityId == Pop.L2
                ? r with { Groups = [Assert.Single(r.Groups) with { GroupId = id }] } : r).ToArray(),
        };
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with { Population = census }));
        Assert.Throws<SimulationValidationException>(() => Enable(sim, Valley));
    }

    [Fact]
    public void MalformedOrUnauthorizedOrdersCannotDebitPeopleOrSupplies()
    {
        var sim = Create(9);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var order = Order(sim, Raise, 9);
        var r = Assert.IsType<LevyCommandPayload>(order.Payload);
        foreach (var payload in new[]
        {
            r with { Action = (LevyAction)99 }, r with { Amount = 10 }, r with { Amount = 0 },
            r with { Amount = -1 }, r with { Amount = int.MaxValue }, r with { Action = Disband },
            r with { Action = Disband, Amount = 0 }, r with { Action = Resupply },
            r with { FactionId = War.B }, r with { LocalityId = Pop.L2 },
            r with { ExpectedRevision = 1 }, r with { CensusRevision = 1 },
            r with { ExpectedRevision = -1 }, r with { CensusRevision = -1 },
        })
            Assert.False(sim.Submit(order with { Payload = payload }).IsValid);
        foreach (var invalid in new[]
        {
            order with { Phase = ResolutionPhase.Economy }, order with { Phase = ResolutionPhase.Systems },
            order with { Phase = ResolutionPhase.BackgroundCommit }, order with { IssuingActor = War.RulerB },
            order with { IssuingActor = War.CommanderA }, order with { IssuingActor = new("character:test/absent") },
            order with { IssuedDate = order.IssuedDate.AddDays(1) },
            order with { IssuedDate = sim.World.Calendar.NextTurn().Date },
            order with { CommandId = EconomySystem.CloseId(order.IssuedDate) },
        })
            Assert.False(sim.Submit(invalid).IsValid);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Equal(9, Limits(sim).CanRaise);
        Assert.Null(sim.World.Levies.Options(Pop.L1, War.RulerB));
        Assert.Null(sim.World.Levies.Options(Pop.L2, War.RulerA));
        Assert.Equal(9, Execute(sim, order).Request.Amount);
        Assert.Equal(0, Limits(sim).CanRaise);
        Assert.True(Limits(sim).CanDisband);
        Assert.False(sim.Submit(Order(sim, Raise, 1)).IsValid);
        Assert.False(sim.Submit(Order(sim, Disband, 1)).IsValid);
        Assert.False(sim.Submit(Order(sim, Resupply, 0)).IsValid);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(29, 0)]
    [InlineData(30, 0)]
    [InlineData(31, 1)]
    [InlineData(36, 8)]
    [InlineData(37, 10)]
    [InlineData(44, 20)]
    [InlineData(long.MaxValue, 20)]
    public void InitialLimitReservesCivilianDemandThenSevenDaysOfRations(long stores, int expected)
    {
        var sim = Seed(stores);
        Assert.Equal(30, Limits(sim).CivilianReserve);
        Assert.Equal(expected, Limits(sim).CanRaise);
        Assert.False(sim.Submit(Order(sim, Raise, expected + 1)).IsValid);
        if (expected == 0) return;
        var spent = (expected * 7 + 9) / 10;
        Assert.Equal(spent, Decide(sim, Raise, expected).StoresSpent);
        Assert.Equal(stores - spent, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).Shortfall);
        Assert.Equal(expected, Seat(Replay(sim)).Ready);
    }

    [Fact]
    public void CivilianReserveRoundsTheExistingFractionUpBeforeTheNextTurn()
    {
        var sim = Seed(profile: g => g with { RegisteredHouseholds = 1, MembersPerHousehold = 3 });
        Econ.Close(sim);
        Assert.Equal(9, Econ.Account(sim, Pop.L1).DemandRemainder);
        Assert.Equal(3, Limits(sim).CivilianReserve);
        Assert.Equal(1, Limits(sim).CanRaise);
    }

    [Theory]
    [InlineData(399, false)]
    [InlineData(400, true)]
    public void CooperationHasAnExactLowerBound(int acceptance, bool permitted)
    {
        var sim = Seed(acceptance: acceptance);
        Assert.Equal(permitted, sim.Submit(Order(sim, Raise, 1)).IsValid);
    }

    [Fact]
    public void RefugeesAndOverlappingTraitsDoNotInflateTheNumberOfRecruits()
    {
        var sim = Seed(profile: g => g with
        {
            RegisteredHouseholds = 2, RefugeeHouseholds = 18, MilitaryAgePerHousehold = 5,
            SkilledPerHousehold = 5, ElitesPerHousehold = 5,
        });
        var before = Pop.At(sim, Pop.L1);
        Assert.Equal(100, before.MilitaryAge);
        Assert.Equal(2, Limits(sim).CanRaise);
        Decide(sim, Raise, 2);
        var after = Pop.At(sim, Pop.L1);
        Assert.Equal(98, after.People);
        Assert.Equal(98, after.MilitaryAge);
        Assert.Equal(98, after.SkilledLabor);
        Assert.Equal(98, after.LocalElites);
        Assert.Equal(90, after.Refugees);
        Assert.Equal(100, before.People);
        var replay = Replay(sim);
        Decide(replay, Disband);
        Assert.Equal(before.Groups.ToArray(), Pop.At(replay, Pop.L1).Groups.ToArray());
    }

    [Fact]
    public void SinglePersonHouseholdsCanLeaveWithoutInventingZeroMemberFamilies()
    {
        var sim = Seed(profile: g => g with { MembersPerHousehold = 1, MilitaryAgePerHousehold = 1,
            SkilledPerHousehold = 0, ElitesPerHousehold = 0 });
        var opening = Pop.At(sim, Pop.L1);
        Decide(sim, Raise, 20);
        Assert.Empty(Pop.At(sim, Pop.L1).Groups);
        Assert.Equal(0, Pop.At(sim, Pop.L1).People);
        var restored = Replay(sim);
        Decide(restored, Disband);
        Assert.Equal(opening.Groups.ToArray(), Pop.At(Replay(restored), Pop.L1).Groups.ToArray());
    }

    [Fact]
    public void PrepaidRationsCoverAlternatingTurnsAndBoundTheNextAllocation()
    {
        var sim = Create();
        var issued = Decide(sim, Raise, 10);
        Assert.Equal(7, issued.StoresSpent);
        Assert.Equal(10, Last(sim).Raised);
        Assert.Equal(40, Last(sim).RationsConsumedTenths);
        Assert.Equal(30, Seat(sim).RationTenths);
        Assert.Equal(25, Limits(sim).CanResupply);
        Assert.False(sim.Submit(Order(sim, Resupply, 26)).IsValid);
        Assert.Equal(25, Decide(sim, Resupply, 25).StoresSpent);
        Assert.Equal(30, Last(sim).RationsConsumedTenths);
        Assert.Equal(250, Seat(sim).RationTenths);
        Assert.Equal(3, Limits(sim).CanResupply);
        var replay = Replay(sim);
        Decide(replay, Disband);
        Assert.Equal(LevyRelease.Ordered, Last(replay).Release);
        Assert.Equal(10, Last(replay).Returned);
        Assert.Equal(250, Last(replay).RationsLostTenths);
        Assert.Equal(0, Seat(replay).RationTenths);
        Assert.Equal(0, Seat(replay).Active);
        Assert.Equal(100, Pop.At(Replay(replay), Pop.L1).People);
    }

    [Fact]
    public void APartialIssueConsumesTheRemainderAndCountsOnlyUncoveredDays()
    {
        var sim = Create();
        Decide(sim, Raise, 3);
        Assert.Equal(18, Seat(sim).RationTenths);
        Econ.Close(sim);
        Assert.Equal(9, Seat(sim).RationTenths);
        Econ.Close(sim);
        Assert.Equal(9, Last(sim).RationsConsumedTenths);
        Assert.Equal(0, Seat(sim).RationTenths);
        Assert.Equal(0, Seat(sim).Ready);
        Assert.Equal(1, Seat(sim).UnfedDays);
        Decide(sim, Resupply, 1);
        Assert.Equal(3, Seat(sim).Ready);
        Assert.Equal(0, Seat(sim).UnfedDays);
        Assert.Equal(1, Seat(Replay(sim)).RationTenths);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWeekOfMissedRationsDisplacesSurvivorsUnlessARealDeliveryArrives(bool deliver)
    {
        var sim = Create();
        Decide(sim, Raise, 10);
        Econ.Close(sim);
        Assert.Equal(0, Seat(sim).RationTenths);
        Assert.Equal(10, Seat(sim).Ready);
        Econ.Close(sim);
        Assert.Equal(0, Seat(sim).Ready);
        Assert.Equal(4, Seat(sim).UnfedDays);
        Assert.Equal(10, Seat(sim).Active);
        sim = Replay(sim);
        if (deliver)
        {
            Decide(sim, Resupply, 3);
            Assert.Equal(10, Seat(sim).Ready);
            Assert.Equal(0, Seat(sim).UnfedDays);
            Assert.Equal(90, Pop.At(sim, Pop.L1).People);
            Assert.Equal(0, Pop.At(sim, Pop.L1).Refugees);
        }
        else
        {
            Econ.Close(sim);
            Assert.Equal(0, Seat(sim).Active);
            Assert.Equal(0, Seat(sim).Ready);
            Assert.Equal(10, Last(sim).Returned);
            Assert.Equal(LevyRelease.Starvation, Last(sim).Release);
            Assert.Equal(100, Pop.At(sim, Pop.L1).People);
            Assert.True(Pop.At(sim, Pop.L1).Refugees >= 10);
        }
        Replay(sim);
    }

    [Fact]
    public void CompetingAllocationsUseTheSameGarrisonOnceInEitherSubmissionOrder()
    {
        static SimulationChecksum Run(bool reversed)
        {
            var sim = Create();
            Decide(sim, Raise, 10);
            var first = Order(sim, Resupply, 5, "first") with { Priority = -1 };
            var second = Order(sim, Resupply, 8, "second");
            var pending = reversed ? new[] { second, first } : [first, second];
            long original = sim.World.Population.GetSeat(Pop.L1)!.Stores;
            foreach (var order in pending) War.Submit(sim, order);
            var replay = Replay(sim);
            foreach (var run in new[] { sim, replay })
            {
                var events = run.ResolveTurn();
                Assert.IsType<LevyDecidedEventPayload>(Assert.Single(events, e => e.CausalId == first.CommandId).Payload);
                Assert.IsType<CommandCancelledEventPayload>(Assert.Single(events, e => e.CausalId == second.CommandId).Payload);
                Assert.Equal(original - 5, Econ.Last(run, Pop.L1).OpeningStores);
                Assert.Equal(50, Seat(run).RationTenths);
            }
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            return SimulationChecksum.Compute(Replay(replay).World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void ForgedOutcomesAndBackgroundEventsCannotIssueProvisionsOrRecruits()
    {
        var sim = Create();
        var before = sim.World.CaptureSnapshot();
        var decision = Decide(sim, Raise, 8);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == decision.CommandId);
        var replay = WorldState.Restore(before);
        foreach (var altered in new[]
        {
            item with { Priority = -1 }, item with { CausalId = null }, item with { AffectedIds = [] },
            item with { Payload = decision with { StoresSpent = 0 } },
            item with { Payload = decision with { ActorId = War.RulerB } },
            item with { Payload = decision with { Request = decision.Request with { Amount = 7 } } },
            item with { Payload = decision with { Revision = 5 } },
            item with { Payload = decision with { GroupId = Pop.GroupB } },
            item with { Payload = decision with { ArmyId = War.ArmyB } },
            item with { Payload = decision with { SubfactionId = AdministrationDecisionTests.Bloc } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(altered));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        var target = new CampaignSimulation(replay);
        Assert.Throws<SimulationValidationException>(() => target.ResolveTurn([item with { Phase = ResolutionPhase.BackgroundCommit }]));
        Assert.Empty(target.RecentEvents);
        replay.Apply(item);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
        Assert.Equal(92, Pop.At(target, Pop.L1).People);
        Assert.Equal(9_994, replay.Geography.StoresAt(Map.A));
    }
}
