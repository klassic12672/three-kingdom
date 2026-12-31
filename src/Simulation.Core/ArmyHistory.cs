namespace Simulation.Core;

public sealed partial class ArmyWorldState
{
    private void RestoreOrders(IReadOnlyList<ArmyReorganizedEventPayload> entries)
    {
        // The save holds current rosters. Undo the assignments to prove that
        // every army has an unbroken path to revision zero. Replay then checks
        // authority, commitment, counts and each resulting complete roster.
        WarMoment? following = null;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var decision = entries[i];
            Require(decision is { Request: not null, ContractVersion: ArmySystem.Version },
                "Missing army assignment evidence.");
            ValidateShape(Order(decision), decision.Request);
            var point = At(decision);
            var army = armies[decision.Request.ArmyId];
            Require((!following.HasValue || point.CompareTo(following.Value) < 0)
                && decision.Revision == army.Revision && decision.Revision == decision.Request.ExpectedRevision + 1,
                "Army assignments are out of order or incomplete.");
            armies[army.ArmyId] = Assign(army, decision.Request, undo: true);
            following = point;
        }
        Require(armies.Values.All(a => a.Revision == 0), "The initial roster must have revision zero.");
        foreach (var decision in entries) Record(decision, true);
    }

    internal void ValidateCursor(WorldSnapshot snapshot)
    {
        if (decisions.Count == 0) return;
        Require(snapshot.LastEventDate is { IsValid: true } date && date.CompareTo(world.Calendar.Date) < 0
            && snapshot.LastEventId is { IsValid: true } id && snapshot.LastEventPhase is { } phase
            && Enum.IsDefined(phase) && snapshot.LastEventPriority is int priority
            && At(decisions[^1]).CompareTo(new(date, phase, priority, id)) <= 0,
            "The event cursor predates the latest army assignment.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var recorded = decisions.ToDictionary(d => At(d).EventId);
        var transitions = authority.Changes.ToLookup(AuthorityHistory.At);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not ArmyOrganizationCommandPayload request || order.Validation is { IsValid: false, Issues.Count: > 0 })
                continue;
            ValidateShape(order, request);
            var id = ArmySystem.EventId(order.IssuedDate, order.CommandId);
            Require(order.Validation is { IsValid: true, Issues.Count: 0 } && retained.TryAdd(id, order),
                "Repeated or unvalidated army organization order.");
            if (recorded.TryGetValue(id, out var prior))
                Require(prior.ActorId == order.IssuingActor && prior.Priority == order.Priority && prior.Request == request,
                    "The order contradicts the assignment history.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is ArmyOrganizationCommandPayload))
            if (retained.Remove(ArmySystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Conflicting pending army organization order.");
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            var point = new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId);
            if (started.HasValue)
                Require(authority.Effects(item).SequenceEqual(transitions[point]), "Conflicting issuing officer availability.");
            if (retained.Remove(item.EventId, out var source))
                Require(item.CausalId == source.CommandId && item.ResolutionDate == source.IssuedDate
                    && item.Priority == source.Priority && item.Phase == source.Phase
                    && item.Payload is ArmyReorganizedEventPayload or CommandCancelledEventPayload,
                    "Invalid army organization response.");
            if (item.Payload is ArmyReorganizedEventPayload decision)
            {
                VerifyEnvelope(item, decision);
                Require(seen.Add(item.EventId) && recorded.GetValueOrDefault(item.EventId) == decision,
                    "Army organization event contradicts the register.");
            }
            else Require(!recorded.ContainsKey(item.EventId), "The army organization order already succeeded.");
        }
        Require(!retained.Values.Any(order => order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing army organization result.");
    }
}

public sealed partial class WarWorldState
{
    // Captivity is independently recorded by the war subsystem. Match both
    // ends even after the corresponding command diagnostics have expired.
    internal void ValidateArmyCustody(CampaignDate start, AuthorityHistory authority)
    {
        var byOfficer = authority.Changes.ToLookup(c => c.ActorId);
        var freed = releases.ToDictionary(r => r.CaptureEventId);
        foreach (var war in ledger)
        {
            if (war.Decision.Request.Action != WarAction.Resolve || war.Result.Result?.Capture is not { } capture)
                continue;
            var taken = WarMoment.Of(war.Decision);
            var rows = byOfficer[capture.PrisonerId];
            if (taken.Date.CompareTo(start) >= 0)
                Require(rows.Any(c => !c.Available && AuthorityHistory.At(c) == taken),
                    "A captured commander must lose authority at the recorded battle.");
            WarMoment? until = null;
            if (freed.TryGetValue(capture.SourceEventId, out var release))
            {
                until = ReleaseMoment(release);
                if (until.Value.Date.CompareTo(start) < 0) continue;
                bool available = AuthorityHistory.Available(release.Change.CurrentCondition);
                Require(rows.Any(c => AuthorityHistory.At(c) == until) == available
                    && !rows.Any(c => !c.Available && AuthorityHistory.At(c) == until),
                    "Officer release differs from the campaign record.");
            }
            if (taken.Date.CompareTo(start) < 0)
                Require(world.Characters.TryGetCharacterProfile(capture.PrisonerId, out var officer)
                    && !authority.AvailableAt(officer, new(start, ResolutionPhase.StartOfDay, int.MinValue, default)),
                    "A prisoner cannot command an army before release.");
            Require(!rows.Any(c => AuthorityHistory.At(c).CompareTo(taken) > 0
                && (!until.HasValue || AuthorityHistory.At(c).CompareTo(until.Value) < 0)),
                "A prisoner cannot regain authority before release.");
        }
    }

    // Derive the timeline from the existing war ledger. A later release
    // cannot justify changing a roster during an earlier engagement.
    private readonly Dictionary<EntityId, List<(WarMoment Point, bool Committed)>> commitments = [];

    private void TrackCommitments(CampaignWar? prior, CampaignWar next, WarMoment point)
    {
        static IEnumerable<EntityId> Held(CampaignWar? war) =>
            war is { Status: WarStatus.Mobilizing or WarStatus.Engaged }
                ? war.Parties.Where(p => p.Role == WarRole.Committed).Select(p => p.ArmyId!.Value) : [];
        var before = Held(prior).ToArray();
        var after = Held(next).ToArray();
        foreach (var id in before.Except(after)) commitments[id].Add((point, false));
        foreach (var id in after.Except(before))
        {
            if (!commitments.TryGetValue(id, out var rows)) commitments.Add(id, rows = []);
            rows.Add((point, true));
        }
    }

    internal bool CommittedAt(EntityId armyId, WarMoment? point)
    {
        if (!commitments.TryGetValue(armyId, out var rows)) return false;
        for (int i = rows.Count - 1; i >= 0; i--)
            if (!point.HasValue || rows[i].Point.CompareTo(point.Value) < 0) return rows[i].Committed;
        return false;
    }
}
