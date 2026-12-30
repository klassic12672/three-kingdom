using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.CrisisExample;
using static Game.Application.Tests.DiplomaticExample;
using static Simulation.Core.CrisisAction;

namespace Game.Application.Tests;

public sealed class PoliticalCrisisQueryTests
{
    [Fact]
    public void CommanderAndInviteesCanFindTheirOwnBriefButTheIncumbentCannotDiscoverThePlan()
    {
        var sim = Start();
        var plotter = new PoliticalCrisisQuery(sim.World, Commander(0));
        var gate = new PoliticalCrisisQuery(sim.World, Gatekeeper(0));
        var official = new PoliticalCrisisQuery(sim.World, Witness(0));
        var receiver = new PoliticalCrisisQuery(sim.World, Recipient(0));
        var ruler = new PoliticalCrisisQuery(sim.World, Person(0));
        var outsider = new PoliticalCrisisQuery(sim.World, Person(2));
        var id = Id(0);
        Assert.Null(plotter.Read(id));
        Act(sim, Organize);
        foreach (var denied in new[] { ruler, outsider, new PoliticalCrisisQuery(sim.World) })
        {
            Assert.Null(denied.Read(id));
            Assert.Empty(denied.ReadKnown());
        }
        Assert.Null(gate.Read(default));
        Assert.Null(gate.Read(new("crisis:test/unknown")));
        var first = Assert.Single(plotter.ReadKnown());
        Assert.Equal(1, first.ContractVersion);
        Assert.Equal(CrisisStatus.Preparing, first.Status);
        Assert.Equal(Commander(0), first.ControlledCharacterId);
        Assert.Equal(CrisisRole.Organizer, first.Participation!.Role);
        Assert.Equal(CrisisSupport.Troops, first.Participation.VisibleSupport);
        Assert.Equal(1, first.Participation.Revision);
        Assert.Equal(sim.World.Crises.GetCrisis(id)!.Deadline, first.Participation.Deadline);
        Assert.Same(first, plotter.Read(id));
        Assert.Equal(CrisisRole.ReceivingRuler, receiver.Read(id)!.Participation!.Role);
        Assert.Equal(CrisisRole.Witness, official.Read(id)!.Participation!.Role);
        var invitation = Assert.Single(gate.ReadKnown());
        Assert.Equal(CrisisRole.Gatekeeper, invitation.Participation!.Role);
        Assert.Equal(CrisisSupport.None, invitation.Participation.VisibleSupport);
        Assert.Equal(Faction(10), invitation.Participation.ReceivingFactionId);
        Assert.Null(invitation.Aftermath);
        Act(sim, OpenGate);
        Assert.Equal(CrisisSupport.Gate, gate.Read(id)!.Participation!.VisibleSupport);
        Assert.Equal(CrisisSupport.None, official.Read(id)!.Participation!.VisibleSupport);
        Assert.Equal(CrisisSupport.Gate | CrisisSupport.Troops, plotter.Read(id)!.Participation!.VisibleSupport);
        Assert.Equal(CrisisSupport.None, invitation.Participation.VisibleSupport);
        Act(sim, Attest);
        Assert.Equal(CrisisSupport.Document, official.Read(id)!.Participation!.VisibleSupport);
        Assert.Equal(CrisisSupport.Gate, gate.Read(id)!.Participation!.VisibleSupport);
        AssertNoProvenance(gate.Read(id)!);
        Act(sim, Admit);
        Assert.Null(ruler.Read(id));
        Assert.Equal(CrisisStatus.Ready, plotter.Read(id)!.Status);
        Act(sim, Launch);
        Assert.Null(plotter.Read(id)!.Participation);
        Assert.Null(receiver.Read(id)!.Participation);
        var news = Assert.Single(ruler.ReadKnown());
        Assert.Equal(CrisisStatus.Defected, news.Status);
        Assert.Equal(Faction(10), news.NewControllerId);
        Assert.Equal(Stop(0), news.SeatId);
        Assert.Equal(Faction(0), news.ParentFactionId);
        Assert.Equal(Commander(0), news.OrganizerId);
        AssertPublic(sim, news);
        Assert.Equal(news with { ControlledCharacterId = Person(2) }, outsider.Read(id));
    }

    [Fact]
    public void ADisclosedPlotLosesAllPrivateParticipationAndEvidence()
    {
        var sim = Start();
        var ruler = new PoliticalCrisisQuery(sim.World, Person(0));
        var gate = new PoliticalCrisisQuery(sim.World, Gatekeeper(0));
        Act(sim, Organize);
        Assert.NotNull(gate.Read(Id(0))!.Participation);
        Assert.Empty(ruler.ReadKnown());
        Act(sim, Denounce);
        var news = Assert.Single(ruler.ReadKnown());
        Assert.Equal(CrisisStatus.Exposed, news.Status);
        AssertPublic(sim, news);
        AssertPublic(sim, gate.Read(Id(0))!);
    }

    [Fact]
    public void ACoupReplacesTheVisibleCourtExecutiveOnlyAfterLaunch()
    {
        const CrisisKind kind = CrisisKind.Coup;
        var sim = Start(kind);
        var council = new CouncilQuery(sim.World, Witness(0));
        var incumbent = new PoliticalCrisisQuery(sim.World, Person(0));
        var commander = new PoliticalCrisisQuery(sim.World, Commander(0));
        var initial = council.Read()!;
        Assert.Equal(Person(0), initial.RulerId);
        Act(sim, Organize, kind);
        var id = Id(0, kind);
        Assert.Equal(CrisisRole.Commander, commander.Read(id)!.Participation!.Role);
        Assert.Empty(incumbent.ReadKnown());
        Act(sim, PledgeTroops, kind);
        Act(sim, OpenGate, kind);
        Act(sim, Attest, kind);
        Assert.Equal(CrisisSupport.Troops, commander.Read(id)!.Participation!.VisibleSupport);
        Assert.Equal(initial.RulerId, council.Read()!.RulerId);
        Assert.Null(incumbent.Read(id));
        Act(sim, Launch, kind);
        var news = Assert.Single(incumbent.ReadKnown());
        Assert.Equal(CrisisStatus.CourtSeized, news.Status);
        Assert.Equal(BlocLeader(0), news.OrganizerId);
        AssertPublic(sim, news);
        Assert.Equal(BlocLeader(0), council.Read()!.RulerId);
        Assert.Equal(Person(0), initial.RulerId);
    }

    [Fact]
    public void OnlyTheNamedForeignRulerCanSeeTheRecognitionOpportunityAfterRevolt()
    {
        const CrisisKind kind = CrisisKind.Rebellion;
        var sim = Start(kind);
        var receiver = new PoliticalCrisisQuery(sim.World, Recipient(0));
        var steward = new PoliticalCrisisQuery(sim.World, Steward(0));
        var outsider = new PoliticalCrisisQuery(sim.World, Person(2));
        var id = Id(0, kind);
        Act(sim, Organize, kind);
        Assert.Equal(CrisisRole.Steward, steward.Read(id)!.Participation!.Role);
        foreach (var action in new[] { PledgeTroops, OpenGate, Attest, CommitFunds })
        {
            Act(sim, action, kind);
            Assert.Empty(receiver.ReadKnown());
            Assert.Null(receiver.Read(id));
        }
        Assert.Equal(CrisisSupport.Treasury, steward.Read(id)!.Participation!.VisibleSupport);
        Act(sim, Launch, kind);
        var report = Assert.Single(outsider.ReadKnown());
        Assert.Equal(CrisisStatus.Revolt, report.Status);
        AssertPublic(sim, report);
        Assert.Null(report.Recognition);
        Assert.DoesNotContain(Faction(10).Value, Encode(report));
        var guess = CrisisOrder(sim, Recognize, 0, kind);
        var insider = sim.Submit(guess with { IssuingActor = Person(30) });
        var stranger = sim.Submit(guess with { IssuingActor = Person(2) });
        Assert.False(insider.IsValid);
        Assert.False(stranger.IsValid);
        Assert.Equal(insider.Issues.ToArray(), stranger.Issues.ToArray());
        var invitation = receiver.Read(id)!;
        Assert.Equal(CrisisRole.RecognizingRuler, invitation.Participation!.Role);
        Assert.Equal(sim.World.Crises.GetCrisis(id)!.Revision, invitation.Participation.Revision);
        Assert.Null(invitation.Participation.Deadline);
        Assert.Equal(CrisisSupport.None, invitation.Participation.VisibleSupport);
        Act(sim, Recognize, kind);
        var announced = receiver.Read(id)!;
        Assert.Equal(CrisisStatus.Independent, announced.Status);
        AssertPublic(sim, announced);
        Assert.Equal(Faction(10), announced.Recognition!.RecognizingFactionId);
        Assert.Equal(CrisisSystem.RebelFactionId(id), announced.Recognition.BreakawayFactionId);
        Assert.Equal(announced.Recognition, outsider.Read(id)!.Recognition);
        Assert.Null(report.Recognition);
    }

    [Fact]
    public void ReplacingTheForeignExecutiveTransfersTheRecognitionOpportunityWithoutLeakingEvidence()
    {
        const CrisisKind kind = CrisisKind.Rebellion;
        var sim = Start(kind, foreignCoup: true);
        var id = Id(0, kind);
        foreach (var action in new[] { Organize, OpenGate, PledgeTroops, CommitFunds, Attest, Launch })
            Act(sim, action, kind);
        var former = new PoliticalCrisisQuery(sim.World, Recipient(0));
        var replacement = new PoliticalCrisisQuery(sim.World, BlocLeader(10));
        var first = former.Read(id)!;
        Assert.Equal(CrisisRole.RecognizingRuler, first.Participation!.Role);
        Assert.Null(replacement.Read(id)!.Participation);

        foreach (var action in new[] { Organize, OpenGate, PledgeTroops, Attest, Launch })
            Act(sim, action, CrisisKind.Coup, 10);
        Assert.Equal(BlocLeader(10), sim.World.Crises.GetCourtExecutive(Faction(10)));
        Assert.Null(former.Read(id)!.Participation);
        var brief = replacement.Read(id)!.Participation!;
        Assert.Equal(CrisisRole.RecognizingRuler, brief.Role);
        Assert.Equal(first.Participation.Revision, brief.Revision);
        var request = CrisisOrder(sim, Recognize, 0, kind);
        Assert.False(sim.Submit(request).IsValid);
        SubmitAll(sim, [request with { IssuingActor = BlocLeader(10), CommandId = new("command:crisis/recognition") }]);
        var result = former.Read(id)!;
        Assert.Equal(CrisisStatus.Independent, result.Status);
        Assert.Equal(Faction(10), result.Recognition!.RecognizingFactionId);
        Assert.Null(replacement.Read(id)!.Participation);
        Assert.DoesNotContain(BlocLeader(10).Value, Encode(result));
        AssertPublic(sim, result);
    }

    [Theory]
    [InlineData("captured")]
    [InlineData("incapacitated")]
    [InlineData("death")]
    public void AFormerParticipantCannotUseACachedInvitationWhileUnavailable(string reason)
    {
        var sim = Start();
        var observer = new PoliticalCrisisQuery(sim.World, Gatekeeper(0));
        Act(sim, Organize);
        var first = observer.Read(Id(0));
        Assert.NotNull(first);
        Assert.Same(first, observer.Read(Id(0)));
        var initial = CharacterConditionState.Default;
        ICharacterConditionAction condition = reason switch
        {
            "captured" => new EnterCharacterCustodyAction(Gatekeeper(0), initial, CharacterCustodyStatus.Captive, Person(1)),
            "incapacitated" => new IncapacitateCharacterAction(Gatekeeper(0), initial),
            _ => new ResolveCharacterDeathAction(Gatekeeper(0), initial),
        };
        Condition(sim, condition);
        Assert.Null(observer.Read(Id(0)));
        Assert.Empty(observer.ReadKnown());
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionRechecksControlForExistingViewsAndForPreviouslyUndisclosedInvitations(int? child)
    {
        var sim = Start(count: 2, continuity: true, child: child);
        var observer = new PoliticalCrisisQuery(sim.World, Witness(1));
        foreach (var action in new[] { Organize, OpenGate, Attest, Admit, Launch })
            Act(sim, action);
        Act(sim, Organize, index: 1);
        Assert.Null(observer.Read(Id(1)));
        var original = Assert.Single(observer.ReadKnown());
        Assert.Equal(Person(0), original.ControlledCharacterId);
        Assert.Same(original, observer.Read(Id(0)));
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        if (child.HasValue)
        {
            Assert.Equal(Recipient(1), observer.Read(Id(0))!.ControlledCharacterId);
            Assert.Equal(CrisisRole.ReceivingRuler, observer.Read(Id(1))!.Participation!.Role);
            Assert.Equal(new[] { Id(0), Id(1) }.Order(), observer.ReadKnown().Select(v => v.CrisisId));
        }
        else
        {
            Assert.Equal(PlayerCampaignContinuityStatus.Ended, sim.World.CharacterSuccessions.CampaignContinuity!.Status);
            Assert.Null(observer.Read(Id(0)));
            Assert.Null(observer.Read(Id(1)));
            Assert.Empty(observer.ReadKnown());
        }
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action)
    {
        var command = CampaignCommand.Create(new("command:crisis/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action));
        SubmitAll(sim, [command]);
    }

    private static string Encode(PoliticalCrisisView view) => JsonSerializer.Serialize(view, SimulationJson.CreateOptions());

    private static void AssertNoProvenance(PoliticalCrisisView view)
    {
        var json = Encode(view);
        foreach (var secret in new[] { "command:", "event:", "army:", "office:", "documentId", "contest", "supportScore",
                     "resistanceScore", "witnessTrust", "appointmentRevision", "courtRevision", "mandateRevision",
                     "troops", "treasury", "supply", "opposition", "localAcceptance", "memoryId" })
            Assert.DoesNotContain(secret, json);
    }

    private static void AssertPublic(CampaignSimulation sim, PoliticalCrisisView news)
    {
        Assert.Null(news.Participation);
        var result = sim.World.Crises.GetAftermath(news.CrisisId)!;
        Assert.NotNull(result);
        Assert.Equal(new CrisisImpact(result.PrestigeChange, result.LegitimacyChange), news.Aftermath);
        var json = Encode(news);
        foreach (var hidden in new[] { "revision", "deadline", "visibleSupport", "recognitionId" })
            Assert.DoesNotContain(hidden, json);
        foreach (var other in new[] { Gatekeeper(0), Witness(0), Steward(0), Recipient(0), Commander(0) })
            if (news.ControlledCharacterId != other && news.OrganizerId != other)
                Assert.DoesNotContain($"\"{other.Value}\"", json);
        AssertNoProvenance(news);
    }
}

internal static class CrisisExample
{
    private const int Factions = 20;
    internal static EntityId Commander(int i) => Person(Factions + i);
    internal static EntityId Gatekeeper(int i) => Person(2 * Factions + i);
    internal static EntityId Witness(int i) => Person(3 * Factions + i);
    internal static EntityId BlocLeader(int i) => Person(4 * Factions + i);
    internal static EntityId Steward(int i) => Person(5 * Factions + i);
    internal static EntityId Recipient(int i) => Person(10 + i);
    internal static EntityId Stop(int i) => new($"stop:crisis/s{i}");
    private static EntityId Army(int i) => new($"army:crisis/a{i}");
    private static EntityId Court(int i) => new($"court:crisis/c{i}");
    private static EntityId Office(int i) => new($"office:crisis/first{i}");
    private static EntityId Bloc(int i) => new($"subfaction:crisis/b{i}");
    private static EntityId Source(int i, CrisisAction action) => new($"command:crisis/plan/{i}/{(int)action}");
    private static EntityId Organizer(int i, CrisisKind kind) => kind == CrisisKind.Defection ? Commander(i) : BlocLeader(i);
    internal static EntityId Id(int i, CrisisKind kind = CrisisKind.Defection) =>
        CrisisSystem.CrisisId(Organizer(i, kind), Source(i, Organize));

    internal static CampaignSimulation Start(CrisisKind kind = CrisisKind.Defection, int count = 1,
        int peoplePerFaction = 6, bool continuity = false, int? child = null, bool foreignCoup = false)
    {
        var snapshot = Create(Factions, peoplePerFaction, child).World.CaptureSnapshot();
        var posts = foreignCoup ? new[] { 0, 10 } : Enumerable.Range(0, count).ToArray();
        var name = new EntityId("loc:crisis/gate");
        var culture = new EntityId("culture:crisis/local");
        EntityId RegionId(int i) => new($"region:crisis/r{i}");
        EntityId DistrictId(int i) => new($"district:crisis/d{i}");
        EntityId LocalityId(int i) => new($"locality:crisis/l{i}");
        MapPoint Point(int i) => new(100 * i, 0, 0);
        var graph = new GeographicGraphDefinition(
            posts.Select(i => new Region(RegionId(i), name, name, 100, culture, Point(i))).ToArray(),
            posts.Select(i => new District(DistrictId(i), RegionId(i), name, name, 100, culture, Point(i))).ToArray(),
            posts.Select(i => new Locality(LocalityId(i), DistrictId(i), name, name, 100,
                culture, TerrainType.Plains, Point(i))).ToArray(),
            posts.Select(i => new RouteStop(Stop(i), LocalityId(i), name, RouteStopType.Gate,
                TerrainType.Plains, Point(i), [BattleFrontType.Gate])).ToArray(), []);
        var map = GeographicWorldSnapshot.Empty with
        {
            Graph = graph,
            Locations = posts.Select(i => new LocationState(Stop(i), Faction(i), Gatekeeper(i), 500,
                [], false, [], 100, 0)).ToArray(),
            Armies = posts.Select(i => new ArmyGeographicState(Army(i), Faction(i), Stop(i), null, null, null,
                0, [], null, TransportMode.Foot, MovementStance.Normal, MovementFallback.Wait, 50, 3_000, 1_000, 0)).ToArray(),
        };
        var politics = snapshot.Politics;
        if (kind != CrisisKind.Defection)
        {
            var memberships = posts.SelectMany(i => new[] { (BlocLeader(i), Bloc(i)), (Steward(i), Bloc(i)) })
                .ToDictionary(m => m.Item1, m => m.Item2);
            politics = politics with
            {
                Subfactions = posts.Select(i => new SubfactionState(1, Bloc(i), name, Faction(i), BlocLeader(i))).ToArray(),
                Memberships = politics.Memberships.Select(m => memberships.TryGetValue(m.CharacterId, out var bloc)
                    ? m with { SubfactionId = bloc } : m).ToArray(),
            };
        }
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Geography = map,
            Politics = politics,
            SubfactionGovernance = new(1, posts.Select(i => new FactionBudget(1, Faction(i), 100)).ToArray(), []),
            Courts = new(1, posts.Select(i => CourtState.Create(new(1, Court(i), Faction(i), name,
                Office(i), new($"office:crisis/second{i}")))).ToArray()),
            Crises = new(1, posts.Select(i => new GarrisonMandate(1, Army(i), Faction(i), Commander(i), Stop(i))).ToArray(), []),
            CharacterSuccessions = continuity ? snapshot.CharacterSuccessions with
            {
                CampaignContinuity = new(CharacterSuccessionContractVersions.CampaignContinuity,
                    PlayerCampaignContinuityStatus.Active, Person(0), new(190, 12, 31), 0,
                    new("command:crisis/initial"), new("event:crisis/initial")),
            } : snapshot.CharacterSuccessions,
        }));
        SubmitAll(sim, posts.Select(i => CampaignCommand.Create(new($"command:crisis/nominate/{i}"), Person(i),
            sim.World.Calendar.Date, new CourtDecisionCommandPayload(Court(i), CourtAction.Nominate, 0, Office(i), Witness(i)))));
        SubmitAll(sim, posts.Select(i => CampaignCommand.Create(new($"command:crisis/accept/{i}"), Witness(i),
            sim.World.Calendar.Date, new CourtDecisionCommandPayload(Court(i), CourtAction.Accept, 1))));
        if (kind == CrisisKind.Rebellion)
        {
            void Govern(EntityId actor, SubfactionAction action, int revision, int amount = 0, EntityId? target = null) =>
                SubmitAll(sim, [CampaignCommand.Create(new($"command:crisis/budget/{revision}"), actor, sim.World.Calendar.Date,
                    new SubfactionDecisionCommandPayload(Bloc(0), action, revision, amount, target))]);
            Govern(Person(0), SubfactionAction.Allocate, 0, 50);
            Govern(BlocLeader(0), SubfactionAction.NominateSteward, 1, target: Steward(0));
            Govern(Steward(0), SubfactionAction.AcceptSteward, 2);
        }
        return sim;
    }

    internal static CampaignCommand CrisisOrder(CampaignSimulation sim, CrisisAction action, int i,
        CrisisKind kind = CrisisKind.Defection)
    {
        var id = Id(i, kind);
        var actor = action switch
        {
            PledgeTroops => Commander(i),
            OpenGate or Denounce => Gatekeeper(i),
            Attest => Witness(i),
            CommitFunds => Steward(i),
            Admit or Recognize => Recipient(i),
            _ => Organizer(i, kind),
        };
        var plan = action == Organize ? new CrisisPlan(1, kind, Army(i), Witness(i),
            kind == CrisisKind.Defection ? null : Bloc(i), kind == CrisisKind.Coup ? null : Faction(i + 10)) : null;
        long revision = sim.World.Crises.GetCrisis(id)?.Revision ?? 0;
        return CampaignCommand.Create(Source(i, action), actor, sim.World.Calendar.Date,
            new CrisisCommandPayload(action, id, revision, plan));
    }

    internal static void Act(CampaignSimulation sim, CrisisAction action, CrisisKind kind = CrisisKind.Defection, int index = 0) =>
        SubmitAll(sim, [CrisisOrder(sim, action, index, kind)]);

    internal static void SubmitAll(CampaignSimulation sim, IEnumerable<CampaignCommand> orders)
    {
        foreach (var order in orders)
        {
            var check = sim.Submit(order);
            Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(i => i.Message)));
        }
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
    }
}
