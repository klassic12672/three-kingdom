namespace Simulation.Core;

public sealed partial class PopulationWorldState
{
    // A contributing household remains on the census with one person away.
    // Derived profiles move and settle by the same rules as all other people.
    private readonly HashSet<EntityId> dependantGroups = [];
    private readonly HashSet<EntityId> preparedLineages = [];

    internal void PrepareLineage(LevySite site)
    {
        Require(registers.TryGetValue(site.LocalityId, out var register)
            && register.Opening.Groups.Any(g => g.GroupId == site.GroupId && g.MilitaryAgePerHousehold > 0),
            "The levy needs an original military-age lineage at this census seat.");
        if (!preparedLineages.Add(site.GroupId)) return;
        var original = origins[site.GroupId];
        int craft = Math.Min(1, original.SkilledPerHousehold);
        int elite = original.ElitesPerHousehold == original.MembersPerHousehold ? 1 : 0;
        var home = LevySystem.Dependants(site.GroupId);
        var single = LevySystem.Returnees(site.GroupId);
        Require(!origins.ContainsKey(home) && !origins.ContainsKey(single), "Reserved levy lineage already exists.");
        if (original.MembersPerHousehold == 1) return;
        dependantGroups.Add(home);
        origins.Add(home, new(home, original.CultureId, 0, 0, original.MembersPerHousehold - 1,
            original.MilitaryAgePerHousehold - 1, original.SkilledPerHousehold - craft, original.ElitesPerHousehold - elite));
        origins.Add(single, new(single, original.CultureId, 0, 0, 1, 1, craft, elite));
    }

    internal long AvailableHouseholds(LevySite site) =>
        registers[site.LocalityId].Groups.GetValueOrDefault(site.GroupId)?.RegisteredHouseholds ?? 0;

    internal long CensusRevision(EntityId id) => registers[id].Revision;
    internal long Residents(EntityId id) => registers[id].People;

    private void Adjust(LevySite site, EntityId group, int registered, int refugees, bool more = false)
    {
        registers[site.LocalityId].Update(origins[group], registered, refugees, !more);
        revisions.Add(new(site.LocalityId, null, group, registered, refugees, false, more));
    }

    internal void Enlist(LevySite site, int count)
    {
        bool family = origins[site.GroupId].MembersPerHousehold > 1;
        Adjust(site, site.GroupId, -count, 0, family);
        if (family) Adjust(site, LevySystem.Dependants(site.GroupId), count, 0);
    }

    internal void ReturnPeople(LevySite site, int count, bool displaced)
    {
        if (count == 0) return;
        if (origins[site.GroupId].MembersPerHousehold == 1)
        {
            Adjust(site, site.GroupId, displaced ? 0 : count, displaced ? count : 0);
            return;
        }

        // Reconstitute only families that still live here. A previous move by
        // the family cannot transfer residents back from a different locality.
        var id = LevySystem.Dependants(site.GroupId);
        var home = registers[site.LocalityId].Groups.GetValueOrDefault(id);
        int settled = (int)Math.Min(count, home?.RegisteredHouseholds ?? 0);
        int refugees = (int)Math.Min(count - settled, home?.RefugeeHouseholds ?? 0);
        int alone = count - settled - refugees;
        if (settled + refugees != 0)
        {
            Adjust(site, id, -settled, -refugees, true);
            Adjust(site, site.GroupId, displaced ? 0 : settled, refugees + (displaced ? settled : 0), alone > 0);
        }
        if (alone > 0) Adjust(site, LevySystem.Returnees(site.GroupId), 0, alone);
    }
}
