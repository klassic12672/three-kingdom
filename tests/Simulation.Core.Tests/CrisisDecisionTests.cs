using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisKind;
using Blocs = Simulation.Core.Tests.SubfactionDecisionTests;
using Council = Simulation.Core.Tests.CourtDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;

namespace Simulation.Core.Tests;

public sealed class CrisisDecisionTests
{
    internal static readonly EntityId A = Map.FactionOne;
    internal static readonly EntityId B = Map.FactionTwo;
    internal static readonly EntityId Ruler = Blocs.Ruler;
    internal static readonly EntityId Receiver = Blocs.Outsider;
    internal static readonly EntityId Leader = Blocs.Leader;
    internal static readonly EntityId Steward = Blocs.Steward;
    internal static readonly EntityId Witness = Blocs.RightLeader;
    internal static readonly EntityId SecondOfficer = Blocs.RightSteward;
    internal static readonly EntityId Commander = new("character:crisis/commander");
    internal static readonly EntityId Gatekeeper = new("character:crisis/keeper");
    internal static readonly EntityId Bloc = Blocs.Left;
    internal static readonly EntityId Army = new("army:test/guard");
    internal static readonly EntityId Court = Council.Court;
    internal static readonly EntityId First = Council.First;
    internal static readonly EntityId Second = Council.Second;

    internal static EntityId Organizer(CrisisKind kind) => kind == Defection ? Commander : Leader;
    private static EntityId Source(CrisisKind kind) => new($"command:crisis/organize/{(int)kind}");
    internal static EntityId Id(CrisisKind kind) => CrisisSystem.CrisisId(Organizer(kind), Source(kind));
    internal static CrisisPlan Plan(CrisisKind kind) =>
        new(1, kind, Army, Witness, kind == Defection ? null : Bloc, kind == Coup ? null : B);

    internal static CampaignSimulation Initial(int strength = 3_000)
    {
        var initial = Council.Create().World.CaptureSnapshot();
        EntityId[] people = [Commander, Gatekeeper];
        var definitions = people.Select(id =>
        {
            EntityId key = new($"loc:{id.Value.Replace(':', '/')}");
            return new CharacterDefinition(CharacterContractVersions.Definition, id, key, new(160, 1, 1),
                [], [], [], [], [], new(key, null), CharacterContentOrigin.LegacyUnknown(id), null, null, []);
        });
        var states = people.Select(id => new CharacterState(
            CharacterContractVersions.State, id, [], [], CharacterConditionState.Default, []));
        var geography = initial.Geography;
        var army = Map.Army("guard", A, Map.A, strength: strength) with { Supply = 10_000, DailySupplyDemand = 0 };
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Characters = initial.Characters with
            {
                CharacterDefinitions = [.. initial.Characters.CharacterDefinitions, .. definitions],
                CharacterStates = [.. initial.Characters.CharacterStates, .. states],
            },
            Politics = initial.Politics with
            {
                Factions = [.. initial.Politics.Factions, new(1, B, new("loc:test/neighbor"), Receiver)],
                Memberships = [.. initial.Politics.Memberships,
                    new(1, Receiver, B, null), new(1, Commander, A, null), new(1, Gatekeeper, A, null)],
            },
            Geography = geography with
            {
                Locations = geography.Locations.Select(l => l.StopId != Map.A ? l : l with
                {
                    LegalAppointeeId = Gatekeeper, Claims = [new(B, ClaimStrength.Pressed, "test claim")],
                }).ToArray(),
                Armies = [army],
            },
            Entities = [new(Map.Actor, SimulationTier.Full, 1, 1, 1, [])],
            Crises = new(1, [new(1, Army, A, Commander, Map.A)], []),
        }));
        Council.Decide(sim, Ruler, CourtAction.Nominate, First, Witness);
        Council.Decide(sim, Witness, CourtAction.Accept);
        Council.Decide(sim, Ruler, CourtAction.Nominate, Second, SecondOfficer);
        Council.Decide(sim, SecondOfficer, CourtAction.Accept);
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 40);
        Blocs.Decide(sim, Leader, SubfactionAction.NominateSteward, target: Steward);
        Blocs.Decide(sim, Steward, SubfactionAction.AcceptSteward);
        return sim;
    }

    internal static CampaignCommand Opening(CampaignSimulation sim, CrisisKind kind) =>
        CampaignCommand.Create(Source(kind), Organizer(kind), sim.World.Calendar.Date,
            new CrisisCommandPayload(Organize, Id(kind), 0, Plan(kind)));

    internal static CampaignSimulation Create(CrisisKind kind, int strength = 3_000)
    {
        var sim = Initial(strength);
        Submit(sim, Opening(sim, kind));
        var change = Assert.IsType<CrisisResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(Id(kind), change.Result.CrisisId);
        Assert.Equal(1, change.Result.Revision);
        Assert.Equal(CrisisStatus.Preparing, change.Result.Status);
        return sim;
    }

    internal static PoliticalCrisis Current(CampaignSimulation sim) =>
        Assert.Single(Enum.GetValues<CrisisKind>().Select(kind => sim.World.Crises.GetCrisis(Id(kind))).OfType<PoliticalCrisis>());

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, CrisisAction action, int priority = 0)
    {
        var crisis = Current(sim);
        return CampaignCommand.Create(new($"command:crisis/step/{(int)crisis.Plan.Kind}/{crisis.Revision}/{(int)action}"),
            actor, sim.World.Calendar.Date, new CrisisCommandPayload(action, crisis.CrisisId, crisis.Revision), priority: priority);
    }

    internal static void Submit(CampaignSimulation sim, CampaignCommand order)
    {
        var result = sim.Submit(order);
        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(i => i.Message)));
    }

    internal static CrisisResolvedEventPayload Decide(CampaignSimulation sim, EntityId actor, CrisisAction action, int priority = 0)
    {
        var order = Order(sim, actor, action, priority);
        var before = Current(sim);
        Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        Assert.Equal(CrisisSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        var change = Assert.IsType<CrisisResolvedEventPayload>(item.Payload);
        Assert.Equal(order.Payload, change.Decision.Request);
        Assert.Equal(actor, change.Decision.ActorId);
        Assert.Equal(before.Revision + 1, change.Result.Revision);
        Assert.Equal(Current(sim), change.Result);
        return change;
    }

    internal static CampaignSimulation Ready(CrisisKind kind, int strength = 3_000)
    {
        var sim = Create(kind, strength);
        Decide(sim, Gatekeeper, OpenGate);
        Decide(sim, Witness, Attest);
        if (kind != Defection) Decide(sim, Commander, PledgeTroops);
        if (kind == Defection) Decide(sim, Receiver, Admit);
        if (kind == Rebellion) Decide(sim, Steward, CommitFunds);
        Assert.Equal(CrisisStatus.Ready, Current(sim).Status);
        return sim;
    }

    [Fact]
    public void FormationRequiresAnAuthorizedOrganizerAnActualPostAndASeatedWitness()
    {
        var sim = Initial();
        var valid = Opening(sim, Coup);
        var terms = Plan(Coup);
        var request = (CrisisCommandPayload)valid.Payload;
        CrisisPlan[] invalid = [
            terms with { ContractVersion = 2 }, terms with { Kind = (CrisisKind)100 },
            terms with { ArmyId = new("army:test/other") }, terms with { WitnessId = Gatekeeper },
            terms with { WitnessId = Leader }, terms with { WitnessId = Ruler },
            terms with { SubfactionId = null }, terms with { SubfactionId = Blocs.Right },
            terms with { ForeignFactionId = B }, Plan(Defection) with { ForeignFactionId = A },
            Plan(Rebellion) with { ForeignFactionId = null },
        ];
        foreach (var plan in invalid)
            Assert.False(sim.Submit(valid with { Payload = request with { Plan = plan } }).IsValid);
        foreach (var actor in new[] { Ruler, Receiver, Witness, Commander, Steward, Gatekeeper })
        {
            var id = CrisisSystem.CrisisId(actor, valid.CommandId);
            Assert.False(sim.Submit(valid with { IssuingActor = actor, Payload = request with { CrisisId = id } }).IsValid);
        }
        Assert.False(sim.Submit(valid with { CommandId = new("command:crisis/forged") }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = request with { ExpectedRevision = 1 } }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = request with { Plan = null } }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.CrisisReview }).IsValid);
        Assert.False(sim.Submit(valid with { CommandId = CrisisSystem.ReviewId(valid.IssuedDate, request.CrisisId) }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Submit(sim, valid);
        Assert.False(sim.Submit(valid).IsValid);
        Assert.Single(sim.ResolveTurn());
    }

    [Theory]
    [InlineData(Coup)]
    [InlineData(Defection)]
    [InlineData(Rebellion)]
    public void DistinctMandatesAndExactSupportAreRequiredBeforeLaunch(CrisisKind kind)
    {
        var sim = Create(kind);
        var organizer = Organizer(kind);
        Assert.False(sim.Submit(Order(sim, organizer, Launch)).IsValid);
        Assert.False(sim.Submit(Order(sim, organizer, OpenGate)).IsValid);
        Assert.False(sim.Submit(Order(sim, Ruler, Attest)).IsValid);
        Assert.False(sim.Submit(Order(sim, SecondOfficer, Attest)).IsValid);
        Assert.False(sim.Submit(Order(sim, Receiver, PledgeTroops)).IsValid);
        Assert.False(sim.Submit(Order(sim, Commander, CommitFunds)).IsValid);
        Assert.False(sim.Submit(Order(sim, Gatekeeper, Admit)).IsValid);
        Assert.False(sim.Submit(Order(sim, Receiver, Recognize)).IsValid);
        Assert.False(sim.Submit(Order(sim, CrisisSystem.ReviewActor, Review)).IsValid);

        var gate = Decide(sim, Gatekeeper, OpenGate).Result;
        Assert.True(gate.Support.HasFlag(CrisisSupport.Gate));
        Assert.Null(gate.DocumentId);
        Assert.False(sim.Submit(Order(sim, Gatekeeper, OpenGate)).IsValid);
        var attested = Decide(sim, Witness, Attest).Result;
        Assert.NotNull(attested.DocumentId);
        Assert.True(attested.Support.HasFlag(CrisisSupport.Document));
        Assert.False(sim.Submit(Order(sim, Witness, Attest)).IsValid);
        Assert.False(sim.Submit(Order(sim, organizer, Launch)).IsValid);
        if (kind == Defection)
        {
            Assert.True(attested.Support.HasFlag(CrisisSupport.Troops));
            Assert.False(sim.Submit(Order(sim, Commander, PledgeTroops)).IsValid);
            Decide(sim, Receiver, Admit);
        }
        else
        {
            Assert.False(sim.Submit(Order(sim, Leader, PledgeTroops)).IsValid);
            Decide(sim, Commander, PledgeTroops);
            if (kind == Rebellion)
            {
                Assert.False(sim.Submit(Order(sim, Leader, Launch)).IsValid);
                Decide(sim, Steward, CommitFunds);
            }
        }
        Assert.Equal(CrisisStatus.Ready, Current(sim).Status);
        Assert.False(sim.Submit(Order(sim, Ruler, Launch)).IsValid);
        Assert.False(sim.Submit(Order(sim, Witness, Launch)).IsValid);
    }

    [Fact]
    public void ConcurrentSupportOrdersDoNotCountAtTheWrongRevision()
    {
        var sim = Create(Coup);
        var stale = Order(sim, Gatekeeper, OpenGate);
        var first = Order(sim, Witness, Attest, -1);
        Submit(sim, stale);
        Submit(sim, first);
        var events = sim.ResolveTurn();
        Assert.Equal(first.CommandId, events[0].CausalId);
        Assert.IsType<CrisisResolvedEventPayload>(events[0].Payload);
        Assert.Equal(stale.CommandId, events[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(2, Current(sim).Revision);
        Assert.False(Current(sim).Support.HasFlag(CrisisSupport.Gate));
        Assert.False(sim.Submit(stale with { IssuedDate = sim.World.Calendar.Date }).IsValid);
        Decide(sim, Gatekeeper, OpenGate);
        Assert.True(Current(sim).Support.HasFlag(CrisisSupport.Gate));
    }

    [Theory]
    [InlineData(Refuse, CrisisReason.Refused)]
    [InlineData(Denounce, CrisisReason.Denounced)]
    [InlineData(Withdraw, CrisisReason.Withdrawn)]
    public void RefusalExposureAndWithdrawalCloseThePlotWithoutGrantingCommand(CrisisAction action, CrisisReason reason)
    {
        var sim = Create(Coup);
        Assert.False(sim.Submit(Order(sim, Receiver, action)).IsValid);
        var actor = action == Withdraw ? Leader : Gatekeeper;
        var resolved = Decide(sim, actor, action);
        Assert.False(resolved.Result.Pending);
        Assert.Equal(reason, resolved.Result.Reason);
        Assert.Equal(action == Denounce, resolved.Result.Public);
        Assert.False(sim.Submit(Order(sim, Leader, Launch)).IsValid);
        Assert.False(sim.Submit(Opening(sim, Coup)).IsValid);
        Assert.Equal(Ruler, sim.World.Crises.GetCourtExecutive(A));
        if (action == Denounce)
        {
            Assert.Equal(CrisisStatus.Exposed, resolved.Result.Status);
            Assert.True(sim.World.Crises.GetPrestige(Leader) < 0);
        }
    }

    [Fact]
    public void DeadlineEndsAStalledPlotExactlyOnce()
    {
        var sim = Create(Rebellion);
        var deadline = Current(sim).StartedOn.AddDays(CrisisSystem.PreparationDays);
        Assert.Equal(deadline, Current(sim).Deadline);
        List<CampaignEvent> events = [];
        while (sim.World.Calendar.Date.CompareTo(deadline) <= 0) events.AddRange(sim.ResolveTurn());
        var review = Assert.Single(events);
        Assert.Equal(deadline, review.ResolutionDate);
        Assert.Equal(ResolutionPhase.CrisisReview, review.Phase);
        Assert.Equal(CrisisSystem.ReviewActor, Assert.IsType<CrisisResolvedEventPayload>(review.Payload).Decision.ActorId);
        Assert.Equal(CrisisReason.Expired, Current(sim).Reason);
        Assert.False(Current(sim).Pending);
        Assert.Empty(sim.ResolveTurn());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeathOrCustodyBeforeTheLaunchCancelsTheAttempt(bool death)
    {
        var sim = Ready(Defection);
        ICharacterConditionAction cause = death
            ? new ResolveCharacterDeathAction(Gatekeeper, CharacterConditionState.Default)
            : new EnterCharacterCustodyAction(Commander, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Receiver);
        Submit(sim, Order(sim, Commander, Launch));
        Submit(sim, CampaignCommand.Create(new("command:crisis/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(cause), priority: -1));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisReason.ParticipantLost, Current(sim).Reason);
        Assert.Equal(A, sim.World.Geography.Armies.Single().FactionId);
        Assert.Equal(A, sim.World.Geography.ControllerAt(Map.A));
        Assert.Empty(sim.ResolveTurn());
    }

    [Fact]
    public void ANewAppointeeCannotUseThePreviousGatekeepersPromise()
    {
        var sim = Ready(Coup);
        Submit(sim, CampaignCommand.Create(new("command:crisis/gate"), Map.Actor, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, A, SecondOfficer, 500, [], false),
            ResolutionPhase.EndOfDay, int.MaxValue));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisReason.AccessLost, Current(sim).Reason);
        Assert.False(sim.Submit(Order(sim, Leader, Launch)).IsValid);
        Assert.Equal(Ruler, sim.World.Crises.GetCourtExecutive(A));
    }

    [Fact]
    public void ReappointmentDoesNotReviveAnAttestedDocument()
    {
        var sim = Ready(Coup);
        var tenure = Current(sim).Network.Witness;
        Submit(sim, Council.Order(sim, Ruler, CourtAction.Dismiss, First));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
        Assert.Equal(CrisisReason.OfficerReplaced, Current(sim).Reason);
        Council.Decide(sim, Ruler, CourtAction.Nominate, First, Witness);
        Council.Decide(sim, Witness, CourtAction.Accept);
        Assert.NotEqual(tenure.AppointmentRevision, sim.World.Courts.GetCourt(Court)!.First!.AppointmentRevision);
        Assert.False(sim.Submit(Order(sim, Leader, Launch)).IsValid);
    }
}
