using Simulation.Core;

namespace Game.Application;

public sealed record IntelligenceReport(
    int ContractVersion, IntelligenceTopic Topic, IntelligenceBand Claim, CampaignDate ObservedOn,
    CampaignDate? DeliveredOn, int AccessAtObservation, int InitialConfidence, int AgeDays, int Confidence);

public sealed record MissionAssignmentView(
    EntityId SponsorId, EntityId TargetId, EntityId AgentId, EntityId StopId, SpyCover Cover, CampaignDate ExpiresOn);

public sealed record AgentBrief(
    int Access, int Suspicion, int Loyalty, SpyAllegiance Allegiance, EntityId? ContactId,
    bool Colluding, IntelligenceReport? Pending);

public sealed record ContactBrief(EntityId StopId, bool Colluding);
public sealed record CounterintelligenceLead(EntityId AgentId, EntityId SponsorId, EntityId StopId, SpyAllegiance? Allegiance);

public sealed record IntelligenceView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId MissionId, SpyStatus Status, long? Revision,
    MissionAssignmentView? Assignment, IntelligenceReport? Delivered, AgentBrief? Agent,
    ContactBrief? Contact, CounterintelligenceLead? Lead);

public sealed record WatchView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId FactionId, EntityId StopId,
    long Revision, CampaignDate? StartedOn, CampaignDate? Until, bool Active);

/// <summary>A role-specific projection of information already disclosed to the controlled character.</summary>
public sealed class IntelligenceQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private IntelligenceView? cached;
    private CampaignDate cachedDate;

    public IReadOnlyList<IntelligenceView> ReadKnown()
    {
        if (!TryActor(out var actor, out _)) return [];
        return Array.AsReadOnly(world.Espionage.GetKnownMissionIds(actor).Select(Read).OfType<IntelligenceView>().ToArray());
    }

    public IntelligenceView? Read(EntityId missionId)
    {
        if (!missionId.IsValid || !TryActor(out var actor, out var faction)
            || world.Espionage.GetMission(missionId) is not { } mission
            || (mission.Open && !world.Espionage.HasLiveCover(missionId)))
            return cached = null;

        var a = mission.Assignment;
        bool ruler = world.Politics.GetFaction(faction)?.LeaderCharacterId == actor;
        bool handler = ruler && faction == a.SponsorId;
        bool agent = actor == a.AgentId && faction == a.SponsorId;
        bool contact = mission.Open && actor == mission.ContactId && faction == a.TargetId;
        bool exposed = mission.Status == SpyStatus.Exposed;
        bool defender = ruler && faction == a.TargetId && (exposed || mission.Allegiance != SpyAllegiance.Sponsor);
        if (!(handler || agent || contact || defender)) return cached = null;

        // A handler's revision advances only for information they receive. An unknown
        // contact, a second allegiance or a note in transit must leave their view intact.
        bool pendingBid = defender && mission.Open && mission.Allegiance == SpyAllegiance.ApproachedTarget;
        long? revision = handler ? mission.RevisionFor(SpyAction.Recall)
            : agent ? mission.Revision
            : contact && !mission.Colluding ? mission.RevisionFor(SpyAction.Join)
            : pendingBid ? mission.RevisionFor(SpyAction.AcceptDouble) : null;
        var today = world.Calendar.Date;
        if (cached is not null && cached.ControlledCharacterId == actor && cached.MissionId == missionId
            && cached.Status == mission.Status && cached.Revision == revision && cachedDate == today)
            return cached;

        cachedDate = today;
        return cached = new(Version, actor, missionId, mission.Status, revision,
            handler || agent ? new(a.SponsorId, a.TargetId, a.AgentId, a.StopId, a.Cover, mission.ExpiresOn) : null,
            (handler || agent) && mission.Delivered is { } dispatch
                ? Report(dispatch.Observation, today, dispatch.DeliveredOn) : null,
            agent ? new(mission.Access, mission.Suspicion, mission.Loyalty, mission.Allegiance, mission.ContactId,
                mission.Colluding, mission.Pending is { } note ? Report(note, today, null) : null) : null,
            contact ? new(a.StopId, mission.Colluding) : null,
            defender ? new(a.AgentId, a.SponsorId, a.StopId, exposed ? null : mission.Allegiance) : null);
    }

    public WatchView? ReadWatch(EntityId stopId)
    {
        if (!stopId.IsValid || !TryActor(out var actor, out var faction)
            || world.Politics.GetFaction(faction)?.LeaderCharacterId != actor
            || !world.Geography.Locations.Any(l => l.StopId == stopId && l.ControllerId == faction))
            return null;

        var watch = world.Espionage.GetWatch(faction, stopId);
        return new(Version, actor, faction, stopId, watch?.Revision ?? 0, watch?.StartedOn, watch?.Until,
            watch?.Covers(world.Calendar.Date) == true);
    }

    private bool TryActor(out EntityId actor, out EntityId faction)
    {
        faction = default;
        if (!observer.TryGetControlledCharacterId(out actor)
            || !world.Characters.TryGetCharacterProfile(actor, out var profile)
            || profile.Condition is not { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free }
            || world.Politics.GetMembership(actor) is not { } membership)
            return false;
        faction = membership.FactionId;
        return true;
    }

    private static IntelligenceReport Report(SpyObservation note, CampaignDate today, CampaignDate? delivered)
    {
        static int Day(CampaignDate date) => new DateOnly(date.Year, date.Month, date.Day).DayNumber;
        int age = Day(today) - Day(note.ObservedOn);
        return new(Version, note.Topic, note.Claim, note.ObservedOn, delivered, note.Access,
            note.Confidence, age, Math.Max(0, note.Confidence - 2 * age));
    }
}
