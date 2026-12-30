namespace Simulation.Core;

public sealed partial class CourtWorldState : IAuthoritativeCourtQuery
{
    private readonly PoliticalWorldState politics;
    private readonly CrisisWorldState crises;
    private readonly IAuthoritativeCharacterWorldQuery characters;
    private readonly IAuthoritativeCareerWorldQuery careers;
    private readonly SubfactionWorldState governance;
    private readonly Dictionary<EntityId, CourtState> courts = [];
    private readonly Dictionary<EntityId, EntityId> byFaction = [];

    internal CourtWorldState(CourtWorldSnapshot snapshot, PoliticalWorldState politics,
        IAuthoritativeCharacterWorldQuery characters, IAuthoritativeCareerWorldQuery careers,
        SubfactionWorldState governance, CrisisWorldState crises, CampaignDate date)
    {
        this.politics = politics;
        this.crises = crises;
        this.characters = characters;
        this.careers = careers;
        this.governance = governance;
        if (snapshot is not { ContractVersion: CourtSystem.Version, Courts: not null })
        {
            throw new SimulationValidationException("Missing or unsupported court snapshot.");
        }

        HashSet<EntityId> offices = [];
        foreach (var state in snapshot.Courts)
        {
            if (state?.Definition is not { ContractVersion: CourtSystem.Version } definition
                || !InNamespace(definition.CourtId, "court:") || !InNamespace(definition.NameKey, "loc:")
                || politics.GetFaction(definition.FactionId) is null
                || !InNamespace(definition.FirstOfficeId, "office:") || !InNamespace(definition.SecondOfficeId, "office:")
                || !offices.Add(definition.FirstOfficeId) || !offices.Add(definition.SecondOfficeId)
                || !courts.TryAdd(definition.CourtId, state) || !byFaction.TryAdd(definition.FactionId, definition.CourtId))
            {
                throw new SimulationValidationException("Invalid or duplicate faction court or office.");
            }

            ValidateState(state, date, governance.GetReserve(definition.FactionId));
        }
        ValidateSources();
    }

    public CourtWorldSnapshot CaptureSnapshot() =>
        new(CourtSystem.Version, courts.Values.OrderBy(c => c.Definition.CourtId).ToArray());

    public CourtState? GetCourt(EntityId courtId) => courts.GetValueOrDefault(courtId);

    public CourtState? GetFactionCourt(EntityId factionId) =>
        byFaction.TryGetValue(factionId, out var id) ? courts[id] : null;

    public long GetReserveFloor(EntityId factionId) => GetFactionCourt(factionId)?.Ruling?.ReserveFloor ?? 0;

    internal void ValidateAllocation(SubfactionDecisionCommandPayload request)
    {
        // The former parent cannot disburse to or draw on a breakaway treasury.
        var recipient = request.Action == SubfactionAction.ProposeAid ? request.TargetId
            : governance.GetMandate(request.SubfactionId)?.Motion?.BeneficiaryId;
        if (crises.IsSeparated(request.SubfactionId)
            || (recipient is EntityId target && crises.IsSeparated(target)
                && request.Action is SubfactionAction.ProposeAid or SubfactionAction.Endorse or SubfactionAction.Approve))
        {
            throw new SimulationValidationException("Internal budgets cannot cross a political separation.");
        }
        if (request is { Action: SubfactionAction.Allocate } && politics.GetSubfaction(request.SubfactionId) is { } bloc
            && request.Amount > governance.GetReserve(bloc.ParentFactionId) - GetReserveFloor(bloc.ParentFactionId))
        {
            throw new SimulationValidationException("Allocation would breach the faction's unallocated reserve floor.");
        }
    }

    private EntityId Ruler(CourtDefinition d, long revision) =>
        crises.ExecutiveAt(d.FactionId, revision)!.Value;

    private static bool ExecutiveDecision(CourtAction action) => action is CourtAction.Nominate
        or CourtAction.WithdrawNomination or CourtAction.Dismiss or CourtAction.Adopt or CourtAction.Reject;

    private static bool InNamespace(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    private bool EligibleMember(CourtDefinition d, EntityId id, long revision) =>
        id != Ruler(d, revision) && id != politics.GetFaction(d.FactionId)!.LeaderCharacterId
        && politics.RecordedMembership(id)?.FactionId == d.FactionId;

    private void RequireAvailable(EntityId id)
    {
        if (!characters.TryGetCharacterProfile(id, out var profile)
            || profile.Condition is not { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free })
        {
            throw new SimulationValidationException("A required court participant is unavailable.");
        }
    }

    private static bool IsOffice(CourtDefinition d, EntityId? id) =>
        id == d.FirstOfficeId || id == d.SecondOfficeId;

    private static OfficeTenure? Occupant(CourtState state, EntityId officeId) =>
        state.Definition.FirstOfficeId == officeId ? state.First : state.Second;

    private static CourtState Seat(CourtState state, EntityId officeId, OfficeTenure? tenure) =>
        state.Definition.FirstOfficeId == officeId ? state with { First = tenure } : state with { Second = tenure };

    private void ValidateRequest(CourtDefinition d, EntityId actor, CourtDecisionCommandPayload request, bool queued = false)
    {
        if (!Enum.IsDefined(request.Action) || request.ExpectedRevision is < 0 or long.MaxValue
            || request.CourtId != d.CourtId
            || (request.Action is CourtAction.Nominate or CourtAction.Dismiss) != request.OfficeId.HasValue
            || (request.OfficeId.HasValue && !IsOffice(d, request.OfficeId))
            || (request.Action == CourtAction.Nominate) != request.CandidateId.HasValue
            || (request.CandidateId is EntityId candidate && !EligibleMember(d, candidate, request.ExpectedRevision)
                && !(queued && crises.HeldExecutiveAt(d.FactionId, request.ExpectedRevision, actor)
                    && actor != Ruler(d, request.ExpectedRevision) && candidate == Ruler(d, request.ExpectedRevision)))
            || (request.Action == CourtAction.ProposeReserve) != request.ReserveFloor.HasValue
            || request.ReserveFloor < 0 || request.ReserveFloor > governance.BudgetTotal(d.FactionId)
            || (request.PatronageBondId is EntityId bond
                && (request.Action != CourtAction.Appeal || !InNamespace(bond, "patronage_bond:"))))
        {
            throw new SimulationValidationException("Invalid court decision, office or terms.");
        }

        bool authorized = ExecutiveDecision(request.Action)
            ? queued ? crises.HeldExecutiveAt(d.FactionId, request.ExpectedRevision, actor) : actor == Ruler(d, request.ExpectedRevision)
            : EligibleMember(d, actor, request.ExpectedRevision);
        if (!authorized)
        {
            throw new SimulationValidationException("The issuing character lacks authority at this court.");
        }

        int minimum = request.Action switch
        {
            CourtAction.Nominate => 0,
            CourtAction.Accept or CourtAction.Decline or CourtAction.WithdrawNomination => 1,
            CourtAction.Dismiss or CourtAction.Resign => 2,
            CourtAction.ProposeReserve => 4,
            CourtAction.WithdrawProposal or CourtAction.Support or CourtAction.Object => 5,
            _ => 6,
        };
        if (request.ExpectedRevision < minimum)
        {
            throw new SimulationValidationException("The court revision cannot support this action.");
        }
    }

    internal void ValidatePending(CampaignCommand command, CourtDecisionCommandPayload request)
    {
        var state = GetCourt(request.CourtId);
        if (state is null || command.Phase != ResolutionPhase.Commands
            || command.Validation is not { IsValid: true, Issues.Count: 0 } || request.ExpectedRevision > state.Revision)
        {
            throw new SimulationValidationException("Invalid pending court decision.");
        }
        ValidateRequest(state.Definition, command.IssuingActor, request, queued: true);
        if (state.Revision == request.ExpectedRevision && (!ExecutiveDecision(request.Action)
            || command.IssuingActor == Ruler(state.Definition, request.ExpectedRevision)))
        {
            // A budget, patronage or condition change may have made a queued decision stale.
            _ = Transition(state, command.IssuingActor, request, command.CommandId, command.IssuedDate,
                governance.BudgetTotal(state.Definition.FactionId), historical: true);
        }
    }

    internal CourtDecidedEventPayload Plan(EntityId actor, CourtDecisionCommandPayload request,
        EntityId commandId, CampaignDate date)
    {
        if (request is null || GetCourt(request.CourtId) is not { } current)
        {
            throw new SimulationValidationException("Unknown court.");
        }
        if (courts.Values.Any(s => RetainsSource(s, date, commandId)))
        {
            throw new SimulationValidationException("A court already retains the source of this decision.");
        }

        var next = Transition(current, actor, request, commandId, date,
            governance.GetReserve(current.Definition.FactionId), historical: false);
        return new(actor, request, current, next);
    }

    private CourtState Transition(CourtState state, EntityId actor, CourtDecisionCommandPayload request,
        EntityId commandId, CampaignDate date, long reserve, bool historical)
    {
        var d = state.Definition;
        ValidateRequest(d, actor, request);
        if (request.ExpectedRevision != state.Revision || !commandId.IsValid || !date.IsValid
            || (state.ChangedOn is CampaignDate last && date.CompareTo(last) < 0))
        {
            throw new SimulationValidationException("Court decision is stale or has invalid provenance.");
        }
        if (!historical)
        {
            RequireAvailable(actor);
        }
        var action = request.Action;
        var next = state with { Revision = state.Revision + 1, LastCommandId = commandId, ChangedOn = date };
        var nomination = state.Nomination;
        var motion = state.Proposal;
        var seat = state.HeldBy(actor);
        switch (action)
        {
            case CourtAction.Nominate when nomination is null
                && Occupant(state, request.OfficeId!.Value) is null && state.HeldBy(request.CandidateId!.Value) is null:
                if (!historical)
                {
                    RequireAvailable(request.CandidateId.Value);
                }
                next = next with { Nomination = new(request.OfficeId.Value, request.CandidateId.Value, commandId, date, next.Revision) };
                break;
            case CourtAction.Accept when nomination?.CandidateId == actor:
                if (!historical)
                {
                    RequireAvailable(Ruler(d, state.Revision));
                }
                var tenure = new OfficeTenure(CourtSystem.Version, nomination.OfficeId, actor, commandId,
                    date, next.Revision, Influence: 1, Satisfaction: 0);
                next = Seat(next with { Nomination = null }, tenure.OfficeId, tenure);
                break;
            case CourtAction.WithdrawNomination when nomination is not null:
            case CourtAction.Decline when nomination?.CandidateId == actor:
                next = next with { Nomination = null };
                break;
            case CourtAction.Dismiss when Occupant(state, request.OfficeId!.Value) is not null:
            case CourtAction.Resign when seat is not null:
                next = Seat(next with { Proposal = null }, request.OfficeId ?? seat!.OfficeId, null);
                break;
            case CourtAction.ProposeReserve when seat is not null && motion is null
                && state.First is not null && state.Second is not null
                && request.ReserveFloor <= reserve && request.ReserveFloor != (state.Ruling?.ReserveFloor ?? 0):
                var reviewer = state.First.HolderId == actor ? state.Second : state.First;
                if (!historical)
                {
                    RequireAvailable(reviewer.HolderId);
                }
                next = next with { Proposal = new(actor, reviewer.HolderId, request.ReserveFloor!.Value,
                    CouncilStage.Filed, commandId, date, next.Revision, null) };
                break;
            case CourtAction.WithdrawProposal when motion?.SponsorId == actor:
                next = next with { Proposal = null };
                break;
            case CourtAction.Support or CourtAction.Object when motion?.ReviewerId == actor && motion.Stage == CouncilStage.Filed:
                if (!historical)
                {
                    RequireAvailable(motion.SponsorId);
                }
                next = next with { Proposal = motion with
                {
                    Stage = action == CourtAction.Support ? CouncilStage.Supported : CouncilStage.Opposed,
                } };
                break;
            case CourtAction.Appeal when motion?.SponsorId == actor && motion.Stage == CouncilStage.Opposed:
                if (!historical)
                {
                    RequireAvailable(motion.ReviewerId);
                    if (request.PatronageBondId is EntityId bond && (!careers.TryGetPatronageBond(bond, out var patronage)
                        || !patronage.IsActive || patronage.PatronCharacterId != Ruler(d, state.Revision)
                        || patronage.BeneficiaryCharacterId != actor))
                    {
                        throw new SimulationValidationException("Appeal lacks the specified active patronage bond.");
                    }
                }
                int cost = AppealCost(seat!, request.PatronageBondId.HasValue);
                if (seat!.Influence < cost)
                {
                    throw new SimulationValidationException("Insufficient influence to appeal this objection.");
                }
                next = Seat(next, seat.OfficeId, seat with { Influence = seat.Influence - cost });
                next = next with { Proposal = motion with { Stage = CouncilStage.Appealed, PatronageBondId = request.PatronageBondId } };
                break;
            case CourtAction.Adopt or CourtAction.Reject when motion?.Stage is CouncilStage.Supported or CouncilStage.Appealed:
                var sponsor = state.HeldBy(motion.SponsorId)!;
                var adviser = state.HeldBy(motion.ReviewerId)!;
                bool adopted = action == CourtAction.Adopt;
                if (!historical)
                {
                    RequireAvailable(sponsor.HolderId);
                    RequireAvailable(adviser.HolderId);
                }
                if (adopted)
                {
                    if (motion.ReserveFloor > reserve)
                    {
                        throw new SimulationValidationException("The proposal exceeds the remaining faction reserve.");
                    }
                    next = next with { Ruling = new(actor, sponsor.HolderId, adviser.HolderId,
                        motion.ReserveFloor, motion.Stage, commandId, date, next.Revision) };
                }
                next = Seat(next, sponsor.OfficeId, UpdateStanding(sponsor, adopted));
                next = Seat(next, adviser.OfficeId, UpdateStanding(adviser, adopted == (motion.Stage == CouncilStage.Supported)));
                next = next with { Proposal = null };
                break;
            default:
                throw new SimulationValidationException("Court action conflicts with the current office or proposal.");
        }

        ValidateState(next, date, reserve, validatePatronage: !historical);
        return next;
    }

    public static int AppealCost(OfficeTenure officer, bool sponsored) =>
        2 + (officer.Satisfaction < 0 ? 1 : 0) - (sponsored ? 1 : 0);

    private static OfficeTenure UpdateStanding(OfficeTenure officer, bool prevailed)
    {
        int delta = prevailed ? 1 : -1;
        return officer with
        {
            Influence = Math.Clamp(officer.Influence + delta, 0, 3),
            Satisfaction = Math.Clamp(officer.Satisfaction + delta, -2, 2),
        };
    }

    internal EntityId[] AffectedIds(CourtDecidedEventPayload payload)
    {
        var before = payload.Before;
        var d = before.Definition;
        HashSet<EntityId> ids = [d.CourtId, d.FactionId, Ruler(d, before.Revision), payload.IssuingCharacterId];
        foreach (var id in new EntityId?[] { payload.Request.CandidateId, payload.Request.OfficeId,
            before.Nomination?.CandidateId, before.Nomination?.OfficeId, before.First?.OfficeId, before.Second?.OfficeId,
            before.First?.HolderId, before.Second?.HolderId, payload.Request.PatronageBondId })
        {
            if (id is EntityId value)
            {
                ids.Add(value);
            }
        }
        return ids.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, CourtDecidedEventPayload payload)
    {
        if (item.ContractVersion != ContractVersions.CampaignEvent || item.Phase != ResolutionPhase.Commands
            || item.CausalId is not EntityId command || item.EventId != CourtSystem.EventId(item.ResolutionDate, command)
            || Plan(payload.IssuingCharacterId, payload.Request, command, item.ResolutionDate) != payload
            || item.AffectedIds is null || !item.AffectedIds.SequenceEqual(AffectedIds(payload)))
        {
            throw new SimulationValidationException("Court event differs from the authoritative transition.");
        }
        courts[payload.Request.CourtId] = payload.Result;
    }
}
