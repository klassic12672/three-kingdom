using static Simulation.Core.LevyAction;

namespace Simulation.Core;

public sealed partial class LevyWorldState
{
    private static WarMoment At(LevyDecidedEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, LevySystem.EventId(p.Date, p.CommandId));

    private CampaignCalendar ValidateShape(CampaignCommand order, LevyCommandPayload request)
    {
        Require(order is { CommandId.IsValid: true, IssuingActor.IsValid: true, IssuedDate.IsValid: true,
                Phase: ResolutionPhase.Commands, ContractVersion: ContractVersions.CampaignCommand }
            && !order.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
            && request is { FactionId.IsValid: true, ExpectedRevision: >= 0, CensusRevision: >= 0 }
            && Enum.IsDefined(request.Action) && (request.Action == Disband ? request.Amount == 0 : request.Amount > 0)
            && posts.ContainsKey(request.LocalityId), "Invalid levy decision.");
        var start = opening.Started!.Value;
        long elapsed = order.IssuedDate.DaysSince(start.Date);
        Require(elapsed >= 0 && (elapsed % 7 == 0 || elapsed % 7 == start.DaysInCurrentTurn),
            "Levy orders open on the first day of a turn.");
        return new(order.IssuedDate, start.TurnIndex + elapsed / 7 * 2 + (elapsed % 7 == 0 ? 0 : 1));
    }

    internal void ValidatePending(CampaignCommand order, LevyCommandPayload request)
    {
        Require(order.Validation is { IsValid: true, Issues.Count: 0 }, "Unvalidated levy order.");
        _ = Plan(order, request);
    }

    internal LevyDecidedEventPayload Plan(CampaignCommand order, LevyCommandPayload r)
    {
        var period = ValidateShape(order, r);
        Require(period == world.Calendar, "Levy orders are for the current turn.");
        return Reduce(order, r, period, world.Population.GetSeat(r.LocalityId)!);
    }

    private LevyDecidedEventPayload Reduce(CampaignCommand order, LevyCommandPayload r,
        CampaignCalendar period, PopulationSeat seat)
    {
        var post = posts[r.LocalityId];
        var state = post.State;
        var point = new WarMoment(order.IssuedDate, order.Phase, order.Priority,
            LevySystem.EventId(order.IssuedDate, order.CommandId));
        var options = Options(post, seat, order.IssuingActor, period, point);
        Require(!sources.Contains(order.CommandId) && post.Order is null
            && r.ExpectedRevision == state.Revision && options is not null && options.FactionId == r.FactionId
            && r.CensusRevision == options.CensusRevision && r.Action switch
            {
                Raise => r.Amount <= options.CanRaise,
                Resupply => r.Amount <= options.CanResupply,
                Disband => options.CanDisband,
                _ => false,
            }, "The levy mandate, households or provisions are unavailable.");
        int cost = r.Action == Raise ? (r.Amount * 7 + 9) / 10 : r.Amount;
        return new(LevySystem.Version, order.CommandId, order.IssuingActor, period.Date, order.Priority,
            r, state.Revision + 1, state.Site.GroupId, state.Site.ArmyId, options.SubfactionId, cost);
    }

    private void Record(LevyDecidedEventPayload decision)
    {
        var r = decision.Request;
        var post = posts[r.LocalityId];
        var state = post.State;
        if (r.Action == Raise) world.Population.Enlist(state.Site, r.Amount);
        // The strength already provisioned for this turn stays on duty until
        // closing. No new recruit participates on the day of the household debit.
        post.State = state with
        {
            Revision = decision.Revision, FactionId = r.FactionId,
            Active = r.Action == Raise ? r.Amount : state.Active,
            RationTenths = state.RationTenths + decision.StoresSpent * 10,
        };
        post.Order = decision;
        sources.Add(decision.CommandId);
        decisions.Add(decision);
    }

    internal static EntityId[] AffectedIds(LevyDecidedEventPayload p) =>
        new EntityId?[] { p.ActorId, p.Request.FactionId, p.Request.LocalityId, p.GroupId, p.ArmyId, p.SubfactionId }
            .OfType<EntityId>().Distinct().Order().ToArray();

    private static void VerifyEnvelope(CampaignEvent item, LevyDecidedEventPayload p)
    {
        Require(p is { ContractVersion: LevySystem.Version, Request: not null, CommandId.IsValid: true, Date.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Invalid levy result identity.");
    }

    internal void Apply(CampaignEvent item, LevyDecidedEventPayload p)
    {
        VerifyEnvelope(item, p);
        var order = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, item.Phase, p.Priority);
        Require(Plan(order, p.Request) == p, "The levy decision differs from the authorized order.");
        if (p.StoresSpent != 0)
            world.Geography.SpendSettlementStores(posts[p.Request.LocalityId].Stop, p.StoresSpent);
        Record(p);
    }
}
