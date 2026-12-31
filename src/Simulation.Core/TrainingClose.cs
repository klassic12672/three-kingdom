using static Simulation.Core.TrainingIssue;

namespace Simulation.Core;

public sealed partial class TrainingWorldState
{
    internal sealed record Settlement(WarMoment Point, IReadOnlyList<LocalTraining> Sites,
        IReadOnlyList<ArmyState> Graduated, IReadOnlyList<TrainingJob> Removed, IReadOnlyList<Integration> Integrations,
        IReadOnlyList<Integration> Integrated, object Receipt);

    private TrainingIssue Continuity(TrainingJob job, PopulationSeat seat, CampaignCalendar period, WarMoment point)
    {
        var army = world.Armies.GetArmy(job.ArmyId)!;
        var service = Service(army, job.GeneralId, seat, point);
        if (service != None) return service;
        if (world.Espionage.DepotBlockedBefore(job.FactionId, seat.StopId, point)) return Disrupted;
        var wing = army.Contingents.Single(c => c.GeneralId == job.GeneralId);
        var type = world.Recruitment.Type(job.TypeId)!;
        var check = world.Recruitment.Admission(wing, type, job.FactionId,
            world.Geography.Graph.TryGetStop(seat.StopId, out var stop) ? stop.LocalityId : default,
            job.People, job.Action == TrainingAction.Replace, point, period);
        return check is { Permitted: true } ? None : Permission;
    }

    // Plan against the same end-of-period facts for all sites. No enrollment,
    // graduation, cancellation or stock change commits until the fiscal digest agrees.
    internal Settlement? Calculate(CampaignCalendar period, Func<EntityId, PopulationSeat> read)
    {
        if (Start is not { } start || period.TurnIndex < start.TurnIndex) return null;
        var date = period.Date.AddDays(period.DaysInCurrentTurn - 1);
        var point = new WarMoment(date, ResolutionPhase.Economy, 0, EconomySystem.CloseEventId(date));
        if (restoring) AdvancePositions(point);
        List<LocalTraining> results = [];
        List<TrainingJob> removed = [];
        List<ArmyState> graduations = [];
        List<Integration> pending = [], finished = [];
        foreach (var state in sites.Values)
        {
            var site = state.Site;
            var seat = read(world.Population.OpeningSeat(site.LocalityId)!.StopId);
            List<TrainingJob> queue = [];
            int released = 0, elapsed = 0;
            TrainingJob? completed = null;
            foreach (var job in state.Queue)
            {
                if (seat.Occupied || seat.ControllerId != job.FactionId
                    || world.Crises.FlagAt(job.ArmyId, point) != job.FactionId)
                {
                    site = Stock(site, job.TypeId, job.People);
                    released += job.People;
                    removed.Add(job);
                    continue;
                }
                if (state.Queue[0].OrderId != job.OrderId)
                {
                    queue.Add(job with { BlockedBy = Busy });
                    continue;
                }
                var reason = Continuity(job, seat, period, point);
                if (reason != None)
                {
                    queue.Add(job with { BlockedBy = reason });
                    continue;
                }
                elapsed = Math.Min(period.DaysInCurrentTurn, job.DaysRequired - job.DaysDone);
                var advanced = job with { DaysDone = job.DaysDone + elapsed, BlockedBy = None };
                if (advanced.DaysDone != job.DaysRequired)
                {
                    queue.Add(advanced);
                    continue;
                }
                var army = world.Armies.GetArmy(job.ArmyId)!;
                var kit = site.Stock.Single(k => k.TypeId == job.TypeId);
                UnitState unit;
                if (job.Action == TrainingAction.Recruit)
                    unit = NewUnit(job, kit, world.Recruitment.Type(job.TypeId)!, site.LocalityId);
                else
                {
                    var veteran = army.Contingents.SelectMany(c => c.Units).Single(u => u.UnitId == job.UnitId);
                    unit = Reinforce(job, kit, veteran, out var recovery);
                    pending.Add(recovery);
                }
                graduations.Add(Edit(army, job.GeneralId, job.UnitId, unit));
                completed = job;
                removed.Add(job);
            }
            var statement = new TrainingStatement(period, completed?.OrderId, completed?.UnitId,
                elapsed, completed?.People ?? 0, released, released);
            results.Add(new(site, state.Revision + (state.Queue.Count > 0 ? 1 : 0), Freeze(queue), statement));
        }

        foreach (var row in integration.Values.OrderBy(i => i.UnitId))
        {
            var army = world.Armies.GetArmy(row.ArmyId)!;
            var group = army.Contingents.Single(c => c.Units.Any(u => u.UnitId == row.UnitId));
            if (stations[row.ArmyId].Marching || world.Wars.CommittedAt(row.ArmyId, point)
                || !world.Armies.Available(army.CommanderId, point) || !world.Armies.Available(group.GeneralId, point))
                pending.Add(row);
            else if (row.Remaining > period.DaysInCurrentTurn)
                pending.Add(row with { Remaining = row.Remaining - period.DaysInCurrentTurn });
            else finished.Add(row);
        }
        var receipt = new
        {
            Opening = period == start ? opening : null,
            Decisions = decisions.Skip(sealedDecisions).ToArray(),
            Positions = movements.Skip(sealedMovements).Take(movementCursor - sealedMovements).ToArray(),
            Sites = results, Graduations = graduations, Pending = pending, Integrated = finished,
        };
        return new(point, results, graduations, removed, pending, finished, receipt);
    }

    internal void Commit(Settlement batch)
    {
        foreach (var site in batch.Sites)
        {
            sites[site.Site.LocalityId] = site;
            world.Population.ReleaseRecruits(site.Site, site.LastStatement!.Released, true);
        }
        foreach (var job in batch.Removed) busy.Remove(job.GeneralId);
        foreach (var site in batch.Sites)
            if (site.LastStatement is { UnitId: { } unit, EnteredService: > 0 } result)
                enlisted[unit] = enlisted.GetValueOrDefault(unit) + result.EnteredService;
        foreach (var army in batch.Graduated) CommitRoster(army, batch.Point);
        integration.Clear();
        foreach (var row in batch.Integrations) integration.Add(row.UnitId, row);
        foreach (var row in batch.Integrated)
        {
            var army = world.Armies.GetArmy(row.ArmyId)!;
            var wing = army.Contingents.Single(c => c.Units.Any(u => u.UnitId == row.UnitId));
            var member = wing.Units.Single(u => u.UnitId == row.UnitId);
            world.Armies.SetTrainedRoster(Edit(army, wing.GeneralId, row.UnitId,
                member with { Experience = row.Experience, Cohesion = row.Cohesion }));
        }
        sealedDecisions = decisions.Count;
        sealedMovements = movementCursor;
    }
}
