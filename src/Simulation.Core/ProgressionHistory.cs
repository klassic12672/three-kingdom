namespace Simulation.Core;

public sealed partial class ProgressionWorldState
{
    internal IEnumerable<(WarMoment Point, ResearchAdvancedEventPayload Decision)> Timeline(ProgressionWorldSnapshot snapshot)
    {
        WarMoment? previous = null;
        foreach (var decision in snapshot.Decisions)
        {
            Require(decision is { Request: not null, CommandId.IsValid: true, Date.IsValid: true },
                "Invalid research history.");
            var point = At(decision);
            Require(!previous.HasValue || previous.Value.CompareTo(point) < 0, "Unordered research history.");
            previous = point;
            yield return (point, decision);
        }
    }

    internal void RestoreDecision(ResearchAdvancedEventPayload decision) => Record(decision, true);

    // Derived during restore only. A delayed order must have been possible
    // at some turn boundary in the cited construction revision. Capture the
    // transitions, not a copy of each branch for each turn.
    private readonly Dictionary<(EntityId Faction, FacilityKind Kind), List<(long Turn, bool Active)>> permits = [];

    internal void RestorePermits(CampaignCalendar boundary)
    {
        if (opening.Started is not { } start || boundary.TurnIndex <= start.TurnIndex) return;
        var point = new WarMoment(boundary.Date, ResolutionPhase.StartOfDay, int.MinValue, default);
        foreach (var (key, history) in permits)
        {
            bool active = PermitsBuild(key.Faction, key.Kind, point);
            if ((history.Count > 0 && history[^1].Active) != active)
                history.Add((boundary.TurnIndex, active));
        }
    }

    internal bool CouldOrderBuild(EntityId faction, FacilityKind kind, CampaignCalendar when)
    {
        if (opening.Started is not { } start || when.TurnIndex < start.TurnIndex
            || !permits.TryGetValue((faction, kind), out var history)) return true;
        for (int i = history.Count - 1; i >= 0; i--)
            if (history[i].Turn <= when.TurnIndex) return history[i].Active;
        return false;
    }

    // A campaign may start study before it has any economic seats. Seal the
    // opening and all earlier evidence at the first participating fiscal close.
    private int sealedOrders;
    private int sealedChanges;
    private bool sealedOpening;

    internal object? Receipt(CampaignCalendar period) =>
        opening.Started is not { } start || start.TurnIndex > period.TurnIndex ? null : new
        {
            Opening = sealedOpening ? null : opening,
            Orders = decisions.Skip(sealedOrders).ToArray(),
            Changes = authority.Changes.Skip(sealedChanges)
                .TakeWhile(c => c.Date.DaysSince(period.Date) < period.DaysInCurrentTurn).ToArray(),
        };

    internal void SealPeriod(CampaignCalendar period)
    {
        if (opening.Started is not { } start || start.TurnIndex > period.TurnIndex) return;
        sealedOpening = true;
        sealedOrders = decisions.Count;
        while (sealedChanges < authority.Changes.Count
            && authority.Changes[sealedChanges].Date.DaysSince(period.Date) < period.DaysInCurrentTurn) sealedChanges++;
    }

    internal void ValidateCursor(WorldSnapshot snapshot)
    {
        // Without a fiscal calendar, study itself can be the most recent event.
        if (decisions.Count == 0) return;
        Require(snapshot.LastEventDate is { IsValid: true } date && date.CompareTo(world.Calendar.Date) < 0
            && snapshot.LastEventId is { IsValid: true } id && snapshot.LastEventPhase is { } phase
            && Enum.IsDefined(phase) && snapshot.LastEventPriority is int priority
            && At(decisions[^1]).CompareTo(new(date, phase, priority, id)) <= 0,
            "The saved event cursor predates a completed study.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var recorded = decisions.ToDictionary(d => At(d).EventId);
        var transitions = authority.Changes.ToLookup(AuthorityHistory.At);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not StudyCommandPayload request || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order, request);
            var id = ProgressionSystem.EventId(order.IssuedDate, order.CommandId);
            Require(order.Validation is { IsValid: true, Issues.Count: 0 } && retained.TryAdd(id, order),
                "Repeated or unvalidated study order.");
            if (recorded.TryGetValue(id, out var prior))
                Require(prior.ActorId == order.IssuingActor && prior.Priority == order.Priority && prior.Request == request,
                    "Study order contradicts progression history.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is StudyCommandPayload))
            if (retained.Remove(ProgressionSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending study order.");
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (opening.Started.HasValue)
                Require(authority.Effects(item).SequenceEqual(transitions[point]), "Conflicting director availability.");
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is ResearchAdvancedEventPayload or CommandCancelledEventPayload,
                    "Invalid research response.");
            if (item.Payload is ResearchAdvancedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && Same(recorded.GetValueOrDefault(item.EventId), decision),
                    "Research event contradicts the register.");
            }
            else Require(!recorded.ContainsKey(item.EventId), "The study order already succeeded.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing study result.");
    }
}
