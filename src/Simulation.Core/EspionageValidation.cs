using static Simulation.Core.SpyAction;

namespace Simulation.Core;

public sealed partial class EspionageWorldState
{
    private static ResolutionPhase Phase(SpyDecision d) => d.Request.Action == Review
        ? ResolutionPhase.EspionageReview : ResolutionPhase.Commands;

    private static int Compare(SpyDecision a, SpyDecision b)
    {
        int result = a.Date.CompareTo(b.Date);
        if (result == 0) result = Phase(a).CompareTo(Phase(b));
        if (result == 0) result = a.Priority.CompareTo(b.Priority);
        if (result == 0) result = EspionageSystem.EventId(a.Date, a.CommandId).CompareTo(EspionageSystem.EventId(b.Date, b.CommandId));
        return result;
    }

    private const string UndisclosedMission = "There is no operation available for this decision.";

    private void ValidateRequest(EntityId command, EntityId actor, CampaignDate date, EspionageCommandPayload r)
    {
        Require(command.IsValid && actor.IsValid && date.IsValid && r.SubjectId.IsValid && Enum.IsDefined(r.Action)
            && r.ExpectedRevision is >= 0 and < long.MaxValue
            && (r.Action == Recruit) == (r.Assignment is not null)
            && (r.Action == Invite) == (r.ContactId is not null), "Malformed intelligence command.");
        if (r.Action != Review)
        {
            Require(!command.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
                && characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0,
                "Invalid source of intelligence order.");
        }
        if (r.Action == Sweep)
        {
            Require(geography.Graph.TryGetStop(r.SubjectId, out _) && Leader(Home(actor)) == actor,
                "A sweep requires a ruler and a real stop.");
            return;
        }
        Require(r.SubjectId.Value.StartsWith("mission:", StringComparison.Ordinal), "Invalid spy mission ID.");
        if (r.Assignment is { } a)
        {
            Require(r.ExpectedRevision == 0 && a.ContractVersion == EspionageSystem.Version
                && a.SponsorId != a.TargetId && Enum.IsDefined(a.Cover) && geography.Graph.TryGetStop(a.StopId, out _)
                && a.AgentId != actor && Leader(a.SponsorId) == actor && politics.GetFaction(a.TargetId) is not null
                && Home(a.AgentId) == a.SponsorId && r.SubjectId == EspionageSystem.MissionId(a.SponsorId, command),
                "Invalid assignment or sponsor.");
            return;
        }
        var mission = GetMission(r.SubjectId);
        Require(mission is not null && r.ExpectedRevision > 0, UndisclosedMission);
        var assignment = mission.Assignment;
        bool authorized = r.Action switch
        {
            Recall => actor == Leader(assignment.SponsorId),
            Join or Denounce => actor == mission.ContactId,
            AcceptDouble or Expose => actor == Leader(assignment.TargetId),
            Review => actor == EspionageSystem.ReviewActor && command == EspionageSystem.ReviewId(date, r.SubjectId),
            _ => actor == assignment.AgentId,
        };
        Require(authorized, UndisclosedMission);
        if (r.ContactId is EntityId contact)
        {
            Require(Home(contact) == assignment.TargetId && contact != Leader(assignment.TargetId),
                "An insider must be a distinct member of the target faction.");
        }
    }

    private void CheckLife(EntityId id, CampaignDate date)
    {
        Require(characters.TryGetCharacterProfile(id, out var person) && person.BirthDate.CompareTo(date) <= 0
            && (person.Condition.VitalStatus == CharacterVitalStatus.Alive
                || !succession.TryGetResolutionForSubject(id, out var death) || death.ResolutionDate.CompareTo(date) >= 0),
            "An intelligence decision is outside a participant's lifetime.");
    }

    // Political service keeps one latest record per pair. A later dismissal or
    // offer can prove that a prior clerk's tenure had already ended on this date.
    private void CheckTenure(SpyAssignment a, long? revision, CampaignDate date)
    {
        var service = politics.GetService(a.AgentId, a.TargetId);
        Require(revision is >= 2 and not 3 && service is not null && service.Revision >= revision,
            "Clerk cover requires a confirmed term of service.");
        bool possible = (service.Revision - revision) switch
        {
            0 => service.Status == PoliticalServiceStatus.Serving && service.ChangedOn.CompareTo(date) <= 0,
            1 => service.Status is PoliticalServiceStatus.Resigned or PoliticalServiceStatus.Dismissed
                && service.OfferedOn.CompareTo(date) <= 0 && date.CompareTo(service.ChangedOn) <= 0,
            _ => date.CompareTo(service.OfferedOn) <= 0,
        };
        Require(possible, "The recorded term of service cannot cover this decision.");
    }

    private void ValidateDecision(SpyDecision d)
    {
        var r = d.Request;
        var evidence = d.Evidence;
        ValidateRequest(d.CommandId, d.ActorId, d.Date, r);
        Require(d.ContractVersion == EspionageSystem.Version && !commands.Contains(d.CommandId)
            && (operations.Count == 0 || Compare(operations[^1].Decision, d) < 0),
            "Duplicate or out-of-order intelligence decision.");
        bool shape = r.Action switch
        {
            Recruit when r.Assignment!.Cover == SpyCover.Clerk => evidence.ServiceRevision is >= 2
                && evidence == new SpyEvidence(ServiceRevision: evidence.ServiceRevision),
            Accept => evidence.Loyalty is >= 0 and <= 100 && evidence == new SpyEvidence(Loyalty: evidence.Loyalty),
            Join => evidence.ContactTrust is >= 0 and <= 100 && evidence == new SpyEvidence(ContactTrust: evidence.ContactTrust),
            ObserveStores or ObserveReserve => evidence.Reading is IntelligenceBand band && Enum.IsDefined(band)
                && band != IntelligenceBand.Unknown && evidence == new SpyEvidence(Reading: band),
            Review => d.Priority == 0 && evidence.Reason is SpyEndReason reason && Enum.IsDefined(reason)
                && evidence == new SpyEvidence(Reason: reason),
            _ => evidence == new SpyEvidence(),
        };
        Require(shape, "Missing or unrelated intelligence evidence.");
        if (r.Action != Review) CheckLife(d.ActorId, d.Date);
        if (r.Action == Sweep) return;
        var previous = GetMission(r.SubjectId);
        var a = r.Assignment ?? previous!.Assignment;
        if (a.Cover == SpyCover.Clerk) CheckTenure(a, d.Evidence.ServiceRevision ?? previous?.ServiceRevision, d.Date);
        CheckLife(Leader(a.SponsorId), d.Date);
        CheckLife(Leader(a.TargetId), d.Date);
        CheckLife(a.AgentId, d.Date);
        if ((r.ContactId ?? previous?.ContactId) is EntityId contact) CheckLife(contact, d.Date);
    }

    internal void ValidatePending(CampaignCommand command, EspionageCommandPayload r, CampaignDate today)
    {
        Require(command.Phase == ResolutionPhase.Commands && r.Action != Review && command.IssuedDate.CompareTo(today) >= 0
            && command.Validation is { IsValid: true, Issues.Count: 0 } && !commands.Contains(command.CommandId),
            "Invalid pending intelligence command.");
        ValidateRequest(command.CommandId, command.IssuingActor, command.IssuedDate, r);
        // An earlier resolution can make a previously submitted order stale. It may never authorize a future revision.
        long latest = r.Action switch
        {
            Recruit => 0,
            Sweep => GetWatch(Home(command.IssuingActor), r.SubjectId)?.Revision ?? 0,
            _ => GetMission(r.SubjectId)!.RevisionFor(r.Action),
        };
        Require(r.ExpectedRevision <= latest, "A pending order references a future intelligence decision.");
        if (r.Action is AcceptDouble or Expose or Join or Denounce)
        {
            // The token is private to an invitation. Guessing its constant value cannot pre-authorize a future offer.
            bool bid = r.Action is AcceptDouble or Expose;
            Require(operations.Any(e => e.Mission is { } m && m.MissionId == r.SubjectId
                && e.Decision.Request.Action == (bid ? OfferDouble : Invite)),
                "A pending intelligence answer has no matching invitation.");
        }
    }

    private static void VerifyEnvelope(CampaignEvent item, EspionageResolvedEventPayload outcome)
    {
        var d = outcome.Decision;
        Require(d is { Request: not null, Evidence: not null } && item.ContractVersion == ContractVersions.CampaignEvent
            && d.CommandId.IsValid && d.Date.IsValid && d.CommandId == item.CausalId && d.Date == item.ResolutionDate
            && item.Priority == d.Priority && item.Phase == Phase(d) && item.AffectedIds is not null
            && item.EventId == EspionageSystem.EventId(d.Date, d.CommandId), "Invalid intelligence event source.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Payload is not EspionageCommandPayload r || order.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            Require(order.ContractVersion == ContractVersions.CampaignCommand && order.Validation is { IsValid: true, Issues.Count: 0 }
                && order.Phase == (r.Action == Review ? ResolutionPhase.EspionageReview : ResolutionPhase.Commands),
                "Invalid intelligence command diagnostic.");
            ValidateRequest(order.CommandId, order.IssuingActor, order.IssuedDate, r);
            Require(retained.TryAdd(EspionageSystem.EventId(order.IssuedDate, order.CommandId), order),
                "Repeated intelligence command diagnostic.");
        }

        foreach (var pending in envelope.Snapshot.PendingCommands)
        {
            if (retained.Remove(EspionageSystem.EventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(pending.Priority == order.Priority && pending.Phase == order.Phase
                    && pending.IssuingActor == order.IssuingActor && Equals(pending.Payload, order.Payload),
                    "Altered pending intelligence order.");
        }
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            retained.Remove(item.EventId, out var order);
            if (order is not null)
            {
                Require(order.CommandId == item.CausalId && order.IssuedDate == item.ResolutionDate
                    && order.Priority == item.Priority && order.Phase == item.Phase
                    && item.Payload is EspionageResolvedEventPayload or CommandCancelledEventPayload,
                    "Intelligence order disagrees with its retained outcome.");
            }
            if (item.Payload is not EspionageResolvedEventPayload spy)
            {
                Require(!events.ContainsKey(item.EventId), "A recorded intelligence decision cannot become a cancellation.");
                continue;
            }
            VerifyEnvelope(item, spy);
            Require(seen.Add(item.EventId) && events.GetValueOrDefault(item.EventId) == spy
                && item.AffectedIds.SequenceEqual(AffectedIds(spy))
                && (order is null || order.IssuingActor == spy.Decision.ActorId && Equals(order.Payload, spy.Decision.Request)),
                "Intelligence diagnostic disagrees with the authoritative history.");
        }
        Require(!retained.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit),
            "Missing evidence for an intelligence command.");
    }
}
