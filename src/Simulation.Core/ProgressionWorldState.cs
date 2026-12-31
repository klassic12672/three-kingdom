using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class ProgressionWorldState : IAuthoritativeProgressionQuery
{
    private readonly WorldState world;
    private readonly ProgressionWorldSnapshot opening;
    private readonly AuthorityHistory authority;
    private readonly Dictionary<EntityId, Branch> branches = [];
    private readonly List<ResearchAdvancedEventPayload> decisions = [];
    private readonly HashSet<EntityId> sources = [];

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal ProgressionWorldState(ProgressionWorldSnapshot snapshot, WorldState world, CampaignCalendar? worksStart)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: ProgressionSystem.Version, Catalog.ContractVersion: ProgressionSystem.Version,
            Catalog.Nodes: not null, Owners: not null, Decisions: not null, AvailabilityChanges: not null },
            "Missing or unsupported progression register.");
        authority = new(world, snapshot.Started);
        if (snapshot.Owners.Count == 0)
        {
            Require(snapshot.Started is null && snapshot.Catalog.Nodes.Count == 0 && snapshot.Decisions.Count == 0
                && snapshot.AvailabilityChanges.Count == 0, "An empty register cannot contain research.");
            opening = ProgressionWorldSnapshot.Empty;
            return;
        }

        var start = snapshot.Started;
        Require(start is { Date.IsValid: true, TurnIndex: >= 0 } && start.Value.TurnIndex <= world.Calendar.TurnIndex,
            "Invalid progression start.");
        long turns = world.Calendar.TurnIndex - start.Value.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Value.Date)
            == turns / 2 * 7 + turns % 2 * start.Value.DaysInCurrentTurn, "Invalid progression calendar.");
        Require(snapshot.Owners.All(o => o is not null), "Missing research owner.");
        snapshot.Catalog.Validate();
        opening = (snapshot with { Decisions = [], AvailabilityChanges = [] }).Canonicalize();
        var archetypes = opening.Catalog.TopologicalOrder().GroupBy(n => n.ArchetypeId)
            .ToDictionary(g => g.Key, g => g.ToArray());
        foreach (var owner in opening.Owners)
        {
            var id = owner.OwnerId;
            Require(archetypes.TryGetValue(owner.ArchetypeId, out var nodes), "Unknown research archetype.");
            Require(nodes[0].Track == ResearchTrack.Legacy
                ? ProgressionCatalog.HasPrefix(id, "family:") && world.Characters.HasFamily(id)
                : world.Politics.GetFaction(id) is not null || world.Politics.GetSubfaction(id) is not null,
                "Unknown owner or incompatible research track.");
            bool needsSite = nodes.Any(n => n.RequiredFacility.HasValue);
            Require(owner.LocalityId.HasValue == needsSite && (!needsSite
                || worksStart?.TurnIndex <= start.Value.TurnIndex && world.Construction.GetLocality(owner.LocalityId!.Value) is not null),
                "Institutional prerequisites need a designated public works site.");
            Require(branches.TryAdd(id, new(owner, nodes)), "Duplicate research owner.");
            if (world.Politics.GetFaction(id) is not null)
                foreach (var grant in nodes.SelectMany(n => n.Unlocks))
                {
                    if (grant.Id == ProgressionSystem.IrrigationPermit) permits.Add((id, FacilityKind.Irrigation), []);
                    if (grant.Id == ProgressionSystem.MarketPermit) permits.Add((id, FacilityKind.MarketHall), []);
                }
        }
        authority.RestoreAvailability(snapshot.AvailabilityChanges);
    }

    public ProgressionWorldSnapshot CaptureSnapshot() => opening.Canonicalize() with
    {
        Decisions = decisions.ToArray(), AvailabilityChanges = authority.Changes.ToArray(),
    };

    public OwnerProgress? GetOwner(EntityId ownerId) => branches.TryGetValue(ownerId, out var branch)
        ? Evaluate(branch, world.Calendar.Date.Year, null) : null;

    public bool HasCapability(EntityId ownerId, Capability capability) =>
        GetOwner(ownerId)?.Nodes.Any(s => s.Active && s.Node.Unlocks.Contains(capability)) == true;

    public bool CanDirect(EntityId ownerId, EntityId actorId) =>
        branches.ContainsKey(ownerId) && CanDirect(ownerId, actorId, world.Calendar.Date, null);

    private bool CanDirect(EntityId id, EntityId actor, CampaignDate date, WarMoment? point)
    {
        if (!world.Characters.TryGetCharacterProfile(actor, out var person)
            || !CharacterWorldState.IsAdultAt(person.BirthDate, date)
            || !(point is { } at ? authority.AvailableAt(person, at) : AuthorityHistory.Available(person.Condition)))
            return false;
        if (ProgressionCatalog.HasPrefix(id, "family:")) return person.FamilyId == id;
        if (world.Politics.GetSubfaction(id) is { } bloc) return bloc.LeaderCharacterId == actor;
        return world.Crises.WarExecutive(id, point) == actor;
    }

    // The historical seat belongs to the construction replay cursor. Looking up
    // live geography here would let a late occupation invalidate earlier studies.
    private OwnerProgress Evaluate(Branch branch, int year, WarMoment? point)
    {
        int facilities = 0;
        if (branch.Owner.LocalityId is { } id)
        {
            var owner = branch.Owner.OwnerId;
            var sponsor = world.Politics.GetSubfaction(owner) is { } bloc
                ? world.Crises.ResearchSponsor(bloc, point) : owner;
            if (sponsor.HasValue) facilities = world.Construction.OperatingFacilities(id, sponsor.Value);
        }
        return branch.Evaluate(year, facilities);
    }

    internal bool PermitsBuild(EntityId faction, FacilityKind kind, WarMoment point)
    {
        if (opening.Started is not { } start || point.Date.CompareTo(start.Date) < 0
            || !permits.ContainsKey((faction, kind))) return true;
        var permit = kind == FacilityKind.Irrigation ? ProgressionSystem.IrrigationPermit : ProgressionSystem.MarketPermit;
        // Only a branch explicitly teaching this permit changes admission to
        // the queue. Existing facilities, repairs and work already funded stay.
        return Evaluate(branches[faction], point.Date.Year, point).Nodes
            .Any(s => s.Active && s.Node.Unlocks.Any(c => c.Id == permit));
    }

    internal void RecordAvailability(CampaignEvent item) => authority.RecordAvailability(item);
}

public sealed partial class ConstructionWorldState
{
    internal int OperatingFacilities(EntityId id, EntityId sponsor)
    {
        var mandate = world.Administration.GetLocality(id)?.Mandate;
        if (!sites.TryGetValue(id, out var site) || !site.State.Authorized || site.Seat.Occupied
            || site.Seat.ControllerId != sponsor || mandate?.Appointment?.FactionId != sponsor
            || site.Seat.LocalAcceptance + mandate.Cooperation < ConstructionSystem.MinimumAcceptance)
            return 0;
        int mask = 0;
        foreach (var facility in site.State.Facilities)
            if (facility.Operational) mask |= 1 << (int)facility.Kind;
        return mask;
    }
}
