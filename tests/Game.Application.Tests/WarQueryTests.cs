using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.WarExample;
using static Simulation.Core.WarAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class WarQueryTests
{
    [Fact]
    public void OnlyTheCallerAndInviteeKnowTheCallAndEachOfficerSeesOnlyTheirOwnContingent()
    {
        var sim = CreateWarWorld();
        var principal = new WarQuery(sim.World, Person(0));
        var enemy = new WarQuery(sim.World, Person(10));
        var outsider = new WarQuery(sim.World, Person(2));
        var ally = new WarQuery(sim.World, Person(1));
        var officer = new WarQuery(sim.World, Post.Commander(1));
        var id = Conflict(0);
        Assert.Null(outsider.Read(id));
        Alliance(sim, DiplomaticAction.Propose);
        Alliance(sim, DiplomaticAction.Ratify);
        Step(sim, Declare);
        Assert.Null(new WarQuery(sim.World).Read(id));
        Assert.Empty(new WarQuery(sim.World).ReadKnown());
        Assert.Null(outsider.Read(default));
        Assert.Null(outsider.Read(new("war:test/absent")));
        var bulletin = outsider.ReadKnown();
        var news = Assert.Single(bulletin);
        Assert.Throws<NotSupportedException>(() => ((IList<WarView>)bulletin).Clear());
        Assert.Equal(1, news.ContractVersion);
        Assert.Equal(WarGround.Conquest, news.Ground);
        Assert.Equal(Faction(0), news.AttackerId);
        Assert.Equal(Faction(10), news.DefenderId);
        Assert.Equal(Post.Stop(10), news.ObjectiveStopId);
        Assert.Null(ally.Read(id)!.Participation);
        Step(sim, CallAlly);
        Assert.Equal(WarRole.Invited, ally.Read(id)!.Participation!.Role);
        Assert.Null(officer.Read(id)!.Participation);
        Assert.Equal(new WarCall(Faction(1), WarRole.Invited, true), Assert.Single(principal.ReadCalls(id)));
        Assert.Empty(enemy.ReadCalls(id));
        Assert.Empty(outsider.ReadCalls(id));
        Assert.Empty(ally.ReadCalls(id));
        Assert.Same(news, outsider.Read(id));
        Step(sim, Join, 1);
        var replies = principal.ReadCalls(id);
        Assert.Equal(new WarCall(Faction(1), WarRole.Committed, true), Assert.Single(replies));
        Assert.Throws<NotSupportedException>(() => ((IList<WarCall>)replies).Clear());
        Step(sim, Commit);
        Step(sim, Commit, 10);
        Assert.Same(news, outsider.Read(id));
        Step(sim, BeginBattle);
        var field = officer.Read(id)!;
        Assert.False(field.Participation!.Executive);
        Assert.Equal(WarSide.Attack, field.Participation.Side);
        Assert.Equal(WarAim.Assist, field.Participation.Aim);
        var own = field.Participation.Force!;
        Assert.Equal(Post.Commander(1), own.CommanderId);
        Assert.Equal(FieldOrder.Undecided, own.Order);
        Assert.NotNull(own.BattleId);
        Assert.Equal(ally.Read(id)!.Participation!.Force, own);
        Assert.Empty(officer.ReadCalls(id));
        var publicView = outsider.Read(id)!;
        Step(sim, Withdraw, 1);
        Assert.Equal(FieldOrder.Withdraw, officer.Read(id)!.Participation!.Force!.Order);
        Assert.Equal(FieldOrder.Undecided, own.Order);
        Assert.Same(publicView, outsider.Read(id));
        AssertPublic(publicView);
        foreach (var observer in new[] { principal, enemy })
        {
            var json = Encode(observer.Read(id)!);
            Assert.DoesNotContain(JsonSerializer.Serialize(own.ArmyId.Value), json);
            Assert.DoesNotContain(JsonSerializer.Serialize(own.CommanderId.Value), json);
            Assert.DoesNotContain(Treaty(0).Value, json);
            Assert.DoesNotContain("command:", json);
        }
        // The tactical character contribution remains separate from the observer view.
        var setup = sim.World.Wars.GetWar(id)!.Setup!;
        var people = setup.Contingents.Select(c => c.CommanderId).Reverse().ToArray();
        var contributions = new CharacterBattleBoundaryAdapter(sim.World).CreateSetupContributions(people);
        Assert.Equal(3, contributions.Count);
        Assert.Equal(people.Order(), contributions.Select(c => c.CharacterId));
        Assert.All(contributions, c => Assert.Equal(2, c.DirectionalRelationshipModifiers.Count));
    }

    [Fact]
    public void RepudiatingTheSupportingTreatyRevokesBothCachedInvitationsAndCommandBriefs()
    {
        var sim = CreateWarWorld();
        Alliance(sim, DiplomaticAction.Propose);
        Alliance(sim, DiplomaticAction.Ratify);
        Step(sim, Declare);
        Step(sim, CallAlly);
        Step(sim, Join, 1);
        var ruler = new WarQuery(sim.World, Person(1));
        var officer = new WarQuery(sim.World, Post.Commander(1));
        var principal = new WarQuery(sim.World, Person(0));
        var id = Conflict(0);
        var before = ruler.Read(id)!.Participation!;
        Assert.False(officer.Read(id)!.Participation!.Executive);
        Assert.True(Assert.Single(principal.ReadCalls(id)).Eligible);
        Alliance(sim, DiplomaticAction.Repudiate);
        Assert.Equal(before.Revision, sim.World.Wars.GetWar(id)!.Revision);
        Assert.Null(ruler.Read(id)!.Participation);
        Assert.Null(officer.Read(id)!.Participation);
        Assert.False(Assert.Single(principal.ReadCalls(id)).Eligible);
    }

    [Fact]
    public void OccupationAndPeaceBecomePublicWithoutLeakingTermsOrTheCapturedOfficersPrivateState()
    {
        var sim = Engaged();
        var id = Conflict(0);
        var publicReader = new WarQuery(sim.World, Post.Gatekeeper(0));
        var principal = new WarQuery(sim.World, Person(0));
        var opponent = new WarQuery(sim.World, Person(10));
        var commander = new WarQuery(sim.World, Post.Commander(10));
        var field = commander.Read(id)!;
        Assert.Equal(1_000, field.Participation!.Force!.Strength);
        var before = publicReader.Read(id)!;
        Assert.Equal(Faction(10), before.ControllerId);
        Assert.False(before.Occupied);
        Step(sim, Fight);
        Step(sim, Fight, 10);
        Assert.Same(before, publicReader.Read(id));
        Step(sim, Resolve);
        var after = publicReader.Read(id)!;
        Assert.Equal(WarStatus.Aftermath, after.Status);
        Assert.Equal(WarSide.Attack, after.Winner);
        Assert.Equal(Faction(0), after.ControllerId);
        Assert.True(after.Occupied);
        AssertPublic(after);
        Assert.Null(commander.Read(id));
        Assert.Empty(commander.ReadKnown());
        Assert.Equal(FieldDisposition.Fought, principal.Read(id)!.Participation!.Force!.Disposition);
        Step(sim, ProposePeace, terms: PeaceTerms.RestoreDefender);
        Assert.True(principal.Read(id)!.Participation!.Proposal!.Signed);
        Assert.False(opponent.Read(id)!.Participation!.Proposal!.Signed);
        Assert.Equal(PeaceTerms.RestoreDefender, opponent.Read(id)!.Participation!.Proposal!.Terms);
        Assert.Same(after, publicReader.Read(id));
        Step(sim, AcceptPeace, 10);
        var settled = publicReader.Read(id)!;
        Assert.Equal(WarStatus.Settled, settled.Status);
        Assert.Equal(WarExit.Peace, settled.Exit);
        Assert.Equal(Faction(10), settled.ControllerId);
        Assert.False(settled.Occupied);
        Assert.NotNull(settled.TruceUntil);
        AssertPublic(settled);
        Assert.Null(principal.Read(id)!.Participation);
        Assert.Empty(principal.ReadCalls(id));

        var old = settled.ControllerId;
        var actor = sim.World.Entities.Single().Id;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:warview/later"), actor, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(10), Faction(2), null, 600, [], false))]);
        Assert.Equal(Faction(10), old);
        Assert.Equal(Faction(2), publicReader.Read(id)!.ControllerId);
    }

    [Fact]
    public void ANewExecutiveAcquiresOnlyTheCurrentFactionsAuthority()
    {
        var sim = CreateWarWorld();
        Step(sim, Declare);
        Step(sim, Commit);
        var previous = new WarQuery(sim.World, Person(0));
        var replacement = new WarQuery(sim.World, Post.BlocLeader(0));
        Step(sim, ProposePeace, terms: PeaceTerms.KeepControl);
        var before = previous.Read(Conflict(0))!.Participation!;
        var opponent = new WarQuery(sim.World, Person(10));
        Assert.True(before.Executive);
        Assert.True(before.Proposal!.Signed);
        Assert.NotNull(opponent.Read(Conflict(0))!.Participation!.Proposal);
        Assert.Null(replacement.Read(Conflict(0))!.Participation);
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Equal(Post.BlocLeader(0), sim.World.Crises.GetCourtExecutive(Faction(0)));
        Assert.Null(previous.Read(Conflict(0))!.Participation);
        var after = replacement.Read(Conflict(0))!.Participation!;
        Assert.True(after.Executive);
        Assert.Null(after.Proposal);
        Assert.Null(opponent.Read(Conflict(0))!.Participation!.Proposal);
        Assert.Equal(before.Force, after.Force);
        Assert.Equal(Faction(0), after.FactionId);
    }

    [Fact]
    public void DefectingCommanderCannotRetainTheOriginalSidesBriefInCache()
    {
        var sim = CreateWarWorld();
        Step(sim, Declare);
        Step(sim, Commit);
        Step(sim, Commit, 10);
        Post.Act(sim, CrisisAction.Organize);
        Post.Act(sim, CrisisAction.OpenGate);
        Post.Act(sim, CrisisAction.Attest);
        Post.Act(sim, CrisisAction.Admit);
        Step(sim, BeginBattle);
        var commander = new WarQuery(sim.World, Post.Commander(0));
        var ruler = new WarQuery(sim.World, Person(0));
        Assert.Equal(Post.Commander(0), commander.Read(Conflict(0))!.Participation!.Force!.CommanderId);
        Assert.NotNull(ruler.Read(Conflict(0))!.Participation!.Force);
        Post.Act(sim, CrisisAction.Launch);
        Assert.Equal(Faction(10), sim.World.Crises.GetMilitaryAllegiance(Post.Commander(0)));
        Assert.Null(commander.Read(Conflict(0))!.Participation);
        Assert.Null(ruler.Read(Conflict(0))!.Participation!.Force);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LossOfAvailabilityHidesTheEntireCachedView(bool captive)
    {
        var sim = Engaged();
        var actor = Post.Commander(0);
        var query = new WarQuery(sim.World, actor);
        Assert.NotNull(query.Read(Conflict(0))!.Participation!.Force);
        ICharacterConditionAction action = captive
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(10))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default);
        Condition(sim, action);
        Assert.Null(query.Read(Conflict(0)));
        Assert.Empty(query.ReadKnown());
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void DeathReevaluatesControlAcrossTwoDeclarations(int? heir)
    {
        var sim = CreateWarWorld(continuity: true, child: heir);
        Step(sim, Declare);
        Step(sim, Declare, 1, 1);
        var query = new WarQuery(sim.World, Person(1));
        Assert.True(query.Read(Conflict(0))!.Participation!.Executive);
        Assert.Null(query.Read(Conflict(1))!.Participation);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        if (heir is int i)
        {
            Assert.Equal(Person(i), query.Read(Conflict(1))!.ControlledCharacterId);
            Assert.Equal(Faction(11), query.Read(Conflict(1))!.Participation!.FactionId);
            Assert.Equal(new[] { Conflict(0), Conflict(1) }.Order(), query.ReadKnown().Select(v => v.WarId));
        }
        else
        {
            Assert.Null(query.Read(Conflict(1)));
            Assert.Empty(query.ReadKnown());
        }
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:warview/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);

    private static string Encode(WarView view) => JsonSerializer.Serialize(view, SimulationJson.CreateOptions());

    private static void AssertPublic(WarView view)
    {
        Assert.Null(view.Participation);
        var json = Encode(view);
        foreach (var hidden in new[] { "command:", "event:", "treaty:", "coalition:", "army:", "revision", "evidence",
                     "commanderId", "strength", "supply", "order", "peaceSigner", "proposal", "memoryId", "captor",
                     "prisoner", "battleId", "grievances" })
            Assert.DoesNotContain(hidden, json);
    }
}

internal static class WarExample
{
    private static EntityId Source(int index, int faction, WarAction action) =>
        new($"command:warview/w{index}/f{faction}/a{(int)action}");
    internal static EntityId Conflict(int index) => WarSystem.WarId(Faction(index), Source(index, index, Declare));

    internal static CampaignSimulation CreateWarWorld(int peoplePerFaction = 6, bool continuity = false, int? child = null)
    {
        var initial = Post.Start(CrisisKind.Coup, count: 20, peoplePerFaction: peoplePerFaction,
            continuity: continuity, child: child).World.CaptureSnapshot();
        var map = initial.Geography;
        Route Road(int origin, int target) => new(new($"route:warview/r{origin}/{target}"), new("loc:warview/road"),
            Post.Stop(origin), Post.Stop(target), RouteType.Road, 4_000, 250, [TransportMode.Foot], 4_000, []);
        var routes = Enumerable.Range(0, 10).Select(i => Road(i, i + 10)).Append(Road(1, 10)).ToArray();
        var linked = map with
        {
            Graph = map.Graph with { Routes = routes },
            Routes = routes.Select(r => new RouteState(r.Id, null, RouteControlState.Open, [], 0)).ToArray(),
            Armies = map.Armies.Select(a => a with
            {
                Supply = 10_000,
                Strength = Enumerable.Range(0, 10).Any(i => a.FactionId == Faction(i)) ? 3_000 : 1_000,
            }).ToArray(),
        };
        return new(WorldState.Restore(initial with
        {
            Geography = linked,
            Entities = SyntheticSimulation.CreateWorld(1, 191).Entities,
        }));
    }

    internal static CampaignSimulation Engaged()
    {
        var sim = CreateWarWorld();
        Step(sim, Declare);
        Step(sim, Commit);
        Step(sim, Commit, 10);
        Step(sim, BeginBattle);
        return sim;
    }

    internal static CampaignCommand WarOrder(CampaignSimulation sim, WarAction action, int faction, int index,
        PeaceTerms? terms = null)
    {
        var id = Conflict(index);
        var state = sim.World.Wars.GetWar(id);
        var actor = action is Fight or Withdraw ? Post.Commander(faction) : Person(faction);
        var armyId = action is Commit or Join ? sim.World.Geography.Armies.Single(a => a.FactionId == Faction(faction)).ArmyId
            : (EntityId?)null;
        return CampaignCommand.Create(Source(index, faction, action), actor, sim.World.Calendar.Date,
            new WarCommandPayload(action, id, Faction(faction), state?.Revision ?? 0,
                Declaration: action == Declare ? new(1, Faction(index + 10), Post.Stop(index + 10), WarGround.Conquest) : null,
                ArmyId: armyId, AllyId: action == CallAlly ? Faction(1) : null,
                TreatyId: action == CallAlly ? Treaty(0) : null, Aim: action == Join ? WarAim.Assist : null,
                BattleId: action is Fight or Withdraw or Resolve ? state?.Setup?.BattleId : null,
                Terms: terms));
    }

    internal static void Step(CampaignSimulation sim, WarAction action, int faction = 0, int index = 0, PeaceTerms? terms = null) =>
        Post.SubmitAll(sim, [WarOrder(sim, action, faction, index, terms)]);

    internal static void Alliance(CampaignSimulation sim, DiplomaticAction action)
    {
        var terms = action == DiplomaticAction.Propose ? new TreatyTerms(1, [Faction(0), Faction(1)],
            [new(1, new("clause:warview/alliance"), TreatyClauseKind.Alliance, Faction(1), Faction(0), true)]) : null;
        int faction = action == DiplomaticAction.Propose ? 0 : 1;
        var command = CampaignCommand.Create(new($"command:warview/pact/{(int)action}"), Person(faction),
            sim.World.Calendar.Date, new DiplomaticCommandPayload(Treaty(0), Faction(faction), action,
                sim.World.Diplomacy.GetAgreement(Treaty(0))?.Revision ?? 0, terms,
                action == DiplomaticAction.Repudiate ? new EntityId("clause:warview/alliance") : null));
        Post.SubmitAll(sim, [command]);
    }
}
