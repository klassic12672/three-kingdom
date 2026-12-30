using System.Text.Json;
using Act = Simulation.Core.SubfactionAction;

namespace Simulation.Core.Tests;

public sealed class SubfactionDecisionTests
{
    internal const long Total = 100;
    internal static readonly EntityId Parent = GeographyFixture.FactionOne;
    internal static readonly EntityId Left = new("subfaction:test/left");
    internal static readonly EntityId Right = new("subfaction:test/right");
    internal static readonly EntityId Ruler = new("character:test/ruler");
    internal static readonly EntityId Leader = new("character:test/left-leader");
    internal static readonly EntityId Steward = new("character:test/left-steward");
    internal static readonly EntityId RightLeader = new("character:test/right-leader");
    internal static readonly EntityId RightSteward = new("character:test/right-steward");
    internal static readonly EntityId Outsider = new("character:test/outsider");

    [Fact]
    public void RecognitionRemitsPledgeAndChangesWhoSettlesAidWithoutTransferringOtherRights()
    {
        var sim = Create();
        EstablishPersonalTies(sim);
        var before = sim.World.CaptureSnapshot();
        Assert.Equal(Total, sim.World.SubfactionGovernance.GetReserve(Parent));
        Assert.Null(sim.World.SubfactionGovernance.GetMandate(Left));
        Decide(sim, Ruler, Act.Allocate, 70);
        Decide(sim, Ruler, Act.Allocate, 10, bloc: Right);
        Decide(sim, RightLeader, Act.NominateSteward, target: RightSteward, bloc: Right);
        Decide(sim, RightSteward, Act.AcceptSteward, bloc: Right);
        Decide(sim, RightLeader, Act.ProposeAutonomy, 8, bloc: Right);
        Decide(sim, Leader, Act.NominateSteward, target: Steward);
        Decide(sim, Steward, Act.AcceptSteward);
        var aid = Decide(sim, Leader, Act.ProposeAid, 10, Right);
        Assert.Equal(new SubfactionMotion(SubfactionObjective.AidSibling, 10, Right, false), aid.Result.Motion);
        var endorsed = Decide(sim, Steward, Act.Endorse);
        Assert.True(endorsed.Result.Motion!.Endorsed);
        Assert.Null(endorsed.RecipientResult);
        AssertFunds(sim, 20, 70, 10);
        var settled = Decide(sim, Ruler, Act.Approve);
        AssertTransfer(settled, 10);
        AssertFunds(sim, 20, 60, 20);

        Decide(sim, Leader, Act.ProposeAutonomy, 20);
        Decide(sim, Steward, Act.Endorse);
        AssertFunds(sim, 20, 60, 20);
        var grant = Decide(sim, Ruler, Act.Approve).Result;
        Assert.Equal(new AutonomyGrant(Ruler, Steward, 20, grant.Revision, grant.LastCommandId, grant.ChangedOn), grant.Recognition);
        Assert.Null(grant.Motion);
        AssertFunds(sim, 40, 40, 20);
        Reject(sim, Leader, Act.ProposeAutonomy, 1);
        Decide(sim, Leader, Act.ProposeAid, 15, Right);
        var local = Decide(sim, Steward, Act.Endorse);
        AssertTransfer(local, 15);
        Assert.Equal(grant.Recognition, local.Result.Recognition);
        Assert.Equal(RightSteward, local.RecipientResult!.StewardId);
        Assert.Equal(new SubfactionMotion(SubfactionObjective.SeekAutonomy, 8, null, false), local.RecipientResult.Motion);
        AssertFunds(sim, 40, 25, 35);
        Reject(sim, Ruler, Act.Approve);

        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Serialize(before.Geography), Serialize(after.Geography));
        Assert.Equal(Serialize(before.Politics), Serialize(after.Politics));
        Assert.Equal(Serialize(before.Careers), Serialize(after.Careers));
        Assert.Equal(Serialize(before.CharacterResources), Serialize(after.CharacterResources));
        Assert.Equal(Serialize(before.CharacterSuccessions), Serialize(after.CharacterSuccessions));
    }

    [Fact]
    public void OverlappingLeadershipCannotSelfFundOrRatifyAndForeignBlocsCannotReceiveAid()
    {
        var state = Funded().World.CaptureSnapshot();
        var politics = state.Politics;
        var overlapping = new CampaignSimulation(WorldState.Restore(state with
        {
            Politics = politics with { Factions = [politics.Factions[0] with { LeaderCharacterId = Leader }] },
        }));
        Reject(overlapping, Leader, Act.Allocate, 1);
        Reject(overlapping, Leader, Act.ProposeAutonomy, 1);
        AssertFunds(overlapping, 30, 70, 0);

        var beneficiaryRuler = new CampaignSimulation(WorldState.Restore(state with
        {
            Politics = politics with { Factions = [politics.Factions[0] with { LeaderCharacterId = RightLeader }] },
        }));
        Reject(beneficiaryRuler, Leader, Act.ProposeAid, 5, Right);
        AssertFunds(beneficiaryRuler, 30, 70, 0);

        EntityId foreign = GeographyFixture.FactionTwo;
        var separate = new CampaignSimulation(WorldState.Restore(state with
        {
            Politics = politics with
            {
                Factions = [.. politics.Factions, new(1, foreign, new("loc:test/foreign"), Outsider)],
                Subfactions = politics.Subfactions.Select(b =>
                    b.SubfactionId == Right ? b with { ParentFactionId = foreign } : b).ToArray(),
                Memberships = [.. politics.Memberships.Select(m =>
                    m.SubfactionId == Right ? m with { FactionId = foreign } : m), new(1, Outsider, foreign, null)],
            },
        }));
        Reject(separate, Leader, Act.ProposeAid, 5, Right);
        AssertFunds(separate, 30, 70, 0);
    }

    [Fact]
    public void EachDecisionRequiresTheRightIndependentActorAndTerms()
    {
        var sim = Create();
        Reject(sim, Leader, Act.Allocate, 20);
        Reject(sim, Ruler, Act.Allocate, 0);
        Reject(sim, Ruler, Act.Allocate, -1);
        Reject(sim, Ruler, Act.Allocate, long.MaxValue);
        Decide(sim, Ruler, Act.Allocate, 40);
        foreach (var invalid in new[] { Leader, Ruler, RightSteward, Outsider })
        {
            Reject(sim, Leader, Act.NominateSteward, target: invalid);
        }
        Reject(sim, RightLeader, Act.NominateSteward, target: Steward);
        var nominated = Decide(sim, Leader, Act.NominateSteward, target: Steward).Result;
        Assert.False(nominated.StewardConfirmed);
        Assert.Equal(Steward, nominated.StewardId);
        Reject(sim, Leader, Act.AcceptSteward);
        Reject(sim, Steward, Act.Endorse);
        Reject(sim, Leader, Act.ProposeAutonomy, 10);
        var stale = Order(sim, Steward, Act.AcceptSteward);
        Assert.Null(Decide(sim, Steward, Act.DeclineSteward).Result.StewardId);
        Decide(sim, Leader, Act.NominateSteward, target: Steward);
        Assert.False(sim.Submit(stale with { IssuedDate = sim.World.Calendar.Date }).IsValid);
        Assert.True(Decide(sim, Steward, Act.AcceptSteward).Result.StewardConfirmed);
        Reject(sim, Leader, Act.ProposeAid, 10, Left);
        Reject(sim, Leader, Act.ProposeAid, 10, Parent);
        Reject(sim, Leader, Act.ProposeAutonomy, 41);
        Reject(sim, Leader, Act.ProposeAutonomy, 10, Right);
        Reject(sim, Steward, Act.ProposeAutonomy, 10);
        Decide(sim, Leader, Act.ProposeAutonomy, 10);
        Reject(sim, Leader, Act.Endorse);
        Reject(sim, RightSteward, Act.Endorse);
        Reject(sim, Ruler, Act.Approve);
        Decide(sim, Steward, Act.Endorse);
        Reject(sim, Leader, Act.Approve);
        Reject(sim, Steward, Act.Approve);
        AssertFunds(sim, 60, 40, 0);
    }

    [Theory]
    [InlineData(Act.Reject, false)]
    [InlineData(Act.Reject, true)]
    [InlineData(Act.Withdraw, false)]
    [InlineData(Act.RemoveSteward, true)]
    [InlineData(Act.ResignSteward, true)]
    public void AbandonedMotionsNeverSpendOrConferAuthority(Act action, bool endorsed)
    {
        var sim = Funded();
        Decide(sim, Leader, Act.ProposeAutonomy, 10);
        if (endorsed)
        {
            Decide(sim, Steward, Act.Endorse);
        }
        var actor = action switch
        {
            Act.Withdraw or Act.RemoveSteward => Leader,
            Act.Reject when endorsed => Ruler,
            _ => Steward,
        };
        var result = Decide(sim, actor, action).Result;
        Assert.Null(result.Motion);
        Assert.Null(result.Recognition);
        bool retained = action is Act.Reject or Act.Withdraw;
        Assert.Equal(retained, result.StewardConfirmed);
        Assert.Equal(retained ? Steward : (EntityId?)null, result.StewardId);
        Reject(sim, Ruler, Act.Approve);
        AssertFunds(sim, 30, 70, 0);
    }

    [Fact]
    public void CompetingAllocationsRecheckSharedReserveInEventOrderAcrossReplay()
    {
        var sim = Create();
        var copy = Create();
        var first = Order(sim, Ruler, Act.Allocate, 70, bloc: Right);
        var later = Order(sim, Ruler, Act.Allocate, 60) with { Priority = 10 };
        Submit(sim, later, first);
        Submit(copy, first, later);
        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var events = sim.ResolveTurn();
        Assert.Equal(Serialize(events), Serialize(copy.ResolveTurn()));
        Assert.Equal(Serialize(events), Serialize(replay.ResolveTurn()));
        Assert.IsType<SubfactionDecidedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        Assert.Null(sim.World.SubfactionGovernance.GetMandate(Left));
        AssertFunds(sim, 30, 0, 70);
    }

    [Fact]
    public void TransferAdvancesRecipientRevisionAndInvalidatesEarlierPlannedAllocation()
    {
        var sim = Funded();
        Decide(sim, Leader, Act.ProposeAid, 25, Right);
        Decide(sim, Steward, Act.Endorse);
        Submit(sim, Order(sim, Ruler, Act.Allocate, 1, bloc: Right) with { Priority = 10 },
            Order(sim, Ruler, Act.Approve));
        var events = sim.ResolveTurn();
        var transfer = Assert.IsType<SubfactionDecidedEventPayload>(events[0].Payload);
        AssertTransfer(transfer, 25);
        Assert.Null(transfer.RecipientBefore);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        AssertFunds(sim, 30, 45, 25);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeathOrCaptureBeforeRatificationCancelsTheOrder(bool death)
    {
        var sim = Funded();
        Decide(sim, Leader, Act.ProposeAutonomy, 10);
        Decide(sim, Steward, Act.Endorse);
        ICharacterConditionAction change = death
            ? new ResolveCharacterDeathAction(Steward, CharacterConditionState.Default)
            : new EnterCharacterCustodyAction(Leader, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Outsider);
        Submit(sim, Order(sim, Ruler, Act.Approve), CampaignCommand.Create(new("command:test/subfaction-loss"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(change), priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Null(sim.World.SubfactionGovernance.GetMandate(Left)!.Recognition);
        AssertFunds(sim, 30, 70, 0);
    }

    [Fact]
    public void TamperedTransferCannotCommitEitherSideOrConsumeTheEvent()
    {
        var sim = Funded();
        Decide(sim, Ruler, Act.Allocate, 10, bloc: Right);
        Decide(sim, Leader, Act.ProposeAid, 7, Right);
        Decide(sim, Steward, Act.Endorse);
        var snapshot = sim.World.CaptureSnapshot();
        var world = WorldState.Restore(snapshot);
        Submit(sim, Order(sim, Ruler, Act.Approve));
        var change = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<SubfactionDecidedEventPayload>(change.Payload);
        CampaignEvent[] tampered =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:test/forged") },
            change with { Payload = payload with { IssuingCharacterId = Leader } },
            change with { Payload = payload with { Before = null } },
            change with { Payload = payload with { RecipientBefore = null } },
            change with { Payload = payload with { RecipientResult = payload.RecipientResult! with { Treasury = 18 } } },
            change with { Payload = payload with { Result = payload.Result with { Treasury = 64 } } },
        ];
        foreach (var item in tampered)
        {
            Assert.Throws<SimulationValidationException>(() => world.Apply(item));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(world.CaptureSnapshot()));
        }
        world.Apply(change);
        Assert.Equal(payload.Result, world.SubfactionGovernance.GetMandate(Left));
        Assert.Equal(payload.RecipientResult, world.SubfactionGovernance.GetMandate(Right));
    }

    private static void AssertTransfer(SubfactionDecidedEventPayload transfer, long amount)
    {
        var recipient = Assert.IsType<SubfactionMandate>(transfer.RecipientResult);
        Assert.Equal(Right, recipient.SubfactionId);
        Assert.Equal((transfer.RecipientBefore?.Revision ?? 0) + 1, recipient.Revision);
        Assert.Equal((transfer.RecipientBefore?.Treasury ?? 0) + amount, recipient.Treasury);
        Assert.Equal(transfer.Before!.Treasury - amount, transfer.Result.Treasury);
        Assert.Equal(transfer.Before.Revision + 1, transfer.Result.Revision);
        Assert.Null(transfer.Result.Motion);
    }

    private static void AssertFunds(CampaignSimulation sim, long reserve, long left, long right)
    {
        var state = sim.World.SubfactionGovernance;
        Assert.Equal(reserve, state.GetReserve(Parent));
        Assert.Equal(left, state.GetMandate(Left)?.Treasury ?? 0);
        Assert.Equal(right, state.GetMandate(Right)?.Treasury ?? 0);
        Assert.Equal(Total, state.GetReserve(Parent) + state.GetMandates(Parent).Sum(m => m.Treasury));
    }

    private static void Submit(CampaignSimulation sim, params CampaignCommand[] commands)
    {
        foreach (var command in commands)
        {
            var validation = sim.Submit(command);
            Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        }
    }

    private static void Reject(CampaignSimulation sim, EntityId actor, Act action, long amount = 0, EntityId? target = null) =>
        Assert.False(sim.Submit(Order(sim, actor, action, amount, target)).IsValid);

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, Act action, long amount = 0,
        EntityId? target = null, EntityId? bloc = null)
    {
        EntityId id = bloc ?? Left;
        long revision = sim.World.SubfactionGovernance.GetMandate(id)?.Revision ?? 0;
        return CampaignCommand.Create(new($"command:test/bloc/{(id == Left ? "left" : "right")}/{revision}/{(int)action}"),
            actor, sim.World.Calendar.Date, new SubfactionDecisionCommandPayload(id, action, revision, amount, target));
    }

    internal static SubfactionDecidedEventPayload Decide(CampaignSimulation sim, EntityId actor, Act action,
        long amount = 0, EntityId? target = null, EntityId? bloc = null)
    {
        var order = Order(sim, actor, action, amount, target, bloc);
        var previous = sim.World.SubfactionGovernance.GetMandate(bloc ?? Left);
        Submit(sim, order);
        var change = Assert.Single(sim.ResolveTurn());
        Assert.Equal(SubfactionSystem.EventId(order.IssuedDate, order.CommandId), change.EventId);
        var payload = Assert.IsType<SubfactionDecidedEventPayload>(change.Payload);
        Assert.Equal(order.Payload, payload.Request);
        Assert.Equal(previous, payload.Before);
        Assert.Equal((previous?.Revision ?? 0) + 1, payload.Result.Revision);
        Assert.Equal(payload.Result, sim.World.SubfactionGovernance.GetMandate(bloc ?? Left));
        return payload;
    }

    internal static CampaignSimulation Funded()
    {
        var sim = Create();
        Decide(sim, Ruler, Act.Allocate, 70);
        Decide(sim, Leader, Act.NominateSteward, target: Steward);
        Decide(sim, Steward, Act.AcceptSteward);
        return sim;
    }

    private static void EstablishPersonalTies(CampaignSimulation sim)
    {
        var date = sim.World.Calendar.Date;
        EntityId invitation = new("command:test/personal-retinue");
        Submit(sim,
            CampaignCommand.Create(invitation, Leader, date, new CharacterActionCommandPayload(new RetinueInviteAction(Steward))),
            CampaignCommand.Create(new("command:test/personal-heir"), Leader, date,
                new CharacterSuccessionActionCommandPayload(new DesignateHeirAction(RightLeader, null))),
            CampaignCommand.Create(new("command:test/personal-service"), Ruler, date,
                new PoliticalServiceCommandPayload(Parent, Steward, PoliticalServiceAction.Offer, 0)));
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        Submit(sim,
            CampaignCommand.Create(new("command:test/join-retinue"), Steward, sim.World.Calendar.Date,
                new CharacterActionCommandPayload(new RespondToRetinueInvitationAction(
                    CareerIds.DeriveProposalId(CareerProposalKind.RetinueInvitation, date, invitation), CareerProposalResponse.Accept))),
            CampaignCommand.Create(new("command:test/join-service"), Steward, sim.World.Calendar.Date,
                new PoliticalServiceCommandPayload(Parent, Steward, PoliticalServiceAction.Accept, 1)));
        Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    internal static CampaignSimulation Create()
    {
        EntityId[] ids = [Ruler, Leader, Steward, RightLeader, RightSteward, Outsider];
        var characters = CharacterWorldSnapshot.Empty with
        {
            CharacterDefinitions = ids.Select(id =>
            {
                EntityId key = new($"loc:{id.Value.Replace(':', '/')}");
                return new CharacterDefinition(CharacterContractVersions.Definition, id, key, new(160, 1, 1),
                    [], [], [], [], [], new StructuredCharacterName(key, null), CharacterContentOrigin.LegacyUnknown(id),
                    null, null, []);
            }).ToArray(),
            CharacterStates = ids.Select(id => new CharacterState(
                CharacterContractVersions.State, id, [], [], CharacterConditionState.Default)).ToArray(),
        };
        var politics = new PoliticalWorldSnapshot(1,
            [new(1, Parent, new("loc:test/parent"), Ruler)],
            [new(1, Left, new("loc:test/left"), Parent, Leader), new(1, Right, new("loc:test/right"), Parent, RightLeader)],
            [new(1, Ruler, Parent, null), new(1, Leader, Parent, Left), new(1, Steward, Parent, Left),
             new(1, RightLeader, Parent, Right), new(1, RightSteward, Parent, Right)], []);
        var geography = GeographyFixture.Snapshot();
        geography = geography with { Locations = geography.Locations.Select(l => l with { DailyProduction = 0 }).ToArray() };
        var initial = WorldState.Create(new(191, 1, 1), 42, [], geography, characters).CaptureSnapshot();
        return new CampaignSimulation(WorldState.Restore(initial with
        {
            Politics = politics,
            CharacterResources = CharacterResourceWorldSnapshot.Empty with
            {
                Accounts = [new CharacterWealthAccountState(CharacterResourceContractVersions.State,
                    CharacterResourceIds.DeriveWealthAccountId(Leader), Leader, 120)],
            },
            SubfactionGovernance = new(1, [new FactionBudget(1, Parent, Total)], []),
        }));
    }
}
