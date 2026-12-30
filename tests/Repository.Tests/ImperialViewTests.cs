using Game.Application;
using Game.Content;
using Simulation.Core;
using Act = Simulation.Core.ImperialAction;

namespace Repository.Tests;

public sealed class ImperialViewTests
{
    private static readonly EntityId Emperor = new("character:imperial/emperor");
    private static readonly EntityId Ruler = new("character:imperial/ruler");
    private static readonly EntityId Witness = new("character:imperial/witness");
    private static readonly EntityId Courier = new("character:imperial/courier");
    private static readonly EntityId Recipient = new("character:imperial/recipient");
    private static readonly EntityId Observer = new("character:imperial/observer");
    private static readonly EntityId Court = new("court:imperial/host");
    private static readonly EntityId Faction = new("faction:imperial/host");
    private static readonly EntityId Seal = new("seal:test/jade");
    private static readonly EntityId Slot = new("appointment:test/river");

    [Fact]
    public void WitnessCourierAndRecipientLearnOnlyTheirOwnStageAndPublicLegalResult()
    {
        var sim = Example();
        var emperor = new ImperialQuery(sim.World, Emperor);
        var ruler = new ImperialQuery(sim.World, Ruler);
        var witness = new ImperialQuery(sim.World, Witness);
        var courier = new ImperialQuery(sim.World, Courier);
        var recipient = new ImperialQuery(sim.World, Recipient);
        var observer = new ImperialQuery(sim.World, Observer);
        Assert.Null(new ImperialQuery(sim.World).Read());
        Assert.True(emperor.Read()!.Access!.CanIssue);
        Assert.Equal(Slot, Assert.Single(emperor.Read()!.Access!.AvailableInstruments).InstrumentId);
        Assert.False(ruler.Read()!.Access!.CanIssue);
        Assert.Null(observer.Read()!.Access);
        Assert.Null(observer.Read()!.Revision);

        var before = sim.World.Geography.CaptureSnapshot();
        Issue(sim, Emperor, Act.Issue);
        var draft = witness.Read()!;
        Assert.Equal(EdictStatus.AwaitingWitness, draft.Pending!.Status);
        Assert.False(emperor.Read()!.Access!.CanIssue);
        Assert.Null(courier.Read()!.Pending);
        Assert.Null(recipient.Read()!.Pending);
        Issue(sim, Witness, Act.Attest);
        Assert.Equal(Seal, courier.Read()!.Pending!.SealForDelivery);
        Assert.Null(recipient.Read()!.Pending);
        Assert.Null(witness.Read()!.Pending!.SealForDelivery);
        Issue(sim, Courier, Act.Deliver);
        Assert.Equal(EdictStatus.Delivered, recipient.Read()!.Pending!.Status);
        Assert.Null(recipient.Read()!.Pending!.SealForDelivery);
        Assert.Null(observer.Read()!.Pending);
        Assert.Empty(observer.Read()!.Awards);
        Issue(sim, Recipient, Act.Comply);
        Assert.Null(observer.Read()!.LastClosed);
        Assert.Equal(EdictStatus.Accepted, recipient.Read()!.LastClosed!.Status);
        var award = Assert.Single(observer.Read()!.Awards);
        Assert.Equal(Recipient, award.RecipientId);
        Assert.Equal(draft.Pending.DocumentId, award.TerritorialClaim!.DocumentId);
        Assert.Equal(Slot, award.InstrumentId);
        Assert.Empty(emperor.Read()!.Access!.AvailableInstruments);
        Assert.Equal(EdictStatus.AwaitingWitness, draft.Pending.Status);
        Assert.Equal(before.Locations.Select(l => (l.ControllerId, l.LocalAcceptance, l.LegalAppointeeId, l.Occupied)),
            sim.World.Geography.Locations.Select(l => (l.ControllerId, l.LocalAcceptance, l.LegalAppointeeId, l.Occupied)));
    }

    [Fact]
    public void ControlTransferAndCaptivityRecomputeSealAccessWithoutExposingPrivateDocuments()
    {
        var sim = Example();
        Execute(sim, CharacterConditionSystem.AuthoritativeActorId, "custody", new CharacterConditionActionCommandPayload(
            new EnterCharacterCustodyAction(Emperor, CharacterConditionState.Default, CharacterCustodyStatus.Captive, Ruler)));
        var ruler = new ImperialQuery(sim.World, Ruler);
        Assert.False(ruler.Read()!.Access!.CanIssue);
        Issue(sim, Ruler, Act.SeizeSeal);
        Assert.True(ruler.Read()!.Access!.CanIssue);
        Issue(sim, Ruler, Act.Issue);
        var snapshot = sim.World.CaptureSnapshot();

        ImperialView? Transfer(EntityId? successor)
        {
            var continuity = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
                successor is null ? PlayerCampaignContinuityStatus.Ended : PlayerCampaignContinuityStatus.Active,
                successor, new(191, 1, 1), 0, new("command:test/transfer"), new("event:test/transfer"));
            var world = WorldState.Restore(snapshot with
            {
                CharacterSuccessions = snapshot.CharacterSuccessions with { CampaignContinuity = continuity },
            });
            return new ImperialQuery(world, Ruler).Read();
        }

        Assert.Null(Transfer(null));
        var emperor = Transfer(Emperor)!;
        Assert.Equal(Ruler, emperor.Access!.CustodianId);
        Assert.Equal(1, emperor.Access.Trust);
        Assert.False(emperor.Access.CanIssue);
        Assert.Equal(Ruler, emperor.Pending!.IssuerId);
        Assert.Null(Transfer(Observer)!.Access);
        Assert.Null(Transfer(Recipient)!.Pending);
        Assert.Equal(EdictStatus.AwaitingWitness, Transfer(Witness)!.Pending!.Status);
        Issue(sim, Emperor, Act.ContestSeal);
        var publicView = new ImperialQuery(sim.World, Observer).Read()!;
        Assert.True(publicView.SealContested);
        Assert.Null(publicView.LastClosed);
        Assert.Empty(publicView.Awards);
        Assert.Equal(EdictDispute.SealContested, ruler.Read()!.LastClosed!.Dispute);
    }

    private static CampaignSimulation Example()
    {
        // Synthetic roles and seat on the existing graph. No authored historical assignments change.
        var map = GeographicContentLoader.LoadSingleScenario(CharacterInspectorTests.Registry);
        EntityId seat = map.Locations[0].StopId;
        EntityId territory = map.Locations[1].StopId;
        var ids = new[] { Emperor, Ruler, Witness, Courier, Recipient, Observer };
        var roster = CharacterWorldSnapshot.Empty with
        {
            CharacterDefinitions = ids.Select(id =>
            {
                EntityId name = new($"loc:{id.Value.Replace(':', '/')}");
                return new CharacterDefinition(CharacterContractVersions.Definition, id, name, new(150, 1, 1),
                    [], [], [], [], [], new(name, null), new(CharacterOriginKind.Generated,
                        CharacterHistoricalClassification.Fictional, id, null, [], []), null, null, []);
            }).ToArray(),
            CharacterStates = ids.Select(id => new CharacterState(CharacterContractVersions.State, id, [], [],
                CharacterConditionState.Default)).ToArray(),
        };
        var geography = map with
        {
            Armies = [],
            Locations = map.Locations.Select(l => l with
            {
                ControllerId = l.StopId == seat ? Faction : l.ControllerId,
                DailyProduction = 0,
            }).ToArray(),
        };
        EntityId office = new("office:test/witness");
        var sim = new CampaignSimulation(WorldState.Restore(WorldState.Create(new(191, 1, 1), 20261230, [],
            geography, roster).CaptureSnapshot() with
        {
            Politics = new(1, [new(1, Faction, new("loc:test/host"), Ruler)], [],
                [new(1, Ruler, Faction, null), new(1, Witness, Faction, null), new(1, Courier, Faction, null)], []),
            Courts = new(1, [CourtState.Create(new(1, Court, Faction, new("loc:test/court"), office, new("office:test/second")))]),
            Imperial = new(1, ImperialInstitution.Create(new("institution:test/han"), Emperor, Court, seat, Seal),
                [new(1, Slot, ImperialGrantKind.TerritorialAppointment, new("loc:test/regional"), territory)], []),
        }));
        Execute(sim, Ruler, "nominate", new CourtDecisionCommandPayload(Court, CourtAction.Nominate, 0, office, Witness));
        Execute(sim, Witness, "accept", new CourtDecisionCommandPayload(Court, CourtAction.Accept, 1));
        return sim;
    }

    private static void Issue(CampaignSimulation sim, EntityId actor, Act action)
    {
        var state = sim.World.Imperial.Institution!;
        var order = action switch
        {
            Act.Issue => new ImperialCommandPayload(action, state.Revision, Slot, Recipient, Witness, Courier),
            Act.Attest or Act.Deliver or Act.Comply => new ImperialCommandPayload(action, state.Revision,
                DocumentId: state.Pending!.DocumentId, PresentedSealId: action == Act.Deliver ? Seal : null),
            _ => new ImperialCommandPayload(action, state.Revision),
        };
        Execute(sim, actor, $"i{state.Revision}", order);
    }

    private static void Execute(CampaignSimulation sim, EntityId actor, string name, ICampaignCommandPayload payload)
    {
        var validation = sim.Submit(CampaignCommand.Create(new($"command:imperial/{name}"), actor, sim.World.Calendar.Date, payload));
        Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
        Assert.IsNotType<CommandCancelledEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
    }
}
