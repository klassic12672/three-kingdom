using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisKind;
using static Simulation.Core.CrisisStatus;

namespace Simulation.Core;

public sealed partial class CrisisWorldState
{
    private const string Unavailable = "There is no political decision available to this character.";

    private static bool SameOffice(OfficeTenure? current, OfficeTenure prior) =>
        current?.HolderId == prior.HolderId && current.OfficeId == prior.OfficeId
        && current.AppointmentRevision == prior.AppointmentRevision
        && current.AppointmentCommandId == prior.AppointmentCommandId && current.AppointedOn == prior.AppointedOn;

    private void ValidateRequest(EntityId source, EntityId actor, CampaignDate date, CrisisCommandPayload r)
    {
        Require(source.IsValid && actor.IsValid && date.IsValid && Enum.IsDefined(r.Action)
            && r.CrisisId.IsValid && r.CrisisId.Value.StartsWith("crisis:", StringComparison.Ordinal)
            && (r.Action == Organize ? r.ExpectedRevision == 0 && r.Plan is not null
                : r.ExpectedRevision is > 0 and < long.MaxValue && r.Plan is null),
            "Malformed political crisis order.");
        if (r.Action == Review)
        {
            Require(actor == CrisisSystem.ReviewActor && source == CrisisSystem.ReviewId(date, r.CrisisId),
                "Invalid political review source.");
            return;
        }
        Require(!source.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal), Unavailable);
        if (r.Plan is { } plan)
        {
            Require(plan.ContractVersion == CrisisSystem.Version && Enum.IsDefined(plan.Kind)
                && r.CrisisId == CrisisSystem.CrisisId(actor, source) && garrisons.TryGetValue(plan.ArmyId, out _)
                && (plan.Kind == Defection) == (plan.SubfactionId is null)
                && (plan.Kind == Coup) == (plan.ForeignFactionId is null), "Invalid plot terms or source.");
            var g = garrisons[plan.ArmyId];
            Require(politics.RecordedMembership(plan.WitnessId)?.FactionId == g.FactionId
                && (plan.ForeignFactionId is not EntityId target
                    || (target != g.FactionId && politics.GetFaction(target) is not null)), "Invalid witness or receiving faction.");
            if (plan.Kind == Defection) Require(actor == g.CommanderId, Unavailable);
            else
            {
                var bloc = politics.GetSubfaction(plan.SubfactionId!.Value);
                Require(bloc?.LeaderCharacterId == actor && bloc.ParentFactionId == g.FactionId, Unavailable);
            }
            return;
        }
        var c = GetCrisis(r.CrisisId);
        Require(c is not null, Unavailable);
        bool authorized = r.Action switch
        {
            Launch or Withdraw => c.Network.OrganizerId == actor,
            PledgeTroops => c.Plan.Kind != Defection && c.Garrison.CommanderId == actor,
            OpenGate => c.Network.GatekeeperId == actor,
            Attest => c.Plan.WitnessId == actor,
            CommitFunds => c.Plan.Kind == Rebellion && c.Network.StewardId == actor,
            Admit => c.Plan.Kind == Defection && c.Network.ForeignRulerId == actor,
            Recognize => c.Plan.Kind == Rebellion && c.Public
                && politics.RecordedMembership(actor)?.FactionId == c.Plan.ForeignFactionId,
            Refuse or Denounce => Participant(c, actor) && c.Network.OrganizerId != actor,
            _ => false,
        };
        Require(authorized, Unavailable);
    }

    private void CheckLife(EntityId id, CampaignDate date)
    {
        Require(characters.TryGetCharacterProfile(id, out var person) && person.BirthDate.CompareTo(date) <= 0
            && (person.Condition.VitalStatus == CharacterVitalStatus.Alive
                || !succession.TryGetResolutionForSubject(id, out var resolution) || resolution.ResolutionDate.CompareTo(date) >= 0),
            "A political decision is outside the recorded lifetime.");
    }

    private void ValidateNetwork(CrisisDecision d, CrisisPlan plan, GarrisonMandate g, CrisisNetwork n)
    {
        Require(n.Witness is { ContractVersion: CourtSystem.Version } && n.OrganizerId == d.ActorId
            && n.IncumbentId == GetCourtExecutive(g.FactionId) && n.RegionId == Region(g.StopId)
            && n.Witness.HolderId == plan.WitnessId && n.Witness.AppointmentRevision >= 2
            && n.Witness.AppointmentRevision <= n.CourtRevision && n.Witness.AppointmentCommandId.IsValid
            && n.Witness.AppointedOn.IsValid && n.Witness.AppointedOn.CompareTo(d.Date) <= 0
            && n.Witness.Influence is >= 0 and <= 3 && n.Witness.Satisfaction is >= -2 and <= 2
            && (plan.ForeignFactionId is EntityId foreign
                ? n.ForeignRulerId == GetCourtExecutive(foreign) : n.ForeignRulerId is null)
            && (plan.SubfactionId is not EntityId bloc || !IsSeparated(bloc))
            && !cases.ContainsKey(d.Request.CrisisId) && !seats.ContainsKey(g.StopId)
            && !open.Values.Any(c => c.Pending && c.Network.OrganizerId == d.ActorId),
            "Invalid or overlapping conspiracy mandate.");
        if (plan.Kind == Rebellion)
        {
            var blocId = plan.SubfactionId!.Value;
            var row = governance.GetMandate(blocId);
            Require(n.StewardId is EntityId steward && politics.RecordedMembership(steward)?.SubfactionId == blocId
                && n.MandateRevision is >= 3 && row is not null && row.Revision >= n.MandateRevision
                && (row.Revision != n.MandateRevision || (row.StewardId == steward && row.StewardConfirmed
                    && row.Motion is null && row.Treasury >= CrisisSystem.MinimumTreasury)),
                "Insufficient evidence for a rebellion treasury.");
        }
        else Require(n is { StewardId: null, MandateRevision: null }, "Unexpected treasury mandate.");

        List<EntityId> roles = [n.IncumbentId, n.OrganizerId, n.GatekeeperId, plan.WitnessId];
        if (plan.Kind != Defection) roles.Add(g.CommanderId);
        if (n.StewardId is EntityId paymaster) roles.Add(paymaster);
        Require(roles.Distinct().Count() == roles.Count
            && roles.All(id => politics.RecordedMembership(id)?.FactionId == g.FactionId),
            "The plot needs independent participants holding the appropriate mandates.");
        foreach (var id in roles) CheckLife(id, d.Date);
        if (n.ForeignRulerId is EntityId ruler) CheckLife(ruler, d.Date);
    }

    private void ValidateDecision(CrisisDecision d)
    {
        var r = d.Request;
        ValidateRequest(d.CommandId, d.ActorId, d.Date, r);
        Require(d.ContractVersion == CrisisSystem.Version && !sources.Contains(d.CommandId)
            && (r.Action == Organize) == (d.Opening is not null)
            && (r.Action == Launch) == (d.Contest is not null)
            && (d.ReversionRevision.HasValue == (r.Action == Review && GetCrisis(r.CrisisId)?.Status == CourtSeized))
            && (r.Action == Review ? d.Priority == 0 && d.ReviewReason is (>= CrisisReason.Expired and <= CrisisReason.SeatLost)
                or CrisisReason.OrganizerDied
                : d.ReviewReason is null), "Missing or unrelated crisis evidence.");
        if (decisions.Count > 0)
            Require(Compare(Key(decisions[^1].Decision), Key(d)) < 0, "Out-of-order crisis history.");
        if (r.Action == Review) return;
        CheckLife(d.ActorId, d.Date);
        if (GetCrisis(r.CrisisId) is not { } c) return;
        var n = c.Network;
        CheckLife(n.OrganizerId, d.Date);
        if (!c.Pending) return;
        Require(n.IncumbentId == GetCourtExecutive(c.Garrison.FactionId)
            && (c.Plan.Kind != Defection || n.ForeignRulerId == GetCourtExecutive(c.Plan.ForeignFactionId!.Value)),
            "Political authority changed before execution.");
        CheckLife(n.IncumbentId, d.Date);
        CheckLife(n.GatekeeperId, d.Date);
        CheckLife(n.Witness.HolderId, d.Date);
        CheckLife(c.Garrison.CommanderId, d.Date);
        if (n.StewardId is EntityId officer) CheckLife(officer, d.Date);
        if (c.Plan.Kind == Defection) CheckLife(n.ForeignRulerId!.Value, d.Date);
    }

    private void CheckHistoricalOffice(CrisisResolvedEventPayload item, CourtWorldSnapshot courts)
    {
        var c = item.Result;
        var n = c.Network;
        var court = courts.Courts?.FirstOrDefault(row => row?.Definition?.CourtId == n.CourtId);
        Require(court is not null && court.Definition.FactionId == c.Garrison.FactionId
            && (court.Definition.FirstOfficeId == n.Witness.OfficeId || court.Definition.SecondOfficeId == n.Witness.OfficeId)
            && n.CourtRevision <= court.Revision && n.CourtRevision >= 2
            && (item.Decision.Request.Action != Organize
                || !executives.TryGetValue(c.Garrison.FactionId, out var prior)
                || prior[^1].Revision <= n.CourtRevision), "The recorded witness has no corresponding court.");
        long revision = item.Decision.ReversionRevision ?? item.Decision.Contest?.CourtRevision ?? n.CourtRevision;
        Require(revision <= court.Revision && (item.Decision.ReversionRevision.HasValue || revision != court.Revision ||
            (SameOffice(court.HeldBy(c.Plan.WitnessId), n.Witness) && court.HeldBy(n.OrganizerId) is null
                && court.Nomination?.CandidateId != n.OrganizerId)), "Contradictory retained office evidence.");
        // A recorded revision is the last court decision already in effect at the time.
        void CheckTime(long ordinal, CampaignDate when)
        {
            if (item.Decision.Request.Action is not (Organize or Launch) && item.Decision.ReversionRevision is null) return;
            Require(when.IsValid && (ordinal <= revision ? when.CompareTo(item.Decision.Date) <= 0
                : when.CompareTo(item.Decision.Date) >= 0), "Crisis chronology disagrees with the court record.");
        }
        if (court.ChangedOn is CampaignDate latest) CheckTime(court.Revision, latest);
        if (court.First is { } first) CheckTime(first.AppointmentRevision, first.AppointedOn);
        if (court.Second is { } second) CheckTime(second.AppointmentRevision, second.AppointedOn);
        if (court.Nomination is { } appointment) CheckTime(appointment.NominationRevision, appointment.OfferedOn);
        if (court.Proposal is { } motion) CheckTime(motion.FilingRevision, motion.FiledOn);
        if (court.Ruling is { } ruling) CheckTime(ruling.DecisionRevision, ruling.DecidedOn);
        if (item.Decision.Contest is { } contest)
        {
            var at = Key(item.Decision);
            Require(geography.TryGetArmy(c.Garrison.ArmyId, out var army)
                && geography.StrengthAt(army, new(at.Date, at.Phase, at.Priority, at.Id)) == contest.Troops
                && army.DailySupplyDemand == contest.DailyDemand,
                "The recorded forces do not match the army.");
        }
    }

    internal void ValidatePending(CampaignCommand order, CrisisCommandPayload r, CampaignDate today)
    {
        Require(r.Action != Review && order.Phase == ResolutionPhase.Commands && order.IssuedDate.CompareTo(today) >= 0
            && order.Validation is { IsValid: true, Issues.Count: 0 } && !sources.Contains(order.CommandId),
            "Invalid pending political crisis action.");
        ValidateRequest(order.CommandId, order.IssuingActor, order.IssuedDate, r);
        if (r.Action == Organize) return;
        var current = GetCrisis(r.CrisisId)!;
        Require(r.ExpectedRevision <= current.Revision, "A pending decision names a future crisis revision.");
        var atIssue = decisions.FirstOrDefault(e => e.Result.CrisisId == r.CrisisId
            && e.Result.Revision == r.ExpectedRevision)?.Result;
        Require(atIssue is not null && (r.Action switch
        {
            Recognize => atIssue.Status == Revolt,
            Launch => atIssue.Status == Ready,
            Withdraw or Refuse or Denounce => atIssue.Pending,
            _ => atIssue.Pending && (atIssue.Support & Commitment(r.Action)) == 0,
        }), "A pending order has no corresponding preparation.");
    }
}
