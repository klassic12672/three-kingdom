using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class CrisisSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.political_crises";
    public const string CommandType = "political_crisis.v1";
    public const string EventType = "political_crisis_resolved.v1";
    public const int PreparationDays = 28;
    public const long MinimumTreasury = 20;
    internal const string ReviewPrefix = "command:crisis_review/";
    public static readonly EntityId ReviewActor = new("system:crisis_review");

    public static EntityId CrisisId(EntityId organizer, EntityId source) =>
        StableId.Hash("crisis", "political_plot.v1", StableId.RequireId(organizer, nameof(organizer)).Value,
            StableId.RequireId(source, nameof(source)).Value);

    public static EntityId EventId(CampaignDate date, EntityId source) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), source.Value);

    internal static EntityId ReviewId(CampaignDate date, EntityId crisis)
    {
        var key = StableId.Hash("command", "crisis_review.v1", StableId.FormatDate(date), crisis.Value);
        return new(ReviewPrefix + key.Value["command:".Length..]);
    }

    public static EntityId RebelFactionId(EntityId crisis) =>
        StableId.Hash("faction", "breakaway.v1", StableId.RequireId(crisis, nameof(crisis)).Value);
}

public enum CrisisKind { Coup = 1, Defection, Rebellion }
public enum CrisisAction
{
    Organize = 1, PledgeTroops, OpenGate, Attest, CommitFunds, Admit, Refuse, Denounce, Withdraw, Launch, Recognize, Review,
}
public enum CrisisStatus
{
    Preparing = 1, Ready, Abandoned, Exposed, Cancelled, Failed, CourtSeized, Defected, Revolt, Independent, Suppressed, ExecutiveVacated, LeaderlessRevolt,
}
public enum CrisisReason
{
    Expired = 1, ParticipantLost, AuthorityChanged, AccessLost, OfficerReplaced, ArmyUnavailable,
    TreasuryLost, SeatLost, Refused, Denounced, Withdrawn, Outmatched, OrganizerDied,
}
[Flags]
public enum CrisisSupport { None = 0, Troops = 1, Gate = 2, Document = 4, Treasury = 8, Reception = 16 }

// The scenario binds one command to a real army and a stop. The commander does not own every army at the stop.
public sealed record GarrisonMandate(
    int ContractVersion, EntityId ArmyId, EntityId FactionId, EntityId CommanderId, EntityId StopId);

public sealed record CrisisPlan(
    int ContractVersion, CrisisKind Kind, EntityId ArmyId, EntityId WitnessId,
    [property: JsonRequired] EntityId? SubfactionId = null,
    [property: JsonRequired] EntityId? ForeignFactionId = null);

public sealed record CrisisCommandPayload(
    CrisisAction Action, EntityId CrisisId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CrisisPlan? Plan = null) : ICampaignCommandPayload;

public sealed record CrisisNetwork(
    EntityId OrganizerId, EntityId IncumbentId, EntityId GatekeeperId, EntityId RegionId,
    EntityId CourtId, long CourtRevision, OfficeTenure Witness,
    [property: JsonRequired] EntityId? StewardId, [property: JsonRequired] long? MandateRevision,
    [property: JsonRequired] EntityId? ForeignRulerId);

public sealed record CrisisContest(
    long CourtRevision, int Troops, long Supply, [property: JsonRequired] long DailyDemand,
    [property: JsonRequired] long Opposition, [property: JsonRequired] int LocalAcceptance,
    [property: JsonRequired] int WitnessTrust, [property: JsonRequired] EntityId? ImperialClaimId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImperialEdict? Appointment = null);

public sealed record ProvincialRecognition(
    int ContractVersion, EntityId RecognitionId, EntityId RegionId, EntityId SeatId, EntityId BreakawayFactionId,
    EntityId RecognizingFactionId, EntityId RecognizingRulerId, CampaignDate RecognizedOn);

public sealed record PoliticalCrisis(
    int ContractVersion, EntityId CrisisId, CrisisPlan Plan, GarrisonMandate Garrison, CrisisNetwork Network,
    long Revision, CrisisStatus Status, [property: JsonRequired] CrisisSupport Support,
    CampaignDate StartedOn, CampaignDate Deadline,
    [property: JsonRequired] EntityId? DocumentId, [property: JsonRequired] CrisisReason? Reason,
    [property: JsonRequired] EntityId? NewControllerId, [property: JsonRequired] ProvincialRecognition? Recognition)
{
    [JsonIgnore]
    public bool Pending => Status is CrisisStatus.Preparing or CrisisStatus.Ready;

    [JsonIgnore]
    public bool Public => Status is CrisisStatus.Exposed or CrisisStatus.Failed or CrisisStatus.CourtSeized
        or CrisisStatus.Defected or CrisisStatus.Revolt or CrisisStatus.Independent or CrisisStatus.Suppressed
        or CrisisStatus.ExecutiveVacated or CrisisStatus.LeaderlessRevolt;
}

public sealed record CrisisAftermath(
    EntityId MemoryId, EntityId OrganizerId, CrisisStatus Outcome,
    [property: JsonRequired] int PrestigeChange, [property: JsonRequired] int LegitimacyChange,
    [property: JsonRequired] int? SupportScore, [property: JsonRequired] int? ResistanceScore);

public sealed record CrisisDecision(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    CrisisCommandPayload Request, [property: JsonRequired] CrisisNetwork? Opening,
    [property: JsonRequired] CrisisContest? Contest, [property: JsonRequired] CrisisReason? ReviewReason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ReversionRevision = null);

public sealed record CrisisResolvedEventPayload(
    CrisisDecision Decision, PoliticalCrisis Result, [property: JsonRequired] CrisisAftermath? Aftermath) : ICampaignEventPayload;

public sealed record CrisisSeatChange(EntityId StopId, EntityId EventId, CampaignDate Date, ResolutionPhase Phase,
    [property: JsonRequired] int Priority, [property: JsonRequired] EntityId? PreviousControllerId,
    [property: JsonRequired] EntityId? ControllerId);

public sealed record CrisisWorldSnapshot(
    int ContractVersion, IReadOnlyList<GarrisonMandate> Garrisons, IReadOnlyList<CrisisResolvedEventPayload> Decisions)
{
    [JsonRequired]
    public IReadOnlyList<CrisisSeatChange> SeatChanges { get; init; } = [];

    public static CrisisWorldSnapshot Empty { get; } = new(CrisisSystem.Version, [], []);
    public CrisisWorldSnapshot Canonicalize() => this with
    {
        Garrisons = Garrisons.OrderBy(g => g.ArmyId).ToArray(),
        Decisions = Decisions.ToArray(),
        SeatChanges = SeatChanges.ToArray(),
    };
}

public interface IAuthoritativeCrisisQuery
{
    PoliticalCrisis? GetCrisis(EntityId crisisId);
    CrisisAftermath? GetAftermath(EntityId crisisId);
    IReadOnlyList<EntityId> GetKnownCrisisIds(EntityId actorId);
    EntityId? GetCourtExecutive(EntityId factionId);
    EntityId? GetMilitaryAllegiance(EntityId commanderId);
    int GetPrestige(EntityId actorId);
    int GetLegitimacy(EntityId actorId);
    bool IsSeparated(EntityId subfactionId);
    IReadOnlyList<CrisisAftermath> GetMemories(EntityId actorId);
}
