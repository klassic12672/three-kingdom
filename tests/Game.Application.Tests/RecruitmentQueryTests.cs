using Simulation.Core;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.RecruitmentExample;
using static Simulation.Core.RecruitmentAccess;
using static Simulation.Core.RecruitmentIssue;
using Post = Game.Application.Tests.CrisisExample;
using Study = Game.Application.Tests.ProgressionExample;
using Works = Game.Application.Tests.ConstructionExample;

namespace Game.Application.Tests;

public sealed class RecruitmentQueryTests
{
    [Fact]
    public void TheCommanderAndExecutiveCanInspectOnlyAProfileInTheirOwnArmy()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var army = PostArmy(initial, 0);
        var general = Post.Witness(0);
        var sim = Ready(initial, 0, 1);
        var reader = new RecruitmentQuery(sim.World, Person(0));
        var prior = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(reader.Read(default, general));
        Assert.Null(reader.Read(army, default));
        Assert.Null(reader.Read(army, Post.Witness(1)));
        Assert.Null(reader.Read(PostArmy(initial, 1), Post.Witness(1)));
        Assert.Null(reader.Read(army, Post.Gatekeeper(0)));
        Assert.Null(new RecruitmentQuery(sim.World).Read(army, general));
        foreach (var actor in new[] { general, Post.BlocLeader(0), Post.Commander(1), Person(1) })
            Assert.Null(new RecruitmentQuery(sim.World, actor).Read(army, general));

        var view = Assert.IsType<RecruitmentView>(reader.Read(army, general));
        Assert.Same(view, reader.Read(army, general));
        var commander = new RecruitmentQuery(sim.World, Post.Commander(0)).Read(army, general);
        Assert.Equal(Encode(view with { ControlledCharacterId = Post.Commander(0) }), Encode(commander));
        Assert.Equal(RecruitmentQuery.Version, view.ContractVersion);
        Assert.Equal(Person(0), view.ControlledCharacterId);
        Assert.Equal(army, view.ArmyId);
        Assert.Equal(Faction(0), view.FactionId);
        Assert.Equal(new EntityId("loc:army/a0"), view.ArmyNameKey);
        Assert.Equal(general, view.GeneralId);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(general, out var person));
        Assert.Equal(person.NameKey, view.GeneralNameKey);
        Assert.Equal(County(0), view.LocalityId);
        Assert.True(sim.World.Geography.Graph.TryGetLocality(County(0), out var county));
        Assert.Equal(county.NameKey, view.LocalityNameKey);
        Assert.Equal(1, view.Capacity.FreeSlots);
        Assert.Equal(6, view.Capacity.UnitLimit);
        Assert.Equal(4_000 - view.Capacity.Manpower, view.Capacity.FreeManpower);
        Assert.Equal(0, view.ArmyRevision);
        Assert.Equal(prior, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        var json = Encode(view);
        foreach (var token in new[] { "command:", "event:", "army:crisis/a1", "unit:army/", "characterStates",
                     "treasury", "equipment_set:", "stores", "households", "ownerId", "sessions", "archetype:" })
            Assert.DoesNotContain(token, json);

        var inactive = ArmyExample.Open(initial, [0]);
        Assert.Null(new RecruitmentQuery(inactive.World, Person(0)).Read(army, general));
    }

    [Fact]
    public void ForecastsCarryLocalizedReasonsAndOnlyValidChoicesProvideDays()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0);
        var report = new RecruitmentQuery(sim.World, Person(0)).Read(PostArmy(initial, 0), Post.Witness(0))!;
        var normal = Entry(report, UnitCategory.LineInfantry);
        Assert.True(normal.Permitted);
        Assert.Equal(7, normal.TrainingDays);
        Assert.Equal(Normal, normal.EffectiveAccess);
        Assert.Equal(RecruitmentSystem.AccessKey(Normal), normal.AccessKey);
        Assert.Equal(Template(UnitCategory.LineInfantry).NameKey, normal.NameKey);
        Assert.Equal(10, normal.Manpower);

        var slow = Entry(report, UnitCategory.ShieldInfantry);
        Assert.Equal(Penalized, slow.BaseAccess);
        Assert.Equal(Penalized, slow.EffectiveAccess);
        Assert.Equal(3, slow.TrainingDays - slow.BaseTrainingDays);
        Assert.Equal(3, slow.Permission!.ExtraTrainingDays);
        Assert.Throws<NotSupportedException>(() => ((IList<EntityId>)slow.Permission.Cultures).Clear());
        var denied = Entry(report, UnitCategory.Siege);
        Assert.Equal(Forbidden, denied.EffectiveAccess);
        Assert.False(denied.Permitted);
        Assert.Null(denied.TrainingDays);
        Assert.Contains(denied.Blocks, b => b.Issue == CategoryForbidden);
        var locked = Entry(report, UnitCategory.SpearInfantry);
        Assert.Equal(Unlockable, locked.BaseAccess);
        Assert.Contains(locked.Blocks, b => b.Issue == UnlockRequired && b.Requirement == Permit);
        Assert.All(report.Types.SelectMany(t => t.Blocks), b => Assert.Equal(RecruitmentSystem.IssueKey(b.Issue), b.ReasonKey));
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentTypeView>)report.Types).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentBlock>)denied.Blocks).Clear());
    }

    [Fact]
    public void ReassignmentConsumesTheLastOpeningAndKeepsThePriorReportIntact()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0);
        var army = sim.World.Armies.GetArmy(PostArmy(initial, 0))!;
        var reader = new RecruitmentQuery(sim.World, Person(0));
        var from = army.Contingents[0];
        var to = army.Contingents[2];
        var before = reader.Read(army.ArmyId, to.GeneralId)!;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:recruit/transfer"), Person(0),
            sim.World.Calendar.Date, new ArmyOrganizationCommandPayload(ArmyOrganizationAction.Transfer,
                army.ArmyId, Faction(0), 0, from.ContingentId, to.ContingentId, from.Units[0].UnitId))]);
        var after = reader.Read(army.ArmyId, to.GeneralId)!;
        Assert.Equal(0, after.Capacity.FreeSlots);
        Assert.Equal(1, after.ArmyRevision);
        var blocked = Entry(after, UnitCategory.ShieldInfantry);
        Assert.Null(blocked.TrainingDays);
        Assert.Equal(3, blocked.Permission!.ExtraTrainingDays);
        Assert.Equal(Permit, Entry(after, UnitCategory.SpearInfantry).Permission!.Unlock);
        Assert.All(after.Types, t => Assert.Contains(t.Blocks, b => b.Issue == UnitLimit));
        Assert.Equal(1, before.Capacity.FreeSlots);
        Assert.True(Entry(before, UnitCategory.LineInfantry).Permitted);
        Assert.Equal(0, before.ArmyRevision);
    }

    [Fact]
    public void AStudyChangesEligibilityWithoutAReassignmentOrExposingTheBranch()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0);
        var reader = new RecruitmentQuery(sim.World, Person(0));
        RecruitmentTypeView Read() => Entry(reader.Read(PostArmy(initial, 0), Post.Witness(0))!, UnitCategory.SpearInfantry);
        var before = Read();
        Assert.False(before.Permitted);
        Advance(sim, 0);
        Assert.False(Read().Permitted);
        Advance(sim, 1);
        var current = Read();
        Assert.Equal(Unlockable, current.BaseAccess);
        Assert.Equal(Normal, current.EffectiveAccess);
        Assert.True(current.Permitted);
        Assert.False(before.Permitted);
        Assert.DoesNotContain(Node.Value, Encode(current));
        var restored = new RecruitmentQuery(WorldState.Restore(sim.World.CaptureSnapshot()), Person(0));
        Assert.Equal(Encode(current), Encode(Entry(restored.Read(PostArmy(initial, 0), Post.Witness(0))!,
            UnitCategory.SpearInfantry)));
        Assert.Equal(0, sim.World.Armies.GetArmy(PostArmy(initial, 0))!.Revision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisabledKnowledgeIsPrivateButTheRequiredGrantRemainsVisible(bool bloc)
    {
        var works = Works.Enable(AdministrationExample.CivilWorld(), existing: [FacilityKind.CountyOffice]);
        AdministrationExample.Install(works);
        var initial = works.World.CaptureSnapshot();
        var army = Roster(initial, 0, 17);
        var general = bloc ? Post.BlocLeader(0) : Post.Witness(0);
        var owner = bloc ? Study.Bloc(0) : Faction(0);
        var groups = army.Contingents.ToArray();
        groups[2] = groups[2] with { GeneralId = general, OwnerId = owner };
        var requirement = Permit with { Scope = bloc ? ResearchScope.Subfaction : ResearchScope.Faction };
        var unit = Template(UnitCategory.LineInfantry) with { Requirements = [requirement] };
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, [army with { Contingents = groups }]),
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar,
                Research(1, FacilityKind.CountyOffice), [new(owner, Study.Civil, County(0))]),
            Recruitment = RecruitmentWorldSnapshot.Open(initial.Calendar,
                new(1, [unit], [Profile(general) with { Permissions = [Rule(UnitCategory.LineInfantry)] }])),
        }));
        var ruler = new RecruitmentQuery(sim.World, Person(0));
        var commander = new RecruitmentQuery(sim.World, Post.Commander(0));
        RecruitmentTypeView Read(RecruitmentQuery query) => Assert.Single(query.Read(army.ArmyId, general)!.Types);
        var first = Read(ruler);
        Assert.False(first.Permitted);
        Post.SubmitAll(sim, [Study.StudyOrder(sim, owner, bloc ? general : Person(0), Node, 0)]);
        var active = Read(ruler);
        Assert.True(active.Permitted);
        Assert.True(Read(commander).Permitted);
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentRequirement>)active.Requirements).Clear());
        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Suspend)]);
        var privateBlock = Assert.Single(Read(commander).Blocks);
        Assert.Equal(CapabilityRequired, privateBlock.Issue);
        Assert.Equal(requirement, privateBlock.Requirement);
        Assert.Null(privateBlock.Facility);
        var publicBlock = Assert.Single(Read(ruler).Blocks);
        Assert.Equal(bloc ? CapabilityRequired : CapabilitySuspended, publicBlock.Issue);
        if (bloc)
        {
            Assert.Null(publicBlock.Facility);
            Assert.DoesNotContain(owner.Value, Encode(Read(ruler)));
        }
        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Authorize)]);
        Assert.Equal(Encode(active), Encode(Read(ruler)));
        Assert.True(active.Permitted);
        Assert.False(first.Permitted);
        Assert.Equal(0, sim.World.Armies.GetArmy(army.ArmyId)!.Revision);
    }

    [Fact]
    public void HouseholdDepartureInvalidatesTheCultureCheckWithoutExposingCounts()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0);
        var army = PostArmy(initial, 0);
        var reader = new RecruitmentQuery(sim.World, Person(0));
        RecruitmentTypeView Read() => Entry(reader.Read(army, Post.Witness(0))!, UnitCategory.Regional);
        Assert.True(Read().Permitted);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:recruit/move"), Person(0), sim.World.Calendar.Date,
            new PopulationCommandPayload(PopulationAction.Migrate, Faction(0), County(0), Visitors(0),
                2, 0, County(Factions), 0, Road(0)))]);
        var after = Read();
        Assert.False(after.Permitted);
        Assert.Contains(after.Blocks, b => b.Issue == NoLocalRecruits);
        Assert.DoesNotContain(Visitors(0).Value, Encode(after));
        Assert.Equal(0, reader.Read(army, Post.Witness(0))!.ArmyRevision);
    }

    [Fact]
    public void MarchAndArrivalRecheckTheCurrentSeatAtTheSameRevision()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var map = initial.Geography;
        var routes = map.Graph.Routes.Select(r => r.Id == Road(0) ? r with { TraversalCost = 4_000 } : r);
        var sim = Ready(initial with
        {
            Geography = map with { Graph = map.Graph with { Routes = routes.ToArray() } },
        }, 0);
        var army = PostArmy(initial, 0);
        var reader = new RecruitmentQuery(sim.World, Person(0));
        RecruitmentView Read() => reader.Read(army, Post.Witness(0))!;
        var home = Read();
        var date = sim.World.Calendar.Date;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:recruit/march"), sim.World.Entities.Single().Id,
            date, new MovementOrderPayload(army, [Road(0)], TransportMode.Foot, MovementStance.Normal,
                date, MovementFallback.Wait))]);
        var traveling = Read();
        Assert.All(traveling.Types, t => Assert.Contains(t.Blocks, b => b.Issue == Marching));
        sim.ResolveTurn();
        var arrived = Read();
        Assert.Equal(County(0), home.LocalityId);
        Assert.Equal(County(Factions), arrived.LocalityId);
        Assert.Equal(home.ArmyRevision, arrived.ArmyRevision);
        Assert.True(Entry(arrived, UnitCategory.LineInfantry).Permitted);
        Assert.False(Entry(traveling, UnitCategory.LineInfantry).Permitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChangeInExecutiveAuthorityRevokesTheOldReport(bool coup)
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0);
        var army = PostArmy(initial, 0);
        var general = Post.Witness(0);
        var previous = new RecruitmentQuery(sim.World, Person(0));
        var next = new RecruitmentQuery(sim.World, coup ? Post.BlocLeader(0) : Person(10));
        var original = previous.Read(army, general)!;
        Assert.Null(next.Read(army, general));
        var kind = coup ? CrisisKind.Coup : CrisisKind.Defection;
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     coup ? CrisisAction.PledgeTroops : CrisisAction.Admit, CrisisAction.Launch })
            Post.Act(sim, action, kind);
        Assert.Null(previous.Read(army, general));
        var changed = next.Read(army, general)!;
        Assert.Equal(Faction(coup ? 0 : 10), changed.FactionId);
        Assert.Equal(Faction(0), original.FactionId);
        Assert.Equal(original.ArmyRevision, changed.ArmyRevision);
    }

    [Fact]
    public void CommitmentAndCaptivityInvalidateDecisionsAndAccess()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var sim = Ready(initial, 0, 10);
        var army = PostArmy(initial, 10);
        var officer = Post.Commander(10);
        var general = Post.Witness(10);
        var reader = new RecruitmentQuery(sim.World, Person(10));
        var own = new RecruitmentQuery(sim.World, officer);
        var prior = own.Read(army, general)!;
        Assert.True(Entry(prior, UnitCategory.LineInfantry).Permitted);
        foreach (var action in new[] { WarAction.Declare, WarAction.Commit }) WarExample.Step(sim, action);
        WarExample.Step(sim, WarAction.Commit, 10);
        Assert.All(reader.Read(army, general)!.Types, t => Assert.Contains(t.Blocks, b => b.Issue == ArmyCommitted));
        WarExample.Step(sim, WarAction.BeginBattle);
        WarExample.Step(sim, WarAction.Fight);
        WarExample.Step(sim, WarAction.Fight, 10);
        WarExample.Step(sim, WarAction.Resolve);
        Assert.Null(own.Read(army, general));
        Assert.All(reader.Read(army, general)!.Types, t => Assert.Contains(t.Blocks, b => b.Issue == CommanderUnavailable));
        Assert.True(Entry(prior, UnitCategory.LineInfantry).Permitted);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionAndCampaignEndReplaceTheControlledReader(int? child)
    {
        var initial = OpenEconomy(continuity: true, child: child).World.CaptureSnapshot();
        var sim = Ready(initial, 0, 11);
        var reader = new RecruitmentQuery(sim.World, Person(1));
        Assert.NotNull(reader.Read(PostArmy(initial, 0), Post.Witness(0)));
        Assert.Null(reader.Read(PostArmy(initial, 11), Post.Witness(11)));
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var period = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, period.Date, period.TurnIndex);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:recruit/successor"),
            CharacterConditionSystem.AuthoritativeActorId, period.Date,
            new CharacterConditionActionCommandPayload(new ResolveCharacterSuccessionDeathAction(Person(0),
                CharacterConditionState.Default, rule, state, null, null, null)))]);
        Assert.Null(reader.Read(PostArmy(initial, 0), Post.Witness(0)));
        if (child.HasValue)
            Assert.Equal(Person(11), reader.Read(PostArmy(initial, 11), Post.Witness(11))!.ControlledCharacterId);
        else Assert.Null(reader.Read(PostArmy(initial, 11), Post.Witness(11)));
    }
}

internal static class RecruitmentExample
{
    internal static readonly EntityId Node = new("research:recruit/drill");
    internal static readonly RecruitmentRequirement Permit = new(ResearchScope.Faction,
        new(CapabilityKind.Unit, new("unit:recruit/spear_drill")));

    internal static RecruitmentType Template(UnitCategory category)
    {
        var key = category.ToString().ToLowerInvariant();
        var culture = category == UnitCategory.Regional ? "second" : "first";
        return new(new($"unit_type:recruit/{key}"), new($"loc:recruit/{key}"), category,
            new($"culture:census/{culture}"), category == UnitCategory.Regional ? 1 : 10, 7, null, []);
    }

    internal static CategoryPermission Rule(UnitCategory category) => category switch
    {
        UnitCategory.Siege => new(category, Forbidden, 0, [], null, null),
        UnitCategory.ShieldInfantry => new(category, Penalized, 3, [], null, null),
        UnitCategory.SpearInfantry => new(category, Unlockable, 0, [], null, Permit),
        _ => new(category, Normal, 0, [], null, null),
    };

    internal static GeneralCommandProfile Profile(EntityId general) =>
        new(general, 6, 4_000, Enum.GetValues<UnitCategory>().Select(Rule).ToArray());

    internal static ProgressionCatalog Research(int sessions, FacilityKind? facility = null) =>
        new(1, [new(Node, new("loc:recruit/drill"), Study.Civil,
            ResearchTrack.Institutional, sessions, 191, facility, [], [Permit.Grant])]);

    internal static CampaignSimulation Ready(WorldSnapshot initial, params int[] posts) =>
        new(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, posts.Select(i => Roster(initial, i, 17)).ToArray()),
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar,
                Research(2), posts.Select(i => new ResearchOwner(Faction(i), Study.Civil)).ToArray()),
            Recruitment = RecruitmentWorldSnapshot.Open(initial.Calendar,
                new(1, Enum.GetValues<UnitCategory>().Select(Template).ToArray(), posts.Select(i => Profile(Post.Witness(i))).ToArray())),
        }));

    internal static RecruitmentTypeView Entry(RecruitmentView view, UnitCategory category) =>
        Assert.Single(view.Types, t => t.Category == category);

    internal static void Advance(CampaignSimulation sim, int revision) =>
        Post.SubmitAll(sim, [Study.StudyOrder(sim, Faction(0), Person(0), Node, revision)]);
}
