using static Simulation.Core.SpyAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;
using People = Simulation.Core.Tests.SubfactionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EspionageDecisionTests
{
    private static readonly EntityId RecruitOrderId = new("command:test/spy/pass");
    internal static readonly EntityId MissionId = EspionageSystem.MissionId(Pact.A, RecruitOrderId);
    internal static readonly EntityId Handler = People.Ruler;
    internal static readonly EntityId Defender = People.Leader;
    internal static readonly EntityId Agent = People.Steward;
    internal static readonly EntityId Contact = People.RightSteward;

    internal static SpyAssignment Assignment(SpyCover cover = SpyCover.Courier) =>
        new(1, Pact.A, Pact.B, Agent, Map.C, cover);

    internal static SpyMission Mission(CampaignSimulation sim) => sim.World.Espionage.GetMission(MissionId)!;

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, SpyAction action,
        SpyAssignment? assignment = null, EntityId? contact = null, int priority = 0)
    {
        var mission = sim.World.Espionage.GetMission(MissionId);
        var revision = action switch
        {
            Recruit => 0,
            Sweep => sim.World.Espionage.GetWatch(Pact.B, Map.C)?.Revision ?? 0,
            _ => mission?.RevisionFor(action) ?? 0,
        };
        if (action == Recruit) assignment ??= Assignment();
        var request = new EspionageCommandPayload(action, action == Sweep ? Map.C : MissionId, revision, assignment, contact);
        var source = action == Recruit ? RecruitOrderId
            : new EntityId($"command:test/spy/{(int)action}/{revision}/{sim.World.Calendar.TurnIndex}");
        return CampaignCommand.Create(source,
            actor, sim.World.Calendar.Date, request, priority: priority);
    }

    internal static EspionageResolvedEventPayload Decide(CampaignSimulation sim, EntityId actor, SpyAction action,
        SpyAssignment? assignment = null, EntityId? contact = null, int priority = 0)
    {
        var order = Order(sim, actor, action, assignment, contact, priority);
        Pact.Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        Assert.Equal(EspionageSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        var payload = Assert.IsType<EspionageResolvedEventPayload>(item.Payload);
        Assert.Equal(actor, payload.Decision.ActorId);
        Assert.Equal(order.Payload, payload.Decision.Request);
        return payload;
    }

    internal static CampaignSimulation Active()
    {
        var sim = Pact.Create();
        Decide(sim, Handler, Recruit);
        Decide(sim, Agent, Accept);
        return sim;
    }

    [Fact]
    public void RecruitmentRequiresDistinctRealPeopleMatchingAffiliationsAndAnEnemyStation()
    {
        var sim = Pact.Create();
        var original = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var valid = Order(sim, Handler, Recruit);
        var a = Assignment();
        SpyAssignment[] bad = [
            a with { ContractVersion = 2 }, a with { AgentId = Handler }, a with { AgentId = Defender },
            a with { AgentId = Contact }, a with { AgentId = People.Outsider }, a with { AgentId = new("character:missing") },
            a with { SponsorId = Pact.B }, a with { TargetId = Pact.A }, a with { TargetId = Pact.C },
            a with { StopId = Map.A }, a with { StopId = new("stop:test/missing") }, a with { Cover = (SpyCover)99 },
        ];
        foreach (var assignment in bad)
            Assert.False(sim.Submit(Order(sim, Handler, Recruit, assignment)).IsValid);
        Assert.False(sim.Submit(valid with { IssuingActor = Agent }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = new EspionageCommandPayload(Recruit, Pact.Id, 0, a) }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = new EspionageCommandPayload(Recruit, MissionId, 0) }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = new EspionageCommandPayload(Recruit, MissionId, 0, a, Contact) }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.EspionageReview }).IsValid);
        Assert.False(sim.Submit(valid with { CommandId = EspionageSystem.ReviewId(valid.IssuedDate, MissionId) }).IsValid);
        Assert.False(sim.Submit(Order(sim, EspionageSystem.ReviewActor, Review)).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(original, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void RecruitmentCannotForceConsentOrReuseARejectedMission()
    {
        var sim = Pact.Create();
        var offer = Decide(sim, Handler, Recruit).Mission!;
        Assert.Equal(SpyStatus.Offered, offer.Status);
        Assert.False(sim.Submit(Order(sim, Handler, Accept)).IsValid);
        Assert.False(sim.Submit(Order(sim, People.Outsider, Decline)).IsValid);
        Assert.False(sim.Submit(Order(sim, Agent, ObserveStores)).IsValid);
        Assert.Equal(SpyStatus.Declined, Decide(sim, Agent, Decline).Mission!.Status);
        Assert.False(sim.Submit(Order(sim, Handler, Recruit)).IsValid);
        Assert.False(sim.Submit(Order(sim, Agent, Accept)).IsValid);
        Assert.Equal(Pact.A, sim.World.Politics.GetMembership(Agent)!.FactionId);
        Assert.Empty(sim.World.Politics.GetCurrentServices(Agent));
    }

    private static readonly EntityId RivalSource = new("command:test/rival/recruit");
    private static readonly EntityId Rival = EspionageSystem.MissionId(Pact.B, RivalSource);

    private static CampaignCommand RivalOrder(CampaignSimulation sim, SpyAction action)
    {
        var a = new SpyAssignment(1, Pact.B, Pact.A, Contact, Map.A, SpyCover.Courier);
        var mission = sim.World.Espionage.GetMission(Rival);
        return CampaignCommand.Create(action == Recruit ? RivalSource : new($"command:test/rival/{(int)action}"),
            action == Recruit ? Defender : Contact, sim.World.Calendar.Date,
            new EspionageCommandPayload(action, Rival, mission?.RevisionFor(action) ?? 0, action == Recruit ? a : null));
    }

    private static void RunRival(CampaignSimulation sim, SpyAction action)
    {
        Pact.Submit(sim, RivalOrder(sim, action));
        Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
    }

    [Fact]
    public void AForeignRulerCannotUseRecruitmentToDistinguishAnOccupiedIdFromAnUnusedOne()
    {
        var sim = Active();
        var rival = RivalOrder(sim, Recruit);
        var r = (EspionageCommandPayload)rival.Payload;
        var existing = sim.Submit(rival with { Payload = r with { SubjectId = MissionId } });
        var unused = sim.Submit(rival with { Payload = r with
        {
            SubjectId = EspionageSystem.MissionId(Pact.A, new("command:test/unknown")),
        } });
        Assert.False(existing.IsValid);
        Assert.Equal(existing.Issues.ToArray(), unused.Issues.ToArray());
        Assert.NotEqual(Rival, EspionageSystem.MissionId(Pact.A, RivalSource));
        RunRival(sim, Recruit);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInvitationNeitherRevealsNorReservesTheContactsOtherAssignment(bool inviteFirst)
    {
        var sim = Active();
        if (inviteFirst) Decide(sim, Agent, Invite, contact: Contact);
        RunRival(sim, Recruit);
        RunRival(sim, Accept);
        if (!inviteFirst) Decide(sim, Agent, Invite, contact: Contact);
        Assert.False(sim.Submit(Order(sim, Contact, Join)).IsValid);
        Assert.Equal(SpyStatus.Active, sim.World.Espionage.GetMission(Rival)!.Status);
        RunRival(sim, Quit);
        Assert.True(Decide(sim, Contact, Join).Mission!.Colluding);
        Assert.True(WorldState.Restore(sim.World.CaptureSnapshot()).Espionage.GetMission(MissionId)!.Colluding);
    }

    [Fact]
    public void DecliningAnOfferCannotReleaseAnAcceptedCommitmentToSomeoneElse()
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        RunRival(sim, Recruit);
        Decide(sim, Contact, Join);
        Assert.False(sim.Submit(RivalOrder(sim, Accept)).IsValid);
        RunRival(sim, Decline);
        Assert.True(Mission(sim).Colluding);
        var another = new EntityId("command:test/new-rival");
        var order = RivalOrder(sim, Recruit);
        var id = EspionageSystem.MissionId(Pact.B, another);
        Pact.Submit(sim, order with
        {
            CommandId = another,
            Payload = ((EspionageCommandPayload)order.Payload) with { ExpectedRevision = 0, SubjectId = id },
        });
        Assert.Single(sim.ResolveTurn());
        var accept = CampaignCommand.Create(new("command:test/other-duty"), Contact, sim.World.Calendar.Date,
            new EspionageCommandPayload(Accept, id, 1));
        Assert.False(sim.Submit(accept).IsValid);
        Decide(sim, Handler, Recall);
        Pact.Submit(sim, accept with { IssuedDate = sim.World.Calendar.Date });
        Assert.Equal(SpyStatus.Active, Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload).Mission!.Status);
    }

    [Fact]
    public void QuittingReleasesTheAgentForAFreshAssignmentWithoutReusingTheOldIdentity()
    {
        var sim = Active();
        var next = EspionageSystem.MissionId(Pact.A, new("command:test/other-post"));
        var offer = Order(sim, Handler, Recruit) with
        {
            CommandId = new("command:test/other-post"),
            Payload = new EspionageCommandPayload(Recruit, next, 0, Assignment() with { StopId = Map.D }),
        };
        Assert.False(sim.Submit(offer).IsValid);
        Assert.False(sim.Submit(Order(sim, Handler, Quit)).IsValid);
        Assert.Equal(SpyStatus.Withdrawn, Decide(sim, Agent, Quit).Mission!.Status);
        Assert.False(sim.Submit(Order(sim, Handler, Recruit)).IsValid);
        Pact.Submit(sim, offer with { IssuedDate = sim.World.Calendar.Date });
        Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(SpyStatus.Withdrawn, Mission(sim).Status);
        Assert.Equal(SpyStatus.Offered, sim.World.Espionage.GetMission(next)!.Status);
    }

    [Fact]
    public void CompetingFieldOrdersCancelTheStaleOneAndRecallUsesOnlyTheHandlersVisibleRevision()
    {
        var sim = Active();
        var visible = Mission(sim).HandlerRevision;
        var invite = Order(sim, Agent, Invite, contact: Contact);
        var observation = Order(sim, Agent, ObserveStores, priority: -1);
        Pact.Submit(sim, invite);
        Pact.Submit(sim, observation);
        var changes = sim.ResolveTurn();
        Assert.Equal(observation.CommandId, changes[0].CausalId);
        Assert.Equal(invite.CommandId, changes[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(changes[1].Payload);
        Assert.Null(Mission(sim).ContactId);
        Assert.NotNull(Mission(sim).Pending);
        Assert.Equal(visible, Mission(sim).HandlerRevision);
        Assert.False(sim.Submit(Order(sim, Defender, Recall)).IsValid);
        Assert.Equal(SpyStatus.Recalled, Decide(sim, Handler, Recall).Mission!.Status);
        Assert.False(sim.Submit(Order(sim, Agent, Send)).IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReviewExpiresEachOpenStageExactlyOnce(bool accept)
    {
        var sim = Pact.Create();
        var start = sim.World.Calendar.Date;
        Decide(sim, Handler, Recruit);
        if (accept)
        {
            start = sim.World.Calendar.Date;
            Decide(sim, Agent, Accept);
        }
        var expiry = start.AddDays(accept ? EspionageSystem.AssignmentDays : EspionageSystem.OfferDays);
        Assert.Equal(expiry, Mission(sim).ExpiresOn);
        List<CampaignEvent> events = [];
        while (sim.World.Calendar.Date.CompareTo(expiry) <= 0) events.AddRange(sim.ResolveTurn());
        var closure = Assert.Single(events);
        Assert.Equal(expiry, closure.ResolutionDate);
        Assert.Equal(EspionageSystem.ReviewId(expiry, MissionId), closure.CausalId);
        Assert.Equal(ResolutionPhase.EspionageReview, closure.Phase);
        Assert.Equal(SpyStatus.Expired, Mission(sim).Status);
        Assert.Equal(SpyEndReason.Deadline, Mission(sim).EndReason);
        Assert.Empty(sim.ResolveTurn());
    }

    [Theory]
    [InlineData(AcceptDouble)]
    [InlineData(Expose)]
    [InlineData(Recall)]
    [InlineData(Join)]
    public void BlindOrdersCannotDistinguishAnUndisclosedOperationFromAnUnknownId(SpyAction action)
    {
        var sim = Active();
        var hidden = Order(sim, Defender, action);
        var unknown = hidden with
        {
            Payload = ((EspionageCommandPayload)hidden.Payload) with { SubjectId = new("mission:test/unknown") },
        };
        var declined = sim.Submit(hidden);
        var absent = sim.Submit(unknown);
        Assert.False(declined.IsValid);
        Assert.Equal(absent.Issues.ToArray(), declined.Issues.ToArray());
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
    }

    [Fact]
    public void ClerkCoverIsBoundToARealTenureAndReappointmentNeverReopensTheMission()
    {
        var sim = Pact.Create();
        var clerk = Assignment(SpyCover.Clerk);
        Assert.False(sim.Submit(Order(sim, Handler, Recruit, clerk)).IsValid);
        Service(sim, Defender, PoliticalServiceAction.Offer);
        Assert.False(sim.Submit(Order(sim, Handler, Recruit, clerk)).IsValid);
        Service(sim, Agent, PoliticalServiceAction.Accept);
        Decide(sim, Handler, Recruit, clerk);
        Decide(sim, Agent, Accept);
        Assert.Equal(2, Mission(sim).ServiceRevision);
        Assert.Equal(2, Mission(sim).Access);
        Assert.Equal(IntelligenceTopic.Reserve, Decide(sim, Agent, ObserveReserve).Mission!.Pending!.Topic);

        Pact.Submit(sim, Order(sim, Agent, Send));
        var events = Service(sim, Defender, PoliticalServiceAction.Dismiss);
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(events, e => e.Phase == ResolutionPhase.EspionageReview);
        Assert.Equal(SpyEndReason.CoverLost, Mission(sim).EndReason);
        Assert.Null(Mission(sim).Delivered);
        Service(sim, Defender, PoliticalServiceAction.Offer);
        Service(sim, Agent, PoliticalServiceAction.Accept);
        Assert.True(sim.World.Politics.GetService(Agent, Pact.B)!.Revision > 2);
        Assert.False(sim.World.Espionage.HasLiveCover(MissionId));
        Assert.False(sim.Submit(Order(sim, Agent, ObserveReserve)).IsValid);
    }

    internal static IReadOnlyList<CampaignEvent> Service(CampaignSimulation sim, EntityId actor, PoliticalServiceAction action)
    {
        var rev = sim.World.Politics.GetService(Agent, Pact.B)?.Revision ?? 0;
        Pact.Submit(sim, CampaignCommand.Create(new($"command:test/clerk/{rev}"), actor, sim.World.Calendar.Date,
            new PoliticalServiceCommandPayload(Pact.B, Agent, action, rev), priority: -1));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is PoliticalServiceResolvedEventPayload);
        return events;
    }

    [Theory]
    [InlineData(SpyEndReason.AuthorityLost)]
    [InlineData(SpyEndReason.AgentUnavailable)]
    [InlineData(SpyEndReason.ContactUnavailable)]
    public void ACompromisedParticipantCancelsQueuedDisruptionAndClosesTheMission(SpyEndReason reason)
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        Decide(sim, Contact, Join);
        ICharacterConditionAction condition = reason switch
        {
            SpyEndReason.AuthorityLost => new ResolveCharacterDeathAction(Handler, CharacterConditionState.Default),
            SpyEndReason.AgentUnavailable => new EnterCharacterCustodyAction(
                Agent, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Defender),
            _ => new IncapacitateCharacterAction(Contact, CharacterConditionState.Default),
        };
        Pact.Submit(sim, Order(sim, Agent, DisruptSupply));
        Pact.Submit(sim, CampaignCommand.Create(new("command:test/unavailable"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(condition), priority: -1));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(events, e => e.Phase == ResolutionPhase.EspionageReview);
        Assert.Equal(reason, Mission(sim).EndReason);
        Assert.Null(Mission(sim).BlockedUntil);
        Assert.False(sim.World.Espionage.HasLiveCover(MissionId));
        Assert.Empty(sim.ResolveTurn());
    }

    [Theory]
    [InlineData(ResolutionPhase.BackgroundCommit)]
    [InlineData(ResolutionPhase.EndOfDay)]
    public void TheLastChangeOfControlIsReviewedBeforeTheNextTurn(ResolutionPhase phase)
    {
        var sim = Active();
        var last = sim.World.Calendar.CurrentTurnDays().Last();
        var actor = sim.World.Entities.Single().Id;
        Pact.Submit(sim, CampaignCommand.Create(new("command:test/pass-lost"), actor, last,
            new ChangeControlCommandPayload(Map.C, Pact.A, null, 100, [], true), phase, int.MaxValue));
        var review = sim.ResolveTurn().Last();
        Assert.Equal(last, review.ResolutionDate);
        Assert.Equal(ResolutionPhase.EspionageReview, review.Phase);
        Assert.Equal(SpyEndReason.StationLost, Mission(sim).EndReason);
        Assert.Equal(SpyStatus.Cancelled, Mission(sim).Status);
        Assert.False(sim.Submit(Order(sim, Agent, ObserveStores)).IsValid);
        Assert.Empty(sim.ResolveTurn());
    }

    [Fact]
    public void TheAgentsOwnTrustAffectsLoyaltyAndWillingnessToSwitchSides()
    {
        static CampaignSimulation RecruitAfterTrust(EntityId subject, EntityId other)
        {
            var sim = Pact.Create();
            Pact.Submit(sim, CampaignCommand.Create(new("command:test/trust"), subject, sim.World.Calendar.Date,
                new RelationshipActionCommandPayload(other, new(0, 90, 0, 0, 0, 0, 0, 0, 0),
                    new("memory_meaning:test/trust"), 90, MemoryPublicity.Participants, 0, [])));
            Assert.IsType<RelationshipActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
            Decide(sim, Handler, Recruit);
            Decide(sim, Agent, Accept);
            return sim;
        }

        var loyal = RecruitAfterTrust(Agent, Handler);
        var reversed = RecruitAfterTrust(Handler, Agent);
        Assert.True(Mission(loyal).Loyalty > Mission(reversed).Loyalty);
        Assert.False(loyal.Submit(Order(loyal, Agent, OfferDouble)).IsValid);
        Assert.True(reversed.Submit(Order(reversed, Agent, OfferDouble)).IsValid);
    }

    [Fact]
    public void ReportsAreFrozenAtObservationAndUncertaintyIsReproducibleAcrossSeeds()
    {
        var initial = Pact.Create().World.CaptureSnapshot();
        HashSet<ReportOrigin> origins = [];
        for (ulong seed = 0; seed < 128 && origins.Count < 3; seed++)
        {
            var sim = new CampaignSimulation(WorldState.Restore(initial with { RootSeed = seed }));
            Decide(sim, Handler, Recruit);
            Decide(sim, Agent, Accept);
            var snapshot = sim.World.CaptureSnapshot();
            var replay = new CampaignSimulation(WorldState.Restore(snapshot));
            var reading = Decide(sim, Agent, ObserveStores);
            Assert.Equal(reading, Decide(replay, Agent, ObserveStores));
            var observed = reading.Mission!.Pending!;
            origins.Add(observed.Origin);
            Assert.Equal(IntelligenceTopic.Stores, observed.Topic);
            Assert.Equal(IntelligenceBand.Moderate, reading.Decision.Evidence.Reading);
            Assert.Equal(observed.Origin switch
            {
                ReportOrigin.Accurate => IntelligenceBand.Moderate,
                ReportOrigin.Partial => IntelligenceBand.Unknown,
                ReportOrigin.Mistaken => IntelligenceBand.High,
                _ => throw new InvalidOperationException("A loyal courier cannot fabricate a report."),
            }, observed.Claim);
            Assert.InRange(observed.Confidence, 0, 100);
            Assert.Null(reading.Mission.Delivered);
            Assert.Equal(snapshot.Calendar.Date, observed.ObservedOn);
            Assert.False(sim.Submit(Order(sim, Agent, ObserveStores)).IsValid);
            var sent = Decide(sim, Agent, Send).Mission!.Delivered!;
            Assert.Equal(observed, sent.Observation);
            Assert.True(sent.DeliveredOn.CompareTo(observed.ObservedOn) > 0);
            Assert.False(sim.Submit(Order(sim, Agent, Send)).IsValid);
            Assert.Equal(snapshot.RandomStreams, sim.World.CaptureSnapshot().RandomStreams);
        }
        Assert.Equal(new[] { ReportOrigin.Accurate, ReportOrigin.Partial, ReportOrigin.Mistaken }, origins.Order());
    }

    [Fact]
    public void TurncoatRequiresTheAgentsOfferAndTheTargetsOwnAcceptanceBeforeFabricating()
    {
        var sim = Active();
        var baseline = Mission(sim).HandlerRevision;
        Assert.False(sim.Submit(Order(sim, Defender, AcceptDouble)).IsValid);
        Assert.False(sim.Submit(Order(sim, Defender, OfferDouble)).IsValid);
        Decide(sim, Agent, OfferDouble);
        Assert.Equal(SpyAllegiance.ApproachedTarget, Mission(sim).Allegiance);
        Assert.False(sim.Submit(Order(sim, Handler, AcceptDouble)).IsValid);
        Decide(sim, Defender, AcceptDouble);
        Assert.Equal(SpyAllegiance.Double, Mission(sim).Allegiance);
        Assert.Equal(0, sim.World.Espionage.GetExposureCount(Pact.A, Pact.B));
        var observation = Decide(sim, Agent, ObserveStores);
        var report = observation.Mission!.Pending!;
        Assert.Equal(ReportOrigin.Fabricated, report.Origin);
        Assert.NotEqual(observation.Decision.Evidence.Reading, report.Claim);
        Assert.Equal(baseline, Mission(sim).HandlerRevision);
        var sent = Decide(sim, Agent, Send).Mission!;
        Assert.Equal(report, sent.Delivered!.Observation);
        Assert.Equal(baseline + 1, sent.HandlerRevision);
        Assert.Equal(Pact.A, sim.World.Politics.GetMembership(Agent)!.FactionId);
        Assert.Equal(0, sim.World.Espionage.GetExposureCount(Pact.A, Pact.B));
    }
}
