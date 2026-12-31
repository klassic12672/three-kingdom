using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class EconomySystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.local_economy";
    public const string PolicyCommand = "economic_policy.v1";
    public const string PolicyEvent = "economic_policy_set.v1";
    public const string CloseCommand = "economy_close.v1";
    public const string CloseEvent = "economy_closed.v1";
    public const int MaximumTaxPermille = 500;
    public static readonly EntityId CloseActor = new("system:economy_close");
    internal const string Prefix = "command:economy_close/";

    public static EntityId PolicyEventId(CampaignDate date, EntityId source) =>
        StableId.Hash("event", PolicyEvent, StableId.FormatDate(date), source.Value);
    public static EntityId CloseId(CampaignDate date) => new(Prefix + StableId.FormatDate(date));
    public static EntityId CloseEventId(CampaignDate date) =>
        StableId.Hash("event", CloseEvent, StableId.FormatDate(date));
}

// Scenario capacities, expressed per day. An optional market road links a pair
// of designated SP-06A seats. It never changes political or military access.
public sealed record EconomySite(
    EntityId LocalityId, [property: JsonRequired] int FarmPlots, [property: JsonRequired] int Workshops,
    [property: JsonRequired] int MarketStalls, [property: JsonRequired] EntityId? TradeRouteId = null);

public sealed record EconomicPolicyCommandPayload(
    EntityId FactionId, EntityId LocalityId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] int TaxPermille, [property: JsonRequired] bool FundRelief) : ICampaignCommandPayload;

public sealed record EconomicPolicySetEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date,
    [property: JsonRequired] int Priority, EconomicPolicyCommandPayload Request) : ICampaignEventPayload;

public sealed record EconomyCloseCommandPayload(CampaignCalendar Period) : ICampaignCommandPayload;

// One compact receipt for the entire turn. The digest commits to each individual
// statement, fractional carry and faction balance in stable locality order.
public sealed record EconomyClosedEventPayload(
    int ContractVersion, CampaignCalendar Period, [property: JsonRequired] long Harvest,
    [property: JsonRequired] long Consumed, [property: JsonRequired] long Shortfall,
    [property: JsonRequired] long TaxCollected, [property: JsonRequired] long ReliefPurchased,
    [property: JsonRequired] int DisplacedHouseholds, string Checksum) : ICampaignEventPayload;

public sealed record EconomyWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started,
    IReadOnlyList<EconomySite> Sites, IReadOnlyList<EconomicPolicySetEventPayload> Policies,
    IReadOnlyList<EconomyClosedEventPayload> Closings)
{
    public static EconomyWorldSnapshot Empty { get; } = new(EconomySystem.Version, null, [], [], []);

    public static EconomyWorldSnapshot Open(CampaignCalendar calendar, IReadOnlyList<EconomySite> sites) =>
        new(EconomySystem.Version, calendar, sites, [], []);

    public EconomyWorldSnapshot Canonicalize() => this with { Sites = Sites.OrderBy(s => s.LocalityId).ToArray() };
}

public sealed record LocalityStatement(
    CampaignCalendar Period, EntityId? ControllerId, bool Occupied, long OpeningStores,
    long Harvest, long Crafts, long MarketSales, long TaxCollected, long Demand, long Consumed,
    long Shortfall, long ReliefReceived, long ReliefSent, long ClosingStores,
    EntityId? DisplacedGroupId, int TaxPermille, bool FundRelief);

public sealed record LocalityEconomy(
    EconomySite Site, long Revision, int TaxPermille, bool FundRelief,
    int HarvestRemainder, int DemandRemainder, int TaxRemainder, int ShortageDays,
    LocalityStatement? LastStatement);

public interface IAuthoritativeEconomyQuery
{
    LocalityEconomy? GetLocality(EntityId localityId);
    long GetTreasury(EntityId factionId);
}
