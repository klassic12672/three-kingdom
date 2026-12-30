using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class CourtSystem
{
    public const string SystemId = "simulation.courts";
    public const int Version = 1;
    public const string CommandType = "court_decision.v1";
    public const string EventType = "court_decided.v1";

    public static EntityId EventId(CampaignDate date, EntityId command)
    {
        if (!date.IsValid || !command.IsValid)
        {
            throw new SimulationValidationException("Court decisions require a valid date and command ID.");
        }

        string key = FormattableString.Invariant($"{CommandType}|{date.Year:D4}-{date.Month:D2}-{date.Day:D2}|{command.Value}");
        return new($"event:court/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}");
    }
}

public enum CourtAction
{
    Nominate = 1,
    Accept = 2,
    Decline = 3,
    WithdrawNomination = 4,
    Dismiss = 5,
    Resign = 6,
    ProposeReserve = 7,
    Support = 8,
    Object = 9,
    Appeal = 10,
    WithdrawProposal = 11,
    Adopt = 12,
    Reject = 13,
}

public enum CouncilStage
{
    Filed = 1,
    Supported = 2,
    Opposed = 3,
    Appealed = 4,
}

public sealed record CourtDefinition(
    int ContractVersion, EntityId CourtId, EntityId FactionId, EntityId NameKey,
    EntityId FirstOfficeId, EntityId SecondOfficeId);

public sealed record OfficeNomination(EntityId OfficeId, EntityId CandidateId, EntityId CommandId, CampaignDate OfferedOn, long NominationRevision);

public sealed record OfficeTenure(
    int ContractVersion, EntityId OfficeId, EntityId HolderId, EntityId AppointmentCommandId,
    CampaignDate AppointedOn, long AppointmentRevision,
    [property: JsonRequired] int Influence, [property: JsonRequired] int Satisfaction);

public sealed record CouncilProposal(
    EntityId SponsorId, EntityId ReviewerId, [property: JsonRequired] long ReserveFloor,
    CouncilStage Stage, EntityId FilingCommandId, CampaignDate FiledOn, long FilingRevision,
    [property: JsonRequired] EntityId? PatronageBondId);

public sealed record ReserveRuling(
    EntityId RulerId, EntityId SponsorId, EntityId ReviewerId, [property: JsonRequired] long ReserveFloor,
    CouncilStage Advice, EntityId DecisionCommandId, CampaignDate DecidedOn, long DecisionRevision);

public sealed record CourtState(
    CourtDefinition Definition,
    [property: JsonRequired] long Revision,
    [property: JsonRequired] OfficeTenure? First,
    [property: JsonRequired] OfficeTenure? Second,
    [property: JsonRequired] OfficeNomination? Nomination,
    [property: JsonRequired] CouncilProposal? Proposal,
    [property: JsonRequired] ReserveRuling? Ruling,
    [property: JsonRequired] EntityId? LastCommandId,
    [property: JsonRequired] CampaignDate? ChangedOn)
{
    public static CourtState Create(CourtDefinition definition) =>
        new(definition, 0, null, null, null, null, null, null, null);

    public OfficeTenure? HeldBy(EntityId characterId) =>
        First?.HolderId == characterId ? First : Second?.HolderId == characterId ? Second : null;
}

public sealed record CourtWorldSnapshot(int ContractVersion, IReadOnlyList<CourtState> Courts)
{
    public static CourtWorldSnapshot Empty { get; } = new(CourtSystem.Version, []);

    public CourtWorldSnapshot Canonicalize() => this with
    {
        Courts = Courts.OrderBy(c => c.Definition.CourtId).ToArray(),
    };
}

public sealed record CourtDecisionCommandPayload(
    EntityId CourtId,
    CourtAction Action,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] EntityId? OfficeId = null,
    [property: JsonRequired] EntityId? CandidateId = null,
    [property: JsonRequired] long? ReserveFloor = null,
    [property: JsonRequired] EntityId? PatronageBondId = null) : ICampaignCommandPayload;

public sealed record CourtDecidedEventPayload(
    EntityId IssuingCharacterId, CourtDecisionCommandPayload Request, CourtState Before, CourtState Result)
    : ICampaignEventPayload;

public interface IAuthoritativeCourtQuery
{
    CourtState? GetCourt(EntityId courtId);
    CourtState? GetFactionCourt(EntityId factionId);
    long GetReserveFloor(EntityId factionId);
}
