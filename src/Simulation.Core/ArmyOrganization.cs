using System.Security.Cryptography;
using System.Text.Json;
using static Simulation.Core.ArmyOrganizationAction;

namespace Simulation.Core;

public sealed partial class ArmyWorldState
{
    private static WarMoment At(CampaignCommand order) =>
        new(order.IssuedDate, order.Phase, order.Priority, ArmySystem.EventId(order.IssuedDate, order.CommandId));

    private static WarMoment At(ArmyReorganizedEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, ArmySystem.EventId(p.Date, p.CommandId));

    private void ValidateShape(CampaignCommand order, ArmyOrganizationCommandPayload r)
    {
        Require(order is { CommandId.IsValid: true, IssuingActor.IsValid: true, IssuedDate.IsValid: true,
                Phase: ResolutionPhase.Commands, ContractVersion: ContractVersions.CampaignCommand }
            && !order.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal)
            && !order.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal)
            && started is { } start && order.IssuedDate.CompareTo(start.Date) >= 0
            && r is { FactionId.IsValid: true, ExpectedRevision: >= 0 and < long.MaxValue }
            && armies.ContainsKey(r.ArmyId) && Enum.IsDefined(r.Action)
            && Is(r.FromContingentId, "contingent:") && Is(r.ToContingentId, "contingent:")
            && r.FromContingentId != r.ToContingentId && Is(r.UnitId, "unit:")
            && (r.ExchangeUnitId is { } other ? r.Action == Exchange && Is(other, "unit:") && other != r.UnitId
                : r.Action == Transfer), "Invalid army organization order.");
    }

    // Transfer and exchange are reversible. Units and their equipment travel
    // together. Never pass through a state where a seventh slot is needed.
    private static ArmyState Assign(ArmyState army, ArmyOrganizationCommandPayload r, bool undo = false)
    {
        var sourceId = undo ? r.ToContingentId : r.FromContingentId;
        var targetId = undo ? r.FromContingentId : r.ToContingentId;
        var from = army.Contingents.SingleOrDefault(c => c.ContingentId == sourceId);
        var to = army.Contingents.SingleOrDefault(c => c.ContingentId == targetId);
        Require(from is not null && to is not null && from.OwnerId == to.OwnerId,
            "A unit must stay in its army and under the same owner.");
        var outgoing = from.Units.SingleOrDefault(u => u.UnitId == r.UnitId);
        var incoming = to.Units.SingleOrDefault(u => u.UnitId == r.ExchangeUnitId);
        Require(outgoing is not null && (r.Action == Exchange
            ? incoming is not null : from.Units.Count > 1 && to.Units.Count < ArmySystem.UnitsPerGeneral),
            "Invalid assignment or contingent capacity.");

        static ContingentState Replace(ContingentState wing, UnitState? remove, UnitState? add)
        {
            var retained = wing.Units.Where(u => u.UnitId != remove?.UnitId);
            if (add is not null) retained = retained.Append(add);
            return wing with { Units = Array.AsReadOnly(retained.OrderBy(u => u.UnitId).ToArray()) };
        }

        return army with
        {
            Revision = undo ? r.ExpectedRevision : r.ExpectedRevision + 1,
            Contingents = Array.AsReadOnly(army.Contingents.Select(c => c.ContingentId == sourceId
                ? Replace(c, outgoing, incoming) : c.ContingentId == targetId
                    ? Replace(c, incoming, outgoing) : c).ToArray()),
        };
    }

    internal void ValidatePending(CampaignCommand order, ArmyOrganizationCommandPayload request)
    {
        Require(order.Validation is { IsValid: true, Issues.Count: 0 }, "Unvalidated army order.");
        _ = Plan(order, request);
    }

    internal ArmyReorganizedEventPayload Plan(CampaignCommand order, ArmyOrganizationCommandPayload request) =>
        Reduce(order, request, false, out _);

    private ArmyReorganizedEventPayload Reduce(CampaignCommand order, ArmyOrganizationCommandPayload request,
        bool historical, out ArmyState next)
    {
        ValidateShape(order, request);
        long days = order.IssuedDate.DaysSince(world.Calendar.Date);
        Require((historical ? days < 0 : days >= 0 && days < world.Calendar.DaysInCurrentTurn)
            && !sources.Contains(order.CommandId), "Wrong campaign period or reused order.");
        var army = armies[request.ArmyId];
        var point = At(order);
        var actor = order.IssuingActor;
        var flag = world.Crises.FlagAt(army.ArmyId, point);
        Require(army.Revision == request.ExpectedRevision && request.FactionId == flag
            && (actor == army.CommanderId || actor == world.Crises.WarExecutive(request.FactionId, point))
            && Available(actor, point) && Available(army.CommanderId, point)
            && !world.Wars.CommittedAt(army.ArmyId, point), "No current authority over this uncommitted army.");
        next = Assign(army, request);
        var from = army.Contingents.Single(c => c.ContingentId == request.FromContingentId);
        var to = army.Contingents.Single(c => c.ContingentId == request.ToContingentId);
        Require(!world.Training.HasTrainingOrder(from.GeneralId) && !world.Training.HasTrainingOrder(to.GeneralId),
            "A training batch reserves the receiving command.");
        Require(Available(from.GeneralId, point) && Available(to.GeneralId, point),
            "Both generals must be available for reassignment.");
        var seal = new { order.CommandId, Actor = actor, order.IssuedDate, order.Priority, Request = request, Roster = next };
        // Preserve the original assignment bytes before a profile starts.
        var limits = world.Recruitment.CheckAssignment(army, next, order.IssuedDate);
        object evidence = limits is null ? seal : new { Assignment = seal, Limits = limits };
        string checksum = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(evidence, CanonicalJson.Options)));
        return new(ArmySystem.Version, order.CommandId, actor, order.IssuedDate, order.Priority, request,
            next.Revision, from.GeneralId, to.GeneralId, checksum);
    }

    internal static EntityId[] AffectedIds(ArmyReorganizedEventPayload p) =>
        new EntityId?[] { p.ActorId, p.Request.FactionId, p.Request.ArmyId, p.FromGeneralId, p.ToGeneralId,
            p.Request.FromContingentId, p.Request.ToContingentId, p.Request.UnitId, p.Request.ExchangeUnitId }
            .OfType<EntityId>().Distinct().Order().ToArray();

    private static void VerifyEnvelope(CampaignEvent item, ArmyReorganizedEventPayload p)
    {
        Require(p is { ContractVersion: ArmySystem.Version, Request: not null, CommandId.IsValid: true, Date.IsValid: true }
            && item.ContractVersion == ContractVersions.CampaignEvent && item.CausalId == p.CommandId
            && At(p) == new WarMoment(item.ResolutionDate, item.Phase, item.Priority, item.EventId)
            && item.AffectedIds is not null && item.AffectedIds.SequenceEqual(AffectedIds(p)),
            "Invalid army organization result identity.");
    }

    private static CampaignCommand Order(ArmyReorganizedEventPayload p) =>
        CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, priority: p.Priority);

    private void Record(ArmyReorganizedEventPayload p, bool historical)
    {
        Require(Reduce(Order(p), p.Request, historical, out var result) == p,
            "Army organization differs from its authorized order.");
        armies[result.ArmyId] = result;
        decisions.Add(p);
        sources.Add(p.CommandId);
    }

    internal void Apply(CampaignEvent item, ArmyReorganizedEventPayload p)
    {
        VerifyEnvelope(item, p);
        Record(p, false);
    }
}
