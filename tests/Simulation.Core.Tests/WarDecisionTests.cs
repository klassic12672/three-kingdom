using Act = Simulation.Core.WarAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;
using Imperial = Simulation.Core.Tests.ImperialDecisionTests;
using People = Simulation.Core.Tests.SubfactionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class WarDecisionTests
{
    internal static readonly EntityId A = Pact.A;
    internal static readonly EntityId B = Pact.B;
    internal static readonly EntityId C = Pact.C;
    internal static readonly EntityId RulerA = People.Ruler;
    internal static readonly EntityId RulerB = People.Leader;
    internal static readonly EntityId RulerC = People.RightLeader;
    internal static readonly EntityId CommanderA = People.Steward;
    internal static readonly EntityId CommanderB = People.RightSteward;
    internal static readonly EntityId CommanderC = People.Outsider;
    internal static readonly EntityId ArmyA = new("army:test/vanguard");
    internal static readonly EntityId ArmyB = new("army:test/garrison");
    internal static readonly EntityId ArmyC = new("army:test/auxiliaries");
    internal static readonly EntityId Objective = Map.B;
    internal static readonly EntityId Source = new("command:war/declare");
    internal static readonly EntityId Id = WarSystem.WarId(A, Source);
    internal static readonly EntityId Treaty = new("treaty:war/pact");
    internal static readonly EntityId CoalitionId = new("coalition:war/river");
    internal static readonly TreatyClause Aid = new(1, new("clause:war/quota"), TreatyClauseKind.WarContribution, C, A, true, 10);

    internal static EntityId Ruler(EntityId faction) => Pact.Leader(faction);
    internal static EntityId Commander(EntityId faction) => faction == A ? CommanderA : faction == B ? CommanderB : CommanderC;
    internal static EntityId Army(EntityId faction) => faction == A ? ArmyA : faction == B ? ArmyB : ArmyC;
    internal static EntityId Gatekeeper(EntityId faction) => new($"character:war/gate/{Tag(faction)}");
    internal static EntityId Witness(EntityId faction) => new($"character:war/witness/{Tag(faction)}");
    internal static EntityId Court(EntityId faction) => new($"court:war/{Tag(faction)}");
    internal static EntityId Office(EntityId faction) => new($"office:war/{Tag(faction)}/first");
    private static EntityId Station(EntityId faction) => faction == A ? Map.A : faction == B ? Map.B : Map.C;
    private static string Tag(EntityId faction) => faction.Value.Split('/')[1];

    internal static CampaignSimulation Initial(int attack = 2_000, int defense = 1_000, int ally = 800)
    {
        var snapshot = Pact.Create().World.CaptureSnapshot();
        EntityId[] factions = [A, B, C];
        var officials = factions.SelectMany(f => new[]
        {
            new PoliticalMembership(1, Gatekeeper(f), f, null),
            new PoliticalMembership(1, Witness(f), f, null),
        }).ToArray();
        var people = snapshot.Characters with
        {
            CharacterDefinitions = [.. snapshot.Characters.CharacterDefinitions, .. officials.Select(m =>
            {
                var name = new EntityId($"loc:{m.CharacterId.Value.Replace(':', '/')}");
                return new CharacterDefinition(CharacterContractVersions.Definition, m.CharacterId, name, new(160, 1, 1),
                    [], [], [], [], [], new(name, null), CharacterContentOrigin.LegacyUnknown(m.CharacterId), null, null, []);
            })],
            CharacterStates = [.. snapshot.Characters.CharacterStates, .. officials.Select(m =>
                new CharacterState(CharacterContractVersions.State, m.CharacterId, [], [], CharacterConditionState.Default))],
        };
        var armies = factions.Select(f => Map.Army(Army(f).Value.Split('/')[1], f, Station(f),
            strength: f == A ? attack : f == B ? defense : ally) with { Supply = 10_000, DailySupplyDemand = 0 }).ToArray();
        var map = Map.Snapshot(armies);
        return new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Characters = people,
            Politics = snapshot.Politics with { Memberships = [.. snapshot.Politics.Memberships, .. officials] },
            Courts = new(1, factions.Select(f => CourtState.Create(new(1, Court(f), f, new($"loc:war/{Tag(f)}"),
                Office(f), new($"office:war/{Tag(f)}/second")))).ToArray()),
            Crises = new(1, factions.Select(f => new GarrisonMandate(1, Army(f), f, Commander(f), Station(f))).ToArray(), []),
            Geography = map with
            {
                Locations = map.Locations.Select(l =>
                {
                    var owner = l.StopId == Map.A ? A : l.StopId == Map.C ? C : B;
                    return l with
                    {
                        ControllerId = owner, LegalAppointeeId = Gatekeeper(owner), Occupied = false,
                        DailyProduction = 0, LocalAcceptance = 500,
                        Claims = l.StopId == Objective ? [new(A, ClaimStrength.Pressed, "test claim")] : [],
                    };
                }).ToArray(),
            },
        }));
    }

    internal static void SeatWitness(CampaignSimulation sim, EntityId faction)
    {
        void Seat(EntityId actor, CourtAction action)
        {
            var court = sim.World.Courts.GetCourt(Court(faction))!;
            bool offer = action == CourtAction.Nominate;
            Submit(sim, CampaignCommand.Create(new($"command:war/office/{Tag(faction)}/{court.Revision}"), actor,
                sim.World.Calendar.Date, new CourtDecisionCommandPayload(court.Definition.CourtId, action, court.Revision,
                    offer ? Office(faction) : null, offer ? Witness(faction) : null)));
            Assert.IsType<CourtDecidedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }
        Seat(Ruler(faction), CourtAction.Nominate);
        Seat(Witness(faction), CourtAction.Accept);
    }

    internal static CampaignCommand Opening(CampaignSimulation sim, WarGround ground = WarGround.Conquest) =>
        CampaignCommand.Create(Source, RulerA, sim.World.Calendar.Date,
            new WarCommandPayload(Act.Declare, Id, A, 0, new(1, B, Objective, ground)));

    internal static CampaignWar Current(CampaignSimulation sim) => sim.World.Wars.GetWar(Id)!;

    internal static WarResolvedEventPayload Declare(CampaignSimulation sim, WarGround ground = WarGround.Conquest) =>
        Execute(sim, Opening(sim, ground));

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId faction, WarAction action,
        EntityId? army = null, EntityId? ally = null, EntityId? treaty = null, WarAim? aim = null,
        PeaceTerms? terms = null, int priority = 0)
    {
        var war = Current(sim);
        var actor = action is Act.Fight or Act.Withdraw ? Commander(faction) : Ruler(faction);
        var battle = action is Act.Fight or Act.Withdraw or Act.Resolve ? war.Setup?.BattleId : null;
        return CampaignCommand.Create(new($"command:war/{Tag(faction)}/{war.Revision}/{(int)action}"), actor,
            sim.World.Calendar.Date, new WarCommandPayload(action, Id, faction, war.Revision, ArmyId: army,
                AllyId: ally, TreatyId: treaty, Aim: aim, BattleId: battle, Terms: terms), priority: priority);
    }

    internal static void Submit(CampaignSimulation sim, CampaignCommand command)
    {
        var result = sim.Submit(command);
        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(i => i.Message)));
    }

    private static WarResolvedEventPayload Execute(CampaignSimulation sim, CampaignCommand command)
    {
        Submit(sim, command);
        var events = sim.ResolveTurn();
        var item = Assert.Single(events, e => e.CausalId == command.CommandId);
        Assert.Equal(WarSystem.EventId(command.IssuedDate, command.CommandId), item.EventId);
        var outcome = Assert.IsType<WarResolvedEventPayload>(item.Payload);
        Assert.Equal(command.Payload, outcome.Decision.Request);
        Assert.Equal(command.IssuingActor, outcome.Decision.ActorId);
        Assert.Equal(outcome.Decision.Request.ExpectedRevision + 1, outcome.Result.Revision);
        return outcome;
    }

    internal static WarResolvedEventPayload Decide(CampaignSimulation sim, EntityId faction, WarAction action,
        EntityId? army = null, EntityId? ally = null, EntityId? treaty = null, WarAim? aim = null,
        PeaceTerms? terms = null, int priority = 0) =>
        Execute(sim, Order(sim, faction, action, army, ally, treaty, aim, terms, priority));

    internal static TreatyClause TreatyLink(TreatyClauseKind kind, EntityId from, EntityId to) =>
        new(1, new($"clause:war/link/{(int)kind}"), kind, from, to, true);

    internal static void Bind(CampaignSimulation sim, TreatyClauseKind kind, EntityId from, EntityId to)
    {
        var terms = new TreatyTerms(1, [from, to], [TreatyLink(kind, from, to)]);
        Pact.Act(sim, from, DiplomaticAction.Propose, terms, treaty: Treaty);
        Pact.Act(sim, to, DiplomaticAction.Ratify, treaty: Treaty);
    }

    internal static void Alliance(CampaignSimulation sim, EntityId? leader = null, EntityId? ally = null) =>
        Bind(sim, TreatyClauseKind.Alliance, ally ?? C, leader ?? A);

    internal static void Coalition(CampaignSimulation sim, bool paid = true, EntityId? stop = null,
        CaptivePolicy captives = CaptivePolicy.LeaderHolds)
    {
        var pact = new CoalitionCharter(1, CoalitionId, A, stop ?? Objective, C, captives, WithdrawalRule.AfterContribution);
        Pact.Act(sim, A, DiplomaticAction.Propose, new TreatyTerms(1, [C, A], [Aid], pact), treaty: Treaty);
        Pact.Act(sim, C, DiplomaticAction.Ratify, treaty: Treaty);
        if (paid) Pact.Act(sim, C, DiplomaticAction.Pay, clause: Aid, treaty: Treaty);
    }

    internal static void CommitPrincipals(CampaignSimulation sim)
    {
        Decide(sim, A, Act.Commit, ArmyA);
        Decide(sim, B, Act.Commit, ArmyB);
    }

    internal static CampaignSimulation Mobilized(bool withAlly = false, int attack = 2_000, int defense = 1_000, int ally = 800)
    {
        var sim = Initial(attack, defense, ally);
        if (withAlly) Alliance(sim);
        Declare(sim);
        CommitPrincipals(sim);
        if (withAlly)
        {
            Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
            Decide(sim, C, Act.Join, ArmyC, aim: WarAim.Assist);
        }
        return sim;
    }

    internal static CampaignSimulation Engaged(bool withAlly = false, int attack = 2_000, int defense = 1_000, int ally = 800)
    {
        var sim = Mobilized(withAlly, attack, defense, ally);
        Decide(sim, A, Act.BeginBattle);
        return sim;
    }

    [Fact]
    public void ADeclarationRequiresTheActingExecutiveAnOpposingSeatAndItsOwnSource()
    {
        var sim = Initial();
        var valid = Opening(sim);
        var r = Assert.IsType<WarCommandPayload>(valid.Payload);
        var declaration = r.Declaration!;
        var before = sim.World.CaptureSnapshot();
        foreach (var bad in new[]
        {
            declaration with { DefenderId = A }, declaration with { DefenderId = C },
            declaration with { ObjectiveStopId = Map.A }, declaration with { ObjectiveStopId = new("stop:test/missing") },
            declaration with { ContractVersion = 0 }, declaration with { Ground = (WarGround)99 },
        }) Assert.False(sim.Submit(valid with { Payload = r with { Declaration = bad } }).IsValid);
        foreach (var actor in new[] { RulerB, CommanderA, Gatekeeper(A), WarSystem.ReviewActor })
            Assert.False(sim.Submit(valid with { IssuingActor = actor }).IsValid);
        Assert.False(sim.Submit(valid with { CommandId = new("command:war/reused") }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = r with { WarId = new("war:test/forged") } }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = r with { ExpectedRevision = 1 } }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = r with { Declaration = null } }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = r with { ArmyId = ArmyA } }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.EndOfDay }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = r with { Action = Act.Review } }).IsValid);
        Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        var outcome = Declare(sim);
        Assert.Equal(WarStatus.Mobilizing, outcome.Result.Status);
        Assert.Equal(A, outcome.Result.AttackerId);
        Assert.Equal(B, outcome.Result.Declaration.DefenderId);
        Assert.Equal(2, outcome.Result.Parties.Count);
        Assert.True(sim.World.Wars.AtWar(A, B));
        Assert.True(sim.World.Wars.AtWar(B, A));
        Assert.False(sim.World.Wars.AtWar(A, C));
        Assert.True(sim.World.Wars.GetLegitimacy(A) < 0);
        Assert.Equal(B, sim.World.Geography.ControllerAt(Objective));
        Assert.False(sim.Submit(Opening(sim)).IsValid);
        EntityId other = new("command:war/overlap");
        Assert.False(sim.Submit(valid with
        {
            CommandId = other, IssuedDate = sim.World.Calendar.Date,
            Payload = r with { WarId = WarSystem.WarId(A, other) },
        }).IsValid);
    }

    [Theory]
    [InlineData(TreatyClauseKind.NonAggression)]
    [InlineData(TreatyClauseKind.Peace)]
    [InlineData(TreatyClauseKind.Alliance)]
    public void BindingPromisesBlockHostilitiesUntilAnExplicitBreach(TreatyClauseKind kind)
    {
        var sim = Initial();
        Bind(sim, kind, A, B);
        Assert.False(sim.Submit(Opening(sim)).IsValid);
        Assert.Equal(0, sim.World.Diplomacy.GetBreachCount(A));
        Pact.Act(sim, A, DiplomaticAction.Repudiate, clause: TreatyLink(kind, A, B), treaty: Treaty);
        Assert.Equal(1, sim.World.Diplomacy.GetBreachCount(A));
        Declare(sim);
        Assert.True(sim.World.Wars.AtWar(A, B));
    }

    [Fact]
    public void AClaimMustBelongToTheAttackerAtThisSpecificStop()
    {
        var sim = Initial();
        Assert.False(sim.Submit(Opening(sim, WarGround.ImperialMandate)).IsValid);
        Assert.False(sim.Submit(Opening(sim, WarGround.Retaliation)).IsValid);
        var snapshot = sim.World.CaptureSnapshot();
        var noClaim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Geography = snapshot.Geography with
            {
                Locations = snapshot.Geography.Locations.Select(l => l.StopId == Objective
                    ? l with { Claims = [new(C, ClaimStrength.Strong, "third party")] }
                    : l with { Claims = [new(A, ClaimStrength.Strong, "out of scope")] }).ToArray(),
            },
        }));
        Assert.False(noClaim.Submit(Opening(noClaim, WarGround.TerritorialClaim)).IsValid);
        Declare(noClaim);
        var result = Declare(sim, WarGround.TerritorialClaim);
        Assert.Equal(ClaimStrength.Pressed, result.Decision.Evidence.Claim);
        Assert.Equal(1, sim.World.Wars.GetLegitimacy(A));
        Assert.Equal(-2, noClaim.World.Wars.GetLegitimacy(A));
        Assert.Equal(B, sim.World.Geography.ControllerAt(Objective));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ImperialAuthorityRequiresAnAcceptedAppointmentAtTheObjective(bool matching)
    {
        var sim = Initial();
        SeatWitness(sim, A);
        var institution = ImperialInstitution.Create(Imperial.InstitutionId, RulerC, Court(A), Map.A, Imperial.Seal);
        var instrument = new ImperialInstrument(1, Imperial.Appointment, ImperialGrantKind.TerritorialAppointment,
            new("loc:war/appointment"), matching ? Objective : Map.C);
        sim = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot() with
        {
            Imperial = new(1, institution, [instrument], []),
        }));
        Imperial.Decide(sim, RulerC, ImperialAction.Issue, instrument.InstrumentId, RulerA, Witness(A), Gatekeeper(A));
        Imperial.Decide(sim, Witness(A), ImperialAction.Attest);
        Imperial.Decide(sim, Gatekeeper(A), ImperialAction.Deliver);
        Assert.False(sim.Submit(Opening(sim, WarGround.ImperialMandate)).IsValid);
        Imperial.Decide(sim, RulerA, ImperialAction.Comply);
        if (!matching)
        {
            Assert.False(sim.Submit(Opening(sim, WarGround.ImperialMandate)).IsValid);
            return;
        }
        var claim = sim.World.Imperial.GetClaim(Objective)!;
        Assert.Equal(RulerA, claim.AppointeeId);
        Assert.Equal(claim.ClaimId, Declare(sim, WarGround.ImperialMandate).Decision.Evidence.AppointmentId);
        Assert.Equal(B, sim.World.Geography.ControllerAt(Objective));
    }

    [Fact]
    public void ALastMinutePeaceTreatyStopsAQueuedDeclarationUntilItIsRepudiated()
    {
        var sim = Initial();
        var obligation = TreatyLink(TreatyClauseKind.Peace, A, B);
        Pact.Act(sim, A, DiplomaticAction.Propose, new(1, [A, B], [obligation]), treaty: Treaty);
        var declaration = Opening(sim);
        Submit(sim, declaration);
        Submit(sim, Pact.Order(sim, B, DiplomaticAction.Ratify, treaty: Treaty) with { Priority = -1 });
        var events = sim.ResolveTurn();
        Assert.IsType<DiplomaticResolvedEventPayload>(events[0].Payload);
        Assert.Equal(declaration.CommandId, events[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Empty(sim.World.Wars.GetWarIds());
        Assert.Equal(0, sim.World.Wars.GetLegitimacy(A));
        Assert.False(sim.Submit(Opening(sim)).IsValid);
        Pact.Act(sim, A, DiplomaticAction.Repudiate, clause: obligation, treaty: Treaty);
        Submit(sim, Opening(sim));
        Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
    }

    [Fact]
    public void WarReviewsTreatRatifiedPeaceAndThirdPartyOccupationAsDistinctOutcomes()
    {
        var peace = Initial();
        Declare(peace);
        var obligation = TreatyLink(TreatyClauseKind.Peace, B, A);
        Pact.Act(peace, A, DiplomaticAction.Propose, new(1, [A, B], [obligation]), treaty: Treaty);
        Submit(peace, Pact.Order(peace, B, DiplomaticAction.Ratify, treaty: Treaty));
        var events = peace.ResolveTurn();
        Assert.Single(events, e => e.Phase == ResolutionPhase.WarReview);
        Assert.Equal(WarStatus.Settled, Current(peace).Status);
        Assert.Equal(WarExit.TreatyPeace, Current(peace).Exit);
        Assert.False(peace.World.Wars.AtWar(A, B));
        Assert.Empty(peace.ResolveTurn());

        var conquest = Engaged();
        var control = CampaignCommand.Create(new("command:war/claim-stop"), conquest.World.Entities.Single().Id,
            conquest.World.Calendar.Date, new ChangeControlCommandPayload(Objective, C, Gatekeeper(C), 600, [], false),
            ResolutionPhase.EndOfDay, int.MaxValue);
        Submit(conquest, control);
        events = conquest.ResolveTurn();
        Assert.IsType<ControlChangedEventPayload>(events[0].Payload);
        var review = Assert.Single(events, e => e.Phase == ResolutionPhase.WarReview);
        Assert.Equal(WarSystem.ReviewActor, Assert.IsType<WarResolvedEventPayload>(review.Payload).Decision.ActorId);
        Assert.Equal(WarStatus.Lapsed, Current(conquest).Status);
        Assert.Equal(WarExit.SeatChanged, Current(conquest).Exit);
        Assert.Null(Current(conquest).Result);
        Assert.Equal(C, conquest.World.Geography.ControllerAt(Objective));
        Assert.False(conquest.Submit(Order(conquest, A, Act.Resolve)).IsValid);
        Assert.Empty(conquest.ResolveTurn());
    }

    [Fact]
    public void ExpirationAtTheDeadlineClosesOnceWithoutAForcedVictory()
    {
        var sim = Initial();
        var start = sim.World.Calendar.Date;
        Declare(sim);
        var end = start.AddDays(WarSystem.CampaignDays);
        Assert.Equal(end, Current(sim).ExpiresOn);
        var review = CampaignCommand.Create(WarSystem.ReviewId(end, Id), WarSystem.ReviewActor, end,
            new WarCommandPayload(Act.Review, Id, A, Current(sim).Revision), ResolutionPhase.WarReview);
        Assert.False(sim.Submit(review).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Act.Commit, ArmyA) with { CommandId = review.CommandId }).IsValid);
        List<CampaignEvent> events = [];
        while (sim.World.Calendar.Date.CompareTo(end) <= 0) events.AddRange(sim.ResolveTurn());
        var closed = Assert.Single(events);
        Assert.Equal(end, closed.ResolutionDate);
        Assert.Equal(ResolutionPhase.WarReview, closed.Phase);
        Assert.Equal(review.CommandId, closed.CausalId);
        Assert.Equal(WarStatus.Lapsed, Current(sim).Status);
        Assert.Equal(WarExit.Expired, Current(sim).Exit);
        Assert.Equal(B, sim.World.Geography.ControllerAt(Objective));
        Assert.Empty(sim.ResolveTurn());
    }

    [Fact]
    public void ASecretAssignmentProvidesNoPretextButExposureCreatesAGrievanceForTheTarget()
    {
        var sim = Initial();
        var source = new EntityId("command:war/spy");
        var mission = EspionageSystem.MissionId(B, source);
        void Spy(EntityId actor, SpyAction action)
        {
            var request = new EspionageCommandPayload(action, mission,
                sim.World.Espionage.GetMission(mission)?.RevisionFor(action) ?? 0,
                action == SpyAction.Recruit ? new(1, B, A, CommanderB, Map.A, SpyCover.Courier) : null);
            var order = CampaignCommand.Create(action == SpyAction.Recruit ? source : new($"command:war/spy/{(int)action}"),
                actor, sim.World.Calendar.Date, request);
            Submit(sim, order);
            Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }
        Spy(RulerB, SpyAction.Recruit);
        Spy(CommanderB, SpyAction.Accept);
        Spy(CommanderB, SpyAction.OfferDouble);
        Assert.False(sim.Submit(Opening(sim, WarGround.Retaliation)).IsValid);
        Spy(RulerA, SpyAction.Expose);
        Assert.Equal(1, Declare(sim, WarGround.Retaliation).Decision.Evidence.Grievances);
        Assert.Equal(B, sim.World.Geography.ControllerAt(Objective));
    }
}
