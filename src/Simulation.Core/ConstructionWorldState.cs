using System.Diagnostics.CodeAnalysis;
using static Simulation.Core.FacilityKind;

namespace Simulation.Core;

public sealed partial class ConstructionWorldState : IAuthoritativeConstructionQuery
{
    private sealed class Site(ConstructionSite definition, PopulationSeat seat, EconomySite economy)
    {
        internal PopulationSeat Seat { get; set; } = seat;
        internal EconomySite Economy { get; } = economy;
        internal CampaignDate? WorkFrom { get; private set; }
        internal LocalConstruction State { get; set; } = new(definition.LocalityId, 0, definition.Authorized,
            Freeze(definition.Existing.Select(k => NewBuilding(definition.LocalityId, k))), [], null);
        internal List<(PopulationSeat Seat, LocalConstruction State, CampaignDate Through)> Previous { get; } = [];

        internal void Replace(LocalConstruction revised, CampaignDate when)
        {
            if (revised.Revision != State.Revision) Previous.Add((Seat, State, when));
            if (State.Queue.FirstOrDefault()?.ProjectId != revised.Queue.FirstOrDefault()?.ProjectId
                || (!State.Authorized && revised.Authorized))
                WorkFrom = when;
            State = revised;
        }
    }

    private readonly WorldState world;
    private readonly ConstructionWorldSnapshot opening;
    private readonly Dictionary<EntityId, Site> sites = [];
    private readonly Dictionary<EntityId, Site> seats = [];
    private readonly List<ConstructionDecidedEventPayload> decisions = [];
    private readonly HashSet<EntityId> sources = [];
    private int sealedCount;

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> items) => Array.AsReadOnly(items.ToArray());

    private static FacilityState NewBuilding(EntityId id, FacilityKind kind) =>
        new(ConstructionSystem.BuildingId(id, kind), kind, false, 0, FacilityReason.Commissioning);

    private static bool Supported(EconomySite economy, FacilityKind kind) => kind switch
    {
        CountyOffice => true,
        Irrigation => economy.FarmPlots > 0,
        MarketHall => economy.MarketStalls > 0 && economy.TradeRouteId.HasValue,
        _ => false,
    };

    internal ConstructionWorldState(ConstructionWorldSnapshot snapshot, WorldState world, CampaignCalendar? civilStart)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: ConstructionSystem.Version, Sites: not null, Decisions: not null, AvailabilityChanges: not null },
            "Missing or unsupported construction register.");
        authority = new(world, snapshot.Started);
        if (snapshot.Sites.Count == 0)
        {
            Require(snapshot.Started is null && snapshot.Decisions.Count == 0 && snapshot.AvailabilityChanges.Count == 0, "An empty register cannot have projects.");
            opening = ConstructionWorldSnapshot.Empty;
            return;
        }

        var start = snapshot.Started;
        Require(start is { Date.IsValid: true, TurnIndex: >= 0 } && civilStart.HasValue
            && start.Value.TurnIndex >= civilStart.Value.TurnIndex && start.Value.TurnIndex <= world.Calendar.TurnIndex,
            "Public works require an active civil calendar.");
        long turns = world.Calendar.TurnIndex - start.Value.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Value.Date)
            == turns / 2 * 7 + turns % 2 * start.Value.DaysInCurrentTurn, "Invalid construction start date.");
        Require(snapshot.Sites.All(s => s is { Existing: not null }), "Missing construction site.");
        opening = (snapshot with { Decisions = [], AvailabilityChanges = [] }).Canonicalize();
        authority.RestoreAvailability(snapshot.AvailabilityChanges);
        foreach (var definition in opening.Sites)
        {
            var id = definition.LocalityId;
            var economy = world.Economy.GetLocality(id)?.Site;
            var seat = world.Population.OpeningSeat(id);
            var built = definition.Existing;
            Require(seat is not null && economy is not null && world.Administration.GetLocality(id) is not null,
                "A construction site must belong to a configured civil locality.");
            Require(built.Distinct().Count() == built.Count && built.All(k => Supported(economy, k))
                && (built.Count == 0 || built.Contains(CountyOffice)), "Invalid opening facilities or prerequisites.");
            var site = new Site(definition, seat, economy);
            Require(sites.TryAdd(id, site) && seats.TryAdd(seat.StopId, site), "Duplicate construction site.");
        }
    }

    public LocalConstruction? GetLocality(EntityId localityId) => sites.GetValueOrDefault(localityId)?.State;

    public ConstructionWorldSnapshot CaptureSnapshot() =>
        opening.Canonicalize() with { Decisions = decisions.ToArray(), AvailabilityChanges = authority.Changes.ToArray() };

    internal bool EnabledAt(CampaignCalendar period) => opening.Started is { } start && period.TurnIndex >= start.TurnIndex;

    private static bool Controlled(PopulationSeat seat) => seat is { Occupied: false, ControllerId: not null };

    internal void TrackSeat(PopulationSeat seat, CampaignDate date)
    {
        if (!seats.TryGetValue(seat.StopId, out var site)) return;
        var previous = site.Seat;
        if (date.CompareTo(opening.Started!.Value.Date) >= 0 &&
            (previous.ControllerId != seat.ControllerId || previous.Occupied != seat.Occupied))
        {
            Require(!site.State.Authorized || Controlled(previous), "The opening seat cannot authorize construction.");
            // A hostile takeover damages the office once. Ratifying peace or
            // restoring title does not deliver another blow to the buildings.
            bool damage = seat.Occupied && (!previous.Occupied || previous.ControllerId != seat.ControllerId);
            var current = site.State;
            site.Replace(current with
            {
                Authorized = false, Revision = current.Revision + 1, LastStatement = null,
                Facilities = Freeze(current.Facilities.Select(f => f with
                {
                    Damaged = f.Damaged || damage && f.Kind == CountyOffice,
                    Reason = seat.Occupied ? FacilityReason.Occupied : FacilityReason.Unauthorized,
                })),
            }, date);
        }
        site.Seat = seat;
    }

    internal void ValidateRestoredState()
    {
        foreach (var site in sites.Values)
        {
            Require(!site.State.Authorized || Controlled(site.Seat), "An occupied or uncontrolled site cannot be authorized.");
            var live = world.Population.GetSeat(site.State.LocalityId)!;
            Require(site.Seat.ControllerId == live.ControllerId && site.Seat.Occupied == live.Occupied,
                "Construction and census seat authority disagree.");
        }
    }
}
