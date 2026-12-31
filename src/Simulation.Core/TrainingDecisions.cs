using static Simulation.Core.TrainingAction;
using static Simulation.Core.TrainingIssue;

namespace Simulation.Core;

public sealed partial class TrainingWorldState
{
    private static bool Shape(TrainingCommandPayload r) =>
        r is { FactionId.IsValid: true, LocalityId.IsValid: true, ArmyId.IsValid: true, GeneralId.IsValid: true,
            TypeId.IsValid: true, SiteRevision: >= 0, ArmyRevision: >= 0, CensusRevision: >= 0 }
        && Enum.IsDefined(r.Action) && (r.Action == Recruit ? !r.TargetId.HasValue : r.TargetId is { IsValid: true })
        && (r.Action == Replace ? r.Amount > 0 : r.Amount == 0);

    private CampaignCalendar ValidateShape(CampaignCommand order, TrainingCommandPayload r)
    {
        Require(order is { CommandId.IsValid: true, IssuingActor.IsValid: true, IssuedDate.IsValid: true,
                Phase: ResolutionPhase.Commands, ContractVersion: ContractVersions.CampaignCommand }
            && !order.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
            && Shape(r) && sites.ContainsKey(r.LocalityId), "Invalid training order.");
        var start = Start!.Value;
        long elapsed = order.IssuedDate.DaysSince(start.Date);
        Require(elapsed >= 0 && (elapsed % 7 == 0 || elapsed % 7 == start.DaysInCurrentTurn),
            "Training orders require the first day of a turn.");
        return new(order.IssuedDate, start.TurnIndex + elapsed / 7 * 2 + (elapsed % 7 == 0 ? 0 : 1));
    }

    public TrainingQuote Preview(EntityId actorId, TrainingCommandPayload request)
    {
        if (!Shape(request) || !sites.ContainsKey(request.LocalityId)) return Deny(InvalidOrder);
        var period = world.Calendar;
        return Quote(actorId, request, period, world.Population.GetSeat(request.LocalityId)!,
            new(period.Date, ResolutionPhase.StartOfDay, int.MinValue, default));
    }

    private static TrainingQuote Deny(TrainingIssue issue, IReadOnlyList<RecruitmentBlock>? blocks = null) =>
        new(issue, 0, 0, 0, 0, 0, blocks ?? []);

    private static bool Compatible(UnitState unit, TrainingStock kit, RecruitmentType type, EntityId locality) =>
        unit.TypeId == type.TypeId && unit.CultureId == type.CultureId && unit.RecruitmentLocalityId == locality
        && unit.Category == type.Category && unit.Equipment.WeaponId == kit.WeaponId
        && unit.Equipment.ArmorId == kit.ArmorId && unit.Equipment.MountId == kit.MountId;

    private TrainingIssue Service(ArmyState army, EntityId general, PopulationSeat seat, WarMoment point)
    {
        if (world.Wars.CommittedAt(army.ArmyId, point)) return Committed;
        if (stations[army.ArmyId] != (seat.StopId, false)) return NotStationed;
        if (!world.Armies.Available(army.CommanderId, point) || !world.Armies.Available(general, point)) return Unavailable;
        return None;
    }

    private TrainingQuote Quote(EntityId actor, TrainingCommandPayload r, CampaignCalendar period, PopulationSeat seat,
        WarMoment point)
    {
        var post = sites[r.LocalityId];
        var site = post.Site;
        var army = world.Armies.GetArmy(r.ArmyId);
        if (army is null || !world.Armies.Available(actor, point)
            || world.Crises.FlagAt(r.ArmyId, point) != r.FactionId
            || (actor != army.CommanderId && world.Crises.WarExecutive(r.FactionId, point) != actor)) return Deny(NoAuthority);
        if (seat.ControllerId != r.FactionId || seat.Occupied) return Deny(ControlLost);
        if (r.SiteRevision != post.Revision || r.ArmyRevision != army.Revision
            || r.CensusRevision != world.Population.CensusRevision(r.LocalityId)) return Deny(Stale);
        var wing = army.Contingents.SingleOrDefault(c => c.GeneralId == r.GeneralId);
        var type = world.Recruitment.Type(r.TypeId);
        if (wing is null || type is null) return Deny(InvalidOrder);
        if (r.Action == Cancel)
        {
            var job = post.Queue.SingleOrDefault(j => j.OrderId == r.TargetId);
            if (job is null || job.GeneralId != r.GeneralId || job.ArmyId != r.ArmyId
                || job.TypeId != r.TypeId || job.FactionId != r.FactionId) return Deny(InvalidOrder);
            return new(None, job.People, 0, 0, 0, job.People, []);
        }
        var service = Service(army, wing.GeneralId, seat, point);
        if (service != None) return Deny(service);
        if (busy.Contains(wing.GeneralId)) return Deny(Busy);
        var kit = site.Stock.SingleOrDefault(k => k.TypeId == r.TypeId);
        if (kit is null) return Deny(Equipment);
        if (r.Action is Disband or Replace)
        {
            var target = wing.Units.SingleOrDefault(u => u.UnitId == r.TargetId);
            if (target is null || !Compatible(target, kit, type, site.LocalityId)) return Deny(Incompatible);
            if (r.Action == Disband)
            {
                if (wing.Units.Count == 1) return Deny(LastUnit);
                int recovered = target.Equipment.Condition > 0 ? target.Equipment.Equipped : 0;
                if (ArmyWorldState.RequiredAmmunition(type.Category) is { } ammo)
                    recovered = Math.Min(recovered, target.Ammunition.Single(a => a.Kind == ammo).Remaining / kit.RoundsPerKit);
                return new(None, target.Manpower, 0, 0, 0, recovered, []);
            }
            if (integration.ContainsKey(target.UnitId)) return Deny(Busy);
            if (r.Amount > target.AuthorizedStrength - target.Manpower) return Deny(Incompatible);
            if (ArmyWorldState.RequiredAmmunition(type.Category) is { } kind
                && (long)r.Amount * kit.RoundsPerKit > int.MaxValue - target.Ammunition.Single(a => a.Kind == kind).Capacity)
                return Deny(Equipment);
        }
        int people = r.Action == Replace ? r.Amount : type.Manpower;
        var assessment = world.Recruitment.Admission(wing, type, r.FactionId, site.LocalityId, people,
            r.Action == Replace, point, period);
        if (assessment is not { Permitted: true }) return Deny(Permission, assessment?.Blocks);
        if (people > post.FreeCapacity || people > RemainingStrength(army)) return Deny(Capacity);
        if (world.Population.Candidates(site) < people) return Deny(Population);
        if (kit.Kits < people) return Deny(Equipment);
        if (world.Economy.GetTreasury(r.FactionId) < people) return Deny(Funds);
        if (world.Espionage.DepotBlockedBefore(r.FactionId, seat.StopId, point)) return Deny(Disrupted);
        int days = assessment.TrainingDays!.Value;
        int provisions = (people * days + 9) / 10;
        Int128 demand = (Int128)world.Population.Residents(r.LocalityId) * period.DaysInCurrentTurn
            + world.Economy.GetLocality(r.LocalityId)!.DemandRemainder;
        if (seat.Stores < (demand + 9) / 10 + provisions) return Deny(Provisions);
        return new(None, people, days, people, provisions, people, []);
    }

    private long RemainingStrength(ArmyState army) => int.MaxValue - world.Levies.MaxLevy(army.ArmyId)
        - army.Contingents.SelectMany(c => c.Units).Sum(u => (long)u.Manpower)
        - sites.Values.SelectMany(s => s.Queue).Where(j => j.ArmyId == army.ArmyId).Sum(j => (long)j.People);

    internal TrainingDecidedEventPayload Plan(CampaignCommand command, TrainingCommandPayload request)
    {
        var period = ValidateShape(command, request);
        Require(period == world.Calendar, "Only a current training order is accepted.");
        return Reduce(command, request, period, world.Population.GetSeat(request.LocalityId)!);
    }

    internal void ValidatePending(CampaignCommand command, TrainingCommandPayload r)
    {
        Require(command.Validation is { IsValid: true, Issues.Count: 0 }, "Unvalidated training order.");
        _ = Plan(command, r);
    }

    private TrainingDecidedEventPayload Reduce(CampaignCommand order, TrainingCommandPayload r,
        CampaignCalendar period, PopulationSeat seat)
    {
        var point = new WarMoment(order.IssuedDate, order.Phase, order.Priority, TrainingSystem.EventId(order.IssuedDate, order.CommandId));
        var quote = Quote(order.IssuingActor, r, period, seat, point);
        Require(!sources.Contains(order.CommandId) && quote.Allowed, "Training order unavailable.");
        var id = r.Action == Cancel ? r.TargetId!.Value : TrainingSystem.OrderId(order.CommandId);
        var unit = r.Action switch
        {
            Recruit => TrainingSystem.UnitId(id),
            Cancel => sites[r.LocalityId].Queue.Single(j => j.OrderId == id).UnitId,
            _ => r.TargetId!.Value,
        };
        if (r.Action == Recruit)
            Require(!identities.Contains(unit) && !identities.Contains(SetId(unit)) && !identities.Contains(LoadId(unit)),
                "Training would reuse a unit or equipment identity.");
        return new(TrainingSystem.Version, order.CommandId, order.IssuingActor, order.IssuedDate, order.Priority,
            r, r.SiteRevision + 1, id, unit, quote.People, quote.Days, quote.Coins, quote.Provisions, quote.Kits);
    }

    internal static EntityId[] AffectedIds(TrainingDecidedEventPayload d) =>
        new[] { d.Request.ArmyId, d.Request.GeneralId, d.Request.FactionId, d.Request.LocalityId,
            d.Request.TypeId, d.ActorId, d.OrderId, d.UnitId }.Distinct().Order().ToArray();

    private static void VerifyEnvelope(CampaignEvent item, TrainingDecidedEventPayload p)
    {
        Require(p is { ContractVersion: TrainingSystem.Version, Request: not null, CommandId.IsValid: true, Date.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)), "Invalid training decision identity.");
    }

    internal void Apply(CampaignEvent item, TrainingDecidedEventPayload d)
    {
        VerifyEnvelope(item, d);
        Require(Plan(CampaignCommand.Create(d.CommandId, d.ActorId, d.Date, d.Request, item.Phase, d.Priority), d.Request) == d,
            "The training outcome differs from the authorized order.");
        if (d.Provisions > 0)
            world.Geography.SpendSettlementStores(world.Population.OpeningSeat(d.Request.LocalityId)!.StopId, d.Provisions);
        Record(d);
    }
}
