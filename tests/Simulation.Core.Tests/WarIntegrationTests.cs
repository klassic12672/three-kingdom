using static Simulation.Core.Tests.WarDecisionTests;
using Act = Simulation.Core.WarAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;

namespace Simulation.Core.Tests;

public sealed class WarIntegrationTests
{
    private static void Defection(CampaignSimulation sim, EntityId from, EntityId to, CrisisAction action)
    {
        var source = new EntityId("command:war/turncoat");
        var id = CrisisSystem.CrisisId(Commander(from), source);
        var actor = action switch
        {
            CrisisAction.OpenGate => Gatekeeper(from),
            CrisisAction.Attest => Witness(from),
            CrisisAction.Admit => Ruler(to),
            _ => Commander(from),
        };
        CrisisPlan? plan = action == CrisisAction.Organize ? new(1, CrisisKind.Defection, Army(from), Witness(from), null, to) : null;
        var revision = sim.World.Crises.GetCrisis(id)?.Revision ?? 0;
        var command = CampaignCommand.Create(plan is null ? new($"command:war/turncoat/{revision}") : source, actor,
            sim.World.Calendar.Date, new CrisisCommandPayload(action, id, revision, plan));
        Submit(sim, command);
        Assert.IsType<CrisisResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
    }

    private static void Prepare(CampaignSimulation sim, EntityId from, EntityId to)
    {
        foreach (var step in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest, CrisisAction.Admit })
            Defection(sim, from, to, step);
    }

    internal static CampaignSimulation Turncoat(bool ordered = true)
    {
        var sim = Initial(attack: 2_000, ally: 3_000);
        SeatWitness(sim, C);
        Alliance(sim);
        Declare(sim);
        CommitPrincipals(sim);
        Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
        Decide(sim, C, Act.Join, ArmyC, aim: WarAim.Assist);
        Prepare(sim, C, B);
        Decide(sim, A, Act.BeginBattle);
        if (ordered) Decide(sim, C, Act.Fight);
        Defection(sim, C, B, CrisisAction.Launch);
        return sim;
    }

    [Fact]
    public void AChangedFlagCannotTurnSilenceIntoAnAttack()
    {
        var sim = Turncoat(ordered: false);
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        var outcome = Decide(sim, A, Act.Resolve).Result.Result!;
        var row = outcome.Performance.Single(p => p.ArmyId == ArmyC);
        Assert.Equal(FieldDisposition.Defected, row.Disposition);
        Assert.Null(row.FightingSide);
        Assert.Equal(0, row.StrengthCommitted);
        Assert.Equal(WarSide.Attack, outcome.Winner);
    }

    [Fact]
    public void OpposingPrincipalsCannotDiscoverASecretCallByGuessingAnotherTreaty()
    {
        static ValidationIssue Response(bool invited)
        {
            var sim = Initial();
            Alliance(sim);
            Declare(sim);
            if (invited) Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
            var result = sim.Submit(Order(sim, B, Act.CallAlly, ally: C, treaty: new("treaty:test/missing")));
            Assert.False(result.IsValid);
            return Assert.Single(result.Issues);
        }
        Assert.Equal(Response(false), Response(true));
    }

    [Fact]
    public void PeaceOnDayEightyFourCannotStartAnExpiredArmistice()
    {
        var sim = Mobilized(withAlly: true);
        var end = Current(sim).ExpiresOn;
        while (sim.World.Calendar.Date.AddDays(12).CompareTo(end) < 0) sim.ResolveTurn();
        var peace = new EntityId("treaty:war/deadline");
        var terms = new TreatyTerms(1, [A, B], [TreatyLink(TreatyClauseKind.Peace, A, B)]);
        Pact.Act(sim, A, DiplomaticAction.Propose, terms, treaty: peace);
        Submit(sim, Pact.Order(sim, B, DiplomaticAction.Ratify, treaty: peace) with { IssuedDate = end });
        while (sim.World.Calendar.Date.CompareTo(end) <= 0) sim.ResolveTurn();
        Assert.Equal(WarStatus.Lapsed, Current(sim).Status);
        Assert.Equal(WarExit.Expired, Current(sim).Exit);
        Assert.Equal(TreatyStatus.Active, sim.World.Diplomacy.GetAgreement(peace)!.Status);
        Assert.Empty(new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot())).ResolveTurn());
    }

    [Fact]
    public void CharterTermsCannotBeChosenBySortingRivalAgreements()
    {
        var fourth = new EntityId("faction:test/fourth");
        var ruler = Witness(B);
        var initial = Initial().World.CaptureSnapshot();
        var politics = initial.Politics;
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Politics = politics with
            {
                Factions = [.. politics.Factions, new(1, fourth, new("loc:test/fourth"), ruler)],
                Memberships = politics.Memberships.Select(m => m.CharacterId == ruler ? m with { FactionId = fourth } : m).ToArray(),
            },
            Diplomacy = initial.Diplomacy with { Funds = [.. initial.Diplomacy.Funds, new(1, fourth, 100)] },
        }));
        Coalition(sim);
        var second = new EntityId("treaty:test/second-league");
        var debt = Aid with { ClauseId = new("clause:war/other"), FromFactionId = fourth };
        var terms = new TreatyTerms(1, [A, fourth], [debt], new(1, new("coalition:war/second"),
            A, Objective, fourth, CaptivePolicy.Exchange, WithdrawalRule.AfterContribution));
        Pact.Act(sim, A, DiplomaticAction.Propose, terms, treaty: second);
        foreach (var action in new[] { DiplomaticAction.Ratify, DiplomaticAction.Pay })
        {
            var revision = sim.World.Diplomacy.GetAgreement(second)!.Revision;
            Submit(sim, CampaignCommand.Create(new($"command:war/foreign/{revision}"), ruler, sim.World.Calendar.Date,
                new DiplomaticCommandPayload(second, fourth, action, revision, ClauseId: action == DiplomaticAction.Pay ? debt.ClauseId : null)));
            Assert.IsType<DiplomaticResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }
        Declare(sim);
        Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
        Assert.False(sim.Submit(Order(sim, A, Act.CallAlly, ally: fourth, treaty: second)).IsValid);
        Decide(sim, C, Act.Decline);
        Assert.True(sim.Submit(Order(sim, A, Act.CallAlly, ally: fourth, treaty: second)).IsValid);
    }

    [Fact]
    public void APreparedDefectionDuringBattleChangesTheOutcomeWithoutASecondArmy()
    {
        var sim = Turncoat();
        var initial = Current(sim).Setup!;
        var original = Assert.Single(initial.Contingents, x => x.CommanderId == CommanderC);
        Assert.Equal(C, original.FactionId);
        Assert.Equal(WarSide.Attack, original.Side);
        Assert.Equal(B, sim.World.Crises.GetMilitaryAllegiance(CommanderC));
        Assert.Equal(C, sim.World.Politics.GetMembership(CommanderC)!.FactionId);
        Assert.Equal(B, sim.World.Geography.ControllerAt(Map.C));
        Assert.False(sim.Submit(Order(sim, C, Act.Withdraw)).IsValid);

        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        foreach (var branch in new[] { sim, replay })
        {
            Decide(branch, A, Act.Fight);
            Decide(branch, B, Act.Fight);
            var result = Decide(branch, B, Act.Resolve).Result.Result!;
            Assert.Equal(WarSide.Defense, result.Winner);
            Assert.Equal(2_000, result.AttackStrength);
            Assert.Equal(4_500, result.DefenseStrength);
            Assert.Equal(3, result.Performance.Select(p => p.ArmyId).Distinct().Count());
            var turncoat = Assert.Single(result.Performance, p => p.ArmyId == ArmyC);
            Assert.Equal(FieldDisposition.Defected, turncoat.Disposition);
            Assert.Equal(WarSide.Defense, turncoat.FightingSide);
            Assert.Equal(3_000, turncoat.StrengthCommitted);
            Assert.True(branch.World.Wars.GetPrestige(CommanderC) < 0);
            Assert.Equal(CommanderA, result.Capture!.PrisonerId);
            Assert.Equal(B, branch.World.Geography.ControllerAt(Objective));
            Assert.Equal(WarSide.Attack, Assert.Single(Current(branch).Setup!.Contingents, c => c.ArmyId == ArmyC).Side);
        }
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
    }

    [Fact]
    public void TheNewOwnerOfADefectedSeatCanDefendItAndLoseItThroughWar()
    {
        var sim = Initial(attack: 5_000, defense: 3_000);
        SeatWitness(sim, B);
        Prepare(sim, B, C);
        Defection(sim, B, C, CrisisAction.Launch);
        Assert.False(sim.Submit(Opening(sim)).IsValid);
        var order = Opening(sim);
        Submit(sim, order with { Payload = new WarCommandPayload(Act.Declare, Id, A, 0, new(1, C, Objective, WarGround.Conquest)) });
        Assert.Single(sim.ResolveTurn());
        Decide(sim, A, Act.Commit, ArmyA);
        Decide(sim, C, Act.Commit, ArmyB);
        Decide(sim, A, Act.BeginBattle);
        Decide(sim, A, Act.Fight);
        Submit(sim, Order(sim, C, Act.Fight) with { IssuingActor = CommanderB });
        Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var result = Decide(sim, A, Act.Resolve).Result.Result!;
        Assert.Equal(A, result.ControllerId);
        var snapshot = sim.World.CaptureSnapshot();
        Assert.Equal(A, Assert.Single(snapshot.Crises.SeatChanges).ControllerId);
        var restored = WorldState.Restore(snapshot);
        Assert.Equal(A, restored.Geography.ControllerAt(Objective));
        Assert.Equal(C, restored.Crises.GetMilitaryAllegiance(CommanderB));
        Assert.Equal(Gatekeeper(B), restored.Geography.AppointeeAt(Objective));
        var folder = Directory.CreateTempSubdirectory("recapture-");
        try { new SaveStore().SaveAtomic(Path.Combine(folder.FullName, "war.gz"), SaveEnvelope.Create("test", [], sim)); }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void ADefensiveNonAggressionPromiseDoesNotPreventDefendingTheObjective()
    {
        var sim = Initial();
        Bind(sim, TreatyClauseKind.NonAggression, B, A);
        Declare(sim);
        CommitPrincipals(sim);
        Assert.NotNull(Decide(sim, B, Act.BeginBattle).Result.Setup);
        Assert.Equal(0, sim.World.Diplomacy.GetBreachCount(B));
    }

    [Fact]
    public void AnUnansweredCallCanBeRescindedWithoutChargingTheAllyForRefusal()
    {
        var sim = Initial();
        Alliance(sim);
        Declare(sim);
        CommitPrincipals(sim);
        Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
        Decide(sim, A, Act.StandDown, ally: C);
        Assert.Equal(0, sim.World.Wars.GetRefusals(A, C));
        Assert.False(sim.Submit(Order(sim, C, Act.Join, ArmyC, aim: WarAim.Assist)).IsValid);
        Assert.Equal(2, Decide(sim, A, Act.BeginBattle).Result.Setup!.Contingents.Count);
    }

    [Theory]
    [InlineData(Act.Fight)]
    [InlineData(Act.Withdraw)]
    [InlineData(Act.Decline)]
    public void BlindOrdersCannotRevealAnUndisclosedInvitationOrOrderCounter(WarAction action)
    {
        var plain = Engaged();
        var privateWar = Engaged(withAlly: true);
        var invalid = Order(plain, C, action) with
        {
            IssuingActor = Gatekeeper(C),
            IssuedDate = privateWar.World.Calendar.Date,
        };
        var uninvited = plain.Submit(invalid);
        var differentRevision = privateWar.Submit(invalid);
        Assert.False(uninvited.IsValid);
        Assert.False(differentRevision.IsValid);
        Assert.Equal("No campaign decision is available to this character.", Assert.Single(uninvited.Issues).Message);
        Assert.Equal(uninvited.Issues.ToArray(), differentRevision.Issues.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACapturedOrDeadProposerCannotRatifyWithAnOldSignature(bool died)
    {
        var sim = Mobilized();
        Decide(sim, A, Act.ProposePeace, terms: PeaceTerms.KeepControl);
        Submit(sim, Order(sim, B, Act.AcceptPeace));
        ICharacterConditionAction action = died ? new ResolveCharacterDeathAction(RulerA, CharacterConditionState.Default)
            : new EnterCharacterCustodyAction(RulerA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, RulerB);
        Submit(sim, CampaignCommand.Create(new("command:war/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action), priority: -1));
        var changes = sim.ResolveTurn();
        Assert.Single(changes, e => e.Payload is CommandCancelledEventPayload);
        Assert.Single(changes, e => e.Phase == ResolutionPhase.WarReview);
        Assert.True(Current(sim).Active);
        Assert.Null(Current(sim).Proposal);
        Assert.All(Current(sim).Parties, p => Assert.Null(p.PeaceSignerId));
        Assert.Null(WorldState.Restore(sim.World.CaptureSnapshot()).Wars.GetWar(Id)!.Proposal);
    }

    [Fact]
    public void AnIndependentRebelCanDeclareAndCommitOnlyAfterRecognition()
    {
        var sim = CrisisDecisionTests.Ready(CrisisKind.Rebellion);
        var leader = CrisisDecisionTests.Leader;
        var outcome = CrisisDecisionTests.Decide(sim, leader, CrisisAction.Launch);
        var faction = outcome.Result.NewControllerId!.Value;
        var source = new EntityId("command:war/new-realm");
        var id = WarSystem.WarId(faction, source);
        CampaignCommand Declaration() => CampaignCommand.Create(source, leader, sim.World.Calendar.Date,
            new WarCommandPayload(Act.Declare, id, faction, 0, new(1, A, Objective, WarGround.Conquest)));
        Assert.False(sim.Submit(Declaration()).IsValid);
        CrisisDecisionTests.Decide(sim, CrisisDecisionTests.Receiver, CrisisAction.Recognize);
        Submit(sim, Declaration());
        Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Submit(sim, CampaignCommand.Create(new("command:war/new-commitment"), leader, sim.World.Calendar.Date,
            new WarCommandPayload(Act.Commit, id, faction, 1, ArmyId: CrisisDecisionTests.Army)));
        Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(leader, restored.Wars.GetExecutive(faction));
        Assert.Equal(CrisisDecisionTests.Commander,
            restored.Wars.GetWar(id)!.Parties.Single(p => p.FactionId == faction).CommanderId);
        Assert.Equal(A, restored.Politics.GetMembership(leader)!.FactionId);
    }

    [Fact]
    public void BilateralPeaceCannotDisposeOfAnAlliedOccupation()
    {
        var sim = Initial();
        Coalition(sim);
        Declare(sim);
        CommitPrincipals(sim);
        Decide(sim, A, Act.CallAlly, ally: C, treaty: Treaty);
        Decide(sim, C, Act.Join, ArmyC, aim: WarAim.ClaimSeat);
        Decide(sim, A, Act.BeginBattle);
        Decide(sim, C, Act.Fight);
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Withdraw);
        Decide(sim, B, Act.Resolve);
        var terms = new TreatyTerms(1, [A, B], [TreatyLink(TreatyClauseKind.Peace, A, B)]);
        var truce = new EntityId("treaty:war/armistice");
        Pact.Act(sim, A, DiplomaticAction.Propose, terms, treaty: truce);
        Submit(sim, Pact.Order(sim, B, DiplomaticAction.Ratify, treaty: truce));
        Assert.Single(sim.ResolveTurn(), e => e.Phase == ResolutionPhase.WarReview);
        Assert.False(sim.World.Wars.AtWar(A, B));
        Assert.Equal(WarStatus.Armistice, Current(sim).Status);
        Assert.Equal(C, sim.World.Geography.ControllerAt(Objective));
        var next = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        Decide(next, A, Act.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Decide(next, B, Act.AcceptPeace);
        Assert.Equal(C, next.World.Geography.ControllerAt(Objective));
        Decide(next, C, Act.AcceptPeace);
        Assert.Equal(B, next.World.Geography.ControllerAt(Objective));
        Assert.Equal(WarStatus.Settled, Current(next).Status);
    }

    [Fact]
    public void RatifiedBilateralPeaceFinalizesPrincipalOccupation()
    {
        var sim = Engaged();
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Withdraw);
        Decide(sim, A, Act.Resolve);
        var terms = new TreatyTerms(1, [A, B], [TreatyLink(TreatyClauseKind.Peace, A, B)]);
        Pact.Act(sim, A, DiplomaticAction.Propose, terms, treaty: Treaty);
        Submit(sim, Pact.Order(sim, B, DiplomaticAction.Ratify, treaty: Treaty));
        Assert.Single(sim.ResolveTurn(), e => e.Phase == ResolutionPhase.WarReview);
        Assert.Equal(WarStatus.Settled, Current(sim).Status);
        Assert.Equal(A, sim.World.Geography.ControllerAt(Objective));
        Assert.False(sim.World.Geography.Locations.Single(x => x.StopId == Objective).Occupied);
        WorldState.Restore(sim.World.CaptureSnapshot());
    }
}
