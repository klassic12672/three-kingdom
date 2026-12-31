namespace Simulation.Core;

public sealed partial class ImperialWorldState : IAuthoritativeImperialQuery
{
    private readonly PoliticalWorldState politics;
    private readonly CourtWorldState courts;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly GeographicWorldState geography;
    private readonly Dictionary<EntityId, ImperialInstrument> instruments = [];
    private readonly Dictionary<EntityId, ImperialEdict> grants = [];

    internal ImperialWorldState(ImperialWorldSnapshot snapshot, PoliticalWorldState politics,
        CourtWorldState courts, IAuthoritativeCharacterWorldQuery characters, GeographicWorldState geography, CampaignDate date)
    {
        this.politics = politics;
        this.courts = courts;
        this.characters = characters;
        this.geography = geography;
        if (snapshot is not { ContractVersion: ImperialSystem.Version, Instruments: not null, Grants: not null })
        {
            throw new SimulationValidationException("Missing or unsupported imperial register.");
        }
        Institution = snapshot.Institution;
        if (Institution is null)
        {
            if (snapshot.Instruments.Count != 0 || snapshot.Grants.Count != 0)
            {
                throw new SimulationValidationException("Imperial instruments require an institution.");
            }
            return;
        }

        ValidateDefinition(Institution);
        HashSet<EntityId> stops = [];
        foreach (var slot in snapshot.Instruments)
        {
            if (slot is null || slot.ContractVersion != ImperialSystem.Version
                || !Named(slot.NameKey, "loc:") || !instruments.TryAdd(slot.InstrumentId, slot)
                || !ValidSlot(slot) || (slot.StopId is EntityId id && !stops.Add(id)))
            {
                throw new SimulationValidationException("Invalid or duplicate imperial grant slot.");
            }
        }
        foreach (var award in snapshot.Grants)
        {
            if (award is not { Status: EdictStatus.Accepted } || !grants.TryAdd(award.InstrumentId, award))
            {
                throw new SimulationValidationException("Imperial register requires one accepted grant per legal slot.");
            }
        }
        ValidateRegister(Institution, date);
    }

    public ImperialInstitution? Institution { get; private set; }

    public ImperialWorldSnapshot CaptureSnapshot() => new ImperialWorldSnapshot(
        ImperialSystem.Version, Institution, instruments.Values.ToArray(), grants.Values.ToArray()).Canonicalize();

    public bool CanIssue(EntityId actor) =>
        Institution is { Pending: null } state && HasAuthority(state, actor)
        && (actor == state.EmperorId || (state.Trust > 0 && state.Credibility >= 2));

    public IReadOnlyList<ImperialInstrument> GetInstruments() => instruments.Values.OrderBy(i => i.InstrumentId).ToArray();

    public ImperialInstrument? GetInstrument(EntityId id) => instruments.GetValueOrDefault(id);

    public ImperialEdict? GetGrant(EntityId instrumentId) =>
        grants.TryGetValue(instrumentId, out var grant) && Living(grant.RecipientId) ? grant : null;

    public IReadOnlyList<ImperialEdict> GetActiveGrants() =>
        grants.Values.Where(g => Living(g.RecipientId)).OrderBy(g => g.InstrumentId).ToArray();

    internal ImperialEdict? AppointmentAt(EntityId stopId)
    {
        var slot = instruments.Values.SingleOrDefault(i => i.StopId == stopId);
        return slot is null ? null : grants.GetValueOrDefault(slot.InstrumentId);
    }

    internal void ValidateCrisisAppointment(EntityId stop, EntityId organizer, CampaignDate date, CrisisContest contest) =>
        ValidateAppointmentEvidence(stop, organizer, date, contest.ImperialClaimId, contest.Appointment);

    internal void ValidateAppointmentEvidence(EntityId stop, EntityId organizer, CampaignDate date,
        EntityId? claimId, ImperialEdict? prior)
    {
        var latest = AppointmentAt(stop);
        if (prior is null)
        {
            Require(claimId is null && (latest?.RecipientId != organizer
                || latest.ClosedOn!.Value.CompareTo(date) >= 0), "Missing or unsupported imperial backing.");
            return;
        }

        Require(Institution is not null && latest is not null && prior.Status == EdictStatus.Accepted
            && prior.InstrumentId == latest.InstrumentId && prior.RecipientId == organizer,
            "There is no corresponding territorial appointment.");
        ValidateDocument(Institution, prior, closed: true);
        Require(prior.ClosedOn!.Value.CompareTo(date) <= 0
            && claimId == ImperialSystem.ClaimId(prior.IssuedOn, prior.IssueCommandId)
            && (latest == prior || (!Living(organizer) && prior.ClosedRevision < latest.IssueRevision
                && latest.IssuedOn.CompareTo(date) >= 0 && latest.RecipientId != organizer)),
            "The appointment cannot support a claim at the time of the crisis.");
    }

    public TerritorialClaim? GetClaim(EntityId stopId)
    {
        var slot = instruments.Values.SingleOrDefault(i => i.StopId == stopId);
        if (slot is null || GetGrant(slot.InstrumentId) is not { } grant) return null;
        return new(ImperialSystem.Version, ImperialSystem.ClaimId(grant.IssuedOn, grant.IssueCommandId),
            stopId, grant.RecipientId, grant.DocumentId, grant.ClosedOn!.Value);
    }

    private CourtState Court(ImperialInstitution state) => courts.GetCourt(state.HostCourtId)
        ?? throw new SimulationValidationException("Imperial host court is missing.");

    private EntityId Ruler(ImperialInstitution state) =>
        politics.GetFaction(Court(state).Definition.FactionId)!.LeaderCharacterId;

    private bool Living(EntityId id) => characters.TryGetCharacterProfile(id, out var profile)
        && profile.Condition.VitalStatus == CharacterVitalStatus.Alive;

    private bool Capable(EntityId id) => characters.TryGetCharacterProfile(id, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false };

    private bool Free(EntityId id) => characters.TryGetCharacterProfile(id, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free };

    private bool SeatHeld(ImperialInstitution state) =>
        geography.ControllerAt(state.SeatStopId) == Court(state).Definition.FactionId;

    private bool ControlsEmperor(ImperialInstitution state, EntityId actor) =>
        actor == Ruler(state) && Free(actor) && Capable(state.EmperorId)
        && characters.TryGetCharacterProfile(state.EmperorId, out var emperor)
        && emperor.Condition.CustodyStatus != CharacterCustodyStatus.Free && emperor.Condition.CustodianId == actor;

    private bool HasAuthority(ImperialInstitution state, EntityId actor) =>
        !state.SealContested && state.SealKeeperId == actor && SeatHeld(state)
        && (actor == state.EmperorId ? Free(actor) : ControlsEmperor(state, actor));

    private EdictDispute? Invalidity(ImperialInstitution state, ImperialEdict document)
    {
        if (!Capable(state.EmperorId)) return EdictDispute.EmperorUnavailable;
        if (state.SealContested || document.SealGeneration != state.SealGeneration) return EdictDispute.SealContested;
        if (!SeatHeld(state)) return EdictDispute.SeatLost;
        if (!HasAuthority(state, document.IssuerId)) return EdictDispute.AuthorityLost;
        var witness = Court(state).HeldBy(document.WitnessId);
        if (!Free(document.WitnessId) || witness?.OfficeId != document.WitnessOfficeId
            || witness.AppointmentRevision != document.WitnessTenureRevision
            || witness.AppointmentCommandId != document.WitnessAppointmentId || witness.AppointedOn != document.WitnessAppointedOn)
        {
            return EdictDispute.WitnessUnavailable;
        }
        if (document.DeliveredOn is null && !Free(document.CourierId)) return EdictDispute.CourierUnavailable;
        if (!Free(document.RecipientId)) return EdictDispute.RecipientUnavailable;
        return null;
    }

    // The Systems phase follows character, custody, court and map commands. A dead
    // courier or witness cannot strand a document or force someone else to sign it.
    internal IEnumerable<CampaignCommand> PlanAudits(CampaignDate date, ResolutionPhase phase)
    {
        if (Institution is { Pending: { } doc } state && Invalidity(state, doc) is { } reason)
        {
            yield return CampaignCommand.Create(ImperialSystem.AuditCommandId(date, doc.DocumentId, phase),
                ImperialSystem.AuditActorId, date, new ImperialCommandPayload(ImperialAction.Audit, state.Revision,
                    DocumentId: doc.DocumentId, AuditReason: reason), phase);
        }
    }

    internal ImperialResolvedEventPayload Plan(EntityId actor, ImperialCommandPayload request,
        EntityId commandId, CampaignDate date, ResolutionPhase phase = ResolutionPhase.Commands)
    {
        var state = Institution ?? throw new SimulationValidationException("There is no imperial institution.");
        ValidateRequest(state, actor, request);
        var pending = state.Pending;
        bool emperor = actor == state.EmperorId;
        switch (request.Action)
        {
            case ImperialAction.SeizeSeal:
                Require(ControlsEmperor(state, actor) && SeatHeld(state), "The host lacks custody or the imperial seat.");
                break;
            case ImperialAction.ContestSeal:
                Require(emperor ? Capable(actor) : Free(actor) && Court(state).HeldBy(actor) is not null,
                    "Only the emperor or a sitting officer can contest the seal.");
                break;
            case ImperialAction.RecoverSeal:
                Require(Free(actor) && SeatHeld(state), "The emperor must be free and have court access.");
                break;
            case ImperialAction.Issue:
                Require(HasAuthority(state, actor) && Free(request.WitnessId!.Value)
                    && Free(request.CourierId!.Value) && Free(request.RecipientId!.Value),
                    "The issuer or a participant is unavailable.");
                Require(GetGrant(request.InstrumentId!.Value) is null, "A living incumbent holds this grant.");
                break;
            case ImperialAction.Audit:
                Require(pending is not null && Invalidity(state, pending) == request.AuditReason,
                    "No matching ground for an imperial dispute.");
                break;
            default:
                Require(pending is not null && Invalidity(state, pending) is null, "The edict lost its authority.");
                break;
        }

        var witness = request.Action == ImperialAction.Issue ? Court(state).HeldBy(request.WitnessId!.Value) : null;
        if (request.Action == ImperialAction.Issue && witness is null)
        {
            throw new SimulationValidationException("An independent sitting officer must witness the edict.");
        }
        return Transition(state, actor, request, commandId, date,
            witness is null ? null : new WitnessAuthority(witness.OfficeId, witness.AppointmentCommandId, witness.AppointedOn, witness.AppointmentRevision),
            phase);
    }

    private sealed record WitnessAuthority(EntityId OfficeId, EntityId AppointmentCommandId, CampaignDate AppointedOn, long AppointmentRevision);

    private ImperialResolvedEventPayload Transition(ImperialInstitution state, EntityId actor,
        ImperialCommandPayload request, EntityId commandId, CampaignDate date, WitnessAuthority? witness, ResolutionPhase phase)
    {
        ValidateRequest(state, actor, request);
        ValidateSource(request, commandId, date, phase);
        Require(commandId.IsValid && date.IsValid && (state.ChangedOn is not CampaignDate previous
            || date.CompareTo(previous) >= 0) && state.Revision == request.ExpectedRevision,
            "Stale imperial decision or invalid source.");
        Require(!UsedSource(state, commandId, date), "Imperial command source is already retained.");

        var next = state with { Revision = state.Revision + 1, LastCommandId = commandId, ChangedOn = date };
        var doc = state.Pending;
        ImperialEdict? replaced = null;
        switch (request.Action)
        {
            case ImperialAction.SeizeSeal when !state.SealContested && state.SealKeeperId == state.EmperorId
                && state.Trust > 0 && doc is null:
                next = next with { SealKeeperId = actor, SealGeneration = state.SealGeneration + 1, Trust = state.Trust - 1 };
                break;
            case ImperialAction.ContestSeal when !state.SealContested:
                next = next with { SealContested = true, SealGeneration = state.SealGeneration + 1 };
                if (doc is not null) next = Close(next, doc, EdictStatus.Disputed, EdictDispute.SealContested);
                break;
            case ImperialAction.RecoverSeal when state.SealContested || state.SealKeeperId != state.EmperorId:
                next = next with { SealContested = false, SealKeeperId = state.EmperorId, SealGeneration = state.SealGeneration + 1 };
                if (doc is not null) next = Close(next, doc, EdictStatus.Disputed, EdictDispute.AuthorityLost);
                break;
            case ImperialAction.Issue when doc is null && !state.SealContested && actor == state.SealKeeperId:
                bool proxy = actor != state.EmperorId;
                Require(!proxy || (state.Trust > 0 && state.Credibility >= 2), "The controller has exhausted imperial confidence.");
                Require(witness is not null, "Missing witness tenure.");
                var issued = new ImperialEdict(ImperialSystem.Version, ImperialSystem.DocumentId(date, commandId),
                    commandId, date, next.Revision, actor, request.RecipientId!.Value, request.InstrumentId!.Value,
                    request.WitnessId!.Value, witness!.OfficeId, witness.AppointmentCommandId, witness.AppointedOn, witness.AppointmentRevision,
                    request.CourierId!.Value, state.SealId, state.SealGeneration, state.Credibility, state.Trust,
                    EdictStatus.AwaitingWitness, null, null, null, null, null, null, null);
                next = next with { Pending = issued, Trust = proxy ? state.Trust - 1 : state.Trust };
                break;
            case ImperialAction.Attest when doc?.Status == EdictStatus.AwaitingWitness && actor == doc.WitnessId:
                next = next with { Pending = doc with { Status = EdictStatus.Attested, AttestedOn = date } };
                break;
            case ImperialAction.RefuseWitness when doc?.Status == EdictStatus.AwaitingWitness && actor == doc.WitnessId:
                next = Close(next, doc, EdictStatus.Disputed, EdictDispute.WitnessRefused);
                break;
            case ImperialAction.Deliver when doc?.Status == EdictStatus.Attested && actor == doc.CourierId:
                var copy = doc with { PresentedSealId = request.PresentedSealId };
                next = request.PresentedSealId == doc.SealId
                    ? next with { Pending = copy with { Status = EdictStatus.Delivered, DeliveredOn = date } }
                    : Close(next, copy, EdictStatus.Disputed, EdictDispute.SealMismatch);
                break;
            case ImperialAction.Comply when doc?.Status == EdictStatus.Delivered && actor == doc.RecipientId:
                Require(GetGrant(doc.InstrumentId) is null, "A living incumbent already holds this grant.");
                replaced = grants.GetValueOrDefault(doc.InstrumentId);
                next = Close(next, doc, EdictStatus.Accepted, null);
                break;
            case ImperialAction.Refuse when doc?.Status == EdictStatus.Delivered && actor == doc.RecipientId:
                next = Close(next, doc, EdictStatus.Refused, null);
                break;
            case ImperialAction.Audit when doc is not null && actor == ImperialSystem.AuditActorId:
                next = Close(next, doc, EdictStatus.Disputed, request.AuditReason);
                break;
            default:
                throw new SimulationValidationException("Imperial action conflicts with the document stage or role.");
        }

        ValidateState(next, date);
        return new(actor, request, state, next, replaced);
    }

    private static ImperialInstitution Close(ImperialInstitution state, ImperialEdict doc, EdictStatus status, EdictDispute? reason)
    {
        bool accepted = status == EdictStatus.Accepted;
        return state with
        {
            Pending = null,
            LastClosed = doc with { Status = status, ClosedOn = state.ChangedOn,
                ClosingCommandId = state.LastCommandId, ClosedRevision = state.Revision, Dispute = reason },
            Trust = accepted && doc.IssuerId == state.EmperorId ? Math.Min(3, state.Trust + 1) : state.Trust,
            Credibility = Math.Clamp(state.Credibility + (accepted ? 1 : -1), 0, 3),
            AcceptedCount = state.AcceptedCount + (accepted ? 1 : 0),
            RefusedCount = state.RefusedCount + (status == EdictStatus.Refused ? 1 : 0),
            DisputedCount = state.DisputedCount + (status == EdictStatus.Disputed ? 1 : 0),
        };
    }

    internal EntityId[] AffectedIds(ImperialResolvedEventPayload payload)
    {
        var s = payload.Result;
        HashSet<EntityId> ids = [s.InstitutionId, s.EmperorId, s.HostCourtId, s.SeatStopId,
            s.SealId, s.SealKeeperId, payload.Before.SealKeeperId, payload.IssuingCharacterId];
        if ((payload.Before.Pending ?? s.Pending) is { } doc)
        {
            ids.UnionWith([doc.DocumentId, doc.InstrumentId, doc.RecipientId, doc.WitnessId,
                doc.WitnessOfficeId, doc.IssuerId, doc.CourierId]);
            if (instruments[doc.InstrumentId].StopId is EntityId stop)
            {
                ids.Add(stop);
                if (payload.Request.Action == ImperialAction.Comply)
                    ids.Add(ImperialSystem.ClaimId(doc.IssuedOn, doc.IssueCommandId));
            }
        }
        if (payload.PreviousGrant is { } replaced) ids.Add(replaced.RecipientId);
        return ids.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, ImperialResolvedEventPayload payload)
    {
        VerifyEnvelope(item, payload);
        if (Plan(payload.IssuingCharacterId, payload.Request, item.CausalId!.Value, item.ResolutionDate, item.Phase) != payload
            || !item.AffectedIds.SequenceEqual(AffectedIds(payload)))
        {
            throw new SimulationValidationException("Imperial event differs from its authoritative decision.");
        }
        if (payload.Request.Action == ImperialAction.Comply)
        {
            var grant = payload.Result.LastClosed!;
            grants[grant.InstrumentId] = grant;
        }
        Institution = payload.Result;
    }
}
