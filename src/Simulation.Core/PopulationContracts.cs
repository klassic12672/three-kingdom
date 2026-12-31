using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class PopulationSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.population";
    public const string CommandType = "population_movement.v1";
    public const string EventType = "population_moved.v1";

    public static EntityId EventId(CampaignDate date, EntityId source) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), source.Value);
}

// A lineage describes a set of like households. The same ID follows a split group
// to its destination. Age, skill and elite status are overlapping attributes.
public sealed record PopulationGroup(
    EntityId GroupId, EntityId CultureId,
    [property: JsonRequired] long RegisteredHouseholds, [property: JsonRequired] long RefugeeHouseholds,
    [property: JsonRequired] int MembersPerHousehold, [property: JsonRequired] int MilitaryAgePerHousehold,
    [property: JsonRequired] int SkilledPerHousehold, [property: JsonRequired] int ElitesPerHousehold);

public sealed record PopulationSeat(
    EntityId StopId, [property: JsonRequired] EntityId? ControllerId,
    [property: JsonRequired] int LocalAcceptance, [property: JsonRequired] bool Occupied,
    [property: JsonRequired] long Stores)
{
    public static PopulationSeat From(LocationState seat) =>
        new(seat.StopId, seat.ControllerId, seat.LocalAcceptance, seat.Occupied, seat.Stores);
}

public sealed record LocalityCensus(
    EntityId LocalityId, PopulationSeat Seat, [property: JsonRequired] int PublicOrder,
    [property: JsonRequired] int Health, IReadOnlyList<PopulationGroup> Groups);

public enum PopulationAction { Migrate = 1, Evacuate, Settle }

public sealed record PopulationCommandPayload(
    PopulationAction Action, EntityId FactionId, EntityId LocalityId, EntityId GroupId,
    [property: JsonRequired] long Households, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] EntityId? DestinationId = null,
    [property: JsonRequired] long? DestinationRevision = null,
    [property: JsonRequired] EntityId? RouteId = null) : ICampaignCommandPayload;

public sealed record PopulationMovedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date,
    [property: JsonRequired] int Priority, PopulationCommandPayload Request,
    [property: JsonRequired] long People, [property: JsonRequired] long StoresSpent,
    [property: JsonRequired] long SourcePopulation, [property: JsonRequired] long DestinationPopulation)
    : ICampaignEventPayload;

// Only external changes to census seats need recording. Daily production follows
// the SP-03 calendar and settlement costs follow the movement journal.
public sealed record PopulationSeatChange(
    EntityId EventId, CampaignDate Date, [property: JsonRequired] ResolutionPhase Phase,
    [property: JsonRequired] int Priority, PopulationSeat Seat, [property: JsonRequired] long SupplyDelta,
    [property: JsonRequired] SupplyTransferredEventPayload? Shipment);

public sealed record PopulationWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignDate? OpenedOn,
    IReadOnlyList<LocalityCensus> Registers, IReadOnlyList<PopulationMovedEventPayload> Movements,
    IReadOnlyList<PopulationSeatChange> SeatChanges)
{
    public static PopulationWorldSnapshot Empty { get; } = new(PopulationSystem.Version, null, [], [], []);

    public static PopulationWorldSnapshot Open(CampaignDate date, IReadOnlyList<LocalityCensus> registers) =>
        new(PopulationSystem.Version, date, registers, [], []);

    public PopulationWorldSnapshot Canonicalize() => this with
    {
        Registers = Registers.OrderBy(r => r.LocalityId)
            .Select(r => r with { Groups = r.Groups.OrderBy(g => g.GroupId).ToArray() }).ToArray(),
    };
}

public sealed record LocalityPopulation(
    EntityId LocalityId, EntityId SeatId, long Revision, long RegisteredHouseholds, long RefugeeHouseholds,
    long People, long Refugees, long MilitaryAge, long SkilledLabor, long LocalElites,
    int PublicOrder, int Health, int FoodSecurity, IReadOnlyList<PopulationGroup> Groups);

public interface IAuthoritativePopulationQuery
{
    LocalityPopulation? GetLocality(EntityId localityId);
    PopulationSeat? GetSeat(EntityId localityId);
    IReadOnlyList<EntityId> GetLocalityIds();
}
