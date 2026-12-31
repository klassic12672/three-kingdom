namespace Simulation.Core;

public sealed partial class AdministrationWorldState
{
    private static void VerifyEnvelope(CampaignEvent item, AdministrationDecidedEventPayload p)
    {
        Require(p is { ContractVersion: AdministrationSystem.Version, Date.IsValid: true,
                CommandId.IsValid: true, Request: not null, Result: not null }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Invalid civil decision envelope.");
    }

    // The diagnostic windows are bounded independently. For any retained cause
    // require exactly the same personal effects as in the permanent register.
    private void VerifyExternal(CampaignEvent item, AdministrationChange? change)
    {
        var updates = change?.Officers ?? [];
        var transfers = change?.Transfers ?? [];
        switch (item.Payload)
        {
            case CharacterConditionActionResolvedEventPayload condition:
                var affected = WarWorldState.ReleaseChanges(condition)
                    .Where(c => profiles.ContainsKey(c.CharacterId)
                        && Availability(c.PreviousCondition) != Availability(c.CurrentCondition))
                    .OrderBy(c => c.CharacterId).ToArray();
                Require(affected.Length == updates.Count && transfers.SequenceEqual(Transfers(item))
                    && affected.Zip(updates).All(pair => pair.First.CharacterId == pair.Second.CharacterId
                        && Availability(pair.First.CurrentCondition) == pair.Second.Availability),
                    "A retained character event contradicts the civil register.");
                break;
            case WarResolvedEventPayload { Decision.Request.Action: WarAction.Resolve,
                Result.Result.Capture: { } capture } when profiles.ContainsKey(capture.PrisonerId):
                Require(updates.Count == 1 && updates[0].CharacterId == capture.PrisonerId
                    && updates[0].Availability == CivilAvailability.Unavailable && transfers.Count == 0,
                    "Missing civil effect of a battlefield capture.");
                break;
            case PoliticalServiceResolvedEventPayload service when profiles.ContainsKey(service.Request.CharacterId)
                && service.Request.Action is PoliticalServiceAction.Accept or PoliticalServiceAction.Resign or PoliticalServiceAction.Dismiss:
                Require(updates.Count == 1 && updates[0].CharacterId == service.Request.CharacterId
                    && updates[0].ServiceFactionId == (service.Request.Action == PoliticalServiceAction.Accept
                        ? service.Request.FactionId : (EntityId?)null) && transfers.Count == 0,
                    "Service and civil authority disagree.");
                break;
            case CrisisResolvedEventPayload { Result: { Status: CrisisStatus.Revolt or CrisisStatus.Suppressed } c }:
                Require(transfers.Count == 0 && updates.All(s =>
                    world.Politics.RecordedMembership(s.CharacterId)?.SubfactionId == c.Plan.SubfactionId
                    && s.Separated == (c.Status == CrisisStatus.Revolt)), "Conflicting bloc separation.");
                break;
            default:
                Require(change is null, "No civil transition is supported by this event.");
                break;
        }
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        var history = decisions.ToDictionary(p => At(p).EventId);
        var external = changes.ToDictionary(At);
        Dictionary<EntityId, CampaignCommand> retained = [];
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not AdministrationCommandPayload r
                || order.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            Require(order.ContractVersion == ContractVersions.CampaignCommand && order.IssuedDate.IsValid
                && order.CommandId.IsValid && order.IssuingActor.IsValid && order.Phase == ResolutionPhase.Commands
                && order.Validation is { IsValid: true, Issues.Count: 0 } && offices.ContainsKey(r.LocalityId)
                && r.FactionId.IsValid && r.ExpectedRevision >= 0 && Enum.IsDefined(r.Action),
                "Invalid civil order diagnostic.");
            var id = AdministrationSystem.EventId(order.IssuedDate, order.CommandId);
            Require(retained.TryAdd(id, order), "Repeated civil order.");
            if (history.TryGetValue(id, out var p))
                Require(p.ActorId == order.IssuingActor && p.Priority == order.Priority && p.Request == r,
                    "Retained order contradicts the civil record.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is AdministrationCommandPayload))
        {
            if (retained.Remove(AdministrationSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending civil orders.");
        }
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (opening.Started is { } start && point.Date.CompareTo(start.Date) >= 0)
                VerifyExternal(item, external.GetValueOrDefault(point));
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is AdministrationDecidedEventPayload or CommandCancelledEventPayload,
                    "Wrong administrative outcome.");
            if (item.Payload is AdministrationDecidedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && history.GetValueOrDefault(item.EventId) == decision,
                    "Retained civil outcome contradicts the register.");
            }
            else Require(!history.ContainsKey(item.EventId), "A completed civil action cannot be cancelled.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing civil outcome.");
    }
}
