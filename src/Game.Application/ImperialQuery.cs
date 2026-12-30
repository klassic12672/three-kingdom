using Simulation.Core;

namespace Game.Application;

public sealed record ImperialAwardView(
    ImperialGrantKind Kind, EntityId InstrumentId, EntityId NameKey,
    EntityId RecipientId, CampaignDate EffectiveOn, TerritorialClaim? TerritorialClaim);

public sealed record ImperialEdictView(
    EntityId DocumentId, EntityId IssuerId, EntityId RecipientId, ImperialInstrument Instrument,
    EdictStatus Status, EdictDispute? Dispute, int CredibilityAtIssue, EntityId? SealForDelivery);

public sealed record ImperialAccessView(
    EntityId SeatStopId, EntityId? CustodianId, EntityId KeeperId, int Trust, bool CanIssue,
    IReadOnlyList<ImperialInstrument> AvailableInstruments);

public sealed record ImperialView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId InstitutionId, EntityId EmperorId,
    int Credibility, bool SealContested, long? Revision, ImperialAccessView? Access,
    ImperialEdictView? Pending, ImperialEdictView? LastClosed, IReadOnlyList<ImperialAwardView> Awards);

/// <summary>Public grants, private chamber business and the observer's own delivery stage.</summary>
public sealed class ImperialQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);

    public ImperialView? Read()
    {
        var register = world.Imperial;
        if (register.Institution is not { } state || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition.VitalStatus != CharacterVitalStatus.Alive
            || !world.Characters.TryGetCharacterProfile(state.EmperorId, out var emperor)
            || world.Courts.GetCourt(state.HostCourtId) is not { } host)
        {
            return null;
        }

        bool free = !person.Condition.IsIncapacitated && person.Condition.CustodyStatus == CharacterCustodyStatus.Free;
        bool monarch = actor == state.EmperorId && !person.Condition.IsIncapacitated;
        bool ruler = free && world.Politics.GetFaction(host.Definition.FactionId)?.LeaderCharacterId == actor;
        var seat = free ? host.HeldBy(actor) : null;
        bool chamber = monarch || ruler || seat is not null;
        var access = chamber ? new ImperialAccessView(state.SeatStopId, emperor.Condition.CustodianId,
            state.SealKeeperId, state.Trust, register.CanIssue(actor),
            Array.AsReadOnly(register.CanIssue(actor)
                ? register.GetInstruments().Where(slot => register.GetGrant(slot.InstrumentId) is null).ToArray()
                : Array.Empty<ImperialInstrument>())) : null;

        ImperialEdictView? ReadDocument(ImperialEdict? doc)
        {
            if (doc is null) return null;
            bool witness = actor == doc.WitnessId && seat?.AppointmentRevision == doc.WitnessTenureRevision
                && seat.AppointmentCommandId == doc.WitnessAppointmentId;
            bool courier = free && actor == doc.CourierId && doc.AttestedOn is not null;
            bool recipient = free && actor == doc.RecipientId && doc.DeliveredOn is not null;
            if (!(monarch || ruler || witness || courier || recipient)) return null;
            return new(doc.DocumentId, doc.IssuerId, doc.RecipientId, register.GetInstrument(doc.InstrumentId)!,
                doc.Status, doc.Dispute, doc.CredibilityAtIssue,
                courier && doc.Status == EdictStatus.Attested ? doc.SealId : null);
        }

        var pending = ReadDocument(state.Pending);
        var awards = register.GetActiveGrants().Select(grant =>
        {
            var slot = register.GetInstrument(grant.InstrumentId)!;
            return new ImperialAwardView(slot.Kind, slot.InstrumentId, slot.NameKey, grant.RecipientId,
                grant.ClosedOn!.Value, slot.StopId is EntityId stop ? register.GetClaim(stop) : null);
        }).ToArray();
        return new(Version, actor, state.InstitutionId, state.EmperorId, state.Credibility, state.SealContested,
            chamber || pending is not null ? state.Revision : null,
            access, pending, ReadDocument(state.LastClosed), Array.AsReadOnly(awards));
    }
}
