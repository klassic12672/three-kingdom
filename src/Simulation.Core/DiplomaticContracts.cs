using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class DiplomaticSystem
{
    public const string SystemId = "simulation.diplomacy";
    public const int Version = 1;
    public const string CommandType = "diplomatic_action.v1";
    public const string EventType = "diplomatic_action_resolved.v1";
    public const int MaxParties = 6;
    public const int MaxClauses = 16;
    public const int MaxCounters = 3;
    public const int OfferDays = 30;
    public const int PaymentDays = 14;
    public static readonly EntityId ReviewActor = new("system:treaty_review");

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), command.Value);

    internal const string ReviewPrefix = "command:treaty_review/";

    internal static EntityId ReviewId(CampaignDate date, EntityId treaty)
    {
        var key = StableId.Hash("command", "treaty_review.v1", StableId.FormatDate(date), treaty.Value);
        return new(ReviewPrefix + key.Value["command:".Length..]);
    }
}

public enum TreatyClauseKind
{
    Peace = 1, NonAggression, MilitaryAccess, SupplyAccess, Alliance, WarContribution,
    RecognizeClaim, Marriage, Hostage, Tribute, Vassalage, PrisonerExchange, NoSeparatePeace, Guarantee,
}

public enum CaptivePolicy { CaptorKeeps = 1, LeaderHolds, Exchange }
public enum WithdrawalRule { Free = 1, AfterContribution, JointPeaceOnly }
public enum DiplomaticAction
{
    Propose = 1, Counter, Ratify, Reject, Pay, Acknowledge, Repudiate, Withdraw, SeparatePeace, VotePeace, Review,
}

public enum TreatyStatus { Offered = 1, Active, Rejected, Cancelled, Expired, Dissolved, Settled }
public enum ObligationStatus { Proposed = 1, Binding, Fulfilled, Breached, Lapsed, Released, Contingent }

public sealed record TreatyClause(
    int ContractVersion, EntityId ClauseId, TreatyClauseKind Kind, EntityId FromFactionId, EntityId ToFactionId,
    [property: JsonRequired] bool SurvivesSuccession,
    [property: JsonRequired] int Amount = 0,
    [property: JsonRequired] EntityId? SubjectId = null,
    [property: JsonRequired] EntityId? CounterpartId = null);

public sealed record CoalitionCharter(
    int ContractVersion, EntityId CoalitionId, EntityId LeaderFactionId, EntityId ObjectiveStopId,
    EntityId AwardFactionId, CaptivePolicy Captives, WithdrawalRule Withdrawal);

// Freeze lists at construction. Neither the caller nor a query may rewrite an order after submission.
public sealed record TreatyTerms
{
    [JsonConstructor]
    public TreatyTerms(int contractVersion, IReadOnlyList<EntityId> parties,
        IReadOnlyList<TreatyClause> clauses, CoalitionCharter? coalition = null)
    {
        ContractVersion = contractVersion;
        Parties = Array.AsReadOnly(parties?.Order().ToArray() ?? []);
        Clauses = Array.AsReadOnly(clauses?.OrderBy(c => c?.ClauseId).ToArray() ?? []);
        Coalition = coalition;
    }

    public int ContractVersion { get; }
    public IReadOnlyList<EntityId> Parties { get; }
    public IReadOnlyList<TreatyClause> Clauses { get; }
    public CoalitionCharter? Coalition { get; }
}

public sealed record DiplomaticCommandPayload(
    EntityId TreatyId, EntityId FactionId, DiplomaticAction Action, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] TreatyTerms? Terms = null,
    [property: JsonRequired] EntityId? ClauseId = null) : ICampaignCommandPayload;

public sealed record DiplomaticFund(int ContractVersion, EntityId FactionId, [property: JsonRequired] long InitialAmount);

public sealed record TreatyHandoff(EntityId FactionId, EntityId PredecessorId,
    [property: JsonRequired] EntityId? ResolutionId, [property: JsonRequired] EntityId? SuccessorId,
    [property: JsonRequired] EntityId? SourceCommandId, [property: JsonRequired] EntityId? MandateId);

public sealed record DiplomaticEntry(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    DiplomaticCommandPayload Request, [property: JsonRequired] EntityId? UnavailableFactionId,
    IReadOnlyList<TreatyHandoff> Handoffs);

public sealed record DiplomaticResolvedEventPayload(
    DiplomaticEntry Decision, TreatyStatus Status, [property: JsonRequired] int Cohesion,
    [property: JsonRequired] long CoalitionFund, IReadOnlyList<EntityId> BreachedClauses) : ICampaignEventPayload;

// The ledger is the authoritative sequence. Balances and agreements are derived by the same reducer on load.
public sealed record DiplomaticWorldSnapshot(
    int ContractVersion, IReadOnlyList<DiplomaticFund> Funds, IReadOnlyList<DiplomaticEntry> Ledger)
{
    public static DiplomaticWorldSnapshot Empty { get; } = new(DiplomaticSystem.Version, [], []);
    public DiplomaticWorldSnapshot Canonicalize() => this with
    {
        Funds = Funds.OrderBy(f => f.FactionId).ToArray(),
        Ledger = Ledger.ToArray(),
    };
}

public sealed record TreatyParty(
    EntityId FactionId, EntityId? RepresentativeId, bool Ratified, bool Withdrew, bool PeaceVote);

public sealed record TreatyObligation(TreatyClause Clause, ObligationStatus Status, CampaignDate? DueOn);

public sealed record TreatyAgreement(
    int ContractVersion, EntityId TreatyId, long Revision, TreatyStatus Status, TreatyTerms Terms,
    EntityId ProposerFactionId, CampaignDate OfferedOn, CampaignDate? ActivatedOn, int CounterCount,
    IReadOnlyList<TreatyParty> Parties, IReadOnlyList<TreatyObligation> Obligations, int Cohesion, long CoalitionFund);

public sealed record OfferEvaluation(int Benefits, int Costs, int Risk, bool Affordable)
{
    public int Score => Benefits - Costs - Risk;
}

public interface IAuthoritativeDiplomaticQuery
{
    TreatyAgreement? GetAgreement(EntityId treatyId);
    long GetBalance(EntityId factionId);
    int GetBreachCount(EntityId factionId);
    OfferEvaluation Evaluate(EntityId treatyId, EntityId factionId);
    bool HasRight(TreatyClauseKind kind, EntityId from, EntityId to, EntityId? subject = null);
}
