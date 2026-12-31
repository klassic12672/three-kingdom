using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class PopulationWorldState : IAuthoritativePopulationQuery
{
    private readonly WorldState world;
    private readonly CampaignDate? openedOn;
    private readonly Dictionary<EntityId, Register> registers = [];
    private readonly Dictionary<EntityId, Register> seats = [];
    private readonly Dictionary<EntityId, PopulationGroup> origins = [];
    private readonly List<PopulationMovedEventPayload> movements = [];
    private readonly List<PopulationSeatChange> changes = [];
    private readonly Dictionary<EntityId, PopulationMovedEventPayload> byEvent = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly Dictionary<EntityId, (CampaignDate Date, long People)> traffic = [];
    private readonly IReadOnlyList<EntityId> localityIds;

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal PopulationWorldState(PopulationWorldSnapshot snapshot, WorldState world)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: PopulationSystem.Version, Registers: not null,
            Movements: not null, SeatChanges: not null }, "Missing or unsupported population register.");
        openedOn = snapshot.OpenedOn;
        Require(snapshot.Registers.Count == 0
            ? openedOn is null && snapshot.Movements.Count == 0 && snapshot.SeatChanges.Count == 0
            : openedOn is { IsValid: true } date && date.CompareTo(world.Calendar.Date) <= 0,
            "Invalid census opening date.");

        // Bound the whole population once. Repartitioning its households cannot
        // overflow a local total even if every group moves to the same county.
        Int128 total = 0;
        foreach (var entry in snapshot.Registers)
        {
            Require(entry is { Seat: not null, Groups: not null } && ValidSeat(entry.Seat)
                && entry.PublicOrder is >= 0 and <= 1000 && entry.Health is >= 0 and <= 1000
                && world.Geography.Graph.TryGetStop(entry.Seat.StopId, out var stop)
                && stop.LocalityId == entry.LocalityId, "Invalid locality, census seat or social conditions.");
            foreach (var g in entry.Groups)
            {
                Require(g is not null && g.GroupId.IsValid && g.GroupId.Value.StartsWith("population:", StringComparison.Ordinal)
                    && g.CultureId.IsValid && g.CultureId.Value.StartsWith("culture:", StringComparison.Ordinal)
                    && g.MembersPerHousehold is >= 1 and <= 100
                    && g.RegisteredHouseholds >= 0 && g.RefugeeHouseholds >= 0
                    && (g.RegisteredHouseholds > 0 || g.RefugeeHouseholds > 0)
                    && g.MilitaryAgePerHousehold >= 0 && g.MilitaryAgePerHousehold <= g.MembersPerHousehold
                    && g.SkilledPerHousehold >= 0 && g.SkilledPerHousehold <= g.MembersPerHousehold
                    && g.ElitesPerHousehold >= 0 && g.ElitesPerHousehold <= g.MembersPerHousehold
                    && origins.TryAdd(g.GroupId, g), "Invalid or duplicate population group.");
                total += ((Int128)g.RegisteredHouseholds + g.RefugeeHouseholds) * g.MembersPerHousehold;
                Require(total <= long.MaxValue, "Unsupported census size.");
            }
            var frozen = entry with { Groups = Array.AsReadOnly(entry.Groups.OrderBy(g => g.GroupId).ToArray()) };
            var register = new Register(frozen);
            Require(registers.TryAdd(entry.LocalityId, register) && seats.TryAdd(entry.Seat.StopId, register),
                "Only one census per locality is permitted.");
        }
        localityIds = Array.AsReadOnly(registers.Keys.Order().ToArray());
    }

    internal PopulationSeat? OpeningSeat(EntityId locality) => registers.GetValueOrDefault(locality)?.Opening.Seat;

    internal int ConstructionCrews(EntityId id)
    {
        int crews = 0;
        foreach (var g in registers[id].Groups.Values)
        {
            if (g.SkilledPerHousehold == 0 || dependantGroups.Contains(g.GroupId)) continue;
            crews += (int)Math.Min(ConstructionSystem.MaximumCrews - crews, g.RegisteredHouseholds);
            if (crews == ConstructionSystem.MaximumCrews) break;
        }
        return crews;
    }

    internal (long People, long Registered, long Skilled, int Health, EntityId? LargestGroup) ProductionInputs(EntityId id)
    {
        var register = registers[id];
        long registered = 0, skilled = 0, largest = 0;
        EntityId? group = null;
        foreach (var profile in register.Groups.Values)
        {
            if (!dependantGroups.Contains(profile.GroupId)) registered += profile.RegisteredHouseholds;
            skilled += profile.RegisteredHouseholds * profile.SkilledPerHousehold;
            if (profile.RegisteredHouseholds > largest)
            {
                group = profile.GroupId;
                largest = profile.RegisteredHouseholds;
            }
        }
        return (register.People, registered, skilled, register.Opening.Health, group);
    }

    private static bool ValidSeat(PopulationSeat s) => s.StopId.IsValid && s.ControllerId is not { IsValid: false }
        && s.Stores >= 0 && s.LocalAcceptance is >= 0 and <= 1000;

    public PopulationWorldSnapshot CaptureSnapshot() => new(PopulationSystem.Version, openedOn,
        localityIds.Select(id => registers[id].Opening).ToArray(), movements.ToArray(), changes.ToArray());

    public IReadOnlyList<EntityId> GetLocalityIds() => localityIds;

    public PopulationSeat? GetSeat(EntityId localityId) => registers.TryGetValue(localityId, out var register)
        ? PopulationSeat.From(world.Geography.WarSeat(register.SeatId)) : null;

    public LocalityPopulation? GetLocality(EntityId localityId) => GetSeat(localityId) is { } seat
        ? registers[localityId].Summary(seat) : null;

    private sealed class Register(LocalityCensus opening)
    {
        internal LocalityCensus Opening => opening;
        internal EntityId SeatId => opening.Seat.StopId;
        internal long Revision { get; private set; }
        internal long People { get; private set; } = opening.Groups.Sum(PeopleIn);
        internal readonly SortedDictionary<EntityId, PopulationGroup> Groups =
            new(opening.Groups.ToDictionary(g => g.GroupId));

        private LocalityPopulation? cached;
        private PopulationSeat? lastSeat;

        private static long PeopleIn(PopulationGroup g) =>
            (g.RegisteredHouseholds + g.RefugeeHouseholds) * g.MembersPerHousehold;

        internal void Update(PopulationGroup group, long registered, long refugees, bool advance = true)
        {
            var existing = Groups.GetValueOrDefault(group.GroupId);
            var updated = group with
            {
                RegisteredHouseholds = (existing?.RegisteredHouseholds ?? 0) + registered,
                RefugeeHouseholds = (existing?.RefugeeHouseholds ?? 0) + refugees,
            };
            if (updated.RegisteredHouseholds == 0 && updated.RefugeeHouseholds == 0)
                Groups.Remove(group.GroupId);
            else
                Groups[group.GroupId] = updated;
            People += (registered + refugees) * group.MembersPerHousehold;
            if (advance) Revision++;
            cached = null;
        }

        internal LocalityPopulation Summary(PopulationSeat seat)
        {
            if (cached is not null && lastSeat == seat) return cached;
            long registered = 0, displaced = 0, refugees = 0, militaryAge = 0, skilled = 0, elites = 0;
            foreach (var g in Groups.Values)
            {
                long households = g.RegisteredHouseholds + g.RefugeeHouseholds;
                registered += g.RegisteredHouseholds;
                displaced += g.RefugeeHouseholds;
                refugees += g.RefugeeHouseholds * g.MembersPerHousehold;
                militaryAge += households * g.MilitaryAgePerHousehold;
                skilled += households * g.SkilledPerHousehold;
                elites += households * g.ElitesPerHousehold;
            }

            // These are instantaneous indicators. Only a paid settlement consumes
            // stores here. A ratio never rounds a person or carries a debit forward.
            int food = People == 0 || seat.Stores >= People ? 1000 : (int)((Int128)seat.Stores * 1000 / People);
            int pressure = People == 0 ? 0 : (int)((Int128)refugees * 1000 / People);
            int order = Math.Max(0, Math.Min(opening.PublicOrder, seat.LocalAcceptance)
                - pressure / 4 - (seat.Occupied ? 250 : 0));
            int health = Math.Max(0, opening.Health - (1000 - food) / 2 - pressure / 8);
            lastSeat = seat;
            return cached = new(opening.LocalityId, SeatId, Revision, registered, displaced, People, refugees,
                militaryAge, skilled, elites, order, health, food, Array.AsReadOnly(Groups.Values.ToArray()));
        }
    }
}
