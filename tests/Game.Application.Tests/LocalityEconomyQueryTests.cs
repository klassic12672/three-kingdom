using System.Text.Json;
using Simulation.Core;
using static Game.Application.Tests.DiplomaticExample;
using static Game.Application.Tests.EconomyExample;
using static Game.Application.Tests.PopulationExample;
using static Game.Application.Tests.WarExample;
using Post = Game.Application.Tests.CrisisExample;

namespace Game.Application.Tests;

public sealed class LocalityEconomyQueryTests
{
    [Fact]
    public void OnlyTheActingExecutiveCanReadARegisteredEconomy()
    {
        var legacy = Start();
        Assert.Null(new LocalityEconomyQuery(legacy.World, Person(0)).Read(County(0)));
        var sim = OpenEconomy();
        var id = County(0);
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var ruler = new LocalityEconomyQuery(sim.World, Person(0));
        Assert.Null(ruler.Read(default));
        Assert.Null(ruler.Read(new("locality:economy/absent")));
        Assert.Null(new LocalityEconomyQuery(sim.World).Read(id));
        foreach (var actor in new[] { Person(1), Post.Commander(0), Post.Gatekeeper(0), Post.BlocLeader(0) })
            Assert.Null(new LocalityEconomyQuery(sim.World, actor).Read(id));

        var view = ruler.Read(id)!;
        Assert.Same(view, ruler.Read(id));
        Assert.Equal(1, view.ContractVersion);
        Assert.Equal(Person(0), view.ControlledCharacterId);
        Assert.Equal(Faction(0), view.FactionId);
        Assert.Equal(id, view.LocalityId);
        Assert.Equal(Post.Stop(0), view.SeatId);
        Assert.Equal(100, view.People);
        Assert.Equal(20, view.RegisteredHouseholds);
        Assert.Equal(3, view.RefugeeHouseholds);
        Assert.Equal(23, view.SkilledLabor);
        Assert.Equal(500, view.LocalAcceptance);
        Assert.Equal(1_000, view.Stores);
        Assert.Equal(16, view.FarmPlots);
        Assert.Equal(4, view.Workshops);
        Assert.Equal(12, view.MarketStalls);
        Assert.Equal(Road(0), view.TradeRouteId);
        Assert.Equal(0, view.Treasury);
        Assert.Null(view.LastStatement);
        Assert.Null(ruler.Read(County(1)));
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void MovementAndPolicyUpdateReceiptsWithoutChangingEarlierReports()
    {
        var sim = OpenEconomy();
        var reader = new LocalityEconomyQuery(sim.World, Person(0));
        var earlier = reader.Read(County(0))!;
        var firstTurn = sim.World.Calendar;
        Post.SubmitAll(sim, [Policy(sim, 0), Move(sim, 0, PopulationAction.Evacuate)]);
        var current = reader.Read(County(0))!;
        var report = Assert.IsType<LocalityStatement>(current.LastStatement);
        Assert.Equal(firstTurn, report.Period);
        Assert.Equal(earlier.Stores, report.OpeningStores);
        Assert.Equal(current.Stores, report.ClosingStores);
        Assert.Equal(85, current.People);
        Assert.Equal(17, current.RegisteredHouseholds);
        Assert.Equal(300, current.TaxPermille);
        Assert.True(current.FundRelief);
        Assert.True(report.MarketSales > 0 && report.TaxCollected > 0);
        Assert.Equal(report.TaxCollected, current.Treasury);
        Assert.Equal(current.Treasury, reader.Read(County(Factions))!.Treasury);
        Assert.Equal(0, new LocalityEconomyQuery(sim.World, Person(1)).Read(County(1))!.Treasury);
        Assert.DoesNotContain("command:", JsonSerializer.Serialize(current, SimulationJson.CreateOptions()));
        Assert.Equal(100, earlier.People);
        Assert.Equal(0, earlier.Treasury);
        Assert.Null(earlier.LastStatement);
    }

    [Fact]
    public void ASecondPeriodRefreshesTheCacheWithoutAPolicyRevision()
    {
        var sim = OpenEconomy();
        var query = new LocalityEconomyQuery(sim.World, Person(0));
        Post.SubmitAll(sim, [Policy(sim, Factions)]);
        var first = query.Read(County(0))!;
        Assert.Same(first, query.Read(County(0)));
        var nextPeriod = sim.World.Calendar;
        sim.ResolveTurn();
        var next = query.Read(County(0))!;
        Assert.Same(next, query.Read(County(0)));
        Assert.NotSame(first, next);
        Assert.Equal(first.Revision, next.Revision);
        Assert.Equal(nextPeriod, next.LastStatement!.Period);
        Assert.NotEqual(first.LastStatement!.Period, next.LastStatement.Period);
        Assert.True(next.Treasury > first.Treasury);
        Assert.Equal(sim.World.Population.GetSeat(County(0))!.Stores, next.Stores);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReportsDistinguishTreasuryFundedReliefFromAnUnresolvedFamine(bool funded)
    {
        var sim = OpenEconomy();
        var reader = new LocalityEconomyQuery(sim.World, Person(0));
        var seat = County(0);
        var officer = sim.World.Entities.Single().Id;
        var depleted = CampaignCommand.Create(new("command:economy/drain"), officer, sim.World.Calendar.Date,
            new SupplyOrderPayload(Faction(0), Post.Stop(0), Post.Stop(Factions), [Road(0)], TransportMode.Foot, 1_000));
        var policy = Policy(sim, 0);
        var decision = Assert.IsType<EconomicPolicyCommandPayload>(policy.Payload);
        Post.SubmitAll(sim, [depleted, policy with { Payload = decision with { FundRelief = funded } }, Policy(sim, Factions)]);

        var first = reader.Read(seat)!;
        Assert.Equal(20, first.Treasury);
        Assert.Equal(0, first.LastStatement!.ReliefReceived);
        Assert.Equal(10, first.LastStatement.Shortfall);
        Assert.Equal(3, first.ShortageDays);

        sim.ResolveTurn();
        var current = reader.Read(seat)!;
        var buyer = current.LastStatement!;
        var seller = reader.Read(County(Factions))!.LastStatement!;
        Assert.Equal(seller.ReliefSent, buyer.ReliefReceived);
        Assert.Equal(first.Treasury + buyer.TaxCollected + seller.TaxCollected - buyer.ReliefReceived, current.Treasury);
        Assert.Equal(first.People, current.People);
        if (funded)
        {
            Assert.Equal(13, buyer.ReliefReceived);
            Assert.Equal(0, buyer.Shortfall);
            Assert.Equal(0, current.ShortageDays);
            Assert.Null(buyer.DisplacedGroupId);
            Assert.Equal(first.RefugeeHouseholds, current.RefugeeHouseholds);
        }
        else
        {
            Assert.Equal(0, buyer.ReliefReceived);
            Assert.Equal(13, buyer.Shortfall);
            Assert.Equal(Group(0), buyer.DisplacedGroupId);
            Assert.Equal(first.RefugeeHouseholds + 1, current.RefugeeHouseholds);
            Assert.Equal(first.RegisteredHouseholds - 1, current.RegisteredHouseholds);
        }
    }

    [Fact]
    public void LosingControlDoesNotHandThePreviousRulersAccountsToTheNewHolder()
    {
        var sim = OpenEconomy();
        var old = new LocalityEconomyQuery(sim.World, Person(0));
        var next = new LocalityEconomyQuery(sim.World, Person(1));
        var id = County(0);
        Post.SubmitAll(sim, [Policy(sim, 0)]);
        var original = old.Read(id)!;
        Assert.True(original.Treasury > 0);
        Assert.Null(next.Read(id));
        var officer = sim.World.Entities.Single().Id;
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:economy/transfer"), officer, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(0), Faction(1), Post.Gatekeeper(0), 500, [], false))]);
        Assert.Null(old.Read(id));
        var current = next.Read(id)!;
        Assert.Equal(0, current.TaxPermille);
        Assert.False(current.FundRelief);
        Assert.Equal(0, current.Treasury);
        Assert.Equal(Faction(1), current.LastStatement!.ControllerId);
        Assert.Equal(Faction(0), original.LastStatement!.ControllerId);
        Assert.Equal(original.Treasury, old.Read(County(Factions))!.Treasury);
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:economy/vacate"), officer, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Post.Stop(0), null, Post.Gatekeeper(0), 500, [], false))]);
        Assert.Null(next.Read(id));
    }

    [Fact]
    public void OccupationBlocksBothReadersUntilTheSettlement()
    {
        var sim = OpenEconomy();
        var attacker = new LocalityEconomyQuery(sim.World, Person(0));
        var defender = new LocalityEconomyQuery(sim.World, Person(10));
        var id = County(10);
        Post.SubmitAll(sim, [Policy(sim, 10)]);
        var prior = defender.Read(id)!;
        Assert.True(prior.Treasury > 0);
        Step(sim, WarAction.Declare);
        Step(sim, WarAction.Commit);
        Step(sim, WarAction.Commit, 10);
        Step(sim, WarAction.BeginBattle);
        Step(sim, WarAction.Fight);
        Step(sim, WarAction.Fight, 10);
        Step(sim, WarAction.Resolve);
        Assert.True(sim.World.Population.GetSeat(id)!.Occupied);
        Assert.Null(defender.Read(id));
        Assert.Null(attacker.Read(id));
        Step(sim, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Step(sim, WarAction.AcceptPeace, 10);
        Assert.Null(attacker.Read(id));
        var restored = defender.Read(id)!;
        Assert.Equal(Faction(10), restored.FactionId);
        Assert.Equal(0, restored.TaxPermille);
        Assert.NotEqual(prior.LastStatement!.Period, restored.LastStatement!.Period);
    }

    [Fact]
    public void ANewExecutiveSucceedsToTheFactionTreasuryAfterACoup()
    {
        var sim = OpenEconomy();
        var former = new LocalityEconomyQuery(sim.World, Person(0));
        var replacement = new LocalityEconomyQuery(sim.World, Post.BlocLeader(0));
        var id = County(0);
        Post.SubmitAll(sim, [Policy(sim, 0)]);
        var before = former.Read(id)!;
        Assert.Null(replacement.Read(id));
        foreach (var action in new[] { CrisisAction.Organize, CrisisAction.OpenGate, CrisisAction.Attest,
                     CrisisAction.PledgeTroops, CrisisAction.Launch })
            Post.Act(sim, action, CrisisKind.Coup);
        Assert.Null(former.Read(id));
        var after = replacement.Read(id)!;
        Assert.Equal(Post.BlocLeader(0), after.ControlledCharacterId);
        Assert.Equal(before.FactionId, after.FactionId);
        Assert.Equal(before.SeatId, after.SeatId);
        Assert.True(after.Treasury >= before.Treasury);
        Assert.Equal(sim.World.Economy.GetTreasury(after.FactionId), after.Treasury);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaptivityOrIncapacityImmediatelyRevokesTheCachedReport(bool captive)
    {
        var sim = OpenEconomy();
        var reader = new LocalityEconomyQuery(sim.World, Person(0));
        Post.SubmitAll(sim, [Policy(sim, 0)]);
        Assert.NotNull(reader.Read(County(0))!.LastStatement);
        Condition(sim, captive
            ? new EnterCharacterCustodyAction(Person(0), CharacterConditionState.Default,
                CharacterCustodyStatus.Captive, Person(10))
            : new IncapacitateCharacterAction(Person(0), CharacterConditionState.Default));
        Assert.Null(reader.Read(County(0)));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(null)]
    public void SuccessionRechecksTheControlledCharacterOrEndsAccess(int? heir)
    {
        var sim = OpenEconomy(continuity: true, child: heir);
        var query = new LocalityEconomyQuery(sim.World, Person(11));
        Assert.Null(query.Read(County(11)));
        Assert.Equal(Person(0), query.Read(County(0))!.ControlledCharacterId);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.EndCampaign);
        var calendar = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(Person(0), rule, calendar.Date, calendar.TurnIndex);
        Condition(sim, new ResolveCharacterSuccessionDeathAction(Person(0), CharacterConditionState.Default,
            rule, state, null, null, null));
        Assert.Null(query.Read(County(0)));
        if (heir is int i)
            Assert.Equal(Person(i), query.Read(County(i))!.ControlledCharacterId);
        else
            Assert.Null(query.Read(County(11)));
    }

    private static void Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        Post.SubmitAll(sim, [CampaignCommand.Create(new("command:economy/condition"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action))]);
}

internal static class EconomyExample
{
    internal static CampaignSimulation OpenEconomy(int count = 40, int peoplePerFaction = 6,
        bool continuity = false, int? child = null)
    {
        var initial = Start(count, peoplePerFaction, continuity, child).World.CaptureSnapshot();
        var sites = Enumerable.Range(0, count).Select(i => new EconomySite(County(i),
            16, 4, 12, Road(i / Factions % 2 == 0 ? i : i - Factions))).ToArray();
        return new(WorldState.Restore(initial with { Economy = EconomyWorldSnapshot.Open(initial.Calendar, sites) }));
    }

    internal static CampaignCommand Policy(CampaignSimulation sim, int i)
    {
        int owner = i % Factions;
        var revision = sim.World.Economy.GetLocality(County(i))!.Revision;
        return CampaignCommand.Create(new($"command:economy/policy/{i}"), Person(owner), sim.World.Calendar.Date,
            new EconomicPolicyCommandPayload(Faction(owner), County(i), revision, 300, true));
    }
}
