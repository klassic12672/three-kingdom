using static Simulation.Core.RecruitmentAccess;
using static Simulation.Core.RecruitmentIssue;

namespace Simulation.Core;

public sealed partial class RecruitmentWorldState
{
    private sealed record Inputs(ArmyStatus Army, EntityId? Locality, RecruitmentIssue? SiteIssue,
        long CensusRevision, int Facilities, OwnerProgress? Faction, OwnerProgress? Bloc, OwnerProgress? Family);
    private readonly Dictionary<EntityId, (Inputs Source, RecruitmentOptions Report)> reports = [];

    public RecruitmentAssessment? Assess(EntityId armyId, EntityId generalId, EntityId typeId) =>
        typeIndexes.TryGetValue(typeId, out int index) ? GetOptions(armyId, generalId)?.Types[index] : null;

    public RecruitmentOptions? GetOptions(EntityId armyId, EntityId generalId)
    {
        if (!profiles.TryGetValue(generalId, out var profile)
            || world.Armies.GetStatus(armyId) is not { } army
            || army.Roster.Contingents.SingleOrDefault(c => c.GeneralId == generalId) is not { } wing
            || !world.Characters.TryGetCharacterProfile(generalId, out var general)) return null;

        // Check the army's actual stop. Neither the unit's place of origin
        // nor the static map culture proves a recruitable population.
        var location = world.Geography.Graph.TryGetStop(army.CurrentStopId, out var stop) ? stop.LocalityId : (EntityId?)null;
        var seat = location is { } id ? world.Population.GetSeat(id) : null;
        RecruitmentIssue? siteIssue = seat is null || seat.StopId != army.CurrentStopId ? NoSeat
            : seat.ControllerId != army.FactionId ? ForeignControl : seat.Occupied ? Occupied : null;
        bool local = !siteIssue.HasValue;
        var bloc = world.Politics.GetSubfaction(wing.OwnerId);
        var inputs = new Inputs(army, location, siteIssue,
            local ? world.Population.CensusRevision(location!.Value) : 0,
            local ? world.Construction.OperatingFacilities(location!.Value, army.FactionId) : 0,
            world.Progression.GetOwner(army.FactionId),
            bloc is not null && world.Crises.ResearchSponsor(bloc, null) == army.FactionId
                ? world.Progression.GetOwner(bloc.SubfactionId) : null,
            general.FamilyId is { } family ? world.Progression.GetOwner(family) : null);

        // Report caches are private to this world. Character aptitudes and
        // the normalized catalog are constant for these serving generals.
        if (reports.TryGetValue(generalId, out var previous) && previous.Source == inputs)
            return previous.Report;

        var capacity = Capacity(profile, wing);
        var cultures = local ? world.Population.RecruitmentCultures(location!.Value) : null;
        var grants = new Dictionary<RecruitmentRequirement, ResearchStatus>();
        void Index(ResearchScope scope, OwnerProgress? progress)
        {
            if (progress is null) return;
            foreach (var status in progress.Nodes)
                foreach (var grant in status.Node.Unlocks) grants.Add(new(scope, grant), status);
        }
        Index(ResearchScope.Faction, inputs.Faction);
        Index(ResearchScope.Subfaction, inputs.Bloc);
        Index(ResearchScope.Family, inputs.Family);

        var common = new List<RecruitmentBlock>();
        if (!army.CommanderAvailable) common.Add(new(CommanderUnavailable));
        if (army.UnavailableGenerals.Contains(generalId)) common.Add(new(GeneralUnavailable));
        if (army.Committed) common.Add(new(ArmyCommitted));
        if (army.Marching) common.Add(new(Marching));
        if (siteIssue is { } issue) common.Add(new(issue));
        if (capacity.FreeSlots == 0) common.Add(new(UnitLimit));

        var permissions = profile.Permissions.ToDictionary(p => p.Category);
        var types = rules.Catalog.Types.Select(type => Evaluate(type, permissions.GetValueOrDefault(type.Category),
            general, capacity, grants, cultures, inputs.Facilities, common)).ToArray();
        var report = new RecruitmentOptions(armyId, wing.ContingentId, generalId, army.FactionId,
            location, army.Roster.Revision, capacity, Array.AsReadOnly(types));
        reports[generalId] = (inputs, report);
        return report;
    }

    private static RecruitmentAssessment Evaluate(RecruitmentType type, CategoryPermission? rule,
        AuthoritativeCharacterProfile general, CommandCapacity capacity,
        Dictionary<RecruitmentRequirement, ResearchStatus> grants, HashSet<EntityId>? cultures,
        int facilities, List<RecruitmentBlock> common)
    {
        var blocks = new List<RecruitmentBlock>(common);
        var baseline = rule?.Access ?? Forbidden;
        bool exception = rule?.AptitudeId is { } aptitude && general.AptitudeIds.Contains(aptitude)
            || rule?.Unlock is { } key && grants.GetValueOrDefault(key)?.Active == true;
        var effective = exception ? Normal : baseline;
        if (effective == Forbidden) blocks.Add(new(CategoryForbidden));
        if (effective == Unlockable) blocks.Add(new(UnlockRequired, rule!.Unlock, AptitudeId: rule.AptitudeId));
        if (rule is { Cultures.Count: > 0 } && !rule.Cultures.Contains(type.CultureId)) blocks.Add(new(CultureRestricted));
        if (capacity.FreeManpower < type.Manpower) blocks.Add(new(ManpowerLimit));

        // Do not probe the population or institutions of a foreign or occupied seat.
        if (cultures is not null)
        {
            if (!cultures.Contains(type.CultureId)) blocks.Add(new(NoLocalRecruits));
            if (type.RequiredFacility is { } facility && (facilities & (1 << (int)facility)) == 0)
                blocks.Add(new(FacilityRequired, Facility: facility));
        }
        foreach (var requirement in type.Requirements)
        {
            var status = grants.GetValueOrDefault(requirement);
            if (status is not { Completed: true }) blocks.Add(new(CapabilityRequired, requirement));
            else if (!status.Active) blocks.Add(new(CapabilitySuspended, requirement, status.MissingFacility));
        }
        int days = type.TrainingDays + (effective == Penalized ? rule!.ExtraTrainingDays : 0);
        return new(type, baseline, effective, blocks.Count == 0 ? days : null, blocks.AsReadOnly()) { Permission = rule };
    }
}

public sealed partial class PopulationWorldState
{
    internal HashSet<EntityId> RecruitmentCultures(EntityId id) =>
        registers[id].Groups.Values.Where(g => g.RegisteredHouseholds > 0 && g.MilitaryAgePerHousehold > 0
            && !dependantGroups.Contains(g.GroupId)).Select(g => g.CultureId).ToHashSet();
}
