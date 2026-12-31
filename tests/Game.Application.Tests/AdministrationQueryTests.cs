using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using static Simulation.Core.AdministrationAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class AdministrationQueryTests
{
    [Fact]
    public void OnlyTheExecutiveSeesAnUnfilledSeatAndItsSeparateLegalAppointment()
    {
        var prior = OpenEconomy();
        Assert.Null(new AdministrationQuery(prior.World, Person(0)).Read(County(0)));
        var sim = CivilWorld();
        var id = County(0);
        var query = new AdministrationQuery(sim.World, Person(0));
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(query.Read(default));
        Assert.Null(query.Read(new("locality:test/unknown")));
        Assert.Null(new AdministrationQuery(sim.World).Read(id));
        foreach (var other in new[] { Person(1), Post.Commander(0), Post.Gatekeeper(0), Post.BlocLeader(0), Officer(0) })
            Assert.Null(new AdministrationQuery(sim.World, other).Read(id));
        var report = Assert.IsType<AdministrationView>(query.Read(id));
        Assert.Same(report, query.Read(id));
        Assert.Equal(AdministrationQuery.Version, report.ContractVersion);
        Assert.Equal(Person(0), report.ControlledCharacterId);
        Assert.Equal(Faction(0), report.ControllerId);
        Assert.Equal(id, report.LocalityId);
        Assert.Equal(Post.Stop(0), report.SeatId);
        Assert.True(report.Executive);
        Assert.Equal(0, report.Revision);
        Assert.Equal(Estate, report.EstateId);
        Assert.Equal(Officer(0), report.EstateOwnerId);
        Assert.True(sim.World.Geography.Graph.TryGetLocality(id, out var locality));
        Assert.Equal(locality.LabelKey, report.LabelKey);
        Assert.Equal(locality.NameKey, report.NameKey);
        Assert.NotEqual(report.LabelKey, report.NameKey);
        Assert.Null(report.Grant);
        Assert.Null(report.BeneficiaryBalance);
        Assert.Null(report.NomineeId);
        var civil = Assert.IsType<CivilOperationsView>(report.Operations);
        Assert.Equal(VacancyReason.Direct, civil.Vacancy);
        Assert.Null(civil.AdministratorId);
        Assert.Equal(Post.Gatekeeper(0), civil.LegalAppointeeId);
        Assert.Equal(500, civil.LocalAcceptance);
        Assert.Null(civil.LastStatement);
        Assert.Null(query.Read(County(1)));
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void APrivateNominationEndsOnDeclineAndCannotExposeTheSeatsCashOrEstate()
    {
        var sim = CivilWorld();
        var id = County(0);
        var ruler = new AdministrationQuery(sim.World, Person(0));
        var nominee = new AdministrationQuery(sim.World, Officer(0));
        var other = new AdministrationQuery(sim.World, Post.Steward(0));
        Post.SubmitAll(sim, [Policy(sim, 0)]);
        Post.SubmitAll(sim, [Decision(sim, Nominate, 0)]);
        Assert.Equal(Officer(0), ruler.Read(id)!.NomineeId);
        var notice = Assert.IsType<AdministrationView>(nominee.Read(id));
        Assert.False(notice.Executive);
        Assert.Equal(Officer(0), notice.NomineeId);
        Assert.Equal(1, notice.Revision);
        Assert.Null(notice.Operations);
        Assert.Null(notice.Grant);
        Assert.Null(notice.EstateId);
        Assert.Null(notice.EstateOwnerId);
        Assert.Null(notice.BeneficiaryBalance);
        Assert.Null(other.Read(id));
        AssertPrivate(notice);
        Post.SubmitAll(sim, [Decision(sim, Decline, 0)]);
        Assert.Null(nominee.Read(id));
        Assert.Null(ruler.Read(id)!.NomineeId);
        Assert.Equal(Officer(0), notice.NomineeId);
    }

    [Theory]
    [InlineData(AdministrationAction.Resign)]
    [InlineData(AdministrationAction.Dismiss)]
    public void DelegationAndRecallChangeOnlyTheAppointedOfficialsLocalAuthority(AdministrationAction end)
    {
        var sim = CivilWorld();
        var id = County(0);
        var ruler = new AdministrationQuery(sim.World, Person(0));
        var administrator = new AdministrationQuery(sim.World, Officer(0));
        Install(sim);
        var appointed = administrator.Read(id)!;
        Assert.False(appointed.Executive);
        Assert.Null(appointed.EstateOwnerId);
        Assert.Equal(Officer(0), appointed.Operations!.AdministratorId);
        Assert.Equal(Post.Gatekeeper(0), appointed.Operations.LegalAppointeeId);
        Assert.Equal(VacancyReason.None, appointed.Operations.Vacancy);
        Assert.False(appointed.Operations.Delegated);
        Assert.Equal(0, appointed.Operations.DelegatedTaxLimit);
        Assert.Null(administrator.Read(County(Factions)));
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Delegate, 0)]);
        var delegated = administrator.Read(id)!;
        Assert.True(delegated.Operations!.Delegated);
        Assert.Equal(AdministrationSystem.DelegatedTaxLimit, delegated.Operations.DelegatedTaxLimit);
        Assert.True(delegated.Operations.PolicyRevision > appointed.Operations.PolicyRevision);
        Post.SubmitAll(sim, [LocalRate(sim, 0)]);
        var taxed = administrator.Read(id)!;
        Assert.NotSame(delegated, taxed);
        Assert.Equal(taxed.Operations, ruler.Read(id)!.Operations);
        Assert.Equal(300, taxed.Operations!.TaxPermille);
        Assert.Equal(Officer(0), taxed.Operations.LastStatement!.AdministratorId);
        Assert.True(taxed.Operations.LastStatement.GrossTax > 0);
        Assert.False(taxed.Operations.FundRelief);
        AssertPrivate(taxed);
        Post.SubmitAll(sim, [Decision(sim, Recall, 0)]);
        Assert.Equal(0, administrator.Read(id)!.Operations!.DelegatedTaxLimit);
        Assert.True(delegated.Operations.Delegated);
        Assert.Equal(0, delegated.Operations.TaxPermille);
        Assert.False(sim.Submit(LocalRate(sim, 0, 100)).IsValid);
        Post.SubmitAll(sim, [Decision(sim, end, 0)]);
        Assert.Null(administrator.Read(id));
        Assert.Equal(end == Resign ? VacancyReason.Resigned : VacancyReason.Dismissed,
            ruler.Read(id)!.Operations!.Vacancy);
    }

    [Theory]
    [InlineData(GrantKind.Personal)]
    [InlineData(GrantKind.Tributary)]
    public void OnlyTheRecipientReadsThePersonalOrBlocBalance(GrantKind kind)
    {
        var officer = kind == GrantKind.Personal ? Officer(0) : Post.BlocLeader(0);
        var sim = CivilWorld(owner: officer);
        var id = County(0);
        var ruler = new AdministrationQuery(sim.World, Person(0));
        var holder = new AdministrationQuery(sim.World, officer);
        Install(sim, officer: officer);
        Post.SubmitAll(sim, [Decision(sim, Grant, 0, kind: kind, hereditary: true)]);
        // Tributary status changes the mandate used when issuing fiscal policy.
        var limit = holder.Read(id)!.Operations!.DelegatedTaxLimit;
        Assert.Equal(kind == GrantKind.Tributary ? EconomySystem.MaximumTaxPermille : 0, limit);
        Post.SubmitAll(sim, [Policy(sim, 0)]);
        var view = holder.Read(id)!;
        Assert.Equal(officer, view.Grant!.OwnerId);
        Assert.Equal(GrantStatus.Active, view.Grant.Status);
        Assert.Equal(Estate, view.Grant.EstateId);
        Assert.True(view.Grant.Hereditary);
        var beneficiary = view.Grant.SubfactionId ?? officer;
        Assert.Equal(kind == GrantKind.Tributary, view.Grant.SubfactionId.HasValue);
        Assert.Equal(sim.World.Administration.GetBalance(beneficiary), view.BeneficiaryBalance);
        Assert.True(view.BeneficiaryBalance > 0);
        Assert.Null(ruler.Read(id)!.BeneficiaryBalance);
        Assert.Equal(view.Grant, ruler.Read(id)!.Grant);
        Assert.Null(new AdministrationQuery(sim.World, Post.Steward(0)).Read(id));
        AssertPrivate(view);
        sim.ResolveTurn();
        var next = holder.Read(id)!;
        Assert.Equal(view.Revision, next.Revision);
        Assert.True(next.BeneficiaryBalance > view.BeneficiaryBalance);
        Assert.Same(next, holder.Read(id));
        Post.SubmitAll(sim, [Decision(sim, Revoke, 0)]);
        var revoked = holder.Read(id)!;
        Assert.Null(revoked.Grant);
        Assert.Null(revoked.BeneficiaryBalance);
        Assert.Null(ruler.Read(id)!.Grant);
        Assert.Equal(Estate, ruler.Read(id)!.EstateId);
        Assert.Equal(officer, view.Grant.OwnerId);
    }

    [Fact]
    public void AResignedHolderCanManageOnlyTheirGrantAndCannotInspectTheReplacement()
    {
        var sim = CivilWorld();
        var id = County(0);
        var owner = new AdministrationQuery(sim.World, Officer(0));
        var replacement = new AdministrationQuery(sim.World, Heir);
        Install(sim);
        Post.SubmitAll(sim, [Decision(sim, Grant, 0, kind: GrantKind.Personal), Policy(sim, 0)]);
        var before = owner.Read(id)!;
        Assert.NotNull(before.Operations);
        Post.SubmitAll(sim, [Decision(sim, Resign, 0)]);
        Install(sim, officer: Heir);
        var retained = owner.Read(id)!;
        Assert.Null(retained.Operations);
        Assert.Null(retained.NomineeId);
        Assert.Equal(before.Grant, retained.Grant);
        Assert.True(retained.BeneficiaryBalance > before.BeneficiaryBalance);
        Assert.DoesNotContain(Heir.Value, JsonSerializer.Serialize(retained, SimulationJson.CreateOptions()));
        var civil = replacement.Read(id)!;
        Assert.Equal(Heir, civil.Operations!.AdministratorId);
        Assert.True(civil.Operations.LastStatement!.Retained > 0);
        Assert.Null(civil.Operations.LastStatement.BeneficiaryId);
        Assert.Null(civil.Grant);
        Assert.Null(civil.BeneficiaryBalance);
        Assert.Null(civil.EstateOwnerId);
        Assert.DoesNotContain(Officer(0).Value, JsonSerializer.Serialize(civil, SimulationJson.CreateOptions()));
        Post.SubmitAll(sim, [Decision(sim, Revoke, 0)]);
        Assert.Null(owner.Read(id));
        Assert.Equal(Heir, replacement.Read(id)!.Operations!.AdministratorId);
    }

    [Fact]
    public void AChangedLegalAppointeeDoesNotTakeTheCivilOfficersAuthority()
    {
        var sim = CivilWorld();
        var id = County(0);
        Install(sim);
        var officer = new AdministrationQuery(sim.World, Officer(0));
        var first = officer.Read(id)!;
        var newAppointee = Post.Witness(0);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:administration/appointee"),
            sim.World.Entities.Single().Id, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(0), Faction(0), newAppointee, 500, [], false))]);
        var current = officer.Read(id)!;
        Assert.NotSame(first, current);
        Assert.Equal(newAppointee, current.Operations!.LegalAppointeeId);
        Assert.Equal(Post.Gatekeeper(0), first.Operations!.LegalAppointeeId);
        Assert.Equal(Officer(0), current.Operations.AdministratorId);
        Assert.Null(new AdministrationQuery(sim.World, newAppointee).Read(id));
    }

    [Fact]
    public void ANewCoupExecutiveReplacesTheOriginalReader()
    {
        var sim = CivilWorld();
        var former = new AdministrationQuery(sim.World, Person(0));
        var replacement = new AdministrationQuery(sim.World, Post.BlocLeader(0));
        Assert.True(former.Read(County(0))!.Executive);
        Assert.Null(replacement.Read(County(0)));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(former.Read(County(0)));
        Assert.True(replacement.Read(County(0))!.Executive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaptureOrIncapacityImmediatelyEndsAccessWithoutChangingTheLegalAppointee(bool captive)
    {
        var sim = CivilWorld();
        Install(sim);
        var actor = Officer(0);
        var officer = new AdministrationQuery(sim.World, actor);
        var ruler = new AdministrationQuery(sim.World, Person(0));
        Assert.Equal(actor, officer.Read(County(0))!.Operations!.AdministratorId);
        Condition(sim, captive
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(1))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default));
        Assert.Null(officer.Read(County(0)));
        var vacancy = ruler.Read(County(0))!.Operations!;
        Assert.Null(vacancy.AdministratorId);
        Assert.Equal(VacancyReason.Unavailable, vacancy.Vacancy);
        Assert.Equal(Post.Gatekeeper(0), vacancy.LegalAppointeeId);
    }

    [Fact]
    public void MilitaryOccupationAndPeaceDoNotRestoreThePreviousCivilOfficer()
    {
        var sim = CivilWorld();
        Install(sim, 10);
        var id = County(10);
        var officer = new AdministrationQuery(sim.World, Officer(10));
        var original = new AdministrationQuery(sim.World, Person(10));
        var attacker = new AdministrationQuery(sim.World, Person(0));
        Assert.Equal(Officer(10), officer.Read(id)!.Operations!.AdministratorId);
        Assert.True(original.Read(id)!.Executive);
        Assert.Null(attacker.Read(id));
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Step(sim, WarAction.Fight, 10);
        Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(id)!.Occupied);
        Assert.Null(original.Read(id));
        Assert.Null(attacker.Read(id));
        Assert.Null(officer.Read(id));
        Step(sim, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Step(sim, WarAction.AcceptPeace, 10);
        Assert.Null(officer.Read(id));
        var report = original.Read(id)!;
        Assert.Equal(Faction(10), report.ControllerId);
        Assert.Equal(Post.Gatekeeper(10), report.Operations!.LegalAppointeeId);
        Assert.Null(report.Operations.AdministratorId);
        Assert.Equal(VacancyReason.Control, report.Operations.Vacancy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AContinuityChangeRechecksTheHeirsRightsAndDoesNotConveyOffice(bool hasHeir)
    {
        var sim = CivilWorld(controlOfficer: true, heir: hasHeir);
        Install(sim);
        Post.SubmitAll(sim, [Decision(sim, Grant, 0, kind: GrantKind.Personal, hereditary: true), Policy(sim, 0)]);
        var reader = new AdministrationQuery(sim.World, Person(0));
        var id = County(0);
        Assert.Equal(Officer(0), reader.Read(id)!.ControlledCharacterId);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var now = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Officer(0), rule, now.Date, now.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Officer(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        if (!hasHeir)
        {
            Assert.Equal(PlayerCampaignContinuityStatus.Ended, sim.World.CharacterSuccessions.CampaignContinuity!.Status);
            Assert.Null(reader.Read(id));
            return;
        }
        var pending = Assert.IsType<AdministrationView>(reader.Read(id));
        Assert.Equal(Heir, pending.ControlledCharacterId);
        Assert.Equal(Heir, pending.EstateOwnerId);
        Assert.Equal(GrantStatus.AwaitingConfirmation, pending.Grant!.Status);
        Assert.Null(pending.Operations);
        Assert.Null(pending.BeneficiaryBalance);
        Assert.False(pending.Executive);
        Post.SubmitAll(sim, [Decision(sim, Confirm, 0)]);
        var confirmed = reader.Read(id)!;
        Assert.Equal(GrantStatus.Active, confirmed.Grant!.Status);
        Assert.Null(confirmed.Operations);
        Assert.Equal(sim.World.Administration.GetBalance(Heir), confirmed.BeneficiaryBalance);
        Assert.Equal(GrantStatus.AwaitingConfirmation, pending.Grant.Status);
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:administration/condition"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);

    private static void AssertPrivate(AdministrationView report)
    {
        var json = JsonSerializer.Serialize(report, SimulationJson.CreateOptions());
        foreach (var token in new[] { "treasury", "command:", "event:", "openingStatus", "characterStates", "integrity" })
            Assert.DoesNotContain(token, json);
    }
}

internal static class AdministrationExample
{
    internal static readonly EntityId Estate = new("estate:administration/county");
    internal static readonly EntityId Heir = Person(140);
    internal static EntityId Officer(int i) => Person(6 * Factions + i);

    internal static CampaignSimulation CivilWorld(EntityId? owner = null, bool controlOfficer = false, bool heir = false)
    {
        var original = OpenEconomy(peoplePerFaction: 8, continuity: controlOfficer).World.CaptureSnapshot();
        var holder = owner ?? Officer(0);
        var people = original.Characters;
        if (heir)
        {
            people = people with
            {
                CharacterDefinitions = people.CharacterDefinitions
                    .Select(d => d.Id == Heir ? d with { BirthDate = new(170, 1, 1) } : d).ToArray(),
                CharacterStates = people.CharacterStates.Select(s => s.CharacterId == Heir
                    ? s with { ParentIds = [holder], ParentLinks = [new(holder, ParentChildLinkKind.Biological)] }
                    : s).ToArray(),
            };
        }
        var graph = original.Geography.Graph;
        var world = WorldState.Restore(original with
        {
            Geography = original.Geography with
            {
                Graph = graph with { Localities = graph.Localities.Select(l => l with
                    { LabelKey = new("loc:administration/county") }).ToArray() },
            },
            Characters = people,
            CharacterSuccessions = controlOfficer ? original.CharacterSuccessions with
            {
                CampaignContinuity = original.CharacterSuccessions.CampaignContinuity! with { ControlledCharacterId = holder },
            } : original.CharacterSuccessions,
            CharacterEstateHoldings = new(CharacterEstateHoldingContractVersions.Snapshot,
                [new(CharacterEstateHoldingContractVersions.State, Estate, holder)]),
        });
        var staff = new[] { holder, Officer(0), Officer(10), Heir }.Distinct().Select(id => new OfficerProfile(id, 850, 900)).ToArray();
        var sites = Enumerable.Range(0, 40).Select(i => new AdministrativeSite(County(i), i == 0 ? Estate : null)).ToArray();
        return new(WorldState.Restore(world.CaptureSnapshot() with
        {
            Administration = AdministrationWorldSnapshot.Open(world, sites, staff),
        }));
    }

    internal static CampaignCommand Decision(CampaignSimulation sim, AdministrationAction action, int i,
        EntityId? officer = null, GrantKind? kind = null, bool hereditary = false)
    {
        var county = County(i);
        var actor = officer ?? Officer(i);
        var revision = sim.World.Administration.GetLocality(county)!.Mandate.Revision;
        var issuer = action is Accept or Decline or Resign or Invest ? actor : Person(i % Factions);
        return CampaignCommand.Create(new($"command:administration/seat{i}/{revision}/{(int)action}"),
            issuer, sim.World.Calendar.Date, new AdministrationCommandPayload(action, Faction(i % Factions), county,
                revision, action == Nominate ? actor : null, kind, hereditary));
    }

    internal static void Install(CampaignSimulation sim, int index = 0, EntityId? officer = null)
    {
        Post.SubmitAll(sim, [Decision(sim, Nominate, index, officer)]);
        Post.SubmitAll(sim, [Decision(sim, Accept, index, officer)]);
    }

    internal static CampaignCommand LocalRate(CampaignSimulation sim, int i, int rate = 300)
    {
        var policy = sim.World.Economy.GetLocality(County(i))!;
        return CampaignCommand.Create(new($"command:administration/rate/{i}/{policy.Revision}"),
            Officer(i), sim.World.Calendar.Date, new EconomicPolicyCommandPayload(
                Faction(i % Factions), County(i), policy.Revision, rate, policy.FundRelief));
    }
}
