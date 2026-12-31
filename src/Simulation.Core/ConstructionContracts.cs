using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class ConstructionSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.construction";
    public const string CommandType = "construction.v1";
    public const string EventType = "construction_decided.v1";
    public const int MaximumCrews = 2;
    public const int MinimumAcceptance = 300;

    public static EntityId EventId(CampaignDate date, EntityId order) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), order.Value);
    public static EntityId ProjectId(EntityId locality, EntityId order) =>
        StableId.Hash("construction", "public_works.v1", locality.Value, order.Value);
    public static EntityId BuildingId(EntityId locality, FacilityKind kind) =>
        StableId.Hash("building", "facility.v1", locality.Value, kind.ToString());

    public static int RequiredWork(FacilityKind kind, bool repair) => kind switch
    {
        FacilityKind.CountyOffice or FacilityKind.MarketHall => repair ? 7 : 14,
        FacilityKind.Irrigation => repair ? 7 : 21,
        _ => throw new SimulationValidationException("Unknown facility."),
    };
}

public enum FacilityKind { CountyOffice = 1, Irrigation, MarketHall }
public enum ConstructionAction { Authorize = 1, Suspend, Build, Repair, Cancel }
public enum FacilityReason
{
    None = 0, NotBuilt, Occupied, Unauthorized, NoAdministrator, LowAcceptance, Prerequisite,
    Disconnected, NoWorkers, InsufficientStores, Damaged, Commissioning, PartnerUnavailable,
}

public sealed record ConstructionSite(
    EntityId LocalityId, IReadOnlyList<FacilityKind> Existing, [property: JsonRequired] bool Authorized = false);

public sealed record ConstructionCommandPayload(
    ConstructionAction Action, EntityId FactionId, EntityId LocalityId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] FacilityKind? Kind = null, [property: JsonRequired] EntityId? ProjectId = null)
    : ICampaignCommandPayload;

public sealed record ConstructionDecidedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date,
    [property: JsonRequired] int Priority, ConstructionCommandPayload Request,
    [property: JsonRequired] long Revision, [property: JsonRequired] EntityId? ProjectId) : ICampaignEventPayload;

public sealed record ConstructionAvailabilityChange(
    EntityId EventId, CampaignDate Date, [property: JsonRequired] ResolutionPhase Phase,
    [property: JsonRequired] int Priority, EntityId ActorId, [property: JsonRequired] bool Available);

public sealed record ConstructionWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started,
    IReadOnlyList<ConstructionSite> Sites, IReadOnlyList<ConstructionDecidedEventPayload> Decisions,
    IReadOnlyList<ConstructionAvailabilityChange> AvailabilityChanges)
{
    public static ConstructionWorldSnapshot Empty { get; } = new(ConstructionSystem.Version, null, [], [], []);

    public static ConstructionWorldSnapshot Open(CampaignCalendar period, IReadOnlyList<ConstructionSite> sites) =>
        new(ConstructionSystem.Version, period, sites, [], []);

    public ConstructionWorldSnapshot Canonicalize() => this with
    {
        Sites = Sites.OrderBy(s => s.LocalityId)
            .Select(s => s with { Existing = Array.AsReadOnly(s.Existing.Order().ToArray()) }).ToArray(),
    };
}

public sealed record FacilityState(EntityId BuildingId, FacilityKind Kind, bool Damaged, int MissedUpkeep,
    FacilityReason Reason)
{
    public bool Operational => !Damaged && Reason == FacilityReason.None;
}

public sealed record ConstructionProject(EntityId ProjectId, FacilityKind Kind, bool Repair,
    int WorkRequired, int WorkDone);

public sealed record ConstructionStatement(
    CampaignCalendar Period, int Upkeep, int Materials, int WorkerDays, FacilityReason BlockedBy,
    EntityId? CompletedProjectId, FacilityKind? CompletedKind, bool Repaired)
{
    public FacilityReason TradeBlockedBy { get; init; }
}

public sealed record LocalConstruction(
    EntityId LocalityId, long Revision, bool Authorized, IReadOnlyList<FacilityState> Facilities,
    IReadOnlyList<ConstructionProject> Queue, ConstructionStatement? LastStatement);

public interface IAuthoritativeConstructionQuery
{
    LocalConstruction? GetLocality(EntityId localityId);
}
