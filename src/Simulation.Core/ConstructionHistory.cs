namespace Simulation.Core;

public sealed partial class ConstructionWorldState
{
    internal IEnumerable<(WarMoment Point, ConstructionDecidedEventPayload Decision)> Timeline(
        ConstructionWorldSnapshot snapshot)
    {
        if (opening.Started is not { } start) yield break;
        WarMoment? previous = null;
        foreach (var d in snapshot.Decisions)
        {
            Require(d is { ContractVersion: ConstructionSystem.Version, Date.IsValid: true,
                    CommandId.IsValid: true, Request: not null }
                && d.Date.CompareTo(start.Date) >= 0 && d.Date.CompareTo(world.Calendar.Date) < 0,
                "Invalid construction history.");
            var point = At(d);
            Require(!previous.HasValue || previous.Value.CompareTo(point) < 0, "Unordered public works decisions.");
            previous = point;
            yield return (point, d);
        }
    }

    internal void RestoreDecision(ConstructionDecidedEventPayload p)
    {
        var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, priority: p.Priority);
        Require(Reduce(command, p.Request, true) == p, "The historical construction decision cannot be reproduced.");
        Record(p);
    }

    private static void VerifyEnvelope(CampaignEvent item, ConstructionDecidedEventPayload p)
    {
        Require(p is { ContractVersion: ConstructionSystem.Version, Request: not null, CommandId.IsValid: true,
                Date.IsValid: true } && item.ContractVersion == ContractVersions.CampaignEvent
            && item.CausalId == p.CommandId && At(p) == new WarMoment(item.ResolutionDate, item.Phase,
                item.Priority, item.EventId) && item.AffectedIds is not null
            && item.AffectedIds.SequenceEqual(AffectedIds(p)), "Invalid construction decision identity.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var recorded = decisions.ToDictionary(d => At(d).EventId);
        var transitions = authority.Changes.ToLookup(AuthorityHistory.At);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not ConstructionCommandPayload r || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order, r);
            var id = ConstructionSystem.EventId(order.IssuedDate, order.CommandId);
            Require(order.ContractVersion == ContractVersions.CampaignCommand
                && order.Validation is { IsValid: true, Issues.Count: 0 } && retained.TryAdd(id, order),
                "Invalid or repeated construction diagnostic.");
            if (recorded.TryGetValue(id, out var prior))
                Require(prior.ActorId == order.IssuingActor && prior.Priority == order.Priority && prior.Request == r,
                    "Diagnostic order contradicts construction history.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is ConstructionCommandPayload))
        {
            if (retained.Remove(ConstructionSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending construction order.");
        }
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (opening.Started.HasValue)
                Require(authority.Effects(item).SequenceEqual(transitions[point]), "Construction authority evidence disagrees with the event.");
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is ConstructionDecidedEventPayload or CommandCancelledEventPayload,
                    "Invalid public works response.");
            if (item.Payload is ConstructionDecidedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && recorded.GetValueOrDefault(item.EventId) == decision,
                    "Retained construction decision contradicts the register.");
            }
            else Require(!recorded.ContainsKey(item.EventId), "The construction order already succeeded.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing public works outcome.");
    }
}
