namespace Simulation.Core;

public sealed partial class ImperialWorldState
{
    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        var orders = new Dictionary<EntityId, CampaignCommand>();
        foreach (var command in envelope.DiagnosticCommands)
        {
            if (command.Payload is not ImperialCommandPayload request
                || command.Validation is { IsValid: false, Issues.Count: > 0 })
            {
                continue;
            }

            Require(Institution is not null && command.Validation is { IsValid: true, Issues.Count: 0 }
                && command.ContractVersion == ContractVersions.CampaignCommand
                && (request.Action == ImperialAction.Audit
                    ? command.Phase is ResolutionPhase.Systems or ResolutionPhase.ImperialReview
                    : command.Phase == ResolutionPhase.Commands)
                && orders.TryAdd(ImperialSystem.EventId(command.IssuedDate, command.CommandId), command),
                "Invalid imperial order diagnostics.");
            ValidateRequest(Institution, command.IssuingActor, request);
            ValidateSource(request, command.CommandId, command.IssuedDate, command.Phase);
        }

        if (orders.Count == 0 && !envelope.DiagnosticEvents.Any(item => item.Payload is ImperialResolvedEventPayload))
        {
            return;
        }

        foreach (var pending in envelope.Snapshot.PendingCommands)
        {
            if (orders.Remove(ImperialSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
            {
                Require(pending.IssuingActor == order.IssuingActor && pending.Priority == order.Priority
                    && pending.Phase == order.Phase && Equals(pending.Payload, order.Payload),
                    "Pending imperial order differs from its retained command.");
            }
        }

        // The evidence window can start mid-document. Walk only the retained suffix,
        // without using a later release, vacancy or death to change a historical decision.
        var cursor = new ImperialWorldState(CaptureSnapshot(), politics, courts, characters, geography,
            envelope.Snapshot.Calendar.Date);
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents.Reverse())
        {
            orders.Remove(item.EventId, out var order);
            if (order is not null)
            {
                Require(order.IssuedDate == item.ResolutionDate && order.CommandId == item.CausalId
                    && order.Phase == item.Phase && order.Priority == item.Priority
                    && item.Payload is ImperialResolvedEventPayload or CommandCancelledEventPayload,
                    "Inconsistent imperial command and event.");
            }

            if (item.Payload is not ImperialResolvedEventPayload payload) continue;
            VerifyEnvelope(item, payload);
            Require(seen.Add(item.EventId) && cursor.Institution is not null && cursor.Institution == payload.Result
                && payload.Before is not null && (order is null || (order.IssuingActor == payload.IssuingCharacterId
                    && Equals(order.Payload, payload.Request))), "Imperial event disagrees with the register.");
            cursor.Rewind(item, payload);
        }

        Require(!orders.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
                || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit),
            "Imperial order lacks pending or resolved evidence.");
    }

    private void Rewind(CampaignEvent item, ImperialResolvedEventPayload payload)
    {
        var previous = payload.Before;
        ValidateDefinition(previous);
        if (payload.Request.Action == ImperialAction.Comply)
        {
            var award = payload.Result.LastClosed;
            Require(award is { Status: EdictStatus.Accepted } && grants.Remove(award.InstrumentId, out var current)
                && current == award, "Retained grant does not match the edict.");
            if (payload.PreviousGrant is { } prior)
            {
                Require(prior.Status == EdictStatus.Accepted && prior.InstrumentId == award.InstrumentId
                    && !Living(prior.RecipientId), "An incumbent could not have been replaced.");
                grants.Add(prior.InstrumentId, prior);
            }
        }
        ValidateRegister(previous, item.ResolutionDate);
        WitnessAuthority? officer = null;
        if (payload.Request.Action == ImperialAction.Issue)
        {
            var issued = payload.Result.Pending;
            Require(issued is not null, "Missing issued document.");
            officer = new(issued.WitnessOfficeId, issued.WitnessAppointmentId, issued.WitnessAppointedOn, issued.WitnessTenureRevision);
        }

        var expected = Transition(previous, payload.IssuingCharacterId, payload.Request, item.CausalId!.Value,
            item.ResolutionDate, officer, item.Phase);
        Require(payload == expected && item.AffectedIds.SequenceEqual(AffectedIds(expected)),
            "Retained edict cannot be reproduced from its recorded evidence.");
        Institution = previous;
    }
}
