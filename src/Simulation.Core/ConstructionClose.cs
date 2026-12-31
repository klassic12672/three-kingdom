using static Simulation.Core.FacilityKind;
using static Simulation.Core.FacilityReason;

namespace Simulation.Core;

public sealed partial class ConstructionWorldState
{
    internal static bool Operates(LocalConstruction? site, FacilityKind kind) =>
        site is null || site.Facilities.Any(f => f.Kind == kind && f.Operational);

    private FacilityReason Permission(LocalConstruction state, PopulationSeat seat, int acceptance)
    {
        if (seat.Occupied) return Occupied;
        if (!state.Authorized || !seat.ControllerId.HasValue) return Unauthorized;
        if (world.Administration.GetLocality(state.LocalityId)?.Mandate.Appointment is not { } office
            || office.FactionId != seat.ControllerId) return NoAdministrator;
        return acceptance < ConstructionSystem.MinimumAcceptance ? LowAcceptance : None;
    }

    private static FacilityReason Access(FacilityKind kind, FacilityReason permission, bool office, bool connected)
    {
        if (permission != None) return permission;
        if (kind != CountyOffice && !office) return Prerequisite;
        if (kind == MarketHall && !connected) return Disconnected;
        return None;
    }

    // Calculate is called by planning, authoritative application and replay.
    // Everything below is staged until the economic receipt has been verified.
    internal LocalConstruction? Calculate(EconomySite economy, CampaignCalendar period,
        PopulationSeat seat, int acceptance, long foodCover, bool connected)
    {
        if (!EnabledAt(period) || !sites.TryGetValue(economy.LocalityId, out var site)) return null;
        var current = site.State;
        var permission = Permission(current, seat, acceptance);
        int days = period.DaysInCurrentTurn;
        long remaining = Math.Max(0, seat.Stores - foodCover);
        int upkeep = 0;
        bool office = false, revised = false;
        List<FacilityState> facilities = [];
        foreach (var f in current.Facilities)
        {
            var reason = Access(f.Kind, permission, office, connected);
            int missed = f.MissedUpkeep;
            bool damaged = f.Damaged;
            if (damaged) reason = Damaged;
            else if (reason == None)
            {
                if (remaining >= days)
                {
                    remaining -= days;
                    upkeep += days;
                    missed = 0;
                }
                else
                {
                    missed++;
                    damaged = missed >= 2;
                    revised |= damaged;
                    reason = damaged ? Damaged : InsufficientStores;
                }
            }
            var updated = f with { Damaged = damaged, MissedUpkeep = missed, Reason = reason };
            facilities.Add(updated);
            if (f.Kind == CountyOffice) office = updated.Operational;
        }

        var queue = current.Queue;
        int work = 0;
        ConstructionProject? finished = null;
        var blocked = None;
        if (queue.Count != 0)
        {
            var job = queue[0];
            blocked = Access(job.Kind, permission, office, connected);
            if (blocked == None)
            {
                int crews = world.Population.ConstructionCrews(current.LocalityId);
                if (crews == 0) blocked = NoWorkers;
                else if (remaining == 0) blocked = InsufficientStores;
                else
                {
                    // A future-dated order, a policy resumption or a new
                    // appointment cannot contribute labor before its own day.
                    int workDays = days;
                    if (site.WorkFrom is { } front)
                        workDays = Math.Min(workDays, days - (int)front.DaysSince(period.Date));
                    if (world.Administration.AppointmentStart(current.LocalityId) is { } accepted)
                        workDays = Math.Min(workDays, days - (int)accepted.DaysSince(period.Date));
                    work = (int)Math.Min(remaining, Math.Min(crews * workDays, job.WorkRequired - job.WorkDone));
                    var advanced = job with { WorkDone = job.WorkDone + work };
                    if (advanced.WorkDone == job.WorkRequired)
                    {
                        finished = advanced;
                        revised = true;
                        queue = Freeze(queue.Skip(1));
                        if (job.Repair) facilities.RemoveAll(f => f.Kind == job.Kind);
                        facilities.Add(NewBuilding(current.LocalityId, job.Kind));
                    }
                    else queue = Freeze(queue.Skip(1).Prepend(advanced));
                }
            }
        }

        var statement = new ConstructionStatement(period, upkeep, work, work, blocked, finished?.ProjectId,
            finished?.Kind, finished?.Repair == true);
        return current with
        {
            Revision = current.Revision + (revised ? 1 : 0),
            Facilities = Freeze(facilities.OrderBy(f => f.Kind)), Queue = queue, LastStatement = statement,
        };
    }

    internal object Receipt(IReadOnlyList<LocalConstruction> results, CampaignCalendar period) => new
    {
        Opening = opening.Started == period ? opening : null,
        Orders = decisions.Skip(sealedCount).ToArray(),
        Authority = authority.Changes.Skip(sealedChanges).TakeWhile(c => c.Date.DaysSince(period.Date) < period.DaysInCurrentTurn).ToArray(),
        Sites = results,
    };

    internal void Commit(IReadOnlyList<LocalConstruction> results)
    {
        var period = results[0].LastStatement!.Period;
        var date = period.Date.AddDays(period.DaysInCurrentTurn - 1);
        foreach (var result in results) sites[result.LocalityId].Replace(result, date);
        sealedCount = decisions.Count;
        while (sealedChanges < authority.Changes.Count && authority.Changes[sealedChanges].Date.CompareTo(date) <= 0) sealedChanges++;
    }
}
