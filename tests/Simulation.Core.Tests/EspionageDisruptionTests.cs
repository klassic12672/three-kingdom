using static Simulation.Core.SpyAction;
using static Simulation.Core.Tests.EspionageDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;
using People = Simulation.Core.Tests.SubfactionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EspionageDisruptionTests
{
    [Fact]
    public void AContactMustBeAnIndependentLocalMemberWhoActuallyAgreesToHelp()
    {
        var sim = Active();
        Assert.False(sim.Submit(Order(sim, Agent, ObserveReserve)).IsValid);
        Assert.False(sim.Submit(Order(sim, Agent, DisruptSupply)).IsValid);
        foreach (var invalid in new[] { Agent, Handler, Defender, People.Outsider })
            Assert.False(sim.Submit(Order(sim, Agent, Invite, contact: invalid)).IsValid);
        Decide(sim, Agent, Invite, contact: Contact);
        Assert.Equal(1, Mission(sim).Access);
        Assert.False(Mission(sim).Colluding);
        Assert.Equal(15, Mission(sim).Suspicion);
        Assert.False(sim.Submit(Order(sim, Agent, DisruptSupply)).IsValid);
        Assert.False(sim.Submit(Order(sim, Defender, Join)).IsValid);
        Assert.False(sim.Submit(Order(sim, People.Outsider, Join)).IsValid);
        Decide(sim, Contact, Join);
        Assert.True(Mission(sim).Colluding);
        Assert.Equal(2, Mission(sim).Access);
        var observed = Decide(sim, Agent, ObserveReserve).Mission!.Pending!;
        Assert.Equal(IntelligenceTopic.Reserve, observed.Topic);
        Assert.Equal(2, observed.Access);
        Assert.False(sim.Submit(Order(sim, Agent, DisruptSupply)).IsValid);
    }

    [Fact]
    public void TheContactsAnswerIsBoundToTheirInvitationAcrossUnrelatedFieldDecisions()
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        var answer = Order(sim, Contact, Join, priority: 1);
        var consent = Assert.IsType<EspionageCommandPayload>(answer.Payload);
        Assert.Equal(1, consent.ExpectedRevision);
        Assert.False(sim.Submit(answer with { Payload = consent with { ExpectedRevision = Mission(sim).Revision } }).IsValid);
        Pact.Submit(sim, answer);
        Pact.Submit(sim, Order(sim, Agent, ObserveStores));
        var events = sim.ResolveTurn();
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.IsType<EspionageResolvedEventPayload>(e.Payload));
        Assert.True(Mission(sim).Colluding);
        Assert.Equal(2, Mission(sim).Access);
        Assert.Equal(1, Mission(sim).Pending!.Access);
    }

    [Fact]
    public void AContactsChangeOfHeartInvalidatesTheirPendingConsent()
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        Pact.Submit(sim, Order(sim, Contact, Join));
        Pact.Submit(sim, CampaignCommand.Create(new("command:test/grievance"), Contact, sim.World.Calendar.Date,
            new RelationshipActionCommandPayload(Agent, new(0, 0, 0, 0, 0, 0, 50, 0, 0),
                new("memory_meaning:test/grievance"), 50, MemoryPublicity.Private, 0, []), priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<RelationshipActionResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.False(Mission(sim).Colluding);
        Assert.False(sim.Submit(Order(sim, Contact, Join)).IsValid);
        Assert.False(sim.Submit(Order(sim, Agent, DisruptSupply)).IsValid);
        Assert.Equal(SpyStatus.Exposed, Decide(sim, Contact, Denounce).Mission!.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAnExposedIncidentChangesTheVictimsDiplomaticRisk(bool denounce)
    {
        var sim = Active();
        Pact.Act(sim, Pact.A, DiplomaticAction.Propose, Pact.Pair(Pact.Supply));
        var diplomacy = sim.World.Diplomacy;
        var original = diplomacy.Evaluate(Pact.Id, Pact.B);
        var sponsor = diplomacy.Evaluate(Pact.Id, Pact.A);
        Assert.False(sim.Submit(Order(sim, Defender, Expose)).IsValid);
        if (denounce)
            Decide(sim, Agent, Invite, contact: Contact);
        else
            Decide(sim, Agent, OfferDouble);
        Assert.Equal(original, diplomacy.Evaluate(Pact.Id, Pact.B));
        Assert.Equal(0, sim.World.Espionage.GetExposureCount(Pact.A, Pact.B));
        if (denounce)
            Decide(sim, Contact, Denounce);
        else
            Decide(sim, Defender, Expose);
        Assert.Equal(SpyStatus.Exposed, Mission(sim).Status);
        Assert.Equal(1, sim.World.Espionage.GetExposureCount(Pact.A, Pact.B));
        Assert.Equal(0, sim.World.Espionage.GetExposureCount(Pact.B, Pact.A));
        Assert.Equal(sponsor, diplomacy.Evaluate(Pact.Id, Pact.A));
        Assert.Equal(original with { Risk = original.Risk + 15 }, diplomacy.Evaluate(Pact.Id, Pact.B));
        Assert.False(sim.Submit(Order(sim, Defender, Expose)).IsValid);
        Assert.Equal(0, diplomacy.GetBreachCount(Pact.A));
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(diplomacy.Evaluate(Pact.Id, Pact.B), restored.Diplomacy.Evaluate(Pact.Id, Pact.B));
    }

    [Fact]
    public void ADefenderCanSweepAnEmptyStopWithoutNamingOrCreatingAnAgent()
    {
        var sim = Pact.Create();
        Assert.False(sim.Submit(Order(sim, Handler, Sweep)).IsValid);
        Assert.False(sim.Submit(Order(sim, Contact, Sweep)).IsValid);
        var date = sim.World.Calendar.Date;
        var patrol = Decide(sim, Defender, Sweep).Watch!;
        Assert.Equal(date, patrol.StartedOn);
        Assert.True(patrol.Covers(date));
        Assert.True(patrol.Covers(date.AddDays(EspionageSystem.WatchDays - 1)));
        Assert.False(patrol.Covers(date.AddDays(EspionageSystem.WatchDays)));
        Assert.False(sim.Submit(Order(sim, Defender, Sweep)).IsValid);
        Assert.Null(sim.World.Espionage.GetMission(MissionId));
        Assert.Null(sim.World.Espionage.GetWatch(Pact.A, Map.C));
        Assert.Null(sim.World.Espionage.GetWatch(Pact.B, Map.D));
        sim.ResolveTurn();
        Assert.Equal(patrol.Revision + 1, Decide(sim, Defender, Sweep).Watch!.Revision);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(1, false)]
    public void OrderOfSweepAndObservationDeterminesExposureAtTheThreshold(int priority, bool caught)
    {
        var sim = Active();
        Decide(sim, Agent, ObserveStores);
        var delivered = Decide(sim, Agent, Send).Mission!.Delivered;
        Assert.Equal(30, Mission(sim).Suspicion);
        var before = sim.World.CaptureSnapshot();
        var sweep = Order(sim, Defender, Sweep, priority: priority);
        var observe = Order(sim, Agent, ObserveStores);
        var reversed = new CampaignSimulation(WorldState.Restore(before));
        Pact.Submit(sim, observe);
        Pact.Submit(sim, sweep);
        Pact.Submit(reversed, sweep);
        Pact.Submit(reversed, observe);
        var changes = sim.ResolveTurn();
        reversed.ResolveTurn();
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
            SimulationChecksum.Compute(reversed.World.CaptureSnapshot()));
        Assert.Equal(2, changes.Count);
        Assert.All(changes, e => Assert.IsType<EspionageResolvedEventPayload>(e.Payload));
        Assert.Equal(caught ? SpyStatus.Exposed : SpyStatus.Active, Mission(sim).Status);
        Assert.Equal(caught, Mission(sim).Pending is null);
        Assert.Equal(caught ? 1 : 0, sim.World.Espionage.GetExposureCount(Pact.A, Pact.B));
        Assert.Equal(delivered, Mission(sim).Delivered);
    }

    [Fact]
    public void RepeatedUnwatchedWorkEventuallyExposesTheAgent()
    {
        var sim = Active();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Decide(sim, Agent, ObserveStores);
            Decide(sim, Agent, Send);
        }
        Assert.Equal(90, Mission(sim).Suspicion);
        Assert.Equal(SpyStatus.Exposed, Decide(sim, Agent, ObserveStores).Mission!.Status);
        Assert.Null(Mission(sim).Pending);
        Assert.False(sim.Submit(Order(sim, Agent, Send)).IsValid);
    }

    [Fact]
    public void DetectionInterruptsDisruptionBeforeItCanStopAConvoy()
    {
        var sim = Network();
        Decide(sim, Defender, Sweep);
        var attempt = Order(sim, Agent, DisruptSupply, priority: -1);
        var convoy = Shipment(sim);
        Pact.Submit(sim, convoy);
        Pact.Submit(sim, attempt);
        var events = sim.ResolveTurn();
        Assert.Equal(SpyStatus.Exposed, Mission(sim).Status);
        Assert.Null(Mission(sim).DisruptedOn);
        Assert.Null(Mission(sim).BlockedUntil);
        Assert.Equal(75, Assert.IsType<SupplyTransferredEventPayload>(events[1].Payload).TransferredAmount);
    }

    [Fact]
    public void DisruptionDeniesOnlyAffectedDispatchesAndExpiresAfterSevenDays()
    {
        var sim = Network();
        var original = sim.World.CaptureSnapshot();
        var start = sim.World.Calendar.Date;
        var until = start.AddDays(EspionageSystem.DisruptionDays);
        Pact.Submit(sim, Shipment(sim));
        Pact.Submit(sim, Order(sim, Agent, DisruptSupply, priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(SpyStatus.Completed, Mission(sim).Status);
        Assert.Equal(start, Mission(sim).DisruptedOn);
        Assert.Equal(until, Mission(sim).BlockedUntil);
        Assert.False(sim.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, start.AddDays(-1)));
        Assert.True(sim.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, start));
        Assert.True(sim.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, until.AddDays(-1)));
        Assert.False(sim.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, until));
        Assert.False(sim.World.Espionage.IsSupplyBlocked(Pact.B, Map.D, start));
        Assert.False(sim.World.Espionage.IsSupplyBlocked(Pact.A, Map.C, start));
        Assert.Equal(original.Geography.Locations.Select(l => (l.ControllerId, l.Stores)),
            sim.World.Geography.Locations.Select(l => (l.ControllerId, l.Stores)));
        Assert.False(sim.Submit(Shipment(sim)).IsValid);
        Assert.False(sim.Submit(Order(sim, Agent, DisruptSupply)).IsValid);

        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var blocked = Shipment(replay);
        Assert.False(replay.Submit(blocked with { IssuedDate = until.AddDays(-1) }).IsValid);
        Pact.Submit(replay, blocked with { IssuedDate = until });
        var unaffected = blocked with
        {
            CommandId = new("command:test/other-depot"),
            Payload = new SupplyOrderPayload(Pact.B, Map.D, Map.B, [Map.RiverBd], TransportMode.RiverBoat, 100),
        };
        Pact.Submit(replay, unaffected);
        var other = Assert.Single(replay.ResolveTurn());
        Assert.Equal(100, Assert.IsType<SupplyTransferredEventPayload>(other.Payload).TransferredAmount);
        var released = Assert.Single(replay.ResolveTurn());
        Assert.Equal(until, released.ResolutionDate);
        Assert.Equal(75, Assert.IsType<SupplyTransferredEventPayload>(released.Payload).TransferredAmount);
        Assert.Equal(original.Geography.Locations.Sum(l => l.Stores), replay.World.Geography.Locations.Sum(l => l.Stores));
        Assert.Equal(30, replay.World.Diplomacy.GetBalance(Pact.A));
        Assert.Equal(50, replay.World.Diplomacy.GetBalance(Pact.B));
    }

    [Fact]
    public void RelabellingAConvoyCannotEmptyTheDepotButChangingItsActualControllerReleasesIt()
    {
        var sim = Network();
        var initial = sim.World.CaptureSnapshot();
        var normal = Shipment(sim);
        var relabelled = normal with { Payload = ((SupplyOrderPayload)normal.Payload) with { FactionId = Pact.A } };
        Pact.Submit(sim, relabelled);
        Pact.Submit(sim, Order(sim, Agent, DisruptSupply, priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.False(sim.Submit(relabelled with { IssuedDate = sim.World.Calendar.Date }).IsValid);

        var replay = WorldState.Restore(initial);
        replay.Apply(events[0]);
        var other = new CampaignSimulation(WorldState.Restore(initial));
        Pact.Submit(other, relabelled);
        var alternate = Assert.Single(other.ResolveTurn());
        Assert.IsType<SupplyTransferredEventPayload>(alternate.Payload);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(alternate));
        Assert.Equal(1_000, replay.Geography.Locations.Single(l => l.StopId == Map.C).Stores);

        Pact.Submit(sim, CampaignCommand.Create(new("command:test/retake"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new ChangeControlCommandPayload(Map.C, Pact.A, null, 500, [], false)));
        var retake = Assert.Single(sim.ResolveTurn());
        Assert.IsType<ControlChangedEventPayload>(retake.Payload);
        Assert.True(retake.ResolutionDate.CompareTo(Mission(sim).BlockedUntil!.Value) < 0);
        Assert.False(sim.World.Espionage.IsDepotDisrupted(Map.C, retake.ResolutionDate));
        Assert.True(sim.Submit(relabelled with { IssuedDate = sim.World.Calendar.Date }).IsValid);
    }

    [Fact]
    public void ReceivingAReportNeverSamplesLiveStoresAgain()
    {
        var sim = Active();
        var first = Decide(sim, Agent, ObserveStores);
        Assert.Equal(IntelligenceBand.Moderate, first.Decision.Evidence.Reading);
        var stored = first.Mission!.Pending!;
        Pact.Submit(sim, Shipment(sim));
        Assert.IsType<SupplyTransferredEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(925, sim.World.Geography.Locations.Single(l => l.StopId == Map.C).Stores);
        var delivered = Decide(sim, Agent, Send).Mission!.Delivered!;
        Assert.Equal(stored, delivered.Observation);
        Assert.Equal(stored.ObservedOn.AddDays(7), delivered.DeliveredOn);
        var next = Decide(sim, Agent, ObserveStores);
        Assert.Equal(IntelligenceBand.Low, next.Decision.Evidence.Reading);
        Assert.NotEqual(stored.ReportId, next.Mission!.Pending!.ReportId);
        Assert.Equal(delivered, next.Mission.Delivered);
    }

    [Fact]
    public void DirectReplayRejectsAChangedMissionAndCannotBypassTheSupplyHold()
    {
        var sim = Network();
        var snapshot = sim.World.CaptureSnapshot();
        var replay = WorldState.Restore(snapshot);
        var convoy = Shipment(sim);
        Pact.Submit(sim, Order(sim, Agent, DisruptSupply, priority: -1));
        var change = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<EspionageResolvedEventPayload>(change.Payload);
        var extended = payload.Mission! with { BlockedUntil = change.ResolutionDate.AddDays(60) };
        CampaignEvent[] invalid =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:test/forged") },
            change with { Payload = payload with { Decision = payload.Decision with { ActorId = Handler } } },
            change with { Payload = payload with { Mission = extended } },
        ];
        foreach (var forged in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(forged));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(change);
        var checksum = SimulationChecksum.Compute(replay.CaptureSnapshot());
        var alternative = new CampaignSimulation(WorldState.Restore(snapshot));
        Pact.Submit(alternative, convoy);
        var transfer = Assert.Single(alternative.ResolveTurn());
        Assert.IsType<SupplyTransferredEventPayload>(transfer.Payload);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(transfer));
        Assert.Equal(checksum, SimulationChecksum.Compute(replay.CaptureSnapshot()));
    }

    private static CampaignCommand Shipment(CampaignSimulation sim) =>
        CampaignCommand.Create(new($"command:test/convoy/{sim.World.Calendar.TurnIndex}"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(Pact.B, Map.C, Map.B, [Map.RoadBc], TransportMode.Wagon, 75));

    private static CampaignSimulation Network()
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        Decide(sim, Contact, Join);
        return sim;
    }
}
