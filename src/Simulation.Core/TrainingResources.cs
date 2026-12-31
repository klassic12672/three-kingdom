namespace Simulation.Core;

public sealed partial class PopulationWorldState
{
    // Both muster systems remove the same worker from the same household.
    // A training site can share an existing levy lineage, including its dependants.
    private static LevySite Pool(TrainingSite s) => new(s.LocalityId, s.GroupId, default, s.Capacity);
    internal void PrepareTraining(TrainingSite site)
    {
        PrepareLineage(Pool(site));
        var id = TrainingSystem.Veterans(site.GroupId);
        Require(origins.TryAdd(id, new(id, origins[site.GroupId].CultureId, 0, 0, 1, 1, 0, 0)),
            "Reserved veteran group already exists.");
    }

    internal void CheckVeteranCapacity(IEnumerable<int> strengths)
    {
        Int128 total = 0;
        foreach (var register in registers.Values) total += register.People;
        foreach (int count in strengths) total += count;
        Require(total <= long.MaxValue, "The census cannot accommodate disbanded soldiers.");
    }

    internal EntityId TrainingCulture(TrainingSite site) => origins[site.GroupId].CultureId;
    internal long Candidates(TrainingSite site) => AvailableHouseholds(Pool(site));
    internal void Recruit(TrainingSite site, int count) => Enlist(Pool(site), count);
    internal void ReleaseRecruits(TrainingSite site, int count, bool displaced) => ReturnPeople(Pool(site), count, displaced);
    internal void ReleaseVeterans(TrainingSite site, int count)
    {
        if (count > 0) Adjust(Pool(site), TrainingSystem.Veterans(site.GroupId), 0, count);
    }
}

public sealed partial class EconomyWorldState
{
    internal void PayRecruits(EntityId faction, int amount)
    {
        long available = GetTreasury(faction);
        Require(amount > 0 && amount <= available, "Insufficient treasury for training.");
        treasury[faction] = available - amount;
    }
}

public sealed partial class LevyWorldState
{
    internal int MaxLevy(EntityId army) => byArmy.GetValueOrDefault(army)?.State.Site.Capacity ?? 0;
}

public sealed partial class ProgressionWorldState
{
    internal OwnerProgress? TrainingGrants(EntityId id, WarMoment at) =>
        opening.Started is { } start && at.Date.CompareTo(start.Date) >= 0 && branches.TryGetValue(id, out var branch)
            ? Evaluate(branch, at.Date.Year, at) : null;
}

public sealed partial class RecruitmentWorldState
{
    internal RecruitmentType? Type(EntityId id) => typeIndexes.TryGetValue(id, out int index) ? rules.Catalog.Types[index] : null;

    // Apply the same permission rules as the private forecast at the actual
    // event position. Only added headcount consumes command capacity. Once a
    // batch enlists, it no longer has to find its own households in the census.
    internal RecruitmentAssessment? Admission(ContingentState wing, RecruitmentType type, EntityId flag,
        EntityId locality, int people, bool replace, WarMoment point, CampaignCalendar period)
    {
        if (!profiles.TryGetValue(wing.GeneralId, out var profile)
            || !world.Characters.TryGetCharacterProfile(wing.GeneralId, out var general)) return null;
        Dictionary<RecruitmentRequirement, ResearchStatus> grants = [];
        void Index(ResearchScope scope, EntityId id)
        {
            if (world.Progression.TrainingGrants(id, point) is not { } owner) return;
            foreach (var state in owner.Nodes)
                foreach (var grant in state.Node.Unlocks) grants.Add(new(scope, grant), state);
        }
        Index(ResearchScope.Faction, flag);
        if (world.Politics.GetSubfaction(wing.OwnerId) is { } bloc && world.Crises.ResearchSponsor(bloc, point) == flag)
            Index(ResearchScope.Subfaction, wing.OwnerId);
        if (general.FamilyId.HasValue) Index(ResearchScope.Family, general.FamilyId.Value);
        var capacity = Capacity(profile, wing);
        var rule = profile.Permissions.SingleOrDefault(r => r.Category == type.Category);
        int facilities = world.Construction.EnabledAt(period) ? world.Construction.OperatingFacilities(locality, flag) : 0;
        return Evaluate(type with { Manpower = people }, rule, general, capacity, grants, [type.CultureId], facilities,
            !replace && capacity.FreeSlots == 0 ? [new(RecruitmentIssue.UnitLimit)] : []);
    }
}
