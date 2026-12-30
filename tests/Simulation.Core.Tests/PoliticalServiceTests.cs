using System.Text.Json;
using ActionKind = Simulation.Core.PoliticalServiceAction;
using Status = Simulation.Core.PoliticalServiceStatus;

namespace Simulation.Core.Tests;

public sealed partial class PoliticalServiceTests
{
    private static readonly CampaignDate Start = new(191, 1, 1);
    private static readonly EntityId Home = GeographyFixture.FactionOne;
    private static readonly EntityId Host = GeographyFixture.FactionTwo;
    private static readonly EntityId Bloc = new("subfaction:test/river");
    private static readonly EntityId HomeLeader = new("character:test/home");
    private static readonly EntityId HostLeader = new("character:test/host");
    private static readonly EntityId Officer = new("character:test/officer");
    private static readonly EntityId Follower = new("character:test/follower");

    [Fact]
    public void RetinueLeaderCanServeAnotherFactionWithoutMovingAllegianceStaffOrLand()
    {
        var sim = Create();
        var invitation = CampaignCommand.Create(new("command:test/retinue"), Officer, Start,
            new CharacterActionCommandPayload(new RetinueInviteAction(Follower)));
        var principal = new ServicePrincipalReference(ServicePrincipalKind.Character, HomeLeader);
        var job = CampaignCommand.Create(new("command:test/job"), HomeLeader, Start,
            new CharacterActionCommandPayload(new EmploymentOfferAction(Officer, principal, new("role:test/advisor"))));
        Submit(sim, invitation, job);
        sim.ResolveTurn();
        var date = sim.World.Calendar.Date;
        Submit(sim,
            CampaignCommand.Create(new("command:test/join"), Follower, date, new CharacterActionCommandPayload(
                new RespondToRetinueInvitationAction(CareerIds.DeriveProposalId(
                    CareerProposalKind.RetinueInvitation, Start, invitation.CommandId), CareerProposalResponse.Accept))),
            CampaignCommand.Create(new("command:test/take-job"), Officer, date, new CharacterActionCommandPayload(
                new RespondToEmploymentOfferAction(CareerIds.DeriveProposalId(
                    CareerProposalKind.EmploymentOffer, Start, job.CommandId), CareerProposalResponse.Accept))),
            CampaignCommand.Create(new("command:test/pledge"), Follower, date, new RelationshipActionCommandPayload(
                Officer, new(0, 30, 20, 0, 10, 0, 0, 0, 0), new("memory_meaning:test/pledge"), 50,
                MemoryPublicity.Participants, 0, [])));
        sim.ResolveTurn();

        var before = sim.World.CaptureSnapshot();
        var retinue = Assert.Single(before.Careers.RetinueMemberships);
        Assert.True(retinue.IsActive);
        Assert.Equal(Officer, retinue.LeaderCharacterId);
        Assert.Equal(Follower, retinue.MemberCharacterId);
        var relationship = Assert.Single(Assert.Single(before.Relationships.Subjects).DetailedRelationships);
        Assert.Equal(Officer, relationship.TargetCharacterId);
        Assert.Equal(30, relationship.Dimensions.Trust);
        Assert.Equal(10, relationship.Dimensions.Obligation);
        Assert.Equal(principal, Assert.Single(before.Careers.EmploymentTenures).Employer);
        Assert.Empty(sim.World.Politics.GetCurrentServices(Officer));

        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Resolve(sim, Officer, ActionKind.Accept, 1, Status.Serving);
        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Host, Assert.Single(sim.World.Politics.GetCurrentServices(Officer)).FactionId);
        Assert.Equal(new PoliticalMembership(1, Officer, Home, Bloc), sim.World.Politics.GetMembership(Officer));
        Assert.Null(sim.World.Politics.GetMembership(Follower));
        Assert.Empty(sim.World.Politics.GetCurrentServices(Follower));
        Assert.Equal(Serialize(before.Careers), Serialize(after.Careers));
        Assert.Equal(Serialize(before.Relationships), Serialize(after.Relationships));
        Assert.Equal(Serialize(before.Characters), Serialize(after.Characters));
        Assert.Equal(Serialize(before.Geography), Serialize(after.Geography));
    }

    [Fact]
    public void MembershipConflictsAndMissingLeaderMandatesFailWhileUnalignedPeopleAreAllowed()
    {
        var snapshot = Create().World.CaptureSnapshot();
        var politics = snapshot.Politics;
        void Reject(PoliticalWorldSnapshot invalid) => Assert.Throws<SimulationValidationException>(() =>
            WorldState.Restore(snapshot with { Politics = invalid }));

        Reject(politics with { Memberships = [.. politics.Memberships, new(1, Officer, Host, null)] });
        Reject(politics with { Memberships = [.. politics.Memberships, new(1, Follower, Host, Bloc)] });
        Reject(politics with { Memberships = politics.Memberships.Where(m => m.CharacterId != HostLeader).ToArray() });
        Reject(politics with { Subfactions = [politics.Subfactions[0] with { LeaderCharacterId = Follower }] });
        Reject(politics with { Subfactions = [politics.Subfactions[0] with { ParentFactionId = new("faction:test/absent") }] });
        var reordered = politics with
        {
            Factions = politics.Factions.Reverse().ToArray(),
            Memberships = politics.Memberships.Reverse().ToArray(),
        };
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(snapshot with { Politics = reordered }));
        Assert.Equal(Serialize(politics), Serialize(WorldState.Restore(snapshot with { Politics = reordered }).Politics.CaptureSnapshot()));
        Assert.Null(WorldState.Restore(snapshot).Politics.GetMembership(Follower));
    }

    [Theory]
    [InlineData(ActionKind.Decline, Status.Declined)]
    [InlineData(ActionKind.Withdraw, Status.Withdrawn)]
    [InlineData(ActionKind.Resign, Status.Resigned)]
    [InlineData(ActionKind.Dismiss, Status.Dismissed)]
    public void OnlyTheAuthorizedPartyCanCloseAndOldRepliesCannotAcceptANewOffer(ActionKind action, Status status)
    {
        var sim = Create();
        Assert.False(sim.Submit(Order(sim, HomeLeader, Host, ActionKind.Offer, 0)).IsValid);
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Assert.False(sim.Submit(Order(sim, HostLeader, Host, ActionKind.Accept, 1)).IsValid);
        Assert.False(sim.Submit(Order(sim, Officer, Host, ActionKind.Resign, 1)).IsValid);
        bool serving = action is ActionKind.Resign or ActionKind.Dismiss;
        if (serving)
        {
            Resolve(sim, Officer, ActionKind.Accept, 1, Status.Serving);
        }

        int revision = serving ? 2 : 1;
        bool leader = action is ActionKind.Dismiss or ActionKind.Withdraw;
        Assert.False(sim.Submit(Order(sim, leader ? Officer : HostLeader, Host, action, revision)).IsValid);
        Resolve(sim, leader ? HostLeader : Officer, action, revision, status);
        Assert.Empty(sim.World.Politics.GetCurrentServices(Officer));
        Resolve(sim, HostLeader, ActionKind.Offer, revision + 1, Status.Offered);
        Assert.False(sim.Submit(Order(sim, Officer, Host, ActionKind.Accept, 1)).IsValid);
        Resolve(sim, Officer, ActionKind.Accept, revision + 2, Status.Serving);
        Assert.Single(sim.World.Politics.CaptureSnapshot().Services);
    }

    [Fact]
    public void ConcurrentAcceptancesChooseOneServiceByPriorityAcrossReorderedSubmissionAndReplay()
    {
        var sim = Create();
        Submit(sim, Order(sim, HomeLeader, Home, ActionKind.Offer, 0), Order(sim, HostLeader, Host, ActionKind.Offer, 0));
        sim.ResolveTurn();
        var copy = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var first = Order(sim, Officer, Host, ActionKind.Accept, 1);
        var later = Order(sim, Officer, Home, ActionKind.Accept, 1) with { Priority = 10 };
        Submit(sim, later, first);
        Submit(copy, first, later);
        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        var events = sim.ResolveTurn();
        Assert.Equal(Serialize(events), Serialize(copy.ResolveTurn()));
        Assert.Equal(Serialize(events), Serialize(replay.ResolveTurn()));
        Assert.IsType<PoliticalServiceResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(Status.Serving, sim.World.Politics.GetService(Officer, Host)!.Status);
        Assert.Equal(Status.Offered, sim.World.Politics.GetService(Officer, Home)!.Status);
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));

        var snapshot = sim.World.CaptureSnapshot();
        var host = sim.World.Politics.GetService(Officer, Host)!;
        var second = host with
        {
            FactionId = Home,
            OfferCommandId = new("command:test/different-offer"),
            LastCommandId = new("command:test/different-accept"),
        };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
        {
            Politics = snapshot.Politics with { Services = [host, second] },
        }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaptureOfOfficerOrIncapacityOfLeaderCancelsPendingAcceptance(bool capture)
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        ICharacterConditionAction change = capture
            ? new EnterCharacterCustodyAction(Officer, CharacterConditionState.Default, CharacterCustodyStatus.Captive, HomeLeader)
            : new IncapacitateCharacterAction(HostLeader, CharacterConditionState.Default);
        Submit(sim, Order(sim, Officer, Host, ActionKind.Accept, 1),
            CampaignCommand.Create(new("command:test/unavailable"), CharacterConditionSystem.AuthoritativeActorId,
                sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(change), priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(Status.Offered, sim.World.Politics.GetService(Officer, Host)!.Status);
        Assert.False(sim.Submit(Order(sim, Officer, Host, ActionKind.Accept, 1)).IsValid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeathRemovesLiveRightsWhileRetainingTheLastServiceRecord(bool alreadyServing)
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        if (alreadyServing)
        {
            Resolve(sim, Officer, ActionKind.Accept, 1, Status.Serving);
        }
        else
        {
            Submit(sim, Order(sim, Officer, Host, ActionKind.Accept, 1));
        }

        var deceased = alreadyServing ? Officer : HostLeader;
        var retained = sim.World.Politics.GetService(Officer, Host);
        Assert.NotNull(retained);
        Submit(sim, CampaignCommand.Create(new("command:test/service-death"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ResolveCharacterDeathAction(deceased, CharacterConditionState.Default)), priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(events[0].Payload);
        if (!alreadyServing)
        {
            Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        }

        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Null(restored.Politics.GetMembership(deceased));
        Assert.Empty(restored.Politics.GetCurrentServices(Officer));
        Assert.Equal(retained, restored.Politics.GetService(Officer, Host));
        Assert.Contains(restored.Politics.CaptureSnapshot().Memberships, m => m.CharacterId == deceased);
    }

    [Fact]
    public void CommandSourceAlreadyRetainedForAnotherPersonCannotBeReused()
    {
        var snapshot = Create().World.CaptureSnapshot();
        var command = Order(Create(), HostLeader, Host, ActionKind.Offer, 0);
        var seeded = new ServiceRelationship(1, Follower, Host, Status.Offered, 1,
            command.CommandId, Start, command.CommandId, Start);
        var world = WorldState.Restore(snapshot with { Politics = snapshot.Politics with { Services = [seeded] } });
        var sim = new CampaignSimulation(world);
        Assert.False(sim.Submit(command).IsValid);
        Assert.Equal(seeded, Assert.Single(WorldState.Restore(world.CaptureSnapshot()).Politics.CaptureSnapshot().Services));
    }

    [Fact]
    public void LeaderDeathMakesOutstandingRepliesStaleIncludingDeclines()
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        var retained = sim.World.Politics.GetService(Officer, Host);
        Submit(sim, Order(sim, Officer, Host, ActionKind.Decline, 1),
            CampaignCommand.Create(new("command:test/leader-death"), CharacterConditionSystem.AuthoritativeActorId,
                sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                    new ResolveCharacterDeathAction(HostLeader, CharacterConditionState.Default)), priority: -1));
        var events = sim.ResolveTurn();
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.False(sim.Submit(Order(sim, Officer, Host, ActionKind.Decline, 1)).IsValid);
        Assert.Empty(sim.World.Politics.GetCurrentServices(Officer));
        Assert.Equal(retained, sim.World.Politics.GetService(Officer, Host));
    }

    [Fact]
    public void InvalidEventEvidenceLeavesWorldAndEventOrderIntact()
    {
        var sim = Create();
        var snapshot = sim.World.CaptureSnapshot();
        var world = WorldState.Restore(snapshot);
        var offered = Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        var payload = Assert.IsType<PoliticalServiceResolvedEventPayload>(offered.Payload);
        CampaignEvent[] invalid =
        [
            offered with { AffectedIds = [] },
            offered with { EventId = new("event:test/forged") },
            offered with { CausalId = new EntityId("command:test/forged") },
            offered with { Payload = payload with { IssuingCharacterId = HomeLeader } },
            offered with { Payload = payload with { Result = payload.Result with { Status = Status.Serving } } },
        ];
        foreach (var change in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => world.Apply(change));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(world.CaptureSnapshot()));
        }
        world.Apply(offered);
        Assert.Equal(payload.Result, world.Politics.GetService(Officer, Host));
    }

    private static CampaignEvent Resolve(CampaignSimulation sim, EntityId actor, ActionKind action, int revision, Status status)
    {
        var order = Order(sim, actor, Host, action, revision);
        Submit(sim, order);
        var change = Assert.Single(sim.ResolveTurn());
        Assert.Equal(PoliticalSystem.ServiceEventId(order.IssuedDate, order.CommandId), change.EventId);
        var payload = Assert.IsType<PoliticalServiceResolvedEventPayload>(change.Payload);
        Assert.Equal(order.Payload, payload.Request);
        Assert.Equal(status, payload.Result.Status);
        Assert.Equal(revision + 1L, payload.Result.Revision);
        Assert.Equal(payload.Result, sim.World.Politics.GetService(Officer, Host));
        return change;
    }

    private static CampaignCommand Order(CampaignSimulation sim, EntityId actor, EntityId faction, ActionKind action, int revision) =>
        CampaignCommand.Create(new($"command:test/service/{(faction == Host ? "host" : "home")}/{(int)action}/{revision}"),
            actor, sim.World.Calendar.Date, new PoliticalServiceCommandPayload(faction, Officer, action, revision));

    private static void Submit(CampaignSimulation sim, params CampaignCommand[] commands)
    {
        foreach (var command in commands)
        {
            var validation = sim.Submit(command);
            Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        }
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());

    private static CampaignSimulation Create()
    {
        EntityId[] ids = [HomeLeader, HostLeader, Officer, Follower];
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
            [new(1, Home, new("loc:test/home"), HomeLeader), new(1, Host, new("loc:test/host"), HostLeader)],
            [new(1, Bloc, new("loc:test/bloc"), Home, Officer)],
            [new(1, HomeLeader, Home, null), new(1, HostLeader, Host, null), new(1, Officer, Home, Bloc)], []);
        var geography = GeographyFixture.Snapshot();
        geography = geography with
        {
            Locations = geography.Locations.Select(location => location with
            {
                DailyProduction = 0,
                LegalAppointeeId = location.StopId == GeographyFixture.A ? Officer : null,
            }).ToArray(),
        };
        var initial = WorldState.Create(Start, 42, [], geography, characters).CaptureSnapshot();
        return new CampaignSimulation(WorldState.Restore(initial with { Politics = politics }));
    }
}
