using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class LevyWorldState : IAuthoritativeLevyQuery
{
    private sealed class Post(LevySite site, EntityId stop)
    {
        internal EntityId Stop { get; } = stop;
        internal LocalLevy State { get; set; } = new(site, 0, null, 0, 0, 0, 0, 0, 0, null, null);
        internal LevyDecidedEventPayload? Order { get; set; }
        internal EntityId? StatementSponsor { get; set; }
        internal Dictionary<EntityId, long> Deaths { get; } = [];
    }

    private readonly WorldState world;
    private readonly AuthorityHistory authority;
    private readonly LevyWorldSnapshot opening;
    private readonly SortedDictionary<EntityId, Post> posts = [];
    private readonly Dictionary<EntityId, Post> byArmy = [];
    private readonly Dictionary<EntityId, Post> byStop = [];
    private readonly List<LevyDecidedEventPayload> decisions = [];
    private readonly HashSet<EntityId> sources = [];

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal LevyWorldState(LevyWorldSnapshot snapshot, WorldState world, CampaignCalendar? economicStart)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: LevySystem.Version, Sites: not null, Decisions: not null,
            AvailabilityChanges: not null }, "Missing or invalid levy register.");
        authority = new(world, snapshot.Started);
        if (snapshot.Sites.Count == 0)
        {
            Require(snapshot.Started is null && snapshot.Decisions.Count == 0 && snapshot.AvailabilityChanges.Count == 0,
                "An empty register cannot issue levies.");
            opening = LevyWorldSnapshot.Empty;
            return;
        }
        var start = snapshot.Started;
        Require(start is { Date.IsValid: true, TurnIndex: >= 0 } && start.Value.TurnIndex <= world.Calendar.TurnIndex
            && economicStart?.TurnIndex <= start.Value.TurnIndex, "A levy needs a current fiscal calendar.");
        long turns = world.Calendar.TurnIndex - start.Value.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Value.Date)
            == turns / 2 * 7 + turns % 2 * start.Value.DaysInCurrentTurn, "Invalid levy calendar.");
        Require(snapshot.Sites.All(s => s is not null), "Missing levy site.");
        opening = (snapshot with { Decisions = [], AvailabilityChanges = [] }).Canonicalize();
        authority.RestoreAvailability(snapshot.AvailabilityChanges);
        foreach (var site in opening.Sites)
        {
            var seat = world.Population.OpeningSeat(site.LocalityId);
            Require(seat is not null && world.Economy.GetLocality(site.LocalityId) is not null
                && site.Capacity is > 0 and <= LevySystem.MaximumCapacity
                && world.Crises.Garrison(site.ArmyId)?.StopId == seat.StopId
                && world.Geography.TryGetArmy(site.ArmyId, out var army) && army.Strength <= int.MaxValue - site.Capacity,
                "The levy must back a single home garrison within the strength limit.");
            var post = new Post(site, seat.StopId);
            Require(posts.TryAdd(site.LocalityId, post) && byArmy.TryAdd(site.ArmyId, post)
                && byStop.TryAdd(seat.StopId, post), "Overlapping levy sites.");
            world.Population.PrepareLineage(site);
        }
    }

    public LocalLevy? GetLocality(EntityId localityId) => posts.GetValueOrDefault(localityId)?.State;

    public LevyWorldSnapshot CaptureSnapshot() => opening.Canonicalize() with
    {
        Decisions = decisions.ToArray(), AvailabilityChanges = authority.Changes.ToArray(),
    };

    internal void RecordAvailability(CampaignEvent item) => authority.RecordAvailability(item);

    public LevyOptions? Options(EntityId localityId, EntityId actorId) =>
        posts.TryGetValue(localityId, out var post)
            ? Options(post, world.Population.GetSeat(localityId)!, actorId, world.Calendar, null) : null;

    private LevyOptions? Options(Post post, PopulationSeat seat, EntityId actor, CampaignCalendar period, WarMoment? at)
    {
        var state = post.State;
        var site = state.Site;
        var id = site.LocalityId;
        var boundary = new WarMoment(period.Date, ResolutionPhase.StartOfDay, int.MinValue, default);
        if (seat.ControllerId is not { } owner || seat.Occupied
            || (state.FactionId.HasValue && state.FactionId != owner)
            || (at is { } moment ? world.Crises.FlagAt(site.ArmyId, moment)
                : world.Geography.TryGetArmy(site.ArmyId, out var army) ? army.FactionId : null) != owner
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || !(at is { } when ? authority.AvailableAt(person, when) : AuthorityHistory.Available(person.Condition)))
            return null;

        var mandate = world.Administration.EnabledAt(period) ? world.Administration.GetLocality(id)?.Mandate : null;
        EntityId? bloc = null;
        if (world.Crises.WarExecutive(owner, at) != actor)
        {
            if (mandate?.Appointment?.CharacterId != actor || mandate.Grant is not
                { Status: GrantStatus.Active, SubfactionId: { } sponsor } grant || grant.OwnerId != actor)
                return null;
            bloc = sponsor;
        }
        long people = world.Population.Residents(id);
        Int128 demand = (Int128)people * period.DaysInCurrentTurn + world.Economy.GetLocality(id)!.DemandRemainder;
        long reserve = people > 0 ? (long)((demand + 9) / 10) : 0;
        bool blocked = world.Espionage.DepotBlockedBefore(owner, seat.StopId, at ?? boundary);
        long surplus = Math.Max(0, seat.Stores - reserve);
        bool permission = post.Order is null && !blocked && (mandate is null || mandate.Appointment?.FactionId == owner)
            && seat.LocalAcceptance + (mandate?.Cooperation ?? 0) >= LevySystem.MinimumAcceptance
            && (!world.Construction.EnabledAt(period) || world.Construction.GetLocality(id) is null
                || (world.Construction.OperatingFacilities(id, owner) & (1 << (int)FacilityKind.CountyOffice)) != 0);
        int recruitable = 0;
        if (permission && state is { Active: 0, Captives: 0 })
        {
            long eligible = Math.Min(site.Capacity, world.Population.AvailableHouseholds(site));
            recruitable = (int)Math.Min(eligible, Math.Min(surplus, LevySystem.MaximumCapacity) * 10 / 7);
        }
        int resupply = permission ? (int)Math.Min(surplus, (state.Active * 28 - state.RationTenths) / 10) : 0;
        return new(owner, bloc, world.Population.CensusRevision(id), recruitable, resupply,
            post.Order is null && state.Active > 0, reserve, blocked,
            state.LastStatement is not null && post.StatementSponsor == owner, post.Deaths.GetValueOrDefault(owner));
    }
}
