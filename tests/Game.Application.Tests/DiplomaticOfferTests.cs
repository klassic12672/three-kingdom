using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.DiplomaticExample;
using Act = Simulation.Core.DiplomaticAction;

namespace Game.Application.Tests;

public sealed class DiplomaticOfferTests
{
    [Fact]
    public void OnlyRepresentativesReceiveTermsAndTheirOwnAssessmentWithoutSourceHistory()
    {
        var sim = Create();
        var query = new DiplomaticOfferQuery(sim.World, Person(0));
        Assert.Null(query.Read(Treaty(0)));
        Decide(sim, 0, 0, Act.Propose);

        Assert.Null(new DiplomaticOfferQuery(sim.World).Read(Treaty(0)));
        Assert.Null(new DiplomaticOfferQuery(sim.World, Person(2)).Read(Treaty(0)));
        Assert.Null(new DiplomaticOfferQuery(sim.World, Person(3)).Read(Treaty(0)));
        Assert.Null(query.Read(default));
        var offer = query.Read(Treaty(0))!;
        Assert.Same(offer, query.Read(Treaty(0)));
        Assert.Equal(1, offer.ContractVersion);
        Assert.Equal(1, offer.Revision);
        Assert.Equal(Faction(0), offer.ProposerFactionId);
        Assert.Equal(100, offer.Balance);
        Assert.Equal(sim.World.Diplomacy.Evaluate(Treaty(0), Faction(0)), offer.Assessment);
        Assert.Equal(Faction(0), Assert.Single(offer.Signatures, s => s.Ratified).FactionId);
        Assert.Equal(Faction(1), Assert.Single(offer.Signatures, s => !s.Ratified).FactionId);
        Assert.All(offer.Obligations, o => Assert.Equal(ObligationStatus.Proposed, o.Status));
        var encoded = JsonSerializer.Serialize(offer, SimulationJson.CreateOptions());
        Assert.DoesNotContain("command:", encoded);
        Assert.DoesNotContain("representativeId", encoded);
        Assert.DoesNotContain("character:diplomacy/p1", encoded);
        Assert.DoesNotContain("initialAmount", encoded);
        Assert.Throws<NotSupportedException>(() => ((IList<DiplomaticSignature>)offer.Signatures).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<TreatyObligation>)offer.Obligations).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<TreatyClause>)offer.Terms.Clauses).Clear());

        var recipient = new DiplomaticOfferQuery(sim.World, Person(1));
        Assert.Equal(101, recipient.Read(Treaty(0))!.Balance);
        Decide(sim, 0, 1, Act.Ratify);
        var active = query.Read(Treaty(0))!;
        Assert.Equal(TreatyStatus.Active, active.Status);
        Assert.Null(active.Assessment);
        Assert.All(active.Signatures, s => Assert.True(s.Ratified));
        Assert.Equal(TreatyStatus.Offered, offer.Status);
        Decide(sim, 0, 0, Act.Pay);
        var paid = recipient.Read(Treaty(0))!;
        Assert.Equal(121, paid.Balance);
        Assert.Equal(ObligationStatus.Fulfilled, Assert.Single(paid.Obligations,
            o => o.Clause.Kind == TreatyClauseKind.Tribute).Status);
        Decide(sim, 0, 1, Act.Withdraw);
        Assert.Null(recipient.Read(Treaty(0)));
        Assert.Equal(TreatyStatus.Dissolved, query.Read(Treaty(0))!.Status);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(null)]
    public void LiveControlTransferRequiresAMandateAndNeverFallsBackAfterControlEnds(int? child)
    {
        // The third person after each leader belongs to that leader's faction.
        var snapshot = Create(childOfLeader: child).World.CaptureSnapshot();
        var continuity = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
            PlayerCampaignContinuityStatus.Active, Person(0), new(190, 12, 31), 0,
            new("command:test/initial"), new("event:test/initial"));
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            CharacterSuccessions = snapshot.CharacterSuccessions with { CampaignContinuity = continuity },
        }));
        Decide(sim, 0, 0, Act.Propose);
        Decide(sim, 0, 1, Act.Ratify);
        var query = new DiplomaticOfferQuery(sim.World, Person(1));
        Assert.Equal(Person(0), query.Read(Treaty(0))!.ControlledCharacterId);

        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, [CharacterCustodyStatus.Free]),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        var death = new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null);
        Assert.True(sim.Submit(CampaignCommand.Create(new("command:diplomacy/death"),
            CharacterConditionSystem.AuthoritativeActorId, calendar.Date, new CharacterConditionActionCommandPayload(death))).IsValid);
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        var current = sim.World.CharacterSuccessions.CampaignContinuity!;
        Assert.Equal(child.HasValue ? PlayerCampaignContinuityStatus.Active : PlayerCampaignContinuityStatus.Ended, current.Status);
        Assert.Equal(child.HasValue ? Person(child.Value) : (EntityId?)null, current.ControlledCharacterId);
        if (child == 3)
        {
            var transferred = query.Read(Treaty(0))!;
            Assert.Equal(Person(3), transferred.ControlledCharacterId);
            Assert.Equal(Faction(0), transferred.FactionId);
            Assert.Equal(100, transferred.Balance);
        }
        else
        {
            Assert.Null(query.Read(Treaty(0)));
        }
    }

    [Theory]
    [InlineData("captured")]
    [InlineData("incapacitated")]
    [InlineData("dead")]
    public void UnavailableRepresentativesLoseCachedAccess(string condition)
    {
        var sim = Create();
        Decide(sim, 0, 0, Act.Propose);
        Decide(sim, 0, 1, Act.Ratify);
        var query = new DiplomaticOfferQuery(sim.World, Person(0));
        Assert.NotNull(query.Read(Treaty(0)));
        var initial = CharacterConditionState.Default;
        ICharacterConditionAction action = condition switch
        {
            "captured" => new EnterCharacterCustodyAction(Person(0), initial, CharacterCustodyStatus.Captive, Person(2)),
            "incapacitated" => new IncapacitateCharacterAction(Person(0), initial),
            _ => new ResolveCharacterDeathAction(Person(0), initial),
        };
        var command = CampaignCommand.Create(new("command:diplomacy/condition"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action));
        Assert.True(sim.Submit(command).IsValid);
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        Assert.Null(query.Read(Treaty(0)));
    }

    [Fact]
    public void PayingAnotherTreatyRefreshesAnUnchangedOffer()
    {
        var sim = Create();
        Decide(sim, 0, 0, Act.Propose);
        Decide(sim, 1, 0, Act.Propose, recipient: 2);
        Decide(sim, 1, 2, Act.Ratify);
        var query = new DiplomaticOfferQuery(sim.World, Person(0));
        Assert.Equal(Treaty(1), query.Read(Treaty(1))!.TreatyId);
        var before = query.Read(Treaty(0))!;
        Decide(sim, 1, 0, Act.Pay);
        var after = query.Read(Treaty(0))!;
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(100, before.Balance);
        Assert.Equal(80, after.Balance);
        Assert.Same(after, query.Read(Treaty(0)));
    }

    [Fact]
    public void BreachRaisesRiskForOtherNegotiationsWithoutRevealingTheOtherTreaty()
    {
        var sim = Create();
        Decide(sim, 0, 0, Act.Propose);
        Decide(sim, 1, 0, Act.Propose, recipient: 2);
        Decide(sim, 1, 2, Act.Ratify);
        var query = new DiplomaticOfferQuery(sim.World, Person(1));
        Assert.Null(query.Read(Treaty(1)));
        var before = query.Read(Treaty(0))!;
        Decide(sim, 1, 0, Act.Repudiate);
        var after = query.Read(Treaty(0))!;
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.Balance, after.Balance);
        Assert.True(after.Assessment!.Risk > before.Assessment!.Risk);
        Assert.DoesNotContain(Treaty(1).Value, JsonSerializer.Serialize(after, SimulationJson.CreateOptions()));
    }

    private static void Decide(CampaignSimulation sim, int treaty, int actor, DiplomaticAction action, int recipient = 1)
    {
        var validation = sim.Submit(Order(sim, treaty, actor, action, recipient));
        Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        Assert.IsType<DiplomaticResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
    }
}

internal static class DiplomaticExample
{
    internal static EntityId Person(int i) => new($"character:diplomacy/p{i}");
    internal static EntityId Faction(int i) => new($"faction:diplomacy/f{i}");
    internal static EntityId Treaty(int i) => new($"treaty:diplomacy/t{i}");

    internal static CampaignCommand Order(CampaignSimulation sim, int treaty, int actor, DiplomaticAction action, int recipient)
    {
        var payer = Faction(actor);
        var payee = Faction(recipient);
        EntityId tribute = new($"clause:diplomacy/funds/{treaty}");
        TreatyTerms? terms = action == DiplomaticAction.Propose
            ? new TreatyTerms(1, [payer, payee],
            [
                new(1, tribute, TreatyClauseKind.Tribute, payer, payee, true, 20),
                new(1, new($"clause:diplomacy/truce/{treaty}"), TreatyClauseKind.NonAggression, payer, payee, true),
            ])
            : null;
        long revision = sim.World.Diplomacy.GetAgreement(Treaty(treaty))?.Revision ?? 0;
        return CampaignCommand.Create(new($"command:diplomacy/decision/{treaty}/{revision}"),
            Person(actor), sim.World.Calendar.Date, new DiplomaticCommandPayload(Treaty(treaty), Faction(actor),
                action, revision, terms, action is Act.Pay or Act.Repudiate ? tribute : null));
    }

    internal static CampaignSimulation Create(int factionCount = 3, int peoplePerFaction = 2, int? childOfLeader = null)
    {
        var people = Enumerable.Range(0, factionCount * peoplePerFaction).ToArray();
        var groups = Enumerable.Range(0, factionCount).ToArray();
        var roster = CharacterWorldSnapshot.Empty with
        {
            CharacterDefinitions = people.Select(i =>
            {
                EntityId name = new($"loc:diplomacy/p{i}");
                return new CharacterDefinition(CharacterContractVersions.Definition, Person(i), name,
                    new(i == childOfLeader ? 170 : 150, 1, 1),
                    [], [], [], [], [], new(name, null), new(CharacterOriginKind.Generated,
                        CharacterHistoricalClassification.Fictional, Person(i), null, [], []), null, null, []);
            }).ToArray(),
            CharacterStates = people.Select(i => new CharacterState(CharacterContractVersions.State, Person(i),
                i == childOfLeader ? [Person(0)] : [],
                i == childOfLeader ? [new(Person(0), ParentChildLinkKind.Biological)] : [],
                CharacterConditionState.Default)).ToArray(),
        };
        var politics = new PoliticalWorldSnapshot(1,
            groups.Select(i => new FactionState(1, Faction(i), new($"loc:diplomacy/f{i}"), Person(i))).ToArray(), [],
            people.Select(i => new PoliticalMembership(1, Person(i), Faction(i % factionCount), null)).ToArray(), []);
        var funds = groups.Select(i => new DiplomaticFund(1, Faction(i), 100 + i)).ToArray();
        var initial = WorldState.Create(new(191, 1, 1), 20261230, [], GeographicWorldSnapshot.Empty, roster)
            .CaptureSnapshot() with { Politics = politics, Diplomacy = new(1, funds, []) };
        return new CampaignSimulation(WorldState.Restore(initial));
    }
}
