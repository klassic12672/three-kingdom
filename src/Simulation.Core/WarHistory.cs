namespace Simulation.Core;

public sealed partial class WarWorldState
{
    private static bool Earlier(WarSeatChange entry, WarDecision d)
    {
        Require(entry?.Change is { Date.IsValid: true }, "Invalid war objective transfer.");
        return WarMoment.Of(entry.Change).CompareTo(WarMoment.Of(d)) < 0;
    }

    // A chronological record of changes outside the war reducer is needed to distinguish
    // a lawful recapture from an inconsistent save, including after diagnostics roll over.
    internal void CheckControl(CampaignEvent item, ControlChangedEventPayload control)
    {
        if (!controllers.TryGetValue(control.StopId, out var owner)) return;
        Require(owner == control.PreviousControllerId && world.Geography.ControllerAt(control.StopId) == owner
            && control.ControllerId is not { IsValid: false } && control.Claims is not null
            && control.Claims.All(c => c is not null && Enum.IsDefined(c.Strength))
            && world.Geography.ValidateControlChange(new(control.StopId, control.ControllerId, control.LegalAppointeeId,
                control.LocalAcceptance, control.Claims, control.Occupied)).IsValid
            && item.Phase <= ResolutionPhase.EndOfDay, "Invalid transfer of a war objective.");
    }

    internal void RecordControl(CampaignEvent item, ControlChangedEventPayload control)
    {
        if (controllers.ContainsKey(control.StopId))
            Track(new(control.StopId, item.EventId, item.ResolutionDate, item.Phase, item.Priority,
                control.PreviousControllerId, control.ControllerId), item.ResolutionDate);
    }

    internal void RecordDefection(CampaignEvent item, CrisisResolvedEventPayload crisis)
    {
        var c = crisis.Result;
        if (c.Status is not (CrisisStatus.Revolt or CrisisStatus.Defected) || !controllers.ContainsKey(c.Garrison.StopId)) return;
        Track(new(c.Garrison.StopId, item.EventId, item.ResolutionDate, item.Phase, item.Priority,
            c.Garrison.FactionId, c.NewControllerId), item.ResolutionDate);
    }

    private void Track(CrisisSeatChange change, CampaignDate date)
    {
        var seat = world.Geography.WarSeat(change.StopId);
        RestoreChange(new(change, seat.LocalAcceptance, seat.Occupied, ReadOnly(seat.Claims)), date);
    }

    private void RestoreChange(WarSeatChange entry, CampaignDate date)
    {
        Require(entry is { Change: not null, PreviousClaims: not null } && entry.PreviousAcceptance is >= 0 and <= 1000
            && entry.PreviousClaims.All(c => c is not null && c.ClaimantId.IsValid && Enum.IsDefined(c.Strength)
                && !string.IsNullOrWhiteSpace(c.Basis)) && entry.PreviousClaims.Select(c => c.ClaimantId).Distinct().Count() == entry.PreviousClaims.Count,
            "Invalid historic seat conditions.");
        var change = entry.Change;
        Require(change is not null && change.EventId.IsValid && change.Date.IsValid && change.Date.CompareTo(date) <= 0
            && Enum.IsDefined(change.Phase) && change.Phase <= ResolutionPhase.EndOfDay
            && change.ControllerId is not { IsValid: false }
            && controllers.TryGetValue(change.StopId, out var owner) && owner == change.PreviousControllerId
            && (changes.Count == 0 || WarMoment.Of(changes[^1].Change).CompareTo(WarMoment.Of(change)) < 0)
            && (ledger.Count == 0 || WarMoment.Of(ledger[^1].Decision).CompareTo(WarMoment.Of(change)) < 0),
            "An external transfer conflicts with the history of the objective.");
        changes.Add(entry with { PreviousClaims = ReadOnly(entry.PreviousClaims) });
        controllers[change.StopId] = change.ControllerId;
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not WarCommandPayload r || order.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            Require(order.ContractVersion == ContractVersions.CampaignCommand
                && order.Validation is { IsValid: true, Issues.Count: 0 }, "Invalid retained war command.");
            ValidateShape(order.CommandId, order.IssuingActor, order.IssuedDate, order.Phase, r);
            Require(retained.TryAdd(WarSystem.EventId(order.IssuedDate, order.CommandId), order),
                "Duplicate retained war order.");
        }
        if (retained.Count == 0 && ledger.Count == 0 && !envelope.DiagnosticEvents.Any(e => e.Payload is WarResolvedEventPayload)) return;
        foreach (var p in envelope.Snapshot.PendingCommands)
        {
            if (retained.Remove(WarSystem.EventId(p.IssuedDate, p.CommandId), out var order))
                Require(p.IssuingActor == order.IssuingActor && p.Priority == order.Priority && p.Phase == order.Phase
                    && Equals(p.Payload, order.Payload), "Altered pending war decision.");
        }
        HashSet<EntityId> seen = [];
        var released = releases.ToLookup(r => r.EventId);
        var transfers = changes.Select(x => x.Change).ToLookup(c => c.EventId);
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (released.Contains(item.EventId))
            {
                Require(item.Payload is CharacterConditionActionResolvedEventPayload condition
                    && released[item.EventId].All(r => ReleaseMoment(r) == point && ReleaseChanges(condition).Contains(r.Change)),
                    "A retained release does not match the custody history.");
            }
            if (transfers.Contains(item.EventId))
            {
                Require(transfers[item.EventId].Any(c => WarMoment.Of(c) == point && (item.Payload switch
                {
                    ControlChangedEventPayload control => c.StopId == control.StopId && c.PreviousControllerId == control.PreviousControllerId
                        && c.ControllerId == control.ControllerId,
                    CrisisResolvedEventPayload { Result: { } coup } => c.StopId == coup.Garrison.StopId
                        && c.PreviousControllerId == coup.Garrison.FactionId && c.ControllerId == coup.NewControllerId,
                    _ => false,
                })), "A retained event contradicts control of a war objective.");
            }
            retained.Remove(item.EventId, out var order);
            if (order is not null)
                Require(order.CommandId == item.CausalId && order.IssuedDate == item.ResolutionDate && order.Phase == item.Phase
                    && order.Priority == item.Priority && item.Payload is WarResolvedEventPayload or CommandCancelledEventPayload,
                    "War diagnostics disagree with the command.");
            if (item.Payload is not WarResolvedEventPayload payload)
            {
                Require(!events.ContainsKey(item.EventId), "A successful war action cannot be cancelled.");
                continue;
            }
            VerifyEnvelope(item, payload);
            Require(seen.Add(item.EventId) && events.TryGetValue(item.EventId, out var expected) && Same(payload, expected)
                && item.AffectedIds.SequenceEqual(AffectedIds(expected)) && (order is null ||
                    (order.IssuingActor == payload.Decision.ActorId && Equals(order.Payload, payload.Decision.Request))),
                "War outcome disagrees with authoritative history.");
        }
        Require(!retained.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing evidence for a war command.");
    }
}
