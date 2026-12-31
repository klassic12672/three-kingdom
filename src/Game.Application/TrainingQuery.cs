using Simulation.Core;

namespace Game.Application;

public sealed record TrainingJobView(EntityId OrderId, EntityId GeneralId, EntityId TypeId, EntityId UnitId,
    TrainingAction Action, int People, int DaysRequired, int DaysDone, TrainingIssue BlockedBy, EntityId ReasonKey);

public sealed record IntegrationView(EntityId UnitId, int DaysRemaining);

public sealed record TrainingView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId FactionId,
    EntityId ArmyId, EntityId ArmyNameKey, long ArmyRevision,
    EntityId LocalityId, EntityId LocalityNameKey, EntityId LabelKey, long SiteRevision, long CensusRevision,
    bool Stationed, int Capacity, int FreeCapacity, IReadOnlyList<TrainingStock> Stock,
    IReadOnlyList<TrainingJobView> Queue, IReadOnlyList<IntegrationView> Integrating)
{
    public TrainingCommandPayload Request(TrainingAction action, EntityId generalId, EntityId typeId,
        EntityId? targetId = null, int amount = 0) =>
        new(action, FactionId, LocalityId, ArmyId, generalId, typeId,
            SiteRevision, ArmyRevision, CensusRevision, targetId, amount);
}

/// <summary>A single army's orders at a friendly training site. A preview never reserves resources.</summary>
public sealed class TrainingQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private readonly Dictionary<(EntityId Army, EntityId Locality),
        (ArmyStatus Status, LocalTraining Source, CampaignCalendar Period, TrainingView View)> cache = [];

    public TrainingView? Read(EntityId armyId, EntityId localityId)
    {
        var key = (armyId, localityId);
        if (!armyId.IsValid || !localityId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Armies.CanInspect(armyId, actor)
            || world.Armies.GetStatus(armyId) is not { } army
            || world.Population.GetSeat(localityId) is not { Occupied: false } seat
            || seat.ControllerId != army.FactionId
            || world.Training.GetLocality(localityId) is not { } site
            || !world.Geography.Graph.TryGetLocality(localityId, out var locality)
            || world.Population.GetLocality(localityId) is not { } census)
        {
            cache.Remove(key);
            return null;
        }

        // A departing force can still see and cancel its own unfinished job.
        // Never expose another army's jobs or the site's combined settlement.
        bool Own(TrainingJob job) => job.ArmyId == armyId && job.FactionId == army.FactionId;
        bool stationed = !army.Marching && army.CurrentStopId == seat.StopId;
        if (!stationed && !site.Queue.Any(Own))
        {
            cache.Remove(key);
            return null;
        }

        if (cache.TryGetValue(key, out var prior) && ReferenceEquals(prior.Status, army)
            && ReferenceEquals(prior.Source, site) && prior.Period == world.Calendar
            && prior.View.ControlledCharacterId == actor && prior.View.CensusRevision == census.Revision)
            return prior.View;

        var jobs = site.Queue.Where(Own).Select(j => new TrainingJobView(j.OrderId, j.GeneralId, j.TypeId, j.UnitId,
            j.Action, j.People, j.DaysRequired, j.DaysDone, j.BlockedBy, TrainingSystem.IssueKey(j.BlockedBy)));
        var integrating = army.Roster.Contingents.SelectMany(c => c.Units)
            .Select(u => new IntegrationView(u.UnitId, world.Training.IntegrationRemaining(u.UnitId)))
            .Where(i => i.DaysRemaining > 0).OrderBy(i => i.UnitId);
        var view = new TrainingView(Version, actor, army.FactionId, armyId, army.Roster.NameKey, army.Roster.Revision,
            localityId, locality.NameKey, locality.LabelKey, site.Revision, census.Revision, stationed, site.Site.Capacity,
            site.FreeCapacity, Array.AsReadOnly(site.Site.Stock.ToArray()), Array.AsReadOnly(jobs.ToArray()),
            Array.AsReadOnly(integrating.ToArray()));
        cache[key] = (army, site, world.Calendar, view);
        return view;
    }

    public TrainingQuote? Preview(TrainingCommandPayload request)
    {
        if (Read(request.ArmyId, request.LocalityId) is not { } view || view.FactionId != request.FactionId)
            return null;
        // Always re-evaluate even with a cached report. Another army may have
        // spent the treasury or a required study may have become inactive.
        var quote = world.Training.Preview(view.ControlledCharacterId, request);
        var reasons = quote.Blocks.Select(b => b.Issue == RecruitmentIssue.CapabilitySuspended
            ? new RecruitmentBlock(RecruitmentIssue.CapabilityRequired, b.Requirement) : b);
        return quote with { Blocks = Array.AsReadOnly(reasons.ToArray()) };
    }
}
