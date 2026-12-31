namespace Simulation.Core;

public sealed partial class AdministrationWorldState
{
    // Only participating seats change the SP-06B calculation. All other seats
    // keep the same output and historical receipt bytes as earlier campaigns.
    internal (int Efficiency, int Acceptance) Productivity(EntityId id, int acceptance, CampaignCalendar period)
    {
        if (!EnabledAt(period) || !offices.TryGetValue(id, out var office)) return (1000, acceptance);
        var mandate = office.Mandate;
        int efficiency = mandate.Appointment is { } a ? 500 + profiles[a.CharacterId].Competence / 2
            : mandate.Vacancy == VacancyReason.Direct ? 750 : 500;
        return (efficiency, Math.Clamp(acceptance + mandate.Cooperation, 0, 1000));
    }

    internal AdministrationStatement? Assess(EntityId id, PopulationSeat seat, long tax, CampaignCalendar period)
    {
        if (!EnabledAt(period) || !offices.TryGetValue(id, out var office)) return null;
        var m = office.Mandate;
        var (efficiency, acceptance) = Productivity(id, seat.LocalAcceptance, period);
        EntityId? beneficiary = null;
        int share = 0, commitment = 0;
        if (m.Grant is { Status: GrantStatus.Active } grant && Eligible(grant.OwnerId, grant.FactionId))
        {
            beneficiary = grant.SubfactionId ?? grant.OwnerId;
            share = grant.SubfactionId is null ? 250 : 500;
        }

        long diversion = 0;
        if (m.Appointment is { } appointment)
        {
            var actor = appointment.CharacterId;
            // Commitment belongs to this particular post, not the character.
            commitment = Math.Clamp(500 + m.Cooperation
                + (world.Politics.RecordedMembership(actor)?.FactionId == seat.ControllerId ? 200 : 0)
                + (staff[actor].ServiceFactionId == seat.ControllerId ? 100 : 0)
                + (beneficiary.HasValue && m.Grant?.OwnerId == actor ? 150 : 0), 0, 1000);
            diversion = tax * (1000 - profiles[actor].Integrity) * (1000 - commitment) + office.LeakageCarry;
        }

        long lost = diversion / 1_000_000;
        long allocation = (tax - lost) * share + office.ShareCarry;
        long kept = allocation / 1000;
        return new(id, m.Appointment?.CharacterId, beneficiary, efficiency, acceptance, commitment,
            tax, lost, kept, tax - lost - kept, (int)(diversion % 1_000_000), (int)(allocation % 1000));
    }

    internal void CommitRevenue(AdministrationStatement statement)
    {
        var office = offices[statement.LocalityId];
        office.Last = statement;
        office.LeakageCarry = statement.LeakageRemainder;
        office.ShareCarry = statement.ShareRemainder;
        if (statement.BeneficiaryId is EntityId id && statement.Retained != 0)
            balances[id] = checked(GetBalance(id) + statement.Retained);
    }

    private int settledOrders;
    private int settledChanges;

    internal void SealPeriod()
    {
        settledOrders = decisions.Count;
        settledChanges = changes.Count;
    }

    // Bind even an officer who never took office to the same chronological
    // evidence as the taxes. Include each order and status transition once.
    internal object Receipt(IReadOnlyList<AdministrationStatement> assessments, CampaignCalendar period) => new
    {
        Opening = period == opening.Started ? opening : null,
        Decisions = decisions.Skip(settledOrders).ToArray(),
        Changes = changes.Skip(settledChanges).ToArray(),
        Assessments = assessments,
        Mandates = assessments.Select(s => offices[s.LocalityId].Mandate).ToArray(),
        OpeningBalances = balances.OrderBy(p => p.Key).ToArray(),
    };
}
