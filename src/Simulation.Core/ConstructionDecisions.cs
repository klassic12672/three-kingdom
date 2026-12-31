using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;

namespace Simulation.Core;

public sealed partial class ConstructionWorldState
{
    private static WarMoment At(ConstructionDecidedEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, ConstructionSystem.EventId(p.Date, p.CommandId));

    private void ValidateShape(CampaignCommand order, ConstructionCommandPayload r)
    {
        Require(order.CommandId.IsValid && order.IssuingActor.IsValid && order.IssuedDate.IsValid
            && !order.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
            && order.Phase == ResolutionPhase.Commands && opening.Started is { } start
            && order.IssuedDate.CompareTo(start.Date) >= 0 && r.FactionId.IsValid && sites.ContainsKey(r.LocalityId)
            && Enum.IsDefined(r.Action) && r.ExpectedRevision >= 0
            && (r.Action is Build or Repair) == r.Kind.HasValue && (r.Action == Cancel) == r.ProjectId.HasValue
            && r.ProjectId is not { IsValid: false } && (r.Kind is not FacilityKind kind || Enum.IsDefined(kind)),
            "Invalid public works order.");
    }

    private static void CheckStage(ConstructionCommandPayload r, EconomySite economy,
        PopulationSeat seat, LocalConstruction state)
    {
        Require(Controlled(seat) && seat.ControllerId == r.FactionId && state.Revision == r.ExpectedRevision,
            "The site has changed or cannot be governed.");
        switch (r.Action)
        {
            case Authorize:
            case Suspend:
                Require(state.Authorized != (r.Action == Authorize), "The public works policy is unchanged.");
                return;
            case Cancel:
                Require(state.Queue.Any(q => q.ProjectId == r.ProjectId), "No such outstanding project.");
                return;
        }

        var kind = r.Kind!.Value;
        Require(state.Authorized && Supported(economy, kind) && !state.Queue.Any(q => q.Kind == kind),
            "Construction is unavailable at this site.");
        var building = state.Facilities.FirstOrDefault(f => f.Kind == kind);
        Require(r.Action == Repair ? building is { Damaged: true } : building is null,
            "The facility is already built or does not need repairs.");
        Require(kind == CountyOffice || state.Facilities.Any(f => f.Kind == CountyOffice)
            || state.Queue.Any(q => q.Kind == CountyOffice), "Build or schedule the county office first.");
    }

    internal void ValidatePending(CampaignCommand order, ConstructionCommandPayload r)
    {
        ValidateShape(order, r);
        var site = sites[r.LocalityId];
        Require(!sources.Contains(order.CommandId) && order.Validation is { IsValid: true, Issues.Count: 0 }
            && order.IssuedDate.CompareTo(world.Calendar.Date) >= 0 && r.ExpectedRevision <= site.State.Revision,
            "Invalid pending construction order.");
        var (seat, state, through) = r.ExpectedRevision == site.State.Revision
            ? (site.Seat, site.State, world.Calendar.Date) : site.Previous[(int)r.ExpectedRevision];
        CheckStage(r, site.Economy, seat, state);

        // A future order may be stale, but it must have been issuable at an
        // actual turn boundary during that revision, even across a coup.
        CampaignDate? after = r.ExpectedRevision == 0 ? null : site.Previous[(int)r.ExpectedRevision - 1].Through;
        Require(world.Characters.TryGetCharacterProfile(order.IssuingActor, out var person),
            "The pending order requires a known executive.");
        for (var clock = opening.Started!.Value; clock.Date.CompareTo(through) <= 0; clock = clock.NextTurn())
        {
            if (!after.HasValue || clock.Date.CompareTo(after.Value) > 0)
            {
                var at = new WarMoment(clock.Date, ResolutionPhase.StartOfDay, int.MinValue, default);
                if (world.Crises.WarExecutive(r.FactionId, at) == order.IssuingActor
                    && authority.AvailableAt(person, at)
                    && (r.Action != Build || world.Progression.CouldOrderBuild(r.FactionId, r.Kind!.Value, clock))) return;
            }
            if (clock == world.Calendar) break;
        }
        throw new SimulationValidationException("No executive mandate during the requested construction revision.");
    }

    internal ConstructionDecidedEventPayload Plan(CampaignCommand command, ConstructionCommandPayload request) =>
        Reduce(command, request, false);

    private ConstructionDecidedEventPayload Reduce(CampaignCommand command, ConstructionCommandPayload r, bool historical)
    {
        ValidateShape(command, r);
        var site = sites[r.LocalityId];
        var actor = command.IssuingActor;
        var date = command.IssuedDate;
        var point = new WarMoment(date, command.Phase, command.Priority, ConstructionSystem.EventId(date, command.CommandId));
        Require(!sources.Contains(command.CommandId) && world.Crises.WarExecutive(r.FactionId, historical ? point : null) == actor
            && world.Characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0
            && (historical ? authority.AvailableAt(person, point) : AuthorityHistory.Available(person.Condition)),
            "No current authority for this order.");
        CheckStage(r, site.Economy, site.Seat, site.State);
        Require(r.Action != Build || world.Progression.PermitsBuild(r.FactionId, r.Kind!.Value, point),
            "The faction lacks an active building permit.");
        EntityId? projectId = r.Action is Build or Repair
            ? ConstructionSystem.ProjectId(r.LocalityId, command.CommandId) : r.ProjectId;
        return new(ConstructionSystem.Version, command.CommandId, actor, date, command.Priority, r,
            site.State.Revision + 1, projectId);
    }

    private void Record(ConstructionDecidedEventPayload decision)
    {
        var r = decision.Request;
        var site = sites[r.LocalityId];
        var state = site.State with { Revision = decision.Revision };
        if (r.Action is Authorize or Suspend)
        {
            state = state with { Authorized = r.Action == Authorize };
        }
        else if (r.Action == Cancel)
        {
            state = state with { Queue = Freeze(state.Queue.Where(q => q.ProjectId != r.ProjectId)) };
        }
        else
        {
            var kind = r.Kind!.Value;
            bool repair = r.Action == Repair;
            var project = new ConstructionProject(decision.ProjectId!.Value, kind, repair,
                ConstructionSystem.RequiredWork(kind, repair), 0);
            // A cancelled prerequisite can be rebuilt ahead of its waiting
            // dependents. Maintain submission order within each priority class.
            static int Priority(ConstructionProject p) => p.Kind == CountyOffice ? 0 : p.Repair ? 1 : 2;
            state = state with { Queue = Freeze(state.Queue.Append(project).OrderBy(Priority)) };
        }
        site.Replace(state, decision.Date);
        decisions.Add(decision);
        sources.Add(decision.CommandId);
    }

    internal static EntityId[] AffectedIds(ConstructionDecidedEventPayload p) =>
        new EntityId?[] { p.ActorId, p.Request.FactionId, p.Request.LocalityId, p.ProjectId }
            .OfType<EntityId>().Distinct().Order().ToArray();

    internal void Apply(CampaignEvent item, ConstructionDecidedEventPayload p)
    {
        VerifyEnvelope(item, p);
        var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, item.Phase, p.Priority);
        Require(Plan(command, p.Request) == p, "Public works outcome differs from the authorized order.");
        Record(p);
    }
}
