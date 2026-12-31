using static Simulation.Core.ReadinessIssue;

namespace Simulation.Core;

public sealed partial class ArmyWorldState
{
    private readonly Dictionary<EntityId, ArmyStatus> reports = [];

    // A current executive may inspect a vacant command. A former ruler or a
    // commander in custody cannot use a previously cached private report.
    public bool CanInspect(EntityId armyId, EntityId actorId) =>
        armies.TryGetValue(armyId, out var roster) && Available(actorId, null)
        && world.Geography.TryGetArmy(armyId, out var force)
        && (roster.CommanderId == actorId || world.Wars.GetExecutive(force.FactionId) == actorId);

    internal bool Available(EntityId actor, WarMoment? point) =>
        world.Characters.TryGetCharacterProfile(actor, out var person)
        && (point.HasValue ? authority.AvailableAt(person, point.Value) : AuthorityHistory.Available(person.Condition));

    public ArmyStatus? GetStatus(EntityId armyId)
    {
        if (!armies.TryGetValue(armyId, out var roster) || !world.Geography.TryGetArmy(armyId, out var force))
            return null;
        bool moving = force.ActiveRouteId.HasValue || force.PlannedRouteIds.Count != 0;
        bool committed = world.Wars.CommittedAt(armyId, null);
        var absent = roster.Contingents.Select(c => c.GeneralId).Where(g => !Available(g, null)).ToArray();
        bool commander = !absent.Contains(roster.CommanderId);
        if (reports.TryGetValue(armyId, out var prior) && ReferenceEquals(prior.Roster, roster)
            && prior.FactionId == force.FactionId && prior.CurrentStopId == force.CurrentStopId
            && prior.Mode == force.TransportMode && prior.Stance == force.Stance && prior.Marching == moving
            && prior.Committed == committed && prior.Supply == force.Supply && prior.DailySupplyDemand == force.DailySupplyDemand
            && prior.UnavailableGenerals.SequenceEqual(absent)) return prior;

        var common = commander ? None : NoCommander;
        if (moving) common |= Marching;
        if (force.Supply == 0 || force.Supply / 3 < force.DailySupplyDemand) common |= InsufficientSupply;
        List<UnitReadiness> units = [];
        foreach (var group in roster.Contingents)
        {
            var flags = absent.Contains(group.GeneralId) ? common | NoGeneral : common;
            foreach (var unit in group.Units) units.Add(Assess(unit, flags));
        }
        return reports[armyId] = new(roster, force.FactionId, force.CurrentStopId, force.TransportMode,
            force.Stance, moving, force.Supply, force.DailySupplyDemand, force.Strength, committed, commander,
            Array.AsReadOnly(absent), units.AsReadOnly());
    }

    private static UnitReadiness Assess(UnitState u, ReadinessIssue issues)
    {
        // This is a report of limiting factors, independent of the aggregate
        // political battle outcome. The equipment count cannot exceed manpower.
        int readiness = issues == None ? (int)(1000L * u.Equipment.Equipped / u.AuthorizedStrength) : 0;
        readiness = Math.Min(readiness, Math.Min(u.Equipment.Condition, Math.Min(u.Training, u.Cohesion)));
        readiness = Math.Min(readiness, Math.Min(u.MoraleBaseline, 1000 - u.Fatigue));
        if (u.Manpower < u.AuthorizedStrength) issues |= Understrength;
        if (u.Equipment.Equipped < u.Manpower || u.Equipment.Condition == 0) issues |= MissingEquipment;
        if (u.Fatigue == 1000) issues |= Exhausted;
        if (RequiredAmmunition(u.Category) is { } kind && u.Ammunition.Single(a => a.Kind == kind).Remaining == 0)
        {
            issues |= EmptyAmmunition;
            readiness = 0;
        }
        return new(u.UnitId, readiness, issues);
    }
}
