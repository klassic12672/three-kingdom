namespace Simulation.Core;

// Both registers use the same sparse condition evidence, with independent
// start dates. The original schema-41 transition shape stays byte compatible.
internal sealed class AuthorityHistory(WorldState world, CampaignCalendar? started)
{
    // A ruler can be taken captive before the site opens, lose office after
    // issuing an order or be freed later. Recover the condition at a boundary
    // from the current profile and only the transitions that changed eligibility.
    private readonly List<ConstructionAvailabilityChange> changes = [];
    private readonly Dictionary<EntityId, List<ConstructionAvailabilityChange>> byActor = [];
    internal IReadOnlyList<ConstructionAvailabilityChange> Changes => changes;
    private static void Require(bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal static bool Available(CharacterConditionState c) =>
        c is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false, CustodyStatus: CharacterCustodyStatus.Free };

    internal static WarMoment At(ConstructionAvailabilityChange c) => new(c.Date, c.Phase, c.Priority, c.EventId);

    internal bool AvailableAt(AuthoritativeCharacterProfile person, WarMoment point)
    {
        if (person.BirthDate.CompareTo(point.Date) > 0) return false;
        if (!byActor.TryGetValue(person.CharacterId, out var rows)) return Available(person.Condition);
        for (int i = rows.Count - 1; i >= 0; i--)
            if (At(rows[i]).CompareTo(point) < 0) return rows[i].Available;
        return !rows[0].Available;
    }

    internal IEnumerable<ConstructionAvailabilityChange> Effects(CampaignEvent item)
    {
        if (started is not { } start || item.ResolutionDate.CompareTo(start.Date) < 0) yield break;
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
        if (started is null || item.Payload is not (CharacterConditionActionResolvedEventPayload or WarResolvedEventPayload))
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

    internal void RestoreAvailability(IReadOnlyList<ConstructionAvailabilityChange> records)
    {
        foreach (var c in records)
        {
            Require(c is { Date.IsValid: true, EventId.IsValid: true, Phase: ResolutionPhase.Commands }
                && c.Date.CompareTo(started!.Value.Date) >= 0 && c.Date.CompareTo(world.Calendar.Date) < 0
                && world.Characters.TryGetCharacterProfile(c.ActorId, out var person)
                && person.BirthDate.CompareTo(c.Date) <= 0, "Invalid authority history.");
            if (world.CharacterSuccessions.TryGetResolutionForSubject(c.ActorId, out var death))
                Require(c.Date.CompareTo(death.ResolutionDate) <= 0 && (c.EventId != death.SourceEventId
                    || c.Date == death.ResolutionDate && !c.Available),
                    "Availability contradicts the registered succession death.");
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

public sealed partial class ConstructionWorldState
{
    private readonly AuthorityHistory authority;
    private int sealedChanges;
    internal void RecordAvailability(CampaignEvent item) => authority.RecordAvailability(item);
}
