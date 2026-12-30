using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class EspionageSystem
{
    public const string SystemId = "simulation.espionage";
    public const int Version = 1;
    public const string CommandType = "espionage_action.v1";
    public const string EventType = "espionage_action_resolved.v1";
    public const int OfferDays = 7;
    public const int AssignmentDays = 42;
    public const int WatchDays = 7;
    public const int DisruptionDays = 7;
    internal const string ReviewPrefix = "command:spy_review/";
    public static readonly EntityId ReviewActor = new("system:spy_review");

    // A recruit order can address only its own sponsor's operation. A rival's
    // attempted registration must not reveal whether a guessed mission exists.
    public static EntityId MissionId(EntityId sponsor, EntityId recruitmentCommand) =>
        StableId.Hash("mission", "spy_assignment.v1", StableId.RequireId(sponsor, nameof(sponsor)).Value,
            StableId.RequireId(recruitmentCommand, nameof(recruitmentCommand)).Value);

    public static EntityId EventId(CampaignDate date, EntityId command) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), command.Value);

    internal static EntityId ReviewId(CampaignDate date, EntityId mission)
    {
        var key = StableId.Hash("command", "spy_review.v1", StableId.FormatDate(date), mission.Value);
        return new(ReviewPrefix + key.Value["command:".Length..]);
    }
}

public enum SpyCover { Courier = 1, Clerk }
public enum SpyAction
{
    Recruit = 1, Accept, Decline, Recall, Quit, Invite, Join, Denounce, ObserveStores, ObserveReserve,
    Send, OfferDouble, AcceptDouble, Expose, DisruptSupply, Sweep, Review,
}

public enum SpyStatus { Offered = 1, Active, Declined, Recalled, Withdrawn, Exposed, Completed, Cancelled, Expired }
public enum SpyEndReason { AuthorityLost = 1, AgentUnavailable, ContactUnavailable, StationLost, CoverLost, Deadline }
public enum SpyAllegiance { Sponsor = 1, ApproachedTarget, Double }
public enum IntelligenceTopic { Stores = 1, Reserve }
public enum IntelligenceBand { Unknown = 1, Empty, Low, Moderate, High }
public enum ReportOrigin { Accurate = 1, Partial, Mistaken, Fabricated }

public sealed record SpyAssignment(
    int ContractVersion, EntityId SponsorId, EntityId TargetId, EntityId AgentId, EntityId StopId, SpyCover Cover);

// SubjectId is a mission for field decisions and the defender's own stop for a sweep.
// A sweep never requires a guess at a hidden mission or character ID.
public sealed record EspionageCommandPayload(
    SpyAction Action, EntityId SubjectId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] SpyAssignment? Assignment = null,
    [property: JsonRequired] EntityId? ContactId = null) : ICampaignCommandPayload;

public sealed record SpyObservation(
    EntityId ReportId, IntelligenceTopic Topic, CampaignDate ObservedOn, IntelligenceBand Claim,
    int Confidence, int Access, ReportOrigin Origin);

public sealed record SpyDispatch(SpyObservation Observation, CampaignDate DeliveredOn);

public sealed record SpyMission(
    int ContractVersion, EntityId MissionId, SpyAssignment Assignment, long Revision, long HandlerRevision,
    SpyStatus Status, CampaignDate ExpiresOn, [property: JsonRequired] long? ServiceRevision, SpyAllegiance Allegiance,
    [property: JsonRequired] int Loyalty, [property: JsonRequired] int Suspicion,
    [property: JsonRequired] EntityId? ContactId, [property: JsonRequired] bool Colluding,
    [property: JsonRequired] SpyObservation? Pending, [property: JsonRequired] SpyDispatch? Delivered,
    [property: JsonRequired] SpyEndReason? EndReason, [property: JsonRequired] CampaignDate? DisruptedOn,
    [property: JsonRequired] CampaignDate? BlockedUntil)
{
    // Invitations are single-use and never reopen. Their recipients do not need a private activity counter.
    public long RevisionFor(SpyAction action) => action switch
    {
        SpyAction.Recall => HandlerRevision,
        SpyAction.Join or SpyAction.Denounce or SpyAction.AcceptDouble or SpyAction.Expose => 1,
        _ => Revision,
    };

    [JsonIgnore]
    public bool Open => Status is SpyStatus.Offered or SpyStatus.Active;

    [JsonIgnore]
    public int Access => (Assignment.Cover == SpyCover.Clerk ? 2 : 1) + (Colluding ? 1 : 0);
}

public sealed record CounterintelligenceWatch(
    int ContractVersion, EntityId FactionId, EntityId StopId, long Revision, CampaignDate StartedOn, CampaignDate Until)
{
    public bool Covers(CampaignDate date) => date.CompareTo(StartedOn) >= 0 && date.CompareTo(Until) < 0;
}

// Record only the external observations needed by this transition. The application never gets this evidence.
public sealed record SpyEvidence(
    [property: JsonRequired] long? ServiceRevision = null,
    [property: JsonRequired] int? Loyalty = null,
    [property: JsonRequired] int? ContactTrust = null,
    [property: JsonRequired] IntelligenceBand? Reading = null,
    [property: JsonRequired] SpyEndReason? Reason = null);

public sealed record SpyDecision(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    EspionageCommandPayload Request, SpyEvidence Evidence);

public sealed record EspionageResolvedEventPayload(
    SpyDecision Decision, [property: JsonRequired] SpyMission? Mission,
    [property: JsonRequired] CounterintelligenceWatch? Watch) : ICampaignEventPayload;

// Chronicle order is significant for decisions sharing a day, including a sweep before an observation.
public sealed record EspionageWorldSnapshot(
    int ContractVersion, IReadOnlyList<EspionageResolvedEventPayload> Operations)
{
    public static EspionageWorldSnapshot Empty { get; } = new(EspionageSystem.Version, []);
    public EspionageWorldSnapshot Canonicalize() => this with { Operations = Operations.ToArray() };
}

public interface IAuthoritativeEspionageQuery
{
    SpyMission? GetMission(EntityId missionId);
    IReadOnlyList<EntityId> GetKnownMissionIds(EntityId actor);
    CounterintelligenceWatch? GetWatch(EntityId factionId, EntityId stopId);
    int GetExposureCount(EntityId sponsorId, EntityId targetId);
    bool IsSupplyBlocked(EntityId factionId, EntityId stopId, CampaignDate date);
    bool HasLiveCover(EntityId missionId);
}
