using static Simulation.Core.FieldDisposition;
using static Simulation.Core.WarSide;

namespace Simulation.Core;

public sealed partial class WarWorldState
{
    private PoliticalBattleSetup Muster(CampaignWar war, WarDecision d, WarMoment when)
    {
        var stop = war.Declaration.ObjectiveStopId;
        var site = world.Geography.Graph.GetBattleLocation(stop, d.Evidence.Weather);
        var location = site with
        {
            Fronts = ReadOnly(site.Fronts),
            ReinforcementRoutes = ReadOnly(site.ReinforcementRoutes),
        };
        List<PoliticalBattleContingent> forces = [];
        foreach (var party in war.Parties.Where(p => p.Role == WarRole.Committed))
        {
            var force = d.Evidence.Forces.Single(f => f.ArmyId == party.ArmyId);
            Require(Eligible(war, party, when) && force.Available && force.FactionId == party.FactionId
                && world.Crises.Garrison(force.ArmyId)?.CommanderId == party.CommanderId
                && !EnemyConflict(war, party, d.Date, when), "A commitment has lost its mandate, access or allied backing.");
            var charter = party.TreatyId is EntityId id ? world.Diplomacy.TreatyAt(id, when)?.Terms.Coalition : null;
            forces.Add(new(party.FactionId, force.ArmyId, party.CommanderId!.Value, party.Side, party.Aim,
                party.TreatyId, charter?.CoalitionId, force.StopId, force.CombinedStrength, force.Supply,
                force.ApproachCost!.Value, force.Routes));
        }
        Require(forces.Any(f => f.Side == Attack) && forces.Any(f => f.Side == Defense),
            "Both sides must be represented.");
        var battle = StableId.Hash("battle", "political_setup.v1", war.WarId.Value, d.CommandId.Value);
        return new(WarSystem.Version, battle, war.WarId, d.Date, After(d.Date, WarSystem.OrderDays), location,
            ReadOnly(forces.OrderBy(f => f.FactionId)));
    }

    private (FieldDisposition Disposition, WarSide? Side) Participation(CampaignWar w, WarParty p,
        WarPresence force, WarMoment when)
    {
        if (p.Order == FieldOrder.Withdraw) return (Withdrew, null);
        if (force.FactionId != p.FactionId)
        {
            // Only a change of actual military allegiance can turn a force. A rival's
            // offered service, claim or troop order is insufficient.
            var receiver = Party(w, force.FactionId);
            return (Defected, p.Order == FieldOrder.Fight && force.Available && receiver is { Role: WarRole.Committed }
                && receiver.Side != p.Side && Eligible(w, receiver, when) ? receiver.Side : null);
        }
        if (!Eligible(w, p, when) || (!IsPrincipal(w, p.FactionId) && w.Parties.Any(other =>
            other.Side != p.Side && other.Role == WarRole.Committed && Eligible(w, other, when)
            && PeaceBetween(p, other.FactionId, when)))) return (TreatyExit, null);
        if (!force.Available) return (Unavailable, null);
        if (p.Order == FieldOrder.Fight) return (Fought, p.Side);
        Require(when.Date.CompareTo(w.Setup!.OrdersDue) >= 0, "A commander has not answered.");
        return (Withdrew, null);
    }

    private WarResolvedEventPayload ResolveBattle(WarDecision d, CampaignWar w, WarMoment when)
    {
        var setup = w.Setup!;
        var resultId = StableId.Hash("battle_result", "political_result.v1", setup.BattleId.Value, d.CommandId.Value);
        List<PoliticalBattlePerformance> rows = [];
        foreach (var unit in setup.Contingents)
        {
            var p = Party(w, unit.FactionId)!;
            var force = d.Evidence.Forces.Single(f => f.ArmyId == unit.ArmyId);
            var (disposition, side) = Participation(w, p, force, when);
            rows.Add(new(unit.FactionId, unit.CommanderId, unit.ArmyId, unit.Side, side, disposition,
                side.HasValue ? force.CombinedStrength : 0, 0, StableId.Hash("memory", "campaign_service.v1",
                    resultId.Value, unit.CommanderId.Value)));
        }
        long attack = rows.Where(r => r.FightingSide == Attack).Sum(r => (long)r.StrengthCommitted);
        long defense = rows.Where(r => r.FightingSide == Defense).Sum(r => (long)r.StrengthCommitted);
        if (defense > 0) defense += d.Evidence.Acceptance;
        var victor = attack > defense ? Attack : Defense;
        var performances = ReadOnly(rows.Select(row => row with
        {
            PrestigeChange = row.Disposition switch
            {
                Fought => row.FightingSide == victor ? 2 : -1,
                Defected => -2,
                Withdrew => -1,
                _ => 0,
            },
        }));

        // A charter's nominee must have joined for this objective and actually fought.
        var beneficiary = rows.SingleOrDefault(p => p.FightingSide == Attack && p.Disposition == Fought
            && Party(w, p.FactionId)!.Aim == WarAim.ClaimSeat);
        var holder = victor == Defense ? w.Declaration.DefenderId : beneficiary?.FactionId ?? w.AttackerId;
        var prisoner = rows.SingleOrDefault(p => p.FactionId != PrincipalOf(w, victor)
            && IsPrincipal(w, p.FactionId) && p.Disposition == Fought);
        var captor = rows.Where(p => p.FightingSide == victor)
            .OrderByDescending(p => p.StrengthCommitted).ThenBy(p => p.ArmyId).FirstOrDefault();
        OfficerCapture? capture = null;
        if (prisoner is not null && captor is not null)
        {
            var principal = rows.Single(p => p.FactionId == PrincipalOf(w, victor));
            var charter = setup.Contingents.Where(c => c.Side == victor && c.CoalitionId.HasValue
                    && rows.Any(p => p.ArmyId == c.ArmyId && p.Disposition == Fought))
                .Select(c => world.Diplomacy.TreatyAt(c.TreatyId!.Value, when)?.Terms.Coalition).FirstOrDefault();
            if (charter?.Captives != CaptivePolicy.CaptorKeeps && principal.FightingSide == victor) captor = principal;
            if (charter?.Captives != CaptivePolicy.Exchange)
            {
                var source = StableId.Hash("command", "campaign_custody.v1", resultId.Value, prisoner.CommanderId.Value);
                capture = new(prisoner.CommanderId, captor.CommanderId, source,
                    CharacterConditionIds.DeriveActionEventId(d.Date, source));
            }
        }

        var result = new PoliticalBattleResult(WarSystem.Version, resultId, setup.BattleId, d.Date, victor, attack,
            defense, performances, capture, holder);
        var transfer = victor == Attack
            ? new WarSeatTransfer(w.Declaration.ObjectiveStopId, w.Declaration.DefenderId, holder, true) : null;
        return new(d, w with { Status = WarStatus.Aftermath, Result = result }, transfer);
    }
}
