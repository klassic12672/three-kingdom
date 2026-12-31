using Simulation.Core;

namespace Game.Application;

public sealed record FacilityView(
    FacilityKind Kind, EntityId? BuildingId, bool Operational, bool Damaged, int MissedUpkeep, FacilityReason Reason);

public sealed record ConstructionView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId LocalityId, EntityId NameKey, EntityId LabelKey,
    EntityId SeatId, EntityId ControllerId, EntityId? AdministratorId, bool CanIssueOrders, bool Authorized,
    long Revision, IReadOnlyList<FacilityView> Facilities, IReadOnlyList<ConstructionProject> Queue,
    ConstructionStatement? LastStatement);

/// <summary>Local works are visible to the acting executive and serving administrator.</summary>
public sealed class ConstructionQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private static readonly FacilityKind[] Kinds = Enum.GetValues<FacilityKind>();
    private readonly AdministrationQuery civil = new(world, initialControlledCharacterId);
    private (LocalConstruction? Source, ConstructionView? View) cached;

    public ConstructionView? Read(EntityId localityId)
    {
        // Recheck the controlled person, capacity, appointment and occupation on each read.
        // A nomination, a separate estate grant or tax delegation cannot authorize works.
        if (civil.Read(localityId) is not { Operations: { } operations } office
            || world.Construction.GetLocality(localityId) is not { } works)
        {
            cached = default;
            return null;
        }

        // The immutable source also changes on closes with no new orders.
        if (ReferenceEquals(cached.Source, works) && cached.View is { } prior
            && prior.ControlledCharacterId == office.ControlledCharacterId && prior.LocalityId == localityId
            && prior.SeatId == office.SeatId && prior.ControllerId == office.ControllerId
            && prior.AdministratorId == operations.AdministratorId && prior.CanIssueOrders == office.Executive)
            return prior;

        var view = new ConstructionView(Version, office.ControlledCharacterId, localityId, office.NameKey, office.LabelKey,
            office.SeatId, office.ControllerId, operations.AdministratorId, office.Executive, works.Authorized,
            works.Revision, Array.AsReadOnly(Kinds.Select(kind => Project(works, kind)).ToArray()),
            Array.AsReadOnly(works.Queue.ToArray()), works.LastStatement);
        cached = (works, view);
        return view;
    }

    private static FacilityView Project(LocalConstruction works, FacilityKind kind) =>
        works.Facilities.SingleOrDefault(f => f.Kind == kind) is { } facility
            ? new(kind, facility.BuildingId, facility.Operational, facility.Damaged, facility.MissedUpkeep, facility.Reason)
            : new(kind, null, false, false, 0, FacilityReason.NotBuilt);
}
