using System.Text.Json.Serialization;

namespace Simulation.Core;

public static partial class TrainingSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.training";
    public const string CommandType = "training.v1";
    public const string EventType = "training_decided.v1";
    public const int MaximumCapacity = 1_000_000;
    public const int IntegrationDays = 7;

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), command.Value);
    public static EntityId OrderId(EntityId command) => StableId.Hash("recruitment_order", CommandType, command.Value);
    public static EntityId UnitId(EntityId order) => StableId.Hash("unit", "trained_unit.v1", order.Value);
    public static EntityId Veterans(EntityId group) => StableId.Hash("population", "veterans.v1", group.Value);
    public static EntityId IssueKey(TrainingIssue issue) => new($"loc:training/issue/{issue.ToString().ToLowerInvariant()}");
}

public enum TrainingAction { Recruit = 1, Replace, Cancel, Disband }
public enum TrainingIssue
{
    None = 0, InvalidOrder, NoAuthority, Stale, NotStationed, ControlLost, Unavailable, Committed,
    Permission, Incompatible, Capacity, Population, Equipment, Funds, Provisions, Busy, LastUnit, Disrupted,
}

// One kit equips one soldier of the specified type, including the mount and
// primary ammunition where applicable. Inventory is local to the census seat.
public sealed record TrainingStock(EntityId TypeId, EntityId WeaponId, [property: JsonRequired] EntityId? ArmorId,
    [property: JsonRequired] EntityId? MountId, [property: JsonRequired] int RoundsPerKit,
    [property: JsonRequired] long Kits);

public sealed record TrainingSite(EntityId LocalityId, EntityId GroupId, int Capacity, IReadOnlyList<TrainingStock> Stock);

public sealed record TrainingCommandPayload(TrainingAction Action, EntityId FactionId, EntityId LocalityId,
    EntityId ArmyId, EntityId GeneralId, EntityId TypeId, [property: JsonRequired] long SiteRevision,
    [property: JsonRequired] long ArmyRevision, [property: JsonRequired] long CensusRevision,
    [property: JsonRequired] EntityId? TargetId = null, [property: JsonRequired] int Amount = 0) : ICampaignCommandPayload;

public sealed record TrainingDecidedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    TrainingCommandPayload Request, long Revision, EntityId OrderId, EntityId UnitId,
    int People, [property: JsonRequired] int Days, [property: JsonRequired] int Coins,
    [property: JsonRequired] int Provisions, [property: JsonRequired] int Kits) : ICampaignEventPayload;

public sealed record TrainingForce(ArmyState Roster, EntityId StopId, [property: JsonRequired] bool Marching);
public sealed record TrainingMovement(EntityId EventId, CampaignDate Date, [property: JsonRequired] ResolutionPhase Phase,
    [property: JsonRequired] int Priority, EntityId ArmyId, EntityId StopId, [property: JsonRequired] bool Marching);
public sealed record StrengthChange(EntityId EventId, CampaignDate Date, [property: JsonRequired] ResolutionPhase Phase,
    [property: JsonRequired] int Priority, EntityId ArmyId, int Strength);

public sealed record TrainingWorldSnapshot(int ContractVersion, [property: JsonRequired] CampaignCalendar? Started,
    IReadOnlyList<TrainingSite> Sites, IReadOnlyList<TrainingForce> Forces,
    IReadOnlyList<TrainingDecidedEventPayload> Decisions, IReadOnlyList<TrainingMovement> Movements,
    IReadOnlyList<StrengthChange> StrengthChanges)
{
    public static TrainingWorldSnapshot Empty { get; } = new(TrainingSystem.Version, null, [], [], [], [], []);

    public static TrainingWorldSnapshot Open(IWorldQuery world, IReadOnlyList<TrainingSite> sites) =>
        new(TrainingSystem.Version, world.Calendar, sites,
            world.Geography.Armies.Where(a => world.Armies.GetArmy(a.ArmyId) is not null)
                .Select(a => new TrainingForce(world.Armies.GetArmy(a.ArmyId)!, a.CurrentStopId,
                    a.ActiveRouteId.HasValue || a.PlannedRouteIds.Count != 0)).ToArray(), [], [], []);

    public TrainingWorldSnapshot Canonicalize() => this with
    {
        Sites = Sites.OrderBy(s => s.LocalityId).Select(s => s with
            { Stock = Array.AsReadOnly(s.Stock.OrderBy(k => k.TypeId).ToArray()) }).ToArray(),
        Forces = Forces.OrderBy(f => f.Roster.ArmyId).Select(f => f with
            { Roster = ArmyWorldSnapshot.CanonicalArmy(f.Roster) }).ToArray(),
    };
}

public sealed record TrainingJob(EntityId OrderId, EntityId FactionId, EntityId ArmyId, EntityId GeneralId,
    EntityId TypeId, EntityId UnitId, TrainingAction Action, int People, int DaysRequired, int DaysDone,
    TrainingIssue BlockedBy);

public sealed record TrainingStatement(CampaignCalendar Period, EntityId? CompletedOrderId, EntityId? UnitId,
    int TrainedDays, int EnteredService, int Released, int KitsReturned);

public sealed record LocalTraining(TrainingSite Site, long Revision, IReadOnlyList<TrainingJob> Queue,
    TrainingStatement? LastStatement)
{
    public int FreeCapacity => Site.Capacity - Queue.Sum(j => j.People);
}

public sealed record TrainingQuote(TrainingIssue Issue, int People, int Days, int Coins, int Provisions,
    int Kits, IReadOnlyList<RecruitmentBlock> Blocks)
{
    public bool Allowed => Issue == TrainingIssue.None;
    public EntityId ReasonKey => TrainingSystem.IssueKey(Issue);
}

public interface IAuthoritativeTrainingQuery
{
    LocalTraining? GetLocality(EntityId localityId);
    TrainingQuote Preview(EntityId actorId, TrainingCommandPayload request);
    int IntegrationRemaining(EntityId unitId);
}
