namespace Simulation.Core;

public sealed partial class TrainingWorldState
{
    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var recorded = decisions.ToDictionary(d => At(d).EventId);
        var positions = movements.ToLookup(At);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not TrainingCommandPayload request || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order, request);
            var id = TrainingSystem.EventId(order.IssuedDate, order.CommandId);
            Require(order.Validation is { IsValid: true, Issues.Count: 0 } && retained.TryAdd(id, order),
                "Repeated or unvalidated training order.");
            if (recorded.TryGetValue(id, out var prior))
                Require(prior.ActorId == order.IssuingActor && prior.Priority == order.Priority && prior.Request == request,
                    "Training order contradicts training history.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is TrainingCommandPayload))
            if (retained.Remove(TrainingSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending training order.");
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            foreach (var row in positions[point])
                Require(item.Payload switch
                {
                    MovementEventPayload { RemainingRouteIds: not null } move => move.ArmyId == row.ArmyId && move.CurrentStopId == row.StopId
                        && (move.ActiveRouteId.HasValue || move.RemainingRouteIds.Count > 0) == row.Marching,
                    InterceptionEventPayload clash => !row.Marching
                        && (clash.FirstArmyId == row.ArmyId || clash.SecondArmyId == row.ArmyId),
                    _ => false,
                }, "Movement diagnostics contradict the training station.");
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is TrainingDecidedEventPayload or CommandCancelledEventPayload,
                    "Invalid training response.");
            if (item.Payload is TrainingDecidedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && recorded.GetValueOrDefault(item.EventId) == decision,
                    "Training event contradicts the register.");
            }
            else Require(!recorded.ContainsKey(item.EventId), "The training order already succeeded.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing training result.");
    }
}
