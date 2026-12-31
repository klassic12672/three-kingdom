using static Simulation.Core.LevyRelease;

namespace Simulation.Core;

public sealed partial class WarWorldState
{
    internal IReadOnlyList<WarResolvedEventPayload> LevyHistory => ledger;
}

public sealed partial class LevyWorldState
{
    private int warCursor;
    private int sealedOrders;
    private int sealedChanges;

    internal sealed record Settlement(SortedDictionary<EntityId, LocalLevy> Results, int Through, object Receipt);

    // War history restores before fiscal history. Validate the old standing
    // army first, then prove every supplementary count against its paid period.
    internal LevySupport? Support(WarPresence force)
    {
        if (!force.Available || !byArmy.TryGetValue(force.ArmyId, out var post)
            || post.Stop != force.StopId || post.State.FactionId != force.FactionId || post.State.Ready <= 0)
            return null;
        return new(LevySystem.Version, post.State.Site.LocalityId, post.State.Ready);
    }

    internal void ValidateCoverage()
    {
        var history = world.Wars.LevyHistory;
        for (int i = warCursor; i < history.Count; i++)
            Require(history[i].Decision.Evidence.Forces.All(f => f.Levy is null)
                && (opening.Started is not { } start || history[i].Decision.Date.CompareTo(start.Date) < 0),
                "Unsettled war evidence outside the levy calendar.");
    }

    private sealed record Engagement(EntityId WarId, EntityId BattleId, bool Lost, bool Captured);

    internal Settlement? Calculate(CampaignCalendar period, Func<EntityId, PopulationSeat> read)
    {
        if (opening.Started is not { } start || period.TurnIndex < start.TurnIndex) return null;
        var next = period.NextTurn();
        var history = world.Wars.LevyHistory;
        int index = warCursor;
        Dictionary<EntityId, Engagement> fighting = [];
        HashSet<EntityId> raids = [], ended = [];
        while (index < history.Count && history[index].Decision.Date.CompareTo(next.Date) < 0)
        {
            var item = history[index++];
            var decision = item.Decision;
            if (decision.Date.CompareTo(start.Date) < 0)
            {
                Require(decision.Evidence.Forces.All(f => f.Levy is null), "Levy evidence predates activation.");
                continue;
            }
            foreach (var force in decision.Evidence.Forces)
                Require(force.Levy == Support(force), "The garrison lacks the recorded levy strength.");
            if (!item.Result.Active) ended.Add(item.Result.WarId);
            // Peace and review records retain the previous result. Settle the
            // engagement exactly once, at its original Resolve decision.
            if (decision.Request.Action != WarAction.Resolve) continue;
            var result = item.Result.Result!;
            if (item.Transfer is { Occupied: true } take && byStop.TryGetValue(take.StopId, out var target))
                raids.Add(target.State.Site.LocalityId);
            foreach (var force in decision.Evidence.Forces)
            {
                if (force.Levy is not { } levy) continue;
                var row = result.Performance.Single(p => p.ArmyId == force.ArmyId);
                if (row.FightingSide is not { } side) continue;
                Require(fighting.TryAdd(levy.LocalityId, new(item.Result.WarId, result.BattleId,
                    side != result.Winner, result.Capture?.PrisonerId == row.CommanderId)),
                    "A levy cannot fight twice in the same period.");
            }
        }

        var boundary = new WarMoment(next.Date, ResolutionPhase.StartOfDay, int.MinValue, default);
        SortedDictionary<EntityId, LocalLevy> results = [];
        foreach (var (id, post) in posts)
        {
            var seat = read(post.Stop);
            var flag = world.Crises.FlagAt(post.State.Site.ArmyId, boundary);
            results.Add(id, Settle(post, period, seat, flag, fighting.GetValueOrDefault(id), raids.Contains(id), ended));
        }
        var receipt = new
        {
            Opening = period == start ? opening : null,
            Orders = decisions.Skip(sealedOrders).ToArray(),
            Changes = authority.Changes.Skip(sealedChanges).TakeWhile(c => c.Date.CompareTo(next.Date) < 0).ToArray(),
            Posts = results.Values.ToArray(),
        };
        return new(results, index, receipt);
    }

    private LocalLevy Settle(Post post, CampaignCalendar period, PopulationSeat seat, EntityId? flag,
        Engagement? fight, bool raided, HashSet<EntityId> ended)
    {
        var state = post.State;
        var order = post.Order;
        int killed = fight is null ? 0 : fight.Lost ? (state.Ready + 3) / 4 : state.Ready / 10;
        int taken = fight?.Captured == true ? (state.Ready - killed + 3) / 4 : 0;
        int captives = state.Captives + taken;
        var war = taken > 0 ? fight!.WarId : state.CaptiveWarId;
        int released = war.HasValue && ended.Contains(war.Value) ? captives : 0;
        captives -= released;
        int remaining = state.Active - killed - taken;
        int food = state.RationTenths;
        int eaten = 0, ready = 0, hunger = 0;
        var reason = None;
        if (remaining > 0)
        {
            if (raided || seat.Occupied || state.FactionId != seat.ControllerId || flag != state.FactionId)
                reason = ControlLost;
            else if (order?.Request.Action == LevyAction.Disband) reason = Ordered;
            else
            {
                // Each issued unit covers ten soldier-days. Pay in advance for
                // the entire following turn. A partial issue cannot add force.
                int days = period.NextTurn().DaysInCurrentTurn;
                int need = remaining * days;
                eaten = Math.Min(need, food);
                // A site has a single outstanding prisoner group. Survivors
                // guard home until that conflict ends, even if its officer
                // is separately released and leads a different campaign.
                if (eaten == need) ready = captives == 0 ? remaining : 0;
                else hunger = state.UnfedDays + days - eaten / remaining;
                if (hunger >= 7) reason = Starvation;
            }
        }
        int returned = reason == None ? 0 : remaining;
        remaining -= returned;
        int balance = Math.Min(remaining * 28, food - eaten);
        int lost = food - eaten - balance;
        var raidGroup = raided ? world.Population.ProductionInputs(state.Site.LocalityId).LargestGroup : null;
        var statement = new LevyStatement(period, order?.Request.Action == LevyAction.Raise ? order.Request.Amount : 0,
            order?.StoresSpent ?? 0, eaten, lost, killed, taken, released, returned, reason,
            raided ? (int)Math.Min(10, seat.Stores) : 0, raidGroup, fight?.BattleId);
        return state with
        {
            Active = remaining, Ready = ready, RationTenths = balance, UnfedDays = remaining == 0 ? 0 : hunger,
            Killed = state.Killed + killed, Captives = captives, CaptiveWarId = captives > 0 ? war : null,
            FactionId = remaining + captives > 0 ? state.FactionId : null, LastStatement = statement,
        };
    }

    internal void Commit(Settlement settlement, CampaignCalendar period)
    {
        foreach (var (id, result) in settlement.Results)
        {
            var row = result.LastStatement!;
            world.Population.ReturnPeople(result.Site, row.Returned, row.Release != Ordered);
            world.Population.ReturnPeople(result.Site, row.Repatriated, true);
            // The census keeps all losses. Private military accounts stay
            // with the pre-settlement sponsor even if the garrison defects.
            var post = posts[id];
            post.StatementSponsor = post.State.FactionId;
            if (row.Killed > 0 && post.State.FactionId is { } faction)
                post.Deaths[faction] = post.Deaths.GetValueOrDefault(faction) + row.Killed;
            post.State = result;
            post.Order = null;
        }
        warCursor = settlement.Through;
        sealedOrders = decisions.Count;
        while (sealedChanges < authority.Changes.Count
            && authority.Changes[sealedChanges].Date.DaysSince(period.Date) < period.DaysInCurrentTurn) sealedChanges++;
    }
}
