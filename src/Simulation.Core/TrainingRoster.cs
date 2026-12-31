using static Simulation.Core.TrainingAction;

namespace Simulation.Core;

public sealed partial class ArmyWorldState
{
    internal void ReplayAssignment(ArmyReorganizedEventPayload assignment) => Record(assignment, true);

    internal void SetTrainedRoster(ArmyState roster) => armies[roster.ArmyId] = roster;
}

public sealed partial class TrainingWorldState
{
    internal sealed record Integration(EntityId ArmyId, EntityId UnitId, int Remaining, int Experience, int Cohesion);

    private static EntityId SetId(EntityId unit) => StableId.Hash("equipment_set", "trained_set.v1", unit.Value);
    private static EntityId LoadId(EntityId unit) => StableId.Hash("ammunition", "trained_load.v1", unit.Value);

    private static TrainingSite Stock(TrainingSite site, EntityId type, int change) => site with
    {
        Stock = Freeze(site.Stock.Select(k => k.TypeId == type ? k with { Kits = checked(k.Kits + change) } : k)),
    };

    private static UnitState NewUnit(TrainingJob job, TrainingStock kit, RecruitmentType type, EntityId site)
    {
        var equipment = new EquipmentSetState(SetId(job.UnitId), kit.WeaponId, kit.ArmorId, kit.MountId, job.People, 1000);
        int count = checked(kit.RoundsPerKit * job.People);
        IReadOnlyList<AmmunitionLoadState> loads = ArmyWorldState.RequiredAmmunition(type.Category) is { } kind
            ? Freeze<AmmunitionLoadState>([new(LoadId(job.UnitId), kind, count, count)]) : [];
        return new(ArmySystem.Version, job.UnitId, type.TypeId, type.NameKey, type.Category, type.CultureId,
            site, site, ServiceObligation.Standing, job.People, job.People, 0, 700, 700, 1000, 0, equipment, loads, []);
    }

    private static UnitState Reinforce(TrainingJob job, TrainingStock kit, UnitState old, out Integration recovery)
    {
        int total = checked(old.Manpower + job.People);
        // Broken sets cease to be issued equipment. A single new kit must
        // never make the previous destroyed inventory recoverable.
        int usable = old.Equipment.Condition == 0 ? 0 : old.Equipment.Equipped;
        int Blend(int veteran, int recruit) => (int)(((long)old.Manpower * veteran + (long)job.People * recruit) / total);
        recovery = new(job.ArmyId, old.UnitId, TrainingSystem.IntegrationDays,
            Blend(old.Experience, Math.Min(100, old.Experience)), old.Cohesion);
        int count = checked(kit.RoundsPerKit * job.People);
        var primary = ArmyWorldState.RequiredAmmunition(old.Category);
        return old with
        {
            Manpower = total, Experience = Blend(old.Experience, 0), Cohesion = Blend(old.Cohesion, 0),
            Equipment = old.Equipment with
            {
                Equipped = usable + job.People,
                Condition = (int)(((long)usable * old.Equipment.Condition + (long)job.People * 1000)
                    / (usable + job.People)),
            },
            Ammunition = Freeze(old.Ammunition.Select(a => a.Kind == primary
                ? a with { Capacity = checked(a.Capacity + count), Remaining = checked(a.Remaining + count) } : a)),
        };
    }

    private static ArmyState Edit(ArmyState army, EntityId general, EntityId unit, UnitState? replacement)
    {
        var group = army.Contingents.Single(c => c.GeneralId == general);
        var members = group.Units.Where(u => u.UnitId != unit);
        if (replacement is not null) members = members.Append(replacement);
        var updated = group with { Units = Freeze(members.OrderBy(u => u.UnitId)) };
        return army with
        {
            Revision = checked(army.Revision + 1),
            Contingents = Freeze(army.Contingents.Select(c => c.GeneralId == general ? updated : c)),
        };
    }

    private void CommitRoster(ArmyState roster, WarMoment point)
    {
        int strength = roster.Contingents.SelectMany(c => c.Units).Sum(u => u.Manpower);
        var change = new StrengthChange(point.EventId, point.Date, point.Phase, point.Priority, roster.ArmyId, strength);
        strengths.Add(change);
        if (!restoring)
        {
            IndexStrength(change);
            world.Geography.CommitStandingStrength(roster.ArmyId, strength);
        }
        world.Armies.SetTrainedRoster(roster);
    }

    private void Record(TrainingDecidedEventPayload d)
    {
        var r = d.Request;
        var post = sites[r.LocalityId];
        var site = post.Site;
        var queue = post.Queue;
        if (r.Action is Recruit or Replace)
        {
            if (r.Action == Recruit)
            {
                identities.Add(d.UnitId);
                identities.Add(SetId(d.UnitId));
                identities.Add(LoadId(d.UnitId));
            }
            world.Economy.PayRecruits(r.FactionId, d.Coins);
            world.Population.Recruit(site, d.People);
            site = Stock(site, r.TypeId, -d.Kits);
            busy.Add(r.GeneralId);
            queue = Freeze(queue.Append(new TrainingJob(d.OrderId, r.FactionId, r.ArmyId, r.GeneralId,
                r.TypeId, d.UnitId, r.Action, d.People, d.Days, 0, TrainingIssue.None)));
        }
        else
        {
            site = Stock(site, r.TypeId, d.Kits);
            if (r.Action == Cancel)
            {
                queue = Freeze(queue.Where(j => j.OrderId != d.OrderId));
                busy.Remove(r.GeneralId);
                world.Population.ReleaseRecruits(site, d.People, false);
            }
            else
            {
                var roster = Edit(world.Armies.GetArmy(r.ArmyId)!, r.GeneralId, d.UnitId, null);
                CommitRoster(roster, At(d));
                integration.Remove(d.UnitId);
                enlisted.Remove(d.UnitId, out int local);
                world.Population.ReleaseRecruits(site, local, false);
                world.Population.ReleaseVeterans(site, d.People - local);
            }
        }
        sites[r.LocalityId] = post with { Site = site, Queue = queue, Revision = d.Revision };
        sources.Add(d.CommandId);
        decisions.Add(d);
    }
}
