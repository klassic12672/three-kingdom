using System.Diagnostics.CodeAnalysis;
using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisStatus;

namespace Simulation.Core;

public sealed partial class CrisisWorldState : IAuthoritativeCrisisQuery
{
    private readonly PoliticalWorldState politics;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly RelationshipWorldState relationships;
    private readonly IAuthoritativeCharacterSuccessionWorldQuery succession;
    private readonly SubfactionWorldState governance;
    private readonly GeographicWorldState geography;
    private readonly Dictionary<EntityId, GarrisonMandate> garrisons = [];
    private readonly Dictionary<EntityId, EntityId> allegiance = [];
    private readonly Dictionary<EntityId, PoliticalCrisis> cases = [];
    private readonly SortedDictionary<EntityId, PoliticalCrisis> open = [];
    private readonly Dictionary<EntityId, List<(long Revision, EntityId Executive)>> executives = [];
    private readonly HashSet<EntityId> separated = [];
    private readonly Dictionary<EntityId, (int Prestige, int Legitimacy)> standing = [];
    private readonly Dictionary<(EntityId, EntityId), int> grievances = [];
    private readonly Dictionary<EntityId, CrisisAftermath> consequences = [];
    private readonly List<CrisisResolvedEventPayload> decisions = [];
    private readonly Dictionary<EntityId, CrisisResolvedEventPayload> events = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly List<CrisisSeatChange> changes = [];
    private readonly Dictionary<EntityId, CrisisSeatChange> seats = [];

    internal CrisisWorldState(CrisisWorldSnapshot snapshot, PoliticalWorldState politics,
        IAuthoritativeCharacterWorldQuery characters, RelationshipWorldState relationships,
        IAuthoritativeCharacterSuccessionWorldQuery succession, SubfactionWorldState governance,
        GeographicWorldState geography, CourtWorldSnapshot courts, CampaignDate today)
    {
        this.politics = politics;
        this.characters = characters;
        this.relationships = relationships;
        this.succession = succession;
        this.governance = governance;
        this.geography = geography;
        Require(snapshot is { ContractVersion: CrisisSystem.Version, Garrisons: not null, Decisions: not null, SeatChanges: not null },
            "Missing or unsupported political crisis history.");
        HashSet<EntityId> stations = [];
        foreach (var post in snapshot.Garrisons)
        {
            Require(post is { ContractVersion: CrisisSystem.Version } && post.ArmyId.IsValid
                && geography.TryGetArmy(post.ArmyId, out _) && geography.Graph.TryGetStop(post.StopId, out _)
                && politics.RecordedMembership(post.CommanderId)?.FactionId == post.FactionId
                && politics.GetFaction(post.FactionId)?.LeaderCharacterId != post.CommanderId
                && stations.Add(post.StopId) && garrisons.TryAdd(post.ArmyId, post)
                && allegiance.TryAdd(post.CommanderId, post.FactionId), "Invalid or overlapping garrison mandate.");
        }

        int index = 0;
        foreach (var item in snapshot.Decisions)
        {
            Require(item is { Decision: { Request: not null } } && item.Decision.Date.IsValid
                && item.Decision.Date.CompareTo(today) <= 0, "Missing or future crisis decision.");
            while (index < snapshot.SeatChanges.Count && Before(snapshot.SeatChanges[index], item.Decision))
                RestoreChange(snapshot.SeatChanges[index++], today);
            var outcome = Reduce(item.Decision);
            Require(item == outcome, "The political outcome differs from the recorded commitments.");
            CheckHistoricalOffice(outcome, courts);
            Commit(outcome);
        }
        while (index < snapshot.SeatChanges.Count) RestoreChange(snapshot.SeatChanges[index++], today);
        foreach (var post in garrisons.Values)
        {
            Require(geography.TryGetArmy(post.ArmyId, out var army) && army.FactionId == allegiance[post.CommanderId],
                "Garrison allegiance does not match its political history.");
        }
        foreach (var seat in seats.Values)
            Require(geography.ControllerAt(seat.StopId) == seat.ControllerId, "Seat control conflicts with the campaign record.");
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    public CrisisWorldSnapshot CaptureSnapshot() => new(CrisisSystem.Version,
        garrisons.Values.OrderBy(g => g.ArmyId).ToArray(), decisions.ToArray()) { SeatChanges = changes.ToArray() };

    public PoliticalCrisis? GetCrisis(EntityId crisisId) => cases.GetValueOrDefault(crisisId);
    public CrisisAftermath? GetAftermath(EntityId crisisId) => consequences.GetValueOrDefault(crisisId);
    public int GetPrestige(EntityId actorId) => standing.GetValueOrDefault(actorId).Prestige;
    public int GetLegitimacy(EntityId actorId) => standing.GetValueOrDefault(actorId).Legitimacy;
    public bool IsSeparated(EntityId subfactionId) => separated.Contains(subfactionId);
    public EntityId? GetMilitaryAllegiance(EntityId commanderId) =>
        allegiance.TryGetValue(commanderId, out var faction) ? faction : null;

    public IReadOnlyList<CrisisAftermath> GetMemories(EntityId actorId) =>
        decisions.Where(d => d.Aftermath?.OrganizerId == actorId).Select(d => d.Aftermath!).ToArray();

    internal int GetGrievances(EntityId parent, EntityId supporter) => grievances.GetValueOrDefault((parent, supporter));

    public EntityId? GetCourtExecutive(EntityId factionId) => ExecutiveAt(factionId, long.MaxValue);

    // The revision is the number of court decisions completed before the new order.
    internal EntityId? ExecutiveAt(EntityId faction, long revision)
    {
        if (executives.TryGetValue(faction, out var history))
            for (int i = history.Count - 1; i >= 0; i--)
                if (history[i].Revision <= revision) return history[i].Executive;
        return politics.GetFaction(faction)?.LeaderCharacterId;
    }

    internal bool HeldExecutiveAt(EntityId faction, long revision, EntityId actor) =>
        ExecutiveAt(faction, revision) == actor || ExecutiveAt(faction, revision - 1) == actor
        || (executives.TryGetValue(faction, out var history)
            && history.Any(h => h.Revision == revision && h.Executive == actor));

    public IReadOnlyList<EntityId> GetKnownCrisisIds(EntityId actorId) =>
        Free(actorId) ? cases.Values.Where(c => c.Public || Participant(c, actorId))
            .Select(c => c.CrisisId).Order().ToArray() : [];

    private static bool Participant(PoliticalCrisis c, EntityId id) =>
        id == c.Network.OrganizerId || id == c.Garrison.CommanderId || id == c.Network.GatekeeperId
        || id == c.Network.Witness.HolderId || id == c.Network.StewardId
        || (c.Plan.Kind == CrisisKind.Defection && id == c.Network.ForeignRulerId);

    private bool Dead(EntityId actor) => characters.TryGetCharacterProfile(actor, out var person)
        && person.Condition.VitalStatus == CharacterVitalStatus.Dead;

    private bool Free(EntityId actor) => characters.TryGetCharacterProfile(actor, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free };

    private static bool InPosition(ArmyGeographicState a, GarrisonMandate g) =>
        a.FactionId == g.FactionId && a.CurrentStopId == g.StopId && a.ActiveRouteId is null
        && a.PlannedRouteIds.Count == 0 && a.Supply > 0 && a.Supply / 3 >= a.DailySupplyDemand;

    private EntityId Region(EntityId stop)
    {
        if (geography.Graph.TryGetStop(stop, out var station)
            && geography.Graph.TryGetLocality(station.LocalityId, out var site)
            && geography.Graph.TryGetDistrict(site.DistrictId, out var district)) return district.RegionId;
        throw new SimulationValidationException("The seat must belong to a known province.");
    }

    private CrisisReason? Invalidity(PoliticalCrisis c, CourtWorldState courts)
    {
        var g = c.Garrison;
        var n = c.Network;
        if (c.Status == CourtSeized)
            return Dead(n.OrganizerId) ? CrisisReason.OrganizerDied : null;
        if (c.Status is Revolt or LeaderlessRevolt)
        {
            if (geography.ControllerAt(g.StopId) != c.NewControllerId) return CrisisReason.SeatLost;
            return c.Status == Revolt && Dead(n.OrganizerId) ? CrisisReason.OrganizerDied : null;
        }
        if (geography.ControllerAt(g.StopId) != g.FactionId) return CrisisReason.SeatLost;
        if (geography.AppointeeAt(g.StopId) != n.GatekeeperId) return CrisisReason.AccessLost;
        if (!geography.TryGetArmy(g.ArmyId, out var army) || !InPosition(army, g)) return CrisisReason.ArmyUnavailable;
        if (!Free(n.IncumbentId) || !Free(n.OrganizerId) || !Free(g.CommanderId)
            || !Free(n.Witness.HolderId) || !Free(n.GatekeeperId) || (n.StewardId is EntityId steward && !Free(steward))
            || (c.Plan.Kind == CrisisKind.Defection && !Free(n.ForeignRulerId!.Value)))
            return CrisisReason.ParticipantLost;
        if (GetCourtExecutive(g.FactionId) != n.IncumbentId
            || (c.Plan.Kind == CrisisKind.Defection && GetCourtExecutive(c.Plan.ForeignFactionId!.Value) != n.ForeignRulerId)
            || (c.Plan.SubfactionId is EntityId bloc && IsSeparated(bloc)))
            return CrisisReason.AuthorityChanged;
        var court = courts.GetCourt(n.CourtId);
        if (court is null || !SameOffice(court.HeldBy(c.Plan.WitnessId), n.Witness))
            return CrisisReason.OfficerReplaced;
        if (court.HeldBy(n.OrganizerId) is not null || court.Nomination?.CandidateId == n.OrganizerId)
            return CrisisReason.AuthorityChanged;
        if (c.Plan.Kind == CrisisKind.Rebellion)
        {
            var row = governance.GetMandate(c.Plan.SubfactionId!.Value);
            if (row is not { StewardConfirmed: true, Motion: null, Treasury: >= CrisisSystem.MinimumTreasury }
                || row.StewardId != n.StewardId || row.Revision != n.MandateRevision) return CrisisReason.TreasuryLost;
        }
        return null;
    }

    internal void ValidateRestoredState(CourtWorldState courts, ImperialWorldState imperial, CampaignDate date)
    {
        foreach (var item in decisions)
        {
            if (item.Decision.Contest is { } contest)
                imperial.ValidateCrisisAppointment(item.Result.Garrison.StopId, item.Result.Network.OrganizerId,
                    item.Decision.Date, contest);
        }
        foreach (var current in cases.Values.Where(c => c.Status is Revolt or Independent or LeaderlessRevolt))
        {
            Require(governance.GetMandate(current.Plan.SubfactionId!.Value)?.Revision == current.Network.MandateRevision,
                "A separated bloc cannot change its internal budget mandate.");
        }
        foreach (var c in open.Values)
            Require((!c.Pending || c.Deadline.CompareTo(date) >= 0) && Invalidity(c, courts) is null,
                "A political crisis is missing a mandatory review.");
    }

    internal CampaignCommand[] PlanReviews(CampaignDate date, CourtWorldState courts)
    {
        if (open.Count == 0) return [];
        List<CampaignCommand> reviews = [];
        foreach (var c in open.Values)
            if ((c.Pending && date == c.Deadline) || Invalidity(c, courts) is not null)
                reviews.Add(CampaignCommand.Create(CrisisSystem.ReviewId(date, c.CrisisId), CrisisSystem.ReviewActor,
                    date, new CrisisCommandPayload(Review, c.CrisisId, c.Revision), ResolutionPhase.CrisisReview));
        return reviews.ToArray();
    }

    private CrisisNetwork Network(EntityId actor, CrisisPlan plan, CourtWorldState courts)
    {
        var g = garrisons[plan.ArmyId];
        var court = courts.GetFactionCourt(g.FactionId);
        var witness = court?.HeldBy(plan.WitnessId);
        var gate = geography.AppointeeAt(g.StopId);
        Require(court is not null && witness is not null && gate.HasValue, "A sitting witness and a local appointee are required.");
        var row = plan.Kind == CrisisKind.Rebellion ? governance.GetMandate(plan.SubfactionId!.Value) : null;
        var foreign = plan.ForeignFactionId is EntityId other ? GetCourtExecutive(other) : null;
        return new(actor, GetCourtExecutive(g.FactionId)!.Value, gate.Value, Region(g.StopId), court.Definition.CourtId,
            court.Revision, witness, row?.StewardId, row?.Revision, foreign);
    }

    private CrisisContest Contest(PoliticalCrisis c, CourtWorldState courts, ImperialWorldState imperial)
    {
        var g = c.Garrison;
        Require(geography.TryGetArmy(g.ArmyId, out var army), "Unknown garrison.");
        var trust = relationships.GetCurrentDimensions(c.Plan.WitnessId, c.Network.OrganizerId).Trust;
        var claim = imperial.GetClaim(g.StopId);
        return new(courts.GetCourt(c.Network.CourtId)!.Revision, army.Strength, army.Supply, army.DailySupplyDemand,
            geography.LoyalStrength(g), geography.AcceptanceAt(g.StopId), trust,
            claim?.AppointeeId == c.Network.OrganizerId ? claim.ClaimId : null,
            claim?.AppointeeId == c.Network.OrganizerId ? imperial.AppointmentAt(g.StopId) : null);
    }

    internal CrisisResolvedEventPayload Plan(CampaignCommand order, CrisisCommandPayload r,
        CourtWorldState courts, ImperialWorldState imperial)
    {
        Require(order.Phase == (r.Action == Review ? ResolutionPhase.CrisisReview : ResolutionPhase.Commands),
            "Invalid phase for a political crisis.");
        ValidateRequest(order.CommandId, order.IssuingActor, order.IssuedDate, r);
        var prior = GetCrisis(r.CrisisId);
        if (r.Action == Recognize)
            Require(prior is { Status: Revolt } && order.IssuingActor == GetCourtExecutive(prior.Plan.ForeignFactionId!.Value),
                Unavailable);
        var opening = r.Action == Organize ? Network(order.IssuingActor, r.Plan!, courts) : null;
        var invalid = prior is null ? null : Invalidity(prior, courts);
        var reason = r.Action == Review ? invalid ?? (prior!.Pending && prior.Deadline == order.IssuedDate
            ? CrisisReason.Expired : (CrisisReason?)null) : null;
        Require(r.Action == Review || invalid is null, "The political preparations have lapsed.");
        if (r.Action == Recognize)
        {
            Require(Free(order.IssuingActor) && Free(prior!.Network.OrganizerId)
                && geography.TryGetArmy(prior.Garrison.ArmyId, out var army) && army.FactionId == prior.NewControllerId
                && army.CurrentStopId == prior.Garrison.StopId && army.ActiveRouteId is null
                && army.PlannedRouteIds.Count == 0 && army.Supply > 0, "The new power must hold the seat with its garrison.");
        }
        var contest = r.Action == Launch ? Contest(prior!, courts, imperial) : null;
        var outcome = Reduce(new(CrisisSystem.Version, order.CommandId, order.IssuingActor,
            order.IssuedDate, order.Priority, r, opening, contest, reason,
            r.Action == Review && prior!.Status == CourtSeized ? courts.GetCourt(prior.Network.CourtId)!.Revision : null));
        if (r.Action == Organize)
            Require(Invalidity(outcome.Result, courts) is null, "The network lacks access, a mandate or a supplied garrison.");
        return outcome;
    }
}
