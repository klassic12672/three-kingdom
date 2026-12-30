using System.Text.Json;
using Act = Simulation.Core.CourtAction;
using Blocs = Simulation.Core.Tests.SubfactionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class CourtDecisionTests
{
    internal static readonly EntityId Court = new("court:test/parent");
    internal static readonly EntityId First = new("office:test/first");
    internal static readonly EntityId Second = new("office:test/second");
    internal static readonly EntityId Sponsor = Blocs.Leader;
    internal static readonly EntityId Reviewer = Blocs.RightLeader;
    private static readonly EntityId Ruler = Blocs.Ruler;

    [Fact]
    public void NominationRequiresConsentAndAnIndependentSecondChair()
    {
        var sim = Create();
        Invalid(sim, Sponsor, Act.Nominate, First, Reviewer);
        Invalid(sim, Ruler, Act.Nominate, First, Ruler);
        Invalid(sim, Ruler, Act.Nominate, First, Blocs.Outsider);
        Invalid(sim, Ruler, Act.Nominate, new EntityId("office:test/missing"), Sponsor);
        var pending = Decide(sim, Ruler, Act.Nominate, First, Sponsor).Result;
        Assert.Equal(Sponsor, pending.Nomination!.CandidateId);
        Assert.Null(pending.HeldBy(Sponsor));
        Invalid(sim, Ruler, Act.Nominate, Second, Reviewer);
        Invalid(sim, Reviewer, Act.Accept);
        Invalid(sim, Sponsor, Act.ProposeReserve, floor: 10);
        var stale = Order(sim, Sponsor, Act.Accept);
        Assert.Null(Decide(sim, Sponsor, Act.Decline).Result.Nomination);
        Decide(sim, Ruler, Act.Nominate, First, Sponsor);
        Assert.Null(Decide(sim, Ruler, Act.WithdrawNomination).Result.Nomination);
        Decide(sim, Ruler, Act.Nominate, First, Sponsor);
        Assert.False(sim.Submit(stale with { IssuedDate = sim.World.Calendar.Date }).IsValid);
        var seated = Decide(sim, Sponsor, Act.Accept).Result;
        Assert.Null(seated.Nomination);
        Assert.Equal(Sponsor, seated.First!.HolderId);
        Assert.Equal(1, seated.First.Influence);
        Assert.Equal(0, seated.First.Satisfaction);
        Invalid(sim, Ruler, Act.Nominate, First, Reviewer);
        Invalid(sim, Ruler, Act.Nominate, Second, Sponsor);
        Invalid(sim, Sponsor, Act.ProposeReserve, floor: 10);

        var snapshot = sim.World.CaptureSnapshot();
        var duplicate = seated with { Definition = seated.Definition with { SecondOfficeId = First } };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
        {
            Courts = new(1, [duplicate]),
        }));
    }

    [Fact]
    public void EitherOfficerCanFileButOnlyTheOtherReviewsAndOnlyTheRulerDecides()
    {
        var sim = Seated();
        Invalid(sim, Reviewer, Act.ProposeReserve, floor: -1);
        Invalid(sim, Reviewer, Act.ProposeReserve, floor: 0);
        Invalid(sim, Reviewer, Act.ProposeReserve, floor: 101);
        Invalid(sim, Ruler, Act.ProposeReserve, floor: 20);
        Invalid(sim, Blocs.Outsider, Act.ProposeReserve, floor: 20);
        var filed = Decide(sim, Reviewer, Act.ProposeReserve, floor: 20).Result.Proposal!;
        Assert.Equal(Reviewer, filed.SponsorId);
        Assert.Equal(Sponsor, filed.ReviewerId);
        Assert.Equal(CouncilStage.Filed, filed.Stage);
        Invalid(sim, Reviewer, Act.Support);
        Invalid(sim, Reviewer, Act.Object);
        Invalid(sim, Ruler, Act.Adopt);
        Invalid(sim, Ruler, Act.Reject);
        Invalid(sim, Sponsor, Act.WithdrawProposal);
        Assert.Equal(CouncilStage.Supported, Decide(sim, Sponsor, Act.Support).Result.Proposal!.Stage);
        Invalid(sim, Sponsor, Act.Adopt);
        Invalid(sim, Reviewer, Act.Adopt);
        Assert.Equal(0, sim.World.Courts.GetReserveFloor(Blocs.Parent));
        var ruling = Decide(sim, Ruler, Act.Adopt).Result.Ruling!;
        Assert.Equal(Reviewer, ruling.SponsorId);
        Assert.Equal(CouncilStage.Supported, ruling.Advice);
        Assert.Equal(20, sim.World.Courts.GetReserveFloor(Blocs.Parent));
        Invalid(sim, Sponsor, Act.ProposeReserve, floor: 20);
    }

    [Theory]
    [InlineData(Act.Dismiss)]
    [InlineData(Act.Resign)]
    public void OfficerDepartureClearsUnresolvedAdvice(Act action)
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 10);
        Decide(sim, Reviewer, Act.Support);
        Invalid(sim, Sponsor, Act.Dismiss, Second);
        Invalid(sim, Ruler, Act.Resign);
        var state = action == Act.Dismiss
            ? Decide(sim, Ruler, action, Second).Result
            : Decide(sim, Reviewer, action).Result;
        Assert.Null(state.Second);
        Assert.Null(state.Proposal);
        Assert.Equal(Sponsor, state.First!.HolderId);
        Invalid(sim, Ruler, Act.Adopt);
        Assert.Equal(0, sim.World.Courts.GetReserveFloor(Blocs.Parent));
    }

    [Fact]
    public void OpposedSponsorNeedsAnExplicitLiveRulerBondToAppealWithOneInfluence()
    {
        var sim = Seated();
        var offer = CampaignCommand.Create(new("command:test/patron"), Ruler, sim.World.Calendar.Date,
            new CharacterActionCommandPayload(new PatronageOfferAction(Sponsor)));
        Submit(sim, offer);
        var proposal = CareerIds.DeriveProposalId(CareerProposalKind.PatronageOffer, offer.IssuedDate, offer.CommandId);
        sim.ResolveTurn();
        Submit(sim, CampaignCommand.Create(new("command:test/patron-accept"), Sponsor, sim.World.Calendar.Date,
            new CharacterActionCommandPayload(new RespondToPatronageOfferAction(proposal, CareerProposalResponse.Accept))));
        sim.ResolveTurn();
        var bond = Assert.Single(sim.World.Careers.PatronageBonds);
        Assert.True(bond.IsActive);

        Decide(sim, Sponsor, Act.ProposeReserve, floor: 30);
        Assert.Equal(CouncilStage.Opposed, Decide(sim, Reviewer, Act.Object).Result.Proposal!.Stage);
        Invalid(sim, Ruler, Act.Adopt);
        Invalid(sim, Ruler, Act.Reject);
        Invalid(sim, Reviewer, Act.Appeal, bond: bond.BondId);
        Invalid(sim, Sponsor, Act.Appeal);
        Invalid(sim, Sponsor, Act.Appeal, bond: new EntityId("patronage:test/absent"));
        var appealed = Decide(sim, Sponsor, Act.Appeal, bond: bond.BondId).Result;
        Assert.Equal(CouncilStage.Appealed, appealed.Proposal!.Stage);
        Assert.Equal(bond.BondId, appealed.Proposal.PatronageBondId);
        Assert.Equal(0, appealed.First!.Influence);
        var adopted = Decide(sim, Ruler, Act.Adopt).Result;
        Assert.Equal(CouncilStage.Appealed, adopted.Ruling!.Advice);
        Assert.Equal((1, 1), (adopted.First!.Influence, adopted.First.Satisfaction));
        Assert.Equal((0, -1), (adopted.Second!.Influence, adopted.Second.Satisfaction));

        Decide(sim, Sponsor, Act.ProposeReserve, floor: 50);
        Decide(sim, Reviewer, Act.Object);
        var appeal = Order(sim, Sponsor, Act.Appeal, bond: bond.BondId);
        Submit(sim, appeal, CampaignCommand.Create(new("command:test/patron-end"), Ruler, sim.World.Calendar.Date,
            new CharacterActionCommandPayload(new EndPatronageAction(bond.BondId)), priority: -1));
        Assert.IsType<CommandCancelledEventPayload>(sim.ResolveTurn()[1].Payload);
        Assert.False(Assert.Single(sim.World.Careers.PatronageBonds).IsActive);
        var withdrawn = Decide(sim, Sponsor, Act.WithdrawProposal).Result;
        Assert.Null(withdrawn.Proposal);
        Assert.Equal(1, withdrawn.First!.Influence);
        Assert.Equal(30, withdrawn.Ruling!.ReserveFloor);
    }

    [Fact]
    public void EarnedInfluenceFundsAnAppealAndRejectionRewardsTheDissentingReviewer()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 10);
        Decide(sim, Reviewer, Act.Support);
        var first = Decide(sim, Ruler, Act.Adopt).Result;
        Assert.Equal(2, first.First!.Influence);
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 30);
        Decide(sim, Reviewer, Act.Object);
        var appeal = Decide(sim, Sponsor, Act.Appeal).Result;
        Assert.Equal(0, appeal.First!.Influence);
        Assert.Null(appeal.Proposal!.PatronageBondId);
        var rejected = Decide(sim, Ruler, Act.Reject).Result;
        Assert.Equal(first.Ruling, rejected.Ruling);
        Assert.Equal((0, 0), (rejected.First!.Influence, rejected.First.Satisfaction));
        Assert.Equal((3, 2), (rejected.Second!.Influence, rejected.Second.Satisfaction));
    }

    [Fact]
    public void RepeatedDecisionsBoundInfluenceAndSatisfactionAndRejectPreservesLastRuling()
    {
        var sim = Seated();
        CourtState Vote(long floor, Act decision)
        {
            Decide(sim, Sponsor, Act.ProposeReserve, floor: floor);
            Decide(sim, Reviewer, Act.Support);
            return Decide(sim, Ruler, decision).Result;
        }
        Vote(10, Act.Adopt);
        Vote(20, Act.Adopt);
        var high = Vote(30, Act.Adopt);
        Assert.Equal((3, 2), (high.First!.Influence, high.First.Satisfaction));
        Assert.Equal((3, 2), (high.Second!.Influence, high.Second.Satisfaction));
        for (int i = 0; i < 5; i++)
        {
            var rejected = Vote(40, Act.Reject);
            Assert.Equal(high.Ruling, rejected.Ruling);
            Assert.Null(rejected.Proposal);
        }
        var low = sim.World.Courts.GetCourt(Court)!;
        Assert.Equal((0, -2), (low.First!.Influence, low.First.Satisfaction));
        Assert.Equal((0, -2), (low.Second!.Influence, low.Second.Satisfaction));
    }

    [Fact]
    public void AdoptedFloorCancelsQueuedBlocGrantAndRejectsDirectBypass()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 40);
        Decide(sim, Reviewer, Act.Support);
        var before = sim.World.CaptureSnapshot();
        var alternate = new CampaignSimulation(WorldState.Restore(before));
        var grant = Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 61);
        Submit(alternate, grant);
        var validBeforeRuling = Assert.Single(alternate.ResolveTurn());
        Assert.IsType<SubfactionDecidedEventPayload>(validBeforeRuling.Payload);

        Submit(sim, grant, Order(sim, Ruler, Act.Adopt) with { Priority = -1 });
        var events = sim.ResolveTurn();
        Assert.IsType<CourtDecidedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(Blocs.Total, sim.World.SubfactionGovernance.GetReserve(Blocs.Parent));
        Assert.Null(sim.World.SubfactionGovernance.GetMandate(Blocs.Left));
        var replay = WorldState.Restore(before);
        replay.Apply(events[0]);
        var protectedState = SimulationChecksum.Compute(replay.CaptureSnapshot());
        Assert.Throws<SimulationValidationException>(() => replay.Apply(validBeforeRuling));
        Assert.Equal(protectedState, SimulationChecksum.Compute(replay.CaptureSnapshot()));

        Assert.False(sim.Submit(Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 61)).IsValid);
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 60);
        Assert.Equal(40, sim.World.SubfactionGovernance.GetReserve(Blocs.Parent));
        Assert.Equal(60, sim.World.SubfactionGovernance.GetMandate(Blocs.Left)!.Treasury);
        Assert.False(sim.Submit(Blocs.Order(sim, Ruler, SubfactionAction.Allocate, 1, bloc: Blocs.Right)).IsValid);
        Invalid(sim, Sponsor, Act.ProposeReserve, floor: 41);
    }

    [Fact]
    public void CompetingReviewsResolveByPriorityWithIdenticalReplay()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 20);
        var reversed = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var support = Order(sim, Reviewer, Act.Support);
        var opposition = Order(sim, Reviewer, Act.Object) with { Priority = -1 };
        Submit(sim, support, opposition);
        Submit(reversed, opposition, support);
        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var events = sim.ResolveTurn();
        Assert.Equal(Serialize(events), Serialize(reversed.ResolveTurn()));
        Assert.Equal(Serialize(events), Serialize(replay.ResolveTurn()));
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(CouncilStage.Opposed, sim.World.Courts.GetCourt(Court)!.Proposal!.Stage);
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
    }

    [Theory]
    [InlineData(true, Act.Adopt)]
    [InlineData(false, Act.Adopt)]
    [InlineData(true, Act.Reject)]
    [InlineData(false, Act.Reject)]
    public void DeathOrCaptureBeforeDecisionCancelsRuling(bool death, Act decision)
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 15);
        Decide(sim, Reviewer, Act.Support);
        ICharacterConditionAction loss = death
            ? new ResolveCharacterDeathAction(Reviewer, CharacterConditionState.Default)
            : new EnterCharacterCustodyAction(Sponsor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Blocs.Outsider);
        var before = sim.World.Courts.GetCourt(Court);
        Submit(sim, Order(sim, Ruler, decision), CampaignCommand.Create(new("command:test/court-loss"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(loss),
            priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(before, sim.World.Courts.GetCourt(Court));
        Assert.Equal(0, sim.World.Courts.GetReserveFloor(Blocs.Parent));
        Assert.Equal(Blocs.Total, sim.World.SubfactionGovernance.GetReserve(Blocs.Parent));
    }

    [Fact]
    public void AlteredCouncilDecisionCannotChangePolicyOfficersOrEventOrder()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 40);
        Decide(sim, Reviewer, Act.Support);
        var before = sim.World.CaptureSnapshot();
        var world = WorldState.Restore(before);
        Submit(sim, Order(sim, Ruler, Act.Adopt));
        var change = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<CourtDecidedEventPayload>(change.Payload);
        var result = payload.Result;
        CampaignEvent[] invalid =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:test/forged") },
            change with { Payload = payload with { IssuingCharacterId = Sponsor } },
            change with { Payload = payload with { Before = result } },
            change with { Payload = payload with { Result = result with { Ruling = result.Ruling! with { ReserveFloor = 1 } } } },
            change with { Payload = payload with { Result = result with { First = result.First! with { Influence = 0 } } } },
        ];
        foreach (var item in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => world.Apply(item));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(world.CaptureSnapshot()));
        }
        world.Apply(change);
        Assert.Equal(result, world.Courts.GetCourt(Court));
    }

    internal static CampaignSimulation Create()
    {
        var initial = Blocs.Create().World.CaptureSnapshot();
        var definition = new CourtDefinition(1, Court, Blocs.Parent, new("loc:test/court"), First, Second);
        return new CampaignSimulation(WorldState.Restore(initial with
        {
            Courts = new CourtWorldSnapshot(1, [CourtState.Create(definition)]),
        }));
    }

    internal static CampaignSimulation Seated()
    {
        var sim = Create();
        Decide(sim, Ruler, Act.Nominate, First, Sponsor);
        Decide(sim, Sponsor, Act.Accept);
        Decide(sim, Ruler, Act.Nominate, Second, Reviewer);
        Decide(sim, Reviewer, Act.Accept);
        return sim;
    }

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, Act action,
        EntityId? office = null, EntityId? candidate = null, long? floor = null, EntityId? bond = null)
    {
        long revision = sim.World.Courts.GetCourt(Court)!.Revision;
        return CampaignCommand.Create(new($"command:test/court/{revision}/{(int)action}"), actor, sim.World.Calendar.Date,
            new CourtDecisionCommandPayload(Court, action, revision, office, candidate, floor, bond));
    }

    internal static CourtDecidedEventPayload Decide(CampaignSimulation sim, EntityId actor, Act action,
        EntityId? office = null, EntityId? candidate = null, long? floor = null, EntityId? bond = null)
    {
        var before = sim.World.Courts.GetCourt(Court)!;
        var order = Order(sim, actor, action, office, candidate, floor, bond);
        Submit(sim, order);
        var change = Assert.Single(sim.ResolveTurn());
        Assert.Equal(CourtSystem.EventId(order.IssuedDate, order.CommandId), change.EventId);
        var payload = Assert.IsType<CourtDecidedEventPayload>(change.Payload);
        Assert.Equal(order.Payload, payload.Request);
        Assert.Equal(before, payload.Before);
        Assert.Equal(before.Revision + 1, payload.Result.Revision);
        Assert.Equal(payload.Result, sim.World.Courts.GetCourt(Court));
        return payload;
    }

    private static void Submit(CampaignSimulation sim, params CampaignCommand[] commands)
    {
        foreach (var command in commands)
        {
            var validation = sim.Submit(command);
            Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        }
    }

    private static void Invalid(CampaignSimulation sim, EntityId actor, Act action,
        EntityId? office = null, EntityId? candidate = null, long? floor = null, EntityId? bond = null) =>
        Assert.False(sim.Submit(Order(sim, actor, action, office, candidate, floor, bond)).IsValid);

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());
}
