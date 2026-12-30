using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class PoliticalSystem
{
    public const string SystemId = "simulation.politics";
    public const int Version = 1;
    public const int ContractVersion = 1;

    public static EntityId ServiceEventId(CampaignDate date, EntityId commandId)
    {
        if (!date.IsValid || !commandId.IsValid)
        {
            throw new SimulationValidationException("Service events require a valid date and command ID.");
        }

        string key = FormattableString.Invariant($"political_service.v1|{date.Year:D4}-{date.Month:D2}-{date.Day:D2}|{commandId.Value}");
        return new($"event:political_service/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}");
    }
}

public sealed record FactionState(
    int ContractVersion, EntityId FactionId, EntityId NameKey, EntityId LeaderCharacterId);

public sealed record SubfactionState(
    int ContractVersion, EntityId SubfactionId, EntityId NameKey, EntityId ParentFactionId, EntityId LeaderCharacterId);

// One explicit primary allegiance and, optionally, one bloc belonging to that same faction.
public sealed record PoliticalMembership(
    int ContractVersion, EntityId CharacterId, EntityId FactionId, [property: JsonRequired] EntityId? SubfactionId);

public enum PoliticalServiceAction
{
    Offer = 1,
    Accept = 2,
    Decline = 3,
    Withdraw = 4,
    Resign = 5,
    Dismiss = 6,
}

public enum PoliticalServiceStatus
{
    Offered = 1,
    Serving = 2,
    Declined = 3,
    Withdrawn = 4,
    Resigned = 5,
    Dismissed = 6,
}

// Identity is the ordered (character, faction) pair. The revision survives closure and re-offer.
public sealed record ServiceRelationship(
    int ContractVersion,
    EntityId CharacterId,
    EntityId FactionId,
    PoliticalServiceStatus Status,
    long Revision,
    EntityId OfferCommandId,
    CampaignDate OfferedOn,
    EntityId LastCommandId,
    CampaignDate ChangedOn);

public sealed record PoliticalServiceCommandPayload(
    EntityId FactionId,
    EntityId CharacterId,
    PoliticalServiceAction Action,
    [property: JsonRequired] long ExpectedRevision) : ICampaignCommandPayload;

public sealed record PoliticalServiceResolvedEventPayload(
    EntityId IssuingCharacterId,
    PoliticalServiceCommandPayload Request,
    ServiceRelationship Result) : ICampaignEventPayload;

public sealed record PoliticalWorldSnapshot(
    int ContractVersion,
    IReadOnlyList<FactionState> Factions,
    IReadOnlyList<SubfactionState> Subfactions,
    IReadOnlyList<PoliticalMembership> Memberships,
    IReadOnlyList<ServiceRelationship> Services)
{
    public static PoliticalWorldSnapshot Empty { get; } = new(PoliticalSystem.ContractVersion, [], [], [], []);

    public PoliticalWorldSnapshot Canonicalize() => this with
    {
        Factions = Factions.OrderBy(f => f.FactionId).ToArray(),
        Subfactions = Subfactions.OrderBy(f => f.SubfactionId).ToArray(),
        Memberships = Memberships.OrderBy(m => m.CharacterId).ToArray(),
        Services = Services.OrderBy(s => s.CharacterId).ThenBy(s => s.FactionId).ToArray(),
    };
}

public interface IAuthoritativePoliticalWorldQuery
{
    FactionState? GetFaction(EntityId factionId);
    SubfactionState? GetSubfaction(EntityId subfactionId);
    PoliticalMembership? GetMembership(EntityId characterId);
    ServiceRelationship? GetService(EntityId characterId, EntityId factionId);
    IReadOnlyList<ServiceRelationship> GetCurrentServices(EntityId characterId);
    IReadOnlyList<ServiceRelationship> GetFactionServices(EntityId factionId);
}
