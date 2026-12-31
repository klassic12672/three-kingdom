using System.Text.Json;
using static Simulation.Core.ArmyOrganizationAction;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ArmyOrganizationDecisionTests
{
    internal static ArmyState Build(EntityId faction, int strength, params int[] counts)
    {
        var tag = faction.Value.Split(':')[1];
        EntityId[] generals = [War.Commander(faction), War.Witness(faction), War.Gatekeeper(faction), War.Ruler(faction)];
        int total = counts.Sum();
        int serial = 0;
        UnitState Unit(int wing, int index)
        {
            string id = $"{tag}/c{wing}/u{index}";
            int men = strength / total + (serial++ < strength % total ? 1 : 0);
            bool ranged = index == 0;
            var gear = new EquipmentSetState(new($"equipment_set:{id}"),
                ranged ? new("equipment:test/bow") : new("equipment:test/spear"),
                new("equipment:test/armor"), null, men, 1000);
            return new(1, new($"unit:{id}"), ranged ? new("unit_type:test/bows") : new("unit_type:test/spears"),
                new($"loc:{id}"), ranged ? UnitCategory.Archers : UnitCategory.SpearInfantry,
                new("culture:test/local"), Pop.L1, Pop.L2, ServiceObligation.Standing,
                men, men, 200 + wing * 10 + index, 1000, 1000, 1000, 0, gear,
                ranged ? [new(new($"ammunition:{id}/a"), AmmunitionKind.Arrows, 600, 500),
                    new(new($"ammunition:{id}/b"), AmmunitionKind.Incendiaries, 60, 11)] : [],
                [new("formation:test/column"), new("formation:test/line")]);
        }

        var wings = counts.Select((size, wing) => new ContingentState(1, new($"contingent:{tag}/c{wing}"),
            faction, generals[wing], Enumerable.Range(0, size).Select(index => Unit(wing, index)).ToArray())).ToArray();
        return new(1, War.Army(faction), new($"loc:{tag}/army"), faction, generals[0], wings,
            [new(new($"transport:{tag}/a"), TransportKind.PackAnimals, 200, 100),
             new(new($"transport:{tag}/b"), TransportKind.Wagons, 900, 300)]);
    }

    internal static CampaignSimulation Enable(CampaignSimulation sim, params ArmyState[] rosters)
    {
        var snapshot = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(snapshot with
        {
            Armies = ArmyWorldSnapshot.Open(snapshot.Calendar, rosters),
        }));
    }

    internal static CampaignSimulation Create(bool full = false) =>
        Enable(War.Initial(attack: 1800), Build(War.A, 1800, full ? [6, 6, 6] : [3, 2, 1]));

    internal static ArmyState Roster(CampaignSimulation sim) =>
        Assert.IsType<ArmyState>(sim.World.Armies.GetArmy(War.ArmyA));

    internal static ArmyStatus Status(CampaignSimulation sim) =>
        Assert.IsType<ArmyStatus>(sim.World.Armies.GetStatus(War.ArmyA));

    internal static CampaignCommand Request(CampaignSimulation sim, ArmyState roster, EntityId actor,
        EntityId faction, ArmyOrganizationAction action, string tag = "order", int from = 0, int to = 1)
    {
        var source = roster.Contingents[from];
        var target = roster.Contingents[to];
        var request = new ArmyOrganizationCommandPayload(action, roster.ArmyId, faction, roster.Revision,
            source.ContingentId, target.ContingentId, source.Units[0].UnitId,
            action == Exchange ? target.Units[0].UnitId : null);
        return CampaignCommand.Create(new($"command:army/{tag}/{sim.World.Calendar.TurnIndex}/{(int)action}"),
            actor, sim.World.Calendar.Date, request);
    }

    internal static CampaignCommand Order(CampaignSimulation sim, ArmyOrganizationAction action = Transfer,
        string tag = "order") => Request(sim, Roster(sim), War.RulerA, War.A, action, tag);

    internal static ArmyReorganizedEventPayload Decide(CampaignSimulation sim,
        ArmyOrganizationAction action = Transfer, string tag = "order") => Execute(sim, Order(sim, action, tag));

    internal static ArmyReorganizedEventPayload Execute(CampaignSimulation sim, CampaignCommand order)
    {
        var request = Assert.IsType<ArmyOrganizationCommandPayload>(order.Payload);
        var roster = sim.World.Armies.GetArmy(request.ArmyId)!;
        War.Submit(sim, order);
        var outcome = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        var decision = Assert.IsType<ArmyReorganizedEventPayload>(outcome.Payload);
        Assert.Equal(ArmySystem.CommandType, order.CommandType);
        Assert.Equal(ArmySystem.EventType, outcome.EventType);
        Assert.Equal(ArmySystem.EventId(order.IssuedDate, order.CommandId), outcome.EventId);
        Assert.Equal(ArmySystem.Version, decision.ContractVersion);
        Assert.Equal(order.IssuingActor, decision.ActorId);
        Assert.Equal(order.CommandId, decision.CommandId);
        Assert.Equal(order.Priority, decision.Priority);
        Assert.Equal(order.IssuedDate, decision.Date);
        Assert.Equal(request, decision.Request);
        Assert.Equal(request.ExpectedRevision + 1, decision.Revision);
        Assert.Equal(decision.Revision, sim.World.Armies.GetArmy(request.ArmyId)!.Revision);
        Assert.Equal(roster.Contingents.Single(c => c.ContingentId == request.FromContingentId).GeneralId, decision.FromGeneralId);
        Assert.Equal(roster.Contingents.Single(c => c.ContingentId == request.ToContingentId).GeneralId, decision.ToGeneralId);
        Assert.Contains(request.UnitId, outcome.AffectedIds);
        if (request.ExchangeUnitId is { } other) Assert.Contains(other, outcome.AffectedIds);
        Assert.False(string.IsNullOrWhiteSpace(decision.RosterChecksum));
        return decision;
    }

    internal static string Json<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    internal static string Inventory(ArmyState army) =>
        Json(army.Contingents.SelectMany(c => c.Units).OrderBy(u => u.UnitId));

    internal static CampaignSimulation Replay(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var replay = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        foreach (var army in snapshot.Armies.Armies)
        {
            Assert.Equal(Json(sim.World.Armies.GetArmy(army.ArmyId)), Json(army));
            Assert.Equal(Json(sim.World.Armies.GetStatus(army.ArmyId)), Json(replay.World.Armies.GetStatus(army.ArmyId)));
        }
        return replay;
    }

    internal static ArmyState ChangeFirst(ArmyState army, Func<UnitState, UnitState> replace)
    {
        var groups = army.Contingents.ToArray();
        var units = groups[0].Units.ToArray();
        units[0] = replace(units[0]);
        groups[0] = groups[0] with { Units = units };
        return army with { Contingents = groups };
    }

    [Fact]
    public void GeographicArmiesDoNotAcquireInventedGeneralsOrUnits()
    {
        var sim = War.Initial();
        Assert.True(sim.World.Geography.TryGetArmy(War.ArmyA, out _));
        Assert.Empty(sim.World.CaptureSnapshot().Armies.Armies);
        Assert.Null(sim.World.Armies.GetArmy(War.ArmyA));
        Assert.Null(sim.World.Armies.GetStatus(War.ArmyA));
        Assert.False(sim.World.Armies.CanInspect(War.ArmyA, War.RulerA));
        Assert.False(sim.Submit(Order(Create())).IsValid);
    }

    [Fact]
    public void ArmyAndContingentLimitsApplyEvenWhenTheStandingTotalIsExact()
    {
        Assert.Equal(3, ArmySystem.MaximumGenerals);
        Assert.Equal(6, ArmySystem.UnitsPerGeneral);
        Assert.Equal(18, ArmySystem.MaximumUnits);
        var sim = War.Initial(1800);
        foreach (int[] counts in new int[][] { [1], [6], [6, 1], [1, 6, 1], [6, 6, 6] })
        {
            var opening = Build(War.A, 1800, counts);
            var army = Roster(Enable(sim, opening));
            Assert.Equal(counts, army.Contingents.Select(c => c.Units.Count));
            Assert.Equal(1800, army.Contingents.Sum(c => c.Units.Sum(u => u.Manpower)));
        }
        foreach (int[] counts in new int[][] { [], [0], [2, 0], [7], [1, 7], [7, 5, 6], [6, 6, 7], [1, 1, 1, 1] })
            Assert.Throws<SimulationValidationException>(() => Enable(sim, Build(War.A, 1800, counts)));
        foreach (int mismatched in new[] { 1799, 1801 })
            Assert.Throws<SimulationValidationException>(() => Enable(sim, Build(War.A, mismatched, 6, 6, 6)));
    }

    [Fact]
    public void OpeningRequiresTheRealGarrisonAndDistinctAdultGeneralsWithValidOwners()
    {
        var sim = War.Initial();
        var army = Build(War.A, 2000, 2, 2);
        var first = army.Contingents[0];
        var last = army.Contingents[1];
        foreach (var invalid in new[]
        {
            army with { ContractVersion = 2 }, army with { NameKey = War.A }, army with { Revision = 1 },
            army with { ArmyId = new("army:test/unknown") }, army with { OriginFactionId = War.B },
            army with { CommanderId = last.GeneralId }, army with { CommanderId = War.CommanderB },
            army with { Contingents = [first with { GeneralId = War.RulerA }, last] },
            army with { Contingents = [first, last with { GeneralId = War.RulerB }] },
            army with { Contingents = [first, last with { GeneralId = War.CommanderA }] },
            army with { Contingents = [first, last with { GeneralId = new("character:missing") }] },
            army with { Contingents = [first, last with { OwnerId = War.B }] },
            army with { Contingents = [first, last with { OwnerId = new("subfaction:missing") }] },
            army with { Contingents = [first, last with { ContingentId = first.ContingentId }] },
            army with { Contingents = [first, last with { ContingentId = War.A }] },
            army with { Contingents = [first, last with { ContractVersion = 2 }] },
            army with { Contingents = [first, last with { Units = null! }] },
            army with { Contingents = [first, null!] }, army with { Contingents = null! },
            army with { Transport = null! }, army with { Transport = [null!] },
        }) Assert.Throws<SimulationValidationException>(() => Enable(sim, invalid));

        Assert.Throws<SimulationValidationException>(() => Enable(sim, army, army));
        Assert.Throws<SimulationValidationException>(() => Enable(sim, [null!]));
        var initial = sim.World.CaptureSnapshot();
        var characters = initial.Characters with
        {
            CharacterDefinitions = initial.Characters.CharacterDefinitions.Select(c =>
                c.Id == last.GeneralId ? c with { BirthDate = new(173, 1, 2) } : c).ToArray(),
        };
        var young = new CampaignSimulation(WorldState.Restore(initial with { Characters = characters }));
        Assert.Throws<SimulationValidationException>(() => Enable(young, army));
        young.ResolveTurn();
        Assert.Equal(last.GeneralId, Roster(Enable(young, army)).Contingents[1].GeneralId);
    }

    [Fact]
    public void GlobalInstanceIdsCannotBeBorrowedFromAnotherArmyEvenWithDifferentOwners()
    {
        var sim = War.Initial();
        var left = Build(War.A, 2000, 2, 2);
        var right = Build(War.B, 1000, 1);
        var other = Assert.Single(right.Contingents);
        var first = left.Contingents[0];
        var source = first.Units[0];
        var own = Assert.Single(other.Units);
        var train = right.Transport[0];
        foreach (var invalid in new[]
        {
            right with { Contingents = [other with { ContingentId = first.ContingentId }] },
            ChangeFirst(right, u => u with { UnitId = source.UnitId }),
            ChangeFirst(right, u => u with { Equipment = u.Equipment with { SetId = source.Equipment.SetId } }),
            ChangeFirst(right, u => u with { Ammunition = [u.Ammunition[0] with { LoadId = source.Ammunition[0].LoadId }] }),
            ChangeFirst(right, u => u with { TypeId = first.Units[1].TypeId }),
            right with { Transport = [train with { TransportId = left.Transport[1].TransportId }] },
        }) Assert.Throws<SimulationValidationException>(() => Enable(sim, left, invalid));
        Assert.Equal(source.TypeId, own.TypeId);
        Assert.Equal(2, Replay(Enable(sim, right, left)).World.CaptureSnapshot().Armies.Armies.Count);
    }

    [Fact]
    public void ACommanderCannotAlsoLeadAContingentOfAnotherArmy()
    {
        var initial = War.Initial().World.CaptureSnapshot();
        var id = new EntityId("army:test/extra");
        var geo = initial.Geography;
        var additional = geo.Armies.Single(a => a.ArmyId == War.ArmyA) with { ArmyId = id, CurrentStopId = GeographyFixture.D };
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Geography = geo with { Armies = [.. geo.Armies, additional] },
            Crises = initial.Crises with
            {
                Garrisons = [.. initial.Crises.Garrisons, new(1, id, War.A, War.Gatekeeper(War.A), GeographyFixture.D)],
            },
        }));
        var army = Build(War.A, 2000, 2, 2, 2);
        Assert.Throws<SimulationValidationException>(() => Enable(sim, army));
    }

    [Fact]
    public void CorruptEquipmentReadinessAndUnitFieldsNeverReachTheRoster()
    {
        var sim = War.Initial();
        var army = Build(War.A, 2000, 1);
        var u = army.Contingents[0].Units[0];
        var kit = u.Equipment;
        var load = u.Ammunition[0];
        foreach (var invalid in new[]
        {
            u with { ContractVersion = 0 }, u with { Category = (UnitCategory)999 }, u with { Service = (ServiceObligation)999 },
            u with { UnitId = War.A }, u with { TypeId = War.A }, u with { NameKey = War.A }, u with { CultureId = War.A },
            u with { HomeLocalityId = new("locality:test/gone") }, u with { RecruitmentLocalityId = new("locality:test/gone") },
            u with { Manpower = 0 }, u with { AuthorizedStrength = 0 }, u with { AuthorizedStrength = 1999 },
            u with { Experience = -1 }, u with { MoraleBaseline = 1001 }, u with { Cohesion = -1 },
            u with { Training = 1001 }, u with { Fatigue = -1 }, u with { Equipment = null! },
            u with { Equipment = kit with { SetId = War.A } }, u with { Equipment = kit with { WeaponId = War.A } },
            u with { Equipment = kit with { ArmorId = War.A } }, u with { Equipment = kit with { MountId = War.A } },
            u with { Equipment = kit with { Equipped = -1 } }, u with { Equipment = kit with { Equipped = 2001 } },
            u with { Equipment = kit with { Condition = 1001 } },
            u with { Ammunition = null! }, u with { Ammunition = [] }, u with { Ammunition = [null!] },
            u with { Ammunition = [load with { LoadId = War.A }] },
            u with { Ammunition = [load with { Kind = (AmmunitionKind)999 }] },
            u with { Ammunition = [load with { Capacity = 0, Remaining = 0 }] },
            u with { Ammunition = [load with { Remaining = -1 }] },
            u with { Ammunition = [load with { Remaining = load.Capacity + 1 }] },
            u with { Ammunition = [load, load with { LoadId = new("ammunition:test/duplicate") }] },
            u with { Ammunition = [load, load with { Kind = AmmunitionKind.Bolts }] },
            u with { Category = UnitCategory.Crossbowmen }, u with { Category = UnitCategory.HorseArchers },
            u with { Category = UnitCategory.HeavyHybridCavalry, Ammunition = [] },
            u with { Formations = null! }, u with { Formations = [War.A] },
            u with { Formations = [u.Formations[0], u.Formations[0]] },
        }) Assert.Throws<SimulationValidationException>(() => Enable(sim, ChangeFirst(army, _ => invalid)));
        var transport = army.Transport[0];
        foreach (var invalid in new[]
        {
            transport with { TransportId = War.A }, transport with { Kind = (TransportKind)999 },
            transport with { Used = -1 }, transport with { Used = transport.Capacity + 1 },
            transport with { Capacity = 0, Used = 0 },
        }) Assert.Throws<SimulationValidationException>(() => Enable(sim, army with { Transport = [invalid] }));
    }

    [Fact]
    public void EveryUnitCategoryAndServiceTypeCanPersistWithItsOwnAppropriateEquipment()
    {
        var sim = War.Initial();
        var initial = Build(War.A, 2000, 1);
        var services = Enum.GetValues<ServiceObligation>();
        foreach (var category in Enum.GetValues<UnitCategory>())
        {
            var army = ChangeFirst(initial, unit => unit with
            {
                TypeId = new($"unit_type:test/type{(int)category}"),
                Category = category, Service = services[(int)category % services.Length],
                Ammunition = category switch
                {
                    UnitCategory.Archers or UnitCategory.HorseArchers => [unit.Ammunition[0]],
                    UnitCategory.Crossbowmen => [unit.Ammunition[0] with { Kind = AmmunitionKind.Bolts }],
                    _ => [],
                },
                Equipment = unit.Equipment with
                {
                    MountId = category is UnitCategory.LightCavalry or UnitCategory.ShockCavalry
                        or UnitCategory.HorseArchers or UnitCategory.HeavyHybridCavalry ? new("equipment:test/horse") : null,
                },
            });
            var result = Roster(Replay(Enable(sim, army)));
            Assert.Equal(Inventory(army), Inventory(result));
        }
    }

    [Fact]
    public void ShufflingAllListsDoesNotChangeChecksumsAndMutableInputsAreNeverRetained()
    {
        var sim = War.Initial();
        var a = Build(War.A, 2000, 6, 6, 6);
        var b = Build(War.B, 1000, 1);
        var forward = Enable(sim, a, b);
        var wings = a.Contingents.Reverse().Select(c => c with
        {
            Units = c.Units.Reverse().Select(u => u with
            {
                Ammunition = u.Ammunition.Reverse().ToArray(), Formations = u.Formations.Reverse().ToArray(),
            }).ToArray(),
        }).ToArray();
        var train = a.Transport.Reverse().ToArray();
        ArmyState[] source = [b, a with { Contingents = wings, Transport = train }];
        var reversed = Enable(sim, source);
        var expected = SimulationChecksum.Compute(forward.World.CaptureSnapshot());
        Assert.Equal(expected, SimulationChecksum.Compute(reversed.World.CaptureSnapshot()));
        var units = Assert.IsType<UnitState[]>(wings[0].Units);
        Assert.IsType<EntityId[]>(units[0].Formations)[0] = new("formation:test/other");
        var ammo = Assert.IsType<AmmunitionLoadState[]>(units[^1].Ammunition);
        ammo[0] = ammo[0] with { Remaining = 0 };
        units[0] = null!;
        wings[0] = null!;
        train[0] = null!;
        source[0] = null!;
        var result = Roster(reversed);
        Assert.Throws<NotSupportedException>(() => ((IList<ContingentState>)result.Contingents).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<UnitState>)result.Contingents[0].Units).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<EntityId>)result.Contingents[0].Units[0].Formations).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<AmmunitionLoadState>)result.Contingents[0].Units[0].Ammunition).Clear());
        Assert.Equal(expected, SimulationChecksum.Compute(reversed.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransferAndExchangeMoveTheOriginalPeopleAndKitTogether(bool exchange)
    {
        var sim = Create(full: exchange);
        var before = Roster(sim);
        var source = before.Contingents[0];
        var target = before.Contingents[1];
        var moved = source.Units[0];
        var other = target.Units[0];
        var order = Order(sim, exchange ? Exchange : Transfer) with
        {
            IssuingActor = exchange ? War.CommanderA : War.RulerA, IssuedDate = sim.World.Calendar.CurrentTurnDays().Last(),
        };
        var decision = Execute(sim, order);
        var after = Roster(sim);
        Assert.Equal(0, before.Revision);
        Assert.Equal(1, after.Revision);
        Assert.Equal(before.Contingents.Select(c => (c.ContingentId, c.GeneralId, c.OwnerId)),
            after.Contingents.Select(c => (c.ContingentId, c.GeneralId, c.OwnerId)));
        Assert.Equal(Inventory(before), Inventory(after));
        Assert.Equal(Json(before.Transport), Json(after.Transport));
        Assert.Equal(1800, Status(sim).StandingStrength);
        Assert.Equal(exchange ? new[] { 6, 6, 6 } : [2, 3, 1], after.Contingents.Select(c => c.Units.Count));
        Assert.Equal(Json(moved), Json(Assert.Single(after.Contingents[1].Units, u => u.UnitId == moved.UnitId)));
        Assert.DoesNotContain(after.Contingents[0].Units, u => u.UnitId == moved.UnitId);
        if (exchange) Assert.Contains(after.Contingents[0].Units, u => u.UnitId == other.UnitId);
        var restored = Replay(sim);
        Assert.Equal(after.Revision, Roster(restored).Revision);
        Assert.Equal(decision, Assert.Single(restored.World.CaptureSnapshot().Armies.Decisions));
    }

    [Fact]
    public void TransfersCannotEmptyAContingentOrCreateASeventhUnit()
    {
        var sim = Enable(War.Initial(), Build(War.A, 2000, 1, 6, 2));
        var state = Roster(sim);
        Assert.False(sim.Submit(Request(sim, state, War.RulerA, War.A, Transfer, from: 0, to: 2)).IsValid);
        Assert.False(sim.Submit(Request(sim, state, War.RulerA, War.A, Transfer, from: 2, to: 1)).IsValid);
        Assert.Equal(0, Roster(sim).Revision);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Decide(sim, Exchange);
        Assert.Equal(new[] { 1, 6, 2 }, Roster(Replay(sim)).Contingents.Select(c => c.Units.Count));
    }

    [Fact]
    public void InvalidRequestsCannotMoveOrDuplicateAnExistingUnit()
    {
        var sim = Create();
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var order = Order(sim);
        var r = Assert.IsType<ArmyOrganizationCommandPayload>(order.Payload);
        var target = Roster(sim).Contingents[1].Units[0].UnitId;
        foreach (var bad in new[]
        {
            order with { IssuingActor = War.RulerB }, order with { IssuingActor = War.Witness(War.A) },
            order with { Phase = ResolutionPhase.BackgroundCommit },
            order with { IssuedDate = sim.World.Calendar.NextTurn().Date },
            order with { CommandId = default }, order with { IssuingActor = default },
        }) Assert.False(sim.Submit(bad).IsValid);
        foreach (var request in new[]
        {
            r with { Action = (ArmyOrganizationAction)777 }, r with { FactionId = War.B }, r with { ArmyId = War.ArmyB },
            r with { UnitId = target }, r with { UnitId = default }, r with { ExpectedRevision = -1 },
            r with { ExpectedRevision = 1 }, r with { FromContingentId = r.ToContingentId },
            r with { ToContingentId = new("contingent:test/unknown") },
            r with { ExchangeUnitId = target }, r with { Action = Exchange },
            r with { Action = Exchange, ExchangeUnitId = r.UnitId },
            r with { Action = Exchange, ExchangeUnitId = Roster(sim).Contingents[2].Units[0].UnitId },
        }) Assert.False(sim.Submit(order with { Payload = request }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Decide(sim);
        Assert.False(sim.Submit(Order(sim) with { CommandId = order.CommandId }).IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompetingOrdersResolveInCampaignOrderRegardlessOfSubmissionOrder(bool sameDay)
    {
        SimulationChecksum Run(bool reverse)
        {
            var sim = Create();
            var first = Order(sim, Transfer) with { Priority = sameDay ? -1 : 0 };
            var other = Order(sim, Exchange) with { IssuedDate = sim.World.Calendar.Date.AddDays(sameDay ? 0 : 1), Priority = -1 };
            if (sameDay) other = other with { Priority = 0 };
            foreach (var command in reverse ? new[] { other, first } : [first, other]) War.Submit(sim, command);
            var events = sim.ResolveTurn();
            Assert.IsType<ArmyReorganizedEventPayload>(Assert.Single(events, e => e.CausalId == first.CommandId).Payload);
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(events, e => e.CausalId == other.CommandId).Payload);
            Assert.Equal(new[] { 2, 3, 1 }, Roster(sim).Contingents.Select(c => c.Units.Count));
            return SimulationChecksum.Compute(Replay(sim).World.CaptureSnapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void ForgedAndBackgroundOutcomesCannotBypassOrganizationChecks()
    {
        var sim = Create();
        var before = sim.World.CaptureSnapshot();
        var decision = Decide(sim, Exchange);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == decision.CommandId);
        var replay = WorldState.Restore(before);
        foreach (var altered in new[]
        {
            item with { Priority = -1 }, item with { CausalId = null }, item with { AffectedIds = [] },
            item with { Payload = decision with { Revision = 10 } },
            item with { Payload = decision with { ActorId = War.RulerB } },
            item with { Payload = decision with { FromGeneralId = War.CommanderB } },
            item with { Payload = decision with { ToGeneralId = War.CommanderB } },
            item with { Payload = decision with { RosterChecksum = new string('0', 64) } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(altered));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        var target = new CampaignSimulation(replay);
        Assert.Throws<SimulationValidationException>(() => target.ResolveTurn([item with { Phase = ResolutionPhase.BackgroundCommit }]));
        Assert.Empty(target.RecentEvents);
        replay.Apply(item);
        Assert.Equal(Inventory(Roster(sim)), Inventory(replay.Armies.GetArmy(War.ArmyA)!));
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
    }
}
