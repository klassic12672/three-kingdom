using static Simulation.Core.WarAction;
using static Simulation.Core.WarStatus;
using static Simulation.Core.WarRole;

namespace Simulation.Core;

public sealed partial class WarWorldState
{
    private static CampaignWar Replace(CampaignWar w, WarParty p) => w with
    {
        Parties = ReadOnly(w.Parties.Where(x => x.FactionId != p.FactionId).Append(p).OrderBy(x => x.FactionId)),
    };

    private static CampaignWar ClearPeace(CampaignWar w) => w.Proposal is null ? w : w with
    {
        Proposal = null,
        Parties = ReadOnly(w.Parties.Select(p => p with { PeaceSignerId = null })),
    };

    private static bool Pair(CampaignWar w, EntityId a, EntityId b) =>
        w.AttackerId == a && w.Declaration.DefenderId == b || w.AttackerId == b && w.Declaration.DefenderId == a;

    private bool Truce(EntityId a, EntityId b, CampaignDate date) => campaigns.Values.Any(w =>
        w.TruceUntil is CampaignDate until && until.CompareTo(date) > 0 && OpposingSignatories(w, a, b));

    private static bool OpposingSignatories(CampaignWar w, EntityId a, EntityId b) =>
        Pair(w, a, b) || (Party(w, a) is { PeaceSignerId: not null } left
            && Party(w, b) is { PeaceSignerId: not null } right && left.Side != right.Side);

    private CampaignWar Open(WarDecision d, WarMoment when)
    {
        var r = d.Request;
        var a = r.FactionId;
        var terms = r.Declaration!;
        var b = terms.DefenderId;
        var facts = d.Evidence;
        Require(!campaigns.ContainsKey(r.WarId) && a != b && world.Crises.WarExecutive(b, when) is not null
            && facts.ControllerId == b && !active.Values.Any(w => w.Declaration.ObjectiveStopId == terms.ObjectiveStopId
                || Opposed(w, a, b, when))
            && !Truce(a, b, d.Date) && !world.Diplomacy.PreventsWar(a, b, when),
            "The objective, a truce or an existing agreement prevents this declaration.");
        Require(terms.Ground switch
        {
            WarGround.Conquest => true,
            WarGround.TerritorialClaim => facts.Claim is ClaimStrength.Pressed or ClaimStrength.Strong,
            WarGround.ImperialMandate => facts.AppointmentId.HasValue,
            WarGround.Retaliation => facts.Grievances > 0,
            _ => false,
        }, "The declared ground for war is unsupported.");
        var parties = new WarParty[]
        {
            new(a, WarSide.Attack, Principal, WarAim.SecureSeat, null, null, null, FieldOrder.Undecided, null),
            new(b, WarSide.Defense, Principal, WarAim.HoldSeat, null, null, null, FieldOrder.Undecided, null),
        };
        return new(WarSystem.Version, r.WarId, 1, Mobilizing, a, terms, d.Date, After(d.Date, WarSystem.CampaignDays),
            ReadOnly(parties.OrderBy(p => p.FactionId)), null, null, null, null, null);
    }

    private WarResolvedEventPayload Reduce(WarDecision d)
    {
        var r = d.Request;
        ValidateDecision(d);
        var when = WarMoment.Of(d);
        if (r.Action == Declare) return new(d, Open(d, when), null);
        var current = GetWar(r.WarId);
        Require(current is { Active: true } && current.Revision == r.ExpectedRevision
            && current.ExpiresOn.CompareTo(d.Date) >= 0, "Closed, expired or stale war order.");
        var w = current with { Revision = current.Revision + 1 };
        var reason = EndReason(current, d.Date, d.Evidence.ControllerId, when);
        if (r.Action == Review)
        {
            Require(r.FactionId == w.AttackerId && (reason.HasValue || d.Evidence.InvalidSignerId is not null),
                "Unnecessary campaign review.");
            if (!reason.HasValue) return new(d, ClearPeace(w), null);
            bool peace = reason == WarExit.TreatyPeace;
            // A bilateral agreement stops the fighting but cannot settle for an ally.
            if (peace && w.Parties.Any(p => !IsPrincipal(w, p.FactionId)
                    && p.Role == Committed && Eligible(w, p, when)))
                return new(d, ClearPeace(w) with { Status = Armistice }, null);
            WarSeatTransfer? retain = peace && w.Result?.Winner == WarSide.Attack
                ? new(w.Declaration.ObjectiveStopId, Controller(w), Controller(w), false) : null;
            return new(d, ClearPeace(w) with
            {
                Status = peace ? Settled : Lapsed, Exit = reason,
                TruceUntil = peace ? After(d.Date, WarSystem.TruceDays) : null,
            }, retain);
        }
        Require(reason is null, "This campaign needs a closing review.");
        var party = Party(w, r.FactionId);
        Require(party is not null, "The faction is not a party to this war.");
        bool leader = IsPrincipal(w, r.FactionId);

        if (r.Action is ProposePeace or AcceptPeace or RejectPeace)
            return Negotiate(d, w, party, when);

        if (w.Status == Engaged)
        {
            Require(w.Setup is not null && r.BattleId == w.Setup.BattleId, "Wrong engagement.");
            if (r.Action == Resolve)
            {
                Require(leader, "Only a principal may request resolution.");
                return ResolveBattle(d, w, when);
            }
            Require(r.Action is Fight or Withdraw && party.CommanderId == d.ActorId
                && party.Order == FieldOrder.Undecided && d.Date.CompareTo(w.Setup.OrdersDue) <= 0
                && Eligible(w, party, when) && world.Crises.FlagAt(party.ArmyId!.Value, when) == party.FactionId,
                "Only a current commander can issue one decision for their own force.");
            return new(d, Replace(w, party with { Order = r.Action == Fight ? FieldOrder.Fight : FieldOrder.Withdraw }), null);
        }

        Require(w.Status == Mobilizing, "The field outcome is final. Negotiate a settlement.");
        w = ClearPeace(w);
        party = Party(w, r.FactionId)!;
        switch (r.Action)
        {
            case CallAlly:
                var ally = r.AllyId!.Value;
                const string unavailable = "The proposed call is unavailable.";
                Require(leader && w.Parties.Count < WarSystem.MaxParties && Party(w, ally) is null
                    && world.Crises.WarExecutive(ally, when) is not null, unavailable);
                var invitation = new WarParty(ally, party.Side, Invited, WarAim.Assist, r.TreatyId, null, null,
                    FieldOrder.Undecided, null);
                Require(Eligible(w, invitation, when) && !EnemyConflict(w, invitation, d.Date, when), unavailable);
                // Each side may use one charter alongside ordinary alliances. Never choose
                // conflicting prisoner policies or territorial awards by faction sort order.
                var proposed = world.Diplomacy.TreatyAt(r.TreatyId!.Value, when)?.Terms.Coalition;
                if (proposed is not null)
                    Require(!w.Parties.Any(p => p.Side == party.Side && p.Role is Invited or Committed
                        && p.TreatyId is EntityId existing && existing != r.TreatyId
                        && world.Diplomacy.TreatyAt(existing, when)?.Terms.Coalition is not null), unavailable);
                w = Replace(w, invitation);
                break;
            case Decline:
                Require(party.Role == Invited && Eligible(w, party, when), "No outstanding call.");
                w = Replace(w, party with { Role = Declined });
                break;
            case Commit:
            case Join:
                Require(r.Action == Commit ? leader && party.Role == Principal
                    : party.Role == Invited && Eligible(w, party, when) && !EnemyConflict(w, party, d.Date, when),
                    "A principal must commit its own army and an ally must answer a valid call.");
                var contingent = d.Evidence.Forces.Single();
                Require(contingent.Available && contingent.FactionId == party.FactionId
                    && !active.Values.Any(other => other.Status is Mobilizing or Engaged
                        && other.Parties.Any(p => p.ArmyId == r.ArmyId)), "The force is not available for this campaign.");
                if (r.Action == Join)
                {
                    var charter = world.Diplomacy.TreatyAt(party.TreatyId!.Value, when)?.Terms.Coalition;
                    Require(r.Aim == WarAim.Assist || (r.Aim == WarAim.ClaimSeat && party.Side == WarSide.Attack
                        && charter?.AwardFactionId == party.FactionId && !w.Parties.Any(p => p.Aim == WarAim.ClaimSeat)),
                        "The proposed objective exceeds the ally's agreed role.");
                }
                w = Replace(w, party with
                {
                    Role = Committed, ArmyId = contingent.ArmyId, Aim = r.Aim ?? party.Aim,
                    CommanderId = world.Crises.Garrison(contingent.ArmyId)!.CommanderId,
                });
                break;
            case StandDown:
                var departing = r.AllyId is EntityId guest ? Party(w, guest) : party;
                Require(departing is not null && (r.AllyId.HasValue
                    ? leader && !IsPrincipal(w, departing.FactionId) && departing.Side == party.Side
                        && (departing.Role == Invited || departing.Role == Committed && !Eligible(w, departing, when))
                    : departing.Role == Committed), "The faction cannot dismiss another member's force.");
                w = Replace(w, departing with
                {
                    Role = IsPrincipal(w, departing.FactionId) ? Principal : Released,
                    ArmyId = null, CommanderId = null, Aim = IsPrincipal(w, departing.FactionId) ? departing.Aim : WarAim.Assist,
                });
                break;
            case BeginBattle:
                Require(leader && w.Parties.All(p => p.Role is Committed or Declined or Released),
                    "Each principal must commit and each invitation must be answered.");
                w = w with { Status = Engaged, Setup = Muster(w, d, when) };
                break;
            default:
                throw new SimulationValidationException("Invalid mobilization order.");
        }
        return new(d, w, null);
    }

    private bool EnemyConflict(CampaignWar w, WarParty candidate, CampaignDate date, WarMoment when) =>
        w.Parties.Any(p => p.Side != candidate.Side && p.Role is Principal or Committed
            && (Truce(candidate.FactionId, p.FactionId, date)
                || PeaceBetween(candidate, p.FactionId, when)
                || active.Values.Any(other => other.WarId != w.WarId && Opposed(other, candidate.FactionId, p.FactionId, when))));

    private WarResolvedEventPayload Negotiate(WarDecision d, CampaignWar w, WarParty party, WarMoment when)
    {
        var r = d.Request;
        Require(w.Status is Mobilizing or Aftermath or Armistice && party.Role is Principal or Committed
            && Eligible(w, party, when), "Only current belligerents can negotiate outside battle.");
        bool valid = w.Proposal is not null && w.Parties.All(p => p.PeaceSignerId is null
            || p.PeaceSignerId == world.Crises.WarExecutive(p.FactionId, when));
        if (r.Action == ProposePeace)
        {
            Require(IsPrincipal(w, r.FactionId) && !valid, "A principal must propose fresh terms.");
            var proposal = StableId.Hash("peace", "settlement.v1", r.WarId.Value, d.CommandId.Value);
            var next = ClearPeace(w) with { Proposal = new(proposal, r.FactionId, r.Terms!.Value, d.Date) };
            return new(d, Replace(next, party with { PeaceSignerId = d.ActorId }), null);
        }
        Require(valid, "There are no current peace terms.");
        if (r.Action == RejectPeace) return new(d, ClearPeace(w), null);
        Require(party.PeaceSignerId is null, "Already signed.");
        w = Replace(w, party with { PeaceSignerId = d.ActorId });
        if (!w.Parties.All(p => p.Role is Invited or Declined or Released
            || !Eligible(w, p, when) || p.PeaceSignerId.HasValue)) return new(d, w, null);
        var owner = Controller(w);
        var destination = w.Proposal!.Terms == PeaceTerms.RestoreDefender ? w.Declaration.DefenderId : owner;
        WarSeatTransfer? settlement = w.Result?.Winner == WarSide.Attack
            ? new(w.Declaration.ObjectiveStopId, owner, destination, false) : null;
        return new(d, w with { Status = Settled, Exit = WarExit.Peace, TruceUntil = After(d.Date, WarSystem.TruceDays) }, settlement);
    }
}
