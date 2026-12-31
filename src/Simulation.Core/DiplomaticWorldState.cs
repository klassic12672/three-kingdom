using System.Text.Json;
using static Simulation.Core.DiplomaticAction;
using static Simulation.Core.TreatyStatus;

namespace Simulation.Core;

public sealed partial class DiplomaticWorldState : IAuthoritativeDiplomaticQuery
{
    private readonly PoliticalWorldState politics;
    private readonly IAuthoritativeEspionageQuery espionage;
    private readonly CrisisWorldState crises;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly IAuthoritativeCharacterSuccessionWorldQuery succession;
    private readonly GeographicGraph graph;
    private readonly DiplomaticFund[] funds;
    private readonly Dictionary<EntityId, long> balances = [];
    private readonly Dictionary<EntityId, int> breaches = [];
    private readonly Dictionary<EntityId, TreatyAgreement> agreements = [];
    private readonly SortedDictionary<EntityId, TreatyAgreement> active = [];
    private readonly Dictionary<EntityId, (EntityId Treaty, TreatyClause Clause)> clauseOwners = [];
    private readonly Dictionary<EntityId, EntityId> coalitionOwners = [];
    private readonly List<DiplomaticEntry> ledger = [];
    private readonly Dictionary<EntityId, TreatyHandoff> handoffs = [];
    private readonly Dictionary<EntityId, DiplomaticResolvedEventPayload> decisions = [];

    internal DiplomaticWorldState(DiplomaticWorldSnapshot snapshot, PoliticalWorldState politics,
        IAuthoritativeCharacterWorldQuery characters, IAuthoritativeCharacterSuccessionWorldQuery succession,
        GeographicGraph graph, IAuthoritativeEspionageQuery espionage, CrisisWorldState crises, CampaignDate date)
    {
        this.politics = politics;
        this.espionage = espionage;
        this.crises = crises;
        this.characters = characters;
        this.succession = succession;
        this.graph = graph;
        Require(snapshot is { ContractVersion: DiplomaticSystem.Version, Funds: not null, Ledger: not null },
            "Missing or unsupported diplomatic snapshot.");
        long total = 0;
        foreach (var fund in snapshot.Funds)
        {
            Require(fund is { ContractVersion: DiplomaticSystem.Version, InitialAmount: >= 0 }
                && politics.GetFaction(fund.FactionId) is not null && fund.InitialAmount <= long.MaxValue - total
                && balances.TryAdd(fund.FactionId, fund.InitialAmount), "Invalid or duplicate diplomatic fund.");
            total += fund.InitialAmount;
        }
        funds = snapshot.Funds.OrderBy(f => f.FactionId).ToArray();

        foreach (var entry in snapshot.Ledger)
        {
            Require(entry is { Request: not null, Handoffs: not null } && entry.Date.IsValid && entry.Date.CompareTo(date) <= 0,
                "Incomplete or future diplomatic decision.");
            var frozen = entry with { Handoffs = Array.AsReadOnly(entry.Handoffs.ToArray()) };
            Commit(Reduce(frozen, replay: true));
        }
        foreach (var agreement in active.Values)
        {
            Require(!Overdue(agreement, date), "A required diplomatic deadline was skipped.");
            CheckMandateDates(agreement, date);
        }
    }

    // A later exit must not hide an earlier missing handoff. The Commands phase can
    // still precede a death on the same day, so today's review runs at day end.
    private void CheckMandateDates(TreatyAgreement agreement, CampaignDate date)
    {
        foreach (var p in agreement.Parties)
        {
            if (!p.Withdrew && p.RepresentativeId is EntityId id && Dead(id)
                && succession.TryGetResolutionForSubject(id, out var resolution))
                Require(resolution.ResolutionDate.CompareTo(date) >= 0, "A treaty succession review is missing.");
        }
    }

    public TreatyAgreement? GetAgreement(EntityId treatyId) => agreements.GetValueOrDefault(treatyId);
    public long GetBalance(EntityId factionId) => balances.GetValueOrDefault(factionId);
    public int GetBreachCount(EntityId factionId) => breaches.GetValueOrDefault(factionId);

    public DiplomaticWorldSnapshot CaptureSnapshot() =>
        new(DiplomaticSystem.Version, funds.ToArray(), ledger.ToArray());

    private bool Free(EntityId? actor) => actor is EntityId id && characters.TryGetCharacterProfile(id, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free };

    private bool Dead(EntityId actor) => characters.TryGetCharacterProfile(actor, out var person)
        && person.Condition.VitalStatus == CharacterVitalStatus.Dead;

    private static bool Overdue(TreatyAgreement a, CampaignDate date) =>
        a.Status == Offered && Deadline(a.OfferedOn, DiplomaticSystem.OfferDays).CompareTo(date) < 0
        || a.Obligations.Any(o => o.DueOn is CampaignDate due && due.CompareTo(date) < 0);

    private static CampaignDate Deadline(CampaignDate date, int days)
    {
        try { return date.AddDays(days); }
        catch (ArgumentOutOfRangeException) { throw new SimulationValidationException("Treaty deadline exceeds the calendar."); }
    }

    private static bool Due(TreatyAgreement a, CampaignDate date) =>
        a.Status == Offered && Deadline(a.OfferedOn, DiplomaticSystem.OfferDays) == date
        || a.Obligations.Any(o => o.DueOn == date);

    private EntityId? Unavailable(TreatyAgreement a)
    {
        if (a.Status != Offered) return null;
        var missing = a.Parties.FirstOrDefault(p => !Free(p.RepresentativeId));
        if (missing is not null) return missing.FactionId;
        foreach (var clause in a.Terms.Clauses)
        {
            if (MissingPerson(clause)) return clause.FromFactionId;
        }
        return null;
    }

    private bool MissingPerson(TreatyClause c) =>
        c.Kind is TreatyClauseKind.Marriage or TreatyClauseKind.Hostage or TreatyClauseKind.PrisonerExchange
        && (Dead(c.SubjectId!.Value) || (c.CounterpartId is EntityId other && Dead(other)));

    private static EntityId MandateId(EntityId faction, EntityId resolution, EntityId? successor) =>
        StableId.Hash("mandate", "treaty_succession.v1", faction.Value, resolution.Value, successor?.Value ?? string.Empty);

    private TreatyHandoff Handoff(EntityId faction, EntityId prior)
    {
        if (!succession.TryGetResolutionForSubject(prior, out var result))
            return new(faction, prior, null, null, null, null);
        return FromResolution(faction, result);
    }

    private TreatyHandoff FromResolution(EntityId faction, SuccessionResolutionState result)
    {
        var next = result.SelectedCandidate?.CandidateCharacterId;
        bool selected = result.Status == SuccessionResolutionStatus.Selected && result.Regency is null
            && Member(next, faction);
        return new(faction, result.SubjectCharacterId, result.ResolutionId, selected ? next : null,
            result.SourceCommandId, MandateId(faction, result.ResolutionId, selected ? next : null));
    }

    private IReadOnlyList<TreatyHandoff> Changes(TreatyAgreement agreement)
    {
        List<TreatyHandoff> moves = [];
        if (agreement.Status == Active)
        {
            foreach (var p in agreement.Parties.Where(p => !p.Withdrew))
            {
                var owner = p.RepresentativeId;
                while (owner is EntityId id && Dead(id))
                {
                    Require(!moves.Any(m => m.PredecessorId == id), "Circular mandate succession.");
                    var move = Handoff(p.FactionId, id);
                    moves.Add(move);
                    owner = move.SuccessorId;
                }
            }
        }
        return moves.AsReadOnly();
    }

    internal CampaignCommand[] PlanReviews(CampaignDate date)
    {
        if (active.Count == 0) return [];
        List<CampaignCommand> orders = [];
        foreach (var a in active.Values)
        {
            if (Unavailable(a) is not null || Due(a, date)
                || a.Parties.Any(p => !p.Withdrew && p.RepresentativeId is EntityId id && Dead(id)))
            {
                orders.Add(CampaignCommand.Create(DiplomaticSystem.ReviewId(date, a.TreatyId), DiplomaticSystem.ReviewActor,
                    date, new DiplomaticCommandPayload(a.TreatyId, a.ProposerFactionId, Review, a.Revision),
                    ResolutionPhase.DiplomaticReview));
            }
        }
        return orders.ToArray();
    }

    private DiplomaticEntry Entry(CampaignCommand order, DiplomaticCommandPayload request)
    {
        Require(order.Phase == (request.Action == Review ? ResolutionPhase.DiplomaticReview : ResolutionPhase.Commands),
            "Invalid phase for diplomacy.");
        var audit = request.Action == Review ? GetAgreement(request.TreatyId) : null;
        return new(DiplomaticSystem.Version, order.CommandId, order.IssuingActor, order.IssuedDate, order.Priority,
            request, audit is null ? null : Unavailable(audit), audit is null ? [] : Changes(audit));
    }

    internal DiplomaticResolvedEventPayload Plan(CampaignCommand order, DiplomaticCommandPayload request) =>
        Reduce(Entry(order, request), replay: false).Outcome;

    private sealed record Transition(TreatyAgreement Agreement, DiplomaticResolvedEventPayload Outcome, TreatyClause? Payment);

    private Transition Reduce(DiplomaticEntry entry, bool replay)
    {
        var request = entry.Request;
        ValidateIdentity(entry);
        var before = GetAgreement(request.TreatyId);
        Require((before?.Revision ?? 0) == request.ExpectedRevision, "Stale diplomatic revision.");
        TreatyAgreement after;
        TreatyClause? payment = null;
        if (request.Action == Propose)
        {
            Require(before is null && politics.GetFaction(request.FactionId)?.LeaderCharacterId == entry.ActorId,
                "Only a faction ruler can open a new treaty.");
            after = Draft(entry, 0);
        }
        else
        {
            Require(before is { Status: Offered or Active } && !Overdue(before, entry.Date),
                "The treaty is closed or a deadline has passed.");
            if (request.Action == Review)
            {
                Require(request.FactionId == before.ProposerFactionId && (entry.Handoffs.Count > 0
                    || entry.UnavailableFactionId is not null || Due(before, entry.Date)), "Unnecessary diplomatic review.");
            }
            else
            {
                Require(before.Parties.Any(p => p.FactionId == request.FactionId && !p.Withdrew
                    && p.RepresentativeId == entry.ActorId), "This person cannot bind that faction.");
            }
            after = before.Status == Offered ? Negotiate(before, entry) : Execute(before, entry, out payment);
        }

        if (replay) CheckMandateDates(before ?? after, entry.Date);
        if (!replay && request.Action != Review)
        {
            Require(Free(entry.ActorId) && (before is null || Unavailable(before) is null) && Unavailable(after) is null,
                "A negotiator or a named person is unavailable.");
            if (request.Action == Acknowledge)
            {
                Require(!MissingPerson(clauseOwners[request.ClauseId!.Value].Clause),
                    "A personal undertaking cannot be acknowledged after a participant dies.");
            }
            Require(before is not { Status: Active } || Changes(before).Count == 0,
                "A mandate must pass to the successor before further decisions.");
        }

        var broken = after.Obligations.Where(o => before is not null && o.Status == ObligationStatus.Breached
            && !before.Obligations.Any(old => old.Clause.ClauseId == o.Clause.ClauseId
                && old.Status == ObligationStatus.Breached)).Select(o => o.Clause.ClauseId).ToArray();
        var outcome = new DiplomaticResolvedEventPayload(entry, after.Status, after.Cohesion,
            after.CoalitionFund, Array.AsReadOnly(broken));
        return new(after, outcome, payment);
    }

    private TreatyAgreement Draft(DiplomaticEntry entry, int counters)
    {
        var r = entry.Request;
        var terms = r.Terms!;
        CheckIdentities(r.TreatyId, terms);
        CheckAllegiance(terms);
        _ = Deadline(entry.Date, DiplomaticSystem.OfferDays);
        var parties = terms.Parties.Select(f => new TreatyParty(f, politics.GetFaction(f)!.LeaderCharacterId,
            f == r.FactionId, false, false)).ToArray();
        var promises = terms.Clauses.Select(c => new TreatyObligation(c, ObligationStatus.Proposed, null)).ToArray();
        return new(DiplomaticSystem.Version, r.TreatyId, r.ExpectedRevision + 1, Offered, terms, r.FactionId,
            entry.Date, null, counters, Array.AsReadOnly(parties), Array.AsReadOnly(promises), 100, 0);
    }

    private TreatyAgreement Negotiate(TreatyAgreement before, DiplomaticEntry entry)
    {
        var r = entry.Request;
        var result = before with { Revision = before.Revision + 1 };
        switch (r.Action)
        {
            case Counter:
                Require(r.FactionId != before.ProposerFactionId && before.CounterCount < DiplomaticSystem.MaxCounters
                    && r.Terms!.Parties.SequenceEqual(before.Terms.Parties) && !Same(r.Terms, before.Terms),
                    "A counteroffer must change the bargain and retain its parties.");
                return Draft(entry, before.CounterCount + 1);
            case Reject:
                return Close(result, Rejected);
            case Review:
                Require(entry.Handoffs.Count == 0 && (entry.UnavailableFactionId is not EntityId id
                    || before.Terms.Parties.Contains(id)), "Invalid offer cancellation evidence.");
                return Close(result, entry.UnavailableFactionId is null ? Expired : Cancelled);
            case Ratify:
                Require(!before.Parties.Single(p => p.FactionId == r.FactionId).Ratified, "Already ratified.");
                var parties = before.Parties.Select(p => p.FactionId == r.FactionId ? p with { Ratified = true } : p).ToArray();
                result = result with { Parties = Array.AsReadOnly(parties) };
                if (!parties.All(p => p.Ratified)) return result;
                CheckAllegiance(before.Terms);
                var bound = before.Obligations.Select(o => o.Clause.Kind == TreatyClauseKind.Guarantee
                    ? o with { Status = ObligationStatus.Contingent }
                    : o with { Status = ObligationStatus.Binding,
                        DueOn = o.Clause.Amount > 0 ? Deadline(entry.Date, DiplomaticSystem.PaymentDays) : null }).ToArray();
                return result with { Status = Active, ActivatedOn = entry.Date, Obligations = Array.AsReadOnly(bound) };
            default:
                throw new SimulationValidationException("An unsigned agreement cannot be performed.");
        }
    }

    private void Commit(Transition change)
    {
        var a = change.Agreement;
        var entry = change.Outcome.Decision;
        decisions.Add(entry.CommandId, change.Outcome);
        ledger.Add(entry);
        RecordTreatyRevision(entry, a);
        foreach (var move in entry.Handoffs) handoffs[move.PredecessorId] = move;
        agreements[a.TreatyId] = a;
        if (a.Status is Offered or Active) active[a.TreatyId] = a;
        else active.Remove(a.TreatyId);
        if (entry.Request.Terms is { } terms)
        {
            foreach (var clause in terms.Clauses) clauseOwners[clause.ClauseId] = (a.TreatyId, clause);
            if (terms.Coalition is { } c) coalitionOwners[c.CoalitionId] = a.TreatyId;
        }
        if (change.Payment is { } payment)
        {
            balances[payment.FromFactionId] -= payment.Amount;
            if (!ToPool(payment))
                balances[payment.ToFactionId] = GetBalance(payment.ToFactionId) + payment.Amount;
        }
        foreach (var id in change.Outcome.BreachedClauses)
        {
            var party = clauseOwners[id].Clause.FromFactionId;
            breaches[party] = GetBreachCount(party) + 1;
        }
    }

    private static bool Same<T>(T left, T right) => JsonSerializer.SerializeToUtf8Bytes(left, CanonicalJson.Options)
        .AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right, CanonicalJson.Options));

    internal void Apply(CampaignEvent item, DiplomaticResolvedEventPayload payload)
    {
        VerifyEnvelope(item, payload);
        var e = payload.Decision;
        var order = CampaignCommand.Create(e.CommandId, e.ActorId, e.Date, e.Request, item.Phase, e.Priority);
        var expected = Reduce(Entry(order, e.Request), replay: false);
        Require(Same(expected.Outcome, payload), "Treaty event disagrees with the authoritative decision.");
        Commit(expected);
    }
}
