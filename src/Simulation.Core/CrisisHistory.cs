using static Simulation.Core.CrisisAction;

namespace Simulation.Core;

public sealed partial class CrisisWorldState
{
    private readonly record struct OrderKey(CampaignDate Date, ResolutionPhase Phase, int Priority, EntityId Id);

    private static OrderKey Key(CrisisDecision d) => new(d.Date,
        d.Request.Action == Review ? ResolutionPhase.CrisisReview : ResolutionPhase.Commands, d.Priority,
        CrisisSystem.EventId(d.Date, d.CommandId));

    private static OrderKey Key(CrisisSeatChange change) => new(change.Date, change.Phase, change.Priority, change.EventId);

    private static int Compare(OrderKey a, OrderKey b)
    {
        int difference = a.Date.CompareTo(b.Date);
        if (difference == 0) difference = a.Phase.CompareTo(b.Phase);
        if (difference == 0) difference = a.Priority.CompareTo(b.Priority);
        return difference == 0 ? a.Id.CompareTo(b.Id) : difference;
    }

    private static bool Before(CrisisSeatChange change, CrisisDecision d)
    {
        Require(change is not null && change.Date.IsValid && d.CommandId.IsValid, "Invalid crisis source.");
        return Compare(Key(change), Key(d)) < 0;
    }

    // A later ordinary SP-03 control event may legitimately supersede the political transfer.
    internal void TrackSeat(CampaignEvent item, ControlChangedEventPayload control)
    {
        if (!seats.TryGetValue(control.StopId, out var seat)) return;
        Require(control.PreviousControllerId == seat.ControllerId && seat.ControllerId == geography.ControllerAt(control.StopId)
            && control.Claims is not null && control.Claims.All(c => c is not null && Enum.IsDefined(c.Strength))
            && geography.ValidateControlChange(new(control.StopId, control.ControllerId, control.LegalAppointeeId,
                control.LocalAcceptance, control.Claims, control.Occupied)).IsValid, "Invalid transfer of a contested seat.");
        if (control.ControllerId == control.PreviousControllerId) return;
        RestoreChange(new(control.StopId, item.EventId, item.ResolutionDate, item.Phase, item.Priority,
            control.PreviousControllerId, control.ControllerId), item.ResolutionDate);
    }

    private void RestoreChange(CrisisSeatChange change, CampaignDate date)
    {
        Require(change is not null && change.EventId.IsValid && change.Date.IsValid && change.Date.CompareTo(date) <= 0
            && Enum.IsDefined(change.Phase) && change.Phase <= ResolutionPhase.EndOfDay
            && change.ControllerId != change.PreviousControllerId && change.ControllerId is not { IsValid: false }
            && seats.TryGetValue(change.StopId, out var previous) && previous.ControllerId == change.PreviousControllerId
            && Compare(Key(previous), Key(change)) < 0 && (changes.Count == 0 || Compare(Key(changes[^1]), Key(change)) < 0),
            "Contradictory control history at a contested seat.");
        changes.Add(change);
        seats[change.StopId] = change;
    }

    private static void VerifyEnvelope(CampaignEvent item, CrisisResolvedEventPayload payload)
    {
        var d = payload.Decision;
        Require(d is { Request: not null } && d.Date.IsValid && d.CommandId.IsValid
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == d.CommandId
            && item.AffectedIds is not null && new OrderKey(item.ResolutionDate, item.Phase, item.Priority, item.EventId) == Key(d),
            "Invalid crisis event identity.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not CrisisCommandPayload request
                || order.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            Require(order.ContractVersion == ContractVersions.CampaignCommand
                && order.Validation is { IsValid: true, Issues.Count: 0 }
                && order.Phase == (request.Action == Review ? ResolutionPhase.CrisisReview : ResolutionPhase.Commands),
                "Invalid retained crisis order.");
            ValidateRequest(order.CommandId, order.IssuingActor, order.IssuedDate, request);
            Require(retained.TryAdd(CrisisSystem.EventId(order.IssuedDate, order.CommandId), order),
                "Repeated political decision.");
        }
        if (retained.Count == 0 && decisions.Count == 0
            && !envelope.DiagnosticEvents.Any(e => e.Payload is CrisisResolvedEventPayload)) return;

        foreach (var p in envelope.Snapshot.PendingCommands)
        {
            if (retained.Remove(CrisisSystem.EventId(p.IssuedDate, p.CommandId), out var order))
                Require(p.Priority == order.Priority && p.Phase == order.Phase && p.IssuingActor == order.IssuingActor
                    && Equals(order.Payload, p.Payload), "Pending crisis order differs from the submitted decision.");
        }
        var transfers = changes.ToLookup(change => change.EventId);
        var courtEvidence = decisions.Where(e => e.Decision.Request.Action is Organize or Launch || e.Decision.ReversionRevision.HasValue)
            .ToLookup(e => e.Result.Network.CourtId);
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var key = new OrderKey(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (transfers.Contains(item.EventId))
            {
                Require(transfers[item.EventId].Any(transfer => Key(transfer) == key && (item.Payload switch
                {
                    ControlChangedEventPayload control => transfer.StopId == control.StopId
                        && transfer.PreviousControllerId == control.PreviousControllerId && transfer.ControllerId == control.ControllerId,
                    WarResolvedEventPayload { Transfer: { } effect } => transfer.StopId == effect.StopId
                        && transfer.PreviousControllerId == effect.PreviousControllerId && transfer.ControllerId == effect.ControllerId,
                    _ => false,
                })),
                    "A retained control event disagrees with the contested seat transfer.");
            }
            if (item.Payload is CourtDecidedEventPayload court)
            {
                foreach (var step in courtEvidence[court.Request.CourtId])
                {
                    long atDecision = step.Decision.ReversionRevision ?? step.Decision.Contest?.CourtRevision ?? step.Result.Network.CourtRevision;
                    Require((court.Result.Revision <= atDecision) == (Compare(key, Key(step.Decision)) < 0),
                        "Retained court events contradict the order of political decisions.");
                }
            }
            retained.Remove(item.EventId, out var order);
            if (order is not null)
                Require(order.CommandId == item.CausalId && order.IssuedDate == item.ResolutionDate && order.Phase == item.Phase
                    && order.Priority == item.Priority && item.Payload is CrisisResolvedEventPayload or CommandCancelledEventPayload,
                    "Crisis diagnostics disagree with a retained order.");
            if (item.Payload is not CrisisResolvedEventPayload payload)
            {
                Require(!events.ContainsKey(item.EventId), "A recorded political outcome cannot be cancelled.");
                continue;
            }
            VerifyEnvelope(item, payload);
            Require(seen.Add(item.EventId) && events.GetValueOrDefault(item.EventId) == payload
                && item.AffectedIds.SequenceEqual(AffectedIds(payload))
                && (order is null || order.IssuingActor == payload.Decision.ActorId && Equals(order.Payload, payload.Decision.Request)),
                "Retained crisis outcome differs from the authoritative decision.");
        }
        Require(!retained.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing evidence for a political decision.");
    }
}
