namespace Simulation.Core;

public sealed partial class TrainingWorldState
{
    private static WarMoment At(StrengthChange c) => new(c.Date, c.Phase, c.Priority, c.EventId);
    private static WarMoment At(TrainingMovement c) => new(c.Date, c.Phase, c.Priority, c.EventId);
    private static WarMoment At(TrainingDecidedEventPayload d) =>
        new(d.Date, ResolutionPhase.Commands, d.Priority, TrainingSystem.EventId(d.Date, d.CommandId));

    private void IndexStrength(StrengthChange change)
    {
        if (!strengthHistory.TryGetValue(change.ArmyId, out var list)) strengthHistory.Add(change.ArmyId, list = []);
        Require(list.Count == 0 || At(list[^1]).CompareTo(At(change)) < 0, "Out-of-order strength change.");
        list.Add(change);
    }

    internal int StrengthAt(EntityId id, WarMoment point, int fallback)
    {
        if (!initialStrength.TryGetValue(id, out int strength)) return fallback;
        if (strengthHistory.TryGetValue(id, out var list))
            for (int i = list.Count - 1; i >= 0; i--)
                if (At(list[i]).CompareTo(point) < 0) return list[i].Strength;
        return strength;
    }

    private void RestoreMovements(TrainingWorldSnapshot snapshot)
    {
        foreach (var row in snapshot.Movements)
        {
            Require(row is { EventId.IsValid: true, Date.IsValid: true } && stations.ContainsKey(row.ArmyId)
                && world.Geography.Graph.TryGetStop(row.StopId, out _)
                && row.Date.CompareTo(Start!.Value.Date) >= 0 && row.Date.CompareTo(world.Calendar.Date) < 0
                && row.Phase is ResolutionPhase.Commands or ResolutionPhase.Systems,
                "Invalid station transition.");
            if (movements.Count != 0)
            {
                var prior = movements[^1];
                int comparison = At(prior).CompareTo(At(row));
                Require(comparison < 0 || comparison == 0 && prior.ArmyId.CompareTo(row.ArmyId) < 0,
                    "Out-of-order station evidence.");
            }
            movements.Add(row);
        }
    }

    private void AdvancePositions(WarMoment point)
    {
        while (movementCursor < movements.Count && At(movements[movementCursor]).CompareTo(point) < 0)
        {
            var row = movements[movementCursor++];
            var prior = stations[row.ArmyId];
            Require(prior != (row.StopId, row.Marching) && (prior.Stop == row.StopId ||
                world.Geography.Graph.GetRoutes(prior.Stop).Any(r => world.Geography.Graph.GetOtherStop(r, prior.Stop) == row.StopId)),
                "Invalid or disconnected training station change.");
            stations[row.ArmyId] = (row.StopId, row.Marching);
        }
    }

    internal bool TracksArmy(EntityId id) => stations.ContainsKey(id);

    internal bool TracksMovement(ICampaignEventPayload payload) => payload switch
    {
        MovementEventPayload move => stations.ContainsKey(move.ArmyId),
        InterceptionEventPayload clash => stations.ContainsKey(clash.FirstArmyId) || stations.ContainsKey(clash.SecondArmyId),
        _ => false,
    };

    internal void ObserveMovement(CampaignEvent item)
    {
        if (Start is null) return;
        if (item.Payload is MovementEventPayload movement) Track(movement.ArmyId);
        if (item.Payload is InterceptionEventPayload clash)
            foreach (var army in new[] { clash.FirstArmyId, clash.SecondArmyId }.Order()) Track(army);

        void Track(EntityId id)
        {
            if (!stations.TryGetValue(id, out var previous) || !world.Geography.TryGetArmy(id, out var army)) return;
            bool marching = army.ActiveRouteId.HasValue || army.PlannedRouteIds.Count > 0;
            if (previous == (army.CurrentStopId, marching)) return;
            movements.Add(new(item.EventId, item.ResolutionDate, item.Phase, item.Priority, id, army.CurrentStopId, marching));
            stations[id] = (army.CurrentStopId, marching);
            movementCursor++;
        }
    }

    internal readonly record struct Step(WarMoment Point, TrainingDecidedEventPayload? Order, ArmyReorganizedEventPayload? Assignment);

    internal IEnumerable<Step> Timeline(TrainingWorldSnapshot snapshot, ArmyWorldSnapshot army)
    {
        if (Start is not { } start) return [];
        var orders = snapshot.Decisions.Select(d =>
        {
            Require(d is { CommandId.IsValid: true, Date.IsValid: true, Request: not null }, "Missing training decision.");
            return new Step(At(d), d, null);
        });
        var assignments = army.Decisions.Where(d => d.Date.CompareTo(start.Date) >= 0)
            .Select(d => new Step(new(d.Date, ResolutionPhase.Commands, d.Priority, ArmySystem.EventId(d.Date, d.CommandId)), null, d));
        return orders.Concat(assignments).OrderBy(step => step.Point);
    }

    internal void RestoreStep(Step step, Func<EntityId, PopulationSeat> read, Action<EntityId, long> write)
    {
        if (step.Assignment is { } assignment)
        {
            world.Armies.ReplayAssignment(assignment);
            return;
        }
        var d = step.Order!;
        var command = CampaignCommand.Create(d.CommandId, d.ActorId, d.Date, d.Request, priority: d.Priority);
        var period = ValidateShape(command, d.Request);
        Require(d.Date.CompareTo(world.Calendar.Date) < 0, "Unsettled training decision.");
        AdvancePositions(step.Point);
        var seat = read(world.Population.OpeningSeat(d.Request.LocalityId)!.StopId);
        Require(Reduce(command, d.Request, period, seat) == d, "Historical training decision cannot be reproduced.");
        write(seat.StopId, seat.Stores - d.Provisions);
        Record(d);
    }
}
