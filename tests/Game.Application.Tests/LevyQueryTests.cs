using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.AdministrationExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.LevyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using static Simulation.Core.LevyAction;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class LevyQueryTests
{
    [Fact]
    public void OnlyAnAuthorizedReaderCanInspectAnActivatedPost()
    {
        var prior = CivilWorld();
        Install(prior);
        var id = County(0);
        Assert.Null(new LevyQuery(prior.World, Person(0)).Read(id));
        var sim = Begin(prior.World.CaptureSnapshot(), 0, 1);
        var reader = new LevyQuery(sim.World, Person(0));
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        Assert.Null(reader.Read(default));
        Assert.Null(reader.Read(new("locality:levy/unknown")));
        Assert.Null(new LevyQuery(sim.World).Read(id));
        foreach (var other in new[] { Person(1), Post.Commander(0), Post.Gatekeeper(0), Officer(0), Post.BlocLeader(0) })
            Assert.Null(new LevyQuery(sim.World, other).Read(id));
        var report = Assert.IsType<LevyView>(reader.Read(id));
        Assert.Same(report, reader.Read(id));
        Assert.Equal(LevyQuery.Version, report.ContractVersion);
        Assert.Equal(Person(0), report.ControlledCharacterId);
        Assert.Equal(id, report.LocalityId);
        Assert.Equal(Post.Stop(0), report.SeatId);
        Assert.Equal(Group(0), report.GroupId);
        Assert.Equal(sim.World.Geography.Armies.Single(a => a.CurrentStopId == Post.Stop(0)).ArmyId, report.ArmyId);
        Assert.True(sim.World.Geography.Graph.TryGetLocality(id, out var locality));
        Assert.Equal(locality.NameKey, report.NameKey);
        Assert.Equal(locality.LabelKey, report.LabelKey);
        Assert.Equal(18, report.Capacity);
        Assert.Equal(0, report.Active);
        Assert.Equal(Faction(0), report.Options.FactionId);
        Assert.Null(report.Options.SubfactionId);
        Assert.Equal(18, report.Options.CanRaise);
        Assert.Equal(0, report.Options.CanResupply);
        Assert.False(report.Options.CanDisband);
        Assert.Equal(10L * sim.World.Calendar.DaysInCurrentTurn, report.Options.CivilianReserve);
        Assert.False(report.Options.Disrupted);
        Assert.Null(report.LastStatement);
        Assert.Null(reader.Read(County(1)));
        Assert.Equal(checksum, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void ReportsTrackLocalRecruitmentRationsAndReturnWithoutMutatingEarlierReads()
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0);
        var id = County(0);
        var reader = new LevyQuery(sim.World, Person(0));
        var before = reader.Read(id)!;
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Raise, 10)]);
        var mobilized = reader.Read(id)!;
        Assert.Same(mobilized, reader.Read(id));
        Assert.True(mobilized.Revision > before.Revision);
        Assert.True(mobilized.Options.CensusRevision > before.Options.CensusRevision);
        Assert.Equal(10, mobilized.Active);
        Assert.Equal(10, mobilized.Ready);
        Assert.Equal(0, mobilized.Options.CanRaise);
        Assert.True(mobilized.Options.CanDisband);
        Assert.Equal(10, mobilized.LastStatement!.Raised);
        Assert.Equal(7, mobilized.LastStatement.StoresSpent);
        Assert.Equal(10 * sim.World.Calendar.DaysInCurrentTurn, mobilized.LastStatement.RationsConsumedTenths);
        Assert.Equal(70, mobilized.RationTenths + mobilized.LastStatement.RationsConsumedTenths);
        Assert.Equal((280 - mobilized.RationTenths) / 10, mobilized.Options.CanResupply);
        Assert.Equal(90, sim.World.Population.GetLocality(id)!.People);
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Resupply, 6)]);
        var fed = reader.Read(id)!;
        Assert.Equal(6, fed.LastStatement!.StoresSpent);
        Assert.Equal(mobilized.RationTenths + 60, fed.RationTenths + fed.LastStatement.RationsConsumedTenths);
        Assert.Equal(0, fed.UnfedDays);
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Disband)]);
        var after = reader.Read(id)!;
        Assert.Equal(LevyRelease.Ordered, after.LastStatement!.Release);
        Assert.Equal(10, after.LastStatement.Returned);
        Assert.Equal(0, after.Active);
        Assert.Equal(0, after.Ready);
        Assert.Equal(100, sim.World.Population.GetLocality(id)!.People);
        Assert.Equal(before.Options.CanRaise, after.Options.CanRaise);
        Assert.Equal(0, before.Active);
        Assert.Null(before.LastStatement);
        Assert.Equal(10, mobilized.Active);
        Assert.Equal(7, mobilized.LastStatement.StoresSpent);
    }

    [Fact]
    public void MigrationAndADepletedDepotCanReduceCapacityWithoutALevyOrder()
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0);
        var id = County(0);
        var reader = new LevyQuery(sim.World, Person(0));
        var before = reader.Read(id)!;
        Post.SubmitAll(sim, [Move(sim, 0, PopulationAction.Migrate)]);
        var moved = reader.Read(id)!;
        Assert.Equal(14, moved.Options.CanRaise);
        Assert.Equal(before.Options.CensusRevision + 1, moved.Options.CensusRevision);
        Assert.Equal(18, before.Options.CanRaise);
        var seat = sim.World.Population.GetSeat(id)!;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:levy/drain"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(Faction(0), Post.Stop(0), Post.Stop(Factions),
                [Road(0)], TransportMode.Foot, seat.Stores))]);
        var drained = reader.Read(id)!;
        Assert.Equal(moved.Options.CensusRevision, drained.Options.CensusRevision);
        Assert.Equal(0, drained.Options.CanRaise);
        Assert.True(drained.Options.CivilianReserve > sim.World.Population.GetSeat(id)!.Stores);
        Assert.Empty(sim.World.CaptureSnapshot().Levies.Decisions);
        Assert.Same(drained, reader.Read(id));
    }

    [Theory]
    [InlineData(GrantKind.Personal)]
    [InlineData(GrantKind.Tributary)]
    public void OnlyAnAppointedTributaryHolderGainsTheAdditionalMandate(GrantKind kind)
    {
        var actor = Post.BlocLeader(0);
        var sim = Begin(CivilWorld(owner: actor).World.CaptureSnapshot(), 0);
        var reader = new LevyQuery(sim.World, actor);
        var executive = new LevyQuery(sim.World, Person(0));
        var id = County(0);
        Install(sim, officer: actor);
        Assert.Null(reader.Read(id));
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Grant, 0, kind: kind)]);
        var grant = sim.World.Administration.GetLocality(id)!.Mandate.Grant!;
        if (kind == GrantKind.Personal)
        {
            Assert.Null(reader.Read(id));
            return;
        }
        var allowed = Assert.IsType<LevyView>(reader.Read(id));
        Assert.NotNull(grant.SubfactionId);
        Assert.Equal(grant.SubfactionId, allowed.Options.SubfactionId);
        Assert.Equal(actor, allowed.ControlledCharacterId);
        Assert.Null(executive.Read(id)!.Options.SubfactionId);
        Assert.Null(new LevyQuery(sim.World, Post.Steward(0)).Read(id));
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Raise, 5) with { IssuingActor = actor }]);
        var issued = Assert.IsType<LevyView>(reader.Read(id));
        Assert.Equal(5, issued.Active);
        Assert.Equal(issued.LastStatement, executive.Read(id)!.LastStatement);
        var json = JsonSerializer.Serialize(issued, SimulationJson.CreateOptions());
        foreach (var token in new[] { "treasury", "command:", "event:", "estate:", "characterStates", "balance",
                     "displacedGroupId", "captiveWarId", "decisions", Visitors(0).Value })
            Assert.DoesNotContain(token, json);
        Post.SubmitAll(sim, [Decision(sim, AdministrationAction.Revoke, 0)]);
        Assert.Null(reader.Read(id));
        Assert.NotNull(executive.Read(id));
        Assert.Equal(5, issued.Active);
    }

    [Fact]
    public void SuspendingTheOfficeStopsNewIssuesButAllowsTheExecutiveToRecallTheLevy()
    {
        var works = ConstructionExample.Enable(CivilWorld(), existing: [FacilityKind.CountyOffice]);
        Install(works);
        var sim = Begin(works.World.CaptureSnapshot(), 0);
        var reader = new LevyQuery(sim.World, Person(0));
        var id = County(0);
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Raise, 10)]);
        var first = reader.Read(id)!;
        Assert.True(first.Options.CanResupply > 0);
        Post.SubmitAll(sim, [ConstructionExample.Order(sim, 0, ConstructionAction.Suspend)]);
        var suspended = reader.Read(id)!;
        Assert.True(suspended.Options.CanDisband);
        Assert.Equal(0, suspended.Options.CanResupply);
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Disband)]);
        Assert.Equal(0, reader.Read(id)!.Options.CanRaise);
        Post.SubmitAll(sim, [ConstructionExample.Order(sim, 0, ConstructionAction.Authorize)]);
        Assert.Equal(18, reader.Read(id)!.Options.CanRaise);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaptivityAndIncapacityInvalidateTheCurrentReportUntilRecovery(bool captive)
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0);
        var actor = Person(0);
        var reader = new LevyQuery(sim.World, actor);
        var id = County(0);
        var original = reader.Read(id)!;
        Condition(sim, captive
            ? new EnterCharacterCustodyAction(actor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Person(10))
            : new IncapacitateCharacterAction(actor, CharacterConditionState.Default));
        Assert.Null(reader.Read(id));
        Assert.True(sim.World.Characters.TryGetCharacterProfile(actor, out var person));
        Condition(sim, captive ? new ReleaseCharacterCustodyAction(actor, person.Condition)
            : new RestoreCharacterCapacityAction(actor, person.Condition));
        Assert.Equal(actor, reader.Read(id)!.ControlledCharacterId);
        Assert.Equal(18, original.Options.CanRaise);
    }

    [Fact]
    public void ADefectionGivesControlButKeepsThePriorSponsorsMilitaryAccountsPrivate()
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0);
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest, CrisisAction.Admit })
            Post.Act(sim, action);
        var id = County(0);
        var prior = new LevyQuery(sim.World, Person(0));
        var recipient = new LevyQuery(sim.World, Person(10));
        Post.SubmitAll(sim, [LevyOrder(sim, 0, Raise, 10)]);
        var initial = prior.Read(id)!;
        Assert.Equal(7, initial.LastStatement!.StoresSpent);
        Assert.Null(recipient.Read(id));
        Post.Act(sim, CrisisAction.Launch);
        Assert.Null(prior.Read(id));
        Assert.True(sim.World.Levies.GetLocality(id)!.LastStatement!.RationsLostTenths > 0);
        var next = Assert.IsType<LevyView>(recipient.Read(id));
        Assert.Equal(Faction(10), next.Options.FactionId);
        Assert.Equal(0, next.Active);
        Assert.False(next.Options.CanReadStatement);
        Assert.Null(next.LastStatement);
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(next, new LevyQuery(restored, Person(10)).Read(id));
        Assert.Equal(7, initial.LastStatement.StoresSpent);
    }

    [Fact]
    public void ACoupReplacesTheExecutiveReadingTheSameGarrison()
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0);
        var previous = new LevyQuery(sim.World, Person(0));
        var next = new LevyQuery(sim.World, Post.BlocLeader(0));
        var id = County(0);
        var initial = previous.Read(id)!;
        Assert.Null(next.Read(id));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(previous.Read(id));
        var installed = next.Read(id)!;
        Assert.Equal(initial.ArmyId, installed.ArmyId);
        Assert.Equal(initial.Options.FactionId, installed.Options.FactionId);
        Assert.Equal(Post.BlocLeader(0), installed.ControlledCharacterId);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionOrCampaignEndRechecksBothLevyMandates(int? heir)
    {
        var sim = Begin(OpenEconomy(continuity: true, child: heir).World.CaptureSnapshot(), 0, 11);
        var reader = new LevyQuery(sim.World, Person(11));
        Assert.Null(reader.Read(County(11)));
        Assert.Equal(Person(0), reader.Read(County(0))!.ControlledCharacterId);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var now = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, now.Date, now.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        Assert.Null(reader.Read(County(0)));
        if (heir is int i) Assert.Equal(Person(i), reader.Read(County(i))!.ControlledCharacterId);
        else Assert.Null(reader.Read(County(11)));
    }

    [Theory]
    [InlineData(PeaceTerms.KeepControl)]
    [InlineData(PeaceTerms.RestoreDefender)]
    public void OccupationCannotExposeTheDefendersPostToAHostileRuler(PeaceTerms terms)
    {
        var sim = Begin(OpenEconomy().World.CaptureSnapshot(), 0, 10);
        var attacker = new LevyQuery(sim.World, Person(0));
        var defender = new LevyQuery(sim.World, Person(10));
        var id = County(10);
        Assert.Null(attacker.Read(id));
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Post.SubmitAll(sim, [WarOrder(sim, WarAction.Fight, 10, 0),
            LevyOrder(sim, 0, Raise, 10), LevyOrder(sim, 10, Raise, 10)]);
        var previous = Assert.IsType<LevyView>(defender.Read(id));
        Assert.Equal(10, previous.Ready);
        Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(id)!.Occupied);
        var own = attacker.Read(County(0))!;
        Assert.True(own.LastStatement!.Fought);
        Assert.Equal(1, own.LastStatement.Killed);
        Assert.Equal(9, own.Active);
        Assert.Null(attacker.Read(id));
        Assert.Null(defender.Read(id));
        Step(sim, WarAction.ProposePeace, terms: terms);
        Step(sim, WarAction.AcceptPeace, 10);
        Assert.Null(attacker.Read(id));
        if (terms == PeaceTerms.RestoreDefender)
        {
            var current = Assert.IsType<LevyView>(defender.Read(id));
            Assert.Equal(previous.ArmyId, current.ArmyId);
            Assert.Equal(0, current.Active);
            Assert.Equal(3, current.Killed);
            Assert.Equal(0, current.Captives);
            Assert.Equal(2, current.LastStatement!.Repatriated);
            Assert.False(current.LastStatement.Fought);
        }
        else Assert.Null(defender.Read(id));
        Assert.Equal(10, previous.Ready);
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new($"command:levy/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action))]);
}

internal static class LevyExample
{
    internal static CampaignSimulation Begin(WorldSnapshot initial, params int[] posts)
    {
        var sites = posts.Select(i => new LevySite(County(i), Group(i),
            initial.Crises.Garrisons.Single(g => g.StopId == Post.Stop(i)).ArmyId, 18)).ToArray();
        return new(WorldState.Restore(initial with { Levies = LevyWorldSnapshot.Open(initial.Calendar, sites) }));
    }

    internal static CampaignCommand LevyOrder(CampaignSimulation sim, int i, LevyAction action, int amount = 0)
    {
        var id = County(i);
        var state = sim.World.Levies.GetLocality(id)!;
        var revision = sim.World.Population.GetLocality(id)!.Revision;
        return CampaignCommand.Create(new($"command:levy/post/{i}/{sim.World.Calendar.TurnIndex}"), Person(i),
            sim.World.Calendar.Date, new LevyCommandPayload(action, Faction(i), id, state.Revision, revision, amount));
    }
}
