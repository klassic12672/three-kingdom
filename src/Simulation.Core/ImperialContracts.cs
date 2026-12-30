using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class ImperialSystem
{
    public const string SystemId = "simulation.imperial";
    public const int Version = 1;
    public const string CommandType = "imperial_action.v1";
    public const string EventType = "imperial_action_resolved.v1";
    public static readonly EntityId AuditActorId = new("system:imperial_review");

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        Derive("event:imperial", date, command);

    public static EntityId DocumentId(CampaignDate date, EntityId command) =>
        Derive("edict:imperial", date, command);

    public static EntityId ClaimId(CampaignDate date, EntityId command) =>
        Derive("claim:imperial", date, command);

    internal static EntityId AuditCommandId(CampaignDate date, EntityId document,
        ResolutionPhase phase = ResolutionPhase.Systems) => phase switch
    {
        ResolutionPhase.Systems => Derive("command:imperial_review", date, document),
        ResolutionPhase.ImperialReview => Derive("command:imperial_review/final", date, document),
        _ => throw new SimulationValidationException("Invalid imperial review phase."),
    };

    private static EntityId Derive(string prefix, CampaignDate date, EntityId source)
    {
        if (!date.IsValid || !source.IsValid)
        {
            throw new SimulationValidationException("Imperial records need a valid date and source ID.");
        }
        string key = FormattableString.Invariant($"{prefix}.v1|{date.Year:D4}-{date.Month:D2}-{date.Day:D2}|{source.Value}");
        return new($"{prefix}/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}");
    }
}

public enum ImperialGrantKind
{
    NobleTitle = 1,
    CivilOffice = 2,
    MilitaryHonor = 3,
    TerritorialAppointment = 4,
}

public enum ImperialAction
{
    SeizeSeal = 1,
    ContestSeal = 2,
    RecoverSeal = 3,
    Issue = 4,
    Attest = 5,
    RefuseWitness = 6,
    Deliver = 7,
    Comply = 8,
    Refuse = 9,
    Audit = 10,
}

public enum EdictStatus
{
    AwaitingWitness = 1,
    Attested = 2,
    Delivered = 3,
    Accepted = 4,
    Refused = 5,
    Disputed = 6,
}

public enum EdictDispute
{
    EmperorUnavailable = 1,
    AuthorityLost = 2,
    SeatLost = 3,
    SealContested = 4,
    WitnessUnavailable = 5,
    WitnessRefused = 6,
    CourierUnavailable = 7,
    RecipientUnavailable = 8,
    SealMismatch = 9,
}

// Scenario-defined legal slots bound the register. A territorial claim never writes map control.
public sealed record ImperialInstrument(
    int ContractVersion, EntityId InstrumentId, ImperialGrantKind Kind, EntityId NameKey,
    [property: JsonRequired] EntityId? StopId = null);

public sealed record ImperialEdict(
    int ContractVersion, EntityId DocumentId, EntityId IssueCommandId, CampaignDate IssuedOn,
    long IssueRevision, EntityId IssuerId, EntityId RecipientId, EntityId InstrumentId,
    EntityId WitnessId, EntityId WitnessOfficeId, EntityId WitnessAppointmentId, CampaignDate WitnessAppointedOn, long WitnessTenureRevision,
    EntityId CourierId, EntityId SealId, [property: JsonRequired] long SealGeneration,
    [property: JsonRequired] int CredibilityAtIssue,
    [property: JsonRequired] int TrustAtIssue,
    EdictStatus Status,
    [property: JsonRequired] CampaignDate? AttestedOn,
    [property: JsonRequired] CampaignDate? DeliveredOn,
    [property: JsonRequired] EntityId? PresentedSealId,
    [property: JsonRequired] EdictDispute? Dispute,
    [property: JsonRequired] CampaignDate? ClosedOn,
    [property: JsonRequired] EntityId? ClosingCommandId,
    [property: JsonRequired] long? ClosedRevision);

public sealed record ImperialInstitution(
    int ContractVersion,
    EntityId InstitutionId,
    EntityId EmperorId,
    EntityId HostCourtId,
    EntityId SeatStopId,
    EntityId SealId,
    EntityId SealKeeperId,
    [property: JsonRequired] long SealGeneration,
    [property: JsonRequired] bool SealContested,
    [property: JsonRequired] int Trust,
    [property: JsonRequired] int Credibility,
    [property: JsonRequired] long Revision,
    [property: JsonRequired] ImperialEdict? Pending,
    [property: JsonRequired] ImperialEdict? LastClosed,
    [property: JsonRequired] long AcceptedCount,
    [property: JsonRequired] long RefusedCount,
    [property: JsonRequired] long DisputedCount,
    [property: JsonRequired] EntityId? LastCommandId,
    [property: JsonRequired] CampaignDate? ChangedOn)
{
    public static ImperialInstitution Create(EntityId id, EntityId emperor, EntityId hostCourt, EntityId seat, EntityId seal) =>
        new(ImperialSystem.Version, id, emperor, hostCourt, seat, seal, emperor, 0, false, 3, 3, 0,
            null, null, 0, 0, 0, null, null);
}

public sealed record TerritorialClaim(
    int ContractVersion, EntityId ClaimId, EntityId StopId, EntityId AppointeeId, EntityId DocumentId, CampaignDate EffectiveOn);

public sealed record ImperialWorldSnapshot(
    int ContractVersion, [property: JsonRequired] ImperialInstitution? Institution,
    IReadOnlyList<ImperialInstrument> Instruments, IReadOnlyList<ImperialEdict> Grants)
{
    public static ImperialWorldSnapshot Empty { get; } = new(ImperialSystem.Version, null, [], []);

    public ImperialWorldSnapshot Canonicalize() => this with
    {
        Instruments = Instruments.OrderBy(i => i.InstrumentId).ToArray(),
        Grants = Grants.OrderBy(g => g.InstrumentId).ToArray(),
    };
}

public sealed record ImperialCommandPayload(
    ImperialAction Action,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] EntityId? InstrumentId = null,
    [property: JsonRequired] EntityId? RecipientId = null,
    [property: JsonRequired] EntityId? WitnessId = null,
    [property: JsonRequired] EntityId? CourierId = null,
    [property: JsonRequired] EntityId? DocumentId = null,
    [property: JsonRequired] EntityId? PresentedSealId = null,
    [property: JsonRequired] EdictDispute? AuditReason = null) : ICampaignCommandPayload;

public sealed record ImperialResolvedEventPayload(
    EntityId IssuingCharacterId, ImperialCommandPayload Request,
    ImperialInstitution Before, ImperialInstitution Result,
    [property: JsonRequired] ImperialEdict? PreviousGrant) : ICampaignEventPayload;

public interface IAuthoritativeImperialQuery
{
    ImperialInstitution? Institution { get; }
    bool CanIssue(EntityId actor);
    IReadOnlyList<ImperialInstrument> GetInstruments();
    ImperialInstrument? GetInstrument(EntityId id);
    ImperialEdict? GetGrant(EntityId instrumentId);
    TerritorialClaim? GetClaim(EntityId stopId);
    IReadOnlyList<ImperialEdict> GetActiveGrants();
}
