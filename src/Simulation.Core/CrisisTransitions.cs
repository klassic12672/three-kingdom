using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisKind;
using static Simulation.Core.CrisisStatus;

namespace Simulation.Core;

public sealed partial class CrisisWorldState
{
    private static CrisisSupport Required(CrisisKind kind) =>
        CrisisSupport.Troops | CrisisSupport.Gate | CrisisSupport.Document | (kind switch
        {
            Rebellion => CrisisSupport.Treasury,
            Defection => CrisisSupport.Reception,
            _ => CrisisSupport.None,
        });

    private static CrisisSupport Commitment(CrisisAction action) => action switch
    {
        PledgeTroops => CrisisSupport.Troops,
        OpenGate => CrisisSupport.Gate,
        Attest => CrisisSupport.Document,
        CommitFunds => CrisisSupport.Treasury,
        Admit => CrisisSupport.Reception,
        _ => CrisisSupport.None,
    };

    private static CampaignDate Deadline(CampaignDate date)
    {
        try { return date.AddDays(CrisisSystem.PreparationDays); }
        catch (ArgumentOutOfRangeException) { throw new SimulationValidationException("The preparation period exceeds the calendar."); }
    }

    private CrisisResolvedEventPayload Reduce(CrisisDecision d)
    {
        ValidateDecision(d);
        var r = d.Request;
        if (r.Action == Organize)
        {
            var p = r.Plan!;
            var g = garrisons[p.ArmyId];
            var n = d.Opening!;
            ValidateNetwork(d, p, g, n);
            var state = new PoliticalCrisis(CrisisSystem.Version, r.CrisisId, p, g, n, 1, Preparing,
                p.Kind == Defection ? CrisisSupport.Troops : CrisisSupport.None, d.Date, Deadline(d.Date),
                null, null, null, null);
            return new(d, state, null);
        }

        var prior = GetCrisis(r.CrisisId);
        Require(prior is not null && prior.Revision == r.ExpectedRevision && open.ContainsKey(prior.CrisisId)
            && (prior.Pending && d.Date.CompareTo(prior.Deadline) <= 0 || prior.Status == Revolt
                || r.Action == Review && prior.Status is CourtSeized or LeaderlessRevolt),
            "The crisis is closed or the decision is stale.");
        var next = prior with { Revision = prior.Revision + 1 };
        if (d.ReviewReason == CrisisReason.OrganizerDied)
        {
            var leader = prior.Network.OrganizerId;
            Require(Dead(leader) && (!succession.TryGetResolutionForSubject(leader, out var death)
                || death.ResolutionDate == d.Date), "A political vacancy requires the organizer's death.");
            if (prior.Status == CourtSeized)
            {
                var faction = prior.Garrison.FactionId;
                Require(GetCourtExecutive(faction) == leader && d.ReversionRevision >= executives[faction][^1].Revision,
                    "The deceased organizer did not hold the executive mandate.");
                return Outcome(d, next with { Status = ExecutiveVacated, Reason = d.ReviewReason }, 0, 0);
            }
            Require(prior.Status == Revolt && seats[prior.Garrison.StopId].ControllerId == prior.NewControllerId,
                "The rebellion must still hold the seat.");
            return Outcome(d, next with { Status = LeaderlessRevolt, Reason = d.ReviewReason }, 0, 0);
        }
        Require(prior.Status != CourtSeized, "A court seizure cannot be reopened.");
        if (prior.Status is Revolt or LeaderlessRevolt)
        {
            if (r.Action == Review)
            {
                Require(d.ReviewReason == CrisisReason.SeatLost && seats[prior.Garrison.StopId].ControllerId != prior.NewControllerId,
                    "A rebellion still holds its seat.");
                return Outcome(d, next with { Status = Suppressed, Reason = CrisisReason.SeatLost }, -2, -1);
            }
            Require(r.Action == Recognize && d.ActorId == GetCourtExecutive(prior.Plan.ForeignFactionId!.Value)
                && seats[prior.Garrison.StopId].ControllerId == prior.NewControllerId,
                "Only the outside executive can recognize a rebellion that holds its seat.");
            var id = StableId.Hash("recognition", "provincial_recognition.v1", r.CrisisId.Value, d.CommandId.Value);
            var decision = new ProvincialRecognition(CrisisSystem.Version, id, prior.Network.RegionId, prior.Garrison.StopId,
                prior.NewControllerId!.Value, prior.Plan.ForeignFactionId!.Value, d.ActorId, d.Date);
            return Outcome(d, next with { Status = Independent, Recognition = decision }, 1, 2);
        }
        if (r.Action == Review)
        {
            Require(d.ReviewReason != CrisisReason.Expired || prior.Deadline == d.Date, "Premature expiration.");
            Require(d.ReviewReason != CrisisReason.TreasuryLost || prior.Plan.Kind == Rebellion, "No treasury mandate was required.");
            return new(d, next with { Status = Cancelled, Reason = d.ReviewReason }, null);
        }
        if (r.Action == Withdraw || r.Action == Refuse)
            return new(d, next with { Status = Abandoned,
                Reason = r.Action == Withdraw ? CrisisReason.Withdrawn : CrisisReason.Refused }, null);
        if (r.Action == Denounce)
            return Outcome(d, next with { Status = Exposed, Reason = CrisisReason.Denounced }, -2, -1);
        if (r.Action == Launch)
        {
            Require(prior.Status == Ready && prior.Support == Required(prior.Plan.Kind)
                && prior.DocumentId.HasValue, "A launch requires every independent commitment.");
            return ResolveContest(next, d);
        }

        var support = Commitment(r.Action);
        Require(support != CrisisSupport.None && (Required(prior.Plan.Kind) & support) != 0
            && (prior.Support & support) == 0, "Unexpected or duplicate support.");
        var document = r.Action == Attest ? StableId.Hash("document", "crisis_attestation.v1", r.CrisisId.Value,
            prior.Network.Witness.AppointmentCommandId.Value, d.CommandId.Value) : prior.DocumentId;
        var combined = prior.Support | support;
        return new(d, next with
        {
            DocumentId = document,
            Support = combined,
            Status = combined == Required(prior.Plan.Kind) ? Ready : Preparing,
        }, null);
    }

    // Resolve against the forces present today. More local acceptance strengthens the incumbent.
    private CrisisResolvedEventPayload ResolveContest(PoliticalCrisis c, CrisisDecision d)
    {
        var e = d.Contest!;
        var g = c.Garrison;
        Require(e.Troops > 0 && e.Supply > 0 && e.DailyDemand >= 0 && e.Supply / 3 >= e.DailyDemand
            && e.LocalAcceptance is >= 0 and <= 1_000 && e.Opposition >= 0 && e.WitnessTrust is >= 0 and <= 100
            && e.CourtRevision >= c.Network.CourtRevision
            && (e.ImperialClaimId is null) == (e.Appointment is null)
            && GetCourtExecutive(g.FactionId) == c.Network.IncumbentId
            && allegiance[g.CommanderId] == g.FactionId && !seats.ContainsKey(g.StopId)
            && (c.Plan.SubfactionId is not EntityId bloc || !IsSeparated(bloc)), "Invalid contest evidence or authority.");

        int standingBonus = Math.Clamp(GetPrestige(c.Network.OrganizerId) + GetLegitimacy(c.Network.OrganizerId), -10, 10);
        int support = Math.Min(150, e.Troops / 20) + e.WitnessTrust / 5 + standingBonus
            + (e.ImperialClaimId.HasValue ? 20 : 0);
        int resistance = 40 + e.LocalAcceptance / 10 + (int)Math.Min(150, e.Opposition / 20);
        if (support <= resistance)
            return Outcome(d, c with { Status = Failed, Reason = CrisisReason.Outmatched }, -2, -1, support, resistance);

        if (c.Plan.Kind == Coup) return Outcome(d, c with { Status = CourtSeized }, 2, 1, support, resistance);
        bool rebellion = c.Plan.Kind == Rebellion;
        var destination = rebellion ? CrisisSystem.RebelFactionId(c.CrisisId) : c.Plan.ForeignFactionId!.Value;
        Require(!rebellion || politics.GetFaction(destination) is null, "The breakaway identity is already registered.");
        return Outcome(d, c with { Status = rebellion ? Revolt : Defected, NewControllerId = destination },
            1, -1, support, resistance);
    }

    private static CrisisResolvedEventPayload Outcome(CrisisDecision d, PoliticalCrisis c, int prestige, int legitimacy,
        int? support = null, int? resistance = null) =>
        new(d, c, new(StableId.Hash("memory", "political_aftermath.v1", c.CrisisId.Value, d.CommandId.Value),
            c.Network.OrganizerId, c.Status, prestige, legitimacy, support, resistance));

    private void Commit(CrisisResolvedEventPayload outcome)
    {
        var d = outcome.Decision;
        var c = outcome.Result;
        var g = c.Garrison;
        var id = CrisisSystem.EventId(d.Date, d.CommandId);
        sources.Add(d.CommandId);
        events.Add(id, outcome);
        decisions.Add(outcome);
        cases[c.CrisisId] = c;
        if (c.Status == CourtSeized)
        {
            var preceding = open.Values.FirstOrDefault(x => x.Status == CourtSeized && x.Garrison.FactionId == g.FactionId);
            if (preceding is not null) open.Remove(preceding.CrisisId);
        }
        if (c.Pending || c.Status is Revolt or LeaderlessRevolt or CourtSeized) open[c.CrisisId] = c;
        else open.Remove(c.CrisisId);

        if (outcome.Aftermath is not { } effect) return;
        consequences[c.CrisisId] = effect;
        var actor = c.Network.OrganizerId;
        standing[actor] = (GetPrestige(actor) + effect.PrestigeChange, GetLegitimacy(actor) + effect.LegitimacyChange);
        if (c.Status == CourtSeized)
        {
            if (!executives.TryGetValue(g.FactionId, out var timeline)) executives.Add(g.FactionId, timeline = []);
            timeline.Add((d.Contest!.CourtRevision, actor));
        }
        if (c.Status == ExecutiveVacated)
            executives[g.FactionId].Add((d.ReversionRevision!.Value, politics.GetFaction(g.FactionId)!.LeaderCharacterId));
        if (c.Status is Defected or Revolt)
        {
            allegiance[g.CommanderId] = c.NewControllerId!.Value;
            seats[g.StopId] = new(g.StopId, id, d.Date, ResolutionPhase.Commands, d.Priority,
                g.FactionId, c.NewControllerId);
        }
        if (c.Status == Revolt) separated.Add(c.Plan.SubfactionId!.Value);
        if (c.Status == Suppressed) separated.Remove(c.Plan.SubfactionId!.Value);
        if (c.Status is Defected or Independent)
        {
            var supporter = c.Plan.ForeignFactionId!.Value;
            grievances[(g.FactionId, supporter)] = GetGrievances(g.FactionId, supporter) + 1;
        }
    }

    internal static EntityId[] AffectedIds(CrisisResolvedEventPayload outcome)
    {
        var c = outcome.Result;
        var g = c.Garrison;
        var n = c.Network;
        HashSet<EntityId> ids = [c.CrisisId, g.FactionId, g.StopId, g.ArmyId, g.CommanderId, n.RegionId, n.CourtId,
            n.Witness.HolderId, n.Witness.OfficeId, n.GatekeeperId, n.IncumbentId, n.OrganizerId, outcome.Decision.ActorId];
        foreach (var id in new EntityId?[] { n.StewardId, n.ForeignRulerId, c.Plan.SubfactionId, c.Plan.ForeignFactionId,
            c.DocumentId, c.NewControllerId, c.Recognition?.RecognitionId, outcome.Aftermath?.MemoryId,
            outcome.Decision.Contest?.ImperialClaimId })
            if (id is EntityId value) ids.Add(value);
        return ids.Order().ToArray();
    }

    internal void Apply(CampaignEvent item, CrisisResolvedEventPayload payload, CourtWorldState courts, ImperialWorldState imperial)
    {
        VerifyEnvelope(item, payload);
        var d = payload.Decision;
        var order = CampaignCommand.Create(d.CommandId, d.ActorId, d.Date, d.Request, item.Phase, d.Priority);
        var expected = Plan(order, d.Request, courts, imperial);
        Require(expected == payload && item.AffectedIds.SequenceEqual(AffectedIds(expected)),
            "The political crisis event differs from the live decision.");
        if (expected.Result.Status is Defected or Revolt)
            geography.TransferGarrison(expected.Result.Garrison, expected.Result.NewControllerId!.Value);
        Commit(expected);
    }
}
