using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class ImperialWorldState
{
    private static void Require([DoesNotReturnIf(false)] bool valid, string reason)
    {
        if (!valid) throw new SimulationValidationException(reason);
    }

    private static bool Named(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    private bool ValidSlot(ImperialInstrument slot) => slot.Kind switch
    {
        ImperialGrantKind.NobleTitle => slot.StopId is null && Named(slot.InstrumentId, "title:"),
        ImperialGrantKind.CivilOffice => slot.StopId is null && Named(slot.InstrumentId, "imperial_office:"),
        ImperialGrantKind.MilitaryHonor => slot.StopId is null && Named(slot.InstrumentId, "military_honor:"),
        ImperialGrantKind.TerritorialAppointment => Named(slot.InstrumentId, "appointment:")
            && slot.StopId is EntityId stop && geography.Graph.TryGetStop(stop, out _),
        _ => false,
    };

    private void ValidateDefinition(ImperialInstitution s)
    {
        Require(s.ContractVersion == ImperialSystem.Version && Named(s.InstitutionId, "institution:")
            && Named(s.SealId, "seal:") && geography.Graph.TryGetStop(s.SeatStopId, out _)
            && characters.TryGetCharacterProfile(s.EmperorId, out _) && Ruler(s) != s.EmperorId,
            "Missing emperor, seat, seal or independent host ruler.");
    }

    private void ValidateParticipants(ImperialInstitution s, EntityId issuer, EntityId target, EntityId witness, EntityId courier)
    {
        var host = Court(s).Definition.FactionId;
        Require((issuer == s.EmperorId || issuer == Ruler(s))
            && target != s.EmperorId && target != issuer && characters.TryGetCharacterProfile(target, out _)
            && witness != target && courier != target && witness != courier
            && witness != s.EmperorId && courier != s.EmperorId && witness != Ruler(s) && courier != Ruler(s)
            && politics.RecordedMembership(witness)?.FactionId == host
            && politics.RecordedMembership(courier)?.FactionId == host,
            "An edict requires independent issuer, witness, messenger and recipient roles.");
    }

    private void ValidateRequest(ImperialInstitution s, EntityId actor, ImperialCommandPayload request)
    {
        Require(request is not null && Enum.IsDefined(request.Action)
            && request.ExpectedRevision is >= 0 and < long.MaxValue, "Invalid imperial request.");
        var action = request.Action;
        bool issue = action == ImperialAction.Issue;
        bool follow = action is ImperialAction.Attest or ImperialAction.RefuseWitness or ImperialAction.Deliver
            or ImperialAction.Comply or ImperialAction.Refuse or ImperialAction.Audit;
        Require(issue == request.InstrumentId.HasValue && issue == request.RecipientId.HasValue
            && issue == request.WitnessId.HasValue && issue == request.CourierId.HasValue
            && follow == request.DocumentId.HasValue
            && (request.DocumentId is not EntityId document || Named(document, "edict:"))
            && (action == ImperialAction.Deliver) == request.PresentedSealId.HasValue
            && (request.PresentedSealId is not EntityId impression || Named(impression, "seal:"))
            && (action == ImperialAction.Audit) == request.AuditReason.HasValue,
            "Unexpected terms for this imperial action.");

        if (issue)
        {
            Require(instruments.ContainsKey(request.InstrumentId!.Value), "Unknown imperial grant.");
            ValidateParticipants(s, actor, request.RecipientId!.Value, request.WitnessId!.Value, request.CourierId!.Value);
        }
        else if (action == ImperialAction.Audit)
        {
            Require(actor == ImperialSystem.AuditActorId && request.AuditReason is
                EdictDispute.EmperorUnavailable or EdictDispute.AuthorityLost or EdictDispute.SeatLost
                or EdictDispute.WitnessUnavailable or EdictDispute.CourierUnavailable or EdictDispute.RecipientUnavailable,
                "Invalid automatic dispute request.");
        }
        else
        {
            Require(characters.TryGetCharacterProfile(actor, out _), "Unknown imperial participant.");
            if (action == ImperialAction.SeizeSeal) Require(actor == Ruler(s), "Only the host ruler may take custody of the seal.");
            if (action == ImperialAction.RecoverSeal) Require(actor == s.EmperorId, "Only the emperor may restore the seal.");
            if (action == ImperialAction.ContestSeal)
            {
                Require(actor == s.EmperorId || (actor != Ruler(s)
                    && politics.RecordedMembership(actor)?.FactionId == Court(s).Definition.FactionId),
                    "An outsider cannot challenge the seal.");
            }
        }
        if (follow)
        {
            int steps = action switch
            {
                ImperialAction.Comply or ImperialAction.Refuse => 3,
                ImperialAction.Deliver => 2,
                _ => 1,
            };
            Require(request.ExpectedRevision >= steps, "Unreachable imperial decision revision.");
            if (request.ExpectedRevision == s.Revision)
            {
                Require(s.Pending?.DocumentId == request.DocumentId && s.Pending is not null,
                    "This is not the active edict.");
            }
        }
    }

    private static void ValidateSource(ImperialCommandPayload request, EntityId commandId,
        CampaignDate date, ResolutionPhase phase) =>
        Require(request.Action == ImperialAction.Audit
                ? commandId == ImperialSystem.AuditCommandId(date, request.DocumentId!.Value, phase)
                : phase == ResolutionPhase.Commands && !Named(commandId, "command:imperial_review/"),
            "Imperial review identities are reserved for automatic disputes.");

    internal void ValidatePending(CampaignCommand command, ImperialCommandPayload request)
    {
        var state = Institution;
        Require(state is not null && command.Phase == ResolutionPhase.Commands && request.Action != ImperialAction.Audit
            && command.Validation is { IsValid: true, Issues.Count: 0 } && request.ExpectedRevision <= state.Revision,
            "Invalid pending imperial action.");
        ValidateRequest(state, command.IssuingActor, request);
        ValidateSource(request, command.CommandId, command.IssuedDate, command.Phase);
        if (state.Revision != request.ExpectedRevision) return;

        // Current conditions may already invalidate a queued decision. Preserve it for
        // ordinary cancellation, while requiring the originally named role and stage.
        var doc = state.Pending;
        EntityId actor = command.IssuingActor;
        Require(request.Action switch
        {
            ImperialAction.Issue => doc is null && !state.SealContested && state.SealKeeperId == actor,
            ImperialAction.SeizeSeal => doc is null && !state.SealContested && state.SealKeeperId == state.EmperorId,
            ImperialAction.RecoverSeal => state.SealContested || state.SealKeeperId != state.EmperorId,
            ImperialAction.ContestSeal => !state.SealContested,
            ImperialAction.Attest or ImperialAction.RefuseWitness =>
                doc?.Status == EdictStatus.AwaitingWitness && doc.WitnessId == actor,
            ImperialAction.Deliver => doc?.Status == EdictStatus.Attested && doc.CourierId == actor,
            ImperialAction.Comply or ImperialAction.Refuse => doc?.Status == EdictStatus.Delivered && doc.RecipientId == actor,
            _ => false,
        }, "Pending imperial action has the wrong stage or actor.");
    }

    private bool UsedSource(ImperialInstitution state, EntityId command, CampaignDate date)
    {
        bool Retained(ImperialEdict? d) => d is not null && ((d.IssueCommandId == command && d.IssuedOn == date)
            || (d.ClosingCommandId == command && d.ClosedOn == date));
        return (state.LastCommandId == command && state.ChangedOn == date)
            || Retained(state.Pending) || Retained(state.LastClosed) || grants.Values.Any(Retained);
    }

    private void ValidateDocument(ImperialInstitution s, ImperialEdict doc, bool closed)
    {
        Require(doc.ContractVersion == ImperialSystem.Version && instruments.ContainsKey(doc.InstrumentId)
            && doc.IssuedOn.IsValid && doc.IssueCommandId.IsValid && doc.IssueRevision > 0
            && doc.DocumentId == ImperialSystem.DocumentId(doc.IssuedOn, doc.IssueCommandId)
            && doc.CredibilityAtIssue is >= 0 and <= 3 && doc.TrustAtIssue is >= 0 and <= 3
            && (doc.IssueRevision - doc.SealGeneration > 1 || doc.CredibilityAtIssue == 3)
            && (doc.SealGeneration != 0 || doc.TrustAtIssue == 3)
            && doc.SealId == s.SealId && doc.SealGeneration >= 0 && doc.SealGeneration <= s.SealGeneration
            && doc.IssueRevision > doc.SealGeneration && doc.IssueRevision <= s.Revision
            && Enum.IsDefined(doc.Status), "Invalid imperial document identity, date or instrument.");
        ValidateParticipants(s, doc.IssuerId, doc.RecipientId, doc.WitnessId, doc.CourierId);
        var host = Court(s);
        Require((doc.WitnessOfficeId == host.Definition.FirstOfficeId || doc.WitnessOfficeId == host.Definition.SecondOfficeId)
            && doc.WitnessTenureRevision >= 2 && doc.WitnessTenureRevision <= host.Revision
            && doc.WitnessAppointmentId.IsValid && doc.WitnessAppointedOn.IsValid
            && doc.WitnessAppointedOn.CompareTo(doc.IssuedOn) <= 0, "Invalid court witness tenure.");
        bool first = doc.WitnessOfficeId == host.Definition.FirstOfficeId;
        var seat = first ? host.First : host.Second;
        var other = first ? host.Second : host.First;
        Require(other is null || (other.AppointmentRevision != doc.WitnessTenureRevision
            && (other.AppointmentCommandId != doc.WitnessAppointmentId || other.AppointedOn != doc.WitnessAppointedOn)), "Witness evidence belongs to another office.");
        if (seat?.AppointmentRevision == doc.WitnessTenureRevision)
        {
            Require(seat.HolderId == doc.WitnessId && seat.AppointmentCommandId == doc.WitnessAppointmentId
                && seat.AppointedOn == doc.WitnessAppointedOn, "The document contradicts the retained appointment.");
        }
        else
        {
            // Removal, a new nomination and acceptance require three separate decisions.
            Require(seat is null ? host.Revision > doc.WitnessTenureRevision
                : seat.AppointmentRevision - doc.WitnessTenureRevision >= 3
                    && seat.AppointedOn.CompareTo(doc.WitnessAppointedOn) >= 0
                    && (seat.AppointmentCommandId != doc.WitnessAppointmentId || seat.AppointedOn != doc.WitnessAppointedOn),
                "The recorded witness tenure could not precede the current one.");
        }
        Require(doc.IssuerId == s.EmperorId || (doc.CredibilityAtIssue >= 2 && doc.TrustAtIssue is 1 or 2 && doc.SealGeneration > 0),
            "A controller cannot issue this document.");

        bool attested = doc.AttestedOn.HasValue;
        bool delivered = doc.DeliveredOn.HasValue;
        bool mismatch = doc.Dispute == EdictDispute.SealMismatch;
        var last = doc.IssuedOn;
        if (doc.AttestedOn is CampaignDate witnessDate)
        {
            Require(witnessDate.IsValid && witnessDate.CompareTo(last) >= 0, "Witness predates issue.");
            last = witnessDate;
        }
        if (doc.DeliveredOn is CampaignDate delivery)
        {
            Require(attested && delivery.IsValid && delivery.CompareTo(last) >= 0 && doc.PresentedSealId == doc.SealId,
                "Delivery lacks a valid witness, date or seal.");
            last = delivery;
        }
        if (mismatch)
        {
            Require(attested && !delivered && doc.PresentedSealId is EntityId presented && Named(presented, "seal:")
                && presented != doc.SealId, "Seal dispute lacks the conflicting impression.");
        }
        else
        {
            Require(delivered == doc.PresentedSealId.HasValue, "Unexplained seal impression.");
        }

        int steps = (attested ? 1 : 0) + (delivered ? 1 : 0);
        if (closed)
        {
            Require(doc.ClosedOn is { IsValid: true } end && end.CompareTo(last) >= 0
                && end.CompareTo(s.ChangedOn!.Value) <= 0 && doc.ClosingCommandId is { IsValid: true }
                && doc.ClosedRevision <= s.Revision && doc.ClosedRevision - doc.IssueRevision == steps + 1,
                "Invalid closing evidence.");
            Require(doc.Status switch
            {
                EdictStatus.Accepted or EdictStatus.Refused => delivered && doc.Dispute is null,
                EdictStatus.Disputed => doc.Dispute is EdictDispute reason && Enum.IsDefined(reason)
                    && (reason != EdictDispute.WitnessRefused || !attested)
                    && (reason != EdictDispute.CourierUnavailable || !delivered),
                _ => false,
            }, "Inconsistent edict outcome.");
            if (doc.ClosedRevision == s.Revision)
            {
                Require(doc.ClosingCommandId == s.LastCommandId && doc.ClosedOn == s.ChangedOn,
                    "Latest edict does not match its closing source.");
            }
        }
        else
        {
            Require(doc.Status == (delivered ? EdictStatus.Delivered : attested ? EdictStatus.Attested : EdictStatus.AwaitingWitness)
                && doc.Dispute is null && doc.ClosedOn is null && doc.ClosedRevision is null && doc.ClosingCommandId is null
                && s.SealGeneration == doc.SealGeneration && !s.SealContested && doc.IssuerId == s.SealKeeperId
                && s.Revision - doc.IssueRevision == steps && s.ChangedOn == last && doc.CredibilityAtIssue == s.Credibility
                && s.Trust == doc.TrustAtIssue - (doc.IssuerId == s.EmperorId ? 0 : 1)
                && (steps != 0 || s.LastCommandId == doc.IssueCommandId), "Invalid pending edict evidence.");
        }
    }

    private void ValidateState(ImperialInstitution s, CampaignDate asOf)
    {
        Require(s.Revision >= 0 && s.SealGeneration >= 0 && s.SealGeneration <= s.Revision
            && s.Trust is >= 0 and <= 3 && s.Credibility is >= 0 and <= 3
            && (s.SealKeeperId == s.EmperorId || s.SealKeeperId == Ruler(s))
            && (s.SealGeneration != 0 || (!s.SealContested && s.SealKeeperId == s.EmperorId))
            && s.AcceptedCount >= 0 && s.RefusedCount >= 0 && s.DisputedCount >= 0,
            "Invalid institutional counters, seal or authority.");
        Require((s.SealGeneration != 0 || s.Trust == 3)
            && (s.SealKeeperId == s.EmperorId || s.Trust <= 2), "Unreachable imperial trust.");
        if (s.Revision == 0)
        {
            Require(s == ImperialInstitution.Create(s.InstitutionId, s.EmperorId, s.HostCourtId, s.SeatStopId, s.SealId),
                "A new imperial institution must start with the emperor and an uncontested seal.");
            return;
        }
        Require(s.ChangedOn is { IsValid: true } changed && changed.CompareTo(asOf) <= 0
            && s.LastCommandId is { IsValid: true }, "Imperial decision lacks a dated source.");
        Require(s.AcceptedCount <= s.Revision / 4 && s.RefusedCount <= s.Revision / 4
            && s.DisputedCount <= s.Revision / 2
            && s.AcceptedCount + s.RefusedCount <= (s.Revision - s.DisputedCount * 2) / 4,
            "Impossible imperial decision counts.");
        if (s.LastClosed is { } closed)
        {
            ValidateDocument(s, closed, closed: true);
            // With only one pending document, intervening decisions can only change
            // the seal. Contest or recovery may also close the document in that step.
            long gap = (s.Pending is { } open ? open.IssueRevision - 1 : s.Revision) - closed.ClosedRevision!.Value;
            long duringClosure = s.SealGeneration - closed.SealGeneration - gap;
            Require(gap >= 0 && (closed.Dispute switch
            {
                EdictDispute.SealContested => duringClosure == 1,
                EdictDispute.AuthorityLost => duringClosure is 0 or 1,
                _ => duringClosure == 0,
            }), "Unexplained imperial decisions after the last closed document.");
            if (gap == 0)
            {
                bool contested = closed.Dispute == EdictDispute.SealContested;
                bool recovered = duringClosure == 1 && closed.Dispute == EdictDispute.AuthorityLost;
                Require(s.SealContested == contested && s.SealKeeperId == (recovered ? s.EmperorId : closed.IssuerId),
                    "The seal cannot change without an intervening imperial decision.");
            }
            Require(s.Credibility == Math.Clamp(closed.CredibilityAtIssue
                + (closed.Status == EdictStatus.Accepted ? 1 : -1), 0, 3), "Inconsistent credibility after closure.");
            if (closed.SealGeneration == s.SealGeneration)
            {
                int remaining = closed.IssuerId == s.EmperorId
                    ? Math.Min(3, closed.TrustAtIssue + (closed.Status == EdictStatus.Accepted ? 1 : 0))
                    : closed.TrustAtIssue - 1;
                Require(closed.IssuerId == s.SealKeeperId && (s.Pending?.TrustAtIssue ?? s.Trust) == remaining,
                    "Imperial trust does not match the most recent decision.");
            }
            Require(closed.Status switch
            {
                EdictStatus.Accepted => s.AcceptedCount > 0,
                EdictStatus.Refused => s.RefusedCount > 0,
                _ => s.DisputedCount > 0,
            }, "Missing terminal document count.");
        }
        else
        {
            Require(s.AcceptedCount == 0 && s.RefusedCount == 0 && s.DisputedCount == 0 && s.Credibility == 3
                && (s.Pending is null ? s.Revision == s.SealGeneration : s.Pending.IssueRevision == s.SealGeneration + 1),
                "Missing latest terminal document.");
        }
        if (s.Pending is { } pending)
        {
            ValidateDocument(s, pending, closed: false);
            Require(s.LastClosed is null || (pending.IssueRevision > s.LastClosed.ClosedRevision
                && pending.IssuedOn.CompareTo(s.LastClosed.ClosedOn!.Value) >= 0
                && pending.DocumentId != s.LastClosed.DocumentId), "Overlapping imperial documents.");
        }
    }

    private void ValidateRegister(ImperialInstitution s, CampaignDate asOf)
    {
        ValidateState(s, asOf);
        Require(grants.Count <= s.AcceptedCount && (s.AcceptedCount == 0 || grants.Count > 0),
            "Grant count disagrees with the register.");
        var sources = new HashSet<(CampaignDate, EntityId)>();
        long lastRevision = 0;
        CampaignDate? priorEnd = null;
        void Track(ImperialEdict edict)
        {
            Require(edict.IssueRevision > lastRevision && (priorEnd is null || edict.IssuedOn.CompareTo(priorEnd.Value) >= 0)
                && sources.Add((edict.IssuedOn, edict.IssueCommandId)), "Overlapping or duplicate imperial issue.");
            if (edict.ClosedRevision is long end)
            {
                Require(sources.Add((edict.ClosedOn!.Value, edict.ClosingCommandId!.Value)),
                    "Duplicate imperial decision source.");
                lastRevision = end;
                priorEnd = edict.ClosedOn;
            }
        }

        foreach (var grant in grants.Values.OrderBy(g => g.IssueRevision))
        {
            ValidateDocument(s, grant, closed: true);
            Track(grant);
            Require(s.LastClosed is not null
                && grant.ClosedRevision <= s.LastClosed.ClosedRevision
                && (grant.ClosedRevision != s.LastClosed.ClosedRevision || grant == s.LastClosed),
                "A grant conflicts with retained imperial history.");
        }
        if (s.LastClosed is { Status: EdictStatus.Accepted } last)
        {
            Require(grants.GetValueOrDefault(last.InstrumentId) == last, "Latest accepted grant is missing.");
        }
        else if (s.LastClosed is { } terminal)
        {
            Track(terminal);
        }
        if (s.Pending is { } pending)
        {
            Track(pending);
            Require(GetGrant(pending.InstrumentId) is null, "An edict cannot displace a living incumbent.");
        }
    }

    private static void VerifyEnvelope(CampaignEvent item, ImperialResolvedEventPayload payload)
    {
        bool review = payload.Request?.Action == ImperialAction.Audit;
        Require(item.ContractVersion == ContractVersions.CampaignEvent && payload.Request is not null
            && item.CausalId is EntityId command && item.EventId == ImperialSystem.EventId(item.ResolutionDate, command)
            && (review ? item.Phase is ResolutionPhase.Systems or ResolutionPhase.ImperialReview
                : item.Phase == ResolutionPhase.Commands)
            && (!review || item.Priority == 0) && item.AffectedIds is not null,
            "Invalid imperial event identity, phase or source.");
    }
}
