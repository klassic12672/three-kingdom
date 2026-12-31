namespace Simulation.Core;

public sealed partial class EconomyWorldState
{
    internal readonly record struct Step(WarMoment Point, EconomicPolicySetEventPayload? Policy,
        EconomyClosedEventPayload? Closing);

    internal IEnumerable<Step> Timeline(EconomyWorldSnapshot snapshot)
    {
        if (!started.HasValue) yield break;
        var expected = started.Value;
        int index = 0;
        foreach (var receipt in snapshot.Closings)
        {
            Require(receipt is { ContractVersion: EconomySystem.Version, Checksum.Length: 64 }
                && receipt.Period == expected && world.Calendar.Date.DaysSince(expected.Date) >= expected.DaysInCurrentTurn,
                "Missing, duplicated or out-of-date fiscal close.");
            var close = At(expected);
            while (index < snapshot.Policies.Count)
            {
                var p = snapshot.Policies[index];
                Require(p is { ContractVersion: EconomySystem.Version, Request: not null,
                    CommandId.IsValid: true, Date.IsValid: true } && p.Date.CompareTo(expected.Date) >= 0,
                    "Invalid economic policy history.");
                if (p.Date.CompareTo(close.Date) > 0) break;
                index++;
                yield return new(At(p), p, null);
            }
            yield return new(close, null, receipt);
            expected = expected.NextTurn();
        }
        Require(index == snapshot.Policies.Count && expected == world.Calendar && next == expected,
            "Economic history does not end at the campaign calendar.");
    }

    internal void RestoreStep(Step step, Func<EntityId, PopulationSeat> read, Action<EntityId, long> write)
    {
        if (step.Policy is { } p)
        {
            var r = p.Request;
            var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, r, step.Point.Phase, p.Priority);
            CheckOrder(command, r);
            Require((world.Crises.WarExecutive(r.FactionId, step.Point) == p.ActorId
                    || CurrentMandate(byLocality[r.LocalityId]).Allows(p.ActorId, r))
                && world.Characters.TryGetCharacterProfile(p.ActorId, out var profile)
                && profile.BirthDate.CompareTo(p.Date) <= 0
                && (!world.CharacterSuccessions.TryGetResolutionForSubject(p.ActorId, out var death)
                    || death.ResolutionDate.CompareTo(p.Date) >= 0), "Unauthorized historical policy.");
            ValidatePolicy(r);
            RecordPolicy(p);
        }
        else
        {
            var receipt = step.Closing!;
            Commit(Calculate(receipt.Period, read), receipt, write);
        }
    }

    internal void ValidateMergedHistory(WarMoment? last)
    {
        Require(closings.Count == 0 || last == At(closings[^1].Period),
            "The fiscal close must follow all population and seat changes.");
    }

    internal void ValidateLastEvent(WorldSnapshot snapshot)
    {
        if (closings.Count == 0)
        {
            Require(snapshot.LastEventPhase != ResolutionPhase.Economy, "Unexpected economic close.");
            return;
        }
        var point = At(closings[^1].Period);
        Require(snapshot.LastEventDate == point.Date && snapshot.LastEventId == point.EventId
            && snapshot.LastEventPhase == point.Phase && snapshot.LastEventPriority == point.Priority,
            "The last economic close does not match the event cursor.");
    }

    private static void VerifyPolicyEnvelope(CampaignEvent item, EconomicPolicySetEventPayload p)
    {
        Require(p is { ContractVersion: EconomySystem.Version, Request: not null, CommandId.IsValid: true, Date.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Incorrect fiscal policy event identity.");
    }

    private void VerifyCloseEnvelope(CampaignEvent item, EconomyClosedEventPayload receipt)
    {
        Require(receipt is { ContractVersion: EconomySystem.Version, Period.Date.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.ResolutionDate.IsValid
            && item.CausalId == EconomySystem.CloseId(item.ResolutionDate)
            && item.ResolutionDate.DaysSince(receipt.Period.Date) == receipt.Period.DaysInCurrentTurn - 1
            && At(receipt.Period) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedLocalities()),
            "Invalid economic close event.");
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        Dictionary<EntityId, CampaignCommand> retained = [];
        var decisions = policies.ToDictionary(p => At(p).EventId);
        var receipts = closings.ToDictionary(p => At(p.Period).EventId);
        foreach (var order in envelope.DiagnosticCommands)
        {
            if (order.Validation is { IsValid: false, Issues.Count: > 0 }) continue;
            if (order.Payload is not (EconomicPolicyCommandPayload or EconomyCloseCommandPayload))
            {
                Require(order.Phase != ResolutionPhase.Economy, "Invalid closing diagnostic.");
                continue;
            }
            Require(order.ContractVersion == ContractVersions.CampaignCommand && order.IssuedDate.IsValid
                && order.CommandId.IsValid && order.Validation is { IsValid: true, Issues.Count: 0 },
                "Invalid economic order diagnostic.");
            EntityId eventId;
            if (order.Payload is EconomyCloseCommandPayload close)
            {
                eventId = EconomySystem.CloseEventId(order.IssuedDate);
                Require(order.Phase == ResolutionPhase.Economy && order.IssuingActor == EconomySystem.CloseActor
                    && order.Priority == 0 && order.CommandId == EconomySystem.CloseId(order.IssuedDate)
                    && receipts.TryGetValue(eventId, out var expected) && close.Period == expected.Period,
                    "Invalid automatic economic order.");
            }
            else
            {
                eventId = EconomySystem.PolicyEventId(order.IssuedDate, order.CommandId);
                var policy = (EconomicPolicyCommandPayload)order.Payload;
                Require(order.Phase == ResolutionPhase.Commands && order.IssuingActor.IsValid
                    && policy.FactionId.IsValid && byLocality.ContainsKey(policy.LocalityId)
                    && policy.TaxPermille is >= 0 and <= EconomySystem.MaximumTaxPermille && policy.ExpectedRevision >= 0,
                    "Invalid policy diagnostic.");
                if (decisions.TryGetValue(eventId, out var prior))
                    Require(prior.ActorId == order.IssuingActor && prior.Request == policy && prior.Priority == order.Priority,
                        "A recorded tax decision conflicts with its order.");
            }
            Require(retained.TryAdd(eventId, order), "Duplicated economic order.");
        }
        foreach (var pending in envelope.Snapshot.PendingCommands.Where(c => c.Payload is EconomicPolicyCommandPayload))
        {
            if (retained.Remove(EconomySystem.PolicyEventId(pending.IssuedDate, pending.CommandId), out var order))
                Require(order.IssuingActor == pending.IssuingActor && order.Priority == pending.Priority
                    && Equals(order.Payload, pending.Payload), "Inconsistent pending tax policy.");
        }

        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents)
        {
            if (retained.Remove(item.EventId, out var order))
                Require(order.CommandId == item.CausalId && item.ResolutionDate == order.IssuedDate
                    && item.Priority == order.Priority && item.Phase == order.Phase
                    && item.Payload is EconomyClosedEventPayload or EconomicPolicySetEventPayload or CommandCancelledEventPayload,
                    "Economic event does not match its order.");
            switch (item.Payload)
            {
                case EconomicPolicySetEventPayload p:
                    VerifyPolicyEnvelope(item, p);
                    Require(seen.Add(item.EventId) && decisions.GetValueOrDefault(item.EventId) == p,
                        "Retained policy differs from economic history.");
                    break;
                case EconomyClosedEventPayload c:
                    VerifyCloseEnvelope(item, c);
                    Require(seen.Add(item.EventId) && receipts.GetValueOrDefault(item.EventId) == c,
                        "Retained close differs from economic history.");
                    break;
                default:
                    Require(item.Phase != ResolutionPhase.Economy && !decisions.ContainsKey(item.EventId)
                        && !receipts.ContainsKey(item.EventId), "A completed economic action cannot be cancelled.");
                    break;
            }
        }
        Require(!retained.Values.Any(c => c.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit), "Missing economic outcome.");
    }
}
