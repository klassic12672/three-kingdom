using Game.Application;
using Simulation.Core;
using Act = Simulation.Core.CourtAction;

namespace Repository.Tests;

public sealed class CouncilViewTests
{
    private static readonly EntityId Ruler = CharacterSample191.CaoCao;
    private static readonly EntityId Sponsor = new("character:custom/shen_an");
    private static readonly EntityId Reviewer = new("character:custom/shen_yue");
    private static readonly EntityId Member = new("character:custom/shen_yi");
    private static readonly EntityId Outsider = new("character:year191/lady_bian");
    private static readonly EntityId Court = new("court:test/river");
    private static readonly EntityId Faction = new("faction:test/river");
    private static readonly EntityId Bloc = new("subfaction:test/river");
    private static readonly EntityId First = new("office:test/first");
    private static readonly EntityId Second = new("office:test/second");

    [Fact]
    public void AppointmentAndAudienceVisibilityDependOnTheLiveObserver()
    {
        var sim = Example();
        var ruler = new CouncilQuery(sim.World, Ruler);
        var sponsor = new CouncilQuery(sim.World, Sponsor);
        var reviewer = new CouncilQuery(sim.World, Reviewer);
        var member = new CouncilQuery(sim.World, Member);
        Assert.Null(new CouncilQuery(sim.World, Outsider).Read());
        Assert.Null(new CouncilQuery(sim.World).Read());
        Assert.Null(member.Read()!.Revision);
        Assert.Null(member.Read()!.UnallocatedReserve);
        Decide(sim, Ruler, Act.Nominate, First, Sponsor);
        Assert.Equal(Sponsor, ruler.Read()!.First.NomineeId);
        var invitation = sponsor.Read()!;
        Assert.Equal(Sponsor, invitation.First.NomineeId);
        Assert.Null(invitation.PersonalStanding);
        Assert.Null(invitation.UnallocatedReserve);
        Assert.Null(member.Read()!.First.NomineeId);
        Assert.Null(reviewer.Read()!.First.NomineeId);
        Decide(sim, Sponsor, Act.Accept);
        Decide(sim, Ruler, Act.Nominate, Second, Reviewer);
        Decide(sim, Reviewer, Act.Accept);
        Assert.Equal(Sponsor, member.Read()!.First.HolderId);
        Assert.Equal(1, sponsor.Read()!.PersonalStanding!.Influence);
        Assert.Null(ruler.Read()!.PersonalStanding);
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 35);
        Assert.Null(ruler.Read()!.Motion);
        Assert.Null(member.Read()!.Motion);
        Assert.Equal(CouncilStage.Filed, reviewer.Read()!.Motion!.Stage);
        Assert.Same(reviewer.Read(), reviewer.Read());
        Decide(sim, Reviewer, Act.Support);
        var hearing = ruler.Read()!;
        Assert.Equal(CouncilStage.Supported, hearing.Motion!.Stage);
        Assert.Equal(100, hearing.UnallocatedReserve);
        Assert.Null(member.Read()!.Motion);

        var during = sim.World.CaptureSnapshot();
        CouncilView? Transfer(EntityId? id)
        {
            var continuity = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
                id is null ? PlayerCampaignContinuityStatus.Ended : PlayerCampaignContinuityStatus.Active,
                id, new(191, 12, 1), 0, new("command:test/control"), new("event:test/control"));
            var restored = WorldState.Restore(during with
            {
                CharacterSuccessions = during.CharacterSuccessions with { CampaignContinuity = continuity },
            });
            return new CouncilQuery(restored, Ruler).Read();
        }
        Assert.Null(Transfer(null));
        Assert.Null(Transfer(Outsider));
        Assert.Null(Transfer(Member)!.Motion);
        Assert.Equal(Reviewer, Transfer(Reviewer)!.ControlledCharacterId);

        Decide(sim, Ruler, Act.Adopt);
        Assert.Null(ruler.Read()!.Motion);
        Assert.Equal(35, member.Read()!.ReserveFloor);
        Assert.Equal(1, sponsor.Read()!.PersonalStanding!.Satisfaction);
        Assert.Equal(Sponsor, invitation.First.NomineeId);
        Assert.Null(invitation.First.HolderId);
        Assert.Equal(0, hearing.ReserveFloor);

        // A grant changes only the budget. A cache keyed solely by court revision would be stale.
        var revision = ruler.Read()!.Revision;
        Issue(sim, Ruler, "fund", new SubfactionDecisionCommandPayload(Bloc, SubfactionAction.Allocate, 0, 40));
        Assert.Equal(revision, ruler.Read()!.Revision);
        Assert.Equal(60, ruler.Read()!.UnallocatedReserve);
        Assert.Equal(60, sponsor.Read()!.UnallocatedReserve);
        Assert.Null(member.Read()!.UnallocatedReserve);
    }

    [Fact]
    public void CacheRechecksPatronageAndLossOfAuthorityEvenIfCourtRevisionIsUnchanged()
    {
        var sim = Example();
        var sponsor = new CouncilQuery(sim.World, Sponsor);
        var reviewer = new CouncilQuery(sim.World, Reviewer);
        var ruler = new CouncilQuery(sim.World, Ruler);
        Decide(sim, Ruler, Act.Nominate, First, Sponsor);
        Decide(sim, Sponsor, Act.Accept);
        Decide(sim, Ruler, Act.Nominate, Second, Reviewer);
        Decide(sim, Reviewer, Act.Accept);
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 25);
        Decide(sim, Reviewer, Act.Object);
        Assert.Null(ruler.Read()!.Motion);
        Assert.Equal(2, sponsor.Read()!.PersonalStanding!.AppealCost);
        var revision = sponsor.Read()!.Revision;
        var date = sim.World.Calendar.Date;
        var offer = Issue(sim, Ruler, "patron", new CharacterActionCommandPayload(new PatronageOfferAction(Sponsor)));
        Issue(sim, Sponsor, "accept-patron", new CharacterActionCommandPayload(new RespondToPatronageOfferAction(
            CareerIds.DeriveProposalId(CareerProposalKind.PatronageOffer, date, offer), CareerProposalResponse.Accept)));
        var bondId = sponsor.Read()!.PersonalStanding!.AvailablePatronageBondId;
        Assert.NotNull(bondId);
        Assert.Equal(1, sponsor.Read()!.PersonalStanding!.AppealCost);
        Assert.Null(reviewer.Read()!.PersonalStanding!.AvailablePatronageBondId);
        Issue(sim, Ruler, "end-patron", new CharacterActionCommandPayload(new EndPatronageAction(bondId.Value)));
        Assert.Null(sponsor.Read()!.PersonalStanding!.AvailablePatronageBondId);
        Assert.Equal(2, sponsor.Read()!.PersonalStanding!.AppealCost);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(Sponsor, out var profile));
        Issue(sim, CharacterConditionSystem.AuthoritativeActorId, "detain", new CharacterConditionActionCommandPayload(
            new EnterCharacterCustodyAction(Sponsor, profile.Condition, CharacterCustodyStatus.Captive, Outsider)));
        Assert.Equal(revision, ruler.Read()!.Revision);
        Assert.Null(sponsor.Read()!.PersonalStanding);
        Assert.Null(sponsor.Read()!.Motion);
        Assert.Null(sponsor.Read()!.UnallocatedReserve);
        Assert.Null(sponsor.Read()!.Revision);
    }

    private static CampaignSimulation Example()
    {
        // Purely fictional assignments on the sample. No historical claim or game data is changed.
        var snapshot = CharacterSample191.CreateSimulation(CharacterInspectorTests.Sample.Characters).World.CaptureSnapshot();
        var politics = new PoliticalWorldSnapshot(1,
            [new(1, Faction, new("loc:test/faction"), Ruler)], [new(1, Bloc, new("loc:test/bloc"), Faction, Member)],
            [new(1, Ruler, Faction, null), new(1, Sponsor, Faction, null), new(1, Reviewer, Faction, null),
                new(1, Member, Faction, Bloc)], []);
        return new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Politics = politics,
            SubfactionGovernance = new(1, [new FactionBudget(1, Faction, 100)], []),
            Courts = new(1, [CourtState.Create(new(1, Court, Faction, new("loc:test/court"), First, Second))]),
        }));
    }

    private static void Decide(CampaignSimulation sim, EntityId actor, Act action, EntityId? office = null,
        EntityId? candidate = null, long? floor = null)
    {
        long revision = sim.World.Courts.GetCourt(Court)!.Revision;
        Issue(sim, actor, $"decision/{revision}", new CourtDecisionCommandPayload(Court, action, revision, office, candidate, floor));
    }

    private static EntityId Issue(CampaignSimulation sim, EntityId actor, string suffix, ICampaignCommandPayload payload)
    {
        EntityId command = new($"command:council/{suffix}");
        var validation = sim.Submit(CampaignCommand.Create(command, actor, sim.World.Calendar.Date, payload));
        Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        Assert.IsNotType<CommandCancelledEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        return command;
    }
}
