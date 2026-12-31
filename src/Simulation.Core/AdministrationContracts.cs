using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class AdministrationSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.administration";
    public const string CommandType = "administration.v1";
    public const string EventType = "administration_decided.v1";
    public const int DelegatedTaxLimit = 300;
    public const int InvestmentCost = 10;
    public static EntityId EventId(CampaignDate date, EntityId order) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), order.Value);
    public static EntityId AppointmentId(EntityId locality, EntityId order) =>
        StableId.Hash("appointment", "civil_office.v1", locality.Value, order.Value);
    public static EntityId GrantId(EntityId estate, EntityId order) =>
        StableId.Hash("grant", "land_revenue.v1", estate.Value, order.Value);
}

public enum AdministrationAction { Nominate = 1, Accept, Decline, Dismiss, Resign, Delegate, Recall, Grant, Revoke, Confirm, Invest }
public enum GrantKind { Personal = 1, Tributary }
public enum GrantStatus { Active = 1, AwaitingConfirmation, Unresolved }
public enum CivilAvailability { Available = 1, Unavailable, Dead }
public enum VacancyReason { None = 0, Direct = 1, Dismissed, Resigned, Unavailable, Death, Allegiance, Control }

public sealed record AdministrativeSite(EntityId LocalityId, [property: JsonRequired] EntityId? EstateId = null);
public sealed record OfficerProfile(EntityId CharacterId, [property: JsonRequired] int Competence, [property: JsonRequired] int Integrity);
public sealed record OfficerStatus(EntityId CharacterId, CivilAvailability Availability,
    [property: JsonRequired] EntityId? ServiceFactionId, [property: JsonRequired] bool Separated);
public sealed record CivilAppointment(EntityId AppointmentId, EntityId CharacterId, EntityId FactionId,
    [property: JsonRequired] bool Delegated);
public sealed record LandGrant(EntityId GrantId, EntityId EstateId, EntityId FactionId, EntityId OwnerId,
    [property: JsonRequired] EntityId? SubfactionId, [property: JsonRequired] bool Hereditary, GrantStatus Status);

public sealed record CivilMandate(EntityId LocalityId, [property: JsonRequired] long Revision,
    [property: JsonRequired] EntityId? NomineeId, [property: JsonRequired] CivilAppointment? Appointment,
    [property: JsonRequired] LandGrant? Grant, [property: JsonRequired] int Cooperation, [property: JsonRequired] VacancyReason Vacancy);

public sealed record AdministrationCommandPayload(
    AdministrationAction Action, EntityId FactionId, EntityId LocalityId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] EntityId? NomineeId = null, [property: JsonRequired] GrantKind? Kind = null,
    [property: JsonRequired] bool Hereditary = false) : ICampaignCommandPayload;

public sealed record AdministrationDecidedEventPayload(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    AdministrationCommandPayload Request, CivilMandate Result) : ICampaignEventPayload;

// External causes are stored separately from orders. The last holder and current
// character condition alone cannot explain older remittances after a succession.
public sealed record AdministrationChange(
    EntityId EventId, CampaignDate Date, [property: JsonRequired] ResolutionPhase Phase, [property: JsonRequired] int Priority,
    IReadOnlyList<OfficerStatus> Officers, IReadOnlyList<SuccessionEstateTransfer> Transfers);

public sealed record AdministrationWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started, IReadOnlyList<AdministrativeSite> Sites,
    IReadOnlyList<OfficerProfile> Officers, IReadOnlyList<OfficerStatus> OpeningStatus,
    IReadOnlyList<CharacterEstateHoldingState> OpeningEstates, IReadOnlyList<AdministrationDecidedEventPayload> Decisions,
    IReadOnlyList<AdministrationChange> Changes)
{
    public static AdministrationWorldSnapshot Empty { get; } = new(AdministrationSystem.Version, null, [], [], [], [], [], []);

    public static AdministrationWorldSnapshot Open(IWorldQuery world, IReadOnlyList<AdministrativeSite> sites,
        IReadOnlyList<OfficerProfile> officers) =>
        new(AdministrationSystem.Version, world.Calendar, sites, officers,
            officers.Select(o => AdministrationWorldState.Observe(world, o.CharacterId)).ToArray(),
            sites.Where(s => s.EstateId.HasValue).Select(s =>
                world.CharacterEstateHoldings.TryGetHolding(s.EstateId!.Value, out var estate) ? estate
                    : throw new SimulationValidationException("A land grant must refer to an existing estate.")).ToArray(), [], []);

    public AdministrationWorldSnapshot Canonicalize() => this with
    {
        Sites = Sites.OrderBy(s => s.LocalityId).ToArray(),
        Officers = Officers.OrderBy(o => o.CharacterId).ToArray(),
        OpeningStatus = OpeningStatus.OrderBy(s => s.CharacterId).ToArray(),
        OpeningEstates = OpeningEstates.OrderBy(e => e.EstateId).ToArray(),
    };
}

public sealed record AdministrationStatement(
    EntityId LocalityId, EntityId? AdministratorId, EntityId? BeneficiaryId,
    int Efficiency, int EffectiveAcceptance, int Commitment,
    long GrossTax, long Leakage, long Retained, long Remitted,
    int LeakageRemainder, int ShareRemainder);

public sealed record LocalAdministration(
    AdministrativeSite Site, CivilMandate Mandate, EntityId? EstateOwnerId, int DelegatedTaxLimit,
    AdministrationStatement? LastStatement);

public interface IAuthoritativeAdministrationQuery
{
    LocalAdministration? GetLocality(EntityId localityId);
    EntityId? GetLegalAppointee(EntityId localityId);
    long GetBalance(EntityId beneficiaryId);
    OfficerProfile? GetOfficer(EntityId characterId);
}
