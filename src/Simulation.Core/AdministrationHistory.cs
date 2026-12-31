namespace Simulation.Core;

public sealed partial class AdministrationWorldState
{
    internal void TrackSeat(PopulationSeat seat, CampaignDate date)
    {
        if (!seats.TryGetValue(seat.StopId, out var office)) return;
        if (date.CompareTo(opening.Started!.Value.Date) >= 0 &&
            (office.Seat.ControllerId != seat.ControllerId || office.Seat.Occupied != seat.Occupied))
        {
            var old = office.Mandate;
            Replace(office, old with { Revision = old.Revision + 1, NomineeId = null, Appointment = null,
                Grant = null, Vacancy = VacancyReason.Control });
            office.Last = null;
        }
        office.Seat = seat;
    }

    private static WarMoment At(AdministrationChange c) => new(c.Date, c.Phase, c.Priority, c.EventId);

    private IEnumerable<SuccessionEstateTransfer> Transfers(CampaignEvent item) =>
        item.Payload is CharacterConditionActionResolvedEventPayload { Outcome: CharacterSuccessionDeathResolvedOutcome death }
            ? death.Succession.Inheritance.EstateTransfers.Where(t => estates.ContainsKey(t.EstateId)).OrderBy(t => t.EstateId)
            : [];

    internal void RecordExternal(CampaignEvent item)
    {
        if (offices.Count == 0 || item.Payload is not (CharacterConditionActionResolvedEventPayload
            or WarResolvedEventPayload or PoliticalServiceResolvedEventPayload or CrisisResolvedEventPayload)) return;

        // A crisis may separate a whole bloc. A war can take a commander into
        // custody without emitting a second character-condition event.
        IEnumerable<EntityId> candidates = item.Payload is CrisisResolvedEventPayload
            ? profiles.Keys : item.AffectedIds.Where(profiles.ContainsKey);
        var officers = candidates.Order().Select(id => Observe(world, id)).Where(s => staff[s.CharacterId] != s).ToArray();
        var transfers = Transfers(item).ToArray();
        if (officers.Length == 0 && transfers.Length == 0) return;
        ApplyExternal(new(item.EventId, item.ResolutionDate, item.Phase, item.Priority, officers, transfers));
    }

    private void ApplyExternal(AdministrationChange change)
    {
        Require(change is { Officers: not null, Transfers: not null } && change.Officers.Count + change.Transfers.Count > 0,
            "Missing civil status change.");
        EntityId? previous = null;
        foreach (var status in change.Officers)
        {
            Require(ValidStatus(status) && (!previous.HasValue || previous.Value.CompareTo(status.CharacterId) < 0)
                && staff[status.CharacterId] != status && staff[status.CharacterId].Availability != CivilAvailability.Dead,
                "Invalid civil officer transition.");
            previous = status.CharacterId;
            staff[status.CharacterId] = status;
        }
        previous = null;
        Dictionary<Office, EntityId> inherited = [];
        foreach (var transfer in change.Transfers)
        {
            Require(transfer is { ContractVersion: CharacterSuccessionContractVersions.Inheritance }
                && (!previous.HasValue || previous.Value.CompareTo(transfer.EstateId) < 0)
                && transfer.PreviousOwnerCharacterId != transfer.CurrentOwnerCharacterId
                && world.Characters.TryGetCharacterProfile(transfer.PreviousOwnerCharacterId, out var former)
                && former.Condition.VitalStatus == CharacterVitalStatus.Dead
                && world.Characters.TryGetCharacterProfile(transfer.CurrentOwnerCharacterId, out var heir)
                && heir.BirthDate.CompareTo(change.Date) <= 0, "Invalid estate inheritance.");
            Require(estates.TryGetValue(transfer.EstateId, out var office)
                && office.Owner == transfer.PreviousOwnerCharacterId, "Missing previous estate owner.");
            if (world.CharacterSuccessions.TryGetResolutionForSubject(transfer.PreviousOwnerCharacterId, out var resolution))
                Require(resolution.SourceEventId == change.EventId && resolution.ResolutionDate == change.Date
                    && resolution.Inheritance.EstateTransfers.Contains(transfer), "Wrong succession for this estate.");
            previous = transfer.EstateId;
            inherited.Add(office, transfer.CurrentOwnerCharacterId);
        }

        foreach (var office in offices.Values)
        {
            var m = office.Mandate;
            var revised = m;
            EntityId? newOwner = inherited.TryGetValue(office, out var heirId) ? heirId : office.Owner;
            if ((m.Appointment?.CharacterId ?? m.NomineeId) is EntityId official
                && office.Seat.ControllerId is EntityId faction && !Eligible(official, faction))
            {
                var reason = staff[official].Availability switch
                {
                    CivilAvailability.Dead => VacancyReason.Death,
                    CivilAvailability.Unavailable => VacancyReason.Unavailable,
                    _ => VacancyReason.Allegiance,
                };
                revised = revised with { Appointment = null, NomineeId = null,
                    Vacancy = m.Appointment is null ? m.Vacancy : reason };
            }
            if (m.Grant is { } grant)
            {
                if (grant.OwnerId != newOwner)
                {
                    revised = revised with { Grant = grant.Hereditary
                        ? grant with { OwnerId = newOwner!.Value,
                            Status = profiles.ContainsKey(newOwner.Value)
                                ? GrantStatus.AwaitingConfirmation : GrantStatus.Unresolved }
                        : null };
                }
                else if (staff.TryGetValue(grant.OwnerId, out var owner) && owner.Availability == CivilAvailability.Dead)
                {
                    revised = revised with { Grant = grant.Hereditary ? grant with { Status = GrantStatus.Unresolved } : null };
                }
            }
            // The old revision must retain its original title for a pending
            // grant or confirmation, even when succession invalidates execution.
            if (m != revised || office.Owner != newOwner)
                Replace(office, revised with { Revision = m.Revision + 1 });
            office.Owner = newOwner;
        }
        changes.Add(change with { Officers = Array.AsReadOnly(change.Officers.ToArray()),
            Transfers = Array.AsReadOnly(change.Transfers.ToArray()) });
    }

    internal void ValidateRestoredState()
    {
        foreach (var status in staff.Values)
            Require(status == Observe(world, status.CharacterId), "Civil status differs from the character or service record.");
        foreach (var (id, office) in estates)
            Require(world.CharacterEstateHoldings.TryGetHolding(id, out var holding) && holding.OwnerCharacterId == office.Owner,
                "Civil grant history does not match estate ownership.");
    }

    internal readonly record struct Step(WarMoment Point, AdministrationDecidedEventPayload? Decision, AdministrationChange? Change);

    internal IEnumerable<Step> Timeline(AdministrationWorldSnapshot snapshot)
    {
        if (opening.Started is not { } start) yield break;
        int i = 0, j = 0;
        WarMoment? previous = null;
        while (i < snapshot.Decisions.Count || j < snapshot.Changes.Count)
        {
            var d = i < snapshot.Decisions.Count ? snapshot.Decisions[i] : null;
            var c = j < snapshot.Changes.Count ? snapshot.Changes[j] : null;
            Require((i == snapshot.Decisions.Count || d is { Date.IsValid: true, CommandId.IsValid: true,
                    ContractVersion: AdministrationSystem.Version, Request: not null, Result: not null })
                && (j == snapshot.Changes.Count || c is { EventId.IsValid: true, Date.IsValid: true }
                    && Enum.IsDefined(c.Phase) && c.Phase < ResolutionPhase.Economy), "Invalid administrative evidence.");
            Step step;
            if (d is not null && (c is null || At(d).CompareTo(At(c)) < 0))
            {
                i++;
                step = new(At(d), d, null);
            }
            else
            {
                j++;
                step = new(At(c!), null, c);
            }
            Require(step.Point.Date.CompareTo(start.Date) >= 0 && step.Point.Date.CompareTo(world.Calendar.Date) < 0
                && (previous is null || previous.Value.CompareTo(step.Point) < 0), "Invalid civil decision order.");
            previous = step.Point;
            yield return step;
        }
    }

    internal void RestoreStep(Step step)
    {
        if (step.Decision is { } p)
        {
            var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, step.Point.Phase, p.Priority);
            Require(Reduce(command, p.Request, historical: true) == p, "Invalid historical civil ruling.");
            Record(p);
        }
        else ApplyExternal(step.Change!);
    }
}
