namespace Simulation.Core;

// All three histories use the campaign's date, phase, priority and event-ID ordering.
// A later coup, treaty exit or change of allegiance must not rewrite an earlier battle.
internal readonly record struct WarMoment(CampaignDate Date, ResolutionPhase Phase, int Priority, EntityId EventId)
    : IComparable<WarMoment>
{
    internal static WarMoment Of(WarDecision d) => new(d.Date, d.Request.Action == WarAction.Review
        ? ResolutionPhase.WarReview : ResolutionPhase.Commands, d.Priority, WarSystem.EventId(d.Date, d.CommandId));

    internal static WarMoment Of(CrisisSeatChange c) => new(c.Date, c.Phase, c.Priority, c.EventId);

    public int CompareTo(WarMoment other)
    {
        int diff = Date.CompareTo(other.Date);
        if (diff == 0) diff = Phase.CompareTo(other.Phase);
        if (diff == 0) diff = Priority.CompareTo(other.Priority);
        return diff == 0 ? EventId.CompareTo(other.EventId) : diff;
    }
}

public sealed partial class CrisisWorldState
{
    internal GarrisonMandate? Garrison(EntityId id) => garrisons.GetValueOrDefault(id);

    private static bool Earlier(CrisisResolvedEventPayload item, WarMoment? when)
    {
        if (when is null) return true;
        var stamp = Key(item.Decision);
        return new WarMoment(stamp.Date, stamp.Phase, stamp.Priority, stamp.Id).CompareTo(when.Value) < 0;
    }

    internal bool RecognizedBloc(EntityId bloc, EntityId faction) =>
        cases.Values.Any(c => c.Status == CrisisStatus.Independent && c.Plan.SubfactionId == bloc
            && c.NewControllerId == faction);

    // A revolt cuts access to the parent's institutions. Recognition may
    // establish a new institutional sponsor without copying either graph.
    internal EntityId? ResearchSponsor(SubfactionState bloc, WarMoment? when)
    {
        foreach (var step in decisions.AsEnumerable().Reverse())
        {
            var c = step.Result;
            if (c.Plan.SubfactionId != bloc.SubfactionId || !Earlier(step, when)) continue;
            if (c.Status == CrisisStatus.Independent) return c.NewControllerId;
            if (c.Status == CrisisStatus.Suppressed) return bloc.ParentFactionId;
            if (c.Status == CrisisStatus.Revolt) return null;
        }
        return bloc.ParentFactionId;
    }

    internal bool WasExecutive(EntityId faction, EntityId actor) =>
        politics.GetFaction(faction)?.LeaderCharacterId == actor || WarExecutive(faction, null) == actor
        || executives.TryGetValue(faction, out var history) && history.Any(entry => entry.Executive == actor);

    internal EntityId? WarExecutive(EntityId faction, WarMoment? when)
    {
        var formal = politics.GetFaction(faction)?.LeaderCharacterId;
        if (formal is not null && when is null) return GetCourtExecutive(faction);
        foreach (var step in decisions.AsEnumerable().Reverse())
        {
            var c = step.Result;
            if (!Earlier(step, when)) continue;
            if (c.Status == CrisisStatus.Independent && c.NewControllerId == faction) return c.Network.OrganizerId;
            if (c.Garrison.FactionId != faction) continue;
            if (c.Status == CrisisStatus.ExecutiveVacated) return formal;
            if (c.Status == CrisisStatus.CourtSeized) return c.Network.OrganizerId;
        }
        return formal;
    }

    internal EntityId? FlagAt(EntityId armyId, WarMoment when)
    {
        var mandate = Garrison(armyId);
        if (mandate is null) return null;
        var transfer = decisions.FirstOrDefault(e => e.Result.Garrison.ArmyId == armyId
            && e.Result.Status is CrisisStatus.Defected or CrisisStatus.Revolt && Earlier(e, when));
        return transfer?.Result.NewControllerId ?? mandate.FactionId;
    }

    internal int GrievancesAt(EntityId parent, EntityId other, WarMoment when) =>
        decisions.Count(e => e.Result.Status is CrisisStatus.Defected or CrisisStatus.Independent
            && e.Result.Garrison.FactionId == parent && e.Result.Plan.ForeignFactionId == other && Earlier(e, when));

    internal bool HasSeatChange(CrisisSeatChange change) => changes.Contains(change);

    internal bool TracksSeat(EntityId stopId, WarMoment when) => decisions.Any(e =>
        e.Result.Garrison.StopId == stopId && e.Result.Status is CrisisStatus.Defected or CrisisStatus.Revolt && Earlier(e, when));
}

public sealed partial class EspionageWorldState
{
    internal int ExposuresAt(EntityId sponsor, EntityId victim, WarMoment when) =>
        operations.Count(e => e.Mission is { Status: SpyStatus.Exposed } m
            && m.Assignment.SponsorId == sponsor && m.Assignment.TargetId == victim
            && new WarMoment(e.Decision.Date, Phase(e.Decision), e.Decision.Priority,
                EspionageSystem.EventId(e.Decision.Date, e.Decision.CommandId)).CompareTo(when) < 0);
}

public sealed partial class DiplomaticWorldState
{
    private IAuthoritativeWarQuery? wars;
    private readonly Dictionary<EntityId, List<(WarMoment At, TreatyAgreement Agreement)>> treatyTimeline = [];
    internal void ConnectWars(IAuthoritativeWarQuery query) => wars = query;

    private void RecordTreatyRevision(DiplomaticEntry entry, TreatyAgreement agreement)
    {
        if (!treatyTimeline.TryGetValue(agreement.TreatyId, out var timeline))
            treatyTimeline.Add(agreement.TreatyId, timeline = []);
        timeline.Add((new(entry.Date, Phase(entry), entry.Priority, DiplomaticSystem.EventId(entry.Date, entry.CommandId)), agreement));
    }

    internal TreatyAgreement? TreatyAt(EntityId id, WarMoment? when)
    {
        if (when is null) return GetAgreement(id);
        if (treatyTimeline.TryGetValue(id, out var timeline))
            for (int i = timeline.Count - 1; i >= 0; i--)
                if (timeline[i].At.CompareTo(when.Value) < 0) return timeline[i].Agreement;
        return null;
    }

    internal bool PreventsWar(EntityId attacker, EntityId defender, WarMoment? when)
    {
        foreach (var id in treatyTimeline.Keys)
        {
            if (TreatyAt(id, when) is not { Status: TreatyStatus.Active } pact) continue;
            foreach (var promise in pact.Obligations)
            {
                if (promise.Status != ObligationStatus.Binding) continue;
                var c = promise.Clause;
                bool outgoing = c.FromFactionId == attacker && c.ToFactionId == defender;
                bool incoming = c.FromFactionId == defender && c.ToFactionId == attacker;
                if (outgoing && c.Kind == TreatyClauseKind.NonAggression
                    || (outgoing || incoming) && c.Kind is TreatyClauseKind.Peace or TreatyClauseKind.Alliance)
                    return true;
            }
        }
        return false;
    }
}
