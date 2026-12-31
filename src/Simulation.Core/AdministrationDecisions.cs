using static Simulation.Core.AdministrationAction;

namespace Simulation.Core;

public sealed partial class AdministrationWorldState
{
    private static WarMoment At(AdministrationDecidedEventPayload decision) => new(decision.Date,
        ResolutionPhase.Commands, decision.Priority, AdministrationSystem.EventId(decision.Date, decision.CommandId));

    private void CheckShape(CampaignCommand order, AdministrationCommandPayload r)
    {
        Require(order.CommandId.IsValid && !sources.Contains(order.CommandId) && order.IssuingActor.IsValid
            && order.Phase == ResolutionPhase.Commands && order.IssuedDate.IsValid
            && opening.Started is { } start && order.IssuedDate.CompareTo(start.Date) >= 0
            && r.FactionId.IsValid && offices.ContainsKey(r.LocalityId) && r.ExpectedRevision >= 0
            && Enum.IsDefined(r.Action) && (r.Action == Nominate) == r.NomineeId.HasValue
            && (r.NomineeId is not EntityId nominee || profiles.ContainsKey(nominee))
            && (r.Action == Grant) == r.Kind.HasValue && (r.Action == Grant || !r.Hereditary)
            && (r.Kind is not GrantKind kind || Enum.IsDefined(kind)), "Invalid administrative order.");
    }

    private static bool ExecutiveAction(AdministrationAction action) =>
        action is Nominate or Dismiss or AdministrationAction.Delegate or Recall or Grant or Revoke or Confirm;

    private static bool CanSign(CivilMandate m, EntityId actor, AdministrationAction action) => action switch
    {
        Accept or Decline => m.NomineeId == actor,
        Resign => m.Appointment?.CharacterId == actor,
        Invest => m.Grant is { Status: GrantStatus.Active } g && g.OwnerId == actor,
        _ => false,
    };

    internal void ValidatePending(CampaignCommand order, AdministrationCommandPayload r)
    {
        CheckShape(order, r);
        var office = offices[r.LocalityId];
        Require(r.ExpectedRevision <= office.Mandate.Revision && order.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            && order.Validation is { IsValid: true, Issues.Count: 0 }, "Invalid pending civil decision.");
        var (mandate, seat, owner) = r.ExpectedRevision == office.Mandate.Revision
            ? (office.Mandate, office.Seat, office.Owner) : office.Prior[(int)r.ExpectedRevision];
        Require(seat.ControllerId == r.FactionId && !seat.Occupied
            && (ExecutiveAction(r.Action) ? world.Crises.WasExecutive(r.FactionId, order.IssuingActor)
                : CanSign(mandate, order.IssuingActor, r.Action)),
            "The signatory did not have authority at the requested revision.");
        CheckStage(mandate, r);
        if (r.NomineeId is EntityId candidate)
        {
            Require(candidate != order.IssuingActor && (Eligible(candidate, r.FactionId)
                || opening.OpeningStatus.Any(s => s.CharacterId == candidate && Serves(s, r.FactionId))
                || changes.Any(c => c.Officers.Any(s => s.CharacterId == candidate && Serves(s, r.FactionId)))),
                "The candidate had no eligible affiliation.");
        }
        if (r.Action == Grant)
            VerifyGrant(office.Site, mandate, owner, order.IssuingActor, r);
        if (r.Action == Confirm)
            Require(owner == mandate.Grant!.OwnerId && owner != order.IssuingActor && profiles.ContainsKey(owner.Value),
                "The expected heir does not hold this estate.");
    }

    private static void CheckStage(CivilMandate m, AdministrationCommandPayload r)
    {
        Require(r.Action switch
        {
            Nominate => m.Appointment is null && m.NomineeId is null,
            Accept or Decline => m.NomineeId is not null,
            Dismiss => m.Appointment is not null || m.NomineeId is not null,
            Resign => m.Appointment is not null,
            AdministrationAction.Delegate => m.Appointment is { Delegated: false },
            Recall => m.Appointment is { Delegated: true },
            Grant => m.Grant is null && m.Appointment is not null,
            Confirm => m.Grant?.Status == GrantStatus.AwaitingConfirmation,
            Revoke => m.Grant is not null,
            Invest => m.Grant?.Status == GrantStatus.Active && m.Cooperation < 200,
            _ => false,
        }, "The requested civil transition is unavailable.");
    }

    internal AdministrationDecidedEventPayload Plan(CampaignCommand order, AdministrationCommandPayload r) =>
        Reduce(order, r, historical: false);

    private AdministrationDecidedEventPayload Reduce(CampaignCommand order, AdministrationCommandPayload r, bool historical)
    {
        CheckShape(order, r);
        var office = offices[r.LocalityId];
        var m = office.Mandate;
        var actor = order.IssuingActor;
        var date = order.IssuedDate;
        var when = new WarMoment(date, order.Phase, order.Priority, AdministrationSystem.EventId(date, order.CommandId));
        var ruler = world.Crises.WarExecutive(r.FactionId, historical ? when : null);
        Require(m.Revision == r.ExpectedRevision && Active(office) && office.Seat.ControllerId == r.FactionId
            && (ExecutiveAction(r.Action) ? actor == ruler : CanSign(m, actor, r.Action))
            && world.Characters.TryGetCharacterProfile(actor, out var person) && person.BirthDate.CompareTo(date) <= 0
            && (historical ? !world.CharacterSuccessions.TryGetResolutionForSubject(actor, out var death)
                || death.ResolutionDate.CompareTo(date) >= 0
                : person.Condition is { VitalStatus: CharacterVitalStatus.Alive,
                    CustodyStatus: CharacterCustodyStatus.Free, IsIncapacitated: false }),
            "The seat or civil authority has changed.");
        CheckStage(m, r);

        var result = m with { Revision = m.Revision + 1 };
        switch (r.Action)
        {
            case Nominate:
                var candidate = r.NomineeId!.Value;
                Require(candidate != actor && Eligible(candidate, r.FactionId)
                    && office.Seat.LocalAcceptance >= 300 && !assignments.ContainsKey(candidate),
                    "The candidate lacks access, local support or a free mandate.");
                result = result with { NomineeId = candidate };
                break;
            case Accept:
                Require(actor != ruler && Eligible(actor, r.FactionId) && office.Seat.LocalAcceptance >= 300,
                    "The nomination no longer has local support.");
                result = result with
                {
                    NomineeId = null, Vacancy = VacancyReason.None,
                    Appointment = new(AdministrationSystem.AppointmentId(r.LocalityId, order.CommandId), actor, r.FactionId, false),
                };
                break;
            case Decline:
                result = result with { NomineeId = null };
                break;
            case Dismiss:
            case Resign:
                result = result with
                {
                    NomineeId = null, Appointment = null,
                    Vacancy = m.Appointment is null ? m.Vacancy
                        : r.Action == Dismiss ? VacancyReason.Dismissed : VacancyReason.Resigned,
                };
                break;
            case AdministrationAction.Delegate:
            case Recall:
                Require(m.Grant is not { Status: GrantStatus.Active, SubfactionId: not null } g
                    || g.OwnerId != m.Appointment!.CharacterId, "Tributary rights are governed by the grant.");
                result = result with { Appointment = m.Appointment! with { Delegated = r.Action == AdministrationAction.Delegate } };
                break;
            case Grant:
                var owner = m.Appointment!.CharacterId;
                var bloc = VerifyGrant(office.Site, m, office.Owner, actor, r);
                Require(Eligible(owner, r.FactionId), "The owner cannot exercise this grant.");
                var estate = office.Site.EstateId!.Value;
                result = result with { Grant = new(AdministrationSystem.GrantId(estate, order.CommandId), estate,
                    r.FactionId, owner, bloc, r.Hereditary, GrantStatus.Active) };
                break;
            case Confirm:
                var claim = m.Grant!;
                Require(office.Owner == claim.OwnerId && claim.OwnerId != actor && Eligible(claim.OwnerId, r.FactionId)
                    && (claim.SubfactionId is null || IsLeader(claim.SubfactionId, claim.OwnerId, r.FactionId)),
                    "The new owner cannot exercise this grant.");
                result = result with { Grant = claim with { Status = GrantStatus.Active } };
                break;
            case Revoke:
                result = result with { Grant = null,
                    Cooperation = Math.Max(-400, m.Cooperation - (m.Grant!.Hereditary ? 200 : 100)) };
                break;
            case Invest:
                var fund = m.Grant!;
                Require(Eligible(actor, r.FactionId) && GetBalance(fund.SubfactionId ?? actor) >= AdministrationSystem.InvestmentCost,
                    "Insufficient retained income or civil authority.");
                result = result with { Cooperation = m.Cooperation + 50 };
                break;
        }
        return new(AdministrationSystem.Version, order.CommandId, actor, date, order.Priority, r, result);
    }

    private EntityId? VerifyGrant(AdministrativeSite site, CivilMandate m, EntityId? owner, EntityId actor,
        AdministrationCommandPayload r)
    {
        var officer = m.Appointment!.CharacterId;
        Require(site.EstateId.HasValue && owner == officer && officer != actor,
            "Only the appointed owner can receive revenue rights.");
        if (r.Kind == GrantKind.Personal) return null;
        var bloc = world.Politics.RecordedMembership(officer)?.SubfactionId;
        Require(IsLeader(bloc, officer, r.FactionId), "The beneficiary must lead an attached bloc.");
        return bloc;
    }

    private bool IsLeader(EntityId? bloc, EntityId actor, EntityId faction) =>
        bloc is EntityId id && world.Politics.GetSubfaction(id) is { } b
            && b.ParentFactionId == faction && b.LeaderCharacterId == actor;

    private void Replace(Office office, CivilMandate result)
    {
        var previous = office.Mandate;
        office.Prior.Add((previous, office.Seat, office.Owner));
        if ((previous.Appointment?.CharacterId ?? previous.NomineeId) is EntityId former) assignments.Remove(former);
        if ((result.Appointment?.CharacterId ?? result.NomineeId) is EntityId current) assignments.Add(current, office);
        if (previous.Appointment?.AppointmentId != result.Appointment?.AppointmentId) office.LeakageCarry = 0;
        if (previous.Grant != result.Grant) office.ShareCarry = 0;
        office.Mandate = result;
        var (actor, limit) = Authority(office);
        world.Economy.SetDelegate(result.LocalityId, actor, limit);
    }

    private void Record(AdministrationDecidedEventPayload payload)
    {
        var m = payload.Result;
        if (payload.Request.Action == Invest)
        {
            var grant = m.Grant!;
            balances[grant.SubfactionId ?? grant.OwnerId] -= AdministrationSystem.InvestmentCost;
        }
        if (payload.Request.Action == Accept) offices[m.LocalityId].AcceptedOn = payload.Date;
        Replace(offices[m.LocalityId], m);
        decisions.Add(payload);
        sources.Add(payload.CommandId);
    }

    internal static EntityId[] AffectedIds(AdministrationDecidedEventPayload p)
    {
        var m = p.Result;
        return new EntityId?[] { p.ActorId, p.Request.FactionId, p.Request.LocalityId, m.NomineeId,
                m.Appointment?.AppointmentId, m.Appointment?.CharacterId, m.Grant?.GrantId, m.Grant?.EstateId,
                m.Grant?.OwnerId, m.Grant?.SubfactionId }
            .OfType<EntityId>().Distinct().Order().ToArray();
    }

    internal void Apply(CampaignEvent item, AdministrationDecidedEventPayload p)
    {
        VerifyEnvelope(item, p);
        var order = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, item.Phase, item.Priority);
        Require(Plan(order, p.Request) == p, "The administrative result differs from its order.");
        Record(p);
    }
}
