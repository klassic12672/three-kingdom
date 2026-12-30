using System.Text.Json;
using static Simulation.Core.Tests.CrisisDecisionTests;
using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisKind;
using Blocs = Simulation.Core.Tests.SubfactionDecisionTests;
using Council = Simulation.Core.Tests.CourtDecisionTests;
using Imperial = Simulation.Core.Tests.ImperialDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;

namespace Simulation.Core.Tests;

public sealed class CrisisConsequenceTests
{
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    [Theory]
    [InlineData(Coup)]
    [InlineData(Defection)]
    [InlineData(Rebellion)]
    public void AllSignaturesCannotOvercomeInsufficientTroops(CrisisKind kind)
    {
        var sim = Ready(kind, 10);
        var actor = Organizer(kind);
        var before = sim.World.CaptureSnapshot();
        var outcome = Decide(sim, actor, Launch);
        Assert.Equal(CrisisStatus.Failed, outcome.Result.Status);
        Assert.Equal(CrisisReason.Outmatched, outcome.Result.Reason);
        Assert.True(outcome.Aftermath!.SupportScore <= outcome.Aftermath.ResistanceScore);
        Assert.True(sim.World.Crises.GetPrestige(actor) < 0);
        Assert.Equal(outcome.Aftermath, Assert.Single(sim.World.Crises.GetMemories(actor)));
        Assert.Equal(Ruler, sim.World.Crises.GetCourtExecutive(A));
        Assert.False(sim.World.Crises.IsSeparated(Bloc));
        Assert.False(sim.Submit(Order(sim, actor, Launch)).IsValid);
        Assert.False(sim.Submit(Order(sim, Receiver, Recognize)).IsValid);
        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Encode(before.Geography), Encode(after.Geography));
        Assert.Equal(Encode(before.Politics), Encode(after.Politics));
        Assert.Equal(Encode(before.SubfactionGovernance), Encode(after.SubfactionGovernance));
        Assert.Equal(Encode(before.Courts), Encode(after.Courts));
    }

    [Fact]
    public void EqualForcesFavorTheIncumbentAndOnlyTheWitnessesOwnTrustImprovesSupport()
    {
        CrisisResolvedEventPayload Branch(EntityId subject, EntityId other)
        {
            var sim = Ready(Coup, 1_800);
            Submit(sim, CampaignCommand.Create(new("command:crisis/trust"), subject, sim.World.Calendar.Date,
                new RelationshipActionCommandPayload(other, new(0, 90, 0, 0, 0, 0, 0, 0, 0),
                    new("memory_meaning:test/trust"), 90, MemoryPublicity.Participants, 0, [])));
            Assert.IsType<RelationshipActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
            return Decide(sim, Leader, Launch);
        }

        var reverse = Branch(Leader, Witness);
        Assert.Equal(0, reverse.Decision.Contest!.WitnessTrust);
        Assert.Equal(reverse.Aftermath!.ResistanceScore, reverse.Aftermath.SupportScore);
        Assert.Equal(CrisisStatus.Failed, reverse.Result.Status);
        var backed = Branch(Witness, Leader);
        Assert.Equal(90, backed.Decision.Contest!.WitnessTrust);
        Assert.True(backed.Aftermath!.SupportScore > reverse.Aftermath.SupportScore);
        Assert.Equal(CrisisStatus.CourtSeized, backed.Result.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAcceptedImperialClaimAddsSupportOnlyAtItsNamedSeat(bool matching)
    {
        var initial = Ready(Coup, 1_600).World.CaptureSnapshot();
        var stop = matching ? Map.A : Map.B;
        var institution = ImperialInstitution.Create(Imperial.InstitutionId, Receiver, Court, Map.A, Imperial.Seal);
        ImperialInstrument appointment = new(1, Imperial.Appointment, ImperialGrantKind.TerritorialAppointment,
            new("loc:crisis/appointment"), stop);
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Imperial = new(1, institution, [appointment], []),
        }));
        Imperial.Decide(sim, Receiver, ImperialAction.Issue, appointment.InstrumentId, Leader, Witness, Steward);
        Imperial.Decide(sim, Witness, ImperialAction.Attest);
        Imperial.Decide(sim, Steward, ImperialAction.Deliver);
        Imperial.Decide(sim, Leader, ImperialAction.Comply);
        var claim = sim.World.Imperial.GetClaim(stop)!;
        Assert.Equal(Leader, claim.AppointeeId);
        Assert.Equal(Ruler, sim.World.Crises.GetCourtExecutive(A));
        Assert.Equal(Gatekeeper, sim.World.Geography.AppointeeAt(Map.A));
        var result = Decide(sim, Leader, Launch);
        Assert.Equal(matching ? claim.ClaimId : (EntityId?)null, result.Decision.Contest!.ImperialClaimId);
        Assert.Equal(matching ? CrisisStatus.CourtSeized : CrisisStatus.Failed, result.Result.Status);
        Assert.Equal(claim, sim.World.Imperial.GetClaim(stop));
        Assert.Equal(Encode(initial.Geography), Encode(sim.World.Geography.CaptureSnapshot()));
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(result.Result, restored.Crises.GetCrisis(Id(Coup)));
        if (matching)
        {
            var snapshot = sim.World.CaptureSnapshot();
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
            {
                Imperial = ImperialWorldSnapshot.Empty,
            }));
        }
    }

    [Fact]
    public void APreviousDenunciationCanTurnAMarginalRebellionIntoAFailure()
    {
        var first = Ready(Rebellion, 1_820);
        Assert.Equal(CrisisStatus.Revolt, Decide(first, Leader, Launch).Result.Status);

        var sim = Create(Coup, 1_820);
        Decide(sim, Witness, Denounce);
        Assert.True(sim.World.Crises.GetPrestige(Leader) < 0);
        Submit(sim, Opening(sim, Rebellion));
        Assert.IsType<CrisisResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);

        CrisisResolvedEventPayload Advance(EntityId actor, CrisisAction action)
        {
            var id = Id(Rebellion);
            long revision = sim.World.Crises.GetCrisis(id)!.Revision;
            Submit(sim, CampaignCommand.Create(new($"command:crisis/second/{revision}"), actor,
                sim.World.Calendar.Date, new CrisisCommandPayload(action, id, revision)));
            return Assert.IsType<CrisisResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }

        Advance(Gatekeeper, OpenGate);
        Advance(Witness, Attest);
        Advance(Commander, PledgeTroops);
        Advance(Steward, CommitFunds);
        var attempt = Advance(Leader, Launch);
        Assert.Equal(CrisisStatus.Failed, attempt.Result.Status);
        Assert.Equal(CrisisReason.Outmatched, attempt.Result.Reason);
        Assert.Equal(new[] { CrisisStatus.Exposed, CrisisStatus.Failed },
            sim.World.Crises.GetMemories(Leader).Select(memory => memory.Outcome));
        Assert.Equal(A, sim.World.Geography.ControllerAt(Map.A));
    }

    [Fact]
    public void OnlyOtherLoyalForcesAtTheContestedStopContributeToResistance()
    {
        var initial = Ready(Coup).World.CaptureSnapshot();
        var defender = Map.Army("loyal", A, Map.A, strength: 12_000) with { DailySupplyDemand = 0 };
        var distant = Map.Army("elsewhere", A, Map.B, strength: 12_000) with { DailySupplyDemand = 0 };
        var guest = Map.Army("guest", B, Map.A, strength: 12_000) with { DailySupplyDemand = 0 };
        CampaignSimulation Branch(params ArmyGeographicState[] extra) =>
            new(WorldState.Restore(initial with
            {
                Geography = initial.Geography with { Armies = [.. initial.Geography.Armies, .. extra] },
            }));

        var success = Decide(Branch(guest, distant), Leader, Launch);
        Assert.Equal(CrisisStatus.CourtSeized, success.Result.Status);
        Assert.Equal(0, success.Decision.Contest!.Opposition);
        var failure = Decide(Branch(defender, guest, distant), Leader, Launch);
        Assert.Equal(CrisisStatus.Failed, failure.Result.Status);
        Assert.Equal(defender.Strength, failure.Decision.Contest!.Opposition);
        Assert.True(failure.Aftermath!.ResistanceScore > success.Aftermath!.ResistanceScore);
    }

    [Theory]
    [InlineData("food")]
    [InlineData("two-days")]
    [InlineData("moved")]
    [InlineData("scheduled")]
    public void AnAbsentMarchingOrUnprovisionedArmyCannotBePledged(string reason)
    {
        var state = Initial().World.CaptureSnapshot();
        var guard = state.Geography.Armies.Single();
        var army = reason switch
        {
            "food" => guard with { Supply = 0 },
            "two-days" => guard with { Supply = 29, DailySupplyDemand = 10 },
            "moved" => guard with { CurrentStopId = Map.B },
            _ => guard with { PlannedRouteIds = [Map.RoadAb], DestinationStopId = Map.B },
        };
        var sim = new CampaignSimulation(WorldState.Restore(state with
        {
            Geography = state.Geography with { Armies = [army] },
        }));
        Assert.False(sim.Submit(Opening(sim, Coup)).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
    }

    [Fact]
    public void ChangingMarchOrdersBeforeTheAttemptCancelsAPlannedDefection()
    {
        var sim = Ready(Defection);
        var date = sim.World.Calendar.Date;
        Submit(sim, Order(sim, Commander, Launch));
        Submit(sim, CampaignCommand.Create(new("command:crisis/march"), Map.Actor, date,
            new MovementOrderPayload(Army, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal, date, MovementFallback.Wait),
            priority: -1));
        var changes = sim.ResolveTurn();
        Assert.Single(changes, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(changes, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisReason.ArmyUnavailable, Current(sim).Reason);
        Assert.Equal(A, sim.World.Geography.ControllerAt(Map.A));
        Assert.Equal(A, sim.World.Geography.Armies.Single().FactionId);
    }

    [Fact]
    public void ASuccessfulCoupLeavesPreviousRulingsIntactAndChangesWhoCanDismiss()
    {
        var sim = Ready(Coup);
        Council.Decide(sim, Witness, CourtAction.ProposeReserve, floor: 25);
        Council.Decide(sim, SecondOfficer, CourtAction.Support);
        Council.Decide(sim, Ruler, CourtAction.Adopt);
        var before = sim.World.CaptureSnapshot();
        var change = Decide(sim, Leader, Launch);
        Assert.Equal(CrisisStatus.CourtSeized, change.Result.Status);
        Assert.Equal(Ruler, sim.World.Politics.GetFaction(A)!.LeaderCharacterId);
        Assert.Equal(Leader, sim.World.Crises.GetCourtExecutive(A));
        Assert.Equal(Receiver, sim.World.Crises.GetCourtExecutive(B));
        Assert.True(sim.World.Crises.GetPrestige(Leader) > 0);
        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Encode(before.Courts), Encode(after.Courts));
        Assert.Equal(Encode(before.Geography), Encode(after.Geography));
        Assert.Equal(Encode(before.Politics), Encode(after.Politics));
        Assert.Equal(Ruler, sim.World.Courts.GetCourt(Court)!.Ruling!.RulerId);
        Assert.False(sim.Submit(Council.Order(sim, Ruler, CourtAction.Dismiss, First)).IsValid);
        Council.Decide(sim, Leader, CourtAction.Dismiss, First);
        Assert.Null(sim.World.Courts.GetCourt(Court)!.First);
        Assert.False(sim.Submit(Council.Order(sim, Leader, CourtAction.Nominate, First, Leader)).IsValid);
        Assert.Equal(25, sim.World.Courts.GetReserveFloor(A));
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(Leader, restored.Crises.GetCourtExecutive(A));
        Assert.Equal(Ruler, restored.Courts.GetCourt(Court)!.Ruling!.RulerId);
    }

    [Fact]
    public void TheOldRulersQueuedDecisionCancelsAndOnlyTheNewExecutiveCanRule()
    {
        var sim = Ready(Coup);
        Council.Decide(sim, Witness, CourtAction.ProposeReserve, floor: 30);
        Council.Decide(sim, SecondOfficer, CourtAction.Support);
        var oldVote = Council.Order(sim, Ruler, CourtAction.Adopt);
        Assert.False(sim.Submit(Council.Order(sim, Leader, CourtAction.Adopt)).IsValid);
        Submit(sim, oldVote);
        Submit(sim, Order(sim, Leader, Launch, priority: -1));
        var results = sim.ResolveTurn();
        Assert.IsType<CrisisResolvedEventPayload>(results[0].Payload);
        Assert.Equal(oldVote.CommandId, results[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(results[1].Payload);
        Assert.Equal(0, sim.World.Courts.GetReserveFloor(A));
        Assert.Equal(CouncilStage.Supported, sim.World.Courts.GetCourt(Court)!.Proposal!.Stage);
        var ruling = Council.Decide(sim, Leader, CourtAction.Adopt).Result.Ruling!;
        Assert.Equal(Leader, ruling.RulerId);
        Assert.Equal(30, ruling.ReserveFloor);
        Assert.False(sim.Submit(Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 31)).IsValid);
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(Leader, restored.Courts.GetCourt(Court)!.Ruling!.RulerId);
        Assert.Equal(30, restored.Courts.GetReserveFloor(A));
    }

    [Theory]
    [InlineData(Defection)]
    [InlineData(Rebellion)]
    public void OnlyTheDeclaredArmyAndActualControlMoveWhileAppointmentsAndAssetsStaySeparate(CrisisKind kind)
    {
        var start = Ready(kind).World.CaptureSnapshot();
        var other = Map.Army("reserve", A, Map.B) with { DailySupplyDemand = 0 };
        var sim = new CampaignSimulation(WorldState.Restore(start with
        {
            Geography = start.Geography with { Armies = [.. start.Geography.Armies, other] },
        }));
        var before = sim.World.CaptureSnapshot();
        var outcome = Decide(sim, Organizer(kind), Launch);
        var expected = kind == Defection ? B : CrisisSystem.RebelFactionId(Id(kind));
        Assert.Equal(kind == Defection ? CrisisStatus.Defected : CrisisStatus.Revolt, outcome.Result.Status);
        Assert.Equal(expected, outcome.Result.NewControllerId);
        Assert.Equal(expected, sim.World.Crises.GetMilitaryAllegiance(Commander));
        Assert.Equal(A, sim.World.Politics.GetMembership(Commander)!.FactionId);
        Assert.Equal(Gatekeeper, sim.World.Geography.AppointeeAt(Map.A));
        Assert.Equal(expected, sim.World.Geography.ControllerAt(Map.A));
        var mapped = before.Geography with
        {
            Locations = before.Geography.Locations.Select(l => l.StopId == Map.A ? l with { ControllerId = expected } : l).ToArray(),
            Armies = before.Geography.Armies.Select(a => a.ArmyId == Army ? a with { FactionId = expected } : a).ToArray(),
        };
        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Encode(mapped), Encode(after.Geography));
        Assert.Equal(Encode(before.Courts), Encode(after.Courts));
        Assert.Equal(Encode(before.Politics), Encode(after.Politics));
        Assert.Equal(Encode(before.Careers), Encode(after.Careers));
        Assert.Equal(Encode(before.CharacterResources), Encode(after.CharacterResources));
        Assert.Equal(Encode(before.SubfactionGovernance), Encode(after.SubfactionGovernance));
        Assert.Equal(Encode(before.Diplomacy), Encode(after.Diplomacy));
        Assert.False(sim.Submit(Order(sim, Organizer(kind), Launch)).IsValid);
        Assert.Equal(expected, WorldState.Restore(after).Crises.GetMilitaryAllegiance(Commander));
    }

    [Theory]
    [InlineData(Defection)]
    [InlineData(Rebellion)]
    public void ReceivingADefectorOrRecognizingASeparatistChangesOnlyTheParentsDiplomaticAssessment(CrisisKind kind)
    {
        var sim = Ready(kind);
        Pact.Act(sim, A, DiplomaticAction.Propose, Pact.Pair(Pact.Supply));
        var d = sim.World.Diplomacy;
        var parent = d.Evaluate(Pact.Id, A);
        var foreign = d.Evaluate(Pact.Id, B);
        Decide(sim, Organizer(kind), Launch);
        if (kind == Rebellion)
        {
            Assert.Equal(parent, d.Evaluate(Pact.Id, A));
            Decide(sim, Receiver, Recognize);
        }
        Assert.Equal(parent with { Risk = parent.Risk + 10 }, d.Evaluate(Pact.Id, A));
        Assert.Equal(foreign, d.Evaluate(Pact.Id, B));
        Assert.Equal(0, d.GetBreachCount(B));
        Assert.Equal(0, sim.World.Espionage.GetExposureCount(B, A));
        Assert.Equal(d.Evaluate(Pact.Id, A), WorldState.Restore(sim.World.CaptureSnapshot()).Diplomacy.Evaluate(Pact.Id, A));
    }

    [Fact]
    public void RebellionNeedsConfirmedFundsAndLapsesIfTheCommitmentIsLost()
    {
        var sim = Initial();
        var snapshot = sim.World.CaptureSnapshot();
        var poor = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            SubfactionGovernance = snapshot.SubfactionGovernance with
            {
                Mandates = [snapshot.SubfactionGovernance.Mandates.Single() with { Treasury = CrisisSystem.MinimumTreasury - 1 }],
            },
        }));
        Assert.False(poor.Submit(Opening(poor, Rebellion)).IsValid);
        Blocs.Decide(sim, Steward, SubfactionAction.ResignSteward);
        Assert.False(sim.Submit(Opening(sim, Rebellion)).IsValid);
        var prepared = Ready(Rebellion);
        Submit(prepared, Blocs.Order(prepared, Steward, SubfactionAction.ResignSteward));
        var events = prepared.ResolveTurn();
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisReason.TreasuryLost, Current(prepared).Reason);
        Assert.False(prepared.World.Crises.IsSeparated(Bloc));
        Assert.Equal(A, prepared.World.Geography.ControllerAt(Map.A));
    }

    [Fact]
    public void RevoltSeparatesTheBlocBeforeRecognitionAndRejectsQueuedParentFunding()
    {
        var sim = Ready(Rebellion);
        var allocation = Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 10);
        Submit(sim, allocation);
        Submit(sim, Order(sim, Leader, Launch, priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CrisisResolvedEventPayload>(events[0].Payload);
        Assert.Equal(allocation.CommandId, events[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        var crisis = Current(sim);
        Assert.Equal(CrisisStatus.Revolt, crisis.Status);
        Assert.Null(crisis.Recognition);
        Assert.True(sim.World.Crises.IsSeparated(Bloc));
        Assert.False(sim.Submit(Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 10)).IsValid);
        Assert.False(sim.Submit(Order(sim, Ruler, Recognize)).IsValid);
        Assert.False(sim.Submit(Order(sim, Leader, Recognize)).IsValid);
        Assert.Equal(60, sim.World.SubfactionGovernance.GetReserve(A));
        Assert.Equal(40, sim.World.SubfactionGovernance.GetMandate(Bloc)!.Treasury);

        var map = sim.World.Geography.CaptureSnapshot();
        var result = Decide(sim, Receiver, Recognize).Result;
        Assert.Equal(CrisisStatus.Independent, result.Status);
        var recognition = result.Recognition!;
        Assert.Equal(CrisisSystem.RebelFactionId(Id(Rebellion)), recognition.BreakawayFactionId);
        Assert.Equal(Map.A, recognition.SeatId);
        Assert.Equal(new EntityId("region:test/core"), recognition.RegionId);
        Assert.Equal(Receiver, recognition.RecognizingRulerId);
        Assert.Equal(B, recognition.RecognizingFactionId);
        Assert.Equal(Encode(map), Encode(sim.World.Geography.CaptureSnapshot()));
        Assert.False(sim.Submit(Order(sim, Receiver, Recognize)).IsValid);
        Assert.True(sim.World.Crises.IsSeparated(Bloc));
        Assert.Equal(2, sim.World.Crises.GetMemories(Leader).Count);
        Assert.True(sim.World.Crises.GetLegitimacy(Leader) > 0);
    }

    [Fact]
    public void ADefectingGarrisonDoesNotRewriteTheCommandersPersonalService()
    {
        var sim = Ready(Defection);
        Submit(sim, CampaignCommand.Create(new("command:crisis/offer"), Ruler, sim.World.Calendar.Date,
            new PoliticalServiceCommandPayload(A, Commander, PoliticalServiceAction.Offer, 0)));
        Assert.IsType<PoliticalServiceResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Submit(sim, CampaignCommand.Create(new("command:crisis/accept"), Commander, sim.World.Calendar.Date,
            new PoliticalServiceCommandPayload(A, Commander, PoliticalServiceAction.Accept, 1)));
        Assert.IsType<PoliticalServiceResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var prior = sim.World.Politics.GetService(Commander, A);
        Assert.Equal(PoliticalServiceStatus.Serving, prior!.Status);
        Decide(sim, Commander, Launch);
        Assert.Equal(B, sim.World.Crises.GetMilitaryAllegiance(Commander));
        Assert.Equal(prior, sim.World.Politics.GetService(Commander, A));
        Assert.Null(sim.World.Politics.GetService(Commander, B));
    }

    [Fact]
    public void ControllingASeatWithoutTheCommittedArmyDoesNotAuthorizeRecognition()
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        var date = sim.World.Calendar.Date;
        Submit(sim, Order(sim, Receiver, Recognize));
        Submit(sim, CampaignCommand.Create(new("command:crisis/depart"), Map.Actor, date,
            new MovementOrderPayload(Army, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal, date, MovementFallback.Wait),
            priority: -1));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        Assert.Equal(CrisisStatus.Revolt, Current(sim).Status);
        Assert.Equal(CrisisSystem.RebelFactionId(Id(Rebellion)), sim.World.Geography.ControllerAt(Map.A));
        Assert.False(sim.Submit(Order(sim, Receiver, Recognize)).IsValid);
    }

    [Fact]
    public void AFalseNoOpCannotTakeTheSeatWithoutRecordingTheActualTransfer()
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        var before = sim.World.CaptureSnapshot();
        var replay = WorldState.Restore(before);
        Submit(sim, CampaignCommand.Create(new("command:crisis/retake"), Map.Actor, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, A, Gatekeeper, 500, [], false)));
        var transfer = Assert.Single(sim.ResolveTurn(), e => e.Payload is ControlChangedEventPayload);
        var control = Assert.IsType<ControlChangedEventPayload>(transfer.Payload);
        Assert.Equal(CrisisSystem.RebelFactionId(Id(Rebellion)), control.PreviousControllerId);
        var spoofed = transfer with { Payload = control with { PreviousControllerId = A } };
        Assert.Throws<SimulationValidationException>(() => replay.Apply(spoofed));
        Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        replay.Apply(transfer);
        Assert.Equal(A, replay.Geography.ControllerAt(Map.A));
        var change = Assert.Single(replay.CaptureSnapshot().Crises.SeatChanges);
        Assert.Equal(control.PreviousControllerId, change.PreviousControllerId);
        Assert.Equal(transfer.EventId, change.EventId);
    }

    [Fact]
    public void RetakingTheSeatBeforeRecognitionEndsTheRevolt()
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        var reclaim = CampaignCommand.Create(new("command:crisis/reclaim"), Map.Actor, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, A, Gatekeeper, 500, [], false), priority: -1);
        Submit(sim, Order(sim, Receiver, Recognize));
        Submit(sim, reclaim);
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisStatus.Suppressed, Current(sim).Status);
        Assert.Null(Current(sim).Recognition);
        Assert.Equal(A, sim.World.Geography.ControllerAt(Map.A));
        Assert.False(sim.Submit(Order(sim, Receiver, Recognize)).IsValid);
        Assert.Equal(40, sim.World.SubfactionGovernance.GetMandate(Bloc)!.Treasury);
    }
}
