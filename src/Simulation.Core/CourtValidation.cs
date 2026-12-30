namespace Simulation.Core;

public sealed partial class CourtWorldState
{
    private static IEnumerable<(CampaignDate Date, EntityId Command)> Sources(CourtState state)
    {
        if (state.LastCommandId is EntityId last && state.ChangedOn is CampaignDate date)
        {
            yield return (date, last);
        }
        if (state.First is { } first) yield return (first.AppointedOn, first.AppointmentCommandId);
        if (state.Second is { } second) yield return (second.AppointedOn, second.AppointmentCommandId);
        if (state.Nomination is { } nomination) yield return (nomination.OfferedOn, nomination.CommandId);
        if (state.Proposal is { } proposal) yield return (proposal.FiledOn, proposal.FilingCommandId);
        if (state.Ruling is { } ruling) yield return (ruling.DecidedOn, ruling.DecisionCommandId);
    }

    private static bool RetainsSource(CourtState state, CampaignDate date, EntityId command) =>
        Sources(state).Contains((date, command));

    private void ValidateSources()
    {
        HashSet<(CampaignDate, EntityId)> retained = [];
        foreach (var state in courts.Values)
        {
            foreach (var source in Sources(state).Distinct())
            {
                if (!retained.Add(source))
                {
                    throw new SimulationValidationException("A decision source is retained by multiple courts.");
                }
            }
        }
    }

    private void ValidateState(CourtState state, CampaignDate asOf, long reserve, bool validatePatronage = true)
    {
        var d = state.Definition;
        if (state.Revision == 0)
        {
            if (state != CourtState.Create(d))
            {
                throw new SimulationValidationException("An initial court must have empty seats, agenda and ruling.");
            }
            return;
        }
        if (state.Revision < 0 || state.ChangedOn is not { IsValid: true } date || date.CompareTo(asOf) > 0
            || state.LastCommandId is not { IsValid: true } last || (state.Revision == 1 && state.Nomination is null))
        {
            throw new SimulationValidationException("Invalid court revision, date or source.");
        }

        var retained = new HashSet<(CampaignDate, EntityId)>();
        var revisions = new Dictionary<long, CampaignDate>();
        void Source(EntityId id, CampaignDate when, long revision)
        {
            if (!id.IsValid || !when.IsValid || when.CompareTo(date) > 0 || !retained.Add((when, id))
                || revision <= 0 || revision > state.Revision
                || revisions.Any(pair => pair.Key < revision ? pair.Value.CompareTo(when) > 0 : pair.Value.CompareTo(when) < 0)
                || !revisions.TryAdd(revision, when)
                || ((revision == state.Revision) != (when == date && id == last)))
            {
                throw new SimulationValidationException("Inconsistent retained court decision identity.");
            }
        }

        void CheckSeat(OfficeTenure? seat, EntityId office)
        {
            if (seat is null) return;
            if (seat.ContractVersion != CourtSystem.Version || seat.OfficeId != office
                || !EligibleMember(d, seat.HolderId, seat.AppointmentRevision - 1) || seat.AppointmentRevision < 2
                || seat.Influence is < 0 or > 3 || seat.Satisfaction is < -2 or > 2
                || (seat.AppointmentRevision == state.Revision && (seat.Influence != 1 || seat.Satisfaction != 0)))
            {
                throw new SimulationValidationException("Invalid office tenure or private standing.");
            }
            // One complete file/review/decision cycle costs at least three revisions.
            // Undo any appeal fee on the open motion before bounding prior gains.
            var motion = state.Proposal;
            long through = motion is null ? state.Revision : motion.FilingRevision - 1;
            long cycles = (through - Math.Max(4, seat.AppointmentRevision)) / 3;
            int fee = motion is { Stage: CouncilStage.Appealed } && motion.SponsorId == seat.HolderId
                ? AppealCost(seat, motion.PatronageBondId.HasValue) : 0;
            int prior = seat.Influence + fee;
            if (prior > 3 || prior > 1 + cycles || Math.Abs(seat.Satisfaction) > cycles
                || (cycles == 0 && prior != 1))
            {
                throw new SimulationValidationException("Office standing could not have been earned.");
            }
            Source(seat.AppointmentCommandId, seat.AppointedOn, seat.AppointmentRevision);
        }

        CheckSeat(state.First, d.FirstOfficeId);
        CheckSeat(state.Second, d.SecondOfficeId);
        if (state.First is { } first && state.Second is { } second
            && (first.HolderId == second.HolderId || Math.Abs(first.AppointmentRevision - second.AppointmentRevision) < 2
                || (first.AppointmentRevision < second.AppointmentRevision
                    ? first.AppointedOn.CompareTo(second.AppointedOn) > 0
                    : second.AppointedOn.CompareTo(first.AppointedOn) > 0)))
        {
            throw new SimulationValidationException("Office tenures overlap or belong to one person.");
        }

        if (state.Nomination is { } nomination
            && (!IsOffice(d, nomination.OfficeId) || Occupant(state, nomination.OfficeId) is not null
                || !EligibleMember(d, nomination.CandidateId, nomination.NominationRevision - 1) || state.HeldBy(nomination.CandidateId) is not null
                || nomination.NominationRevision == 2
                || nomination.NominationRevision <= (state.Ruling?.DecisionRevision ?? 0)
                || nomination.NominationRevision <= (state.First?.AppointmentRevision ?? 0)
                || nomination.NominationRevision <= (state.Second?.AppointmentRevision ?? 0)
                || (nomination.NominationRevision != state.Revision
                    && (nomination.NominationRevision < 3 || state.Revision - nomination.NominationRevision != 1
                        || state.First is not null || state.Second is not null))))
        {
            throw new SimulationValidationException("Invalid pending appointment.");
        }

        if (state.Nomination is { } pending)
        {
            Source(pending.CommandId, pending.OfferedOn, pending.NominationRevision);
        }

        if (state.Ruling is { } ruling)
        {
            if (ruling.RulerId != Ruler(d, ruling.DecisionRevision - 1)
                || !EligibleMember(d, ruling.SponsorId, ruling.DecisionRevision - 1)
                || !EligibleMember(d, ruling.ReviewerId, ruling.DecisionRevision - 1) || ruling.SponsorId == ruling.ReviewerId
                || ruling.ReserveFloor < 0 || ruling.ReserveFloor > reserve
                || ruling.Advice is not (CouncilStage.Supported or CouncilStage.Appealed)
                || ruling.DecisionRevision < (ruling.Advice == CouncilStage.Appealed ? 8 : 7)
                || (ruling.ReserveFloor == 0 && ruling.DecisionRevision < 10)
                || (ruling.DecisionRevision == state.Revision && !MatchesLatestRuling(state, ruling)))
            {
                throw new SimulationValidationException("Invalid reserve ruling or insufficient current reserve.");
            }
            Source(ruling.DecisionCommandId, ruling.DecidedOn, ruling.DecisionRevision);
        }

        if (state.Proposal is { } motion)
        {
            int steps = motion.Stage switch
            {
                CouncilStage.Filed => 0,
                CouncilStage.Supported or CouncilStage.Opposed => 1,
                CouncilStage.Appealed => 2,
                _ => throw new SimulationValidationException("Invalid council stage."),
            };
            if (state.First is null || state.Second is null || motion.SponsorId == motion.ReviewerId
                || state.HeldBy(motion.SponsorId) is null || state.HeldBy(motion.ReviewerId) is null
                || motion.ReserveFloor < 0 || motion.ReserveFloor > governance.BudgetTotal(d.FactionId)
                || motion.ReserveFloor == (state.Ruling?.ReserveFloor ?? 0)
                || motion.FilingRevision <= Math.Max(state.First.AppointmentRevision, state.Second.AppointmentRevision)
                || motion.FilingRevision <= (state.Ruling?.DecisionRevision ?? 0)
                || state.Revision - motion.FilingRevision != steps
                || (motion.PatronageBondId is EntityId bond
                    && (motion.Stage != CouncilStage.Appealed || !InNamespace(bond, "patronage_bond:"))))
            {
                throw new SimulationValidationException("Invalid council motion or participants.");
            }
            Source(motion.FilingCommandId, motion.FiledOn, motion.FilingRevision);
            // An old patronage record can be folded. If retained, it must cover the appeal.
            if (validatePatronage && motion.PatronageBondId is EntityId patronageId
                && !CanExplainDiscount(patronageId, Ruler(d, state.Revision - 1), motion.SponsorId, date))
            {
                throw new SimulationValidationException("Retained patronage does not support this appeal.");
            }
        }
    }

    private static bool MatchesLatestRuling(CourtState state, ReserveRuling ruling)
    {
        if (state.HeldBy(ruling.SponsorId) is not { } sponsor || state.HeldBy(ruling.ReviewerId) is not { } reviewer)
        {
            return false;
        }
        bool supported = ruling.Advice == CouncilStage.Supported;
        long latestAppointment = Math.Max(sponsor.AppointmentRevision, reviewer.AppointmentRevision);
        if (state.Revision - latestAppointment < (supported ? 3 : 4)
            || sponsor.Influence < 1 || sponsor.Satisfaction < -1)
        {
            return false;
        }
        return supported
            ? reviewer.Influence >= 1 && reviewer.Satisfaction >= -1
            : reviewer.Influence <= 2 && reviewer.Satisfaction <= 1;
    }

    private bool CanExplainDiscount(EntityId bondId, EntityId patron, EntityId beneficiary, CampaignDate when)
    {
        if (careers.TryGetPatronageBond(bondId, out var bond))
        {
            return bond.PatronCharacterId == patron && bond.BeneficiaryCharacterId == beneficiary
                && bond.StartDate.CompareTo(when) <= 0
                && (bond.EndDate is null || bond.EndDate.Value.CompareTo(when) >= 0);
        }

        // Completed bonds are compacted for both participants after the career history limit.
        return careers.TryGetHistory(patron, out var giver) && giver.FoldedPatronageBondCount > 0
            && careers.TryGetHistory(beneficiary, out var receiver) && receiver.FoldedPatronageBondCount > 0;
    }

    internal void ValidateDiagnostics(SaveEnvelope envelope)
    {
        var orders = new Dictionary<EntityId, CampaignCommand>();
        foreach (var command in envelope.DiagnosticCommands)
        {
            if (command.Payload is not CourtDecisionCommandPayload request
                || command.Validation is { IsValid: false, Issues.Count: > 0 })
            {
                continue;
            }

            if (GetCourt(request.CourtId) is not { } state
                || command.Validation is not { IsValid: true, Issues.Count: 0 }
                || command.ContractVersion != ContractVersions.CampaignCommand || command.Phase != ResolutionPhase.Commands
                || !orders.TryAdd(CourtSystem.EventId(command.IssuedDate, command.CommandId), command))
            {
                throw new SimulationValidationException("Invalid court command diagnostics.");
            }
            ValidateRequest(state.Definition, command.IssuingActor, request, queued: true);
        }

        if (courts.Count == 0 && !envelope.DiagnosticEvents.Any(e => e.Payload is CourtDecidedEventPayload))
        {
            return;
        }

        foreach (var pending in envelope.Snapshot.PendingCommands)
        {
            if (orders.Remove(CourtSystem.EventId(pending.IssuedDate, pending.CommandId), out var order)
                && (pending.IssuingActor != order.IssuingActor || pending.Priority != order.Priority
                    || pending.Phase != order.Phase || !Equals(pending.Payload, order.Payload)))
            {
                throw new SimulationValidationException("Pending court order differs from its retained command.");
            }
        }

        // Budgets can change between council votes. Walk the same bounded tail as the
        // governance validator so an old decision is checked against its own reserve.
        var cursor = new Dictionary<EntityId, CourtState>(courts);
        var reserves = byFaction.Keys.ToDictionary(f => f, governance.GetReserve);
        HashSet<EntityId> seen = [];
        foreach (var item in envelope.DiagnosticEvents.Reverse())
        {
            orders.Remove(item.EventId, out var command);
            if (command is not null && (command.IssuedDate != item.ResolutionDate || item.CausalId != command.CommandId
                || item.Phase != command.Phase || command.Priority != item.Priority
                || item.Payload is not (CourtDecidedEventPayload or CommandCancelledEventPayload)))
            {
                throw new SimulationValidationException("Court event differs from its retained order.");
            }

            if (item.Payload is SubfactionDecidedEventPayload spending)
            {
                var parent = politics.GetSubfaction(spending.Request.SubfactionId)!.ParentFactionId;
                if (byFaction.TryGetValue(parent, out var court))
                {
                    // The subfaction validator already verified the two sides and their capacity.
                    long before = (spending.Before?.Treasury ?? 0) + (spending.RecipientBefore?.Treasury ?? 0);
                    long after = spending.Result.Treasury + (spending.RecipientResult?.Treasury ?? 0);
                    long priorReserve = reserves[parent] + (after - before);
                    if (priorReserve < (cursor[court].Ruling?.ReserveFloor ?? 0)
                        || priorReserve > governance.BudgetTotal(parent))
                    {
                        throw new SimulationValidationException("Retained allocation conflicts with the court ruling.");
                    }
                    reserves[parent] = priorReserve;
                }
                continue;
            }

            if (item.Payload is not CourtDecidedEventPayload payload) continue;
            if (payload.Request is null || payload.Before is null
                || !cursor.TryGetValue(payload.Request.CourtId, out var current) || current != payload.Result
                || payload.Before.Definition != current.Definition
                || item.ContractVersion != ContractVersions.CampaignEvent || item.Phase != ResolutionPhase.Commands
                || item.CausalId is not EntityId source || !seen.Add(item.EventId)
                || item.EventId != CourtSystem.EventId(item.ResolutionDate, source)
                || (command is not null && (command.IssuingActor != payload.IssuingCharacterId
                    || !Equals(command.Payload, payload.Request))))
            {
                throw new SimulationValidationException("Inconsistent court event or latest state.");
            }

            long reserve = reserves[current.Definition.FactionId];
            ValidateState(payload.Before, item.ResolutionDate, reserve);
            if (cursor.Values.Any(c => c.Definition.CourtId != current.Definition.CourtId
                    && RetainsSource(c, item.ResolutionDate, source))
                || RetainsSource(payload.Before, item.ResolutionDate, source)
                || Transition(payload.Before, payload.IssuingCharacterId, payload.Request, source,
                    item.ResolutionDate, reserve, historical: true) != current
                || item.AffectedIds is null || !item.AffectedIds.SequenceEqual(AffectedIds(payload)))
            {
                throw new SimulationValidationException("Court decision cannot be reproduced from its recorded terms.");
            }
            cursor[current.Definition.CourtId] = payload.Before;
        }

        if (orders.Values.Any(c => c.IssuedDate.CompareTo(envelope.Snapshot.Calendar.Date) >= 0
            || envelope.DiagnosticEvents.Count < CampaignSimulation.DiagnosticLimit))
        {
            throw new SimulationValidationException("Court order has neither pending nor resolved evidence.");
        }
    }
}
