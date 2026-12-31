namespace Simulation.Core;

public sealed partial class ConstructionWorldState
{
    // A ruler can be taken captive before the site opens, lose office after
    // issuing an order or be freed later. Recover the condition at a boundary
    // from the current profile and only the transitions that changed eligibility.
    private readonly List<ConstructionAvailabilityChange> changes = [];
    private readonly Dictionary<EntityId, List<ConstructionAvailabilityChange>> byActor = [];
    private int sealedChanges;

    private static bool Available(CharacterConditionState c) =>
        c is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false, CustodyStatus: CharacterCustodyStatus.Free };

    private static WarMoment At(ConstructionAvailabilityChange c) => new(c.Date, c.Phase, c.Priority, c.EventId);

    private bool AvailableAt(AuthoritativeCharacterProfile person, WarMoment point)
    {
        if (person.BirthDate.CompareTo(point.Date) > 0) return false;
        if (!byActor.TryGetValue(person.CharacterId, out var rows)) return Available(person.Condition);
        for (int i = rows.Count - 1; i >= 0; i--)
            if (At(rows[i]).CompareTo(point) < 0) return rows[i].Available;
        return !rows[0].Available;
    }

    private IEnumerable<ConstructionAvailabilityChange> Effects(CampaignEvent item)
    {
        if (opening.Started is not { } start || item.ResolutionDate.CompareTo(start.Date) < 0) yield break;
        if (item.Payload is CharacterConditionActionResolvedEventPayload condition)
        {
            foreach (var c in WarWorldState.ReleaseChanges(condition).OrderBy(c => c.CharacterId))
            {
                bool now = Available(c.CurrentCondition);
                if (Available(c.PreviousCondition) != now)
                    yield return new(item.EventId, item.ResolutionDate, item.Phase, item.Priority, c.CharacterId, now);
            }
        }
        else if (item.Payload is WarResolvedEventPayload { Decision.Request.Action: WarAction.Resolve,
            Result.Result.Capture: { } capture })
            yield return new(item.EventId, item.ResolutionDate, item.Phase, item.Priority, capture.PrisonerId, false);
    }

    internal void RecordAvailability(CampaignEvent item)
    {
        if (opening.Started is null || item.Payload is not (CharacterConditionActionResolvedEventPayload or WarResolvedEventPayload))
            return;
        foreach (var effect in Effects(item)) AddChange(effect);
    }

    private void AddChange(ConstructionAvailabilityChange change)
    {
        if (!byActor.TryGetValue(change.ActorId, out var entries))
            byActor.Add(change.ActorId, entries = []);
        entries.Add(change);
        changes.Add(change);
    }

    private void RestoreAvailability(IReadOnlyList<ConstructionAvailabilityChange> records)
    {
        foreach (var c in records)
        {
            Require(c is { Date.IsValid: true, EventId.IsValid: true, Phase: ResolutionPhase.Commands }
                && c.Date.CompareTo(opening.Started!.Value.Date) >= 0 && c.Date.CompareTo(world.Calendar.Date) < 0
                && world.Characters.TryGetCharacterProfile(c.ActorId, out var person)
                && person.BirthDate.CompareTo(c.Date) <= 0, "Invalid construction authority history.");
            if (changes.Count > 0)
            {
                var last = changes[^1];
                int order = At(last).CompareTo(At(c));
                Require(order < 0 || order == 0 && last.ActorId.CompareTo(c.ActorId) < 0,
                    "Noncanonical authority transitions.");
            }
            Require(!byActor.TryGetValue(c.ActorId, out var rows) || rows[^1].Available != c.Available,
                "Duplicate condition transition.");
            AddChange(c);
        }
        foreach (var (actor, rows) in byActor)
            Require(world.Characters.TryGetCharacterProfile(actor, out var person)
                && Available(person.Condition) == rows[^1].Available, "The authority history disagrees with the character.");
    }
}
