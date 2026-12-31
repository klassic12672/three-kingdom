using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class ProgressionSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.progression";
    public const string CommandType = "study.v1";
    public const string EventType = "research_advanced.v1";
    public static readonly EntityId IrrigationPermit = new("building:works/irrigation");
    public static readonly EntityId MarketPermit = new("building:works/market_hall");
    public static EntityId EventId(CampaignDate date, EntityId order) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), order.Value);
}

public enum ResearchTrack { Legacy = 1, Institutional }
public enum CapabilityKind
{
    Technology = 1, Institution, Building, Policy, Doctrine, Perk, Tradition, Formation, Unit, Equipment,
}

public enum ResearchBlock { None = 0, Prerequisite, TooEarly, InstitutionUnavailable }

public sealed record Capability(CapabilityKind Kind, EntityId Id);

public sealed record ResearchNode(
    EntityId NodeId, EntityId NameKey, EntityId ArchetypeId, ResearchTrack Track,
    int SessionsRequired, int EarliestYear, [property: JsonRequired] FacilityKind? RequiredFacility,
    IReadOnlyList<EntityId> Prerequisites, IReadOnlyList<Capability> Unlocks);

public sealed partial record ProgressionCatalog(int ContractVersion, IReadOnlyList<ResearchNode> Nodes);

public sealed record ResearchOwner(EntityId OwnerId, EntityId ArchetypeId, [property: JsonRequired] EntityId? LocalityId = null);

public sealed record StudyCommandPayload(EntityId OwnerId, EntityId NodeId,
    [property: JsonRequired] long ExpectedRevision) : ICampaignCommandPayload;

public sealed record ResearchAdvancedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    [property: JsonRequired] long TurnIndex, StudyCommandPayload Request, long Revision, int Sessions,
    [property: JsonRequired] bool Completed, IReadOnlyList<Capability> Unlocked) : ICampaignEventPayload;

public sealed record ProgressionWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started, ProgressionCatalog Catalog,
    IReadOnlyList<ResearchOwner> Owners, IReadOnlyList<ResearchAdvancedEventPayload> Decisions,
    IReadOnlyList<ConstructionAvailabilityChange> AvailabilityChanges)
{
    public static ProgressionWorldSnapshot Empty { get; } = new(ProgressionSystem.Version, null,
        new(ProgressionSystem.Version, []), [], [], []);

    public static ProgressionWorldSnapshot Open(CampaignCalendar start, ProgressionCatalog catalog,
        IReadOnlyList<ResearchOwner> owners) => new(ProgressionSystem.Version, start, catalog, owners, [], []);

    public ProgressionWorldSnapshot Canonicalize() => this with
    {
        Catalog = Catalog.Canonicalize(),
        Owners = Owners.OrderBy(o => o.OwnerId).ToArray(),
    };
}

public sealed record ResearchStatus(ResearchNode Node, int Sessions, bool Completed, ResearchBlock Block,
    EntityId? BlockingNodeId, FacilityKind? MissingFacility)
{
    public bool Active => Completed && Block == ResearchBlock.None;
}

public sealed record OwnerProgress(ResearchOwner Owner, long Revision, long? LastStudyTurn,
    IReadOnlyList<ResearchStatus> Nodes);

public interface IAuthoritativeProgressionQuery
{
    OwnerProgress? GetOwner(EntityId ownerId);
    bool HasCapability(EntityId ownerId, Capability capability);
    bool CanDirect(EntityId ownerId, EntityId actorId);
}
