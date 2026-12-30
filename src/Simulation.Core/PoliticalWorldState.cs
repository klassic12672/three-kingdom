namespace Simulation.Core;

public sealed class PoliticalWorldState : IAuthoritativePoliticalWorldQuery
{
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly Dictionary<EntityId, FactionState> factions = [];
    private readonly Dictionary<EntityId, SubfactionState> blocs = [];
    private readonly Dictionary<EntityId, PoliticalMembership> memberships = [];
    private readonly Dictionary<(EntityId Character, EntityId Faction), ServiceRelationship> services = [];

    internal PoliticalWorldState(
        PoliticalWorldSnapshot snapshot,
        IAuthoritativeCharacterWorldQuery characters,
        CampaignDate date)
    {
        this.characters = characters;
        if (snapshot is not { ContractVersion: PoliticalSystem.ContractVersion, Factions: not null,
            Subfactions: not null, Memberships: not null, Services: not null })
        {
            throw new SimulationValidationException("Missing or unsupported political snapshot.");
        }

        foreach (var faction in snapshot.Factions)
        {
            if (faction is null || faction.ContractVersion != PoliticalSystem.ContractVersion
                || !InNamespace(faction.FactionId, "faction:") || !InNamespace(faction.NameKey, "loc:")
                || !factions.TryAdd(faction.FactionId, faction))
            {
                throw new SimulationValidationException("Invalid or duplicate faction.");
            }
        }

        foreach (var bloc in snapshot.Subfactions)
        {
            if (bloc is null || bloc.ContractVersion != PoliticalSystem.ContractVersion
                || !InNamespace(bloc.SubfactionId, "subfaction:") || !InNamespace(bloc.NameKey, "loc:")
                || !factions.ContainsKey(bloc.ParentFactionId) || !blocs.TryAdd(bloc.SubfactionId, bloc))
            {
                throw new SimulationValidationException("Invalid subfaction, duplicate ID or unknown parent faction.");
            }
        }

        foreach (var membership in snapshot.Memberships)
        {
            if (membership is null || membership.ContractVersion != PoliticalSystem.ContractVersion
                || !KnownAt(membership.CharacterId, date) || !factions.ContainsKey(membership.FactionId)
                || (membership.SubfactionId is EntityId bloc && GetSubfaction(bloc)?.ParentFactionId != membership.FactionId)
                || !memberships.TryAdd(membership.CharacterId, membership))
            {
                throw new SimulationValidationException("Unknown, conflicting or incompatible political membership.");
            }
        }

        foreach (var faction in factions.Values)
        {
            if (memberships.GetValueOrDefault(faction.LeaderCharacterId)?.FactionId != faction.FactionId)
            {
                throw new SimulationValidationException("A faction leader must have explicit membership in that faction.");
            }
        }

        foreach (var bloc in blocs.Values)
        {
            if (memberships.GetValueOrDefault(bloc.LeaderCharacterId)?.SubfactionId != bloc.SubfactionId)
            {
                throw new SimulationValidationException("A subfaction leader must have explicit membership in that bloc.");
            }
        }

        HashSet<EntityId> serving = [];
        HashSet<(CampaignDate, EntityId)> sources = [];
        foreach (var service in snapshot.Services)
        {
            ValidateRecord(service, date);
            if (!services.TryAdd((service.CharacterId, service.FactionId), service)
                || (service.Status == PoliticalServiceStatus.Serving && !serving.Add(service.CharacterId))
                || !sources.Add((service.OfferedOn, service.OfferCommandId))
                || (service.Status != PoliticalServiceStatus.Offered && !sources.Add((service.ChangedOn, service.LastCommandId))))
            {
                throw new SimulationValidationException("Duplicate service, exclusive appointment or reused service source.");
            }
        }
    }

    public PoliticalWorldSnapshot CaptureSnapshot() => new PoliticalWorldSnapshot(
        PoliticalSystem.ContractVersion, factions.Values.ToArray(), blocs.Values.ToArray(),
        memberships.Values.ToArray(), services.Values.ToArray()).Canonicalize();

    public FactionState? GetFaction(EntityId factionId) => factions.GetValueOrDefault(factionId);

    public SubfactionState? GetSubfaction(EntityId subfactionId) => blocs.GetValueOrDefault(subfactionId);

    internal IReadOnlyList<SubfactionState> BlocsOf(EntityId factionId) =>
        blocs.Values.Where(b => b.ParentFactionId == factionId).OrderBy(b => b.SubfactionId).ToArray();

    public PoliticalMembership? GetMembership(EntityId characterId) =>
        Alive(characterId) ? RecordedMembership(characterId) : null;

    // Historical decisions must remain verifiable after a participant dies.
    internal PoliticalMembership? RecordedMembership(EntityId characterId) =>
        memberships.GetValueOrDefault(characterId);

    // The last record is retained for revision checks, even after termination or death.
    public ServiceRelationship? GetService(EntityId characterId, EntityId factionId) =>
        services.GetValueOrDefault((characterId, factionId));

    public IReadOnlyList<ServiceRelationship> GetCurrentServices(EntityId characterId) =>
        services.Values.Where(s => s.CharacterId == characterId && IsCurrent(s))
            .OrderBy(s => s.FactionId).ToArray();

    public IReadOnlyList<ServiceRelationship> GetFactionServices(EntityId factionId) =>
        services.Values.Where(s => s.FactionId == factionId && IsCurrent(s))
            .OrderBy(s => s.CharacterId).ToArray();

    private bool IsCurrent(ServiceRelationship row) => Alive(row.CharacterId)
        && (row.Status == PoliticalServiceStatus.Serving
            || (row.Status == PoliticalServiceStatus.Offered && Alive(factions[row.FactionId].LeaderCharacterId)));

    private static bool InNamespace(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    private bool KnownAt(EntityId id, CampaignDate date) =>
        id.IsValid && characters.TryGetCharacterProfile(id, out var profile) && profile.BirthDate.CompareTo(date) <= 0;

    private bool Alive(EntityId id) =>
        characters.TryGetCharacterProfile(id, out var profile) && profile.Condition.VitalStatus == CharacterVitalStatus.Alive;

    private bool Available(EntityId id) =>
        characters.TryGetCharacterProfile(id, out var profile) && profile.Condition is
        {
            VitalStatus: CharacterVitalStatus.Alive,
            IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free,
        };

    private void ValidateRecord(ServiceRelationship service, CampaignDate date)
    {
        if (service is null || service.ContractVersion != PoliticalSystem.ContractVersion
            || !factions.TryGetValue(service.FactionId, out var faction)
            || faction.LeaderCharacterId == service.CharacterId
            || !service.OfferedOn.IsValid || !service.ChangedOn.IsValid
            || service.OfferedOn.CompareTo(service.ChangedOn) > 0 || service.ChangedOn.CompareTo(date) > 0
            || !KnownAt(service.CharacterId, service.OfferedOn) || !KnownAt(faction.LeaderCharacterId, service.OfferedOn)
            || !service.OfferCommandId.IsValid || !service.LastCommandId.IsValid
            || (service.Status == PoliticalServiceStatus.Offered
                ? service.OfferCommandId != service.LastCommandId || service.OfferedOn != service.ChangedOn
                : service.OfferCommandId == service.LastCommandId))
        {
            throw new SimulationValidationException("Invalid political service references or chronology.");
        }

        ValidateRevision(service.Status, service.Revision);
    }

    private static int Steps(PoliticalServiceStatus status) => status switch
    {
        PoliticalServiceStatus.Offered => 1,
        PoliticalServiceStatus.Serving or PoliticalServiceStatus.Declined or PoliticalServiceStatus.Withdrawn => 2,
        PoliticalServiceStatus.Resigned or PoliticalServiceStatus.Dismissed => 3,
        _ => throw new SimulationValidationException("Unknown political service status."),
    };

    private static void ValidateRevision(PoliticalServiceStatus status, long revision)
    {
        // Each previous episode took two or three steps. Exactly one preceding step is impossible.
        int steps = Steps(status);
        if (revision < steps || revision == steps + 1)
        {
            throw new SimulationValidationException("Political service revision cannot reach this status.");
        }
    }

    private void ValidateRequest(EntityId actor, PoliticalServiceCommandPayload request)
    {
        if (request is null || !Enum.IsDefined(request.Action)
            || !factions.TryGetValue(request.FactionId, out var faction)
            || !request.CharacterId.IsValid || !characters.TryGetCharacterProfile(request.CharacterId, out _)
            || faction.LeaderCharacterId == request.CharacterId
            || request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
        {
            throw new SimulationValidationException("Invalid political service request or participant.");
        }

        ValidateRevision(ResultStatus(request.Action), request.ExpectedRevision + 1);
        bool leaderAction = request.Action is PoliticalServiceAction.Offer
            or PoliticalServiceAction.Withdraw or PoliticalServiceAction.Dismiss;
        if (actor != (leaderAction ? faction.LeaderCharacterId : request.CharacterId))
        {
            throw new SimulationValidationException("Only the relevant leader or the individual may issue this service action.");
        }
    }

    internal void ValidatePending(CampaignCommand command, PoliticalServiceCommandPayload request)
    {
        ValidateRequest(command.IssuingActor, request);
        var current = GetService(request.CharacterId, request.FactionId);
        if (command.Validation is not { IsValid: true, Issues.Count: 0 }
            || request.ExpectedRevision > (current?.Revision ?? 0)
            || (request.ExpectedRevision == (current?.Revision ?? 0) && !CanTransition(current?.Status, request.Action)))
        {
            throw new SimulationValidationException("Pending service request refers to an unreachable revision or action.");
        }
    }

    private static bool CanTransition(PoliticalServiceStatus? status, PoliticalServiceAction action) => action switch
    {
        PoliticalServiceAction.Offer => status is null or PoliticalServiceStatus.Declined
            or PoliticalServiceStatus.Withdrawn or PoliticalServiceStatus.Resigned or PoliticalServiceStatus.Dismissed,
        PoliticalServiceAction.Accept or PoliticalServiceAction.Decline or PoliticalServiceAction.Withdraw =>
            status == PoliticalServiceStatus.Offered,
        PoliticalServiceAction.Resign or PoliticalServiceAction.Dismiss => status == PoliticalServiceStatus.Serving,
        _ => false,
    };

    private static PoliticalServiceStatus ResultStatus(PoliticalServiceAction action) => action switch
    {
        PoliticalServiceAction.Offer => PoliticalServiceStatus.Offered,
        PoliticalServiceAction.Accept => PoliticalServiceStatus.Serving,
        PoliticalServiceAction.Decline => PoliticalServiceStatus.Declined,
        PoliticalServiceAction.Withdraw => PoliticalServiceStatus.Withdrawn,
        PoliticalServiceAction.Resign => PoliticalServiceStatus.Resigned,
        PoliticalServiceAction.Dismiss => PoliticalServiceStatus.Dismissed,
        _ => throw new SimulationValidationException("Unknown service action."),
    };

    internal PoliticalServiceResolvedEventPayload Plan(
        EntityId actor, PoliticalServiceCommandPayload request, EntityId commandId, CampaignDate date)
    {
        ValidateRequest(actor, request);
        EntityId person = request.CharacterId;
        EntityId leader = factions[request.FactionId].LeaderCharacterId;
        var previous = GetService(person, request.FactionId);
        if ((previous?.Revision ?? 0) != request.ExpectedRevision
            || previous?.LastCommandId == commandId || previous?.OfferCommandId == commandId
            || services.Values.Any(s => (s.OfferedOn == date && s.OfferCommandId == commandId)
                || (s.ChangedOn == date && s.LastCommandId == commandId))
            || (previous is not null && date.CompareTo(previous.ChangedOn) < 0))
        {
            throw new SimulationValidationException("The service record changed or this command has already been used.");
        }

        if (!Available(actor) || !Alive(person)
            || (previous?.Status == PoliticalServiceStatus.Offered && !IsCurrent(previous))
            || (request.Action is PoliticalServiceAction.Offer or PoliticalServiceAction.Accept
                && (!Available(leader) || !Available(person))))
        {
            throw new SimulationValidationException("A required service participant is unavailable.");
        }

        if (!CanTransition(previous?.Status, request.Action)
            || (request.Action == PoliticalServiceAction.Accept
                && services.Values.Any(s => s.CharacterId == person && s.Status == PoliticalServiceStatus.Serving)))
        {
            throw new SimulationValidationException("Service action conflicts with the current offer or engagement.");
        }

        bool offer = request.Action == PoliticalServiceAction.Offer;
        var record = new ServiceRelationship(PoliticalSystem.ContractVersion, person, request.FactionId,
            ResultStatus(request.Action), request.ExpectedRevision + 1, offer ? commandId : previous!.OfferCommandId,
            offer ? date : previous!.OfferedOn, commandId, date);
        ValidateRecord(record, date);
        return new(actor, request, record);
    }

    internal EntityId[] AffectedIds(PoliticalServiceCommandPayload request) =>
        new[] { request.FactionId, request.CharacterId, factions[request.FactionId].LeaderCharacterId }.Order().ToArray();

    // The engine retains command and event tails independently. An event may outlive
    // its command, and pending orders may survive a save without any diagnostics.
    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        var orders = new Dictionary<EntityId, CampaignCommand>();
        foreach (var command in envelope.DiagnosticCommands)
        {
            if (command.Payload is not PoliticalServiceCommandPayload request)
            {
                continue;
            }

            if (command.Validation is { IsValid: false, Issues.Count: > 0 })
            {
                continue;
            }

            ValidateRequest(command.IssuingActor, request);
            if (command.Validation is not { IsValid: true, Issues.Count: 0 }
                || command.ContractVersion != ContractVersions.CampaignCommand || command.Phase != ResolutionPhase.Commands
                || !orders.TryAdd(PoliticalSystem.ServiceEventId(command.IssuedDate, command.CommandId), command))
            {
                throw new SimulationValidationException("Invalid or duplicate service command diagnostics.");
            }
        }

        if (orders.Count == 0 && !envelope.DiagnosticEvents.Any(e => e.Payload is PoliticalServiceResolvedEventPayload))
        {
            return;
        }

        foreach (var pending in envelope.Snapshot.PendingCommands)
        {
            if (orders.Remove(PoliticalSystem.ServiceEventId(pending.IssuedDate, pending.CommandId), out var order)
                && (pending.IssuingActor != order.IssuingActor || pending.Phase != order.Phase
                    || pending.Priority != order.Priority || !Equals(pending.Payload, order.Payload)))
            {
                throw new SimulationValidationException("Pending service order differs from its retained command.");
            }
        }

        HashSet<EntityId> events = [];
        var previous = new Dictionary<(EntityId, EntityId), ServiceRelationship>();
        foreach (var item in envelope.DiagnosticEvents)
        {
            orders.Remove(item.EventId, out var order);
            if (order is not null && (order.CommandId != item.CausalId || order.IssuedDate != item.ResolutionDate
                || order.Phase != item.Phase || order.Priority != item.Priority
                || item.Payload is not (PoliticalServiceResolvedEventPayload or CommandCancelledEventPayload)))
            {
                throw new SimulationValidationException("Service event differs from its retained command.");
            }

            if (item.Payload is not PoliticalServiceResolvedEventPayload payload)
            {
                continue;
            }

            ValidateRequest(payload.IssuingCharacterId, payload.Request);
            var result = payload.Result;
            ValidateRecord(result, envelope.Snapshot.Calendar.Date);
            if (item.ContractVersion != ContractVersions.CampaignEvent || item.Phase != ResolutionPhase.Commands
                || item.CausalId is not EntityId command || !events.Add(item.EventId)
                || item.EventId != PoliticalSystem.ServiceEventId(item.ResolutionDate, command)
                || (order is not null && (order.IssuingActor != payload.IssuingCharacterId || !Equals(order.Payload, payload.Request)))
                || result.CharacterId != payload.Request.CharacterId || result.FactionId != payload.Request.FactionId
                || result.Status != ResultStatus(payload.Request.Action)
                || result.Revision != payload.Request.ExpectedRevision + 1
                || result.LastCommandId != command || result.ChangedOn != item.ResolutionDate
                || item.AffectedIds is null || !item.AffectedIds.SequenceEqual(AffectedIds(payload.Request)))
            {
                throw new SimulationValidationException("Inconsistent service event diagnostics.");
            }

            var key = (result.CharacterId, result.FactionId);
            if (previous.TryGetValue(key, out var prior)
                && (prior.Revision != payload.Request.ExpectedRevision || !CanTransition(prior.Status, payload.Request.Action)
                    || prior.ChangedOn.CompareTo(result.ChangedOn) > 0 || !ConsistentOffer(prior, result)))
            {
                throw new SimulationValidationException("Retained service history is inconsistent.");
            }
            previous[key] = result;
        }

        if (previous.Any(pair => services.GetValueOrDefault(pair.Key) != pair.Value))
        {
            throw new SimulationValidationException("Latest retained service event differs from authoritative service state.");
        }

        if (orders.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit))
        {
            throw new SimulationValidationException("Accepted service order lacks pending or resolved evidence.");
        }
    }

    private static bool ConsistentOffer(ServiceRelationship earlier, ServiceRelationship later) =>
        earlier.Revision - Steps(earlier.Status) != later.Revision - Steps(later.Status)
        || (earlier.OfferCommandId == later.OfferCommandId && earlier.OfferedOn == later.OfferedOn);

    internal void Apply(CampaignEvent item, PoliticalServiceResolvedEventPayload payload)
    {
        if (item.Phase != ResolutionPhase.Commands || item.CausalId is not EntityId command
            || item.EventId != PoliticalSystem.ServiceEventId(item.ResolutionDate, command)
            || Plan(payload.IssuingCharacterId, payload.Request, command, item.ResolutionDate) != payload
            || item.AffectedIds is null || !item.AffectedIds.SequenceEqual(AffectedIds(payload.Request)))
        {
            throw new SimulationValidationException("Political service event does not match the authoritative transition.");
        }

        services[(payload.Result.CharacterId, payload.Result.FactionId)] = payload.Result;
    }
}
