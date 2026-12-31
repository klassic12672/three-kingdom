using System.Diagnostics.CodeAnalysis;
using static Simulation.Core.SpyAction;

namespace Simulation.Core;

public sealed partial class EspionageWorldState : IAuthoritativeEspionageQuery
{
    private readonly ulong seed;
    private readonly PoliticalWorldState politics;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly RelationshipWorldState relationships;
    private readonly IAuthoritativeSubfactionQuery governance;
    private readonly GeographicWorldState geography;
    private readonly IAuthoritativeCharacterSuccessionWorldQuery succession;

    private readonly List<EspionageResolvedEventPayload> operations = [];
    private readonly Dictionary<EntityId, EspionageResolvedEventPayload> events = [];
    private readonly HashSet<EntityId> commands = [];
    private readonly Dictionary<EntityId, SpyMission> missions = [];
    private readonly SortedDictionary<EntityId, SpyMission> open = [];
    private readonly HashSet<EntityId> recruited = [];
    private readonly Dictionary<EntityId, EntityId> duty = [];
    private readonly Dictionary<(EntityId Faction, EntityId Stop), CounterintelligenceWatch> watches = [];
    private readonly Dictionary<(EntityId Faction, EntityId Stop), List<(CampaignDate From, CampaignDate Until, WarMoment At)>> disruptions = [];
    private readonly Dictionary<(EntityId Sponsor, EntityId Target), int> incidents = [];

    internal EspionageWorldState(EspionageWorldSnapshot snapshot, ulong seed, PoliticalWorldState politics,
        IAuthoritativeCharacterWorldQuery characters, RelationshipWorldState relationships,
        IAuthoritativeSubfactionQuery governance, GeographicWorldState geography,
        IAuthoritativeCharacterSuccessionWorldQuery succession, CampaignDate today)
    {
        this.seed = seed;
        this.politics = politics;
        this.characters = characters;
        this.relationships = relationships;
        this.governance = governance;
        this.geography = geography;
        this.succession = succession;
        Require(snapshot is { ContractVersion: EspionageSystem.Version, Operations: not null },
            "Missing or unsupported espionage history.");
        foreach (var operation in snapshot.Operations)
        {
            Require(operation is { Decision: { Request: not null, Evidence: not null } } && operation.Decision.Date.IsValid
                && operation.Decision.Date.CompareTo(today) <= 0, "Incomplete or future intelligence decision.");
            var expected = Reduce(operation.Decision);
            Require(expected == operation, "Recorded intelligence does not follow from the decision and its evidence.");
            Commit(expected);
        }
        foreach (var m in open.Values)
        {
            Require(m.ExpiresOn.CompareTo(today) >= 0 && Invalidity(m) is null, "A required spy review is missing.");
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    public EspionageWorldSnapshot CaptureSnapshot() => new(EspionageSystem.Version, operations.ToArray());

    public SpyMission? GetMission(EntityId missionId) => missions.GetValueOrDefault(missionId);

    public IReadOnlyList<EntityId> GetKnownMissionIds(EntityId actor)
    {
        if (!Available(actor) || politics.GetMembership(actor) is not { } member) return [];
        bool ruler = Leader(member.FactionId) == actor;
        return missions.Values.Where(m =>
            (m.Assignment.AgentId == actor || (ruler && m.Assignment.SponsorId == member.FactionId)
                || (m.Open && m.ContactId == actor)
                || (ruler && m.Assignment.TargetId == member.FactionId
                    && (m.Status == SpyStatus.Exposed || m.Allegiance != SpyAllegiance.Sponsor)))
            && (!m.Open || HasLiveCover(m.MissionId))).Select(m => m.MissionId).Order().ToArray();
    }

    public CounterintelligenceWatch? GetWatch(EntityId factionId, EntityId stopId) =>
        watches.GetValueOrDefault((factionId, stopId));

    public int GetExposureCount(EntityId sponsorId, EntityId targetId) => incidents.GetValueOrDefault((sponsorId, targetId));

    public bool IsSupplyBlocked(EntityId factionId, EntityId stopId, CampaignDate date) =>
        geography.ControllerAt(stopId) == factionId && DisruptedAt(factionId, stopId, date);

    // Economic replay supplies the controller at the close, which can differ
    // from today's controller. A later mission must not erase an earlier block.
    internal bool DepotBlockedBefore(EntityId controller, EntityId stop, WarMoment at) =>
        disruptions.TryGetValue((controller, stop), out var windows)
        && windows.Any(w => w.At.CompareTo(at) < 0 && at.Date.CompareTo(w.Until) < 0);

    internal bool DisruptedAt(EntityId controller, EntityId stop, CampaignDate date)
    {
        if (!disruptions.TryGetValue((controller, stop), out var windows)) return false;
        for (int i = windows.Count - 1; i >= 0; i--)
            if (date.CompareTo(windows[i].From) >= 0) return date.CompareTo(windows[i].Until) < 0;
        return false;
    }

    // The dispatch declares a faction for route permissions. Only the actual controller
    // determines whether the source stores are subject to a current interruption.
    internal bool IsDepotDisrupted(EntityId stopId, CampaignDate date) =>
        geography.ControllerAt(stopId) is EntityId owner && IsSupplyBlocked(owner, stopId, date);

    public bool HasLiveCover(EntityId missionId) => open.TryGetValue(missionId, out var m) && Invalidity(m) is null;

    private bool Available(EntityId actor) => characters.TryGetCharacterProfile(actor, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free };

    private EntityId Leader(EntityId faction) => politics.GetFaction(faction)?.LeaderCharacterId
        ?? throw new SimulationValidationException("Unknown intelligence faction.");

    private EntityId Home(EntityId actor) => politics.RecordedMembership(actor)?.FactionId
        ?? throw new SimulationValidationException("Intelligence participants need a political affiliation.");

    private long? Service(SpyAssignment a) => politics.GetService(a.AgentId, a.TargetId)
        is { Status: PoliticalServiceStatus.Serving } record ? record.Revision : null;

    private SpyEndReason? Invalidity(SpyMission m)
    {
        var a = m.Assignment;
        if (!Available(Leader(a.SponsorId)) || !Available(Leader(a.TargetId))) return SpyEndReason.AuthorityLost;
        if (!Available(a.AgentId)) return SpyEndReason.AgentUnavailable;
        if (m.ContactId is EntityId contact && !Available(contact)) return SpyEndReason.ContactUnavailable;
        if (geography.ControllerAt(a.StopId) != a.TargetId) return SpyEndReason.StationLost;
        if (a.Cover == SpyCover.Clerk && Service(a) != m.ServiceRevision) return SpyEndReason.CoverLost;
        return null;
    }

    private static CampaignDate After(CampaignDate date, int days)
    {
        try { return date.AddDays(days); }
        catch (ArgumentOutOfRangeException) { throw new SimulationValidationException("Spy deadline exceeds the campaign calendar."); }
    }

    internal CampaignCommand[] PlanReviews(CampaignDate date)
    {
        if (open.Count == 0) return [];
        List<CampaignCommand> reviews = [];
        foreach (var m in open.Values)
        {
            if (Invalidity(m) is not null || date == m.ExpiresOn)
            {
                reviews.Add(CampaignCommand.Create(EspionageSystem.ReviewId(date, m.MissionId),
                    EspionageSystem.ReviewActor, date, new EspionageCommandPayload(Review, m.MissionId, m.Revision),
                    ResolutionPhase.EspionageReview));
            }
        }
        return reviews.ToArray();
    }

    private int Affinity(EntityId person, EntityId other)
    {
        var relation = relationships.GetCurrentDimensions(person, other);
        return relation.Trust - relation.Resentment;
    }

    private static IntelligenceBand ReadBand(long value, int low, int high) => value switch
    {
        0 => IntelligenceBand.Empty,
        _ when value < low => IntelligenceBand.Low,
        _ when value < high => IntelligenceBand.Moderate,
        _ => IntelligenceBand.High,
    };

    // Only the live planner samples the world. Historical replay uses the evidence frozen on that day.
    private SpyEvidence Sample(EntityId actor, EspionageCommandPayload r, CampaignDate date)
    {
        if (r.Action == Sweep)
        {
            Require(Available(actor) && geography.ControllerAt(r.SubjectId) == Home(actor),
                "A counterintelligence sweep needs an available ruler and a controlled stop.");
            return new();
        }
        if (r.Action == Recruit)
        {
            var a = r.Assignment!;
            Require(Available(actor) && Available(a.AgentId) && Available(Leader(a.TargetId))
                && geography.ControllerAt(a.StopId) == a.TargetId, "The station or a participant is unavailable.");
            return new(ServiceRevision: a.Cover == SpyCover.Clerk ? Service(a) : null);
        }

        var mission = GetMission(r.SubjectId);
        Require(mission is { Open: true }
            && (r.Action is not (AcceptDouble or Expose) || mission.Allegiance == SpyAllegiance.ApproachedTarget),
            UndisclosedMission);
        var invalid = Invalidity(mission);
        if (r.Action == Review) return new(Reason: invalid ?? (date == mission.ExpiresOn ? SpyEndReason.Deadline : null));
        Require(invalid is null && (r.ContactId is not EntityId contact || Available(contact)), "The cover or a participant has been lost.");
        var assignment = mission.Assignment;
        return r.Action switch
        {
            Accept => new(Loyalty: Math.Clamp(50 + (Affinity(actor, Leader(assignment.SponsorId))
                - Affinity(actor, Leader(assignment.TargetId))) / 2, 0, 100)),
            Join => new(ContactTrust: Affinity(actor, assignment.AgentId)),
            ObserveStores => new(Reading: ReadBand(geography.StoresAt(assignment.StopId)!.Value, 1_000, 4_000)),
            ObserveReserve => new(Reading: ReadBand(governance.GetReserve(assignment.TargetId), 25, 100)),
            _ => new(),
        };
    }

    internal EspionageResolvedEventPayload Plan(CampaignCommand command, EspionageCommandPayload r)
    {
        Require(command.Phase == (r.Action == Review ? ResolutionPhase.EspionageReview : ResolutionPhase.Commands),
            "Unexpected intelligence phase.");
        ValidateRequest(command.CommandId, command.IssuingActor, command.IssuedDate, r);
        var evidence = Sample(command.IssuingActor, r, command.IssuedDate);
        return Reduce(new(EspionageSystem.Version, command.CommandId, command.IssuingActor, command.IssuedDate,
            command.Priority, r, evidence));
    }

    private void Commit(EspionageResolvedEventPayload outcome)
    {
        var d = outcome.Decision;
        commands.Add(d.CommandId);
        events.Add(EspionageSystem.EventId(d.Date, d.CommandId), outcome);
        operations.Add(outcome);
        if (outcome.Watch is { } watch)
        {
            watches[(watch.FactionId, watch.StopId)] = watch;
            return;
        }

        var m = outcome.Mission!;
        var a = m.Assignment;
        missions[m.MissionId] = m;
        if (m.Open)
        {
            open[m.MissionId] = m;
            recruited.Add(a.AgentId);
            if (m.Status == SpyStatus.Active) duty[a.AgentId] = m.MissionId;
            if (m.Colluding) duty[m.ContactId!.Value] = m.MissionId;
        }
        else
        {
            open.Remove(m.MissionId);
            recruited.Remove(a.AgentId);
            if (duty.GetValueOrDefault(a.AgentId) == m.MissionId) duty.Remove(a.AgentId);
            if (m.ContactId is EntityId member && duty.GetValueOrDefault(member) == m.MissionId) duty.Remove(member);
        }
        if (m.Status == SpyStatus.Exposed)
            incidents[(a.SponsorId, a.TargetId)] = GetExposureCount(a.SponsorId, a.TargetId) + 1;
        if (m.Status == SpyStatus.Completed)
        {
            if (!disruptions.TryGetValue((a.TargetId, a.StopId), out var windows))
                disruptions.Add((a.TargetId, a.StopId), windows = []);
            windows.Add((m.DisruptedOn!.Value, m.BlockedUntil!.Value,
                new(d.Date, Phase(d), d.Priority, EspionageSystem.EventId(d.Date, d.CommandId))));
        }
    }

    internal static EntityId[] AffectedIds(EspionageResolvedEventPayload outcome)
    {
        var d = outcome.Decision;
        HashSet<EntityId> ids = [d.ActorId, d.Request.SubjectId];
        if (outcome.Watch is { } watch) ids.Add(watch.FactionId);
        if (outcome.Mission is { Assignment: { } a } m)
        {
            ids.UnionWith([a.SponsorId, a.TargetId, a.AgentId, a.StopId]);
            if (m.ContactId is EntityId contact) ids.Add(contact);
            if (m.Pending is { } observation) ids.Add(observation.ReportId);
            if (m.Delivered is { } delivered) ids.Add(delivered.Observation.ReportId);
        }
        return ids.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, EspionageResolvedEventPayload payload)
    {
        VerifyEnvelope(item, payload);
        var d = payload.Decision;
        var command = CampaignCommand.Create(d.CommandId, d.ActorId, d.Date, d.Request, item.Phase, d.Priority);
        var expected = Plan(command, d.Request);
        Require(payload == expected && item.AffectedIds.SequenceEqual(AffectedIds(expected)),
            "Intelligence event differs from the live decision.");
        Commit(expected);
    }
}
