namespace Simulation.Core;

public sealed partial class PopulationWorldState
{
    // A background proposal has no registered order. Never let it bypass the
    // civilian reducer or mint food, access or authority at a census seat.
    internal bool NeedsRegisteredSource(ICampaignEventPayload payload) => payload switch
    {
        PopulationMovedEventPayload => true,
        SupplyProducedEventPayload p => seats.ContainsKey(p.StopId),
        SupplyTransferredEventPayload s => seats.ContainsKey(s.SourceStopId) || seats.ContainsKey(s.DestinationStopId),
        ControlChangedEventPayload c => seats.ContainsKey(c.StopId),
        _ => false,
    };

    internal void ValidateSeatEvent(CampaignEvent item)
    {
        if (!NeedsRegisteredSource(item.Payload)) return;
        if (item.Payload is SupplyProducedEventPayload p)
        {
            Require(!world.Economy.HasSeat(p.StopId) && GeographicWorldState.ProductionMoment(item.ResolutionDate, p.StopId)
                    == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
                && item.CausalId is null && p.Amount > 0 && p.Amount == world.Geography.WarSeat(p.StopId).DailyProduction,
                "Production differs from the scheduled seat output.");
            return;
        }
        Require(item.CausalId is { IsValid: true }, "A census seat change requires a registered source.");
        if (item.Payload is SupplyTransferredEventPayload { TransferredAmount: > 0 } s)
            Require(world.Geography.IsPlausibleShipment(s), "The shipment does not follow an available route.");
        if (item.Payload is ControlChangedEventPayload c)
            Require(c.PreviousControllerId == world.Geography.ControllerAt(c.StopId)
                && c.ControllerId is not { IsValid: false } && c.Claims is not null
                && world.Geography.ValidateControlChange(new(c.StopId, c.ControllerId, c.LegalAppointeeId,
                    c.LocalAcceptance, c.Claims, c.Occupied)).IsValid, "Invalid census seat transfer.");
    }

    private IEnumerable<(EntityId Stop, long Delta)> AffectedSeats(ICampaignEventPayload payload)
    {
        if (seats.Count == 0) yield break;
        if (payload is SupplyTransferredEventPayload { TransferredAmount: > 0 } s)
        {
            if (seats.ContainsKey(s.SourceStopId)) yield return (s.SourceStopId, -s.TransferredAmount);
            if (seats.ContainsKey(s.DestinationStopId)) yield return (s.DestinationStopId, s.TransferredAmount);
            yield break;
        }
        EntityId? stop = payload switch
        {
            ControlChangedEventPayload c => c.StopId,
            CrisisResolvedEventPayload { Result.Status: CrisisStatus.Defected or CrisisStatus.Revolt } c =>
                c.Result.Garrison.StopId,
            WarResolvedEventPayload w => w.Transfer?.StopId,
            _ => null,
        };
        if (stop is EntityId id && seats.ContainsKey(id)) yield return (id, 0);
    }

    private static SupplyTransferredEventPayload? Freeze(SupplyTransferredEventPayload? shipment) =>
        shipment is null ? null : shipment with { RouteIds = Array.AsReadOnly(shipment.RouteIds.ToArray()) };

    private static bool SameShipment(SupplyTransferredEventPayload? left, SupplyTransferredEventPayload? right) =>
        left is null ? right is null : right is not null && left.RouteIds is not null && right.RouteIds is not null
            && left with { RouteIds = right.RouteIds } == right && left.RouteIds.SequenceEqual(right.RouteIds);

    internal void RecordExternalChanges(CampaignEvent item)
    {
        if (seats.Count == 0 || item.Payload is not (ControlChangedEventPayload or CrisisResolvedEventPayload
            or WarResolvedEventPayload or SupplyTransferredEventPayload)) return;
        foreach (var (id, delta) in AffectedSeats(item.Payload))
        {
            var seat = PopulationSeat.From(world.Geography.WarSeat(id));
            changes.Add(new(item.EventId, item.ResolutionDate, item.Phase, item.Priority, seat, delta,
                Freeze(item.Payload as SupplyTransferredEventPayload)));
            world.Economy.TrackSeat(seat, item.ResolutionDate);
            world.Administration.TrackSeat(seat, item.ResolutionDate);
            world.Construction.TrackSeat(seat, item.ResolutionDate);
        }
    }

    private void ValidateShipment(IReadOnlyList<PopulationSeatChange> ledger, int index)
    {
        var change = ledger[index];
        if (change.Shipment is not { } shipment)
        {
            Require(change.SupplyDelta == 0, "Missing shipment evidence.");
            return;
        }
        Require(world.Geography.IsPlausibleShipment(shipment)
            && AffectedSeats(shipment).Contains((change.Seat.StopId, change.SupplyDelta)),
            "Invalid route, amount or endpoint in the census shipment.");
        if (!seats.ContainsKey(shipment.SourceStopId) || !seats.ContainsKey(shipment.DestinationStopId)) return;
        int other = change.SupplyDelta < 0 ? index + 1 : index - 1;
        Require(other >= 0 && other < ledger.Count && ledger[other] is { Seat: not null } peer
            && peer.Seat.StopId != change.Seat.StopId && peer.SupplyDelta == -change.SupplyDelta
            && At(peer) == At(change) && SameShipment(shipment, peer.Shipment),
            "A transfer between two census seats must contain both sides.");
    }

    private static WarMoment At(PopulationSeatChange change) =>
        new(change.Date, change.Phase, change.Priority, change.EventId);

    // Reconstruct only the opening stock, elapsed production, transfers and
    // settlement payments. Never credit production or spend stores on live geography
    // during restore. This also preserves a decision made before a later occupation.
    internal void RestoreHistory(PopulationWorldSnapshot snapshot, EconomyWorldSnapshot economy,
        AdministrationWorldSnapshot administration, ConstructionWorldSnapshot construction,
        ProgressionWorldSnapshot progression, LevyWorldSnapshot levies, TrainingWorldSnapshot training, ArmyWorldSnapshot armies)
    {
        if (registers.Count == 0)
        {
            foreach (var step in world.Progression.Timeline(progression))
                world.Progression.RestoreDecision(step.Decision);
            return;
        }
        var opening = openedOn!.Value;
        var today = world.Calendar.Date;
        var history = seats.ToDictionary(k => k.Key, k => (Seat: k.Value.Opening.Seat, Days: 0L));
        WarMoment? last = null;
        int index = 0;

        PopulationSeat Advance(EntityId id, WarMoment? at)
        {
            var (seat, days) = history[id];
            var location = world.Geography.WarSeat(id);
            long elapsed = (at?.Date ?? today).DaysSince(opening);
            if (at is { } point && location.DailyProduction > 0
                && point.CompareTo(GeographicWorldState.ProductionMoment(point.Date, id)) > 0) elapsed++;
            if (world.Economy.ReplacesDailyProduction(id) is CampaignDate start)
                elapsed = Math.Min(elapsed, start.DaysSince(opening));
            Int128 stores = seat.Stores + (Int128)(elapsed - days) * location.DailyProduction;
            Require(days <= elapsed && stores >= 0 && stores <= long.MaxValue, "Invalid census stock history.");
            var advanced = seat with { Stores = (long)stores };
            history[id] = (advanced, elapsed);
            return advanced;
        }

        void ApplyChanges(WarMoment? before, bool includeSameEvent = false)
        {
            while (index < snapshot.SeatChanges.Count)
            {
                var change = snapshot.SeatChanges[index];
                Require(change is { Date.IsValid: true, EventId.IsValid: true, Seat: not null }
                    && ValidSeat(change.Seat) && seats.ContainsKey(change.Seat.StopId) && Enum.IsDefined(change.Phase)
                    && change.Phase != ResolutionPhase.Economy
                    && change.Date.CompareTo(opening) >= 0 && change.Date.CompareTo(today) <= 0,
                    "Invalid change to a census seat.");
                var point = At(change);
                if (before.HasValue && (point.CompareTo(before.Value) > 0 || point == before.Value && !includeSameEvent))
                    return;
                ValidateShipment(snapshot.SeatChanges, index);
                bool paired = last == point && index > 0 && change.SupplyDelta > 0
                    && At(snapshot.SeatChanges[index - 1]) == point
                    && SameShipment(change.Shipment, snapshot.SeatChanges[index - 1].Shipment);
                Require(paired || !last.HasValue || last.Value.CompareTo(point) < 0, "Out-of-order census change.");
                EntityId id = change.Seat.StopId;
                var previous = Advance(id, point);
                Require((Int128)previous.Stores + change.SupplyDelta == change.Seat.Stores
                    && (change.SupplyDelta == 0 || previous with { Stores = change.Seat.Stores } == change.Seat),
                    "Census seat history contradicts the local store.");
                history[id] = (change.Seat, history[id].Days);
                world.Economy.TrackSeat(change.Seat, change.Date);
                world.Administration.TrackSeat(change.Seat, change.Date);
                world.Construction.TrackSeat(change.Seat, change.Date);
                changes.Add(change with { Shipment = Freeze(change.Shipment) });
                index++;
                last = point;
            }
        }

        // Merge external changes, manual movements and fiscal decisions by the
        // exact same ordering used at resolution. At a close, read the reconstructed
        // seat, never the end-of-save stores in the live geographic snapshot.
        using var fiscal = world.Economy.Timeline(economy).GetEnumerator();
        using var civil = world.Administration.Timeline(administration).GetEnumerator();
        using var works = world.Construction.Timeline(construction).GetEnumerator();
        using var studies = world.Progression.Timeline(progression).GetEnumerator();
        using var muster = world.Levies.Timeline(levies).GetEnumerator();
        using var drill = world.Training.Timeline(training, armies).GetEnumerator();
        bool pending = fiscal.MoveNext(), hasCivil = civil.MoveNext(), hasWorks = works.MoveNext();
        bool hasStudy = studies.MoveNext(), hasLevy = muster.MoveNext(), hasTraining = drill.MoveNext();
        void ApplyBefore(WarMoment? before)
        {
            while (pending || hasCivil || hasWorks || hasStudy || hasLevy || hasTraining)
            {
                WarMoment? earliest = null;
                void Consider(WarMoment candidate)
                {
                    if (!earliest.HasValue || candidate.CompareTo(earliest.Value) < 0) earliest = candidate;
                }
                if (pending) Consider(fiscal.Current.Point);
                if (hasCivil) Consider(civil.Current.Point);
                if (hasWorks) Consider(works.Current.Point);
                if (hasStudy) Consider(studies.Current.Point);
                if (hasLevy) Consider(muster.Current.Point);
                if (hasTraining) Consider(drill.Current.Point);
                var point = earliest!.Value;
                if (before.HasValue && point.CompareTo(before.Value) >= 0) break;
                // A battle can capture an officer and transfer a seat in the same
                // event. As in WorldState.Apply, update control before personnel.
                bool external = hasCivil && civil.Current.Point == point && civil.Current.Change is not null;
                Require(!last.HasValue || last.Value.CompareTo(point) < 0, "Overlapping fiscal decisions.");
                ApplyChanges(point, external);
                if (hasTraining && drill.Current.Point == point)
                {
                    world.Training.RestoreStep(drill.Current, id => Advance(id, point),
                        (id, stock) => history[id] = (history[id].Seat with { Stores = stock }, history[id].Days));
                    hasTraining = drill.MoveNext();
                }
                else if (hasLevy && muster.Current.Point == point)
                {
                    world.Levies.RestoreDecision(muster.Current.Decision, id => Advance(id, point),
                        (id, stock) => history[id] = (history[id].Seat with { Stores = stock }, history[id].Days));
                    hasLevy = muster.MoveNext();
                }
                else if (hasStudy && studies.Current.Point == point)
                {
                    world.Progression.RestoreDecision(studies.Current.Decision);
                    hasStudy = studies.MoveNext();
                }
                else if (hasWorks && works.Current.Point == point)
                {
                    world.Construction.RestoreDecision(works.Current.Decision);
                    hasWorks = works.MoveNext();
                }
                else if (hasCivil && civil.Current.Point == point)
                {
                    world.Administration.RestoreStep(civil.Current);
                    hasCivil = civil.MoveNext();
                }
                else
                {
                    world.Economy.RestoreStep(fiscal.Current, id => Advance(id, point),
                        (id, stock) => history[id] = (history[id].Seat with { Stores = stock }, history[id].Days));
                    if (fiscal.Current.Closing is { } receipt)
                        world.Progression.RestorePermits(receipt.Period.NextTurn());
                    pending = fiscal.MoveNext();
                }
                last = point;
            }
            ApplyChanges(before);
        }

        foreach (var p in snapshot.Movements)
        {
            Require(p is { Request: not null, Date.IsValid: true } && p.Date.CompareTo(opening) >= 0
                && p.Date.CompareTo(today) <= 0, "Invalid movement date.");
            var r = p.Request;
            ValidateShape(p.CommandId, p.ActorId, p.Date, ResolutionPhase.Commands, r);
            var at = At(p);
            ApplyBefore(at);
            Require((!last.HasValue || last.Value.CompareTo(at) < 0)
                && world.Crises.WarExecutive(r.FactionId, at) == p.ActorId
                && (!world.CharacterSuccessions.TryGetResolutionForSubject(p.ActorId, out var death)
                    || death.ResolutionDate.CompareTo(p.Date) >= 0), "Invalid movement authority or event order.");
            EntityId id = registers[r.LocalityId].SeatId;
            var originSeat = Advance(id, at);
            var to = r.DestinationId is EntityId target ? Advance(registers[target].SeatId, at) : null;
            Require(p == Calculate(p.CommandId, p.ActorId, p.Date, p.Priority, r, originSeat, to),
                "Population movement differs from the household register.");
            history[id] = (originSeat with { Stores = originSeat.Stores - p.StoresSpent }, history[id].Days);
            Record(p);
            last = at;
        }
        ApplyBefore(null);
        world.Economy.ValidateMergedHistory(last);
        foreach (var id in seats.Keys)
            Require(Advance(id, null) == PopulationSeat.From(world.Geography.WarSeat(id)),
                "The current geographic seat does not match the population history.");
    }
}
