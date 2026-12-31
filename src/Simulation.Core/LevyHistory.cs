namespace Simulation.Core;

public sealed partial class LevyWorldState
{
    internal IEnumerable<(WarMoment Point, LevyDecidedEventPayload Decision)> Timeline(LevyWorldSnapshot snapshot)
    {
        WarMoment? previous = null;
        foreach (var decision in snapshot.Decisions)
        {
            Require(decision is { Request: not null, CommandId.IsValid: true, Date.IsValid: true },
                "Invalid levy history.");
            var point = At(decision);
            Require(!previous.HasValue || previous.Value.CompareTo(point) < 0, "Unordered levy history.");
            previous = point;
            yield return (point, decision);
        }
    }

    internal void RestoreDecision(LevyDecidedEventPayload p,
        Func<EntityId, PopulationSeat> read, Action<EntityId, long> write)
    {
        var order = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, priority: p.Priority);
        var period = ValidateShape(order, p.Request);
        var seat = read(posts[p.Request.LocalityId].Stop);
        Require(period.TurnIndex < world.Calendar.TurnIndex && Reduce(order, p.Request, period, seat) == p,
            "Historical levy decision cannot be reproduced.");
        write(seat.StopId, seat.Stores - p.StoresSpent);
        Record(p);
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var recorded = decisions.ToDictionary(d => At(d).EventId);
        var transitions = authority.Changes.ToLookup(AuthorityHistory.At);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not LevyCommandPayload request || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order, request);
            var id = LevySystem.EventId(order.IssuedDate, order.CommandId);
            Require(order.Validation is { IsValid: true, Issues.Count: 0 } && retained.TryAdd(id, order),
                "Repeated or unvalidated levy order.");
            if (recorded.TryGetValue(id, out var prior))
                Require(prior.ActorId == order.IssuingActor && prior.Priority == order.Priority && prior.Request == request,
                    "Levy order contradicts levy history.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is LevyCommandPayload))
            if (retained.Remove(LevySystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending levy order.");
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (opening.Started.HasValue)
                Require(authority.Effects(item).SequenceEqual(transitions[point]), "Conflicting issuing officer availability.");
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is LevyDecidedEventPayload or CommandCancelledEventPayload,
                    "Invalid levy response.");
            if (item.Payload is LevyDecidedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && recorded.GetValueOrDefault(item.EventId) == decision,
                    "Levy event contradicts the register.");
            }
            else Require(!recorded.ContainsKey(item.EventId), "The levy order already succeeded.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing levy result.");
    }
}
