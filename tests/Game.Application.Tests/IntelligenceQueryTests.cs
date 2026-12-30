using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.IntelligenceExample;
using static Simulation.Core.SpyAction;

namespace Game.Application.Tests;

public sealed class IntelligenceQueryTests
{
    [Fact]
    public void HandlerReadsOnlyDeliveredClaimsAndConfidenceAgesFromObservationAcrossDeliveryDelay()
    {
        var sim = Start(production: 300);
        var handler = new IntelligenceQuery(sim.World, Person(0));
        var field = new IntelligenceQuery(sim.World, Person(3));
        Act(sim, Recruit);
        var offer = handler.Read(Mission(0))!;
        Assert.Equal(SpyStatus.Offered, offer.Status);
        Assert.Equal(Person(3), offer.Assignment!.AgentId);
        Assert.Equal(SpyCover.Courier, offer.Assignment.Cover);
        Assert.Null(handler.Read(default));
        Assert.Null(new IntelligenceQuery(sim.World).Read(Mission(0)));
        Assert.Null(new IntelligenceQuery(sim.World, Person(1)).Read(Mission(0)));
        Assert.Null(new IntelligenceQuery(sim.World, Person(2)).Read(Mission(0)));
        Assert.Null(new IntelligenceQuery(sim.World, Person(6)).Read(Mission(0)));
        Act(sim, Accept);
        var accepted = handler.Read(Mission(0))!;
        var observed = sim.World.Calendar.Date;
        Act(sim, ObserveStores);
        Assert.Equal(accepted, handler.Read(Mission(0)));
        var observer = field.Read(Mission(0))!;
        var pending = observer.Agent!.Pending!;
        Assert.Equal(observed, pending.ObservedOn);
        Assert.Null(pending.DeliveredOn);
        Assert.Equal(1, pending.AccessAtObservation);
        Assert.True(observer.Agent.Suspicion > 0);
        Assert.Null(observer.Delivered);
        Assert.DoesNotContain("origin", Encode(observer));
        sim.ResolveTurn();
        var delivered = sim.World.Calendar.Date;
        Act(sim, Send);
        var sent = handler.Read(Mission(0))!;
        Assert.Same(sent, handler.Read(Mission(0)));
        Assert.Null(sent.Agent);
        Assert.Null(sent.Contact);
        Assert.Null(sent.Lead);
        Assert.Null(field.Read(Mission(0))!.Agent!.Pending);
        var report = sent.Delivered!;
        Assert.Equal(1, report.ContractVersion);
        Assert.Equal(IntelligenceTopic.Stores, report.Topic);
        Assert.Equal(pending.Claim, report.Claim);
        Assert.Equal(pending.InitialConfidence, report.InitialConfidence);
        Assert.Equal(observed, report.ObservedOn);
        Assert.Equal(delivered, report.DeliveredOn);
        Assert.Equal(10, report.AgeDays);
        Assert.Equal(Math.Max(0, report.InitialConfidence - 20), report.Confidence);
        var balance = sim.World.Geography.Locations.Single().Stores;
        sim.ResolveTurn();
        Assert.True(sim.World.Geography.Locations.Single().Stores > balance);
        var later = handler.Read(Mission(0))!.Delivered!;
        Assert.Equal(report with
        {
            AgeDays = 14,
            Confidence = Math.Max(0, report.InitialConfidence - 28),
        }, later);
        Assert.Equal(report, sent.Delivered);

        for (int i = 0; i < 12; i++) sim.ResolveTurn();
        var archived = handler.Read(Mission(0))!;
        Assert.Equal(SpyStatus.Expired, archived.Status);
        Assert.Equal(0, archived.Delivered!.Confidence);
        Assert.Equal(report.Claim, archived.Delivered.Claim);
    }

    [Fact]
    public void DisclosedLeadsAndInvitationsAreDiscoverableWithoutListingHiddenOperations()
    {
        var sim = Start();
        var leader = new IntelligenceQuery(sim.World, Person(0));
        var target = new IntelligenceQuery(sim.World, Person(1));
        var local = new IntelligenceQuery(sim.World, Person(4));
        var agent = new IntelligenceQuery(sim.World, Person(3));
        foreach (var action in new[] { Recruit, Accept })
        {
            Assert.True(sim.Submit(FieldOrder(sim, action, 1, 6)).IsValid);
            Assert.True(sim.Submit(FieldOrder(sim, action)).IsValid);
            Assert.All(sim.ResolveTurn(), e => Assert.IsType<EspionageResolvedEventPayload>(e.Payload));
        }
        Assert.Empty(target.ReadKnown());
        Assert.Empty(local.ReadKnown());
        Assert.Equal(new[] { Mission(0), Mission(1) }.Order(), leader.ReadKnown().Select(v => v.MissionId));
        Assert.Equal(Mission(0), Assert.Single(agent.ReadKnown()).MissionId);
        Act(sim, Invite);
        Assert.Equal(Mission(0), Assert.Single(local.ReadKnown()).MissionId);
        Assert.Empty(target.ReadKnown());
        Assert.True(sim.Submit(FieldOrder(sim, OfferDouble, 1, 6)).IsValid);
        sim.ResolveTurn();
        Assert.Equal(Mission(1), Assert.Single(target.ReadKnown()).MissionId);
        Assert.Equal(Mission(0), Assert.Single(local.ReadKnown()).MissionId);
        Assert.Empty(new IntelligenceQuery(sim.World, Person(2)).ReadKnown());
        Assert.Empty(new IntelligenceQuery(sim.World).ReadKnown());
    }

    [Fact]
    public void DoubleAgencyAndFabricationRemainSecretEvenWhenHandlerInspectsRevisions()
    {
        var sim = Start();
        var handler = new IntelligenceQuery(sim.World, Person(0));
        var defender = new IntelligenceQuery(sim.World, Person(1));
        var agent = new IntelligenceQuery(sim.World, Person(3));
        Act(sim, Recruit);
        Act(sim, Accept);
        var before = handler.Read(Mission(0))!;
        Assert.Null(defender.Read(Mission(0)));
        Act(sim, OfferDouble);
        Assert.Equal(before, handler.Read(Mission(0)));
        var approached = defender.Read(Mission(0))!;
        Assert.Equal(SpyAllegiance.ApproachedTarget, approached.Lead!.Allegiance);
        Assert.Equal(1, approached.Revision);
        Assert.Null(approached.Agent);
        Assert.Null(approached.Assignment);
        Act(sim, AcceptDouble);
        Assert.Equal(before, handler.Read(Mission(0)));
        Assert.Equal(SpyAllegiance.Double, agent.Read(Mission(0))!.Agent!.Allegiance);
        var protectedAgent = defender.Read(Mission(0))!;
        Assert.Equal(SpyAllegiance.Double, protectedAgent.Lead!.Allegiance);
        Assert.Null(protectedAgent.Revision);
        Act(sim, ObserveStores);
        Assert.Equal(before, handler.Read(Mission(0)));
        Act(sim, Send);
        var mission = sim.World.Espionage.GetMission(Mission(0))!;
        var actual = mission.Delivered!.Observation;
        Assert.Equal(ReportOrigin.Fabricated, actual.Origin);
        var sent = handler.Read(Mission(0))!;
        Assert.Equal(actual.Claim, sent.Delivered!.Claim);
        Assert.Equal(mission.HandlerRevision, sent.Revision);
        Assert.NotEqual(mission.Revision, sent.Revision);
        Assert.Equal(protectedAgent, defender.Read(Mission(0)));
        Assert.Null(protectedAgent.Delivered);
        Assert.Null(new IntelligenceQuery(sim.World, Person(4)).Read(Mission(0)));
        var encoded = Encode(sent);
        foreach (var hidden in new[] { "origin", "loyalty", "suspicion", "allegiance", "colluding", "contactId",
            "command:", "event:", "reading", "serviceRevision", "evidence" })
            Assert.DoesNotContain(hidden, encoded);
    }

    [Fact]
    public void AConcealedApproachCannotBeProbedThroughAHandlersRecall()
    {
        var sim = Start();
        var handler = new IntelligenceQuery(sim.World, Person(0));
        Act(sim, Recruit);
        Act(sim, Accept);
        long visibleRevision = handler.Read(Mission(0))!.Revision!.Value;
        Act(sim, OfferDouble);
        Act(sim, AcceptDouble);
        var recall = CampaignCommand.Create(new("command:intel/recall"), Person(0), sim.World.Calendar.Date,
            new EspionageCommandPayload(Recall, Mission(0), visibleRevision));
        Assert.True(sim.Submit(recall).IsValid);
        Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var closed = handler.Read(Mission(0))!;
        Assert.Equal(SpyStatus.Recalled, closed.Status);
        Assert.Equal(visibleRevision + 1, closed.Revision);
        Assert.Null(closed.Lead);
        Assert.Null(closed.Agent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AContactKnowsOnlyTheirInvitationAndDecision(bool join)
    {
        var sim = Start();
        Act(sim, Recruit);
        Act(sim, Accept);
        var handler = new IntelligenceQuery(sim.World, Person(0));
        var contact = new IntelligenceQuery(sim.World, Person(4));
        var defender = new IntelligenceQuery(sim.World, Person(1));
        Assert.Null(contact.Read(Mission(0)));
        var original = handler.Read(Mission(0));
        Act(sim, Invite);
        Assert.Equal(original, handler.Read(Mission(0)));
        var invitation = contact.Read(Mission(0))!;
        Assert.False(invitation.Contact!.Colluding);
        Assert.Equal(Stop, invitation.Contact.StopId);
        Assert.Equal(1, invitation.Revision);
        Assert.Null(invitation.Agent);
        Assert.Null(invitation.Assignment);
        Assert.Null(invitation.Lead);
        Assert.Null(invitation.Delivered);
        Assert.Null(defender.Read(Mission(0)));
        Act(sim, ObserveStores);
        Assert.Equal(invitation, contact.Read(Mission(0)));
        Act(sim, join ? Join : Denounce);
        if (join)
        {
            var agreed = contact.Read(Mission(0))!;
            Assert.True(agreed.Contact!.Colluding);
            Assert.Null(agreed.Revision);
            Assert.Equal(original, handler.Read(Mission(0)));
            Assert.Null(defender.Read(Mission(0)));
            var field = new IntelligenceQuery(sim.World, Person(3)).Read(Mission(0))!.Agent!;
            Assert.Equal(Person(4), field.ContactId);
            Assert.Equal(2, field.Access);
        }
        else
        {
            Assert.Null(contact.Read(Mission(0)));
            var exposed = defender.Read(Mission(0))!;
            Assert.Equal(SpyStatus.Exposed, exposed.Status);
            Assert.Equal(Person(3), exposed.Lead!.AgentId);
            Assert.Null(exposed.Lead.Allegiance);
            Assert.Null(exposed.Agent);
            Assert.Null(exposed.Delivered);
        }
    }

    [Fact]
    public void ClerkDismissalClosesAnUnsentReportWithoutDisclosingTheServiceRecord()
    {
        var sim = Start();
        void Service(int actor, PoliticalServiceAction action, long revision)
        {
            var command = CampaignCommand.Create(new($"command:intel/service/{revision}"),
                Person(actor), sim.World.Calendar.Date, new PoliticalServiceCommandPayload(
                    Faction(1), Person(3), action, revision));
            Assert.True(sim.Submit(command).IsValid);
            Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        }

        Service(1, PoliticalServiceAction.Offer, 0);
        Service(3, PoliticalServiceAction.Accept, 1);
        var clerk = new SpyAssignment(1, Faction(0), Faction(1), Person(3), Stop, SpyCover.Clerk);
        var order = CampaignCommand.Create(RecruitOrderId(0), Person(0), sim.World.Calendar.Date,
            new EspionageCommandPayload(Recruit, Mission(0), 0, clerk));
        Assert.True(sim.Submit(order).IsValid);
        Assert.Single(sim.ResolveTurn());
        Act(sim, Accept);
        Act(sim, ObserveReserve);
        var handler = new IntelligenceQuery(sim.World, Person(0));
        var agent = new IntelligenceQuery(sim.World, Person(3));
        var open = handler.Read(Mission(0))!;
        var field = agent.Read(Mission(0))!.Agent!;
        Assert.Equal(IntelligenceTopic.Reserve, field.Pending!.Topic);
        Assert.Equal(2, field.Pending.AccessAtObservation);
        Assert.Null(open.Delivered);
        Service(1, PoliticalServiceAction.Dismiss, 2);
        var after = handler.Read(Mission(0))!;
        Assert.Equal(SpyStatus.Cancelled, after.Status);
        Assert.Null(after.Delivered);
        Assert.DoesNotContain("serviceRevision", Encode(after));
        Assert.DoesNotContain("endReason", Encode(after));
        Assert.Null(agent.Read(Mission(0))!.Agent!.Pending);
        Assert.False(sim.World.Espionage.HasLiveCover(Mission(0)));
    }

    [Fact]
    public void RulerCanInspectOwnWatchWithoutLearningWhichMissionsExist()
    {
        var sim = Start();
        var ruler = new IntelligenceQuery(sim.World, Person(1));
        var blank = ruler.ReadWatch(Stop)!;
        Assert.False(blank.Active);
        Assert.Equal(0, blank.Revision);
        Act(sim, Recruit);
        Act(sim, Accept);
        Assert.Equal(blank, ruler.ReadWatch(Stop));
        Act(sim, Sweep);
        var watch = ruler.ReadWatch(Stop)!;
        Assert.True(watch.Active);
        Assert.Equal(watch.StartedOn!.Value.AddDays(EspionageSystem.WatchDays), watch.Until);
        Assert.Null(ruler.Read(Mission(0)));
        Assert.Null(new IntelligenceQuery(sim.World, Person(0)).ReadWatch(Stop));
        Assert.Null(new IntelligenceQuery(sim.World, Person(3)).ReadWatch(Stop));
        Assert.Null(new IntelligenceQuery(sim.World, Person(4)).ReadWatch(Stop));
        sim.ResolveTurn();
        var ended = ruler.ReadWatch(Stop)!;
        Assert.False(ended.Active);
        Assert.Equal(watch.Revision, ended.Revision);
        Assert.True(sim.Submit(CampaignCommand.Create(new("command:intel/transfer"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new ChangeControlCommandPayload(Stop, Faction(2), null, 500, [], false))).IsValid);
        sim.ResolveTurn();
        Assert.Null(ruler.ReadWatch(Stop));
        Assert.Equal(0, new IntelligenceQuery(sim.World, Person(2)).ReadWatch(Stop)!.Revision);
    }

    [Theory]
    [InlineData("captured")]
    [InlineData("incapacitated")]
    [InlineData("dead")]
    public void AvailabilityIsRecheckedBeforeServingACachedBrief(string reason)
    {
        var sim = Start();
        Act(sim, Recruit);
        Act(sim, Accept);
        var agent = new IntelligenceQuery(sim.World, Person(3));
        Assert.NotNull(agent.Read(Mission(0)));
        var initial = CharacterConditionState.Default;
        ICharacterConditionAction action = reason switch
        {
            "captured" => new EnterCharacterCustodyAction(Person(3), initial, CharacterCustodyStatus.Captive, Person(1)),
            "incapacitated" => new IncapacitateCharacterAction(Person(3), initial),
            _ => new ResolveCharacterDeathAction(Person(3), initial),
        };
        Condition(sim, action);
        Assert.Null(agent.Read(Mission(0)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(null)]
    public void SuccessionReevaluatesTheActualObserversRoleAndNeverRestoresEndedControl(int? child)
    {
        var snapshot = Start(child: child).World.CaptureSnapshot();
        var continuity = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
            PlayerCampaignContinuityStatus.Active, Person(0), new(190, 12, 31), 0,
            new("command:intel/initial"), new("event:intel/initial"));
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            CharacterSuccessions = snapshot.CharacterSuccessions with { CampaignContinuity = continuity },
        }));
        Act(sim, Recruit);
        Act(sim, Accept);
        var query = new IntelligenceQuery(sim.World, Person(3));
        var handler = query.Read(Mission(0))!;
        Assert.Equal(Person(0), handler.ControlledCharacterId);
        Assert.Null(handler.Agent);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, [CharacterCustodyStatus.Free]),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        var after = sim.World.CharacterSuccessions.CampaignContinuity!;
        Assert.Equal(child.HasValue ? PlayerCampaignContinuityStatus.Active : PlayerCampaignContinuityStatus.Ended, after.Status);
        if (child == 3)
        {
            var field = query.Read(Mission(0))!;
            Assert.Equal(Person(3), field.ControlledCharacterId);
            Assert.NotNull(field.Agent);
        }
        else Assert.Null(query.Read(Mission(0)));
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action)
    {
        var order = CampaignCommand.Create(new("command:intel/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action));
        Assert.True(sim.Submit(order).IsValid);
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
    }

    private static string Encode(IntelligenceView view) => JsonSerializer.Serialize(view, SimulationJson.CreateOptions());
}

internal static class IntelligenceExample
{
    internal static readonly EntityId Stop = new("stop:intel/depot");
    internal static EntityId RecruitOrderId(int i) => new($"command:intel/m{i}/recruit");
    internal static EntityId Mission(int i) => EspionageSystem.MissionId(Faction(0), RecruitOrderId(i));

    internal static CampaignSimulation Start(int factions = 3, int peoplePerFaction = 3, int? child = null, long production = 0)
    {
        var snapshot = Create(factions, peoplePerFaction, child).World.CaptureSnapshot();
        var name = new EntityId("loc:intel/depot");
        var region = new EntityId("region:intel/river");
        var district = new EntityId("district:intel/ford");
        var locality = new EntityId("locality:intel/camp");
        var culture = new EntityId("culture:intel/local");
        var point = new MapPoint(0, 0, 0);
        var graph = new GeographicGraphDefinition(
            [new(region, name, name, 100, culture, point)],
            [new(district, region, name, name, 100, culture, point)],
            [new(locality, district, name, name, 100, culture, TerrainType.Plains, point)],
            [new(Stop, locality, name, RouteStopType.Depot, TerrainType.Plains, point, [BattleFrontType.Field])], []);
        return new(WorldState.Restore(snapshot with
        {
            Geography = GeographicWorldSnapshot.Empty with
            {
                Graph = graph,
                Locations = [new(Stop, Faction(1), null, 500, [], false, [], 0, production)],
            },
            Entities = SyntheticSimulation.CreateWorld(1, 42).Entities,
        }));
    }

    internal static CampaignCommand FieldOrder(CampaignSimulation sim, SpyAction action, int mission = 0, int agent = 3)
    {
        var id = Mission(mission);
        var actor = action switch
        {
            Recruit => Person(0),
            AcceptDouble or Expose or Sweep => Person(1),
            Join or Denounce => Person(4),
            _ => Person(agent),
        };
        var revision = sim.World.Espionage.GetMission(id)?.RevisionFor(action) ?? 0;
        var terms = action == Recruit ? new SpyAssignment(1, Faction(0), Faction(1), Person(agent), Stop, SpyCover.Courier) : null;
        var request = new EspionageCommandPayload(action, action == Sweep ? Stop : id, action == Sweep ? 0 : revision,
            terms, action == Invite ? Person(4) : null);
        var source = action == Recruit ? RecruitOrderId(mission) : new EntityId($"command:intel/m{mission}/{(int)action}/{revision}");
        return CampaignCommand.Create(source, actor,
            sim.World.Calendar.Date, request);
    }

    internal static void Act(CampaignSimulation sim, SpyAction action)
    {
        var order = FieldOrder(sim, action);
        var validation = sim.Submit(order);
        Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        Assert.IsType<EspionageResolvedEventPayload>(item.Payload);
    }
}
