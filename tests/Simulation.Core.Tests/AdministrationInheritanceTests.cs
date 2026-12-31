using static Simulation.Core.AdministrationAction;
using static Simulation.Core.Tests.AdministrationDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class AdministrationInheritanceTests
{
    private static CampaignSimulation Prepare(int children, bool hereditary, bool includeHeir = true, bool grant = true)
    {
        var initial = Econ.Create().World.CaptureSnapshot();
        var descendants = new[] { Heir, Alternate }.Take(children).ToArray();
        var people = initial.Characters with
        {
            CharacterDefinitions = initial.Characters.CharacterDefinitions.Select(p =>
                p.Id == War.CommanderA ? p with { BirthDate = new(135, 1, 1) } : p).ToArray(),
            CharacterStates = initial.Characters.CharacterStates.Select(p => !descendants.Contains(p.CharacterId) ? p : p with
            {
                ParentIds = [War.CommanderA],
                ParentLinks = [new(War.CommanderA, ParentChildLinkKind.Biological)],
            }).ToArray(),
        };
        var sim = Open(initial with { Characters = people });
        if (!includeHeir)
        {
            var civil = sim.World.Administration.CaptureSnapshot();
            var reduced = AdministrationWorldSnapshot.Open(sim.World, civil.Sites,
                civil.Officers.Where(p => p.CharacterId != Heir).ToArray());
            sim = new(WorldState.Restore(sim.World.CaptureSnapshot() with { Administration = reduced }));
        }
        Appoint(sim);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        if (!grant) return sim;
        Decide(sim, War.RulerA, Grant, kind: GrantKind.Personal, hereditary: hereditary);
        Econ.Close(sim, Econ.Policy(sim, Pop.L1, tax: 400));
        Assert.True(sim.World.Administration.GetBalance(War.CommanderA) > 0);
        return sim;
    }

    private static CharacterConditionActionResolvedEventPayload Condition(CampaignSimulation sim, ICharacterConditionAction action)
    {
        var command = CampaignCommand.Create(new($"command:civil/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action));
        Econ.Close(sim, command);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == command.CommandId);
        return Assert.IsType<CharacterConditionActionResolvedEventPayload>(item.Payload);
    }

    private static SuccessionResolutionState Resolve(CampaignSimulation sim)
    {
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.ContinueWithoutControlledCharacter);
        var period = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(War.CommanderA, rule, period.Date, period.TurnIndex);
        var result = Condition(sim, new ResolveCharacterSuccessionDeathAction(War.CommanderA,
            CharacterConditionState.Default, rule, state, null, null, null));
        return Assert.IsType<CharacterSuccessionDeathResolvedOutcome>(result.Outcome).Succession;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InheritingTheEstateConfersNeitherOfficeNorTheDeceasedOwnersAccumulatedRevenue(bool hereditary)
    {
        var sim = Prepare(1, hereditary);
        var original = Seat(sim).Mandate.Grant!;
        long accrued = sim.World.Administration.GetBalance(War.CommanderA);
        long before = sim.World.Geography.StoresAt(Map.A)!.Value;
        var resolution = Resolve(sim);
        Assert.Equal(SuccessionResolutionStatus.Selected, resolution.Status);
        var transfer = Assert.Single(resolution.Inheritance.EstateTransfers);
        Assert.Equal(Estate, transfer.EstateId);
        Assert.Equal(War.CommanderA, transfer.PreviousOwnerCharacterId);
        Assert.Equal(Heir, transfer.CurrentOwnerCharacterId);
        Assert.Equal(Heir, Assert.Single(sim.World.CharacterEstateHoldings.Holdings).OwnerCharacterId);
        Assert.Equal(Heir, Seat(sim).EstateOwnerId);
        Assert.Equal(before, Econ.Last(sim, Pop.L1).OpeningStores);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.A));
        Assert.Equal(Alternate, sim.World.Geography.AppointeeAt(Map.A));
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(VacancyReason.Death, Seat(sim).Mandate.Vacancy);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.Equal(0, Statement(sim).Retained);
        Assert.Equal(accrued, sim.World.Administration.GetBalance(War.CommanderA));
        Assert.Equal(0, sim.World.Administration.GetBalance(Heir));
        sim = Restore(sim);
        if (!hereditary)
        {
            Assert.Null(Seat(sim).Mandate.Grant);
            Assert.False(sim.Submit(Order(sim, War.RulerA, Confirm)).IsValid);
            return;
        }

        var claim = Assert.IsType<LandGrant>(Seat(sim).Mandate.Grant);
        Assert.Equal(original.GrantId, claim.GrantId);
        Assert.Equal(GrantStatus.AwaitingConfirmation, claim.Status);
        Assert.Equal(Heir, claim.OwnerId);
        Assert.False(sim.Submit(Order(sim, Heir, Confirm)).IsValid);
        Assert.False(sim.Submit(Order(sim, Heir, Invest)).IsValid);
        Assert.False(sim.Submit(Econ.Policy(sim, Pop.L1, 200) with { IssuingActor = Heir }).IsValid);
        Econ.Close(sim);
        Assert.Equal(0, sim.World.Administration.GetBalance(Heir));
        Decide(sim, War.RulerA, Confirm);
        Assert.Equal(GrantStatus.Active, Seat(sim).Mandate.Grant!.Status);
        Assert.True(sim.World.Administration.GetBalance(Heir) > 0);
        Assert.Equal(accrued, sim.World.Administration.GetBalance(War.CommanderA));
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Confirm)).IsValid);
        Restore(sim);
    }

    [Theory]
    [InlineData(0, SuccessionResolutionStatus.NoSuccessor)]
    [InlineData(2, SuccessionResolutionStatus.Disputed)]
    public void UnsettledSuccessionKeepsPrivateTitleButSuspendsTheRevenueClaim(
        int count, SuccessionResolutionStatus expected)
    {
        var sim = Prepare(count, true);
        var prior = sim.World.Administration.GetBalance(War.CommanderA);
        var resolution = Resolve(sim);
        Assert.Equal(expected, resolution.Status);
        Assert.Equal(count, resolution.DisputedCandidates.Count);
        Assert.Empty(resolution.Inheritance.EstateTransfers);
        Assert.Equal(War.CommanderA, Assert.Single(sim.World.CharacterEstateHoldings.Holdings).OwnerCharacterId);
        Assert.Equal(GrantStatus.Unresolved, Seat(sim).Mandate.Grant!.Status);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Statement(sim).Retained);
        Assert.Equal(prior, sim.World.Administration.GetBalance(War.CommanderA));
        Assert.False(sim.Submit(Order(sim, War.RulerA, Confirm)).IsValid);
        sim = Restore(sim);
        Decide(sim, War.RulerA, Revoke);
        Assert.Equal(-200, Seat(sim).Mandate.Cooperation);
        Assert.Null(Seat(sim).Mandate.Grant);
        Assert.Equal(War.CommanderA, Seat(sim).EstateOwnerId);
        Restore(sim);
    }

    [Fact]
    public void CaptivityInvalidatesPendingDelegationAndReleaseDoesNotReinstateTheOffice()
    {
        var sim = Prepare(1, true);
        long before = sim.World.Administration.GetBalance(War.CommanderA);
        var pending = Econ.Policy(sim, Pop.L1, 200) with
        {
            IssuingActor = War.CommanderA,
            IssuedDate = sim.World.Calendar.NextTurn().Date,
        };
        War.Submit(sim, pending);
        Condition(sim, new EnterCharacterCustodyAction(War.CommanderA, CharacterConditionState.Default,
            CharacterCustodyStatus.Captive, War.RulerB));
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(VacancyReason.Unavailable, Seat(sim).Mandate.Vacancy);
        Assert.Equal(0, Statement(sim).Retained);
        Assert.Equal(before, sim.World.Administration.GetBalance(War.CommanderA));
        sim = Restore(sim);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var prisoner));
        Condition(sim, new ReleaseCharacterCustodyAction(War.CommanderA, prisoner.Condition));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.Equal(War.CommanderA, Seat(sim).EstateOwnerId);
        Restore(sim);
    }

    [Fact]
    public void AnUnlistedHeirInheritsPrivateTitleWithoutAnExercisableRevenueClaim()
    {
        var sim = Prepare(1, true, false);
        Assert.Equal(SuccessionResolutionStatus.Selected, Resolve(sim).Status);
        Assert.Equal(Heir, Seat(sim).EstateOwnerId);
        Assert.Equal(GrantStatus.Unresolved, Seat(sim).Mandate.Grant!.Status);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Confirm)).IsValid);
        Assert.Equal(0, Statement(sim).Retained);
        Decide(Restore(sim), War.RulerA, Revoke);
    }

    [Fact]
    public void AnOldOwnersQueuedGrantSurvivesTheHeirsSaveButIsCancelledOnItsDueDate()
    {
        var sim = Prepare(1, true, grant: false);
        var gift = Order(sim, War.RulerA, Grant, kind: GrantKind.Personal, hereditary: true) with
        {
            IssuedDate = sim.World.Calendar.NextTurn().Date,
        };
        War.Submit(sim, gift);
        Assert.Equal(SuccessionResolutionStatus.Selected, Resolve(sim).Status);
        var directory = Directory.CreateTempSubdirectory("queued-grant-");
        try
        {
            var path = Path.Combine(directory.FullName, "succession.gz");
            var store = new SaveStore();
            store.SaveAtomic(path, SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch));
            var replay = new CampaignSimulation(WorldState.Restore(store.Load(path).Snapshot));
            Assert.Equal(Heir, Seat(replay).EstateOwnerId);
            var result = Assert.Single(replay.ResolveTurn(), e => e.CausalId == gift.CommandId);
            Assert.IsType<CommandCancelledEventPayload>(result.Payload);
            Assert.Null(Seat(replay).Mandate.Grant);
            Assert.Null(Seat(replay).Mandate.Appointment);
            Assert.Equal(Econ.Close(sim), replay.World.Economy.CaptureSnapshot().Closings.Last());
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedNominationDoesNotVacateAnOfficeThatWasNeverHeld(bool capture)
    {
        var sim = Create();
        Decide(sim, War.RulerA, Nominate, War.CommanderA);
        if (capture)
            Condition(sim, new EnterCharacterCustodyAction(War.CommanderA, CharacterConditionState.Default,
                CharacterCustodyStatus.Captive, War.RulerB));
        else Decide(sim, War.RulerA, Dismiss);
        var restored = Restore(sim);
        Assert.Null(Seat(restored).Mandate.NomineeId);
        Assert.Equal(VacancyReason.Direct, Seat(restored).Mandate.Vacancy);
        Assert.Equal(750, Statement(restored).Efficiency);
    }
}
