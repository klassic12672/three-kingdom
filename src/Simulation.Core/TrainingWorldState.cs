using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Simulation.Core;

public static partial class TrainingSystem
{
    public static void ValidateSites(IReadOnlyList<TrainingSite> sites)
    {
        static bool Is(EntityId id, string prefix) => id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);
        if (sites is not { Count: >= 1 and <= 1160 })
            throw new SimulationValidationException("A training catalog requires 1 to 1,160 sites.");
        HashSet<EntityId> used = [];
        foreach (var site in sites)
        {
            if (site is not { Capacity: >= 1 and <= MaximumCapacity, Stock.Count: >= 1 and <= RecruitmentSystem.MaximumTypes }
                || !Is(site.LocalityId, "locality:") || !Is(site.GroupId, "population:")
                || !used.Add(site.LocalityId) || !used.Add(site.GroupId))
                throw new SimulationValidationException("Invalid or duplicate training site or group.");
            HashSet<EntityId> types = [];
            foreach (var kit in site.Stock)
                if (kit is not { Kits: >= 0 and <= MaximumCapacity, RoundsPerKit: >= 0 and <= 1000 }
                    || !Is(kit.TypeId, "unit_type:") || !types.Add(kit.TypeId) || !Is(kit.WeaponId, "equipment:")
                    || kit.ArmorId is { } armor && !Is(armor, "equipment:")
                    || kit.MountId is { } mount && !Is(mount, "equipment:"))
                    throw new SimulationValidationException("Invalid equipment stock or duplicate training type.");
        }
    }
}

public sealed partial class TrainingWorldState : IAuthoritativeTrainingQuery
{
    private readonly WorldState world;
    private TrainingWorldSnapshot opening = TrainingWorldSnapshot.Empty;
    private readonly SortedDictionary<EntityId, LocalTraining> sites = [];
    private readonly Dictionary<EntityId, (EntityId Stop, bool Marching)> stations = [];
    private readonly Dictionary<EntityId, int> initialStrength = [];
    private readonly Dictionary<EntityId, List<StrengthChange>> strengthHistory = [];
    private readonly List<TrainingMovement> movements = [];
    private readonly List<StrengthChange> strengths = [];
    private readonly List<TrainingDecidedEventPayload> decisions = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly HashSet<EntityId> identities = [];
    private readonly Dictionary<EntityId, int> enlisted = [];
    private readonly Dictionary<EntityId, Integration> integration = [];
    private readonly HashSet<EntityId> busy = [];
    private int movementCursor, sealedMovements, sealedDecisions;
    private bool restoring = true;

    internal CampaignCalendar? Start => opening.Started;
    internal IReadOnlyList<TrainingForce> OpeningForces => opening.Forces;
    internal bool HasTrainingOrder(EntityId generalId) => busy.Contains(generalId);
    public LocalTraining? GetLocality(EntityId id) => sites.GetValueOrDefault(id);
    public int IntegrationRemaining(EntityId id) => integration.GetValueOrDefault(id)?.Remaining ?? 0;

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());

    // Geography, war and coup restoration precede the full economic replay.
    // Index dated strength here and prove every change again at its origin.
    internal TrainingWorldState(TrainingWorldSnapshot snapshot, WorldState world)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: TrainingSystem.Version, Sites: not null, Forces: not null,
            Decisions: not null, Movements: not null, StrengthChanges: not null }, "Incomplete training register.");
        if (snapshot.Started is not { } start)
        {
            Require(snapshot is { Sites.Count: 0, Forces.Count: 0, Decisions.Count: 0, Movements.Count: 0,
                StrengthChanges.Count: 0 }, "An inactive training register cannot hold stock or orders.");
            return;
        }
        TrainingSystem.ValidateSites(snapshot.Sites);
        Require(start.Date.IsValid && start.TurnIndex >= 0 && start.TurnIndex <= world.Calendar.TurnIndex
            && snapshot.Forces.Count > 0, "Training needs an opening army register.");
        long turns = world.Calendar.TurnIndex - start.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Date)
            == turns / 2 * 7 + turns % 2 * start.DaysInCurrentTurn, "Invalid training start date.");
        foreach (var force in snapshot.Forces)
        {
            Require(force is { Roster.Contingents: not null } && world.Geography.Graph.TryGetStop(force.StopId, out _)
                && force.Roster.Contingents.All(c => c is { Units: not null } && c.Units.All(u => u is { Manpower: > 0 })),
                "Invalid force at training activation.");
            long count = force.Roster.Contingents.SelectMany(c => c.Units).Sum(u => (long)u.Manpower);
            Require(count is > 0 and <= int.MaxValue && initialStrength.TryAdd(force.Roster.ArmyId, (int)count),
                "Duplicate or oversized training force.");
            stations.Add(force.Roster.ArmyId, (force.StopId, force.Marching));
        }
        opening = snapshot;
        foreach (var change in snapshot.StrengthChanges)
        {
            Require(change is { EventId.IsValid: true, Date.IsValid: true, Strength: > 0 }
                && change.Date.CompareTo(start.Date) >= 0 && change.Date.CompareTo(world.Calendar.Date) < 0
                && change.Phase is ResolutionPhase.Commands or ResolutionPhase.Economy
                && initialStrength.ContainsKey(change.ArmyId), "Invalid military strength record.");
            IndexStrength(change);
        }
        RestoreMovements(snapshot);
    }

    internal void Bind(CampaignCalendar? economyStart, CampaignCalendar? recruitmentStart, LevyWorldSnapshot levies,
        ProgressionCatalog catalog)
    {
        if (Start is not { } start) return;
        Require(economyStart?.TurnIndex <= start.TurnIndex && recruitmentStart?.TurnIndex <= start.TurnIndex,
            "Training requires active recruitment permissions and fiscal sites.");
        opening = (opening with { Decisions = [], Movements = [], StrengthChanges = [] }).Canonicalize();
        world.Recruitment.ValidateBindings(world.Armies.CaptureSnapshot(), catalog);
        foreach (var grant in catalog.Nodes.SelectMany(n => n.Unlocks))
            if (grant.Kind == CapabilityKind.Unit) identities.Add(grant.Id);
        foreach (var force in opening.Forces)
        {
            var cap = levies.Sites.SingleOrDefault(s => s.ArmyId == force.Roster.ArmyId)?.Capacity ?? 0;
            Require(initialStrength[force.Roster.ArmyId] <= int.MaxValue - cap, "Opening strength leaves no levy capacity.");
            foreach (var unit in force.Roster.Contingents.SelectMany(c => c.Units))
            {
                identities.Add(unit.UnitId);
                identities.Add(unit.Equipment.SetId);
                foreach (var load in unit.Ammunition) identities.Add(load.LoadId);
            }
        }
        world.Population.CheckVeteranCapacity(initialStrength.Values);
        foreach (var site in opening.Sites)
        {
            Require(world.Economy.GetLocality(site.LocalityId) is not null, "Training requires a local economy.");
            world.Population.PrepareTraining(site);
            foreach (var kit in site.Stock)
            {
                var type = world.Recruitment.Type(kit.TypeId);
                Require(type is not null && world.Population.TrainingCulture(site) == type.CultureId,
                    "Training type must match the source culture.");
                bool cavalry = type.Category is UnitCategory.LightCavalry or UnitCategory.ShockCavalry
                    or UnitCategory.HorseArchers or UnitCategory.HeavyHybridCavalry;
                Require((!cavalry || kit.MountId.HasValue)
                    && (kit.RoundsPerKit > 0) == ArmyWorldState.RequiredAmmunition(type.Category).HasValue,
                    "The training stock lacks compatible mounts or primary ammunition.");
            }
            sites.Add(site.LocalityId, new(site, 0, [], null));
        }
    }

    internal void FinishRestore(TrainingWorldSnapshot snapshot, ArmyWorldSnapshot roster)
    {
        if (Start.HasValue)
        {
            Require(movementCursor == movements.Count && strengths.SequenceEqual(snapshot.StrengthChanges)
                && decisions.SequenceEqual(snapshot.Decisions), "Training history was not fully reproduced.");
            foreach (var (id, position) in stations)
                Require(world.Geography.TryGetArmy(id, out var army) && army.CurrentStopId == position.Stop
                    && position.Marching == (army.ActiveRouteId.HasValue || army.PlannedRouteIds.Count > 0),
                    "Final training station disagrees with the campaign map.");
            var expected = roster.Canonicalize();
            Require(JsonSerializer.SerializeToUtf8Bytes(expected, CanonicalJson.Options).AsSpan().SequenceEqual(
                JsonSerializer.SerializeToUtf8Bytes(world.Armies.CaptureSnapshot(), CanonicalJson.Options)),
                "The standing roster differs from training and assignment history.");
        }
        restoring = false;
    }

    public TrainingWorldSnapshot CaptureSnapshot() => opening with
    {
        Forces = opening.Forces.ToArray(), Sites = opening.Sites.ToArray(), Decisions = decisions.ToArray(),
        Movements = movements.ToArray(), StrengthChanges = strengths.ToArray(),
    };
}
