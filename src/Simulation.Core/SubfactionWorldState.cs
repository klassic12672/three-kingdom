namespace Simulation.Core;

public sealed class SubfactionWorldState : IAuthoritativeSubfactionQuery
{
    private readonly PoliticalWorldState politics;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly Dictionary<EntityId, long> budgets = [];
    private readonly Dictionary<EntityId, SubfactionMandate> mandates = [];

    internal SubfactionWorldState(
        SubfactionGovernanceSnapshot snapshot, PoliticalWorldState politics,
        IAuthoritativeCharacterWorldQuery characters, CampaignDate date)
    {
        this.politics = politics;
        this.characters = characters;
        if (snapshot is not { ContractVersion: SubfactionSystem.Version, Budgets: not null, Mandates: not null })
        {
            throw new SimulationValidationException("Missing or unsupported subfaction governance state.");
        }

        foreach (var budget in snapshot.Budgets)
        {
            if (budget is not { ContractVersion: SubfactionSystem.Version, TotalFunds: >= 0 }
                || politics.GetFaction(budget.FactionId) is null || !budgets.TryAdd(budget.FactionId, budget.TotalFunds))
            {
                throw new SimulationValidationException("Invalid, duplicate or unowned faction budget.");
            }
        }

        foreach (var row in snapshot.Mandates)
        {
            ValidateMandate(row, date);
            if (!mandates.TryAdd(row.SubfactionId, row))
            {
                throw new SimulationValidationException("Duplicate subfaction mandate.");
            }
        }

        ValidateBalances();
        ValidateSources();
    }

    private void ValidateSources()
    {
        // A transfer is the only decision that can stamp two different rows.
        var approvals = new Dictionary<(CampaignDate, EntityId), EntityId>();
        foreach (var row in mandates.Values)
        {
            if (row.Recognition is { } grant
                && !approvals.TryAdd((grant.GrantedOn, grant.ApprovalCommandId), row.SubfactionId))
            {
                throw new SimulationValidationException("Reused autonomy approval.");
            }
        }
        foreach (var group in mandates.Values.GroupBy(m => (m.ChangedOn, m.LastCommandId)))
        {
            var rows = group.ToArray();
            if (rows.Length > 2
                || (rows.Length == 2 && !CanBeTransfer(rows[0], rows[1]) && !CanBeTransfer(rows[1], rows[0]))
                || (approvals.TryGetValue(group.Key, out var owner)
                    && rows.Any(m => m.SubfactionId != owner || m.Revision != m.Recognition!.ApprovalRevision)))
            {
                throw new SimulationValidationException("Conflicting subfaction decision sources.");
            }
        }
    }

    private bool CanBeTransfer(SubfactionMandate sender, SubfactionMandate recipient)
    {
        var source = Bloc(sender.SubfactionId);
        var target = Bloc(recipient.SubfactionId);
        return source.ParentFactionId == target.ParentFactionId
            && source.LeaderCharacterId != ParentLeader(source)
            && (sender.Recognition is not null || target.LeaderCharacterId != ParentLeader(source))
            && (sender.Recognition is { } grant ? sender.Revision - grant.ApprovalRevision >= 2 : sender.Revision >= 6)
            && sender.StewardConfirmed && sender.Motion is null
            && recipient.Treasury > (recipient.Motion?.Amount ?? 0);
    }

    public SubfactionGovernanceSnapshot CaptureSnapshot() => new SubfactionGovernanceSnapshot(
        SubfactionSystem.Version,
        budgets.Select(pair => new FactionBudget(SubfactionSystem.Version, pair.Key, pair.Value)).ToArray(),
        mandates.Values.ToArray()).Canonicalize();

    public IReadOnlyList<SubfactionState> GetSubfactions(EntityId factionId) => politics.BlocsOf(factionId);

    public SubfactionMandate? GetMandate(EntityId subfactionId) => mandates.GetValueOrDefault(subfactionId);

    public IReadOnlyList<SubfactionMandate> GetMandates(EntityId parentFactionId) =>
        mandates.Values.Where(m => Bloc(m.SubfactionId).ParentFactionId == parentFactionId)
            .OrderBy(m => m.SubfactionId).ToArray();

    internal long BudgetTotal(EntityId factionId) => budgets.GetValueOrDefault(factionId);

    public long GetReserve(EntityId factionId)
    {
        long remaining = budgets.GetValueOrDefault(factionId);
        foreach (var row in mandates.Values)
        {
            if (Bloc(row.SubfactionId).ParentFactionId == factionId)
            {
                remaining = Deduct(remaining, row.Treasury);
            }
        }

        return remaining;
    }

    private static long Deduct(long balance, long amount) =>
        amount < 0 || amount > balance
            ? throw new SimulationValidationException("Insufficient institutional funds.")
            : balance - amount;

    private void ValidateBalances()
    {
        var free = new Dictionary<EntityId, long>(budgets);
        foreach (var row in mandates.Values)
        {
            EntityId parent = Bloc(row.SubfactionId).ParentFactionId;
            free[parent] = Deduct(free.GetValueOrDefault(parent), row.Treasury);
        }
    }

    private SubfactionState Bloc(EntityId id) => politics.GetSubfaction(id)
        ?? throw new SimulationValidationException("Unknown subfaction.");

    private EntityId ParentLeader(SubfactionState bloc) => politics.GetFaction(bloc.ParentFactionId)!.LeaderCharacterId;

    private void RequireMember(SubfactionState bloc, EntityId candidate)
    {
        if (candidate == bloc.LeaderCharacterId || candidate == ParentLeader(bloc)
            || politics.RecordedMembership(candidate)?.SubfactionId != bloc.SubfactionId)
        {
            throw new SimulationValidationException("The steward must be an independent member of the subfaction.");
        }
    }

    private void RequireSibling(SubfactionState bloc, EntityId recipient)
    {
        if (bloc.SubfactionId == recipient || bloc.ParentFactionId != Bloc(recipient).ParentFactionId)
        {
            throw new SimulationValidationException("Aid must name another subfaction of the same parent.");
        }
    }

    private void RequireAvailable(EntityId id)
    {
        if (!characters.TryGetCharacterProfile(id, out var person) || person.Condition is not
            { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false, CustodyStatus: CharacterCustodyStatus.Free })
        {
            throw new SimulationValidationException("A required decision maker is unavailable.");
        }
    }

    private void ValidateMandate(SubfactionMandate row, CampaignDate asOf)
    {
        if (row is not { ContractVersion: SubfactionSystem.Version, Revision: > 0, Treasury: >= 0 }
            || !row.LastCommandId.IsValid || !row.ChangedOn.IsValid || row.ChangedOn.CompareTo(asOf) > 0
            || (row.StewardConfirmed && (row.StewardId is null || row.Revision < 2)))
        {
            throw new SimulationValidationException("Invalid subfaction mandate.");
        }

        var bloc = Bloc(row.SubfactionId);
        int appointmentSteps = row.StewardConfirmed ? 2 : row.StewardId is null ? 0 : 1;
        if (row.Revision < appointmentSteps + (row.Treasury > 0 ? 1 : 0)
            || (row.Revision == 1 && row.Treasury == 0 && row.StewardId is null))
        {
            throw new SimulationValidationException("Insufficient decisions to establish this treasury and appointment.");
        }
        if (row.StewardId is EntityId steward)
        {
            RequireMember(bloc, steward);
        }

        if (row.Recognition is { } grant)
        {
            RequireMember(bloc, grant.StewardId);
            long total = budgets.GetValueOrDefault(bloc.ParentFactionId);
            if (grant.ParentLeaderId != ParentLeader(bloc) || grant.ParentLeaderId == bloc.LeaderCharacterId
                || grant.Pledge <= 0 || grant.Pledge > total
                || !grant.GrantedOn.IsValid || grant.GrantedOn.CompareTo(row.ChangedOn) > 0
                || !grant.ApprovalCommandId.IsValid || grant.ApprovalRevision < 6 || grant.ApprovalRevision > row.Revision)
            {
                throw new SimulationValidationException("Invalid internal autonomy grant.");
            }

            // A new appointment after recognition requires removal, nomination and consent.
            long sinceGrant = row.Revision - grant.ApprovalRevision;
            int newOfficerSteps = row.StewardConfirmed && row.StewardId == grant.StewardId ? 0 : 1 + appointmentSteps;
            if (sinceGrant < newOfficerSteps + (row.Motion is null ? 0 : 1)
                || (sinceGrant == 0 && (grant.ApprovalCommandId != row.LastCommandId
                    || grant.GrantedOn != row.ChangedOn || row.Treasury > total - grant.Pledge)))
            {
                throw new SimulationValidationException("Mandate is inconsistent with its autonomy approval.");
            }
        }

        if (row.Motion is { } motion)
        {
            if (!row.StewardConfirmed || motion.Amount <= 0 || motion.Amount > row.Treasury
                || row.Revision < (motion.Endorsed ? 5 : 4) || !Enum.IsDefined(motion.Objective)
                || ParentLeader(bloc) == bloc.LeaderCharacterId
                || (row.Recognition is not null && (motion.Endorsed || motion.Objective == SubfactionObjective.SeekAutonomy)))
            {
                throw new SimulationValidationException("Subfaction motion lacks authority or funding.");
            }

            if (motion.Objective == SubfactionObjective.AidSibling && motion.BeneficiaryId is EntityId recipient)
            {
                RequireSibling(bloc, recipient);
                if (row.Recognition is null && Bloc(recipient).LeaderCharacterId == ParentLeader(bloc))
                {
                    throw new SimulationValidationException("The approving ruler cannot lead the beneficiary.");
                }
            }
            else if (motion.Objective != SubfactionObjective.SeekAutonomy || motion.BeneficiaryId is not null)
            {
                throw new SimulationValidationException("Invalid beneficiary for this motion.");
            }
        }
    }

    private SubfactionState ValidateRequest(EntityId actor, SubfactionDecisionCommandPayload request)
    {
        if (request is null || !Enum.IsDefined(request.Action) || request.ExpectedRevision is < 0 or long.MaxValue)
        {
            throw new SimulationValidationException("Invalid subfaction action or revision.");
        }

        var bloc = Bloc(request.SubfactionId);
        var action = request.Action;
        int minimumRevision = action switch
        {
            SubfactionAction.Allocate or SubfactionAction.NominateSteward => 0,
            SubfactionAction.AcceptSteward or SubfactionAction.DeclineSteward or SubfactionAction.RemoveSteward => 1,
            SubfactionAction.ResignSteward => 2,
            SubfactionAction.ProposeAid or SubfactionAction.ProposeAutonomy => 3,
            SubfactionAction.Approve => 5,
            SubfactionAction.Reject when actor == ParentLeader(bloc) => 5,
            _ => 4,
        };
        if (request.ExpectedRevision < minimumRevision || request.Amount > budgets.GetValueOrDefault(bloc.ParentFactionId))
        {
            throw new SimulationValidationException("Decision requires an unreachable revision or exceeds the whole budget.");
        }

        bool financial = action is SubfactionAction.Allocate or SubfactionAction.ProposeAid or SubfactionAction.ProposeAutonomy;
        bool targeted = action is SubfactionAction.NominateSteward or SubfactionAction.ProposeAid;
        if ((financial ? request.Amount <= 0 : request.Amount != 0) || targeted != request.TargetId.HasValue)
        {
            throw new SimulationValidationException("Invalid amount or target for subfaction action.");
        }

        if (action == SubfactionAction.NominateSteward)
        {
            RequireMember(bloc, request.TargetId!.Value);
        }
        if (action == SubfactionAction.ProposeAid)
        {
            RequireSibling(bloc, request.TargetId!.Value);
        }

        EntityId parent = ParentLeader(bloc);
        bool parentDecision = action is SubfactionAction.Allocate or SubfactionAction.Approve
            || (action == SubfactionAction.Reject && actor == parent);
        bool leaderDecision = action is SubfactionAction.NominateSteward or SubfactionAction.RemoveSteward
            or SubfactionAction.ProposeAutonomy or SubfactionAction.ProposeAid or SubfactionAction.Withdraw;
        if (parentDecision ? actor != parent || actor == bloc.LeaderCharacterId
            : leaderDecision ? actor != bloc.LeaderCharacterId
            : politics.RecordedMembership(actor)?.SubfactionId != bloc.SubfactionId || actor == bloc.LeaderCharacterId || actor == parent)
        {
            throw new SimulationValidationException("No authority to issue this subfaction decision.");
        }

        return bloc;
    }

    internal void ValidatePending(CampaignCommand command, SubfactionDecisionCommandPayload request)
    {
        ValidateRequest(command.IssuingActor, request);
        var current = GetMandate(request.SubfactionId);
        if (command.Validation is not { IsValid: true, Issues.Count: 0 } || command.Phase != ResolutionPhase.Commands
            || request.ExpectedRevision > (current?.Revision ?? 0))
        {
            throw new SimulationValidationException("Invalid pending subfaction decision.");
        }

        // Stale orders and orders affected by a later loss of capacity must reach normal cancellation.
        if (request.ExpectedRevision == (current?.Revision ?? 0) && request.Action != SubfactionAction.Allocate)
        {
            _ = Plan(command.IssuingActor, request, command.CommandId, command.IssuedDate, historical: true);
        }
    }

    private static SubfactionMandate Advance(
        EntityId id, SubfactionMandate? prior, EntityId command, CampaignDate date, long credit = 0)
    {
        if (prior?.Revision == long.MaxValue || (prior is not null && date.CompareTo(prior.ChangedOn) < 0)
            || credit < 0 || credit > long.MaxValue - (prior?.Treasury ?? 0))
        {
            throw new SimulationValidationException("Invalid decision chronology, credit or revision overflow.");
        }

        return new(SubfactionSystem.Version, id, (prior?.Revision ?? 0) + 1,
            (prior?.Treasury ?? 0) + credit, prior?.StewardId, prior?.StewardConfirmed ?? false,
            prior?.Motion, prior?.Recognition, command, date);
    }

    internal SubfactionDecidedEventPayload Plan(
        EntityId actor, SubfactionDecisionCommandPayload request, EntityId commandId, CampaignDate date,
        bool historical = false)
    {
        var bloc = ValidateRequest(actor, request);
        var before = GetMandate(bloc.SubfactionId);
        if ((before?.Revision ?? 0) != request.ExpectedRevision || !date.IsValid || !commandId.IsValid
            || mandates.Values.Any(m => (m.LastCommandId == commandId && m.ChangedOn == date)
                || (m.Recognition is { } grant && grant.ApprovalCommandId == commandId && grant.GrantedOn == date)))
        {
            throw new SimulationValidationException("Stale subfaction decision or reused command source.");
        }
        if (!historical)
        {
            RequireAvailable(actor);
        }

        var result = Advance(bloc.SubfactionId, before, commandId, date);
        SubfactionMandate? recipientBefore = null;
        SubfactionMandate? recipientResult = null;
        var action = request.Action;
        switch (action)
        {
            case SubfactionAction.Allocate:
                _ = Deduct(GetReserve(bloc.ParentFactionId), request.Amount);
                result = Advance(bloc.SubfactionId, before, commandId, date, request.Amount);
                break;
            case SubfactionAction.NominateSteward when result.StewardId is null:
                if (!historical)
                {
                    RequireAvailable(request.TargetId!.Value);
                }
                result = result with { StewardId = request.TargetId };
                break;
            case SubfactionAction.AcceptSteward when !result.StewardConfirmed && actor == result.StewardId:
                if (!historical)
                {
                    RequireAvailable(bloc.LeaderCharacterId);
                }
                result = result with { StewardConfirmed = true };
                break;
            case SubfactionAction.DeclineSteward when !result.StewardConfirmed && actor == result.StewardId:
            case SubfactionAction.ResignSteward when result.StewardConfirmed && actor == result.StewardId:
            case SubfactionAction.RemoveSteward when result.StewardId is not null:
                result = result with { StewardId = null, StewardConfirmed = false, Motion = null };
                break;
            case SubfactionAction.ProposeAutonomy or SubfactionAction.ProposeAid
                when result.Motion is null && result.StewardConfirmed && request.Amount <= result.Treasury:
                if (!historical)
                {
                    RequireAvailable(result.StewardId!.Value);
                }
                var objective = action == SubfactionAction.ProposeAid
                    ? SubfactionObjective.AidSibling : SubfactionObjective.SeekAutonomy;
                result = result with { Motion = new(objective, request.Amount, request.TargetId, false) };
                break;
            case SubfactionAction.Withdraw when result.Motion is not null:
            case SubfactionAction.Reject when result.Motion is { Endorsed: false } && actor == result.StewardId:
            case SubfactionAction.Reject when result.Motion is { Endorsed: true } && actor == ParentLeader(bloc):
                result = result with { Motion = null };
                break;
            case SubfactionAction.Endorse when result.Motion is { Endorsed: false } && actor == result.StewardId:
            case SubfactionAction.Approve when result.Motion is { Endorsed: true } && actor == ParentLeader(bloc):
                if (!historical)
                {
                    RequireAvailable(bloc.LeaderCharacterId);
                    RequireAvailable(result.StewardId!.Value);
                }
                if (action == SubfactionAction.Endorse && result.Recognition is null)
                {
                    result = result with { Motion = result.Motion with { Endorsed = true } };
                    break;
                }

                // An autonomy pledge returns to the parent's unallocated balance. Aid stays
                // within the same closed budget and credits the other bloc in this event.
                var motion = result.Motion;
                result = result with { Motion = null, Treasury = Deduct(result.Treasury, motion.Amount) };
                if (motion.Objective == SubfactionObjective.SeekAutonomy)
                {
                    result = result with
                    {
                        Recognition = new(actor, result.StewardId!.Value, motion.Amount, result.Revision, commandId, date),
                    };
                }
                else
                {
                    var recipient = motion.BeneficiaryId!.Value;
                    recipientBefore = GetMandate(recipient);
                    recipientResult = Advance(recipient, recipientBefore, commandId, date, motion.Amount);
                    ValidateMandate(recipientResult, date);
                }
                break;
            default:
                throw new SimulationValidationException("Subfaction action conflicts with the mandate, motion or required authority.");
        }

        ValidateMandate(result, date);
        return new(actor, request, before, result, recipientBefore, recipientResult);
    }
    internal EntityId[] AffectedIds(SubfactionDecidedEventPayload payload)
    {
        var bloc = Bloc(payload.Request.SubfactionId);
        HashSet<EntityId> affected = [bloc.SubfactionId, bloc.ParentFactionId, bloc.LeaderCharacterId, payload.IssuingCharacterId];
        foreach (var id in new EntityId?[] { payload.Before?.StewardId, payload.Result.StewardId,
            payload.Before?.Motion?.BeneficiaryId, payload.Result.Motion?.BeneficiaryId, payload.RecipientResult?.SubfactionId })
        {
            if (id is EntityId value)
            {
                affected.Add(value);
            }
        }
        return affected.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, SubfactionDecidedEventPayload payload)
    {
        VerifyEvent(item, payload, historical: false);
        mandates[payload.Result.SubfactionId] = payload.Result;
        if (payload.RecipientResult is { } recipient)
        {
            mandates[recipient.SubfactionId] = recipient;
        }
    }

    private void VerifyEvent(CampaignEvent item, SubfactionDecidedEventPayload payload, bool historical)
    {
        if (item.ContractVersion != ContractVersions.CampaignEvent || item.Phase != ResolutionPhase.Commands
            || item.CausalId is not EntityId command
            || item.EventId != SubfactionSystem.EventId(item.ResolutionDate, command)
            || Plan(payload.IssuingCharacterId, payload.Request, command, item.ResolutionDate, historical) != payload
            || item.AffectedIds is null || !item.AffectedIds.SequenceEqual(AffectedIds(payload)))
        {
            throw new SimulationValidationException("Inconsistent subfaction decision evidence.");
        }
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        var orders = new Dictionary<EntityId, CampaignCommand>();
        foreach (var command in envelope.DiagnosticCommands)
        {
            if (command.Payload is not SubfactionDecisionCommandPayload request
                || command.Validation is { IsValid: false, Issues.Count: > 0 })
            {
                continue;
            }

            ValidateRequest(command.IssuingActor, request);
            if (command.Validation is not { IsValid: true, Issues.Count: 0 }
                || command.ContractVersion != ContractVersions.CampaignCommand || command.Phase != ResolutionPhase.Commands
                || !orders.TryAdd(SubfactionSystem.EventId(command.IssuedDate, command.CommandId), command))
            {
                throw new SimulationValidationException("Invalid subfaction command diagnostics.");
            }
        }

        if (orders.Count == 0 && !envelope.DiagnosticEvents.Any(e => e.Payload is SubfactionDecidedEventPayload))
        {
            return;
        }

        foreach (var pending in envelope.Snapshot.PendingCommands)
        {
            if (orders.Remove(SubfactionSystem.EventId(pending.IssuedDate, pending.CommandId), out var order)
                && (pending.IssuingActor != order.IssuingActor || pending.Priority != order.Priority
                    || pending.Phase != order.Phase || !Equals(pending.Payload, order.Payload)))
            {
                throw new SimulationValidationException("Pending subfaction command disagrees with retained order.");
            }
        }

        // Rewind a private copy. Old decisions must match both balances and the authority
        // at that revision, but today's injuries or deaths do not rewrite historical facts.
        var cursor = new SubfactionWorldState(CaptureSnapshot(), politics, characters, envelope.Snapshot.Calendar.Date);
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents.Reverse())
        {
            orders.Remove(item.EventId, out var command);
            if (command is not null && (item.CausalId != command.CommandId || item.ResolutionDate != command.IssuedDate
                || command.Phase != item.Phase || item.Priority != command.Priority
                || item.Payload is not (SubfactionDecidedEventPayload or CommandCancelledEventPayload)))
            {
                throw new SimulationValidationException("Subfaction order and outcome disagree.");
            }
            if (item.Payload is not SubfactionDecidedEventPayload payload)
            {
                continue;
            }
            if (!item.ResolutionDate.IsValid || !seen.Add(item.EventId) || payload.Result is null || payload.Request is null
                || payload.Request.SubfactionId != payload.Result.SubfactionId
                || (command is not null && (command.IssuingActor != payload.IssuingCharacterId
                    || !Equals(command.Payload, payload.Request))))
            {
                throw new SimulationValidationException("Invalid subfaction event diagnostics.");
            }

            cursor.Rewind(payload.Result, payload.Before, item.ResolutionDate);
            if (payload.RecipientResult is { } recipient)
            {
                cursor.Rewind(recipient, payload.RecipientBefore, item.ResolutionDate);
            }
            cursor.ValidateBalances();
            cursor.ValidateSources();
            cursor.VerifyEvent(item, payload, historical: true);
        }

        if (orders.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit))
        {
            throw new SimulationValidationException("Subfaction decision has no pending or resolved evidence.");
        }
    }

    private void Rewind(SubfactionMandate result, SubfactionMandate? prior, CampaignDate date)
    {
        if (GetMandate(result.SubfactionId) != result || (prior is not null && prior.SubfactionId != result.SubfactionId))
        {
            throw new SimulationValidationException("Subfaction decision does not match retained state.");
        }

        if (prior is null)
        {
            mandates.Remove(result.SubfactionId);
        }
        else
        {
            ValidateMandate(prior, date);
            mandates[prior.SubfactionId] = prior;
        }
    }
}
