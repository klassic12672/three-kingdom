using static Simulation.Core.WarAction;

namespace Simulation.Core;

public sealed partial class WarWorldState
{
    private static IEnumerable<EntityId> ForcesFor(WarCommandPayload r, CampaignWar? war)
    {
        if (r.ArmyId is EntityId id) return [id];
        if (war is null) return [];
        if (r.Action is BeginBattle or Resolve)
            return war.Parties.Where(p => p.ArmyId.HasValue).Select(p => p.ArmyId!.Value).Order();
        return r.Action == Fight && Party(war, r.FactionId)?.ArmyId is EntityId own ? [own] : [];
    }

    private WarPresence Observe(EntityId armyId, EntityId objective)
    {
        var post = world.Crises.Garrison(armyId);
        Require(post is not null, "No commander mandate for the requested army.");
        Require(world.Geography.TryGetArmy(armyId, out var army), "Unknown army.");
        Require(world.Characters.TryGetCharacterProfile(post.CommanderId, out var commander), "Unknown commander.");
        var path = world.Geography.FindPath(army.CurrentStopId, objective, army.TransportMode, army.FactionId);
        bool marching = army.ActiveRouteId is not null || army.PlannedRouteIds.Count != 0;
        bool ready = !marching && Free(post.CommanderId) && army.Supply > 0 && army.Supply / 3 >= army.DailySupplyDemand
            && path is { TotalCost: <= WarSystem.MaximumApproachCost };
        var force = new WarPresence(armyId, army.FactionId, army.CurrentStopId, army.Strength, army.Supply, ready,
            path?.TotalCost, ReadOnly(path?.RouteIds ?? []), commander.Condition, marching, army.TransportMode);
        return force with { Levy = world.Levies.Support(force) };
    }

    private int Grievances(EntityId attacker, EntityId defender, WarMoment when) =>
        world.Crises.GrievancesAt(attacker, defender, when) + world.Espionage.ExposuresAt(defender, attacker, when);

    private WarEvidence Sample(CampaignCommand command, WarCommandPayload r)
    {
        var war = GetWar(r.WarId);
        var terms = r.Declaration ?? war?.Declaration;
        Require(terms is not null, "Unknown war.");
        var stop = terms.ObjectiveStopId;
        var claim = terms.Ground == WarGround.ImperialMandate && r.Action == Declare
            ? world.Imperial.GetClaim(stop) : null;
        var when = new WarMoment(command.IssuedDate, command.Phase, command.Priority,
            WarSystem.EventId(command.IssuedDate, command.CommandId));
        return new(world.Geography.ControllerAt(stop), world.Geography.AcceptanceAt(stop),
            r.Action == Declare && terms.Ground == WarGround.TerritorialClaim ? world.Geography.ClaimAt(stop, r.FactionId) : null,
            claim?.AppointeeId == command.IssuingActor ? claim.ClaimId : null,
            r.Action == Declare && terms.Ground == WarGround.Retaliation ? Grievances(r.FactionId, terms.DefenderId, when) : 0,
            world.Geography.Weather, ReadOnly(ForcesFor(r, war).Select(id => Observe(id, stop))),
            claim?.AppointeeId == command.IssuingActor ? world.Imperial.AppointmentAt(stop) : null,
            r.Action == Review ? InvalidSigner(war!) : null);
    }

    private CharacterConditionAggregatePlan? PrepareCapture(WarResolvedEventPayload outcome)
    {
        if (outcome.Decision.Request.Action != Resolve || outcome.Result.Result?.Capture is not { } capture) return null;
        Require(Free(capture.CaptorId) && Free(capture.PrisonerId), "Capture requires two available commanders.");
        Require(world.Characters.TryGetCharacterProfile(capture.PrisonerId, out var character), "Missing officer.");
        var action = new EnterCharacterCustodyAction(capture.PrisonerId, character.Condition,
            CharacterCustodyStatus.Captive, capture.CaptorId);
        return world.PrepareCharacterConditionAction(CharacterConditionSystem.AuthoritativeActorId,
            new CharacterConditionActionCommandPayload(action), outcome.Decision.Date, world.Calendar.TurnIndex,
            capture.SourceCommandId, capture.SourceEventId);
    }

    private WarResolvedEventPayload Prepare(CampaignCommand command, WarCommandPayload r,
        out CharacterConditionAggregatePlan? custody)
    {
        ValidateShape(command.CommandId, command.IssuingActor, command.IssuedDate, command.Phase, r);
        if (r.Action != Review)
        {
            Require(Free(command.IssuingActor), "The issuing character is unavailable.");
            if (r.Action != Declare)
            {
                var war = GetWar(r.WarId);
                var party = war is null ? null : Party(war, r.FactionId);
                Require(war is { Active: true } && party is not null
                    && party.Role is not (WarRole.Declined or WarRole.Released) && Eligible(war, party, null)
                    && (r.Action is Fight or Withdraw
                        ? party.CommanderId == command.IssuingActor
                            && world.Crises.GetMilitaryAllegiance(command.IssuingActor) == r.FactionId
                        : GetExecutive(r.FactionId) == command.IssuingActor),
                    "No campaign decision is available to this character.");
            }
            else Require(GetExecutive(r.FactionId) == command.IssuingActor, "Only the current executive can declare war.");
            if (r.Action is AcceptPeace or RejectPeace)
                Require(HasValidProposal(r.WarId), "The proposal needs fresh signatures.");
        }

        var outcome = Reduce(new(WarSystem.Version, command.CommandId, command.IssuingActor, command.IssuedDate,
            command.Priority, r, Sample(command, r)));
        custody = PrepareCapture(outcome);
        return outcome;
    }

    internal WarResolvedEventPayload Plan(CampaignCommand command, WarCommandPayload request) =>
        Prepare(command, request, out _);

    internal static EntityId[] AffectedIds(WarResolvedEventPayload payload)
    {
        var w = payload.Result;
        var d = payload.Decision;
        HashSet<EntityId> ids = [d.ActorId, w.WarId, w.AttackerId, w.Declaration.DefenderId, w.Declaration.ObjectiveStopId];
        foreach (var p in w.Parties)
        {
            ids.Add(p.FactionId);
            if (p.CommanderId is EntityId commander) ids.Add(commander);
            if (p.ArmyId is EntityId army) ids.Add(army);
            if (p.TreatyId is EntityId treaty) ids.Add(treaty);
        }
        if (w.Setup is { } setup) ids.Add(setup.BattleId);
        if (w.Proposal is { } proposal) ids.Add(proposal.ProposalId);
        if (w.Result is { } result)
        {
            ids.Add(result.ResultId);
            ids.Add(result.ControllerId);
            if (d.Request.Action == Resolve) ids.UnionWith(result.Performance.Select(p => p.MemoryId));
        }
        return ids.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, WarResolvedEventPayload payload)
    {
        VerifyEnvelope(item, payload);
        var d = payload.Decision;
        var order = CampaignCommand.Create(d.CommandId, d.ActorId, d.Date, d.Request, item.Phase, d.Priority);
        var expected = Prepare(order, d.Request, out var custody);
        Require(Same(expected, payload) && item.AffectedIds.SequenceEqual(AffectedIds(expected)),
            "The submitted war outcome does not follow from the campaign.");

        // No mutation before all identities, field choices, custody and control have been checked.
        if (expected.Transfer is { } transfer)
        {
            var control = world.Geography.PrepareOccupation(transfer);
            world.Crises.TrackSeat(item, control);
            world.Geography.Apply(control, item.ResolutionDate);
        }
        if (custody is not null) world.CommitCharacterCondition(custody);
        Record(expected);
    }
}
