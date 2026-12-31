using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.ProgressionExample;
using static Game.Application.Tests.WarExample;
using Post = Game.Application.Tests.CrisisExample;
using Works = Game.Application.Tests.ConstructionExample;

namespace Game.Application.Tests;

public sealed class ProgressionQueryTests
{
    [Fact]
    public void ReportsExposeOnlyTheCurrentDirectorsOwnBranchAndNoDecisionHistory()
    {
        var empty = CivilWorld();
        Assert.Null(new ProgressionQuery(empty.World, Person(0)).Read(Faction(0)));
        var sim = Open();
        var ruler = new ProgressionQuery(sim.World, Person(0));
        var leader = new ProgressionQuery(sim.World, Post.BlocLeader(0));
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(ruler.Read(default));
        Assert.Null(ruler.Read(new("family:test/unknown")));
        Assert.Null(new ProgressionQuery(sim.World).Read(Family(0)));
        Assert.Null(new ProgressionQuery(sim.World, Person(1)).Read(Faction(0)));
        Assert.Null(new ProgressionQuery(sim.World, Officer(0)).Read(Faction(0)));
        Assert.Null(new ProgressionQuery(sim.World, Post.Steward(0)).Read(Bloc(0)));
        Assert.Null(leader.Read(Faction(0)));
        Assert.Null(leader.Read(Family(0)));
        Assert.Null(ruler.Read(Bloc(0)));

        var family = Assert.IsType<ProgressionView>(ruler.Read(Family(0)));
        var state = Assert.IsType<ProgressionView>(ruler.Read(Faction(0)));
        var bloc = Assert.IsType<ProgressionView>(leader.Read(Bloc(0)));
        Assert.Same(family, ruler.Read(Family(0)));
        Assert.Same(state, ruler.Read(Faction(0)));
        Assert.Equal(ProgressionQuery.Version, family.ContractVersion);
        Assert.Equal(Person(0), family.ControlledCharacterId);
        Assert.Equal(Family(0), family.OwnerId);
        Assert.Equal(Lineage, family.ArchetypeId);
        Assert.Equal(ResearchTrack.Legacy, family.Track);
        Assert.Null(family.LocalityId);
        Assert.Equal(ResearchTrack.Institutional, state.Track);
        Assert.Equal(Civil, state.ArchetypeId);
        Assert.Equal(Civil, bloc.ArchetypeId);
        Assert.Equal(County(0), state.LocalityId);
        Assert.Equal(Post.BlocLeader(0), bloc.ControlledCharacterId);
        Assert.Equal(Bloc(0), bloc.OwnerId);
        Assert.Equal(Faction(0), state.OwnerId);
        Assert.Equal(4, state.Nodes.Count);
        Assert.Equal(0, state.Revision);
        Assert.Null(state.LastStudyTurn);
        Assert.False(state.SessionSpent);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));

        Study(sim, Faction(0), Person(0), Register);
        var json = JsonSerializer.Serialize(ruler.Read(Faction(0)), SimulationJson.CreateOptions());
        foreach (var token in new[] { "family:", "subfaction:", "tradition:", "command:", "event:", "treasury", "actorId" })
            Assert.DoesNotContain(token, json);
        Assert.Same(family, ruler.Read(Family(0)));
        Assert.Same(bloc, leader.Read(Bloc(0)));
    }

    [Fact]
    public void PartialStudyThenTwoPrerequisitesOpenTheJoinWithoutChangingEarlierReads()
    {
        var sim = Open();
        var id = Family(0);
        var query = new ProgressionQuery(sim.World, Officer(0));
        var first = query.Read(id)!;
        var root = Assert.Single(first.Nodes, n => n.CanStudy);
        Assert.Equal(Tradition, root.NodeId);
        Assert.Equal(new EntityId("loc:study/tradition"), root.NameKey);
        Assert.Equal(2, root.SessionsRequired);
        Assert.Equal(0, root.Sessions);
        Assert.False(root.Completed);
        Assert.False(root.Active);
        var blocked = first.Nodes.Single(n => n.NodeId == Mentor);
        Assert.Equal(ResearchBlock.Prerequisite, blocked.Block);
        Assert.Equal(Tradition, blocked.BlockingNodeId);
        Assert.Equal(Tradition, Assert.Single(blocked.Prerequisites));
        Assert.Throws<NotSupportedException>(() => ((IList<ResearchNodeView>)first.Nodes).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<Capability>)root.Unlocks).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<EntityId>)blocked.Prerequisites).Clear());

        var turn = sim.World.Calendar.TurnIndex;
        Study(sim, id, Officer(0), Tradition);
        var partial = query.Read(id)!;
        Assert.Equal(turn, partial.LastStudyTurn);
        Assert.Equal(1, partial.Revision);
        Assert.Equal(1, Assert.Single(partial.Nodes, n => n.CanStudy).Sessions);
        Assert.DoesNotContain(partial.Nodes, n => n.Active);
        Study(sim, id, Person(0), Tradition);
        var ready = query.Read(id)!;
        var learned = Assert.Single(ready.Nodes, n => n.Active);
        Assert.True(learned.Completed);
        Assert.False(learned.CanStudy);
        Assert.Equal(CapabilityKind.Tradition, Assert.Single(learned.Unlocks).Kind);
        Assert.Equal(new[] { Mentor, Tactics }.Order(), ready.Nodes.Where(n => n.CanStudy).Select(n => n.NodeId).Order());
        Study(sim, id, Officer(0), Tactics);
        var last = query.Read(id)!.Nodes.Single(n => n.NodeId == Practice);
        Assert.False(last.CanStudy);
        Assert.Equal(Mentor, last.BlockingNodeId);
        Study(sim, id, Person(0), Mentor);
        Assert.Equal(Practice, Assert.Single(query.Read(id)!.Nodes, n => n.CanStudy).NodeId);
        Assert.Equal(0, root.Sessions);
        Assert.False(blocked.CanStudy);
        Assert.Equal(1, partial.Revision);
    }

    [Fact]
    public void AYearGateCanOpenWithoutAnyResearchOrder()
    {
        var sim = DiplomaticExample.Create();
        var snapshot = sim.World.CaptureSnapshot();
        var node = Catalog.Nodes.Single(n => n.NodeId == Register) with { EarliestYear = 192 };
        sim = new(WorldState.Restore(snapshot with
        {
            Progression = ProgressionWorldSnapshot.Open(snapshot.Calendar, new(1, [node]), [new(Faction(0), Civil)]),
        }));
        var query = new ProgressionQuery(sim.World, Person(0));
        var early = query.Read(Faction(0))!;
        var first = Assert.Single(early.Nodes);
        Assert.Equal(192, first.EarliestYear);
        Assert.Equal(ResearchBlock.TooEarly, first.Block);
        Assert.False(first.CanStudy);
        for (int turn = 0; turn < 104; turn++) sim.ResolveTurn();
        Assert.Equal(new CampaignDate(191, 12, 31), sim.World.Calendar.Date);
        Assert.Same(early, query.Read(Faction(0)));
        sim.ResolveTurn();
        Assert.Equal(192, sim.World.Calendar.Date.Year);
        var now = query.Read(Faction(0))!;
        Assert.Equal(early.Revision, now.Revision);
        Assert.Equal(ResearchBlock.None, Assert.Single(now.Nodes).Block);
        Assert.True(Assert.Single(now.Nodes).CanStudy);
        Assert.False(first.CanStudy);
    }

    [Fact]
    public void AFamilyMemberCanFirstReadTheBranchOnComingOfAge()
    {
        var snapshot = DiplomaticExample.Create().World.CaptureSnapshot();
        var actor = Person(4);
        var people = WithFamilies(snapshot.Characters, [[actor]]);
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Characters = people with
            {
                CharacterDefinitions = people.CharacterDefinitions.Select(c => c.Id == actor
                    ? c with { BirthDate = new(173, 1, 2) } : c).ToArray(),
            },
            Progression = ProgressionWorldSnapshot.Open(snapshot.Calendar, Catalog, [new(Family(0), Lineage)]),
        }));
        var reader = new ProgressionQuery(sim.World, actor);
        Assert.Null(reader.Read(Family(0)));
        sim.ResolveTurn();
        var report = Assert.IsType<ProgressionView>(reader.Read(Family(0)));
        Assert.Equal(actor, report.ControlledCharacterId);
        Assert.Equal(Tradition, Assert.Single(report.Nodes, n => n.CanStudy).NodeId);
    }

    [Fact]
    public void SuspensionPreservesCompletedStudyAndReopeningRestoresUseWithoutRepurchase()
    {
        var sim = Open();
        var id = Faction(0);
        var query = new ProgressionQuery(sim.World, Person(0));
        Study(sim, id, Person(0), Register);
        Study(sim, id, Person(0), Register);
        Study(sim, id, Person(0), Tax);
        var active = query.Read(id)!;
        var policy = active.Nodes.Single(n => n.NodeId == Tax);
        Assert.True(policy.Active);
        Assert.Equal(CapabilityKind.Policy, Assert.Single(policy.Unlocks).Kind);
        Assert.True(active.Nodes.Single(n => n.NodeId == School).CanStudy);

        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Suspend)]);
        var paused = query.Read(id)!;
        Assert.NotSame(active, paused);
        Assert.Same(paused, query.Read(id));
        Assert.Equal(active.Revision, paused.Revision);
        Assert.True(paused.Nodes.Single(n => n.NodeId == Register).Active);
        var inactive = paused.Nodes.Single(n => n.NodeId == Tax);
        Assert.True(inactive.Completed);
        Assert.False(inactive.Active);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, inactive.Block);
        Assert.Equal(FacilityKind.CountyOffice, inactive.MissingFacility);
        Assert.False(paused.Nodes.Single(n => n.NodeId == School).CanStudy);
        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Authorize)]);
        var resumed = query.Read(id)!;
        Assert.Equal(active.Revision, resumed.Revision);
        Assert.True(resumed.Nodes.Single(n => n.NodeId == Tax).Active);
        Assert.True(resumed.Nodes.Single(n => n.NodeId == School).CanStudy);
        Assert.False(inactive.Active);
        Assert.True(policy.Active);
    }

    [Fact]
    public void HostileOccupationDisablesLocalUseAndDoesNotExposeTheDefendersResearch()
    {
        var sim = Works.Enable(CivilWorld(), index: 10, existing: [FacilityKind.CountyOffice]);
        Install(sim, 10);
        var id = Faction(10);
        sim = new(WorldState.Restore(sim.World.CaptureSnapshot() with
        {
            Progression = ProgressionWorldSnapshot.Open(sim.World.Calendar, Catalog, [new(id, Civil, County(10))]),
        }));
        var defender = new ProgressionQuery(sim.World, Person(10));
        var attacker = new ProgressionQuery(sim.World, Person(0));
        Study(sim, id, Person(10), Register);
        Study(sim, id, Person(10), Register);
        Study(sim, id, Person(10), Tax);
        var before = defender.Read(id)!;
        Assert.True(before.Nodes.Single(n => n.NodeId == Tax).Active);
        Assert.Null(attacker.Read(id));
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Step(sim, WarAction.Fight, 10);
        Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(County(10))!.Occupied);
        Assert.Null(attacker.Read(id));
        var after = Assert.IsType<ProgressionView>(defender.Read(id));
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(Register, Assert.Single(after.Nodes, n => n.Active).NodeId);
        var policy = after.Nodes.Single(n => n.NodeId == Tax);
        Assert.True(policy.Completed);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, policy.Block);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoveryReturnsPrivateLegacyAccessWithoutRepeatingWork(bool custody)
    {
        var sim = Open();
        var actor = Officer(0);
        var query = new ProgressionQuery(sim.World, actor);
        Study(sim, Family(0), actor, Tradition);
        var old = query.Read(Family(0))!;
        Condition(sim, custody
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(1))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default));
        Assert.Null(query.Read(Family(0)));
        Assert.True(sim.World.Characters.TryGetCharacterProfile(actor, out var person));
        Condition(sim, custody
            ? new ReleaseCharacterCustodyAction(actor, person.Condition)
            : new RestoreCharacterCapacityAction(actor, person.Condition));
        var restored = Assert.IsType<ProgressionView>(query.Read(Family(0)));
        Assert.NotSame(old, restored);
        Assert.Equal(old.Revision, restored.Revision);
        Assert.Equal(1, Assert.Single(restored.Nodes, n => n.CanStudy).Sessions);
    }

    [Fact]
    public void ANewExecutiveCanDirectTheFactionButKeepsSeparateBlocProgress()
    {
        var sim = Open();
        var next = new ProgressionQuery(sim.World, Post.BlocLeader(0));
        var old = new ProgressionQuery(sim.World, Person(0));
        Study(sim, Faction(0), Person(0), Register);
        var before = old.Read(Faction(0))!;
        Assert.Null(next.Read(Faction(0)));
        Assert.Equal(0, next.Read(Bloc(0))!.Revision);
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(old.Read(Faction(0)));
        Assert.Equal(0, old.Read(Family(0))!.Revision);
        Assert.Equal(before.Revision, next.Read(Faction(0))!.Revision);
        Study(sim, Faction(0), Post.BlocLeader(0), Register);
        Assert.True(Assert.Single(next.Read(Faction(0))!.Nodes, n => n.Active).Completed);
        Assert.Equal(0, next.Read(Bloc(0))!.Revision);
        Assert.DoesNotContain(next.Read(Bloc(0))!.Nodes, n => n.Completed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessionRechecksTheHeirsOwnFamilyMembership(bool sameFamily)
    {
        var sim = Open(continuity: true, sameFamily: sameFamily);
        var reader = new ProgressionQuery(sim.World, Person(0));
        Study(sim, Family(0), Officer(0), Tradition);
        var before = reader.Read(Family(0))!;
        Assert.Equal(Officer(0), before.ControlledCharacterId);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var now = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Officer(0), rule, now.Date, now.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Officer(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        Assert.Equal(Heir, sim.World.CharacterSuccessions.CampaignContinuity!.ControlledCharacterId);
        if (sameFamily)
        {
            var after = Assert.IsType<ProgressionView>(reader.Read(Family(0)));
            Assert.Equal(Heir, after.ControlledCharacterId);
            Assert.Equal(before.Revision, after.Revision);
            Assert.Equal(1, Assert.Single(after.Nodes, n => n.CanStudy).Sessions);
        }
        else Assert.Null(reader.Read(Family(0)));
        Assert.Equal(Officer(0), before.ControlledCharacterId);
        Assert.Null(reader.Read(Faction(0)));
    }

    private static CampaignSimulation Open(bool continuity = false, bool sameFamily = false)
    {
        var sim = Works.Enable(CivilWorld(controlOfficer: continuity, heir: true), existing: [FacilityKind.CountyOffice]);
        Install(sim);
        var source = sim.World.CaptureSnapshot();
        EntityId[] members = sameFamily ? [Person(0), Officer(0), Heir] : [Person(0), Officer(0)];
        return new(WorldState.Restore(source with
        {
            Characters = WithFamilies(source.Characters, [members]),
            Progression = ProgressionWorldSnapshot.Open(source.Calendar, Catalog,
                [new(Family(0), Lineage), new(Faction(0), Civil, County(0)), new(Bloc(0), Civil, County(0))]),
        }));
    }

    private static void Study(CampaignSimulation sim, EntityId owner, EntityId actor, EntityId node) =>
        Post.SubmitAll(sim, [StudyOrder(sim, owner, actor, node, sim.World.Progression.GetOwner(owner)!.Revision)]);

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new($"command:study/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);
}

internal static class ProgressionExample
{
    internal static EntityId Family(int i) => new($"family:study/f{i}");
    internal static EntityId Bloc(int i) => new($"subfaction:crisis/b{i}");
    internal static readonly EntityId Lineage = new("archetype:study/lineage");
    internal static readonly EntityId Civil = new("archetype:study/civil");
    internal static readonly EntityId Tradition = new("research:study/tradition");
    internal static readonly EntityId Mentor = new("research:study/mentor");
    internal static readonly EntityId Tactics = new("research:study/tactics");
    internal static readonly EntityId Practice = new("research:study/practice");
    internal static readonly EntityId Register = new("research:study/register");
    internal static readonly EntityId Tax = new("research:study/tax");
    internal static readonly EntityId School = new("research:study/school");
    internal static readonly EntityId Charter = new("research:study/charter");

    internal static readonly ProgressionCatalog Catalog = new(ProgressionSystem.Version,
    [
        new(Tradition, new("loc:study/tradition"), Lineage, ResearchTrack.Legacy, 2, 191, null,
            [], [new(CapabilityKind.Tradition, new("tradition:study/lineage"))]),
        new(Mentor, new("loc:study/mentor"), Lineage, ResearchTrack.Legacy, 1, 191, null,
            [Tradition], [new(CapabilityKind.Perk, new("perk:study/mentor"))]),
        new(Tactics, new("loc:study/tactics"), Lineage, ResearchTrack.Legacy, 1, 191, null,
            [Tradition], [new(CapabilityKind.Doctrine, new("doctrine:study/tactics"))]),
        new(Practice, new("loc:study/practice"), Lineage, ResearchTrack.Legacy, 1, 191, null,
            [Mentor, Tactics], [new(CapabilityKind.Formation, new("formation:study/practice"))]),
        new(Register, new("loc:study/register"), Civil, ResearchTrack.Institutional, 2, 191, null,
            [], [new(CapabilityKind.Technology, new("technology:study/register"))]),
        new(Tax, new("loc:study/tax"), Civil, ResearchTrack.Institutional, 1, 191, FacilityKind.CountyOffice,
            [Register], [new(CapabilityKind.Policy, new("policy:study/tax"))]),
        new(School, new("loc:study/school"), Civil, ResearchTrack.Institutional, 1, 191, FacilityKind.CountyOffice,
            [Register], [new(CapabilityKind.Institution, new("institution:study/school"))]),
        new(Charter, new("loc:study/charter"), Civil, ResearchTrack.Institutional, 1, 191, FacilityKind.CountyOffice,
            [Tax, School], [new(CapabilityKind.Building, new("building:study/academy"))]),
    ]);

    internal static CharacterWorldSnapshot WithFamilies(CharacterWorldSnapshot people, EntityId[][] families) => people with
    {
        FamilyDefinitions = families.Select((_, i) => new FamilyDefinition(CharacterContractVersions.Definition,
            Family(i), new($"loc:study/family{i}"))).ToArray(),
        FamilyStates = families.Select((members, i) => new FamilyState(CharacterContractVersions.State,
            Family(i), members.Order().ToArray())).ToArray(),
    };

    internal static CampaignCommand StudyOrder(CampaignSimulation sim, EntityId owner, EntityId actor,
        EntityId node, long revision) =>
        CampaignCommand.Create(new($"command:study/{owner.Value.Replace(':', '/')}/{revision}"), actor, sim.World.Calendar.Date,
            new StudyCommandPayload(owner, node, revision));
}
