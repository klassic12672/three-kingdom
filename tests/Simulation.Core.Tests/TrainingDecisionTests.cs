using static Simulation.Core.TrainingAction;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Levy = Simulation.Core.Tests.LevyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Rules = Simulation.Core.Tests.RecruitmentDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class TrainingDecisionTests
{
    internal static readonly TrainingStock Spears = new(Rules.Spears.TypeId, new("equipment:test/spear"),
        new("equipment:test/armor"), null, 0, 40);
    internal static readonly TrainingStock Bows = new(Rules.Bows.TypeId, new("equipment:test/bow"),
        new("equipment:test/armor"), null, 2, 40);
    internal static readonly TrainingSite Valley = new(Pop.L1, Pop.Group, 20, [Spears]);

    // Take one period of actual sales tax, then turn taxation off to isolate
    // subsequent recruitment debits from new income.
    internal static CampaignSimulation Fund(CampaignSimulation sim)
    {
        Econ.Close(sim, Econ.Policy(sim, Pop.L1));
        Econ.Close(sim, Econ.Policy(sim, Pop.L1, 0));
        return sim;
    }

    internal static CampaignSimulation Base(int strength = 1800, bool funded = true,
        long stores = 10_000, bool levy = false)
    {
        var initial = War.Initial(strength).World.CaptureSnapshot();
        var snapshot = initial with
        {
            Geography = initial.Geography with
            {
                Locations = initial.Geography.Locations.Select(s => s.StopId == Map.B ? s with { ControllerId = War.A }
                    : s.StopId == Map.A ? s with { Stores = stores } : s).ToArray(),
            },
        };
        var sim = Econ.Enable(Pop.Open(snapshot), Econ.Valley, Econ.Port);
        if (levy) sim = Levy.Enable(sim, Levy.Valley);
        return funded ? Fund(sim) : sim;
    }

    internal static ArmyState HomeRoster(int strength = 1800, bool full = false)
    {
        var roster = Army.Build(War.A, strength, full ? [6, 6, 6] : [3, 2, 1]);
        return roster with
        {
            Contingents = roster.Contingents.Select(c => c with
            {
                Units = c.Units.Select(u => u with
                {
                    CultureId = Rules.Han, RecruitmentLocalityId = Pop.L1,
                    AuthorizedStrength = u.Manpower + 10,
                }).ToArray(),
            }).ToArray(),
        };
    }

    internal static RecruitmentCatalog Catalog(int days = 7, int men = 6) =>
        Rules.Catalog() with { Types = [Rules.Spears with { Manpower = men, TrainingDays = days }] };

    internal static CampaignSimulation Enable(CampaignSimulation sim, params TrainingSite[] sites)
    {
        var snapshot = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(snapshot with { Training = TrainingWorldSnapshot.Open(sim.World, sites) }));
    }

    internal static CampaignSimulation Open(CampaignSimulation economy, ArmyState roster, RecruitmentCatalog catalog,
        TrainingSite? site = null) =>
        Enable(Rules.Enable(Army.Enable(economy, roster), catalog), site ?? Valley);

    internal static CampaignSimulation Create(int days = 7, int men = 6, int capacity = 20, long kits = 40) =>
        Open(Base(), HomeRoster(), Catalog(days, men), Valley with { Capacity = capacity, Stock = [Spears with { Kits = kits }] });

    internal static LocalTraining Seat(CampaignSimulation sim) =>
        Assert.IsType<LocalTraining>(sim.World.Training.GetLocality(Pop.L1));

    internal static TrainingStatement Last(CampaignSimulation sim) =>
        Assert.IsType<TrainingStatement>(Seat(sim).LastStatement);

    internal static long Kits(CampaignSimulation sim) => Assert.Single(Seat(sim).Site.Stock).Kits;
    internal static long Coins(CampaignSimulation sim) => sim.World.Economy.GetTreasury(War.A);
    internal static long Stores(CampaignSimulation sim) => sim.World.Population.GetSeat(Pop.L1)!.Stores;
    internal static int Strength(CampaignSimulation sim) => Army.Status(sim).StandingStrength;
    internal static UnitState Unit(CampaignSimulation sim, EntityId id) =>
        Assert.Single(Army.Roster(sim).Contingents.SelectMany(c => c.Units), u => u.UnitId == id);
    internal static UnitState Veteran(CampaignSimulation sim) =>
        Army.Roster(sim).Contingents[0].Units.First(u => u.TypeId == Spears.TypeId);

    internal static TrainingCommandPayload Request(CampaignSimulation sim, TrainingAction action = Recruit,
        EntityId? target = null, int amount = 0) =>
        new(action, War.A, Pop.L1, War.ArmyA, War.CommanderA, Spears.TypeId, Seat(sim).Revision,
            Army.Roster(sim).Revision, Pop.At(sim, Pop.L1).Revision, target, amount);

    internal static CampaignCommand Order(CampaignSimulation sim, TrainingAction action = Recruit, EntityId? target = null,
        int amount = 0, string tag = "order") =>
        CampaignCommand.Create(new($"command:training/{tag}/t{sim.World.Calendar.TurnIndex}"), War.RulerA,
            sim.World.Calendar.Date, Request(sim, action, target, amount));

    internal static TrainingDecidedEventPayload Decide(CampaignSimulation sim, TrainingAction action = Recruit,
        EntityId? target = null, int amount = 0, string tag = "order") =>
        Execute(sim, Order(sim, action, target, amount, tag));

    internal static TrainingDecidedEventPayload Execute(CampaignSimulation sim, CampaignCommand order)
    {
        var request = Assert.IsType<TrainingCommandPayload>(order.Payload);
        var quote = sim.World.Training.Preview(order.IssuingActor, request);
        Assert.True(quote.Allowed, quote.Issue.ToString());
        Econ.Close(sim, order);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == order.CommandId);
        var decision = Assert.IsType<TrainingDecidedEventPayload>(item.Payload);
        Assert.Equal(TrainingSystem.CommandType, order.CommandType);
        Assert.Equal(TrainingSystem.EventType, item.EventType);
        Assert.Equal(TrainingSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        Assert.Equal(TrainingSystem.Version, decision.ContractVersion);
        Assert.Equal(order.IssuingActor, decision.ActorId);
        Assert.Equal(order.IssuedDate, decision.Date);
        Assert.Equal(order.CommandId, decision.CommandId);
        Assert.Equal(order.Priority, decision.Priority);
        Assert.Equal(request, decision.Request);
        Assert.Equal(request.SiteRevision + 1, decision.Revision);
        Assert.Equal(quote.People, decision.People);
        Assert.Equal(quote.Kits, decision.Kits);
        Assert.Equal(quote.Days, decision.Days);
        Assert.Equal(quote.Coins, decision.Coins);
        Assert.Equal(quote.Provisions, decision.Provisions);
        if (request.Action is Recruit or Replace)
            Assert.Equal(TrainingSystem.OrderId(order.CommandId), decision.OrderId);
        if (request.Action == Recruit)
            Assert.Equal(TrainingSystem.UnitId(decision.OrderId), decision.UnitId);
        return decision;
    }

    internal static CampaignSimulation Replay(CampaignSimulation sim)
    {
        var input = sim.World.CaptureSnapshot();
        var restored = new CampaignSimulation(WorldState.Restore(input));
        Assert.Equal(SimulationChecksum.Compute(input), SimulationChecksum.Compute(restored.World.CaptureSnapshot()));
        Assert.Equal(Army.Json(Seat(sim)), Army.Json(Seat(restored)));
        Assert.Equal(Army.Json(sim.World.Armies.CaptureSnapshot()), Army.Json(restored.World.Armies.CaptureSnapshot()));
        Assert.Equal(Army.Json(Pop.At(sim, Pop.L1)), Army.Json(Pop.At(restored, Pop.L1)));
        Assert.Equal(Stores(sim), Stores(restored));
        Assert.Equal(Coins(sim), Coins(restored));
        return restored;
    }

    internal static TrainingQuote Denied(CampaignSimulation sim, CampaignCommand command, TrainingIssue? reason = null)
    {
        var request = Assert.IsType<TrainingCommandPayload>(command.Payload);
        var original = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var quote = sim.World.Training.Preview(command.IssuingActor, request);
        Assert.False(quote.Allowed);
        if (reason.HasValue) Assert.Equal(reason, quote.Issue);
        Assert.NotEqual(TrainingIssue.None, quote.Issue);
        Assert.Equal(TrainingSystem.IssueKey(quote.Issue), quote.ReasonKey);
        Assert.False(sim.Submit(command).IsValid);
        Assert.Equal(original, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        return quote;
    }

    [Fact]
    public void ATrainingSiteRequiresAnExplicitValidEconomicSourceAndArmory()
    {
        var army = Rules.Enable(Army.Enable(Base(), HomeRoster()), Catalog());
        Assert.Empty(army.World.CaptureSnapshot().Training.Sites);
        Assert.Null(army.World.Training.GetLocality(Pop.L1));
        Assert.False(army.Submit(Order(Create())).IsValid);
        Assert.Throws<SimulationValidationException>(() => Enable(Rules.Create(), Valley));
        Assert.Throws<SimulationValidationException>(() => Enable(Base(), Valley));
        TrainingSite[][] invalid =
        [
            [Valley, Valley], [Valley with { LocalityId = new("locality:test/unknown") }],
            [Valley with { GroupId = Pop.GroupB }], [Valley with { Capacity = 0 }],
            [Valley with { Capacity = TrainingSystem.MaximumCapacity + 1 }],
            [Valley with { Stock = null! }], [Valley with { Stock = [Spears, Spears] }],
            [Valley with { Stock = [Spears with { Kits = -1 }] }],
            [Valley with { Stock = [Spears with { TypeId = new("unit_type:test/not_defined") }] }],
            [Valley with { Stock = [Spears with { WeaponId = War.A }] }],
            [Valley with { Stock = [Spears with { ArmorId = War.A }] }],
            [Valley with { Stock = [Spears with { MountId = War.A }] }],
            [Valley with { Stock = [Spears with { RoundsPerKit = 1 }] }],
        ];
        foreach (var sites in invalid) Assert.Throws<SimulationValidationException>(() => Enable(army, sites));
    }

    [Fact]
    public void AUniqueKitOfEachTypeIsRequiredAndInputsAreFrozenAndCanonical()
    {
        var catalog = Catalog() with { Types = [Rules.Spears, Rules.Bows] };
        var sim = Rules.Enable(Army.Enable(Base(), HomeRoster()), catalog);
        var input = new[] { Spears, Bows };
        var first = Enable(sim, Valley with { Stock = input });
        var second = Enable(sim, Valley with { Stock = [Bows, Spears] });
        input[0] = Spears with { Kits = 1 };
        Assert.Equal(SimulationChecksum.Compute(second.World.CaptureSnapshot()), SimulationChecksum.Compute(first.World.CaptureSnapshot()));
        var site = Seat(first).Site;
        Assert.Equal(40, Assert.Single(site.Stock, k => k.TypeId == Spears.TypeId).Kits);
        foreach (int rounds in new[] { -1, 0, 1001 })
        {
            var malformed = Valley with { Stock = [Bows with { RoundsPerKit = rounds }] };
            Assert.Throws<SimulationValidationException>(() => Enable(sim, malformed));
        }
        var cavalry = Rules.Spears with { TypeId = new("unit_type:test/cavalry"), Category = UnitCategory.LightCavalry };
        var horse = Rules.Enable(Army.Enable(Base(), HomeRoster()), catalog with { Types = [Rules.Spears, cavalry] });
        Assert.Throws<SimulationValidationException>(() =>
            Enable(horse, Valley with { Stock = [Spears with { TypeId = cavalry.TypeId }] }));
    }

    [Fact]
    public void InvalidActorsDatesAndRequestFieldsCannotReserveResources()
    {
        var sim = Create();
        var command = Order(sim);
        var r = Request(sim);
        foreach (var actor in new[] { War.RulerB, Rules.Deputy, War.CommanderB })
            Denied(sim, command with { IssuingActor = actor });
        TrainingCommandPayload[] malformed =
        [
            r with { Action = (TrainingAction)99 }, r with { LocalityId = Pop.L2 }, r with { ArmyId = War.ArmyB },
            r with { GeneralId = War.CommanderB }, r with { FactionId = War.B }, r with { TypeId = Rules.Bows.TypeId },
            r with { ArmyRevision = 1 }, r with { SiteRevision = 1 }, r with { CensusRevision = 1 },
            r with { Amount = -1 }, r with { Amount = 1 }, r with { Amount = int.MaxValue },
            r with { TargetId = War.ArmyA }, r with { Action = Cancel }, r with { Action = Disband },
            r with { Action = Replace }, r with { Action = Replace, Amount = int.MaxValue, TargetId = Veteran(sim).UnitId },
            r with { Action = Replace, TargetId = Veteran(sim).UnitId },
        ];
        foreach (var invalid in malformed) Denied(sim, command with { Payload = invalid });
        Assert.False(sim.Submit(command with { IssuedDate = command.IssuedDate.AddDays(1) }).IsValid);
        Assert.False(sim.Submit(command with { Phase = ResolutionPhase.Systems }).IsValid);
        Assert.False(sim.Submit(command with { ContractVersion = 42 }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(0, Seat(sim).Revision);
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
    }

    [Theory]
    [InlineData(5, 40, 6, TrainingIssue.Capacity)]
    [InlineData(20, 5, 6, TrainingIssue.Equipment)]
    [InlineData(30, 40, 21, TrainingIssue.Population)]
    public void AForecastAloneCannotFundAnOversubscribedOrder(int capacity, int kits, int count, TrainingIssue reason)
    {
        var sim = Create(men: count, capacity: capacity, kits: kits);
        Assert.True(Rules.Evaluate(sim).Permitted);
        Denied(sim, Order(sim), reason);
        Assert.Equal(30, Coins(sim));
        Assert.Equal(kits, Kits(sim));
        Assert.Equal(20, Pop.At(sim, Pop.L1).RegisteredHouseholds);
        Assert.Empty(Seat(sim).Queue);
    }

    [Fact]
    public void TaxReceiptsBecomeSpendableOnlyAfterTheCloseAndCourtBalancesAreSeparate()
    {
        var sim = Open(Base(funded: false), HomeRoster(), Catalog());
        var personal = sim.World.SubfactionGovernance.GetReserve(War.A);
        var diplomatic = sim.World.Diplomacy.GetBalance(War.A);
        Denied(sim, Order(sim), TrainingIssue.Funds);
        Econ.Close(sim, Econ.Policy(sim, Pop.L1));
        Assert.Equal(30, Coins(sim));
        Econ.Close(sim, Econ.Policy(sim, Pop.L1, 0));
        Assert.Equal(6, Decide(sim).Coins);
        Assert.Equal(24, Coins(sim));
        Assert.Equal(personal, sim.World.SubfactionGovernance.GetReserve(War.A));
        Assert.Equal(diplomatic, sim.World.Diplomacy.GetBalance(War.A));
    }

    [Theory]
    [InlineData(38, false)]
    [InlineData(39, true)]
    public void AdmissionPreservesPreDraftCivilianCoverToTheLastWholeProvision(int opening, bool accepted)
    {
        var sim = Open(Base(stores: opening), HomeRoster(), Catalog());
        Assert.Equal(opening - 4, Stores(sim));
        if (!accepted)
        {
            Denied(sim, Order(sim), TrainingIssue.Provisions);
            Assert.Equal(34, Stores(sim));
            return;
        }
        var order = Decide(sim);
        Assert.Equal(5, order.Provisions);
        Assert.Equal(30, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(0, Econ.Last(sim, Pop.L1).Shortfall);
    }

    [Fact]
    public void TrainingChargesOnceAndOnlyAddsTheNewUnitAfterAllSevenDays()
    {
        var sim = Create();
        var before = Army.Roster(sim);
        var people = Pop.At(sim, Pop.L1);
        var offer = Request(sim);
        var hash = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var estimate = sim.World.Training.Preview(War.RulerA, offer);
        Assert.True(estimate.Allowed);
        Assert.Equal(TrainingIssue.None, estimate.Issue);
        Assert.Equal(6, estimate.People);
        Assert.Equal(6, estimate.Coins);
        Assert.Equal(6, estimate.Kits);
        Assert.Equal(5, estimate.Provisions);
        Assert.Equal(7, estimate.Days);
        Assert.Equal(hash, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Equal(3, sim.World.Calendar.DaysInCurrentTurn);
        Assert.Equal(9_996, Stores(sim));
        var admission = Decide(sim);
        Assert.Equal(94, Pop.At(sim, Pop.L1).People);
        Assert.Equal(54, Pop.At(sim, Pop.L1).MilitaryAge);
        Assert.Equal(34, Pop.At(sim, Pop.L1).SkilledLabor);
        Assert.Equal(20, Pop.At(sim, Pop.L1).LocalElites);
        Assert.Equal(24, Coins(sim));
        Assert.Equal(34, Kits(sim));
        Assert.Equal(14, Seat(sim).FreeCapacity);
        Assert.Equal(9_991, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(21, Econ.Last(sim, Pop.L1).Harvest);
        Assert.Equal(28, Econ.Last(sim, Pop.L1).Consumed);
        Assert.Equal(9_984, Stores(sim));
        var queued = Seat(sim);
        var job = Assert.Single(queued.Queue);
        Assert.Equal(admission.OrderId, job.OrderId);
        Assert.Equal(admission.UnitId, job.UnitId);
        Assert.Equal(3, job.DaysDone);
        Assert.Equal(7, job.DaysRequired);
        Assert.Equal(3, Last(sim).TrainedDays);
        Assert.Equal(0, Last(sim).EnteredService);
        Assert.Equal(1800, Strength(sim));
        Assert.Equal(Army.Json(before), Army.Json(Army.Roster(sim)));
        Assert.DoesNotContain(before.Contingents.SelectMany(c => c.Units), u => u.UnitId == admission.UnitId);

        sim = Replay(sim);
        Econ.Close(sim);
        Assert.Equal(24, Coins(sim));
        Assert.Equal(34, Kits(sim));
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(20, Seat(sim).FreeCapacity);
        Assert.Equal(4, Last(sim).TrainedDays);
        Assert.Equal(6, Last(sim).EnteredService);
        Assert.Equal(admission.OrderId, Last(sim).CompletedOrderId);
        Assert.Equal(admission.UnitId, Last(sim).UnitId);
        Assert.Equal(1806, Strength(sim));
        Assert.Equal(1806, Army.Roster(sim).Contingents.SelectMany(c => c.Units).Sum(u => u.Manpower));
        var unit = Unit(sim, admission.UnitId);
        Assert.Equal(6, unit.Manpower);
        Assert.Equal(6, unit.AuthorizedStrength);
        Assert.Equal(0, unit.Experience);
        Assert.Equal(6, unit.Equipment.Equipped);
        Assert.Equal(Spears.WeaponId, unit.Equipment.WeaponId);
        Assert.Equal(Spears.ArmorId, unit.Equipment.ArmorId);
        Assert.Equal(Rules.Han, unit.CultureId);
        Assert.Equal(Pop.L1, unit.HomeLocalityId);
        Assert.Equal(Pop.L1, unit.RecruitmentLocalityId);
        Assert.Equal(Spears.TypeId, unit.TypeId);
        Assert.Equal(UnitCategory.SpearInfantry, unit.Category);
        Assert.Equal(1, Army.Roster(sim).Revision);
        Assert.Equal(3, job.DaysDone);
        Assert.Equal(100, people.People);
        Assert.Equal(34, queued.Site.Stock.Single().Kits);
        Replay(sim);
    }

    [Fact]
    public void CommanderCanIssueTheOrderAndTheDeputysPenaltyExtendsActualTraining()
    {
        var sim = Create();
        var order = Order(sim) with
        {
            IssuingActor = War.CommanderA,
            Payload = Request(sim) with { GeneralId = Rules.Deputy },
        };
        var result = Execute(sim, order);
        Assert.Equal(14, result.Days);
        Assert.Equal(9, result.Provisions);
        Assert.Equal(6, result.Coins);
        Econ.Close(sim);
        Assert.Equal(7, Assert.Single(Seat(sim).Queue).DaysDone);
        Assert.Equal(1800, Strength(sim));
        sim = Replay(sim);
        Econ.Close(sim);
        Assert.Equal(10, Assert.Single(Seat(sim).Queue).DaysDone);
        Econ.Close(sim);
        Assert.Equal(1806, Strength(sim));
        Assert.Contains(Army.Roster(sim).Contingents.Single(c => c.GeneralId == Rules.Deputy).Units,
            u => u.UnitId == result.UnitId);
        Assert.Equal(24, Coins(sim));
        Replay(sim);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 3)]
    [InlineData(11, 4)]
    public void GraduationUsesElapsedDaysEvenWhenATurnHasUnusedTime(int days, int turns)
    {
        var sim = Create(days);
        var ticket = Decide(sim);
        int credited = Last(sim).TrainedDays;
        for (int i = 1; i < turns; i++)
        {
            Assert.Equal(1800, Strength(sim));
            Assert.Equal(credited, Assert.Single(Seat(sim).Queue).DaysDone);
            Econ.Close(sim);
            credited += Last(sim).TrainedDays;
        }
        Assert.Equal(days, credited);
        Assert.Equal(ticket.OrderId, Last(sim).CompletedOrderId);
        Assert.Equal(1806, Strength(Replay(sim)));
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal((6 * days + 9) / 10, ticket.Provisions);
    }

    [Fact]
    public void SiteCapacityIncludesWaitingRecruitsAndOnlyTheHeadReceivesTrainingTime()
    {
        var sim = Create(days: 8, capacity: 12);
        var first = Decide(sim);
        Denied(sim, Order(sim), TrainingIssue.Busy);
        var other = Order(sim) with { Payload = Request(sim) with { GeneralId = Rules.Deputy } };
        var second = Execute(sim, other);
        var prior = Seat(sim);
        Assert.Equal(0, prior.FreeCapacity);
        Assert.Equal(new[] { first.OrderId, second.OrderId }, prior.Queue.Select(q => q.OrderId));
        Assert.Equal(new[] { 7, 0 }, prior.Queue.Select(q => q.DaysDone));
        Assert.Equal(28, Kits(sim));
        Assert.Equal(88, Pop.At(sim, Pop.L1).People);
        Assert.Equal(18, Coins(sim));
        sim = Replay(sim);
        Econ.Close(sim);
        Assert.Equal(first.OrderId, Last(sim).CompletedOrderId);
        Assert.Equal(1, Last(sim).TrainedDays);
        var waiting = Assert.Single(Seat(sim).Queue);
        Assert.Equal(second.OrderId, waiting.OrderId);
        Assert.Equal(0, waiting.DaysDone);
        Assert.Equal(6, Seat(sim).FreeCapacity);
        Denied(sim, Order(sim, Cancel, first.OrderId));
        var cancel = Order(sim, Cancel, second.OrderId) with
        {
            Payload = Request(sim, Cancel, second.OrderId) with { GeneralId = Rules.Deputy },
        };
        Execute(sim, cancel);
        Assert.Equal(34, Kits(sim));
        Assert.Equal(94, Pop.At(sim, Pop.L1).People);
        Assert.Equal(18, Coins(sim));
        Assert.Equal(1806, Strength(Replay(sim)));
        Assert.Equal(0, prior.FreeCapacity);
        Assert.Equal(2, prior.Queue.Count);
    }

    [Fact]
    public void ASecondGeneralCannotOverbookAPartiallyTrainedGroup()
    {
        var sim = Create(capacity: 11);
        Decide(sim);
        Assert.Equal(5, Seat(sim).FreeCapacity);
        var other = Order(sim) with { Payload = Request(sim) with { GeneralId = Rules.Deputy } };
        Denied(sim, other, TrainingIssue.Capacity);
        Assert.Equal(3, Assert.Single(Seat(Replay(sim)).Queue).DaysDone);
    }

    [Fact]
    public void CancellationReturnsPeopleAndUnissuedKitsOnceWithoutReusingTheAbandonedIdentity()
    {
        var sim = Create();
        var opening = Pop.At(sim, Pop.L1);
        var order = Order(sim);
        var first = Execute(sim, order);
        var stock = Stores(sim);
        Denied(sim, Order(sim, Cancel, first.UnitId));
        Denied(sim, Order(sim, Cancel, first.OrderId) with
            { Payload = Request(sim, Cancel, first.OrderId) with { GeneralId = Rules.Deputy } });
        Decide(sim, Cancel, first.OrderId);
        Assert.Equal(stock, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(24, Coins(sim));
        Assert.Equal(40, Kits(sim));
        Assert.Equal(opening.Groups.ToArray(), Pop.At(sim, Pop.L1).Groups.ToArray());
        Assert.Empty(Seat(sim).Queue);
        Assert.Equal(1800, Strength(sim));
        Assert.False(sim.Submit(Order(sim, Cancel, first.OrderId)).IsValid);
        sim = Replay(sim);
        Assert.False(sim.Submit(Order(sim) with { CommandId = order.CommandId }).IsValid);
        var next = Decide(sim);
        Assert.NotEqual(first.UnitId, next.UnitId);
        Assert.NotEqual(first.OrderId, next.OrderId);
        Denied(sim, Order(sim, Cancel, first.OrderId));
        Assert.Equal(next.OrderId, Assert.Single(Seat(Replay(sim)).Queue).OrderId);
    }

    [Fact]
    public void RangedTrainingConsumesCompatibleKitsAndIssuesBoundedPrimaryAmmunition()
    {
        var rule = Rules.Standard with { Category = UnitCategory.Archers };
        var sim = Open(Base(), HomeRoster(),
            Rules.WithRule(rule, Rules.Bows with { Manpower = 5, TrainingDays = 3 }), Valley with { Stock = [Bows] });
        var first = Execute(sim, Order(sim) with { Payload = Request(sim) with { TypeId = Bows.TypeId } });
        var unit = Unit(sim, first.UnitId);
        Assert.Equal(5, unit.Manpower);
        Assert.Equal(35, Kits(sim));
        var arrows = Assert.Single(unit.Ammunition);
        Assert.Equal(AmmunitionKind.Arrows, arrows.Kind);
        Assert.Equal(10, arrows.Remaining);
        Assert.Equal(arrows.Capacity, arrows.Remaining);
        Assert.Equal(Bows.WeaponId, unit.Equipment.WeaponId);
        Assert.Equal(5, unit.Equipment.Equipped);
        Assert.Equal(1805, Strength(Replay(sim)));
        Execute(sim, Order(sim, Disband, unit.UnitId) with
            { Payload = Request(sim, Disband, unit.UnitId) with { TypeId = Bows.TypeId } });
        Assert.Equal(40, Kits(sim));
        Assert.Equal(1800, Strength(Replay(sim)));
    }

    [Fact]
    public void ReinforcedArchersKeepTheirExistingLoadAndOnlyReturnKitsWithEnoughArrows()
    {
        var rule = Rules.Standard with { Category = UnitCategory.Archers };
        var sim = Open(Base(), HomeRoster(),
            Rules.WithRule(rule, Rules.Bows with { TrainingDays = 3 }), Valley with { Stock = [Bows] });
        var archers = Army.Roster(sim).Contingents[0].Units[0];
        var request = Request(sim, Replace, archers.UnitId, 5) with { TypeId = Bows.TypeId };
        Execute(sim, Order(sim) with { Payload = request });
        var mixed = Unit(sim, archers.UnitId);
        Assert.Equal(305, mixed.Manpower);
        Assert.Equal(35, Kits(sim));
        var arrows = Assert.Single(mixed.Ammunition, a => a.Kind == AmmunitionKind.Arrows);
        Assert.Equal(archers.Ammunition[0] with { Capacity = 610, Remaining = 510 }, arrows);
        Assert.Contains(archers.Ammunition[1], mixed.Ammunition);
        sim = Replay(sim);
        var disband = Request(sim, Disband, archers.UnitId) with { TypeId = Bows.TypeId };
        var result = Execute(sim, Order(sim) with { Payload = disband });
        Assert.Equal(255, result.Kits);
        Assert.Equal(290, Kits(sim));
        Assert.Equal(300, Pop.At(sim, Pop.L1).Refugees);
        Assert.Equal(0, sim.World.Training.IntegrationRemaining(archers.UnitId));
        Assert.Equal(1500, Strength(Replay(sim)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1000, 101)]
    public void DisbandCannotTurnBrokenOrMissingEquipmentIntoUsableStock(int condition, int recovered)
    {
        var army = HomeRoster();
        var wings = army.Contingents.ToArray();
        var units = wings[0].Units.ToArray();
        units[1] = units[1] with { Equipment = units[1].Equipment with { Equipped = 101, Condition = condition } };
        wings[0] = wings[0] with { Units = units };
        var sim = Open(Base(), army with { Contingents = wings }, Catalog());
        var result = Decide(sim, Disband, units[1].UnitId);
        Assert.Equal(300, result.People);
        Assert.Equal(recovered, result.Kits);
        Assert.Equal(40 + recovered, Kits(Replay(sim)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneReplacementCannotRestoreThreeHundredBrokenKits(bool ranged)
    {
        var army = HomeRoster();
        var wings = army.Contingents.ToArray();
        var units = wings[0].Units.ToArray();
        int index = ranged ? 0 : 1;
        var veteran = units[index];
        units[index] = veteran with { Equipment = veteran.Equipment with { Condition = 0 } };
        wings[0] = wings[0] with { Units = units };
        var type = ranged ? Rules.Bows : Rules.Spears;
        var stock = ranged ? Bows : Spears;
        var rule = Rules.Standard with { Category = type.Category };
        var sim = Open(Base(), army with { Contingents = wings },
            Rules.WithRule(rule, type with { TrainingDays = 3 }), Valley with { Stock = [stock] });
        var replacement = Request(sim, Replace, veteran.UnitId, 1) with { TypeId = stock.TypeId };
        Execute(sim, Order(sim) with { Payload = replacement });
        var mixed = Unit(sim, veteran.UnitId);
        Assert.Equal(301, mixed.Manpower);
        Assert.Equal(1, mixed.Equipment.Equipped);
        Assert.Equal(1000, mixed.Equipment.Condition);
        if (ranged)
        {
            var arrows = Assert.Single(mixed.Ammunition, a => a.Kind == AmmunitionKind.Arrows);
            Assert.Equal(veteran.Ammunition[0] with { Capacity = 602, Remaining = 502 }, arrows);
            Assert.Contains(veteran.Ammunition[1], mixed.Ammunition);
        }
        Assert.Equal(39, Kits(sim));
        sim = Replay(sim);
        var disband = Request(sim, Disband, veteran.UnitId) with { TypeId = stock.TypeId };
        var result = Execute(sim, Order(sim) with { Payload = disband });
        Assert.Equal(301, result.People);
        Assert.Equal(1, result.Kits);
        Assert.Equal(300, Pop.At(sim, Pop.L1).Refugees);
        Assert.Equal(40, Kits(Replay(sim)));
    }

    [Fact]
    public void AFullCommandCanReplaceItsOwnPeopleButCannotCreateAnotherUnit()
    {
        var sim = Open(Base(), HomeRoster(full: true), Catalog(3));
        var unit = Veteran(sim);
        Assert.False(Rules.Evaluate(sim).Permitted);
        Assert.Contains(Rules.Evaluate(sim).Blocks, b => b.Issue == RecruitmentIssue.UnitLimit);
        Denied(sim, Order(sim));
        Denied(sim, Order(sim, Replace, unit.UnitId, 11));
        var result = Decide(sim, Replace, unit.UnitId, 10);
        Assert.Equal(10, result.People);
        Assert.Equal(10, result.Coins);
        Assert.Equal(3, result.Provisions);
        Assert.Equal(1810, Strength(sim));
        Assert.Equal(110, Unit(sim, unit.UnitId).Manpower);
        Assert.Equal(18, Army.Roster(sim).Contingents.Sum(g => g.Units.Count));
        Assert.Equal(0, Rules.Options(sim).Capacity.FreeSlots);
        Assert.Equal(90, Pop.At(Replay(sim), Pop.L1).People);
        Denied(sim, Order(sim, Replace, unit.UnitId, 1));
    }

    [Fact]
    public void ReplacementNeedsOnlyTheActualIncrementWithinTheCommandCeiling()
    {
        var initial = Catalog(3, 10);
        var profile = initial.Generals[0] with { ManpowerLimit = 904 };
        var sim = Open(Base(), HomeRoster(), initial with { Generals = [profile] });
        Assert.False(Rules.Evaluate(sim).Permitted);
        Assert.Equal(4, Rules.Options(sim).Capacity.FreeManpower);
        Denied(sim, Order(sim, Replace, Veteran(sim).UnitId, 5));
        Decide(sim, Replace, Veteran(sim).UnitId, 4);
        Assert.Equal(1804, Strength(Replay(sim)));
        Assert.Equal(0, Rules.Options(sim).Capacity.FreeManpower);
    }

    [Fact]
    public void IncompatiblePeopleEquipmentAndRecruitmentOriginCannotReinforceTheUnit()
    {
        var roster = HomeRoster();
        var target = roster.Contingents[0].Units[1];
        foreach (var unit in new[]
        {
            target with { CultureId = Rules.River },
            target with { RecruitmentLocalityId = Pop.L2 },
            target with { Equipment = target.Equipment with { WeaponId = new("equipment:test/other") } },
            target with { Equipment = target.Equipment with { ArmorId = null } },
            target with { Equipment = target.Equipment with { MountId = new("equipment:test/horse") } },
        })
        {
            var wings = roster.Contingents.ToArray();
            var units = wings[0].Units.ToArray();
            units[1] = unit;
            wings[0] = wings[0] with { Units = units };
            var sim = Open(Base(), roster with { Contingents = wings }, Catalog());
            Denied(sim, Order(sim, Replace, target.UnitId, 2), TrainingIssue.Incompatible);
            Assert.Equal(1800, Strength(sim));
            Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        }
        var valid = Create();
        Denied(valid, Order(valid, Replace, roster.Contingents[1].Units[1].UnitId, 1));
        Denied(valid, Order(valid, Replace, roster.Contingents[0].Units[0].UnitId, 1));
    }

    [Fact]
    public void CompetingEnrollmentsUseTheSameRevisionOnceInBothSubmissionOrders()
    {
        static SimulationChecksum Stage(bool reversed)
        {
            var sim = Create();
            var winner = Order(sim, tag: "primary") with { Priority = -1 };
            var later = Order(sim, tag: "rival") with { Payload = Request(sim) with { GeneralId = Rules.Deputy } };
            foreach (var command in reversed ? new[] { later, winner } : [winner, later])
                War.Submit(sim, command);
            sim = Replay(sim);
            var items = sim.ResolveTurn();
            Assert.IsType<TrainingDecidedEventPayload>(Assert.Single(items, e => e.CausalId == winner.CommandId).Payload);
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(items, e => e.CausalId == later.CommandId).Payload);
            Assert.Equal(24, Coins(sim));
            Assert.Equal(34, Kits(sim));
            Assert.Equal(94, Pop.At(sim, Pop.L1).People);
            Assert.Equal(War.CommanderA, Assert.Single(Seat(sim).Queue).GeneralId);
            return SimulationChecksum.Compute(Replay(sim).World.CaptureSnapshot());
        }
        Assert.Equal(Stage(false), Stage(true));
    }

    [Fact]
    public void ReplannedEventRejectsAlteredCostsAndUnregisteredBackgroundProposalsAtomically()
    {
        var sim = Create();
        var snapshot = sim.World.CaptureSnapshot();
        var decision = Decide(sim);
        var actual = Assert.Single(sim.RecentEvents, e => e.CausalId == decision.CommandId);
        var replay = WorldState.Restore(snapshot);
        foreach (var invalid in new[]
        {
            actual with { CausalId = War.ArmyA }, actual with { AffectedIds = [] },
            actual with { Payload = decision with { Request = decision.Request with { Amount = 1 } } },
            actual with { Payload = decision with { UnitId = War.ArmyA } },
            actual with { Payload = decision with { OrderId = War.ArmyA } },
            actual with { Payload = decision with { Priority = -5 } },
            actual with { Payload = decision with { People = 4 } },
            actual with { Payload = decision with { Days = 1 } },
            actual with { Payload = decision with { Coins = 0 } },
            actual with { Payload = decision with { Provisions = 0 } },
            actual with { Payload = decision with { Kits = 0 } },
            actual with { Payload = decision with { Revision = 0 } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(invalid));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        Assert.Throws<SimulationValidationException>(() =>
            new CampaignSimulation(replay).ResolveTurn([actual with { Phase = ResolutionPhase.BackgroundCommit }]));
        replay.Apply(actual);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(actual));
        Assert.Equal(9_991, replay.Geography.StoresAt(Map.A));
        Assert.Equal(24, replay.Economy.GetTreasury(War.A));
        Assert.Equal(94, replay.Population.GetLocality(Pop.L1)!.People);
        Assert.Equal(34, Assert.Single(replay.Training.GetLocality(Pop.L1)!.Site.Stock).Kits);
    }
}
