using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class ArmySystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.armies";
    public const string CommandType = "army_organization.v1";
    public const string EventType = "army_reorganized.v1";
    public const int MaximumGenerals = 3;
    public const int UnitsPerGeneral = 6;
    public const int MaximumUnits = MaximumGenerals * UnitsPerGeneral;

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), command.Value);
}

public enum UnitCategory
{
    LineInfantry = 1, ShieldInfantry, SpearInfantry, PolearmInfantry, AssaultInfantry, Archers,
    Crossbowmen, LightCavalry, ShockCavalry, HorseArchers, HeavyHybridCavalry, Siege,
    NavalInfantry, Ships, Militia, Regional,
}

public enum ServiceObligation { Standing = 1, Household, Provincial, Allied }
public enum AmmunitionKind { Arrows = 1, Bolts, Javelins, Stones, Incendiaries }
public enum TransportKind { PackAnimals = 1, Wagons, RiverCraft, CoastalCraft, OceanCraft }
public enum ArmyOrganizationAction { Transfer = 1, Exchange }

public sealed record EquipmentSetState(
    EntityId SetId, EntityId WeaponId, [property: JsonRequired] EntityId? ArmorId,
    [property: JsonRequired] EntityId? MountId, [property: JsonRequired] int Equipped,
    [property: JsonRequired] int Condition);

public sealed record AmmunitionLoadState(EntityId LoadId, AmmunitionKind Kind, int Capacity,
    [property: JsonRequired] int Remaining);

public sealed record ArmyTransportState(EntityId TransportId, TransportKind Kind, int Capacity,
    [property: JsonRequired] int Used);

public sealed record UnitState(
    int ContractVersion, EntityId UnitId, EntityId TypeId, EntityId NameKey, UnitCategory Category,
    EntityId CultureId, EntityId HomeLocalityId, EntityId RecruitmentLocalityId, ServiceObligation Service,
    int AuthorizedStrength, int Manpower, [property: JsonRequired] int Experience,
    [property: JsonRequired] int MoraleBaseline, [property: JsonRequired] int Cohesion,
    [property: JsonRequired] int Training, [property: JsonRequired] int Fatigue,
    EquipmentSetState Equipment, IReadOnlyList<AmmunitionLoadState> Ammunition, IReadOnlyList<EntityId> Formations);

public sealed record ContingentState(
    int ContractVersion, EntityId ContingentId, EntityId OwnerId, EntityId GeneralId, IReadOnlyList<UnitState> Units);

// Original ownership is durable. The live military flag, food and location
// remain under the geographic and political authorities.
public sealed record ArmyState(
    int ContractVersion, EntityId ArmyId, EntityId NameKey, EntityId OriginFactionId, EntityId CommanderId,
    IReadOnlyList<ContingentState> Contingents, IReadOnlyList<ArmyTransportState> Transport,
    [property: JsonRequired] long Revision = 0);

public sealed record ArmyOrganizationCommandPayload(
    ArmyOrganizationAction Action, EntityId ArmyId, EntityId FactionId, [property: JsonRequired] long ExpectedRevision,
    EntityId FromContingentId, EntityId ToContingentId, EntityId UnitId,
    [property: JsonRequired] EntityId? ExchangeUnitId = null) : ICampaignCommandPayload;

public sealed record ArmyReorganizedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    ArmyOrganizationCommandPayload Request, long Revision, EntityId FromGeneralId, EntityId ToGeneralId,
    string RosterChecksum) : ICampaignEventPayload;

public sealed record ArmyWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started, IReadOnlyList<ArmyState> Armies,
    IReadOnlyList<ArmyReorganizedEventPayload> Decisions, IReadOnlyList<ConstructionAvailabilityChange> AvailabilityChanges)
{
    public static ArmyWorldSnapshot Empty { get; } = new(ArmySystem.Version, null, [], [], []);

    public static ArmyWorldSnapshot Open(CampaignCalendar start, IReadOnlyList<ArmyState> armies) =>
        new(ArmySystem.Version, start, armies, [], []);

    public ArmyWorldSnapshot Canonicalize() => this with
    {
        Armies = Array.AsReadOnly(Armies.OrderBy(a => a.ArmyId).Select(CanonicalArmy).ToArray()),
    };

    internal static ArmyState CanonicalArmy(ArmyState army) => army with
    {
        Transport = Array.AsReadOnly(army.Transport.OrderBy(t => t.TransportId).ToArray()),
        Contingents = Array.AsReadOnly(army.Contingents.OrderBy(c => c.ContingentId).Select(c => c with
        {
            Units = Array.AsReadOnly(c.Units.OrderBy(u => u.UnitId).Select(u => u with
            {
                Ammunition = Array.AsReadOnly(u.Ammunition.OrderBy(a => a.LoadId).ToArray()),
                Formations = Array.AsReadOnly(u.Formations.Order().ToArray()),
            }).ToArray()),
        }).ToArray()),
    };
}

[Flags]
public enum ReadinessIssue
{
    None = 0, NoCommander = 1, NoGeneral = 2, Marching = 4, InsufficientSupply = 8,
    Understrength = 16, MissingEquipment = 32, EmptyAmmunition = 64, Exhausted = 128,
}

public sealed record UnitReadiness(EntityId UnitId, int ReadinessPermille, ReadinessIssue Issues);

public sealed record ArmyStatus(ArmyState Roster, EntityId FactionId, EntityId CurrentStopId,
    TransportMode Mode, MovementStance Stance, bool Marching, long Supply, long DailySupplyDemand,
    int StandingStrength, bool Committed, bool CommanderAvailable,
    IReadOnlyList<EntityId> UnavailableGenerals, IReadOnlyList<UnitReadiness> Readiness);

public interface IAuthoritativeArmyQuery
{
    ArmyState? GetArmy(EntityId armyId);
    ArmyStatus? GetStatus(EntityId armyId);
    bool CanInspect(EntityId armyId, EntityId actorId);
}
