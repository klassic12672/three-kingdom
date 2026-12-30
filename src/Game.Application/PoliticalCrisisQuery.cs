using Simulation.Core;

namespace Game.Application;

public enum CrisisRole { Organizer = 1, Commander, Gatekeeper, Witness, Steward, ReceivingRuler, RecognizingRuler }

public sealed record CrisisParticipation(
    CrisisRole Role, long Revision, CrisisSupport VisibleSupport, CampaignDate? Deadline, EntityId? ReceivingFactionId);

public sealed record RecognitionView(EntityId RecognizingFactionId, EntityId BreakawayFactionId, CampaignDate RecognizedOn);

public sealed record CrisisImpact(int PrestigeChange, int LegitimacyChange);

public sealed record PoliticalCrisisView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId CrisisId, CrisisKind Kind, CrisisStatus Status,
    EntityId OrganizerId, EntityId ParentFactionId, EntityId RegionId, EntityId SeatId, EntityId? NewControllerId,
    CrisisParticipation? Participation, RecognitionView? Recognition, CrisisImpact? Aftermath);

/// <summary>Recheck the controlled person and their disclosure rights before reusing any private brief.</summary>
public sealed class PoliticalCrisisQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private PoliticalCrisisView? cached;

    public IReadOnlyList<PoliticalCrisisView> ReadKnown()
    {
        if (!TryActor(out var actor)) return [];
        return Array.AsReadOnly(world.Crises.GetKnownCrisisIds(actor).Order()
            .Select(id => Project(actor, id)).OfType<PoliticalCrisisView>().ToArray());
    }

    public PoliticalCrisisView? Read(EntityId crisisId)
    {
        if (!crisisId.IsValid || !TryActor(out var actor) || !world.Crises.GetKnownCrisisIds(actor).Contains(crisisId))
            return cached = null;
        return Project(actor, crisisId);
    }

    private bool TryActor(out EntityId actor) => observer.TryGetControlledCharacterId(out actor)
        && world.Characters.TryGetCharacterProfile(actor, out var person)
        && person.Condition is { VitalStatus: CharacterVitalStatus.Alive,
            CustodyStatus: CharacterCustodyStatus.Free, IsIncapacitated: false };

    private PoliticalCrisisView? Project(EntityId actor, EntityId id)
    {
        if (world.Crises.GetCrisis(id) is not { } crisis) return cached = null;
        var network = crisis.Network;
        var organizer = network.OrganizerId;
        var role = RoleFor(actor, crisis);
        if (!crisis.Public && role is null) return cached = null;

        // The organizer sees which commitments remain. Invitees see only their own answer.
        CrisisParticipation? participation = role is CrisisRole allowed && (crisis.Pending || allowed == CrisisRole.RecognizingRuler)
            ? new(allowed, crisis.Revision, crisis.Support & Mask(allowed),
                crisis.Pending ? crisis.Deadline : null,
                crisis.Plan.Kind == CrisisKind.Defection ? crisis.Plan.ForeignFactionId : null)
            : null;
        RecognitionView? recognition = crisis.Recognition is { } granted
            ? new(granted.RecognizingFactionId, granted.BreakawayFactionId, granted.RecognizedOn) : null;
        CrisisImpact? impact = crisis.Public && world.Crises.GetAftermath(id) is { } result
            ? new(result.PrestigeChange, result.LegitimacyChange) : null;

        if (cached is not null && cached.ControlledCharacterId == actor && cached.CrisisId == id
            && cached.Status == crisis.Status && cached.Participation == participation
            && cached.Recognition == recognition && cached.Aftermath == impact)
            return cached;
        return cached = new(Version, actor, id, crisis.Plan.Kind, crisis.Status, organizer, crisis.Garrison.FactionId,
            network.RegionId, crisis.Garrison.StopId, crisis.NewControllerId, participation, recognition, impact);
    }

    private CrisisRole? RoleFor(EntityId actor, PoliticalCrisis crisis)
    {
        var network = crisis.Network;
        bool foreignRuler = crisis.Plan.ForeignFactionId is EntityId foreign
            && world.Crises.GetCourtExecutive(foreign) == actor;
        if (crisis.Public)
            return crisis.Status == CrisisStatus.Revolt && foreignRuler ? CrisisRole.RecognizingRuler : null;
        if (actor == network.OrganizerId) return CrisisRole.Organizer;
        if (actor == crisis.Garrison.CommanderId) return CrisisRole.Commander;
        if (actor == network.GatekeeperId) return CrisisRole.Gatekeeper;
        if (actor == crisis.Plan.WitnessId) return CrisisRole.Witness;
        if (actor == network.StewardId) return CrisisRole.Steward;
        return crisis.Plan.Kind == CrisisKind.Defection && actor == network.ForeignRulerId && foreignRuler
            ? CrisisRole.ReceivingRuler : null;
    }

    private static CrisisSupport Mask(CrisisRole role) => role switch
    {
        CrisisRole.Organizer => CrisisSupport.Troops | CrisisSupport.Gate | CrisisSupport.Document
            | CrisisSupport.Treasury | CrisisSupport.Reception,
        CrisisRole.Commander => CrisisSupport.Troops,
        CrisisRole.Gatekeeper => CrisisSupport.Gate,
        CrisisRole.Witness => CrisisSupport.Document,
        CrisisRole.Steward => CrisisSupport.Treasury,
        CrisisRole.ReceivingRuler => CrisisSupport.Reception,
        _ => CrisisSupport.None,
    };
}
