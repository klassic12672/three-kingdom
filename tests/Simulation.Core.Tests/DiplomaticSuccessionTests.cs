using Act = Simulation.Core.DiplomaticAction;

namespace Simulation.Core.Tests;

public sealed class DiplomaticSuccessionTests
{
    private static readonly EntityId Home = new("faction:mandate/home");
    private static readonly EntityId Ally = new("faction:mandate/ally");
    private static readonly EntityId Ruler = new("character:mandate/ruler");
    private static readonly EntityId Partner = new("character:mandate/partner");
    private static readonly EntityId Heir = new("character:mandate/heir");
    private static readonly EntityId Other = new("character:mandate/other");
    private static readonly EntityId Treaty = new("treaty:mandate/river");
    private static readonly EntityId Tribute = new("clause:mandate/tribute");
    private static readonly EntityId Truce = new("clause:mandate/truce");

    public enum Lineage { Selected, Disputed, Extinct, Foreign, Regency }

    [Fact]
    public void SelectedHeirCanPayInheritedTributeWithoutBecomingFactionRuler()
    {
        var sim = Start(Lineage.Selected);
        var (resolution, handoff) = ResolveDeath(sim);
        Assert.Equal(SuccessionResolutionStatus.Selected, resolution.Status);
        Assert.Equal(Heir, resolution.SelectedCandidate!.CandidateCharacterId);
        Assert.Equal(resolution.ResolutionId, handoff.ResolutionId);
        Assert.Equal(Heir, handoff.SuccessorId);
        Assert.Equal(Heir, Representative(sim));
        Assert.Equal(Ruler, sim.World.Politics.GetFaction(Home)!.LeaderCharacterId);
        Assert.False(sim.Submit(Payment(sim, Other)).IsValid);
        Assert.False(sim.Submit(Payment(sim, Ruler)).IsValid);

        var restored = RoundTrip(sim);
        foreach (var branch in new[] { sim, restored })
        {
            Assert.Equal(Heir, Representative(branch));
            Submit(branch, Payment(branch, Heir));
            Assert.IsType<DiplomaticResolvedEventPayload>(Assert.Single(branch.ResolveTurn()).Payload);
            Assert.Equal(ObligationStatus.Fulfilled, Obligation(branch, Tribute).Status);
            Assert.Equal(ObligationStatus.Lapsed, Obligation(branch, Truce).Status);
            Assert.Equal(13, branch.World.Diplomacy.GetBalance(Home));
            Assert.Equal(10, branch.World.Diplomacy.GetBalance(Ally));
            Assert.False(branch.Submit(Payment(branch, Heir)).IsValid);
        }
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
            SimulationChecksum.Compute(restored.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(Lineage.Disputed, SuccessionResolutionStatus.Disputed)]
    [InlineData(Lineage.Extinct, SuccessionResolutionStatus.NoSuccessor)]
    [InlineData(Lineage.Foreign, SuccessionResolutionStatus.Selected)]
    [InlineData(Lineage.Regency, SuccessionResolutionStatus.Selected)]
    public void VacancyPreservesInstitutionalDebtButDoesNotLetClaimantsSign(
        Lineage lineage, SuccessionResolutionStatus expected)
    {
        var sim = Start(lineage);
        var (resolution, handoff) = ResolveDeath(sim);
        Assert.Equal(expected, resolution.Status);
        Assert.Equal(lineage == Lineage.Regency, resolution.Regency is not null);
        Assert.Null(handoff.SuccessorId);
        Assert.Null(Representative(sim));
        var restored = RoundTrip(sim);
        Assert.Null(Representative(restored));
        Assert.False(restored.Submit(Payment(restored, Heir)).IsValid);
        Assert.False(restored.Submit(Payment(restored, Other)).IsValid);
        var due = Obligation(restored, Tribute).DueOn!.Value;
        while (restored.World.Calendar.Date.CompareTo(due) <= 0) restored.ResolveTurn();
        Assert.Equal(ObligationStatus.Breached, Obligation(restored, Tribute).Status);
        Assert.Equal(1, restored.World.Diplomacy.GetBreachCount(Home));
        Assert.Equal(20, restored.World.Diplomacy.GetBalance(Home));
        Assert.Equal(3, restored.World.Diplomacy.GetBalance(Ally));
        restored.ResolveTurn();
        Assert.Equal(1, restored.World.Diplomacy.GetBreachCount(Home));
    }

    [Fact]
    public void ReplayingClosedTreatiesStillRejectsPaymentsAfterTheRulersDeath()
    {
        var sim = Start(Lineage.Selected);
        ResolveDeath(sim);
        Submit(sim, Payment(sim, Heir));
        sim.ResolveTurn();
        Submit(sim, CampaignCommand.Create(new("command:mandate/leave"), Partner, sim.World.Calendar.Date,
            new DiplomaticCommandPayload(Treaty, Ally, Act.Withdraw, Agreement(sim).Revision)));
        sim.ResolveTurn();
        Assert.Equal(TreatyStatus.Dissolved, Agreement(sim).Status);
        var original = sim.World.CaptureSnapshot();
        WorldState.Restore(original);
        var forged = original.Diplomacy.Ledger.Where(e => e.Request.Action != Act.Review).Select(e =>
            e.Request.Action is Act.Pay or Act.Withdraw ? e with
            {
                Request = e.Request with { ExpectedRevision = e.Request.ExpectedRevision - 1 },
                ActorId = e.Request.Action == Act.Pay ? Ruler : e.ActorId,
            } : e).ToArray();
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(original with
        {
            Diplomacy = original.Diplomacy with { Ledger = forged },
        }));
    }

    [Fact]
    public void ReplacingTheMandatedHeirWithAnOrdinaryMemberInvalidatesTheLedger()
    {
        var sim = Start(Lineage.Selected);
        ResolveDeath(sim);
        var snapshot = sim.World.CaptureSnapshot();
        var entries = snapshot.Diplomacy.Ledger.ToArray();
        var chosen = Assert.Single(entries[^1].Handoffs);
        entries[^1] = entries[^1] with { Handoffs = [chosen with { SuccessorId = Other }] };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
        {
            Diplomacy = snapshot.Diplomacy with { Ledger = entries },
        }));
    }

    [Fact]
    public void CreditorDeathAlsoEndsThePersonalClauseWithoutForgivingTheDebt()
    {
        var sim = Start(Lineage.Selected);
        Submit(sim, Condition(sim, new ResolveCharacterDeathAction(Partner, CharacterConditionState.Default)));
        var review = Assert.Single(sim.ResolveTurn(), e => e.Phase == ResolutionPhase.DiplomaticReview);
        var handoff = Assert.Single(Assert.IsType<DiplomaticResolvedEventPayload>(review.Payload).Decision.Handoffs);
        Assert.Equal(Ally, handoff.FactionId);
        Assert.Null(handoff.SuccessorId);
        Assert.Equal(ObligationStatus.Lapsed, Obligation(sim, Truce).Status);
        Assert.Equal(ObligationStatus.Binding, Obligation(sim, Tribute).Status);
        Assert.Equal(Ruler, Representative(sim));
        Submit(sim, Payment(sim, Ruler));
        var restored = RoundTrip(sim);
        Assert.IsType<DiplomaticResolvedEventPayload>(Assert.Single(restored.ResolveTurn()).Payload);
        Assert.Equal(10, restored.World.Diplomacy.GetBalance(Ally));
        Assert.Equal(13, restored.World.Diplomacy.GetBalance(Home));
        Assert.Equal(ObligationStatus.Fulfilled, Obligation(restored, Tribute).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureOrDeathBeforeRatificationCancelsTheDraftEvenWithAnHeir(bool death)
    {
        var sim = Start(Lineage.Selected, ratify: false);
        Submit(sim, Ratification(sim));
        ICharacterConditionAction action = death ? Death(sim)
            : new EnterCharacterCustodyAction(Ruler, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Partner);
        Submit(sim, Condition(sim, action));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        var review = Assert.Single(events, e => e.Phase == ResolutionPhase.DiplomaticReview);
        Assert.Equal(TreatyStatus.Cancelled, Assert.IsType<DiplomaticResolvedEventPayload>(review.Payload).Status);
        var restored = RoundTrip(sim);
        Assert.Equal(TreatyStatus.Cancelled, Agreement(restored).Status);
        Assert.False(restored.Submit(Ratification(restored)).IsValid);
        Assert.Equal(20, restored.World.Diplomacy.GetBalance(Home));
    }

    private static (SuccessionResolutionState, TreatyHandoff) ResolveDeath(CampaignSimulation sim)
    {
        var due = Obligation(sim, Tribute).DueOn;
        Submit(sim, Condition(sim, Death(sim)));
        var events = sim.ResolveTurn();
        var review = Assert.Single(events, e => e.Phase == ResolutionPhase.DiplomaticReview);
        var decision = Assert.IsType<DiplomaticResolvedEventPayload>(review.Payload).Decision;
        Assert.Equal(Act.Review, decision.Request.Action);
        Assert.Equal(DiplomaticSystem.ReviewActor, decision.ActorId);
        var handoff = Assert.Single(decision.Handoffs);
        Assert.Equal(Ruler, handoff.PredecessorId);
        Assert.Equal(Home, handoff.FactionId);
        Assert.Equal(TreatyStatus.Active, Agreement(sim).Status);
        Assert.Equal(ObligationStatus.Lapsed, Obligation(sim, Truce).Status);
        Assert.Equal(ObligationStatus.Binding, Obligation(sim, Tribute).Status);
        Assert.Equal(due, Obligation(sim, Tribute).DueOn);
        Assert.True(sim.World.CharacterSuccessions.TryGetResolutionForSubject(Ruler, out var resolution));
        return (resolution, handoff);
    }

    private static ResolveCharacterSuccessionDeathAction Death(CampaignSimulation sim)
    {
        var rule = new SuccessionResolutionRule(
            CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule,
                [SuccessionCandidateBasis.BiologicalDescendant], 8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0,
            SuccessionContestResolutionMode.RecordDispute, 64, 16, true,
            SuccessionNoAcceptedSuccessorBehavior.ContinueWithoutControlledCharacter);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Ruler, rule, calendar.Date, calendar.TurnIndex);
        return new(Ruler, CharacterConditionState.Default, rule, state, null, null, null);
    }

    private static CampaignCommand Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        CampaignCommand.Create(new("command:mandate/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action), priority: -1);

    private static CampaignCommand Ratification(CampaignSimulation sim) =>
        CampaignCommand.Create(new("command:mandate/sign"), Partner, sim.World.Calendar.Date,
            new DiplomaticCommandPayload(Treaty, Ally, Act.Ratify, Agreement(sim).Revision));

    private static CampaignCommand Payment(CampaignSimulation sim, EntityId actor) =>
        CampaignCommand.Create(new("command:mandate/tribute"), actor, sim.World.Calendar.Date,
            new DiplomaticCommandPayload(Treaty, Home, Act.Pay, Agreement(sim).Revision, ClauseId: Tribute));

    private static TreatyAgreement Agreement(CampaignSimulation sim) => sim.World.Diplomacy.GetAgreement(Treaty)!;

    private static EntityId? Representative(CampaignSimulation sim) =>
        Agreement(sim).Parties.Single(p => p.FactionId == Home).RepresentativeId;

    private static TreatyObligation Obligation(CampaignSimulation sim, EntityId clause) =>
        Agreement(sim).Obligations.Single(o => o.Clause.ClauseId == clause);

    private static void Submit(CampaignSimulation sim, CampaignCommand order)
    {
        var check = sim.Submit(order);
        Assert.True(check.IsValid, string.Join(", ", check.Issues.Select(i => i.Message)));
    }

    private static CampaignSimulation RoundTrip(CampaignSimulation sim)
    {
        var folder = Directory.CreateTempSubdirectory("mandate-");
        try
        {
            string path = Path.Combine(folder.FullName, "test.gz");
            var store = new SaveStore();
            var source = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
            store.SaveAtomic(path, source);
            var loaded = store.Load(path);
            Assert.Equal(source.Checksum, loaded.Checksum);
            return new(WorldState.Restore(loaded.Snapshot));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static CampaignSimulation Start(Lineage lineage, bool ratify = true)
    {
        EntityId[] people = [Ruler, Partner, Heir, Other];
        var definitions = people.Select(id =>
        {
            var name = new EntityId($"loc:{id.Value.Replace(':', '/')}");
            int year = id == Ruler || id == Partner ? 160 : id == Heir && lineage == Lineage.Regency ? 190 : 180;
            return new CharacterDefinition(CharacterContractVersions.Definition, id, name,
                new(year, 1, 1), [], [], [], [], [], new(name, null), CharacterContentOrigin.LegacyUnknown(id), null, null, []);
        }).ToArray();
        var states = people.Select(id =>
        {
            bool child = (id == Heir && lineage != Lineage.Extinct) || (id == Other && lineage == Lineage.Disputed);
            return new CharacterState(CharacterContractVersions.State, id, child ? [Ruler] : [],
                child ? [new(Ruler, ParentChildLinkKind.Biological)] : [], CharacterConditionState.Default, []);
        }).ToArray();
        var characters = new CharacterWorldSnapshot(CharacterContractVersions.Snapshot, [], definitions, [], [], states, [], []);
        var initial = WorldState.Create(new(200, 5, 10), 191, [], GeographicWorldSnapshot.Empty, characters);
        var politics = new PoliticalWorldSnapshot(1,
            [new(1, Home, new("loc:mandate/home"), Ruler), new(1, Ally, new("loc:mandate/ally"), Partner)], [],
            [new(1, Ruler, Home, null), new(1, Partner, Ally, null), new(1, Other, Home, null),
                new(1, Heir, lineage == Lineage.Foreign ? Ally : Home, null)], []);
        var sim = new CampaignSimulation(WorldState.Restore(initial.CaptureSnapshot() with
        {
            Politics = politics,
            Diplomacy = new(1, [new(1, Home, 20), new(1, Ally, 3)], []),
        }));
        var terms = new TreatyTerms(1, [Home, Ally],
            [new(1, Truce, TreatyClauseKind.NonAggression, Home, Ally, false),
                new(1, Tribute, TreatyClauseKind.Tribute, Home, Ally, true, 7)]);
        Submit(sim, CampaignCommand.Create(new("command:mandate/propose"), Ruler, sim.World.Calendar.Date,
            new DiplomaticCommandPayload(Treaty, Home, Act.Propose, 0, terms)));
        Assert.Single(sim.ResolveTurn());
        if (ratify)
        {
            Submit(sim, Ratification(sim));
            Assert.Single(sim.ResolveTurn());
        }
        return sim;
    }
}
