using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class ArmyWorldState : IAuthoritativeArmyQuery
{
    private readonly WorldState world;
    private readonly CampaignCalendar? started;
    private readonly AuthorityHistory authority;
    private readonly SortedDictionary<EntityId, ArmyState> armies = [];
    private readonly List<ArmyReorganizedEventPayload> decisions = [];
    private readonly HashSet<EntityId> sources = [];

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    private static bool Is(EntityId id, string prefix) => id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    internal ArmyWorldState(ArmyWorldSnapshot snapshot, WorldState world)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: ArmySystem.Version, Armies: not null, Decisions: not null,
            AvailabilityChanges: not null }, "Missing or unsupported army register.");
        started = snapshot.Started;
        authority = new(world, started);
        if (snapshot.Armies.Count == 0)
        {
            Require(!started.HasValue && snapshot.Decisions.Count == 0 && snapshot.AvailabilityChanges.Count == 0,
                "An empty army register cannot have orders or authority changes.");
            return;
        }
        Require(started is { Date.IsValid: true, TurnIndex: >= 0 }
            && started.Value.TurnIndex <= world.Calendar.TurnIndex, "Missing or future army register.");
        long turns = world.Calendar.TurnIndex - started.Value.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(started.Value.Date)
            == turns / 2 * 7 + turns % 2 * started.Value.DaysInCurrentTurn, "Invalid army calendar.");
        authority.RestoreAvailability(snapshot.AvailabilityChanges);
        world.Wars.ValidateArmyCustody(started.Value.Date, authority);

        HashSet<EntityId> instances = [];
        Dictionary<EntityId, UnitCategory> types = [];
        var start = new WarMoment(started.Value.Date, ResolutionPhase.StartOfDay, int.MinValue, default);
        foreach (var roster in snapshot.Armies)
        {
            ValidateRoster(roster, instances, types, start);
            armies.Add(roster.ArmyId, ArmyWorldSnapshot.CanonicalArmy(roster));
        }
        if (world.Training.Start is not { } activation)
        {
            RestoreOrders(snapshot.Decisions);
            return;
        }

        // Today's roster has already been checked against the final map.
        // Rewind pre-activation assignments from the opening copy, then let
        // the fiscal replay interleave later transfers with training results.
        Require(snapshot.Decisions.All(d => d is { Date.IsValid: true, Request: not null, CommandId.IsValid: true }),
            "Incomplete assignment in training history.");
        var initial = world.Training.OpeningForces;
        Require(initial.Count == armies.Count && initial.All(f => armies.ContainsKey(f.Roster.ArmyId)),
            "Training must account for all standing forces.");
        armies.Clear();
        instances.Clear();
        foreach (var force in initial)
        {
            ValidateRoster(force.Roster, instances, types, start, true);
            armies.Add(force.Roster.ArmyId, ArmyWorldSnapshot.CanonicalArmy(force.Roster));
        }
        RestoreOrders(snapshot.Decisions.Where(d => d.Date.CompareTo(activation.Date) < 0).ToArray());
    }

    private void ValidateRoster(ArmyState army, HashSet<EntityId> seen,
        Dictionary<EntityId, UnitCategory> types, WarMoment start, bool opening = false)
    {
        Require(army is { ContractVersion: ArmySystem.Version, Revision: >= 0, Transport: not null,
                Contingents.Count: >= 1 and <= ArmySystem.MaximumGenerals }
            && Is(army.ArmyId, "army:") && Is(army.NameKey, "loc:") && seen.Add(army.ArmyId)
            && world.Crises.Garrison(army.ArmyId) is { } mandate
            && mandate.FactionId == army.OriginFactionId && mandate.CommanderId == army.CommanderId,
            "An army needs a unique geographic force, its original sponsor and garrison commander.");

        Require(world.Geography.TryGetArmy(army.ArmyId, out var force), "Unknown geographic army.");
        foreach (var load in army.Transport)
            Require(load is { Capacity: > 0, Used: >= 0 } && load.Used <= load.Capacity
                && Enum.IsDefined(load.Kind) && Is(load.TransportId, "transport:") && seen.Add(load.TransportId),
                "Invalid or reused transport.");

        long total = 0;
        int count = 0;
        foreach (var wing in army.Contingents)
        {
            Require(wing is { ContractVersion: ArmySystem.Version, Units.Count: >= 1 and <= ArmySystem.UnitsPerGeneral }
                && Is(wing.ContingentId, "contingent:") && seen.Add(wing.ContingentId)
                && Is(wing.GeneralId, "character:") && seen.Add(wing.GeneralId)
                && (wing.GeneralId == army.CommanderId || world.Crises.GetMilitaryAllegiance(wing.GeneralId) is null)
                && world.Characters.TryGetCharacterProfile(wing.GeneralId, out var general)
                && CharacterWorldState.IsAdultAt(general.BirthDate, start.Date) && authority.AvailableAt(general, start)
                && world.Politics.RecordedMembership(wing.GeneralId) is { } membership
                && membership.FactionId == army.OriginFactionId
                && (wing.OwnerId == army.OriginFactionId || wing.OwnerId == membership.SubfactionId),
                "Each contingent needs a distinct eligible general, sponsor and one to six units.");
            foreach (var unit in wing.Units)
            {
                ValidateUnit(unit, seen, types);
                total += unit.Manpower;
                count++;
            }
        }
        Require(count <= ArmySystem.MaximumUnits && army.Contingents.Any(c => c.GeneralId == army.CommanderId)
            && total == (opening ? world.Geography.StrengthAt(force, start) : force.Strength),
            "The commander and all standing personnel must be accounted for exactly once.");
    }

    private void ValidateUnit(UnitState u, HashSet<EntityId> seen, Dictionary<EntityId, UnitCategory> types)
    {
        Require(u is { ContractVersion: ArmySystem.Version, Ammunition: not null, Formations: not null,
                Manpower: > 0, Experience: >= 0 and <= 1000, MoraleBaseline: >= 0 and <= 1000,
                Cohesion: >= 0 and <= 1000, Training: >= 0 and <= 1000, Fatigue: >= 0 and <= 1000 }
            && u.Manpower <= u.AuthorizedStrength && Is(u.UnitId, "unit:") && seen.Add(u.UnitId)
            && Is(u.NameKey, "loc:") && Is(u.TypeId, "unit_type:") && Is(u.CultureId, "culture:")
            && Enum.IsDefined(u.Category) && Enum.IsDefined(u.Service)
            && (!types.TryGetValue(u.TypeId, out var category) || category == u.Category)
            && world.Geography.Graph.TryGetLocality(u.HomeLocalityId, out _)
            && world.Geography.Graph.TryGetLocality(u.RecruitmentLocalityId, out _)
            && u.Formations.All(f => Is(f, "formation:")) && u.Formations.Distinct().Count() == u.Formations.Count,
            "Invalid unit identity, provenance, strength, training or formations.");
        types[u.TypeId] = u.Category;
        bool mounted = u.Category is UnitCategory.LightCavalry or UnitCategory.ShockCavalry
            or UnitCategory.HorseArchers or UnitCategory.HeavyHybridCavalry;
        Require(u.Equipment is { Equipped: >= 0, Condition: >= 0 and <= 1000 } kit && kit.Equipped <= u.Manpower
            && Is(kit.SetId, "equipment_set:") && seen.Add(kit.SetId) && Is(kit.WeaponId, "equipment:")
            && (kit.ArmorId is not { } armor || Is(armor, "equipment:"))
            && (kit.MountId is { } mount ? Is(mount, "equipment:") : !mounted),
            "Invalid equipment issue or missing mounts.");
        HashSet<AmmunitionKind> kinds = [];
        foreach (var load in u.Ammunition)
            Require(load is { Capacity: > 0, Remaining: >= 0 } && load.Remaining <= load.Capacity
                && Is(load.LoadId, "ammunition:") && seen.Add(load.LoadId)
                && Enum.IsDefined(load.Kind) && kinds.Add(load.Kind), "Invalid, duplicate or shared ammunition load.");
        Require(RequiredAmmunition(u.Category) is not { } needed || kinds.Contains(needed),
            "A ranged unit must record its primary ammunition, including empty loads.");
    }

    internal static AmmunitionKind? RequiredAmmunition(UnitCategory category) => category switch
    {
        UnitCategory.Archers or UnitCategory.HorseArchers => AmmunitionKind.Arrows,
        UnitCategory.Crossbowmen => AmmunitionKind.Bolts,
        _ => null,
    };

    public ArmyState? GetArmy(EntityId armyId) => armies.GetValueOrDefault(armyId);

    public ArmyWorldSnapshot CaptureSnapshot() => new(ArmySystem.Version, started, armies.Values.ToArray(),
        decisions.ToArray(), authority.Changes.ToArray());

    internal void RecordAvailability(CampaignEvent item) => authority.RecordAvailability(item);
}
