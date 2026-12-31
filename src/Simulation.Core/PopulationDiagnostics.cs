namespace Simulation.Core;

public sealed partial class PopulationWorldState
{
    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not PopulationCommandPayload r || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order.CommandId, order.IssuingActor, order.IssuedDate, order.Phase, r);
            Require(order.ContractVersion == ContractVersions.CampaignCommand
                && order.Validation is { IsValid: true, Issues.Count: 0 }
                && retained.TryAdd(PopulationSystem.EventId(order.IssuedDate, order.CommandId), order),
                "Invalid or repeated population command.");
        }

        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is PopulationCommandPayload))
        {
            if (retained.Remove(PopulationSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && order.Phase == pending.Phase && Equals(order.Payload, pending.Payload),
                    "Population diagnostics contradict a pending command.");
        }

        // Geographic commands may reuse an ID on a different day. Match the
        // complete point in campaign order, in both directions.
        var transfers = changes.ToLookup(At);
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            var entries = transfers[point];
            if (openedOn is { } start && item.ResolutionDate.CompareTo(start) >= 0)
                Require(AffectedSeats(item.Payload).SequenceEqual(entries.Select(c => (c.Seat.StopId, c.SupplyDelta))),
                    "The external event and census history cover different seats.");
            foreach (var change in entries)
            {
                var seat = change.Seat;
                Require(item.Payload switch
                    {
                        ControlChangedEventPayload c => change.SupplyDelta == 0 && c.StopId == seat.StopId
                            && c.ControllerId == seat.ControllerId && c.Occupied == seat.Occupied
                            && c.LocalAcceptance == seat.LocalAcceptance,
                        SupplyTransferredEventPayload s => SameShipment(change.Shipment, s),
                        WarResolvedEventPayload { Transfer: { } t } => change.SupplyDelta == 0 && t.StopId == seat.StopId
                            && t.ControllerId == seat.ControllerId && t.Occupied == seat.Occupied,
                        CrisisResolvedEventPayload { Result: { } c } => change.SupplyDelta == 0
                            && c.Garrison.StopId == seat.StopId && c.NewControllerId == seat.ControllerId,
                        _ => false,
                    }, "External event contradicts the census seat.");
            }
            retained.Remove(item.EventId, out var order);
            if (order is not null)
                Require(item.CausalId == order.CommandId && item.Phase == order.Phase && item.Priority == order.Priority
                    && item.ResolutionDate == order.IssuedDate && item.Payload is PopulationMovedEventPayload or CommandCancelledEventPayload,
                    "Population diagnostic outcome has an invalid source.");
            if (item.Payload is not PopulationMovedEventPayload p)
            {
                Require(!byEvent.ContainsKey(item.EventId), "A completed population movement cannot be cancelled.");
                continue;
            }
            VerifyEnvelope(item, p);
            Require(seen.Add(item.EventId) && byEvent.GetValueOrDefault(item.EventId) == p
                && (order is null || order.IssuingActor == p.ActorId && Equals(order.Payload, p.Request)),
                "Retained population movement disagrees with the census.");
        }
        Require(!retained.Values.Any(c => c.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit),
            "Missing outcome of a population command.");
    }
}
