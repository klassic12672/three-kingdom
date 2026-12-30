using static Simulation.Core.DiplomaticAction;
using static Simulation.Core.ObligationStatus;
using static Simulation.Core.TreatyClauseKind;
using static Simulation.Core.TreatyStatus;

namespace Simulation.Core;

public sealed partial class DiplomaticWorldState
{
    private static TreatyObligation End(TreatyObligation o, ObligationStatus status) =>
        o with { Status = status, DueOn = null };

    private static TreatyAgreement Close(TreatyAgreement a, TreatyStatus status) => a with
    {
        Status = status,
        Obligations = Array.AsReadOnly(a.Obligations.Select(o => o.Status is Binding or Contingent or Proposed
            ? End(o, Released) : o).ToArray()),
    };

    private bool ToPool(TreatyClause clause) => clause.Kind == WarContribution
        || (clause.Kind == Guarantee && clauseOwners[clause.SubjectId!.Value].Clause.Kind == WarContribution);

    private TreatyAgreement Execute(TreatyAgreement before, DiplomaticEntry entry, out TreatyClause? payment)
    {
        var r = entry.Request;
        var members = before.Parties.ToArray();
        var promises = before.Obligations.ToArray();
        var charter = before.Terms.Coalition;
        long pool = before.CoalitionFund;
        int cohesion = before.Cohesion;
        int party = Array.FindIndex(members, p => p.FactionId == r.FactionId);
        int index = Array.FindIndex(promises, o => o.Clause.ClauseId == r.ClauseId);
        var status = Active;
        payment = null;

        switch (r.Action)
        {
            case Review:
                Require(entry.UnavailableFactionId is null, "An active treaty cannot be cancelled as a proposal.");
                ApplyHandoffs(entry, members, promises);
                for (int i = 0; i < promises.Length; i++)
                {
                    if (promises[i].DueOn == entry.Date) promises[i] = End(promises[i], Breached);
                }
                break;
            case Pay:
            case Acknowledge:
            case Repudiate:
                Require(index >= 0 && promises[index].Status == Binding, "The obligation is not outstanding.");
                var clause = promises[index].Clause;
                if (r.Action == Acknowledge)
                {
                    Require(clause.ToFactionId == r.FactionId && clause.Kind is Marriage or Hostage or PrisonerExchange,
                        "Only the beneficiary can acknowledge a personal undertaking.");
                }
                else
                {
                    Require(clause.FromFactionId == r.FactionId, "A party can only perform or break its own promise.");
                    if (r.Action == Pay)
                    {
                        Require(clause.Amount > 0 && GetBalance(r.FactionId) >= clause.Amount, "Insufficient funds or invalid payment.");
                        payment = clause;
                        if (ToPool(clause)) pool += clause.Amount;
                    }
                }
                promises[index] = End(promises[index], r.Action == Repudiate ? Breached : Fulfilled);
                break;
            case Withdraw:
            case SeparatePeace:
                bool separate = r.Action == SeparatePeace;
                var rule = charter?.Withdrawal ?? WithdrawalRule.AfterContribution;
                bool debt = promises.Any(o => o.Status == Binding && o.Clause.FromFactionId == r.FactionId && o.Clause.Amount > 0);
                bool contributed = promises.Where(o => o.Clause.FromFactionId == r.FactionId && o.Clause.Kind == WarContribution)
                    .All(o => o.Status == Fulfilled);
                bool prohibited = promises.Any(o => o.Status == Binding && o.Clause.FromFactionId == r.FactionId
                    && o.Clause.Kind == NoSeparatePeace);
                Require(separate ? charter is not null && r.FactionId != charter.LeaderFactionId
                        && (rule != WithdrawalRule.JointPeaceOnly || prohibited)
                    : rule == WithdrawalRule.Free || (rule == WithdrawalRule.AfterContribution && !debt && contributed),
                    "The withdrawal terms require performance or joint peace.");
                members[party] = members[party] with { Withdrew = true };
                cohesion -= 20;
                for (int i = 0; i < promises.Length; i++)
                {
                    var o = promises[i];
                    if (o.Status is not (Binding or Contingent)) continue;
                    bool outgoing = o.Clause.FromFactionId == r.FactionId;
                    if (!outgoing && o.Clause.ToFactionId != r.FactionId) continue;
                    bool breach = outgoing && o.Status == Binding && separate
                        && (o.Clause.Amount > 0 || o.Clause.Kind == NoSeparatePeace);
                    promises[i] = End(o, breach ? Breached : Released);
                }
                if (charter?.LeaderFactionId == r.FactionId || members.Count(p => !p.Withdrew) < 2)
                    status = Dissolved;
                break;
            case VotePeace:
                Require(!members[party].PeaceVote, "The faction already voted for peace.");
                members[party] = members[party] with { PeaceVote = true };
                break;
            default:
                throw new SimulationValidationException("This negotiation has already closed.");
        }

        // First decide the principal obligations. A surety's own deadline starts only on default.
        for (int i = 0; i < promises.Length; i++)
        {
            var o = promises[i];
            if (o.Status == Breached && before.Obligations[i].Status != Breached) cohesion -= 30;
            if (o.Status != Contingent) continue;
            var principal = promises.Single(p => p.Clause.ClauseId == o.Clause.SubjectId);
            if (principal.Status == Breached)
                promises[i] = o with { Status = Binding, DueOn = Deadline(entry.Date, DiplomaticSystem.PaymentDays) };
            else if (principal.Status != Binding)
                promises[i] = End(o, Released);
        }
        var result = before with
        {
            Revision = before.Revision + 1,
            Parties = Array.AsReadOnly(members),
            Obligations = Array.AsReadOnly(promises),
            CoalitionFund = pool,
            Cohesion = Math.Max(0, cohesion),
        };
        if (status == Dissolved || cohesion <= 0) return Close(result, Dissolved);
        if (members.All(p => p.Withdrew || p.PeaceVote)) return Close(result, Settled);
        return result;
    }

    private void ApplyHandoffs(DiplomaticEntry entry, TreatyParty[] members, TreatyObligation[] promises)
    {
        HashSet<EntityId> seen = [];
        foreach (var move in entry.Handoffs)
        {
            Require(move is not null && seen.Add(move.PredecessorId) && Dead(move.PredecessorId),
                "A mandate may pass only once on a representative's death.");
            int index = Array.FindIndex(members, p => p.FactionId == move.FactionId && !p.Withdrew
                && p.RepresentativeId == move.PredecessorId);
            Require(index >= 0 && (!handoffs.TryGetValue(move.PredecessorId, out var previous) || previous == move),
                "A treaty successor must have a consistent prior mandate.");
            if (succession.TryGetResolutionForSubject(move.PredecessorId, out var result))
            {
                Require(move == Handoff(move.FactionId, move.PredecessorId) && result.ResolutionDate == entry.Date,
                    "Treaty succession differs from the succession resolution.");
            }
            else if (move.ResolutionId is EntityId resolution)
            {
                var folded = succession.ResolutionHistory;
                Require(move.SourceCommandId is { IsValid: true } source
                    && resolution == CharacterSuccessionIds.DeriveResolutionId(
                        CharacterConditionIds.DeriveActionEventId(entry.Date, source), move.PredecessorId)
                    && move.MandateId == MandateId(move.FactionId, resolution, move.SuccessorId)
                    && folded.EarliestDate is CampaignDate first
                    && folded.LatestDate is CampaignDate last && first.CompareTo(entry.Date) <= 0 && last.CompareTo(entry.Date) >= 0
                    && (move.SuccessorId is null || (folded.FoldedSelectedCount > 0 && move.SuccessorId != move.PredecessorId
                        && Member(move.SuccessorId, move.FactionId))), "Unsubstantiated historic treaty succession.");
            }
            else Require(move is { SuccessorId: null, SourceCommandId: null, MandateId: null },
                "No successor without a succession decision.");

            members[index] = members[index] with { RepresentativeId = move.SuccessorId, PeaceVote = false };
            for (int i = 0; i < promises.Length; i++)
            {
                var c = promises[i].Clause;
                if (promises[i].Status is Binding or Contingent && !c.SurvivesSuccession
                    && (c.FromFactionId == move.FactionId || c.ToFactionId == move.FactionId))
                    promises[i] = End(promises[i], Lapsed);
            }
        }
    }
}
