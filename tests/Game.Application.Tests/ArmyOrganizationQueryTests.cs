using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class ArmyOrganizationQueryTests
{
    [Fact]
    public void OnlyTheCommanderAndExecutiveCanReadTheCurrentRoster()
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        Assert.Null(new ArmyOrganizationQuery(WorldState.Restore(initial), Person(0)).Read(id));
        var sim = Open(initial, [0, 1]);
        var reader = new ArmyOrganizationQuery(sim.World, Person(0));
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(reader.Read(default));
        Assert.Null(reader.Read(new("army:unknown")));
        Assert.Null(reader.Read(PostArmy(initial, 1)));
        Assert.Null(new ArmyOrganizationQuery(sim.World).Read(id));
        foreach (var actor in new[] { Post.Witness(0), Post.Gatekeeper(0), Post.BlocLeader(0), Post.Commander(1), Person(1) })
            Assert.Null(new ArmyOrganizationQuery(sim.World, actor).Read(id));

        var report = Assert.IsType<ArmyOrganizationView>(reader.Read(id));
        var command = Assert.IsType<ArmyOrganizationView>(new ArmyOrganizationQuery(sim.World, Post.Commander(0)).Read(id));
        Assert.Equal(Person(0), report.ControlledCharacterId);
        Assert.Same(report.Status, command.Status);
        Assert.Equal(report.Contingents.ToArray(), command.Contingents.ToArray());
        Assert.Equal(Post.Commander(0), command.ControlledCharacterId);
        Assert.Same(report, reader.Read(id));
        Assert.Equal(ArmyOrganizationQuery.Version, report.ContractVersion);
        Assert.Equal(Faction(0), report.Status.FactionId);
        Assert.Equal(Post.Stop(0), report.Status.CurrentStopId);
        Assert.Equal(id, report.Status.Roster.ArmyId);
        Assert.Equal(new EntityId("loc:army/a0"), report.Status.Roster.NameKey);
        Assert.Equal(3_000, report.Equipped);
        Assert.Equal(3_000, report.AuthorizedStrength);
        Assert.Equal(1_000, report.ReadinessPermille);
        Assert.Equal(18, report.UnitCount);
        Assert.Equal(3, report.Contingents.Count);
        Assert.All(report.Contingents, c =>
        {
            Assert.True(c.GeneralAvailable);
            Assert.True(sim.World.Characters.TryGetCharacterProfile(c.GeneralId, out var person));
            Assert.Equal(person.NameKey, c.GeneralNameKey);
            Assert.Equal(6, c.UnitCount);
            Assert.Equal(1_000, c.ReadinessPermille);
            Assert.Equal(c.Manpower, c.Equipped);
            Assert.Equal(c.Manpower, c.AuthorizedStrength);
        });
        Assert.Equal(report.Status.StandingStrength, report.Contingents.Sum(c => c.Manpower));
        var json = JsonSerializer.Serialize(report, SimulationJson.CreateOptions());
        foreach (var hidden in new[] { "command:", "event:", "decisions", "availabilityChanges", "army:crisis/a1", "treasury" })
            Assert.DoesNotContain(hidden, json);
        Assert.Equal(checksum, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void TransferringAUnitUpdatesBothSummariesWhileEarlierViewsStayImmutable()
    {
        var initial = Start().World.CaptureSnapshot();
        var army = Roster(initial, 0, 17);
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, [army]),
        }));
        var reader = new ArmyOrganizationQuery(sim.World, Person(0));
        var before = reader.Read(army.ArmyId)!;
        var from = before.Status.Roster.Contingents[0];
        var to = before.Status.Roster.Contingents[2];
        var unit = from.Units[0];
        Assert.Throws<NotSupportedException>(() => ((IList<ContingentSummary>)before.Contingents).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<UnitState>)from.Units).RemoveAt(0));
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:army/transfer"), army.CommanderId,
            sim.World.Calendar.Date, new ArmyOrganizationCommandPayload(ArmyOrganizationAction.Transfer,
                army.ArmyId, army.OriginFactionId, 0, from.ContingentId, to.ContingentId, unit.UnitId))]);

        var after = reader.Read(army.ArmyId)!;
        Assert.NotSame(before, after);
        Assert.Same(after, reader.Read(army.ArmyId));
        Assert.Equal(17, after.UnitCount);
        Assert.Equal(1, after.Status.Roster.Revision);
        Assert.Equal(0, before.Status.Roster.Revision);
        Assert.Equal(new[] { 6, 6, 5 }, before.Contingents.Select(c => c.UnitCount));
        Assert.Equal(new[] { 5, 6, 6 }, after.Contingents.Select(c => c.UnitCount));
        Assert.Equal(before.Contingents[0].Manpower - unit.Manpower, after.Contingents[0].Manpower);
        Assert.Equal(before.Contingents[2].Manpower + unit.Manpower, after.Contingents[2].Manpower);
        Assert.Equal(before.Status.StandingStrength, after.Status.StandingStrength);
        Assert.Contains(after.Status.Roster.Contingents[2].Units, u => u.UnitId == unit.UnitId);
        Assert.Equal(6, from.Units.Count);
    }

    [Fact]
    public void PrivateTotalsWeightByManpowerAndDistinguishAnEmptyQuiverFromMissingEquipment()
    {
        var initial = Start().World.CaptureSnapshot();
        var army = Roster(initial, 0);
        var groups = army.Contingents.ToArray();
        var units = groups[0].Units.ToArray();
        var empty = units[0];
        var missing = units[1];
        units[0] = empty with { Ammunition = [empty.Ammunition.Single() with { Remaining = 0 }] };
        units[1] = missing with { Equipment = missing.Equipment with { Equipped = 0 } };
        groups[0] = groups[0] with { Units = units };
        var world = WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, [army with { Contingents = groups }]),
        });
        var view = new ArmyOrganizationQuery(world, Person(0)).Read(army.ArmyId)!;
        Assert.Equal(3_000 - missing.Manpower, view.Equipped);
        Assert.Equal(3_000, view.AuthorizedStrength);
        Assert.Equal(1_000 * (3_000 - empty.Manpower - missing.Manpower) / 3_000, view.ReadinessPermille);
        Assert.Equal(ReadinessIssue.EmptyAmmunition, view.Status.Readiness.Single(r => r.UnitId == empty.UnitId).Issues);
        Assert.Equal(ReadinessIssue.MissingEquipment, view.Status.Readiness.Single(r => r.UnitId == missing.UnitId).Issues);
        Assert.Equal(666, view.Contingents[0].ReadinessPermille);
        Assert.Equal(1_000, view.Contingents[1].ReadinessPermille);
    }

    [Fact]
    public void MarchAndDailyConsumptionUpdateReadinessEvenAtTheSameOrganizationRevision()
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var map = initial.Geography;
        var sim = Open(initial with
        {
            Geography = map with
            {
                Graph = map.Graph with { Routes = map.Graph.Routes.Select(r =>
                    r.Id == Road(0) ? r with { TraversalCost = 4_000 } : r).ToArray() },
                Armies = map.Armies.Select(a => a.ArmyId == id ? a with { Supply = 10, DailySupplyDemand = 2 } : a).ToArray(),
            },
        }, [0]);
        var reader = new ArmyOrganizationQuery(sim.World, Person(0));
        var before = reader.Read(id)!;
        Assert.False(before.Status.Marching);
        Assert.All(before.Status.Readiness, r => Assert.Equal(ReadinessIssue.None, r.Issues));
        var date = sim.World.Calendar.Date;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:army/march"), sim.World.Entities.Single().Id,
            date, new MovementOrderPayload(id, [Road(0)], TransportMode.Foot, MovementStance.Normal, date, MovementFallback.Wait))]);
        var transit = reader.Read(id)!;
        Assert.True(transit.Status.Marching);
        Assert.Equal(4, transit.Status.Supply);
        Assert.Equal(2, transit.Status.DailySupplyDemand);
        Assert.All(transit.Status.Readiness, r =>
        {
            Assert.True(r.Issues.HasFlag(ReadinessIssue.Marching));
            Assert.True(r.Issues.HasFlag(ReadinessIssue.InsufficientSupply));
        });
        sim.ResolveTurn();
        var arrived = reader.Read(id)!;
        Assert.Equal(Post.Stop(Factions), arrived.Status.CurrentStopId);
        Assert.False(arrived.Status.Marching);
        Assert.Equal(0, arrived.Status.Supply);
        Assert.All(arrived.Status.Readiness, r => Assert.True(r.Issues.HasFlag(ReadinessIssue.InsufficientSupply)));
        Assert.Equal(10, before.Status.Supply);
        Assert.Equal(before.Status.Roster.Revision, arrived.Status.Roster.Revision);
        Assert.Same(arrived, reader.Read(id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACommanderLosingCapacityCannotReadACachedArmy(bool custody)
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var sim = Open(initial, [0]);
        var actor = Post.Commander(0);
        var officer = new ArmyOrganizationQuery(sim.World, actor);
        var ruler = new ArmyOrganizationQuery(sim.World, Person(0));
        var before = officer.Read(id)!;
        Assert.True(before.Status.CommanderAvailable);
        Condition(sim, custody
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(10))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default));
        Assert.Null(officer.Read(id));
        var vacant = ruler.Read(id)!;
        Assert.False(vacant.Status.CommanderAvailable);
        Assert.All(vacant.Status.Readiness, r => Assert.True(r.Issues.HasFlag(ReadinessIssue.NoCommander)));
        Assert.Equal(18, vacant.UnitCount);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(actor, out var person));
        Condition(sim, custody ? new ReleaseCharacterCustodyAction(actor, person.Condition)
            : new RestoreCharacterCapacityAction(actor, person.Condition));
        var restored = officer.Read(id)!;
        Assert.True(restored.Status.CommanderAvailable);
        Assert.Equal(before.Status.Roster.Revision, restored.Status.Roster.Revision);
        Assert.Equal(1_000, restored.ReadinessPermille);
        Assert.False(vacant.Status.CommanderAvailable);
    }

    [Fact]
    public void AnUnavailableGeneralAffectsOnlyTheirContingentAndPreservesTheUnitList()
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var sim = Open(initial, [0]);
        var reader = new ArmyOrganizationQuery(sim.World, Person(0));
        var before = reader.Read(id)!;
        var general = Post.Witness(0);
        Condition(sim, new ResolveCharacterDeathAction(general, CharacterConditionState.Default));
        var current = reader.Read(id)!;
        var loss = Assert.Single(current.Contingents, c => !c.GeneralAvailable);
        Assert.Equal(general, loss.GeneralId);
        var affected = current.Status.Roster.Contingents.Single(c => c.GeneralId == general);
        Assert.Equal(6, affected.Units.Count);
        Assert.Equal(18, current.UnitCount);
        Assert.All(current.Status.Readiness, r => Assert.Equal(
            affected.Units.Any(u => u.UnitId == r.UnitId), r.Issues.HasFlag(ReadinessIssue.NoGeneral)));
        Assert.Equal(current.Status.Readiness.Sum(r =>
            (long)current.Status.Roster.Contingents.SelectMany(c => c.Units).Single(u => u.UnitId == r.UnitId).Manpower
            * r.ReadinessPermille) / current.Status.StandingStrength, current.ReadinessPermille);
        Assert.True(current.ReadinessPermille < before.ReadinessPermille);
        Assert.Equal(1_000, before.ReadinessPermille);
        var restored = new ArmyOrganizationQuery(WorldState.Restore(sim.World.CaptureSnapshot()), Person(0)).Read(id);
        Assert.Equal(Encode(current), Encode(restored));
    }

    [Fact]
    public void CoupTransfersThePrivateReportToTheIncomingExecutive()
    {
        var initial = Start().World.CaptureSnapshot();
        var sim = Open(initial, [0]);
        var id = PostArmy(initial, 0);
        var previous = new ArmyOrganizationQuery(sim.World, Person(0));
        var replacement = new ArmyOrganizationQuery(sim.World, Post.BlocLeader(0));
        var before = previous.Read(id)!;
        Assert.Null(replacement.Read(id));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(previous.Read(id));
        var after = replacement.Read(id)!;
        Assert.Equal(Post.BlocLeader(0), after.ControlledCharacterId);
        Assert.Equal(before.Status.FactionId, after.Status.FactionId);
        Assert.Equal(before.Status.Roster.Revision, after.Status.Roster.Revision);
    }

    [Fact]
    public void DefectionChangesTheCurrentFlagWithoutChangingOriginalOwnership()
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var sim = Open(initial, [0]);
        var previous = new ArmyOrganizationQuery(sim.World, Person(0));
        var current = new ArmyOrganizationQuery(sim.World, Person(10));
        var before = previous.Read(id)!;
        Assert.Null(current.Read(id));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.Admit, CrisisAction.Launch })
            Post.Act(sim, action);
        Assert.Null(previous.Read(id));
        var transferred = current.Read(id)!;
        Assert.Equal(Faction(10), transferred.Status.FactionId);
        Assert.Equal(Faction(0), transferred.Status.Roster.OriginFactionId);
        Assert.All(transferred.Status.Roster.Contingents, c => Assert.Equal(Faction(0), c.OwnerId));
        Assert.Equal(before.Status.Roster.ArmyId, transferred.Status.Roster.ArmyId);
        Assert.Equal(Faction(0), before.Status.FactionId);
        Assert.Equal(Encode(transferred),
            Encode(new ArmyOrganizationQuery(WorldState.Restore(sim.World.CaptureSnapshot()), Person(10)).Read(id)));
    }

    [Fact]
    public void BattleCommitmentAndCaptureDoNotReplaceOrDiscardUnits()
    {
        var initial = Start().World.CaptureSnapshot();
        var id = PostArmy(initial, 10);
        var sim = Open(initial, [0, 10]);
        var ruler = new ArmyOrganizationQuery(sim.World, Person(10));
        var commander = new ArmyOrganizationQuery(sim.World, Post.Commander(10));
        var before = commander.Read(id)!;
        Assert.False(before.Status.Committed);
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Assert.True(ruler.Read(id)!.Status.Committed);
        Step(sim, WarAction.BeginBattle);
        Assert.True(commander.Read(id)!.Status.Committed);
        Step(sim, WarAction.Fight);
        Step(sim, WarAction.Fight, 10);
        Step(sim, WarAction.Resolve);
        Assert.Null(commander.Read(id));
        var after = ruler.Read(id)!;
        Assert.False(after.Status.Committed);
        Assert.False(after.Status.CommanderAvailable);
        Assert.Equal(Encode(before.Status.Roster), Encode(after.Status.Roster));
        Assert.Equal(1_000, after.Status.StandingStrength);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionOrCampaignEndRechecksTheControlledCharacter(int? heir)
    {
        var initial = Start(continuity: true, child: heir).World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var other = PostArmy(initial, 11);
        var sim = Open(initial, [0, 11]);
        var reader = new ArmyOrganizationQuery(sim.World, Person(1));
        Assert.Equal(Person(0), reader.Read(id)!.ControlledCharacterId);
        Assert.Null(reader.Read(other));
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var period = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, period.Date, period.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        Assert.Null(reader.Read(id));
        if (heir.HasValue) Assert.Equal(Person(11), reader.Read(other)!.ControlledCharacterId);
        else Assert.Null(reader.Read(other));
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new($"command:army/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action))]);
}

internal static class ArmyExample
{
    internal static string Encode<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    internal static EntityId PostArmy(WorldSnapshot snapshot, int index) =>
        snapshot.Crises.Garrisons.Single(g => g.StopId == Post.Stop(index)).ArmyId;

    internal static ArmyState Roster(WorldSnapshot snapshot, int index, int count = 18)
    {
        var armyId = PostArmy(snapshot, index);
        var strength = snapshot.Geography.Armies.Single(a => a.ArmyId == armyId).Strength;
        var generals = new[] { Post.Commander(index), Post.Gatekeeper(index), Post.Witness(index) };
        var local = snapshot.Geography.Graph.Localities.Single(l => l.Id == County(index));
        UnitState Unit(int slot)
        {
            int men = strength / count + (slot < strength % count ? 1 : 0);
            string key = $"army/a{index}/u{slot:d2}";
            return new(1, new($"unit:{key}"), new("unit_type:army/bow"), new($"loc:{key}"), UnitCategory.Archers,
                local.CultureId, local.Id, local.Id, ServiceObligation.Standing, men, men, 1_000, 1_000, 1_000, 1_000, 0,
                new(new($"equipment_set:{key}"), new("equipment:army/bow"), new("equipment:army/coat"), null, men, 1_000),
                [new(new($"ammunition:{key}"), AmmunitionKind.Arrows, 2_000, 1_500)],
                [new("formation:army/line"), new("formation:army/square")]);
        }
        var groups = Enumerable.Range(0, 3).Select(g => new ContingentState(1, new($"contingent:army/a{index}/c{g}"),
            Faction(index), generals[g], Enumerable.Range(g * 6, Math.Min(6, count - g * 6)).Select(Unit).ToArray())).ToArray();
        return new(1, armyId, new($"loc:army/a{index}"), Faction(index), generals[0], groups,
            [new(new($"transport:army/a{index}/t0"), TransportKind.Wagons, 100, 70),
             new(new($"transport:army/a{index}/t1"), TransportKind.PackAnimals, 200, 110)]);
    }

    internal static CampaignSimulation Open(WorldSnapshot initial, IEnumerable<int> armies, bool reverse = false)
    {
        var rosters = armies.Select(i => Roster(initial, i)).ToArray();
        if (reverse)
            rosters = rosters.Reverse().Select(a => a with
            {
                Transport = a.Transport.Reverse().ToArray(),
                Contingents = a.Contingents.Reverse().Select(c => c with
                {
                    Units = c.Units.Reverse().Select(u => u with { Formations = u.Formations.Reverse().ToArray() }).ToArray(),
                }).ToArray(),
            }).ToArray();
        return new(WorldState.Restore(initial with { Armies = ArmyWorldSnapshot.Open(initial.Calendar, rosters) }));
    }
}
