using System.Text.Json;
using static Simulation.Core.DiplomaticAction;
using static Simulation.Core.TreatyClauseKind;
using static Simulation.Core.ObligationStatus;
using People = Simulation.Core.Tests.SubfactionDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;

namespace Simulation.Core.Tests;

public sealed class DiplomaticDecisionTests
{
    internal static readonly EntityId A = Map.FactionOne;
    internal static readonly EntityId B = Map.FactionTwo;
    internal static readonly EntityId C = new("faction:test/three");
    internal static readonly EntityId Id = new("treaty:test/river");
    internal static readonly EntityId Second = new("treaty:test/hill");
    internal static readonly TreatyClause Pledge = new(1, new("clause:test/pledge"), WarContribution, B, A, true, 40);
    internal static readonly TreatyClause Supply = new(1, new("clause:test/supply"), SupplyAccess, A, B, true, SubjectId: Map.B);
    internal static readonly TreatyClause Aid = new(1, new("clause:test/aid"), WarContribution, C, A, true, 10);
    internal static readonly TreatyClause Truce = new(1, new("clause:test/truce"), NoSeparatePeace, B, A, true);
    internal static readonly TreatyClause Surety = new(1, new("clause:test/surety"), Guarantee, C, A, true, 40, Pledge.ClauseId);
    internal static readonly TreatyClause Tax = new(1, new("clause:test/tax"), Tribute, B, A, true, 40);
    internal static readonly CoalitionCharter Charter = new(1, new("coalition:test/crossing"), A, Map.C, B,
        CaptivePolicy.Exchange, WithdrawalRule.AfterContribution);

    internal static TreatyTerms Pact() => new(1, [C, A, B], [Supply, Pledge, Truce, Aid, Surety], Charter);
    internal static TreatyTerms Pair(params TreatyClause[] clauses) => new(1, [B, A], clauses);
    internal static TreatyAgreement Accord(CampaignSimulation sim) => sim.World.Diplomacy.GetAgreement(Id)!;
    internal static TreatyObligation Promise(CampaignSimulation sim, TreatyClause clause) =>
        Accord(sim).Obligations.Single(o => o.Clause.ClauseId == clause.ClauseId);
    internal static EntityId Leader(EntityId faction) => faction == A ? People.Ruler : faction == B ? People.Leader : People.RightLeader;

    internal static CampaignSimulation Create()
    {
        var initial = People.Create().World.CaptureSnapshot();
        EntityId[] factions = [A, B, C];
        var roster = new PoliticalWorldSnapshot(1,
            factions.Select(f => new FactionState(1, f, new($"loc:test/{f.Value.Split('/')[1]}"), Leader(f))).ToArray(), [],
            [new(1, People.Ruler, A, null), new(1, People.Leader, B, null), new(1, People.RightLeader, C, null),
                new(1, People.Steward, A, null), new(1, People.RightSteward, B, null), new(1, People.Outsider, C, null)], []);
        return new(WorldState.Restore(initial with
        {
            Politics = roster,
            Entities = SyntheticSimulation.CreateWorld(1, 42).Entities,
            Diplomacy = new(1, [new(1, C, 80), new(1, B, 50), new(1, A, 30)], []),
        }));
    }

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId faction, DiplomaticAction action,
        TreatyTerms? terms = null, TreatyClause? clause = null, EntityId? treaty = null, int priority = 0)
    {
        var id = treaty ?? Id;
        var revision = sim.World.Diplomacy.GetAgreement(id)?.Revision ?? 0;
        return CampaignCommand.Create(new($"command:test/{id.Value.Split('/')[1]}/{faction.Value.Split('/')[1]}/{(int)action}/{revision}"),
            Leader(faction), sim.World.Calendar.Date,
            new DiplomaticCommandPayload(id, faction, action, revision, terms, clause?.ClauseId), priority: priority);
    }

    internal static void Submit(CampaignSimulation sim, CampaignCommand command)
    {
        var result = sim.Submit(command);
        Assert.True(result.IsValid, string.Join(", ", result.Issues.Select(i => i.Message)));
    }

    internal static DiplomaticResolvedEventPayload Act(CampaignSimulation sim, EntityId faction, DiplomaticAction action,
        TreatyTerms? terms = null, TreatyClause? clause = null, EntityId? treaty = null)
    {
        var order = Order(sim, faction, action, terms, clause, treaty);
        Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        Assert.Equal(DiplomaticSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        return Assert.IsType<DiplomaticResolvedEventPayload>(item.Payload);
    }

    internal static CampaignSimulation League()
    {
        var sim = Create();
        Act(sim, A, Propose, Pact());
        Act(sim, B, Ratify);
        Act(sim, C, Ratify);
        return sim;
    }

    [Fact]
    public void CompetingSignaturesAdvanceOneRevisionAndRequireAFreshFinalOrder()
    {
        var sim = Create();
        Act(sim, A, Propose, Pact());
        var late = Order(sim, B, Ratify);
        var first = Order(sim, C, Ratify, priority: -1);
        Submit(sim, late);
        Submit(sim, first);
        var changes = sim.ResolveTurn();
        Assert.Equal(first.CommandId, changes[0].CausalId);
        Assert.IsType<DiplomaticResolvedEventPayload>(changes[0].Payload);
        Assert.Equal(late.CommandId, changes[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(changes[1].Payload);
        Assert.Equal(2, Accord(sim).Revision);
        Assert.Equal(B, Assert.Single(Accord(sim).Parties, p => !p.Ratified).FactionId);
        Assert.False(sim.Submit(late with { IssuedDate = sim.World.Calendar.Date }).IsValid);
        Assert.Equal(TreatyStatus.Active, Act(sim, B, Ratify).Status);
    }

    [Fact]
    public void CounterofferRequiresFreshSignaturesAndEarlyClausesGiveNoRights()
    {
        var sim = Create();
        var state = sim.World.Diplomacy;
        Act(sim, A, Propose, Pact());
        Assert.False(sim.Submit(Order(sim, A, Ratify)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Counter, Pact())).IsValid);
        Assert.False(sim.Submit(Order(sim, B, Pay, clause: Pledge)).IsValid);
        Act(sim, B, Ratify);
        Assert.False(state.HasRight(SupplyAccess, A, B, Map.B));
        var terms = new TreatyTerms(1, [C, B, A], [Aid, Truce, Pledge, Supply], Charter);
        Act(sim, C, Counter, terms);
        Assert.Equal(C, Assert.Single(Accord(sim).Parties, p => p.Ratified).FactionId);
        Assert.Equal(1, Accord(sim).CounterCount);
        Act(sim, B, Ratify);
        Assert.All(Accord(sim).Obligations, o => Assert.Equal(Proposed, o.Status));
        Act(sim, A, Ratify);
        Assert.True(state.HasRight(SupplyAccess, A, B, Map.B));
        Assert.False(state.HasRight(SupplyAccess, B, A, Map.B));
        Assert.False(state.HasRight(SupplyAccess, A, B, Map.C));
        Assert.False(sim.Submit(Order(sim, A, Reject)).IsValid);
    }

    [Fact]
    public void PaidPledgesAreConservedAndJointPeaceReleasesAccessWithoutTransferringATerritory()
    {
        var sim = League();
        var d = sim.World.Diplomacy;
        var original = sim.World.CaptureSnapshot();
        Assert.False(sim.Submit(Order(sim, B, Withdraw)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Pay, clause: Pledge)).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Pay, clause: Surety)).IsValid);
        Act(sim, B, Pay, clause: Pledge);
        Assert.Equal(Released, Promise(sim, Surety).Status);
        Assert.False(sim.Submit(Order(sim, B, Pay, clause: Pledge)).IsValid);
        Act(sim, C, Pay, clause: Aid);
        Assert.Equal(50, Accord(sim).CoalitionFund);
        Assert.Equal(160, Accord(sim).CoalitionFund + d.GetBalance(A) + d.GetBalance(B) + d.GetBalance(C));
        Act(sim, C, Withdraw);
        Assert.Equal(80, Accord(sim).Cohesion);
        Assert.False(sim.Submit(Order(sim, C, VotePeace)).IsValid);
        Act(sim, A, VotePeace);
        Assert.True(d.HasRight(SupplyAccess, A, B, Map.B));
        Assert.False(sim.Submit(Order(sim, A, VotePeace)).IsValid);
        Assert.Equal(TreatyStatus.Settled, Act(sim, B, VotePeace).Status);
        Assert.False(d.HasRight(SupplyAccess, A, B, Map.B));
        Assert.Equal(Fulfilled, Promise(sim, Pledge).Status);
        var final = sim.World.CaptureSnapshot();
        Assert.Equal(JsonSerializer.Serialize(original.Geography), JsonSerializer.Serialize(final.Geography));
        Assert.Equal(JsonSerializer.Serialize(original.SubfactionGovernance), JsonSerializer.Serialize(final.SubfactionGovernance));
        Assert.Equal(JsonSerializer.Serialize(original.CharacterResources), JsonSerializer.Serialize(final.CharacterResources));
    }

    [Fact]
    public void SeparatePeaceBreaksAllyPledgeActivatesSuretyAndDamagesFutureNegotiations()
    {
        var sim = League();
        var d = sim.World.Diplomacy;
        var baseline = d.Evaluate(Id, A);
        Act(sim, C, Pay, clause: Aid);
        var broken = Act(sim, B, SeparatePeace);
        Assert.Equal(new[] { Pledge.ClauseId, Truce.ClauseId }, broken.BreachedClauses);
        Assert.Equal(20, broken.Cohesion);
        Assert.Equal(2, d.GetBreachCount(B));
        Assert.True(d.Evaluate(Id, A).Score < baseline.Score);
        Assert.Equal(Binding, Promise(sim, Surety).Status);
        Assert.False(d.HasRight(SupplyAccess, A, B, Map.B));
        Assert.False(sim.Submit(Order(sim, B, Pay, clause: Pledge)).IsValid);
        Act(sim, C, Pay, clause: Surety);
        Assert.Equal(50, Accord(sim).CoalitionFund);
        Assert.Equal(30, d.GetBalance(C));
        Assert.Equal(50, d.GetBalance(B));
        Assert.Equal(30, d.GetBalance(A));
    }

    [Fact]
    public void NonpaymentIsReviewedOnceAndGuarantorHasItsOwnDeadline()
    {
        var sim = League();
        Act(sim, C, Pay, clause: Aid);
        var due = Promise(sim, Pledge).DueOn!.Value;
        List<CampaignEvent> events = [];
        while (sim.World.Calendar.Date.CompareTo(due) <= 0) events.AddRange(sim.ResolveTurn());
        var review = Assert.Single(events);
        Assert.Equal(ResolutionPhase.DiplomaticReview, review.Phase);
        Assert.Equal(due, review.ResolutionDate);
        Assert.Equal(Breached, Promise(sim, Pledge).Status);
        Assert.Equal(due.AddDays(DiplomaticSystem.PaymentDays), Promise(sim, Surety).DueOn);
        while (Promise(sim, Surety).Status == Binding) sim.ResolveTurn();
        Assert.Equal(Breached, Promise(sim, Surety).Status);
        Assert.Equal(40, Accord(sim).Cohesion);
        Assert.Equal(1, sim.World.Diplomacy.GetBreachCount(C));
        Assert.False(sim.Submit(Order(sim, B, Withdraw)).IsValid);
        Assert.Empty(sim.ResolveTurn());
    }

    [Fact]
    public void CompetingPaymentsCannotDoubleSpendOrOverdrawTheFaction()
    {
        var sim = Create();
        var tax2 = Tax with { ClauseId = new("clause:test/tax2") };
        Act(sim, A, Propose, Pair(Tax));
        Act(sim, B, Ratify);
        Act(sim, A, Propose, Pair(tax2), treaty: Second);
        Act(sim, B, Ratify, treaty: Second);
        Submit(sim, Order(sim, B, Pay, clause: Tax));
        Submit(sim, Order(sim, B, Pay, clause: tax2, treaty: Second, priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<DiplomaticResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(10, sim.World.Diplomacy.GetBalance(B));
        Assert.Equal(70, sim.World.Diplomacy.GetBalance(A));
        Assert.False(sim.World.Diplomacy.Evaluate(Id, B).Affordable);
        Assert.Equal(Binding, Promise(sim, Tax).Status);
        Assert.Equal(Fulfilled, Assert.Single(sim.World.Diplomacy.GetAgreement(Second)!.Obligations).Status);
    }

    [Fact]
    public void RejectionAndExpirationLeaveNoObligationAndNoReusableTreatyId()
    {
        var sim = Create();
        Act(sim, A, Propose, Pair(Tax));
        Act(sim, B, Reject);
        Assert.Equal(TreatyStatus.Rejected, Accord(sim).Status);
        Assert.False(sim.Submit(Order(sim, A, Propose, Pair(Tax)) with
        {
            Payload = new DiplomaticCommandPayload(Id, A, Propose, 0, Pair(Tax)),
            CommandId = new("command:test/reuse"),
        }).IsValid);
        Act(sim, A, Propose, Pair(Supply), treaty: Second);
        for (int i = 0; i < 10; i++) sim.ResolveTurn();
        Assert.Equal(TreatyStatus.Expired, sim.World.Diplomacy.GetAgreement(Second)!.Status);
        Assert.Equal(50, sim.World.Diplomacy.GetBalance(B));
        Assert.False(sim.Submit(Order(sim, B, Ratify, treaty: Second)).IsValid);
    }

    [Fact]
    public void NoCircularVassalageOrConflictingOverlordsAndRepudiationReleasesTheVassal()
    {
        var sim = Create();
        var oath = new TreatyClause(1, new("clause:test/oath"), Vassalage, A, B, true);
        var rival = oath with { ClauseId = new("clause:test/rival"), ToFactionId = C };
        var reverse = oath with { ClauseId = new("clause:test/reverse"), FromFactionId = B, ToFactionId = A };
        Assert.False(sim.Submit(Order(sim, A, Propose, Pair(oath, reverse))).IsValid);
        Act(sim, B, Propose, Pair(oath));
        Act(sim, C, Propose, new(1, [A, C], [rival]), treaty: Second);
        Act(sim, A, Ratify);
        Assert.False(sim.Submit(Order(sim, A, Ratify, treaty: Second)).IsValid);
        Assert.True(sim.World.Diplomacy.HasRight(Vassalage, A, B));
        Act(sim, A, Repudiate, clause: oath);
        Assert.False(sim.World.Diplomacy.HasRight(Vassalage, A, B));
        Act(sim, A, Ratify, treaty: Second);
        Assert.True(sim.World.Diplomacy.HasRight(Vassalage, A, C));
    }

    [Fact]
    public void PersonalUndertakingsRequireBeneficiaryAcknowledgementAndNeverMutateCustodyOrMarriage()
    {
        var sim = Create();
        var original = sim.World.CaptureSnapshot();
        TreatyClause[] promises = [
            new(1, new("clause:test/wedding"), Marriage, A, B, false, 0, People.Steward, People.RightSteward),
            new(1, new("clause:test/hostage"), Hostage, A, B, false, 0, People.Steward),
            new(1, new("clause:test/exchange"), PrisonerExchange, B, A, false, 0, People.RightSteward, People.Steward),
            new(1, new("clause:test/peace"), Peace, A, B, true),
            new(1, new("clause:test/alliance"), Alliance, A, B, true),
            new(1, new("clause:test/recognition"), RecognizeClaim, A, B, true, SubjectId: Map.C),
            new(1, new("clause:test/access"), MilitaryAccess, B, A, true, SubjectId: Map.D),
        ];
        Act(sim, A, Propose, Pair(promises));
        Act(sim, B, Ratify);
        foreach (var clause in promises.Take(3))
        {
            Assert.False(sim.Submit(Order(sim, clause.FromFactionId, Acknowledge, clause: clause)).IsValid);
            Act(sim, clause.ToFactionId, Acknowledge, clause: clause);
            Assert.Equal(Fulfilled, Promise(sim, clause).Status);
        }
        foreach (var c in promises.Skip(3))
            Assert.True(sim.World.Diplomacy.HasRight(c.Kind, c.FromFactionId, c.ToFactionId, c.SubjectId));
        var result = sim.World.CaptureSnapshot();
        Assert.Equal(JsonSerializer.Serialize(original.Characters), JsonSerializer.Serialize(result.Characters));
        Assert.Equal(JsonSerializer.Serialize(original.CharacterMarriages), JsonSerializer.Serialize(result.CharacterMarriages));
        Assert.Equal(JsonSerializer.Serialize(original.Geography), JsonSerializer.Serialize(result.Geography));
    }

    [Fact]
    public void ARepudiationIsNotAContributionAndUnanimityCannotBeBypassedBySeparatePeace()
    {
        var sim = League();
        Act(sim, B, Repudiate, clause: Pledge);
        Assert.False(sim.Submit(Order(sim, B, Withdraw)).IsValid);
        Assert.True(sim.Submit(Order(sim, B, SeparatePeace)).IsValid);

        var joint = Create();
        var terms = new TreatyTerms(1, [A, B], [Pledge], Charter with { Withdrawal = WithdrawalRule.JointPeaceOnly });
        Act(joint, A, Propose, terms);
        Act(joint, B, Ratify);
        Act(joint, B, Pay, clause: Pledge);
        Assert.False(joint.Submit(Order(joint, B, Withdraw)).IsValid);
        Assert.False(joint.Submit(Order(joint, B, SeparatePeace)).IsValid);
        Act(joint, A, VotePeace);
        Assert.Equal(TreatyStatus.Settled, Act(joint, B, VotePeace).Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DeathOfAHostagePreventsProposalRatificationOrAcknowledgement(int stage)
    {
        var sim = Create();
        var hostage = new TreatyClause(1, new("clause:test/guest"), Hostage, A, B, false, SubjectId: People.Steward);
        if (stage >= 1) Act(sim, A, Propose, Pair(hostage));
        if (stage == 2) Act(sim, B, Ratify);
        Submit(sim, CampaignCommand.Create(new("command:test/death"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ResolveCharacterDeathAction(People.Steward, CharacterConditionState.Default))));
        var events = sim.ResolveTurn();
        Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);
        if (stage == 0) Assert.False(sim.Submit(Order(sim, A, Propose, Pair(hostage))).IsValid);
        if (stage == 1) Assert.Equal(TreatyStatus.Cancelled, Accord(sim).Status);
        if (stage == 2) Assert.False(sim.Submit(Order(sim, B, Acknowledge, clause: hostage)).IsValid);
        WorldState.Restore(sim.World.CaptureSnapshot());
    }

    [Fact]
    public void CounterLimitAndPersistentClauseIdsCannotBeResetByChangingTheIssuer()
    {
        var sim = Create();
        Act(sim, A, Propose, Pair(Tax));
        Assert.False(sim.Submit(Order(sim, B, Counter, Pair(Tax with { Amount = 1 }))).IsValid);
        Act(sim, B, Counter, Pair(Supply));
        Act(sim, A, Counter, Pair(Tax));
        Act(sim, B, Counter, Pair(Supply));
        Assert.Equal(DiplomaticSystem.MaxCounters, Accord(sim).CounterCount);
        Assert.False(sim.Submit(Order(sim, A, Counter, Pair(Tax))).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Propose, Pair(Tax), treaty: Second)).IsValid);
    }

    [Fact]
    public void InvalidClausesAndSystemImpersonationNeverReachTheLedger()
    {
        var sim = Create();
        var invalid = new TreatyTerms[] {
            new(1, [A, A, B], [Tax]), Pair(Tax, Tax), Pair(), Pair(Tax with { Amount = -1 }),
            Pair(Tax with { ClauseId = new("office:fake") }), Pair(Tax with { FromFactionId = A }),
            Pair(Supply with { SubjectId = new("stop:test/missing") }), Pair(Pledge), Pair(Truce),
            new(1, [A, B, C], [Tax]), Pair(Tax with { CounterpartId = People.Leader }),
            new(1, [A,B,C], [Aid, Pledge, Surety with { Amount = 41 }], Charter),
            new(1, [A,B,C], [Aid, Pledge], Charter with { LeaderFactionId = C }),
            new(1, [A,B,C], [Aid, Pledge], Charter with { Withdrawal = (WithdrawalRule)123 }),
            Pair(Enumerable.Range(0, 17).Select(i => Tax with { ClauseId = new($"clause:test/t{i}") }).ToArray()),
        };
        foreach (var terms in invalid) Assert.False(sim.Submit(Order(sim, A, Propose, terms)).IsValid);
        var valid = Order(sim, A, Propose, Pact());
        Assert.False(sim.Submit(valid with { IssuingActor = People.Steward }).IsValid);
        Assert.False(sim.Submit(valid with { CommandId = DiplomaticSystem.ReviewId(sim.World.Calendar.Date, Id) }).IsValid);
        Assert.False(sim.Submit(valid with { Phase = ResolutionPhase.DiplomaticReview }).IsValid);
        Assert.False(sim.Submit(valid with { Payload = new DiplomaticCommandPayload(Id, A, Review, 1) }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Empty(sim.World.Diplomacy.CaptureSnapshot().Ledger);
    }
}
