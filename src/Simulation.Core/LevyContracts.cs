using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class LevySystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.levies";
    public const string CommandType = "levy.v1";
    public const string EventType = "levy_decided.v1";
    public const int MinimumAcceptance = 400;
    public const int MaximumCapacity = 1_000_000;

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), command.Value);
    public static EntityId Dependants(EntityId group) => StableId.Hash("population", "levy_home.v1", group.Value);
    public static EntityId Returnees(EntityId group) => StableId.Hash("population", "levy_return.v1", group.Value);
}

public enum LevyAction { Raise = 1, Resupply, Disband }
public enum LevyRelease { None = 0, Ordered, Starvation, ControlLost }

public sealed record LevySite(EntityId LocalityId, EntityId GroupId, EntityId ArmyId, int Capacity);

public sealed record LevyCommandPayload(
    LevyAction Action, EntityId FactionId, EntityId LocalityId,
    [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] long CensusRevision,
    [property: JsonRequired] int Amount = 0) : ICampaignCommandPayload;

public sealed record LevyDecidedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    LevyCommandPayload Request, long Revision, EntityId GroupId, EntityId ArmyId,
    [property: JsonRequired] EntityId? SubfactionId, [property: JsonRequired] int StoresSpent) : ICampaignEventPayload;

public sealed record LevyWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started,
    IReadOnlyList<LevySite> Sites, IReadOnlyList<LevyDecidedEventPayload> Decisions,
    IReadOnlyList<ConstructionAvailabilityChange> AvailabilityChanges)
{
    public static LevyWorldSnapshot Empty { get; } = new(LevySystem.Version, null, [], [], []);

    public static LevyWorldSnapshot Open(CampaignCalendar start, IReadOnlyList<LevySite> sites) =>
        new(LevySystem.Version, start, sites, [], []);

    public LevyWorldSnapshot Canonicalize() => this with { Sites = Sites.OrderBy(s => s.LocalityId).ToArray() };
}

// Strength is additional to the standing army. A levy can only back its home garrison.
public sealed record LevySupport(int ContractVersion, EntityId LocalityId, int Strength);

public sealed record LevyStatement(
    CampaignCalendar Period, int Raised, int StoresSpent, int RationsConsumedTenths, int RationsLostTenths,
    int Killed, int Captured, int Repatriated, int Returned, LevyRelease Release,
    int StoresRaided, EntityId? DisplacedGroupId, EntityId? BattleId);

public sealed record LocalLevy(LevySite Site, long Revision, EntityId? FactionId,
    int Active, int Ready, int RationTenths, int UnfedDays, long Killed, int Captives,
    EntityId? CaptiveWarId, LevyStatement? LastStatement);

public sealed record LevyOptions(EntityId FactionId, EntityId? SubfactionId, long CensusRevision,
    int CanRaise, int CanResupply, bool CanDisband, long CivilianReserve, bool Disrupted,
    bool CanReadStatement, long FactionDeaths);

public interface IAuthoritativeLevyQuery
{
    LocalLevy? GetLocality(EntityId localityId);
    LevyOptions? Options(EntityId localityId, EntityId actorId);
}
