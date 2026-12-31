using Simulation.Core;

namespace Game.Application;

public sealed record CivilOperationsView(
    EntityId? LegalAppointeeId, int LocalAcceptance, int Cooperation, VacancyReason Vacancy,
    EntityId? AdministratorId, bool Delegated, int DelegatedTaxLimit, long PolicyRevision,
    int TaxPermille, bool FundRelief, AdministrationStatement? LastStatement);

public sealed record AdministrationView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId LocalityId, EntityId NameKey,
    EntityId LabelKey, EntityId SeatId, EntityId ControllerId, long Revision, bool Executive,
    EntityId? NomineeId, CivilOperationsView? Operations, EntityId? EstateId, EntityId? EstateOwnerId,
    LandGrant? Grant, long? BeneficiaryBalance);

/// <summary>Current civil authority, a personal nomination or the holder's own fiscal rights at one seat.</summary>
public sealed class AdministrationQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private AdministrationView? cached;

    public AdministrationView? Read(EntityId localityId)
    {
        // Control, captivity and succession can all change without a new fiscal order.
        if (!localityId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition is not { VitalStatus: CharacterVitalStatus.Alive,
                CustodyStatus: CharacterCustodyStatus.Free, IsIncapacitated: false }
            || world.Population.GetSeat(localityId) is not { ControllerId: EntityId faction, Occupied: false } seat
            || !world.Geography.Graph.TryGetLocality(localityId, out var locality)
            || world.Administration.GetLocality(localityId) is not { } civil)
            return cached = null;

        var mandate = civil.Mandate;
        bool executive = world.Wars.GetExecutive(faction) == actor;
        bool nominee = mandate.NomineeId == actor;
        bool administrator = mandate.Appointment?.CharacterId == actor && mandate.Appointment.FactionId == faction;
        var grant = mandate.Grant?.FactionId == faction ? mandate.Grant : null;
        bool holder = grant?.OwnerId == actor && civil.EstateOwnerId == actor;
        if (!executive && !nominee && !administrator && !holder) return cached = null;

        CivilOperationsView? operations = null;
        if (executive || administrator)
        {
            if (world.Economy.GetLocality(localityId) is not { } policy) return cached = null;
            var appointment = mandate.Appointment;
            var last = civil.LastStatement;
            if (last is not null && !executive && last.BeneficiaryId is not null && !holder)
                last = last with { BeneficiaryId = null };
            operations = new(world.Administration.GetLegalAppointee(localityId),
                seat.LocalAcceptance, mandate.Cooperation, mandate.Vacancy, appointment?.CharacterId,
                appointment?.Delegated == true, civil.DelegatedTaxLimit, policy.Revision, policy.TaxPermille,
                policy.FundRelief, last);
        }

        // A right to a share does not grant access to the controller's treasury.
        // An unconfirmed heir can inspect their claim without reading the former holder's funds.
        long? balance = null;
        if (holder && grant is { Status: GrantStatus.Active })
        {
            if (grant.SubfactionId is not EntityId bloc) balance = world.Administration.GetBalance(actor);
            else if (world.Politics.GetSubfaction(bloc)?.LeaderCharacterId == actor && !world.Crises.IsSeparated(bloc))
                balance = world.Administration.GetBalance(bloc);
        }

        var view = new AdministrationView(Version, actor, localityId, locality.NameKey, locality.LabelKey,
            seat.StopId, faction, mandate.Revision, executive, executive || nominee ? mandate.NomineeId : null,
            operations, executive || holder ? civil.Site.EstateId : null, executive || holder ? civil.EstateOwnerId : null,
            executive || holder ? grant : null, balance);
        // Compare only visible fields so an unrelated private change cannot invalidate a reader's report.
        if (cached == view) return cached;
        return cached = view;
    }
}
