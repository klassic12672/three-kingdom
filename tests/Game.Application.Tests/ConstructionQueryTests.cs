using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.ConstructionExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class ConstructionQueryTests
{
    [Fact]
    public void ExecutiveGetsGeographicKeysAndExplicitMissingFacilitiesWithoutPrivateAccounts()
    {
        var initial = CivilWorld();
        var id = County(0);
        Assert.Null(new ConstructionQuery(initial.World, Person(0)).Read(id));
        var sim = Enable(initial, authorized: false);
        var query = new ConstructionQuery(sim.World, Person(0));
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(query.Read(default));
        Assert.Null(query.Read(new("locality:test/unknown")));
        Assert.Null(query.Read(County(Factions)));
        Assert.Null(new ConstructionQuery(sim.World).Read(id));
        foreach (var stranger in new[] { Person(1), Post.Commander(0), Post.Gatekeeper(0), Post.BlocLeader(0), Officer(0) })
            Assert.Null(new ConstructionQuery(sim.World, stranger).Read(id));

        var report = Assert.IsType<ConstructionView>(query.Read(id));
        Assert.Same(report, query.Read(id));
        Assert.Equal(ConstructionQuery.Version, report.ContractVersion);
        Assert.Equal(Person(0), report.ControlledCharacterId);
        Assert.Equal(id, report.LocalityId);
        Assert.True(sim.World.Geography.Graph.TryGetLocality(id, out var place));
        Assert.Equal(place.NameKey, report.NameKey);
        Assert.Equal(place.LabelKey, report.LabelKey);
        Assert.Equal(Post.Stop(0), report.SeatId);
        Assert.Equal(Faction(0), report.ControllerId);
        Assert.Null(report.AdministratorId);
        Assert.True(report.CanIssueOrders);
        Assert.False(report.Authorized);
        Assert.Equal(0, report.Revision);
        Assert.Null(report.LastStatement);
        Assert.Empty(report.Queue);
        Assert.Equal([CountyOffice, Irrigation, MarketHall], report.Facilities.Select(f => f.Kind));
        Assert.All(report.Facilities, f =>
        {
            Assert.Null(f.BuildingId);
            Assert.Equal(FacilityReason.NotBuilt, f.Reason);
            Assert.False(f.Operational);
            Assert.False(f.Damaged);
        });
        var json = JsonSerializer.Serialize(report, SimulationJson.CreateOptions());
        foreach (var token in new[] { "estate:", "beneficiary", "treasury", "command:", "event:", "officers", "integrity" })
            Assert.DoesNotContain(token, json);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void NeitherNominationNorAFormerAdministratorsGrantConfersWorksAccess()
    {
        var sim = Enable(CivilWorld());
        var reader = new ConstructionQuery(sim.World, Officer(0));
        var ruler = new ConstructionQuery(sim.World, Person(0));
        var id = County(0);
        var initial = ruler.Read(id)!;
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Nominate, 0)]);
        Assert.Null(reader.Read(id));
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Accept, 0)]);
        var report = Assert.IsType<ConstructionView>(reader.Read(id));
        Assert.Null(initial.AdministratorId);
        Assert.Equal(Officer(0), report.AdministratorId);
        Assert.Equal(report.AdministratorId, ruler.Read(id)!.AdministratorId);
        Assert.False(report.CanIssueOrders);
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Delegate, 0)]);
        Assert.False(reader.Read(id)!.CanIssueOrders);
        Assert.False(sim.Submit(Order(sim, 0, Build, CountyOffice) with { IssuingActor = Officer(0) }).IsValid);
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Grant, 0, kind: GrantKind.Personal)]);
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Resign, 0)]);
        Assert.NotNull(new AdministrationQuery(sim.World, Officer(0)).Read(id)!.Grant);
        Assert.Null(reader.Read(id));
        Assert.Null(ruler.Read(id)!.AdministratorId);
        Install(sim, officer: Heir);
        Assert.Equal(Heir, ruler.Read(id)!.AdministratorId);
        Assert.Null(reader.Read(id));
        Assert.NotNull(new ConstructionQuery(sim.World, Heir).Read(id));
    }

    [Fact]
    public void CommissioningMaintenanceAndEarlierWorkOrdersRemainDistinct()
    {
        var sim = Enable(CivilWorld());
        Install(sim);
        var reader = new ConstructionQuery(sim.World, Officer(0));
        var ruler = new ConstructionQuery(sim.World, Person(0));
        var id = County(0);
        var order = Order(sim, 0, Build, CountyOffice);
        Post.SubmitAll(sim, [order]);
        var report = Assert.IsType<ConstructionView>(reader.Read(id));
        Assert.Same(report, reader.Read(id));
        var project = Assert.Single(report.Queue);
        Assert.Equal(ConstructionSystem.ProjectId(id, order.CommandId), project.ProjectId);
        Assert.Equal(CountyOffice, project.Kind);
        Assert.Equal(6, project.WorkDone);
        Assert.Equal(14, project.WorkRequired);
        Assert.False(project.Repair);
        Assert.Equal(FacilityReason.NotBuilt, report.Facilities.Single(f => f.Kind == CountyOffice).Reason);
        Assert.Equal(6, report.LastStatement!.Materials);
        Assert.Equal(6, report.LastStatement.WorkerDays);
        Assert.Equal(report.Queue.ToArray(), ruler.Read(id)!.Queue.ToArray());
        Assert.Throws<NotSupportedException>(() => ((IList<ConstructionProject>)report.Queue).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<FacilityView>)report.Facilities).Clear());

        sim.ResolveTurn();
        var built = reader.Read(id)!;
        Assert.NotSame(report, built);
        Assert.Empty(built.Queue);
        Assert.Equal(project.ProjectId, built.LastStatement!.CompletedProjectId);
        Assert.Equal(CountyOffice, built.LastStatement.CompletedKind);
        Assert.False(built.LastStatement.Repaired);
        var office = built.Facilities.Single(f => f.Kind == CountyOffice);
        Assert.Equal(ConstructionSystem.BuildingId(id, CountyOffice), office.BuildingId);
        Assert.False(office.Operational);
        Assert.Equal(FacilityReason.Commissioning, office.Reason);
        sim.ResolveTurn();
        var active = reader.Read(id)!;
        Assert.NotSame(built, active);
        var serving = active.Facilities.Single(f => f.Kind == CountyOffice);
        Assert.True(serving.Operational);
        Assert.Equal(FacilityReason.None, serving.Reason);
        Assert.Equal(3, active.LastStatement!.Upkeep);
        Assert.Equal(6, Assert.Single(report.Queue).WorkDone);
        Assert.False(office.Operational);
        Assert.Same(active, reader.Read(id));
    }

    [Fact]
    public void SuspensionAndCancellationRefreshTheQueueWithoutRewritingPriorReports()
    {
        var sim = Enable(CivilWorld(), authorized: false);
        Install(sim);
        var query = new ConstructionQuery(sim.World, Person(0));
        var id = County(0);
        Assert.False(query.Read(id)!.Authorized);
        Post.SubmitAll(sim, [Order(sim, 0, Authorize)]);
        Assert.True(query.Read(id)!.Authorized);
        Post.SubmitAll(sim, [Order(sim, 0, Build, CountyOffice)]);
        var before = query.Read(id)!;
        var project = Assert.Single(before.Queue);
        Post.SubmitAll(sim, [Order(sim, 0, Suspend)]);
        var paused = query.Read(id)!;
        Assert.False(paused.Authorized);
        Assert.Equal(project, Assert.Single(paused.Queue));
        Assert.Equal(FacilityReason.Unauthorized, paused.LastStatement!.BlockedBy);
        Assert.Equal(0, paused.LastStatement.Materials);
        Post.SubmitAll(sim, [Order(sim, 0, Cancel, project: project.ProjectId)]);
        Assert.Empty(query.Read(id)!.Queue);
        Assert.True(before.Authorized);
        Assert.Equal(project, Assert.Single(before.Queue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LossOfTheOfficerPausesConstructionAndInvalidatesTheirCachedReport(bool captive)
    {
        var sim = Enable(CivilWorld());
        Install(sim);
        var actor = Officer(0);
        var reader = new ConstructionQuery(sim.World, actor);
        var ruler = new ConstructionQuery(sim.World, Person(0));
        var id = County(0);
        Post.SubmitAll(sim, [Order(sim, 0, Build, CountyOffice)]);
        var previous = Assert.IsType<ConstructionView>(reader.Read(id));
        var project = Assert.Single(previous.Queue);
        Condition(sim, captive
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(1))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default));
        Assert.Null(reader.Read(id));
        var delayed = ruler.Read(id)!;
        Assert.Null(delayed.AdministratorId);
        Assert.Equal(project, Assert.Single(delayed.Queue));
        Assert.Equal(FacilityReason.NoAdministrator, delayed.LastStatement!.BlockedBy);
        Assert.Equal(0, delayed.LastStatement.WorkerDays);
        Assert.Equal(actor, previous.AdministratorId);
    }

    [Fact]
    public void AChangeOfExecutiveRevokesAnEarlierReportAndTransfersDecisionAuthority()
    {
        var sim = Enable(CivilWorld(), authorized: false);
        var old = new ConstructionQuery(sim.World, Person(0));
        var next = new ConstructionQuery(sim.World, Post.BlocLeader(0));
        var id = County(0);
        Assert.True(old.Read(id)!.CanIssueOrders);
        Assert.Null(next.Read(id));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(old.Read(id));
        Assert.True(next.Read(id)!.CanIssueOrders);
        var order = Order(sim, 0, Authorize);
        Assert.False(sim.Submit(order).IsValid);
        Post.SubmitAll(sim, [order with { IssuingActor = Post.BlocLeader(0) }]);
        Assert.True(next.Read(id)!.Authorized);
    }

    [Fact]
    public void AControlledOfficialsDeathDoesNotGiveTheirHeirAccessToTheProjects()
    {
        var sim = Enable(CivilWorld(controlOfficer: true, heir: true));
        Install(sim);
        var reader = new ConstructionQuery(sim.World, Person(0));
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
        Assert.Equal(Heir, sim.World.CharacterSuccessions.CampaignContinuity!.ControlledCharacterId);
        Assert.Null(reader.Read(id));
    }

    [Fact]
    public void AConqueredSeatHidesItsQueueUntilPeaceAndReportsDamageToTheReturningRuler()
    {
        var sim = Enable(CivilWorld(), index: 10, existing: [CountyOffice, Irrigation]);
        Install(sim, 10);
        var id = County(10);
        var reader = new ConstructionQuery(sim.World, Officer(10));
        var owner = new ConstructionQuery(sim.World, Person(10));
        var opponent = new ConstructionQuery(sim.World, Person(0));
        Assert.True(reader.Read(id)!.Facilities.Single(f => f.Kind == CountyOffice).Operational);
        Assert.NotNull(owner.Read(id));
        Assert.Null(opponent.Read(id));
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Post.SubmitAll(sim, [WarOrder(sim, WarAction.Fight, 10, 0), Order(sim, 10, Build, MarketHall)]);
        var unfinished = Assert.Single(reader.Read(id)!.Queue);
        Assert.True(unfinished.WorkDone > 0);
        Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(id)!.Occupied);
        Assert.Null(reader.Read(id));
        Assert.Null(owner.Read(id));
        Assert.Null(opponent.Read(id));
        Step(sim, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Step(sim, WarAction.AcceptPeace, 10);
        var returned = Assert.IsType<ConstructionView>(owner.Read(id));
        Assert.False(returned.Authorized);
        Assert.Null(returned.AdministratorId);
        Assert.Equal(unfinished, Assert.Single(returned.Queue));
        var office = returned.Facilities.Single(f => f.Kind == CountyOffice);
        Assert.True(office.Damaged);
        Assert.False(office.Operational);
        Assert.False(returned.Facilities.Single(f => f.Kind == Irrigation).Damaged);
        Assert.Null(reader.Read(id));
        Assert.Null(opponent.Read(id));
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:construction/condition"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);
}

internal static class ConstructionExample
{
    internal static CampaignSimulation Enable(CampaignSimulation sim, int index = 0, bool authorized = true,
        params FacilityKind[] existing) =>
        new(WorldState.Restore(sim.World.CaptureSnapshot() with
        {
            Construction = ConstructionWorldSnapshot.Open(sim.World.Calendar,
                [new ConstructionSite(County(index), existing, authorized)]),
        }));

    internal static CampaignCommand Order(CampaignSimulation sim, int i, ConstructionAction action, FacilityKind? kind = null,
        EntityId? project = null)
    {
        var county = County(i);
        var revision = sim.World.Construction.GetLocality(county)!.Revision;
        return CampaignCommand.Create(new($"command:construction/c{i}/{(int)action}/{revision}"), Person(i % Factions),
            sim.World.Calendar.Date, new ConstructionCommandPayload(action, Faction(i % Factions), county, revision,
                kind, project));
    }
}
