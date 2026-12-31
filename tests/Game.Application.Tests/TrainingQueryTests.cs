using Simulation.Core;
using static Game.Application.Tests.ArmyExample;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.RecruitmentExample;
using static Game.Application.Tests.TrainingExample;
using static Simulation.Core.TrainingAction;
using Post = Game.Application.Tests.CrisisExample;
using Study = Game.Application.Tests.ProgressionExample;
using Works = Game.Application.Tests.ConstructionExample;

namespace Game.Application.Tests;

public sealed class TrainingQueryTests
{
    [Fact]
    public void OnlyTheExecutiveAndFieldCommanderCanInspectTheirOwnSchools()
    {
        var initial = OpenEconomy().World.CaptureSnapshot();
        var id = PostArmy(initial, 0);
        var site = County(0);
        var prior = Ready(initial, 0);
        Assert.Null(new TrainingQuery(prior.World, Person(0)).Read(id, site));
        var sim = OpenSchool(initial, [0, 1, 10]);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var query = new TrainingQuery(sim.World, Person(0));
        Assert.Null(query.Read(default, site));
        Assert.Null(query.Read(id, default));
        Assert.Null(query.Read(id, County(1)));
        Assert.Null(query.Read(id, County(20)));
        Assert.Null(query.Read(PostArmy(initial, 1), County(1)));
        Assert.Null(new TrainingQuery(sim.World).Read(id, site));
        var view = Assert.IsType<TrainingView>(query.Read(id, site));
        Assert.Same(view, query.Read(id, site));
        var commander = new TrainingQuery(sim.World, Post.Commander(0));
        Assert.Equal(Encode(view with { ControlledCharacterId = Post.Commander(0) }), Encode(commander.Read(id, site)));
        var request = view.Request(Recruit, Post.Witness(0), Line.TypeId);
        foreach (var actor in new[] { Post.Witness(0), Post.Gatekeeper(0), Post.Commander(1), Person(1), Post.BlocLeader(0) })
        {
            var other = new TrainingQuery(sim.World, actor);
            Assert.Null(other.Read(id, site));
            Assert.Null(other.Preview(request));
        }
        Assert.Null(query.Preview(request with { FactionId = Faction(1) }));
        Assert.Null(query.Preview(request with { ArmyId = PostArmy(initial, 1) }));
        Assert.Equal(TrainingQuery.Version, view.ContractVersion);
        Assert.Equal(0, view.ArmyRevision);
        Assert.Equal(0, view.SiteRevision);
        Assert.Equal(0, view.CensusRevision);
        Assert.Equal(Faction(0), view.FactionId);
        Assert.Equal(PostArmy(initial, 0), view.ArmyId);
        Assert.Equal(site, view.LocalityId);
        Assert.True(sim.World.Geography.Graph.TryGetLocality(site, out var place));
        Assert.Equal(place.NameKey, view.LocalityNameKey);
        Assert.Equal(place.LabelKey, view.LabelKey);
        Assert.Equal(sim.World.Armies.GetArmy(id)!.NameKey, view.ArmyNameKey);
        Assert.True(view.Stationed);
        Assert.Empty(view.Queue);
        Assert.Equal(view.Capacity, view.FreeCapacity);
        Assert.Throws<NotSupportedException>(() => ((IList<TrainingStock>)view.Stock).Clear());
        foreach (string token in new[] { "army:crisis/a1", "command:", "event:", "population:", "households",
                     "treasury", "stores", "trainingForce", "availabilityChanges", "decisions", "movements", "strengthChanges" })
            Assert.DoesNotContain(token, Encode(view));
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReceiptChangesTheQueueAndStockWithoutChangingTheEarlierReport(bool executive)
    {
        var sim = Funded();
        var reader = new TrainingQuery(sim.World, executive ? Person(0) : Post.Commander(0));
        TrainingView Read() => reader.Read(Army(0), County(0))!;
        var before = Read();
        var request = before.Request(Recruit, Post.Witness(0), Line.TypeId);
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var quote = Assert.IsType<TrainingQuote>(reader.Preview(request));
        Assert.True(quote.Allowed);
        Assert.Equal(10, quote.People);
        Assert.Equal(7, quote.Days);
        Assert.Equal(10, quote.Kits);
        Assert.Equal(10, quote.Coins);
        Assert.Equal(7, quote.Provisions);
        Assert.Equal(checksum, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        var paid = Issue(sim, before, request);
        var inProgress = Read();
        Assert.NotSame(before, inProgress);
        var head = Assert.Single(inProgress.Queue);
        Assert.Equal(paid.OrderId, head.OrderId);
        Assert.Equal(paid.UnitId, head.UnitId);
        Assert.Equal(quote.People, head.People);
        Assert.Equal(quote.Days, head.DaysRequired);
        Assert.Equal(3, head.DaysDone);
        Assert.Equal(TrainingSystem.IssueKey(head.BlockedBy), head.ReasonKey);
        Assert.Equal(before.FreeCapacity - quote.People, inProgress.FreeCapacity);
        Assert.Equal(Kits(before) - quote.Kits, Kits(inProgress));
        Assert.False(reader.Preview(request)!.Allowed);
        Assert.Throws<NotSupportedException>(() => ((IList<TrainingJobView>)inProgress.Queue).Clear());
        sim.ResolveTurn();
        var done = Read();
        Assert.Empty(done.Queue);
        Assert.Equal(before.FreeCapacity, done.FreeCapacity);
        Assert.Equal(Kits(inProgress), Kits(done));
        Assert.Empty(before.Queue);
        Assert.Equal(3, Assert.Single(inProgress.Queue).DaysDone);
        Assert.Equal(0, before.ArmyRevision);
        Assert.True(done.ArmyRevision > before.ArmyRevision);
        Assert.True(reader.Preview(done.Request(Disband, head.GeneralId, head.TypeId, head.UnitId))!.Allowed);
        var unit = sim.World.Armies.GetArmy(Army(0))!.Contingents.SelectMany(c => c.Units).Single(u => u.UnitId == head.UnitId);
        Assert.Equal(head.People, unit.Manpower);
        Assert.Equal(head.TypeId, unit.TypeId);
    }

    [Theory]
    [InlineData(9, 10, true, TrainingIssue.Capacity)]
    [InlineData(10, 9, true, TrainingIssue.Equipment)]
    [InlineData(10, 10, false, TrainingIssue.Funds)]
    public void ARejectedPreviewExplainsTheShortageAndSpendsNothing(int capacity, int kits, bool funded,
        TrainingIssue issue)
    {
        var sim = OpenSchool(OpenEconomy().World.CaptureSnapshot(), [0], capacity: capacity, kits: kits);
        if (funded) Fund(sim, [0]);
        var query = new TrainingQuery(sim.World, Person(0));
        var prior = query.Read(Army(0), County(0))!;
        var order = prior.Request(Recruit, Post.Witness(0), Line.TypeId);
        var checksum = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var reason = query.Preview(order)!;
        Assert.False(reason.Allowed);
        Assert.Equal(issue, reason.Issue);
        Assert.Equal(TrainingSystem.IssueKey(issue), reason.ReasonKey);
        Assert.Same(prior, query.Read(Army(0), County(0)));
        Assert.Equal(checksum, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Empty(prior.Queue);
    }

    [Fact]
    public void AnOfficerCanCancelAfterTheArmyLeavesButCannotKeepInspectingAfterward()
    {
        var sim = Funded();
        var reader = new TrainingQuery(sim.World, Post.Commander(0));
        var id = Army(0);
        var site = County(0);
        var before = reader.Read(id, site)!;
        var order = Issue(sim, before, before.Request(Recruit, Post.Witness(0), Line.TypeId));
        var prior = reader.Read(id, site)!;
        var date = sim.World.Calendar.Date;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:training/depart"), sim.World.Entities.Single().Id,
            date, new MovementOrderPayload(id, [Road(0)], TransportMode.Foot, MovementStance.Normal,
                date, MovementFallback.Wait))]);
        var remote = Assert.IsType<TrainingView>(reader.Read(id, site));
        Assert.False(remote.Stationed);
        Assert.True(prior.Stationed);
        var paused = Assert.Single(remote.Queue);
        Assert.Equal(TrainingIssue.NotStationed, paused.BlockedBy);
        Assert.Equal(3, paused.DaysDone);
        Assert.Equal(order.OrderId, paused.OrderId);
        Assert.Equal(TrainingSystem.IssueKey(TrainingIssue.NotStationed), paused.ReasonKey);
        var cancel = remote.Request(Cancel, paused.GeneralId, paused.TypeId, paused.OrderId);
        Assert.True(reader.Preview(cancel)!.Allowed);
        var restored = new TrainingQuery(WorldState.Restore(sim.World.CaptureSnapshot()), Post.Commander(0));
        Assert.Equal(Encode(remote), Encode(restored.Read(id, site)));
        Assert.True(restored.Preview(cancel)!.Allowed);
        Issue(sim, remote, cancel);
        Assert.Null(reader.Read(id, site));
        Assert.Null(reader.Preview(cancel));
        Assert.Equal(100, sim.World.Population.GetLocality(site)!.People);
    }

    [Fact]
    public void ACommitmentPausesGraduationAndAnExecutiveCanRecallTheClass()
    {
        var sim = Funded();
        WarExample.Step(sim, WarAction.Declare);
        var reader = new TrainingQuery(sim.World, Person(0));
        var before = reader.Read(Army(0), County(0))!;
        Issue(sim, before, before.Request(Recruit, Post.Witness(0), Line.TypeId));
        var prior = reader.Read(Army(0), County(0))!;
        WarExample.Step(sim, WarAction.Commit);
        var report = reader.Read(Army(0), County(0))!;
        var job = Assert.Single(report.Queue);
        Assert.Equal(TrainingIssue.Committed, job.BlockedBy);
        Assert.Equal(Assert.Single(prior.Queue).DaysDone, job.DaysDone);
        var cancel = report.Request(Cancel, job.GeneralId, job.TypeId, job.OrderId);
        Assert.True(reader.Preview(cancel)!.Allowed);
        Issue(sim, report, cancel);
        Assert.Empty(reader.Read(Army(0), County(0))!.Queue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LossOfCommandRevokesTheCachedReaderAndKeepsTheExecutiveInformed(bool custody)
    {
        var sim = Funded();
        var query = new TrainingQuery(sim.World, Post.Commander(0));
        var ruler = new TrainingQuery(sim.World, Person(0));
        var prior = query.Read(Army(0), County(0))!;
        Issue(sim, prior, prior.Request(Recruit, Post.Witness(0), Line.TypeId));
        var queued = query.Read(Army(0), County(0))!;
        var head = Assert.Single(queued.Queue);
        var cancel = queued.Request(Cancel, head.GeneralId, head.TypeId, head.OrderId);
        ICharacterConditionAction action = custody
            ? new EnterCharacterCustodyAction(Post.Commander(0), CharacterConditionState.Default,
                CharacterCustodyStatus.Captive, Person(1))
            : new IncapacitateCharacterAction(Post.Commander(0), CharacterConditionState.Default);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:training/condition"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);
        Assert.Null(query.Read(Army(0), County(0)));
        Assert.Null(query.Preview(cancel));
        var current = ruler.Read(Army(0), County(0))!;
        var paused = Assert.Single(current.Queue);
        Assert.Equal(TrainingIssue.Unavailable, paused.BlockedBy);
        Assert.True(ruler.Preview(current.Request(Cancel, paused.GeneralId, paused.TypeId, paused.OrderId))!.Allowed);
        Assert.Equal(3, head.DaysDone);
    }

    [Fact]
    public void PendingOrdersAreInvisibleUntilResolutionAndAPausedGeneralCanBeRecalled()
    {
        var sim = Funded();
        var commander = new TrainingQuery(sim.World, Post.Commander(0));
        var school = commander.Read(Army(0), County(0))!;
        var request = school.Request(Recruit, Post.Witness(0), Line.TypeId);
        var quote = commander.Preview(request);
        Assert.True(quote!.Allowed);
        Assert.True(sim.Submit(Order(sim, school, request)).IsValid);
        Assert.Equal(Encode(school), Encode(commander.Read(Army(0), County(0))));
        Assert.Equal(Encode(quote), Encode(commander.Preview(request)));
        var pending = sim.World.CaptureSnapshot();
        Assert.Single(pending.PendingCommands);
        var replay = new CampaignSimulation(WorldState.Restore(pending));
        var ruler = new TrainingQuery(replay.World, Person(0));
        var restored = ruler.Read(Army(0), County(0))!;
        Assert.Empty(restored.Queue);
        Assert.Equal(Kits(school), Kits(restored));
        Assert.Equal(Encode(quote), Encode(ruler.Preview(request)));
        replay.ResolveTurn();
        var enlisted = ruler.Read(Army(0), County(0))!;
        var atWork = Assert.Single(enlisted.Queue);
        var action = new IncapacitateCharacterAction(Post.Witness(0), CharacterConditionState.Default);
        Post.SubmitAll(replay, [CampaignCommand.Create(new("command:training/pause"),
            CharacterConditionSystem.AuthoritativeActorId, replay.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action))]);
        var current = ruler.Read(Army(0), County(0))!;
        var paused = Assert.Single(current.Queue);
        Assert.Equal(TrainingIssue.Unavailable, paused.BlockedBy);
        Assert.Equal(atWork.DaysDone, paused.DaysDone);
        Assert.Equal(Kits(enlisted), Kits(current));
        Assert.Equal(TrainingIssue.Unavailable,
            ruler.Preview(current.Request(Recruit, paused.GeneralId, paused.TypeId))!.Issue);
        var recall = current.Request(Cancel, paused.GeneralId, paused.TypeId, paused.OrderId);
        Assert.True(ruler.Preview(recall)!.Allowed);
        Assert.True(new TrainingQuery(replay.World, Post.Commander(0)).Preview(recall)!.Allowed);
        Issue(replay, current, recall);
        var released = ruler.Read(Army(0), County(0))!;
        Assert.Empty(released.Queue);
        Assert.Equal(Kits(school), Kits(released));
    }

    [Fact]
    public void ASeizedTrainingSiteReleasesTheClassAndClosesTheFormerReadersReport()
    {
        var sim = Funded(0, 10);
        var ruler = new TrainingQuery(sim.World, Person(10));
        var commander = new TrainingQuery(sim.World, Post.Commander(10));
        var victor = new TrainingQuery(sim.World, Person(0));
        var id = Army(10);
        var site = County(10);
        WarExample.Step(sim, WarAction.Declare);
        WarExample.Step(sim, WarAction.Commit);
        var prior = ruler.Read(id, site)!;
        Issue(sim, prior, prior.Request(Recruit, Post.Witness(10), Line.TypeId));
        WarExample.Step(sim, WarAction.Commit, 10);
        WarExample.Step(sim, WarAction.BeginBattle);
        WarExample.Step(sim, WarAction.Fight);
        WarExample.Step(sim, WarAction.Fight, 10);
        var before = Assert.IsType<TrainingView>(commander.Read(id, site));
        var job = Assert.Single(before.Queue);
        Assert.Equal(TrainingIssue.Committed, job.BlockedBy);
        Assert.NotNull(ruler.Read(id, site));
        WarExample.Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(site)!.Occupied);
        Assert.Null(ruler.Read(id, site));
        Assert.Null(commander.Read(id, site));
        Assert.Null(victor.Read(id, site));
        Assert.Null(victor.Read(Army(0), site));
        var cancel = before.Request(Cancel, job.GeneralId, job.TypeId, job.OrderId);
        Assert.Null(ruler.Preview(cancel));
        Assert.Null(commander.Preview(cancel));
        Assert.Null(victor.Preview(cancel with { ArmyId = Army(0), FactionId = Faction(0) }));
        Assert.Equal(Kits(prior) - job.People, Kits(before));
        Assert.Equal(10, Assert.Single(before.Queue).People);
        var released = sim.World.Training.GetLocality(site)!;
        Assert.Empty(released.Queue);
        Assert.Equal(10, released.LastStatement!.Released);
        Assert.Equal(Kits(prior), released.Site.Stock.Single(s => s.TypeId == Line.TypeId).Kits);
        var replay = WorldState.Restore(sim.World.CaptureSnapshot());
        var former = new TrainingQuery(replay, Person(10));
        Assert.Null(former.Read(id, site));
        Assert.Null(former.Preview(cancel));
    }

    [Fact]
    public void TwoArmiesAtOneSchoolCannotReadEachOthersQueue()
    {
        var sim = Funded(0, 10);
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.Admit, CrisisAction.Launch })
            Post.Act(sim, action);
        var date = sim.World.Calendar.Date;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:training/return"), sim.World.Entities.Single().Id,
            date, new MovementOrderPayload(Army(10), [new("route:warview/r0/10")], TransportMode.Foot, MovementStance.Normal,
                date, MovementFallback.Wait))]);
        var first = new TrainingQuery(sim.World, Post.Commander(0));
        var second = new TrainingQuery(sim.World, Post.Commander(10));
        var initial = first.Read(Army(0), County(0))!;
        var paid = Issue(sim, initial, initial.Request(Recruit, Post.Witness(0), Line.TypeId));
        Assert.Null(new TrainingQuery(sim.World, Person(0)).Read(Army(0), County(0)));
        var neighbor = Assert.IsType<TrainingView>(second.Read(Army(10), County(0)));
        Assert.Equal(initial.FreeCapacity - paid.People, neighbor.FreeCapacity);
        Assert.Empty(neighbor.Queue);
        Assert.DoesNotContain(paid.OrderId.Value, Encode(neighbor));
        Assert.DoesNotContain(paid.UnitId.Value, Encode(neighbor));
        Assert.DoesNotContain(Army(0).Value, Encode(neighbor));
        Assert.False(second.Preview(neighbor.Request(Cancel, Post.Witness(10), Line.TypeId, paid.OrderId))?.Allowed ?? false);
        Assert.Equal(paid.OrderId, Assert.Single(first.Read(Army(0), County(0))!.Queue).OrderId);
    }

    [Fact]
    public void ReplacementsKeepTheirUnitIdentityAndReportTheRemainingIntegrationDays()
    {
        var sim = OpenSchool(OpenEconomy().World.CaptureSnapshot(), [0], replacements: true);
        Fund(sim, [0]);
        var query = new TrainingQuery(sim.World, Person(0));
        var before = query.Read(Army(0), County(0))!;
        var target = sim.World.Armies.GetArmy(Army(0))!.Contingents[0].Units[0];
        var request = before.Request(Replace, Post.Commander(0), Archers.TypeId, target.UnitId, 5);
        Assert.True(query.Preview(request)!.Allowed);
        Issue(sim, before, request);
        Assert.Empty(query.Read(Army(0), County(0))!.Integrating);
        sim.ResolveTurn();
        var after = query.Read(Army(0), County(0))!;
        var integrating = Assert.Single(after.Integrating);
        Assert.Equal(target.UnitId, integrating.UnitId);
        Assert.Equal(TrainingSystem.IntegrationDays, integrating.DaysRemaining);
        Assert.Equal(before.ArmyRevision + 1, after.ArmyRevision);
        sim.ResolveTurn();
        Assert.Equal(4, Assert.Single(query.Read(Army(0), County(0))!.Integrating).DaysRemaining);
        sim.ResolveTurn();
        Assert.Empty(query.Read(Army(0), County(0))!.Integrating);
        Assert.Equal(TrainingSystem.IntegrationDays, integrating.DaysRemaining);
    }

    [Fact]
    public void AStudySuspensionAndAnUnfinishedRequirementGiveTheSamePrivatePreview()
    {
        var civil = Works.Enable(AdministrationExample.CivilWorld(),
            existing: [FacilityKind.CountyOffice, FacilityKind.MarketHall]);
        AdministrationExample.Install(civil);
        Fund(civil, [0]);
        var initial = civil.World.CaptureSnapshot();
        var type = Line with { Requirements = [Permit] };
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, [Roster(initial, 0, 17)]),
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar, Research(1, FacilityKind.CountyOffice),
                [new ResearchOwner(Faction(0), Study.Civil, County(0))]),
            Recruitment = RecruitmentWorldSnapshot.Open(initial.Calendar, new(1, [type],
                [new(Post.Witness(0), 6, 4000, [Rule(type.Category)])])),
        }));
        sim = Activate(sim, [School(0, [LineStock])]);
        var query = new TrainingQuery(sim.World, Post.Commander(0));
        TrainingQuote Read()
        {
            var view = query.Read(Army(0), County(0))!;
            return query.Preview(view.Request(Recruit, Post.Witness(0), type.TypeId))!;
        }
        var blocked = Read();
        Assert.Equal(TrainingIssue.Permission, blocked.Issue);
        Assert.Equal(RecruitmentIssue.CapabilityRequired, Assert.Single(blocked.Blocks).Issue);
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentBlock>)blocked.Blocks).Clear());
        Advance(sim, 0);
        Assert.True(Read().Allowed);
        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Suspend)]);
        var paused = Read();
        Assert.False(paused.Allowed);
        var reason = Assert.Single(paused.Blocks);
        Assert.Equal(RecruitmentIssue.CapabilityRequired, reason.Issue);
        Assert.Null(reason.Facility);
        Assert.Equal(Permit, reason.Requirement);
        Assert.DoesNotContain(Node.Value, Encode(paused));
        Assert.Equal(Encode(blocked), Encode(paused));
        Post.SubmitAll(sim, [Works.Order(sim, 0, ConstructionAction.Authorize)]);
        Assert.True(Read().Allowed);
    }

    [Fact]
    public void AChangeOfExecutiveReplacesTheAuthorizedReaderWithoutEditingThePriorView()
    {
        var sim = Funded();
        var ruler = new TrainingQuery(sim.World, Person(0));
        var next = new TrainingQuery(sim.World, Post.BlocLeader(0));
        var id = Army(0);
        var county = County(0);
        var prior = ruler.Read(id, county)!;
        Assert.Null(next.Read(id, county));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(ruler.Read(id, county));
        Assert.Null(ruler.Preview(prior.Request(Recruit, Post.Witness(0), Line.TypeId)));
        var current = Assert.IsType<TrainingView>(next.Read(id, county));
        Assert.Equal(Post.BlocLeader(0), current.ControlledCharacterId);
        Assert.Equal(Person(0), prior.ControlledCharacterId);
        Assert.Equal(prior.ArmyId, current.ArmyId);
        Assert.Equal(prior.FactionId, current.FactionId);
        Assert.True(next.Preview(current.Request(Recruit, Post.Witness(0), Line.TypeId))!.Allowed);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void ContinuityOrCampaignEndSupersedesTheInitialReader(int? heir)
    {
        var initial = OpenEconomy(continuity: true, child: heir).World.CaptureSnapshot();
        var sim = OpenSchool(initial, [0, 11]);
        var reader = new TrainingQuery(sim.World, Person(11));
        var prior = Assert.IsType<TrainingView>(reader.Read(Army(0), County(0)));
        Assert.Null(reader.Read(Army(11), County(11)));
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()), [SuccessionLegalBasis.BiologicalDescendant],
            false, [], 0, SuccessionContestResolutionMode.RecordDispute, 64, 16, true,
            SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var period = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, period.Date, period.TurnIndex);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:training/successor"),
            CharacterConditionSystem.AuthoritativeActorId, period.Date,
            new CharacterConditionActionCommandPayload(new ResolveCharacterSuccessionDeathAction(Person(0),
                CharacterConditionState.Default, rule, state, null, null, null)))]);
        Assert.Null(reader.Read(Army(0), County(0)));
        Assert.Null(reader.Preview(prior.Request(Recruit, Post.Witness(0), Line.TypeId)));
        if (heir.HasValue) Assert.Equal(Person(11), reader.Read(Army(11), County(11))!.ControlledCharacterId);
        else Assert.Null(reader.Read(Army(11), County(11)));
    }
}

internal static class TrainingExample
{
    internal static EntityId Army(int i) => new($"army:crisis/a{i}");
    internal static readonly RecruitmentType Line = Template(UnitCategory.LineInfantry);
    internal static readonly RecruitmentType Archers = Template(UnitCategory.Archers) with
        { TypeId = new("unit_type:army/bow"), Manpower = 175 };
    internal static readonly TrainingStock LineStock = new(Line.TypeId, new("equipment:training/pole"), null, null, 0, 25);

    internal static TrainingSite School(int i, IReadOnlyList<TrainingStock> stock, int capacity = 20) =>
        new(County(i), Group(i), capacity, stock);

    internal static CampaignSimulation Activate(CampaignSimulation sim, IReadOnlyList<TrainingSite> sites) =>
        new(WorldState.Restore(sim.World.CaptureSnapshot() with { Training = TrainingWorldSnapshot.Open(sim.World, sites) }));

    internal static CampaignSimulation OpenSchool(WorldSnapshot initial, int[] posts, bool reverse = false,
        int capacity = 20, int kits = 25, bool replacements = false)
    {
        ArmyState Standing(int i)
        {
            var roster = Roster(initial, i, replacements ? 18 : 17);
            if (replacements)
            {
                var wings = roster.Contingents.ToArray();
                var units = wings[0].Units.ToArray();
                units[0] = units[0] with { AuthorizedStrength = units[0].Manpower + 8 };
                wings[0] = wings[0] with { Units = units };
                roster = roster with { Contingents = wings };
            }
            return roster;
        }
        var rosters = posts.Select(Standing).ToArray();
        var profiles = rosters.SelectMany(a => a.Contingents)
            .Select(c => new GeneralCommandProfile(c.GeneralId, 6, 4_000, [Rule(Line.Category), Rule(Archers.Category)]))
            .ToArray();
        RecruitmentType[] types = [Line, Archers];
        TrainingStock[] stock = [LineStock with { Kits = kits },
            new(Archers.TypeId, new("equipment:army/bow"), new("equipment:army/coat"), null, 10, kits)];
        if (reverse)
        {
            Array.Reverse(rosters);
            Array.Reverse(profiles);
            Array.Reverse(types);
            Array.Reverse(stock);
        }
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Armies = ArmyWorldSnapshot.Open(initial.Calendar, rosters),
            Recruitment = RecruitmentWorldSnapshot.Open(initial.Calendar, new(1, types, profiles)),
        }));
        var sites = posts.Select(i => School(i, stock, capacity)).ToArray();
        if (reverse) Array.Reverse(sites);
        return Activate(sim, sites);
    }

    internal static CampaignSimulation Funded(params int[] posts)
    {
        if (posts.Length == 0) posts = [0];
        var sim = OpenSchool(OpenEconomy().World.CaptureSnapshot(), posts);
        Fund(sim, posts);
        return sim;
    }

    internal static void Fund(CampaignSimulation sim, int[] posts)
    {
        Post.SubmitAll(sim, posts.Select(i => Policy(sim, i)));
        sim.ResolveTurn();
        Assert.All(posts, i => Assert.True(sim.World.Economy.GetTreasury(Faction(i)) >= Line.Manpower));
    }

    internal static long Kits(TrainingView view) => view.Stock.Single(s => s.TypeId == Line.TypeId).Kits;

    internal static CampaignCommand Order(CampaignSimulation sim, TrainingView before, TrainingCommandPayload request) =>
        CampaignCommand.Create(new($"command:training/{request.ArmyId.Value.Split(':')[1]}/{sim.World.Calendar.TurnIndex}"),
            before.ControlledCharacterId, sim.World.Calendar.Date, request);

    internal static TrainingDecidedEventPayload Issue(CampaignSimulation sim, TrainingView before, TrainingCommandPayload request)
    {
        var order = Order(sim, before, request);
        Post.SubmitAll(sim, [order]);
        return Assert.IsType<TrainingDecidedEventPayload>(Assert.Single(sim.RecentEvents,
            e => e.CausalId == order.CommandId).Payload);
    }
}
