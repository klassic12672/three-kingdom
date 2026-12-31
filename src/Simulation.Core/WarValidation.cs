using static Simulation.Core.WarAction;

namespace Simulation.Core;

public sealed partial class WarWorldState
{
    private void ValidateShape(EntityId source, EntityId actor, CampaignDate date, ResolutionPhase phase, WarCommandPayload r)
    {
        Require(source.IsValid && actor.IsValid && date.IsValid && Enum.IsDefined(r.Action)
            && r.FactionId.IsValid && r.WarId.IsValid && r.WarId.Value.StartsWith("war:", StringComparison.Ordinal)
            && (r.Action == Declare ? r.ExpectedRevision == 0 : r.ExpectedRevision is > 0 and < long.MaxValue)
            && (r.Action == Declare) == (r.Declaration is not null)
            && (r.Action is Join or Commit) == r.ArmyId.HasValue
            && (r.Action == CallAlly) == r.TreatyId.HasValue
            && (r.Action == StandDown || (r.Action == CallAlly) == r.AllyId.HasValue)
            && (r.Action == Join) == r.Aim.HasValue
            && (r.Action is Fight or Withdraw or Resolve) == r.BattleId.HasValue
            && (r.Action == ProposePeace) == r.Terms.HasValue
            && r.ArmyId is not { IsValid: false } && r.TreatyId is not { IsValid: false }
            && r.AllyId is not { IsValid: false } && r.BattleId is not { IsValid: false }
            && (!r.Terms.HasValue || Enum.IsDefined(r.Terms.Value)) && (!r.Aim.HasValue || Enum.IsDefined(r.Aim.Value)),
            "Malformed campaign war order.");
        if (r.Action == Review)
        {
            Require(phase == ResolutionPhase.WarReview && actor == WarSystem.ReviewActor
                && source == WarSystem.ReviewId(date, r.WarId), "Invalid campaign review identity.");
            return;
        }
        Require(phase == ResolutionPhase.Commands && !source.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && world.Characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0,
            "Invalid war command actor or phase.");
        if (r.Declaration is { } declaration)
        {
            Require(declaration.ContractVersion == WarSystem.Version && declaration.DefenderId.IsValid
                && Enum.IsDefined(declaration.Ground) && world.Geography.Graph.TryGetStop(declaration.ObjectiveStopId, out _)
                && r.WarId == WarSystem.WarId(r.FactionId, source), "Invalid war declaration or objective.");
        }
    }

    private void ValidateForce(WarPresence f, EntityId stop, WarMoment when)
    {
        Require(world.Geography.TryGetArmy(f.ArmyId, out var army) && f.Strength == world.Geography.StrengthAt(army, when) && f.Supply >= 0
            && (f.Levy is null || f.Levy is { ContractVersion: LevySystem.Version, LocalityId.IsValid: true,
                Strength: > 0 and <= LevySystem.MaximumCapacity } && f.Levy.Strength <= int.MaxValue - f.Strength)
            && f.FactionId == world.Crises.FlagAt(f.ArmyId, when)
            && world.Geography.Graph.TryGetStop(f.StopId, out _) && Enum.IsDefined(f.Mode)
            && f.Supply >= army.Supply && (army.DailySupplyDemand != 0 || f.Supply == army.Supply)
            && (!lastSupply.TryGetValue(f.ArmyId, out var previous) || f.Supply <= previous)
            && f.CommanderCondition is not null && Enum.IsDefined(f.CommanderCondition.VitalStatus)
            && Enum.IsDefined(f.CommanderCondition.CustodyStatus) && Enum.IsDefined(f.CommanderCondition.HealthStatus)
            && (f.CommanderCondition.HealthStatus != CharacterHealthStatus.Critical || f.CommanderCondition.IsIncapacitated)
            && ((f.CommanderCondition.CustodyStatus == CharacterCustodyStatus.Free) == (f.CommanderCondition.CustodianId is null))
            && (f.CommanderCondition.CustodianId is not EntityId keeper || world.Characters.TryGetCharacterProfile(keeper, out _)), "Invalid army or allegiance at the time of the order.");
        var path = world.Geography.FindPath(f.StopId, stop, f.Mode, f.FactionId);
        bool ready = !f.Marching && f.Supply > 0 && f.Supply / 3 >= army.DailySupplyDemand
            && f.CommanderCondition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free } && path is { TotalCost: <= WarSystem.MaximumApproachCost };
        Require(ready == f.Available && f.ApproachCost == path?.TotalCost && f.Routes.SequenceEqual(path?.RouteIds ?? []),
            "Invalid approach or readiness evidence.");
        var commander = world.Crises.Garrison(f.ArmyId)!.CommanderId;
        Require(f.CommanderCondition.CustodianId != commander && (!prisoners.TryGetValue(commander, out var prisoner)
            || f.CommanderCondition.CustodianId == prisoner.Capture.CaptorId), "Invalid commander custody.");
        if (f.Available) CheckLife(commander, when.Date);
    }

    private void CheckLife(EntityId actor, CampaignDate date)
    {
        Require(world.Characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0
            && (person.Condition.VitalStatus == CharacterVitalStatus.Alive
                || !world.CharacterSuccessions.TryGetResolutionForSubject(actor, out var death)
                || death.ResolutionDate.CompareTo(date) >= 0), "The decision falls outside the actor's lifetime.");
    }

    private void ValidateDecision(WarDecision d)
    {
        var r = d.Request;
        var evidence = d.Evidence;
        Require(d.ContractVersion == WarSystem.Version && d.CommandId.IsValid && !sources.Contains(d.CommandId)
            && d.Date.IsValid && evidence.ControllerId is not { IsValid: false } && evidence.Acceptance is >= 0 and <= 1_000
            && evidence.Weather == world.Geography.Weather && (r.Action != Review || d.Priority == 0),
            "Invalid war decision or duplicated source.");
        var when = WarMoment.Of(d);
        ValidateShape(d.CommandId, d.ActorId, d.Date, when.Phase, r);
        Require(ledger.Count == 0 || WarMoment.Of(ledger[^1].Decision).CompareTo(when) < 0,
            "War decisions are out of order.");
        var prior = GetWar(r.WarId);
        if (evidence.InvalidSignerId is EntityId invalid)
            Require(r.Action == Review && prior?.Proposal is not null && prior.Parties.Any(p => p.PeaceSignerId == invalid),
                "Invalid withdrawn signature evidence.");
        var goal = r.Declaration ?? prior?.Declaration;
        Require(goal is not null, "Missing declaration.");
        var stop = goal.ObjectiveStopId;
        Require(!controllers.TryGetValue(stop, out var current) || current == evidence.ControllerId,
            "The recorded controller differs from the territorial history.");
        if (r.Action != Review)
        {
            CheckLife(d.ActorId, d.Date);
            if (r.Action is not (Fight or Withdraw))
                Require(world.Crises.WarExecutive(r.FactionId, when) == d.ActorId,
                    "The executive mandate does not cover this decision.");
        }
        if (r.Declaration is { Ground: WarGround.ImperialMandate })
            world.Imperial.ValidateAppointmentEvidence(stop, d.ActorId, d.Date, evidence.AppointmentId, evidence.Appointment);
        else Require(evidence.AppointmentId is null && evidence.Appointment is null, "Unexpected appointment evidence.");
        Require((r.Declaration?.Ground == WarGround.TerritorialClaim || !evidence.Claim.HasValue)
            && evidence.Grievances == (r.Declaration?.Ground == WarGround.Retaliation
                ? Grievances(r.FactionId, goal.DefenderId, when) : 0), "Unsubstantiated grounds for war.");
        Require(evidence.Forces.Select(f => f.ArmyId).SequenceEqual(ForcesFor(r, prior)),
            "The recorded armies do not match the registered parties.");
        foreach (var f in evidence.Forces) ValidateForce(f, stop, when);
        if (r.Action == Fight) Require(evidence.Forces is [{ Available: true }], "This force cannot take the field.");
    }

    internal void ValidatePending(CampaignCommand order, WarCommandPayload r, CampaignDate today)
    {
        Require(order.Phase == ResolutionPhase.Commands && r.Action != Review && order.IssuedDate.CompareTo(today) >= 0
            && order.Validation is { IsValid: true, Issues.Count: 0 } && !sources.Contains(order.CommandId),
            "Invalid pending war command.");
        ValidateShape(order.CommandId, order.IssuingActor, order.IssuedDate, order.Phase, r);
        if (r.Action != Declare)
        {
            var atIssue = ledger.FirstOrDefault(x => x.Result.WarId == r.WarId && x.Result.Revision == r.ExpectedRevision)?.Result;
            Require(atIssue is { Active: true } && Party(atIssue, r.FactionId) is not null,
                "A queued decision references an unknown campaign revision.");
            var party = Party(atIssue, r.FactionId)!;
            Require(r.Action switch
            {
                Fight or Withdraw => party.CommanderId == order.IssuingActor && party.Order == FieldOrder.Undecided
                    && atIssue.Setup?.BattleId == r.BattleId && atIssue.Status == WarStatus.Engaged,
                Resolve => atIssue.Setup?.BattleId == r.BattleId && atIssue.Status == WarStatus.Engaged
                    && IsPrincipal(atIssue, r.FactionId),
                Join or Decline => party.Role == WarRole.Invited && atIssue.Status == WarStatus.Mobilizing,
                AcceptPeace or RejectPeace => atIssue.Proposal is not null,
                ProposePeace => IsPrincipal(atIssue, r.FactionId) && atIssue.Status != WarStatus.Engaged,
                Commit or BeginBattle or CallAlly => IsPrincipal(atIssue, r.FactionId) && atIssue.Status == WarStatus.Mobilizing,
                StandDown => atIssue.Status == WarStatus.Mobilizing,
                _ => false,
            }, "The queued action was unavailable at this revision.");
        }
        if (r.Action is not (Fight or Withdraw))
            Require(world.Crises.WasExecutive(r.FactionId, order.IssuingActor), "No authority for a pending war order.");
        if (r.ArmyId is EntityId unit) Require(world.Crises.Garrison(unit) is not null, "Missing military mandate.");
    }

    private static void VerifyEnvelope(CampaignEvent item, WarResolvedEventPayload payload)
    {
        var d = payload.Decision;
        Require(d is { Request: not null, Evidence: not null } && d.Date.IsValid && d.CommandId.IsValid
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == d.CommandId
            && item.AffectedIds is not null && WarMoment.Of(d) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId),
            "The war event lacks its authoritative source.");
    }
}
