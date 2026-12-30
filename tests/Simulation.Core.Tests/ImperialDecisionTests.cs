using System.Text.Json;
using Act = Simulation.Core.ImperialAction;
using Blocs = Simulation.Core.Tests.SubfactionDecisionTests;
using Council = Simulation.Core.Tests.CourtDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;

namespace Simulation.Core.Tests;

public sealed class ImperialDecisionTests
{
    internal static readonly EntityId Emperor = Blocs.Outsider;
    internal static readonly EntityId Ruler = Blocs.Ruler;
    internal static readonly EntityId Courier = Blocs.Steward;
    internal static readonly EntityId Recipient = Blocs.RightSteward;
    internal static readonly EntityId Witness = Council.Sponsor;
    internal static readonly EntityId Seal = new("seal:test/jade");
    internal static readonly EntityId Title = new("title:test/marquis");
    internal static readonly EntityId Office = new("imperial_office:test/minister");
    internal static readonly EntityId Honor = new("military_honor:test/general");
    internal static readonly EntityId Appointment = new("appointment:test/c");
    internal static readonly EntityId InstitutionId = new("institution:test/han");

    [Theory]
    [InlineData(ImperialGrantKind.NobleTitle)]
    [InlineData(ImperialGrantKind.CivilOffice)]
    [InlineData(ImperialGrantKind.MilitaryHonor)]
    [InlineData(ImperialGrantKind.TerritorialAppointment)]
    public void OnlyComplianceCreatesTheLegalGrantAndNeverChangesControlOrService(ImperialGrantKind kind)
    {
        var initial = Create().World.CaptureSnapshot();
        var geography = initial.Geography with
        {
            Locations = initial.Geography.Locations.Select(l =>
                l.StopId == Map.C ? l with { LegalAppointeeId = Council.Reviewer } : l).ToArray(),
        };
        var sim = new CampaignSimulation(WorldState.Restore(initial with { Geography = geography }));
        var before = sim.World.CaptureSnapshot();
        var slot = Assert.Single(before.Imperial.Instruments, item => item.Kind == kind).InstrumentId;
        var issue = Decide(sim, Emperor, Act.Issue, slot).Result.Pending!;
        Assert.Equal(EdictStatus.AwaitingWitness, issue.Status);
        Assert.Equal(ImperialSystem.DocumentId(issue.IssuedOn, issue.IssueCommandId), issue.DocumentId);
        Assert.Equal(Council.First, issue.WitnessOfficeId);
        Assert.Equal(before.Courts.Courts[0].First!.AppointmentCommandId, issue.WitnessAppointmentId);
        Assert.Equal(EdictStatus.Attested, Decide(sim, Witness, Act.Attest).Result.Pending!.Status);
        Assert.Equal(EdictStatus.Delivered, Decide(sim, Courier, Act.Deliver).Result.Pending!.Status);
        Assert.Null(sim.World.Imperial.GetGrant(slot));
        Assert.Null(sim.World.Imperial.GetClaim(Map.C));
        var accepted = Decide(sim, Recipient, Act.Comply).Result;
        Assert.Equal(1, accepted.AcceptedCount);
        Assert.Null(accepted.Pending);
        Assert.Equal(EdictStatus.Accepted, accepted.LastClosed!.Status);
        Assert.Equal(accepted.LastClosed, sim.World.Imperial.GetGrant(slot));
        Assert.Equal(accepted.LastClosed, Assert.Single(sim.World.Imperial.GetActiveGrants()));
        Assert.False(sim.Submit(Order(sim, Emperor, Act.Issue, slot)).IsValid);
        if (slot == Appointment)
        {
            var claim = Assert.IsType<TerritorialClaim>(sim.World.Imperial.GetClaim(Map.C));
            Assert.Equal(ImperialSystem.ClaimId(issue.IssuedOn, issue.IssueCommandId), claim.ClaimId);
            Assert.Equal(Recipient, claim.AppointeeId);
            Assert.Equal(issue.DocumentId, claim.DocumentId);
            Assert.Equal(Map.C, claim.StopId);
        }
        else
        {
            Assert.Null(sim.World.Imperial.GetClaim(Map.C));
        }
        var after = sim.World.CaptureSnapshot();
        var site = Assert.Single(after.Geography.Locations, l => l.StopId == Map.C);
        Assert.Equal(Map.FactionTwo, site.ControllerId);
        Assert.Equal(Council.Reviewer, site.LegalAppointeeId);
        Assert.Equal(Serialize(before.Geography), Serialize(after.Geography));
        Assert.Equal(Serialize(before.Courts), Serialize(after.Courts));
        Assert.Equal(Serialize(before.SubfactionGovernance), Serialize(after.SubfactionGovernance));
        Assert.Equal(Serialize(before.CharacterResources), Serialize(after.CharacterResources));
        Assert.Equal(Serialize(before.Careers), Serialize(after.Careers));
        Assert.Equal(Serialize(before.Politics), Serialize(after.Politics));
        Assert.Equal(Serialize(before.Relationships), Serialize(after.Relationships));
    }

    [Fact]
    public void IssuerWitnessCourierAndRecipientRequireDistinctAuthorityAndExactTerms()
    {
        var sim = Create();
        foreach (var invalid in new[]
        {
            Order(sim, Ruler, Act.Issue),
            Order(sim, Witness, Act.Issue),
            Order(sim, Emperor, Act.Issue, witness: Courier, courier: Witness),
            Order(sim, Emperor, Act.Issue, witness: Courier),
            Order(sim, Emperor, Act.Issue, witness: Recipient),
            Order(sim, Emperor, Act.Issue, courier: Witness),
            Order(sim, Emperor, Act.Issue, courier: Recipient),
            Order(sim, Emperor, Act.Issue, recipient: Witness),
            Order(sim, Emperor, Act.Issue, instrument: new EntityId("title:test/absent")),
            Order(sim, Emperor, Act.Issue, seal: Seal),
            Order(sim, Emperor, Act.Issue) with { Phase = ResolutionPhase.Systems },
        })
        {
            Assert.False(sim.Submit(invalid).IsValid);
        }
        Decide(sim, Emperor, Act.Issue);
        Assert.False(sim.Submit(Order(sim, Emperor, Act.Issue, Title)).IsValid);
        Assert.False(sim.Submit(Order(sim, Council.Reviewer, Act.Attest)).IsValid);
        Assert.False(sim.Submit(Order(sim, Witness, Act.Attest, document: new EntityId("edict:test/other"))).IsValid);
        Assert.False(sim.Submit(Order(sim, Courier, Act.Deliver)).IsValid);
        Assert.False(sim.Submit(Order(sim, ImperialSystem.AuditActorId, Act.Audit)).IsValid);
        Decide(sim, Witness, Act.Attest);
        Assert.False(sim.Submit(Order(sim, Recipient, Act.Comply)).IsValid);
        Assert.False(sim.Submit(Order(sim, Witness, Act.Deliver)).IsValid);
        Decide(sim, Courier, Act.Deliver);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Comply)).IsValid);
        var refused = Decide(sim, Recipient, Act.Refuse).Result;
        Assert.Equal(EdictStatus.Refused, refused.LastClosed!.Status);
        Assert.Equal(1, refused.RefusedCount);
        Assert.Equal(2, refused.Credibility);
        Assert.Equal(0, refused.AcceptedCount);
        Assert.Empty(sim.World.Imperial.GetActiveGrants());
    }

    [Fact]
    public void InstrumentsRequireValidIndependentSlotsAndTheMessengerMustBelongToTheHost()
    {
        var snapshot = Create().World.CaptureSnapshot();
        var imperial = snapshot.Imperial;
        var appointment = Assert.Single(imperial.Instruments, i => i.InstrumentId == Appointment);
        foreach (var extra in new[]
        {
            appointment with { InstrumentId = new("appointment:test/duplicate-stop") },
            appointment with { InstrumentId = new("appointment:test/no-stop"), StopId = null },
            appointment with { InstrumentId = new("appointment:test/absent"), StopId = new EntityId("stop:test/missing") },
            appointment with { InstrumentId = new("title:test/wrong-kind"), StopId = Map.B },
        })
        {
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
            {
                Imperial = imperial with { Instruments = [.. imperial.Instruments, extra] },
            }));
        }
        var unaligned = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Politics = snapshot.Politics with
            {
                Memberships = snapshot.Politics.Memberships.Where(m => m.CharacterId != Courier).ToArray(),
            },
        }));
        Assert.False(unaligned.Submit(Order(unaligned, Emperor, Act.Issue)).IsValid);
    }

    [Theory]
    [InlineData(EdictDispute.WitnessRefused)]
    [InlineData(EdictDispute.SealMismatch)]
    [InlineData(EdictDispute.SealContested)]
    public void FailedWitnessOrSealProofClosesTheDocumentWithoutAGrant(EdictDispute reason)
    {
        var sim = Create();
        Decide(sim, Emperor, Act.Issue);
        var document = sim.World.Imperial.Institution!.Pending!;
        if (reason == EdictDispute.SealMismatch)
        {
            Decide(sim, Witness, Act.Attest);
            Decide(sim, Courier, Act.Deliver, seal: new EntityId("seal:test/forged"));
        }
        else
        {
            Decide(sim, Witness, reason == EdictDispute.WitnessRefused ? Act.RefuseWitness : Act.ContestSeal);
        }
        AssertDisputed(sim, document, reason);
        Assert.False(sim.Submit(Order(sim, Recipient, Act.Comply, document: document.DocumentId)).IsValid);
    }

    [Fact]
    public void RulerNeedsBothCustodyAndSealAndCaptiveEmperorCanContest()
    {
        var sim = Create();
        Assert.False(sim.Submit(Order(sim, Ruler, Act.SeizeSeal)).IsValid);
        ConfineEmperor(sim);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue)).IsValid);
        Assert.False(sim.Submit(Order(sim, Emperor, Act.Issue)).IsValid);
        Assert.False(sim.Submit(Order(sim, Witness, Act.SeizeSeal)).IsValid);
        var seized = Decide(sim, Ruler, Act.SeizeSeal).Result;
        Assert.Equal(Ruler, seized.SealKeeperId);
        Assert.Equal(2, seized.Trust);
        var issued = Decide(sim, Ruler, Act.Issue).Result;
        Assert.Equal(1, issued.Trust);
        Assert.Equal(Ruler, issued.Pending!.IssuerId);
        Assert.Equal(seized.SealGeneration, issued.Pending.SealGeneration);
        var contested = Decide(sim, Emperor, Act.ContestSeal).Result;
        Assert.True(contested.SealContested);
        AssertDisputed(sim, issued.Pending, EdictDispute.SealContested);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue)).IsValid);
        Assert.False(sim.Submit(Order(sim, Emperor, Act.RecoverSeal)).IsValid);

        ReleaseEmperor(sim);
        var recovered = Decide(sim, Emperor, Act.RecoverSeal).Result;
        Assert.False(recovered.SealContested);
        Assert.Equal(Emperor, recovered.SealKeeperId);
        Assert.True(recovered.SealGeneration > seized.SealGeneration);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue)).IsValid);
    }

    [Fact]
    public void EvenCompliedControllerEdictsConsumeFiniteTrust()
    {
        var sim = Create();
        ConfineEmperor(sim);
        Decide(sim, Ruler, Act.SeizeSeal);
        foreach (var slot in new[] { Title, Honor })
        {
            Decide(sim, Ruler, Act.Issue, slot);
            Decide(sim, Witness, Act.Attest);
            Decide(sim, Courier, Act.Deliver);
            Decide(sim, Recipient, Act.Comply);
        }
        var state = sim.World.Imperial.Institution!;
        Assert.Equal(0, state.Trust);
        Assert.Equal(3, state.Credibility);
        Assert.Equal(2, state.AcceptedCount);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue, Office)).IsValid);
    }

    [Fact]
    public void LowCredibilityBlocksTheControllerDespiteCustodySealAndRemainingTrust()
    {
        var sim = Create();
        foreach (var slot in new[] { Title, Honor })
        {
            Decide(sim, Emperor, Act.Issue, slot);
            Decide(sim, Witness, Act.RefuseWitness);
        }
        ConfineEmperor(sim);
        var state = Decide(sim, Ruler, Act.SeizeSeal).Result;
        Assert.Equal(1, state.Credibility);
        Assert.Equal(2, state.Trust);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue)).IsValid);
    }

    [Fact]
    public void ReleaseInvalidatesControllerAuthorityEvenWhenTheRulerStillHoldsTheSeal()
    {
        var sim = Create();
        ConfineEmperor(sim);
        Decide(sim, Ruler, Act.SeizeSeal);
        var issued = Decide(sim, Ruler, Act.Issue).Result.Pending!;
        var date = sim.World.Calendar.Date;
        AssertAudit(sim, ReleaseEmperor(sim), date, issued, EdictDispute.AuthorityLost);
        Assert.False(sim.Submit(Order(sim, Ruler, Act.Issue)).IsValid);
    }

    [Fact]
    public void ReappointmentDoesNotRestoreWitnessAuthorityForAnEarlierDocument()
    {
        var sim = Delivered();
        var pending = sim.World.Imperial.Institution!.Pending!;
        var date = sim.World.Calendar.Date;
        Submit(sim, Council.Order(sim, Ruler, CourtAction.Dismiss, Council.First));
        AssertAudit(sim, sim.ResolveTurn(), date, pending, EdictDispute.WitnessUnavailable);
        Council.Decide(sim, Ruler, CourtAction.Nominate, Council.First, Witness);
        var newTenure = Council.Decide(sim, Witness, CourtAction.Accept).Result.First!;
        Assert.NotEqual(pending.WitnessAppointmentId, newTenure.AppointmentCommandId);
        Assert.NotEqual(pending.WitnessTenureRevision, newTenure.AppointmentRevision);
        Assert.False(sim.Submit(Order(sim, Recipient, Act.Comply, document: pending.DocumentId)).IsValid);
        AssertDisputed(sim, pending, EdictDispute.WitnessUnavailable);
    }

    [Theory]
    [InlineData(EdictDispute.SeatLost)]
    [InlineData(EdictDispute.EmperorUnavailable)]
    [InlineData(EdictDispute.WitnessUnavailable)]
    [InlineData(EdictDispute.CourierUnavailable)]
    [InlineData(EdictDispute.RecipientUnavailable)]
    public void LateLossCancelsQueuedResponseAndAuditsExactlyOnceOnTheSameDay(EdictDispute reason)
    {
        var initial = Create().World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Entities = [new SyntheticEntitySnapshot(Map.Actor, SimulationTier.Full, 1, 1, 1, [])],
        }));
        Decide(sim, Emperor, Act.Issue);
        Decide(sim, Witness, Act.Attest);
        bool beforeDelivery = reason == EdictDispute.CourierUnavailable;
        if (!beforeDelivery)
        {
            Decide(sim, Courier, Act.Deliver);
        }
        var pending = sim.World.Imperial.Institution!.Pending!;
        var date = sim.World.Calendar.Date;
        var loss = reason == EdictDispute.SeatLost
            ? CampaignCommand.Create(new("command:test/seat-lost"), Map.Actor, date,
                new ChangeControlCommandPayload(Map.A, Map.FactionTwo, null, 0, [], true), priority: -1)
            : Condition(sim, reason switch
            {
                EdictDispute.EmperorUnavailable => new ResolveCharacterDeathAction(Emperor, CharacterConditionState.Default),
                EdictDispute.WitnessUnavailable => new ResolveCharacterDeathAction(Witness, CharacterConditionState.Default),
                EdictDispute.CourierUnavailable => new IncapacitateCharacterAction(Courier, CharacterConditionState.Default),
                _ => new EnterCharacterCustodyAction(Recipient, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Ruler),
            });
        var reply = beforeDelivery ? Order(sim, Courier, Act.Deliver) : Order(sim, Recipient, Act.Comply);
        Submit(sim, reply, loss);
        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var events = sim.ResolveTurn();
        Assert.Equal(Serialize(events), Serialize(replay.ResolveTurn()));
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        AssertAudit(sim, events, date, pending, reason);
        Assert.Empty(sim.ResolveTurn());
    }

    [Fact]
    public void CompletedDeliverySurvivesCourierDeathButTheClaimExpiresWithItsAppointee()
    {
        var sim = Delivered();
        Submit(sim, Condition(sim, new ResolveCharacterDeathAction(Courier, CharacterConditionState.Default)));
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Decide(sim, Recipient, Act.Comply);
        Assert.NotNull(sim.World.Imperial.GetClaim(Map.C));
        Submit(sim, Condition(sim, new ResolveCharacterDeathAction(Recipient, CharacterConditionState.Default)));
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Null(sim.World.Imperial.GetGrant(Appointment));
        Assert.Null(sim.World.Imperial.GetClaim(Map.C));
        Assert.Empty(sim.World.Imperial.GetActiveGrants());
    }

    [Fact]
    public void TamperedGrantCannotCommitAClaimOrConsumeTheOriginalEvent()
    {
        var sim = Delivered();
        var snapshot = sim.World.CaptureSnapshot();
        var replay = WorldState.Restore(snapshot);
        Submit(sim, Order(sim, Recipient, Act.Comply));
        var change = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<ImperialResolvedEventPayload>(change.Payload);
        var result = payload.Result;
        var falselyClosed = result.LastClosed! with { RecipientId = Ruler };
        CampaignEvent[] invalid =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:test/forged") },
            change with { Payload = payload with { IssuingCharacterId = Emperor } },
            change with { Payload = payload with { Before = result } },
            change with { Payload = payload with { Result = result with { LastClosed = falselyClosed } } },
            change with { Payload = payload with { PreviousGrant = result.LastClosed } },
        ];
        foreach (var item in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
            Assert.Null(replay.Imperial.GetClaim(Map.C));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(change);
        Assert.Equal(result, replay.Imperial.Institution);
        Assert.Equal(sim.World.Imperial.GetClaim(Map.C), replay.Imperial.GetClaim(Map.C));
    }

    private static void AssertAudit(CampaignSimulation sim, IReadOnlyList<CampaignEvent> events, CampaignDate date,
        ImperialEdict pending, EdictDispute reason)
    {
        var item = Assert.Single(events, e => e.Payload is ImperialResolvedEventPayload);
        var audit = Assert.IsType<ImperialResolvedEventPayload>(item.Payload);
        Assert.Equal(ResolutionPhase.Systems, item.Phase);
        Assert.Equal(date, item.ResolutionDate);
        Assert.Equal(ImperialSystem.AuditCommandId(date, pending.DocumentId), item.CausalId);
        Assert.Equal(ImperialSystem.AuditActorId, audit.IssuingCharacterId);
        Assert.Equal(Act.Audit, audit.Request.Action);
        Assert.Equal(reason, audit.Request.AuditReason);
        AssertDisputed(sim, pending, reason);
    }

    private static void AssertDisputed(CampaignSimulation sim, ImperialEdict pending, EdictDispute reason)
    {
        var state = sim.World.Imperial.Institution!;
        Assert.Null(state.Pending);
        Assert.Equal(1, state.DisputedCount);
        Assert.Equal(EdictStatus.Disputed, state.LastClosed!.Status);
        Assert.Equal(reason, state.LastClosed.Dispute);
        Assert.Equal(pending.DocumentId, state.LastClosed.DocumentId);
        Assert.Empty(sim.World.Imperial.GetActiveGrants());
        Assert.Null(sim.World.Imperial.GetClaim(Map.C));
    }

    private static CampaignCommand Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        CampaignCommand.Create(new($"command:test/imperial-condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action), priority: -1);

    private static void ConfineEmperor(CampaignSimulation sim)
    {
        Submit(sim, Condition(sim, new EnterCharacterCustodyAction(
            Emperor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Ruler)));
        Assert.Single(sim.ResolveTurn());
    }

    private static IReadOnlyList<CampaignEvent> ReleaseEmperor(CampaignSimulation sim)
    {
        Assert.True(sim.World.Characters.TryGetCharacterProfile(Emperor, out var emperor));
        Submit(sim, Condition(sim, new ReleaseCharacterCustodyAction(Emperor, emperor.Condition)));
        return sim.ResolveTurn();
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    internal static CampaignSimulation Create()
    {
        var initial = Council.Seated().World.CaptureSnapshot();
        var institution = ImperialInstitution.Create(InstitutionId, Emperor, Council.Court, Map.A, Seal);
        ImperialInstrument[] instruments =
        [
            new(1, Title, ImperialGrantKind.NobleTitle, new("loc:test/marquis")),
            new(1, Office, ImperialGrantKind.CivilOffice, new("loc:test/minister")),
            new(1, Honor, ImperialGrantKind.MilitaryHonor, new("loc:test/general")),
            new(1, Appointment, ImperialGrantKind.TerritorialAppointment, new("loc:test/appointment"), Map.C),
        ];
        return new CampaignSimulation(WorldState.Restore(initial with
        {
            Imperial = new ImperialWorldSnapshot(1, institution, instruments, []),
        }));
    }

    internal static CampaignSimulation Delivered()
    {
        var sim = Create();
        Decide(sim, Emperor, Act.Issue);
        Decide(sim, Witness, Act.Attest);
        Decide(sim, Courier, Act.Deliver);
        return sim;
    }

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, Act action,
        EntityId? instrument = null, EntityId? recipient = null, EntityId? witness = null,
        EntityId? courier = null, EntityId? document = null, EntityId? seal = null)
    {
        var state = sim.World.Imperial.Institution!;
        if (action == Act.Issue)
        {
            instrument ??= Appointment;
            recipient ??= Recipient;
            witness ??= Witness;
            courier ??= Courier;
        }
        if (action is Act.Attest or Act.RefuseWitness or Act.Deliver or Act.Comply or Act.Refuse)
        {
            document ??= state.Pending?.DocumentId;
        }
        if (action == Act.Deliver)
        {
            seal ??= Seal;
        }
        return CampaignCommand.Create(new($"command:test/imperial/{state.Revision}/{(int)action}"), actor,
            sim.World.Calendar.Date, new ImperialCommandPayload(
                action, state.Revision, instrument, recipient, witness, courier, document, seal));
    }

    internal static ImperialResolvedEventPayload Decide(CampaignSimulation sim, EntityId actor, Act action,
        EntityId? instrument = null, EntityId? recipient = null, EntityId? witness = null,
        EntityId? courier = null, EntityId? document = null, EntityId? seal = null)
    {
        var before = sim.World.Imperial.Institution!;
        var command = Order(sim, actor, action, instrument, recipient, witness, courier, document, seal);
        Submit(sim, command);
        var change = Assert.Single(sim.ResolveTurn());
        Assert.Equal(ImperialSystem.EventId(command.IssuedDate, command.CommandId), change.EventId);
        var payload = Assert.IsType<ImperialResolvedEventPayload>(change.Payload);
        Assert.Equal(command.Payload, payload.Request);
        Assert.Equal(before, payload.Before);
        Assert.Equal(before.Revision + 1, payload.Result.Revision);
        Assert.Equal(payload.Result, sim.World.Imperial.Institution);
        return payload;
    }

    private static void Submit(CampaignSimulation sim, params CampaignCommand[] commands)
    {
        foreach (var command in commands)
        {
            var validation = sim.Submit(command);
            Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        }
    }
}
