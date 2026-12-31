using static Simulation.Core.PopulationAction;

namespace Simulation.Core;

public sealed partial class PopulationWorldState
{
    private void ValidateShape(EntityId source, EntityId actor, CampaignDate date,
        ResolutionPhase phase, PopulationCommandPayload r)
    {
        Require(source.IsValid && actor.IsValid && date.IsValid && phase == ResolutionPhase.Commands
            && world.Characters.TryGetCharacterProfile(actor, out var profile) && profile.BirthDate.CompareTo(date) <= 0
            && Enum.IsDefined(r.Action) && r.FactionId.IsValid && r.Households > 0
            && r.ExpectedRevision >= 0 && registers.ContainsKey(r.LocalityId) && origins.ContainsKey(r.GroupId),
            "Invalid household order, actor or date.");
        if (r.Action == Settle)
        {
            Require(r.DestinationId is null && r.DestinationRevision is null && r.RouteId is null,
                "Settlement registers refugees at their current seat.");
            return;
        }
        Require(r.DestinationId is EntityId destination && destination != r.LocalityId
            && registers.TryGetValue(destination, out var target) && r.DestinationRevision >= 0
            && r.RouteId is EntityId road && world.Geography.Graph.TryGetRoute(road, out var route)
            && world.Geography.Graph.GetOtherStop(route, registers[r.LocalityId].SeatId) == target.SeatId
            && route.PermittedModes.Contains(TransportMode.Foot),
            "Movement requires a direct foot route between different census seats.");
    }

    internal void ValidatePending(CampaignCommand order, PopulationCommandPayload r)
    {
        ValidateShape(order.CommandId, order.IssuingActor, order.IssuedDate, order.Phase, r);
        Require(order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            && order.Validation is { IsValid: true, Issues.Count: 0 } && !sources.Contains(order.CommandId)
            && world.Crises.WasExecutive(r.FactionId, order.IssuingActor),
            "Unsupported pending household decision.");
        // A future order can legitimately become stale. Check that its households
        // and revisions actually existed together when the order could be issued.
        var origin = registers[r.LocalityId].Opening.Groups.FirstOrDefault(g => g.GroupId == r.GroupId);
        long registered = origin?.RegisteredHouseholds ?? 0, refugees = origin?.RefugeeHouseholds ?? 0;
        long revision = 0, other = 0;
        foreach (var delta in revisions)
        {
            if (revision == r.ExpectedRevision && (r.DestinationId is null || other == r.DestinationRevision)) break;
            if (!delta.More && (delta.Origin == r.LocalityId || delta.Destination == r.LocalityId)) revision++;
            if (!delta.More && r.DestinationId is EntityId id && (delta.Origin == id || delta.Destination == id)) other++;
            if (delta.Group != r.GroupId) continue;
            if (delta.Origin == r.LocalityId)
            {
                registered += delta.Registered;
                refugees += delta.Refugees;
            }
            if (delta.Destination == r.LocalityId)
            {
                if (delta.AsRefugees) refugees -= delta.Registered;
                else registered -= delta.Registered;
            }
        }
        Require(revision == r.ExpectedRevision && (r.DestinationId is null || other == r.DestinationRevision)
            && (r.Action == Settle ? refugees : registered) >= r.Households,
            "The pending order references unavailable households.");
    }

    internal PopulationMovedEventPayload Plan(CampaignCommand order, PopulationCommandPayload request)
    {
        ValidateShape(order.CommandId, order.IssuingActor, order.IssuedDate, order.Phase, request);
        Require(world.Wars.GetExecutive(request.FactionId) == order.IssuingActor
            && world.Characters.TryGetCharacterProfile(order.IssuingActor, out var p)
            && p.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free }, "Only the available acting executive can move households.");
        return Calculate(order.CommandId, order.IssuingActor, order.IssuedDate, order.Priority, request,
            GetSeat(request.LocalityId)!, request.DestinationId is EntityId id ? GetSeat(id) : null);
    }

    private PopulationMovedEventPayload Calculate(EntityId source, EntityId actor, CampaignDate date, int priority,
        PopulationCommandPayload r, PopulationSeat seat, PopulationSeat? destination)
    {
        var from = registers[r.LocalityId];
        Require(!sources.Contains(source) && from.Revision == r.ExpectedRevision && seat.ControllerId == r.FactionId
            && (!seat.Occupied || r.Action == Evacuate), "The acting faction cannot carry out this order here.");
        Require(from.Groups.TryGetValue(r.GroupId, out var group)
            && (r.Action == Settle ? group.RefugeeHouseholds : group.RegisteredHouseholds) >= r.Households,
            "The requested households are unavailable.");
        long count = r.Households * group.MembersPerHousehold;
        if (r.Action == Settle)
        {
            Require(seat.LocalAcceptance >= 400 && seat.Stores >= count, "Settlement needs cooperation and provisions.");
            return new(PopulationSystem.Version, source, actor, date, priority, r, count, count, from.People, from.People);
        }

        var to = registers[r.DestinationId!.Value];
        Require(destination is { Occupied: false } && destination.ControllerId == r.FactionId
            && to.Revision == r.DestinationRevision, "The receiving locality is unavailable.");
        var road = r.RouteId!.Value;
        int capacity = world.Geography.CivilianCapacity(road, from.SeatId, to.SeatId, r.FactionId);
        var used = traffic.GetValueOrDefault(road);
        Require(count <= capacity - (used.Date == date ? used.People : 0), "Insufficient open route capacity.");
        return new(PopulationSystem.Version, source, actor, date, priority, r, count, 0,
            from.People - count, to.People + count);
    }

    internal static EntityId[] AffectedIds(PopulationMovedEventPayload p)
    {
        var r = p.Request;
        HashSet<EntityId> ids = [p.ActorId, r.FactionId, r.LocalityId, r.GroupId];
        if (r.DestinationId is EntityId id) ids.Add(id);
        if (r.RouteId is EntityId road) ids.Add(road);
        return ids.Order().ToArray();
    }

    private static WarMoment At(PopulationMovedEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, PopulationSystem.EventId(p.Date, p.CommandId));

    private static void VerifyEnvelope(CampaignEvent item, PopulationMovedEventPayload p)
    {
        Require(p is { ContractVersion: PopulationSystem.Version, Request: not null, Date.IsValid: true, CommandId.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Incorrect population event identity.");
    }

    internal void Apply(CampaignEvent item, PopulationMovedEventPayload p)
    {
        VerifyEnvelope(item, p);
        var order = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, item.Phase, p.Priority);
        Require(Plan(order, p.Request) == p, "Population outcome differs from the authoritative decision.");
        if (p.StoresSpent > 0)
            world.Geography.SpendSettlementStores(registers[p.Request.LocalityId].SeatId, p.StoresSpent);
        Record(p);
    }

    // Derived during the same chronological replay as the census. A shortage can
    // change a pending order's source revision without an explicit migration.
    private readonly record struct RevisionDelta(EntityId Origin, EntityId? Destination, EntityId Group,
        long Registered, long Refugees, bool AsRefugees, bool More = false);
    private readonly List<RevisionDelta> revisions = [];

    internal void DisplaceHousehold(EntityId locality, EntityId group)
    {
        var register = registers[locality];
        register.Update(register.Groups[group], -1, 1);
        revisions.Add(new(locality, null, group, -1, 1, false));
    }

    private void Record(PopulationMovedEventPayload p)
    {
        var r = p.Request;
        var from = registers[r.LocalityId];
        var group = from.Groups[r.GroupId];
        if (r.Action == Settle)
        {
            from.Update(group, r.Households, -r.Households);
        }
        else
        {
            from.Update(group, -r.Households, 0);
            registers[r.DestinationId!.Value].Update(group,
                r.Action == Migrate ? r.Households : 0, r.Action == Evacuate ? r.Households : 0);
            var road = r.RouteId!.Value;
            var used = traffic.GetValueOrDefault(road);
            traffic[road] = (p.Date, p.People + (used.Date == p.Date ? used.People : 0));
            world.Economy.RecordTraffic(road, p.Date, p.People);
        }
        revisions.Add(new(r.LocalityId, r.DestinationId, r.GroupId,
            r.Action == Settle ? r.Households : -r.Households, r.Action == Settle ? -r.Households : 0, r.Action == Evacuate));
        sources.Add(p.CommandId);
        byEvent.Add(At(p).EventId, p);
        movements.Add(p);
    }
}
