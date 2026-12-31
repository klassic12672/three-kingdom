using System.Diagnostics.CodeAnalysis;
using static Simulation.Core.TreatyClauseKind;

namespace Simulation.Core;

public sealed partial class DiplomaticWorldState
{
    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new SimulationValidationException(message);
    }

    private static bool Named(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    private bool Member(EntityId? person, EntityId faction) => person is EntityId id
        && politics.RecordedMembership(id)?.FactionId == faction;

    private bool Stop(EntityId? id) => id is EntityId key && graph.TryGetStop(key, out _);

    private void ValidateTerms(TreatyTerms terms, EntityId issuer)
    {
        var parties = terms.Parties;
        var clauses = terms.Clauses;
        var charter = terms.Coalition;
        Require(terms.ContractVersion == DiplomaticSystem.Version
            && parties.Count is >= 2 and <= DiplomaticSystem.MaxParties
            && parties.Distinct().Count() == parties.Count && parties.Contains(issuer)
            && parties.All(id => politics.GetFaction(id) is not null)
            && clauses.Count is >= 1 and <= DiplomaticSystem.MaxClauses
            && clauses.All(c => c is { ContractVersion: DiplomaticSystem.Version } && Named(c.ClauseId, "clause:"))
            && clauses.Select(c => c.ClauseId).Distinct().Count() == clauses.Count,
            "Invalid treaty parties, clauses or contract version.");

        if (charter is not null)
        {
            Require(charter.ContractVersion == DiplomaticSystem.Version && Named(charter.CoalitionId, "coalition:")
                && parties.Contains(charter.LeaderFactionId) && parties.Contains(charter.AwardFactionId)
                && Stop(charter.ObjectiveStopId) && Enum.IsDefined(charter.Captives) && Enum.IsDefined(charter.Withdrawal)
                && parties.Where(p => p != charter.LeaderFactionId)
                    .All(p => clauses.Any(c => c.Kind == WarContribution && c.FromFactionId == p)),
                "A coalition needs a leader, objective, disposition rules and a pledge from each ally.");
        }

        HashSet<(TreatyClauseKind, EntityId, EntityId, EntityId?)> distinct = [];
        HashSet<EntityId> guaranteed = [];
        foreach (var c in clauses)
        {
            var from = c.FromFactionId;
            var to = c.ToFactionId;
            Require(from != to && parties.Contains(from) && parties.Contains(to)
                && distinct.Add((c.Kind, from, to, c.SubjectId))
                && (c.Kind is WarContribution or Tribute or Guarantee ? c.Amount is > 0 and <= 1_000_000 : c.Amount == 0)
                && (c.Kind is Marriage or PrisonerExchange || c.CounterpartId is null),
                "Incompatible or duplicate treaty clause.");
            bool valid = c.Kind switch
            {
                Peace or NonAggression or Alliance or Tribute or Vassalage => c.SubjectId is null,
                MilitaryAccess or SupplyAccess or RecognizeClaim => Stop(c.SubjectId),
                Marriage or PrisonerExchange => Member(c.SubjectId, from) && Member(c.CounterpartId, to)
                    && !c.SurvivesSuccession,
                Hostage => Member(c.SubjectId, from) && !c.SurvivesSuccession,
                NoSeparatePeace or WarContribution => charter is not null && to == charter.LeaderFactionId
                    && c.SubjectId is null && c.SurvivesSuccession,
                Guarantee => c.SubjectId is EntityId target && guaranteed.Add(target)
                    && clauses.Any(debt => debt.ClauseId == target && debt.Kind is Tribute or WarContribution
                        && debt.FromFactionId != from && debt.ToFactionId == to && debt.Amount == c.Amount),
                _ => false,
            };
            Require(valid, "Invalid subject, beneficiary or succession rule for treaty clause.");
        }
        Require(parties.All(id => clauses.Any(c => c.FromFactionId == id || c.ToFactionId == id)),
            "A party cannot be added solely to read a confidential negotiation.");
    }

    private void CheckIdentities(EntityId id, TreatyTerms terms)
    {
        foreach (var clause in terms.Clauses)
        {
            Require(!clauseOwners.TryGetValue(clause.ClauseId, out var existing)
                || (existing.Treaty == id && existing.Clause == clause),
                "A revised clause requires a fresh ID.");
        }
        if (terms.Coalition is { } charter)
        {
            Require(!coalitionOwners.TryGetValue(charter.CoalitionId, out var owner) || owner == id,
                "The coalition ID belongs to another agreement.");
        }
    }

    // An active vassal cannot swear to two overlords. Recheck when the last signature arrives.
    private void CheckAllegiance(TreatyTerms terms)
    {
        if (!terms.Clauses.Any(c => c.Kind == Vassalage)) return;
        var links = active.Values.SelectMany(t => t.Obligations)
            .Where(o => o.Status == ObligationStatus.Binding && o.Clause.Kind == Vassalage)
            .Select(o => o.Clause).Concat(terms.Clauses.Where(c => c.Kind == Vassalage));
        Dictionary<EntityId, EntityId> hierarchy = [];
        foreach (var link in links)
        {
            Require(hierarchy.TryAdd(link.FromFactionId, link.ToFactionId), "Conflicting vassal allegiance.");
            var target = link.ToFactionId;
            while (hierarchy.TryGetValue(target, out var next))
            {
                Require(target != link.FromFactionId, "Circular vassal allegiance.");
                target = next;
            }
        }
    }

    public OfferEvaluation Evaluate(EntityId treatyId, EntityId factionId)
    {
        var agreement = GetAgreement(treatyId);
        Require(agreement is not null && agreement.Terms.Parties.Contains(factionId),
            "Only a named party may assess these terms.");
        int benefits = 0, costs = 0, risk = 0, exposure = 0;
        foreach (var c in agreement.Terms.Clauses)
        {
            int value = c.Kind switch
            {
                Tribute or WarContribution or Guarantee => c.Amount,
                Vassalage => 60,
                Alliance or RecognizeClaim => 30,
                Peace or NonAggression => 20,
                _ => 10,
            };
            if (c.FromFactionId == factionId)
            {
                costs += value;
                exposure += c.Amount;
            }
            if (c.ToFactionId == factionId)
            {
                benefits += value;
                risk += Math.Min(10, GetBreachCount(c.FromFactionId)) * 5;
            }
        }
        // Only an exposed operation changes the target's assessment. Private suspicions stay private.
        foreach (var other in agreement.Terms.Parties)
        {
            risk += 15 * Math.Min(3, espionage.GetExposureCount(other, factionId));
            risk += 10 * Math.Min(3, crises.GetGrievances(factionId, other));
            risk += 10 * Math.Min(3, wars?.GetRefusals(factionId, other) ?? 0);
        }
        return new(benefits, costs, risk, GetBalance(factionId) >= exposure);
    }

    public bool HasRight(TreatyClauseKind kind, EntityId from, EntityId to, EntityId? subject = null) =>
        active.Values.Any(a => a.Obligations.Any(o => o.Status == ObligationStatus.Binding
            && o.Clause.Kind == kind && o.Clause.FromFactionId == from && o.Clause.ToFactionId == to
            && o.Clause.SubjectId == subject));
}
