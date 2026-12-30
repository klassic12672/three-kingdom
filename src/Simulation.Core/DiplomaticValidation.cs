using static Simulation.Core.DiplomaticAction;

namespace Simulation.Core;

public sealed partial class DiplomaticWorldState
{
    private static ResolutionPhase Phase(DiplomaticEntry entry) =>
        entry.Request.Action == Review ? ResolutionPhase.DiplomaticReview : ResolutionPhase.Commands;

    private static int Compare(DiplomaticEntry a, DiplomaticEntry b)
    {
        int result = a.Date.CompareTo(b.Date);
        if (result == 0) result = Phase(a).CompareTo(Phase(b));
        if (result == 0) result = a.Priority.CompareTo(b.Priority);
        if (result == 0) result = DiplomaticSystem.EventId(a.Date, a.CommandId).CompareTo(DiplomaticSystem.EventId(b.Date, b.CommandId));
        return result;
    }

    private void ValidateRequest(EntityId command, EntityId actor, CampaignDate date, DiplomaticCommandPayload r)
    {
        Require(Named(r.TreatyId, "treaty:") && politics.GetFaction(r.FactionId) is not null && Enum.IsDefined(r.Action)
            && command.IsValid && date.IsValid && actor.IsValid
            && (r.Action == Propose ? r.ExpectedRevision == 0 : r.ExpectedRevision > 0)
            && (r.Action is Propose or Counter) == (r.Terms is not null)
            && (r.Action is Pay or Repudiate or Acknowledge ? r.ClauseId is EntityId id && Named(id, "clause:") : r.ClauseId is null),
            "Malformed diplomatic order.");
        if (r.Action == Review)
        {
            Require(actor == DiplomaticSystem.ReviewActor && command == DiplomaticSystem.ReviewId(date, r.TreatyId),
                "Invalid treaty review identity.");
        }
        else
        {
            Require(!Named(command, DiplomaticSystem.ReviewPrefix) && Member(actor, r.FactionId)
                && characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0,
                "Invalid diplomatic command source.");
        }
        if (r.Terms is { } terms) ValidateTerms(terms, r.FactionId);
    }

    private void ValidateIdentity(DiplomaticEntry e)
    {
        Require(e.ContractVersion == DiplomaticSystem.Version && !decisions.ContainsKey(e.CommandId)
            && (e.Request.Action == Review ? e.Priority == 0 : e.UnavailableFactionId is null && e.Handoffs.Count == 0),
            "Invalid diplomatic evidence or duplicate command.");
        ValidateRequest(e.CommandId, e.ActorId, e.Date, e.Request);
        Require(ledger.Count == 0 || Compare(ledger[^1], e) < 0, "Out-of-order diplomatic ledger.");
    }

    internal void ValidatePending(CampaignCommand order, DiplomaticCommandPayload r, CampaignDate today)
    {
        Require(order.Phase == ResolutionPhase.Commands && r.Action != Review && order.IssuedDate.CompareTo(today) >= 0
            && order.Validation is { IsValid: true, Issues.Count: 0 }, "Invalid pending diplomatic order.");
        ValidateRequest(order.CommandId, order.IssuingActor, order.IssuedDate, r);
        var current = GetAgreement(r.TreatyId);
        if (r.ExpectedRevision == (current?.Revision ?? 0))
        {
            // Custody and balances can change while an order waits, so only recheck permanent authority here.
            Require(current is null ? politics.GetFaction(r.FactionId)!.LeaderCharacterId == order.IssuingActor
                : current.Parties.Any(p => !p.Withdrew && p.FactionId == r.FactionId
                    && p.RepresentativeId == order.IssuingActor), "Pending order lacks its mandate.");
        }
        else
        {
            Require(current is not null && r.ExpectedRevision < current.Revision, "Future treaty revision.");
        }
    }

    internal EntityId[] AffectedIds(DiplomaticResolvedEventPayload payload)
    {
        var e = payload.Decision;
        var r = e.Request;
        HashSet<EntityId> ids = [e.ActorId, r.TreatyId, r.FactionId];
        var terms = r.Terms ?? GetAgreement(r.TreatyId)?.Terms;
        if (terms is not null) ids.UnionWith(terms.Parties);
        if (r.Terms is { } draft)
        {
            ids.UnionWith(draft.Clauses.Select(c => c.ClauseId));
            if (draft.Coalition is { } charter) ids.Add(charter.CoalitionId);
        }
        if (r.ClauseId is EntityId clause) ids.Add(clause);
        ids.UnionWith(payload.BreachedClauses);
        foreach (var handoff in e.Handoffs)
        {
            ids.Add(handoff.PredecessorId);
            if (handoff.SuccessorId is EntityId successor) ids.Add(successor);
        }
        return ids.Order().ToArray();
    }

    private void VerifyEnvelope(CampaignEvent item, DiplomaticResolvedEventPayload payload)
    {
        var e = payload.Decision;
        Require(e is { Request: not null, Handoffs: not null } && e.Handoffs.All(h => h is not null)
            && payload.BreachedClauses is not null && item.ContractVersion == ContractVersions.CampaignEvent
            && e.CommandId.IsValid && item.CausalId == e.CommandId && e.Date.IsValid && item.ResolutionDate == e.Date
            && item.Priority == e.Priority && item.Phase == Phase(e)
            && item.EventId == DiplomaticSystem.EventId(e.Date, e.CommandId), "Invalid treaty event identity.");
        ValidateRequest(e.CommandId, e.ActorId, e.Date, e.Request);
        Require(item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(payload)),
            "Invalid affected IDs for treaty event.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> orders = [];
        foreach (var command in envelope.DiagnosticCommands)
        {
            if (command.Payload is not DiplomaticCommandPayload r
                || command.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            Require(command.Validation is { IsValid: true, Issues.Count: 0 }
                && command.ContractVersion == ContractVersions.CampaignCommand
                && command.Phase == (r.Action == Review ? ResolutionPhase.DiplomaticReview : ResolutionPhase.Commands),
                "Invalid diplomatic command diagnostic.");
            ValidateRequest(command.CommandId, command.IssuingActor, command.IssuedDate, r);
            Require(orders.TryAdd(DiplomaticSystem.EventId(command.IssuedDate, command.CommandId), command),
                "Duplicate diplomatic diagnostic.");
        }
        foreach (var item in envelope.DiagnosticEvents)
        {
            if (item.Payload is CharacterConditionActionResolvedEventPayload
                { Outcome: CharacterSuccessionDeathResolvedOutcome death }
                && handoffs.TryGetValue(death.Succession.SubjectCharacterId, out var move))
            {
                Require(move == FromResolution(move.FactionId, death.Succession),
                    "Treaty handoff disagrees with the retained death decision.");
            }
        }
        if (orders.Count == 0 && ledger.Count == 0
            && !envelope.DiagnosticEvents.Any(e => e.Payload is DiplomaticResolvedEventPayload)) return;
        var successful = ledger.Select(e => DiplomaticSystem.EventId(e.Date, e.CommandId)).ToHashSet();
        foreach (var p in envelope.Snapshot.PendingCommands)
        {
            if (orders.Remove(DiplomaticSystem.EventId(p.IssuedDate, p.CommandId), out var order))
                Require(Same(p, order), "A retained pending treaty order was altered.");
        }
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            orders.Remove(item.EventId, out var order);
            if (order is not null)
            {
                Require(order.CommandId == item.CausalId && order.IssuedDate == item.ResolutionDate
                    && order.Priority == item.Priority && order.Phase == item.Phase
                    && item.Payload is DiplomaticResolvedEventPayload or CommandCancelledEventPayload,
                    "Diplomatic event disagrees with its retained order.");
            }
            if (item.Payload is not DiplomaticResolvedEventPayload payload)
            {
                Require(!successful.Contains(item.EventId), "A successful treaty decision cannot be recorded as cancelled.");
                continue;
            }
            VerifyEnvelope(item, payload);
            var entry = payload.Decision;
            Require(seen.Add(item.EventId) && decisions.TryGetValue(entry.CommandId, out var actual)
                && Same(actual, payload) && (order is null || (order.IssuingActor == entry.ActorId
                    && Same((DiplomaticCommandPayload)order.Payload, entry.Request))),
                "Diplomatic diagnostic disagrees with its authoritative ledger.");
        }
        Require(!orders.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit),
            "Treaty order lacks pending or resolved evidence.");
    }
}
