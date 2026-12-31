namespace Simulation.Core;

public sealed partial class ProgressionWorldState
{
    private static WarMoment At(ResearchAdvancedEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, ProgressionSystem.EventId(p.Date, p.CommandId));

    private void ValidateShape(CampaignCommand command, StudyCommandPayload r)
    {
        Require(command.ContractVersion == ContractVersions.CampaignCommand && command.CommandId.IsValid
            && command.IssuingActor.IsValid && command.IssuedDate.IsValid && command.Phase == ResolutionPhase.Commands
            && opening.Started is { } start && command.IssuedDate.CompareTo(start.Date) >= 0
            && !command.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !command.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && !command.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal)
            && !command.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal)
            && !command.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
            && branches.ContainsKey(r.OwnerId) && r.NodeId.IsValid && r.ExpectedRevision >= 0,
            "Invalid research order.");
    }

    internal ResearchAdvancedEventPayload Plan(CampaignCommand command, StudyCommandPayload request) =>
        Reduce(command, request, false);

    internal void ValidatePending(CampaignCommand command, StudyCommandPayload request)
    {
        Require(command.Validation is { IsValid: true, Issues.Count: 0 }, "Unvalidated research order.");
        _ = Plan(command, request);
    }

    private ResearchAdvancedEventPayload Reduce(CampaignCommand command, StudyCommandPayload r, bool historical)
    {
        ValidateShape(command, r);
        var date = command.IssuedDate;
        var start = opening.Started!.Value;
        long days = date.DaysSince(start.Date);
        long turn = start.TurnIndex + days / 7 * 2 + (days % 7 >= start.DaysInCurrentTurn ? 1 : 0);
        WarMoment? point = historical
            ? new(date, command.Phase, command.Priority, ProgressionSystem.EventId(date, command.CommandId)) : null;
        Require((historical ? turn < world.Calendar.TurnIndex : turn == world.Calendar.TurnIndex)
            && !sources.Contains(command.CommandId) && CanDirect(r.OwnerId, command.IssuingActor, date, point),
            "A study session needs a current director and an unused order in the requested turn.");
        var state = Evaluate(branches[r.OwnerId], date.Year, point);
        Require(state.Revision == r.ExpectedRevision && state.LastStudyTurn != turn,
            "A different session has already used this research opportunity.");
        var status = state.Nodes.FirstOrDefault(s => s.Node.NodeId == r.NodeId);
        Require(status is { Completed: false, Block: ResearchBlock.None }, "Research is unavailable.");
        int sessions = status.Sessions + 1;
        bool completed = sessions == status.Node.SessionsRequired;
        return new(ProgressionSystem.Version, command.CommandId, command.IssuingActor, date, command.Priority,
            turn, r, state.Revision + 1, sessions, completed, completed ? status.Node.Unlocks : []);
    }

    internal static EntityId[] AffectedIds(ResearchAdvancedEventPayload p) =>
        p.Unlocked.Select(u => u.Id).Append(p.ActorId).Append(p.Request.OwnerId).Append(p.Request.NodeId)
            .Distinct().Order().ToArray();

    private static bool Same(ResearchAdvancedEventPayload? expected, ResearchAdvancedEventPayload actual) =>
        expected is not null && actual.Unlocked is not null && expected.Unlocked.SequenceEqual(actual.Unlocked)
        && expected == actual with { Unlocked = expected.Unlocked };

    private void Record(ResearchAdvancedEventPayload p, bool historical)
    {
        var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, priority: p.Priority);
        var expected = Reduce(command, p.Request, historical);
        Require(Same(expected, p), "Research outcome differs from the authorized session.");
        // Retain the graph's immutable grants, never the caller's event array.
        branches[p.Request.OwnerId].Record(expected);
        sources.Add(p.CommandId);
        decisions.Add(expected);
        // Study can predate the first fiscal close. Without a designated
        // institution an earned permit stays effective from the next turn.
        if (historical && expected.Completed && branches[p.Request.OwnerId].Owner.LocalityId is null)
        {
            foreach (var grant in expected.Unlocked)
            {
                FacilityKind? kind = grant.Id == ProgressionSystem.IrrigationPermit ? FacilityKind.Irrigation
                    : grant.Id == ProgressionSystem.MarketPermit ? FacilityKind.MarketHall : null;
                if (kind.HasValue && permits.TryGetValue((p.Request.OwnerId, kind.Value), out var history))
                    history.Add((p.TurnIndex + 1, true));
            }
        }
    }

    private static void VerifyEnvelope(CampaignEvent item, ResearchAdvancedEventPayload p)
    {
        Require(p is { ContractVersion: ProgressionSystem.Version, Request: not null, CommandId.IsValid: true,
                Date.IsValid: true, Unlocked: not null } && p.Unlocked.All(c => c is not null)
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Invalid research result identity.");
    }

    internal void Apply(CampaignEvent item, ResearchAdvancedEventPayload p)
    {
        VerifyEnvelope(item, p);
        Record(p, false);
    }
}
