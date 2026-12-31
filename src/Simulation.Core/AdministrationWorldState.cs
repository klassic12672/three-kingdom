using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class AdministrationWorldState : IAuthoritativeAdministrationQuery
{
    private readonly WorldState world;
    private readonly AdministrationWorldSnapshot opening;
    private readonly Dictionary<EntityId, Office> offices = [];
    private readonly Dictionary<EntityId, Office> seats = [];
    private readonly Dictionary<EntityId, Office> estates = [];
    private readonly Dictionary<EntityId, OfficerProfile> profiles = [];
    private readonly Dictionary<EntityId, OfficerStatus> staff = [];
    private readonly Dictionary<EntityId, long> balances = [];
    private readonly List<AdministrationDecidedEventPayload> decisions = [];
    private readonly List<AdministrationChange> changes = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly Dictionary<EntityId, Office> assignments = [];

    private sealed class Office(AdministrativeSite site, PopulationSeat seat, EntityId? owner)
    {
        internal AdministrativeSite Site { get; } = site;
        internal PopulationSeat Seat { get; set; } = seat;
        internal EntityId? Owner { get; set; } = owner;
        internal CivilMandate Mandate { get; set; } = new(site.LocalityId, 0, null, null, null, 0, VacancyReason.Direct);
        internal AdministrationStatement? Last { get; set; }
        internal CampaignDate? AcceptedOn { get; set; }
        internal int LeakageCarry { get; set; }
        internal int ShareCarry { get; set; }
        internal List<(CivilMandate Mandate, PopulationSeat Seat, EntityId? Owner)> Prior { get; } = [];
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal AdministrationWorldState(AdministrationWorldSnapshot input, WorldState world, CampaignCalendar? economicStart)
    {
        this.world = world;
        Require(input is { ContractVersion: AdministrationSystem.Version, Sites: not null, Officers: not null,
            OpeningStatus: not null, OpeningEstates: not null, Decisions: not null, Changes: not null },
            "Missing or unsupported administration register.");
        if (input.Sites.Count == 0)
        {
            Require(input is { Started: null, Officers.Count: 0, OpeningStatus.Count: 0, OpeningEstates.Count: 0,
                Decisions.Count: 0, Changes.Count: 0 }, "Empty administration cannot have a history.");
            opening = AdministrationWorldSnapshot.Empty;
            return;
        }

        var start = input.Started;
        Require(start is { Date.IsValid: true, TurnIndex: >= 0 } && economicStart.HasValue
            && start.Value.TurnIndex >= economicStart.Value.TurnIndex && start.Value.TurnIndex <= world.Calendar.TurnIndex,
            "Civil government requires an economic calendar.");
        long turns = world.Calendar.TurnIndex - start.Value.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Value.Date)
            == turns / 2 * 7 + turns % 2 * start.Value.DaysInCurrentTurn, "Invalid administration opening date.");

        foreach (var p in input.Officers)
        {
            Require(p is { Competence: >= 0 and <= 1000, Integrity: >= 0 and <= 1000 }
                && world.Characters.TryGetCharacterProfile(p.CharacterId, out var person)
                && person.BirthDate.CompareTo(start.Value.Date) <= 0 && profiles.TryAdd(p.CharacterId, p),
                "Invalid or duplicated civil officer profile.");
        }
        foreach (var s in input.OpeningStatus)
            Require(ValidStatus(s) && staff.TryAdd(s.CharacterId, s), "Invalid opening officer status.");
        Require(staff.Count == profiles.Count, "Every officer needs one opening status.");

        Dictionary<EntityId, EntityId> owners = [];
        foreach (var holding in input.OpeningEstates)
            Require(holding is { ContractVersion: CharacterEstateHoldingContractVersions.State }
                && world.CharacterEstateHoldings.TryGetHolding(holding.EstateId, out _)
                && world.Characters.TryGetCharacterProfile(holding.OwnerCharacterId, out var holder)
                && holder.BirthDate.CompareTo(start.Value.Date) <= 0
                && owners.TryAdd(holding.EstateId, holding.OwnerCharacterId), "Invalid opening estate ownership.");
        foreach (var site in input.Sites)
        {
            Require(site is not null && world.Economy.GetLocality(site.LocalityId) is not null
                && (site.EstateId is not EntityId id || owners.ContainsKey(id)),
                "Civil government requires an economic site and a valid estate reference.");
            var seat = world.Population.OpeningSeat(site.LocalityId)!;
            var office = new Office(site, seat, site.EstateId is EntityId estate ? owners[estate] : null);
            Require(offices.TryAdd(site.LocalityId, office) && seats.TryAdd(seat.StopId, office)
                && (site.EstateId is not EntityId key || estates.TryAdd(key, office)),
                "Duplicate civil seat or estate.");
        }
        Require(estates.Count == owners.Count, "Unbound estate in the civil register.");
        opening = (input with { Decisions = [], Changes = [] }).Canonicalize();
    }

    internal static OfficerStatus Observe(IWorldQuery world, EntityId actor)
    {
        Require(world.Characters.TryGetCharacterProfile(actor, out var p), "Unknown civil officer.");
        var availability = Availability(p.Condition);
        var service = world.Politics.GetCurrentServices(actor).SingleOrDefault(s => s.Status == PoliticalServiceStatus.Serving);
        bool separated = world.Politics.GetMembership(actor)?.SubfactionId is EntityId bloc && world.Crises.IsSeparated(bloc);
        return new(actor, availability, service?.FactionId, separated);
    }

    private static CivilAvailability Availability(CharacterConditionState condition) => condition switch
    {
        { VitalStatus: CharacterVitalStatus.Dead } => CivilAvailability.Dead,
        { IsIncapacitated: false, CustodyStatus: CharacterCustodyStatus.Free } => CivilAvailability.Available,
        _ => CivilAvailability.Unavailable,
    };

    private bool ValidStatus(OfficerStatus status) => status is not null && profiles.ContainsKey(status.CharacterId)
        && Enum.IsDefined(status.Availability)
        && (status.ServiceFactionId is not EntityId faction || world.Politics.GetFaction(faction) is not null)
        && (!status.Separated || world.Politics.RecordedMembership(status.CharacterId)?.SubfactionId is not null)
        && (status.Availability != CivilAvailability.Dead || status is { ServiceFactionId: null, Separated: false });

    private bool Eligible(EntityId person, EntityId faction) =>
        staff.TryGetValue(person, out var s) && Serves(s, faction);

    private bool Serves(OfficerStatus s, EntityId faction)
    {
        if (s.Availability != CivilAvailability.Available) return false;
        var membership = world.Politics.RecordedMembership(s.CharacterId);
        if (s.Separated)
            return s.ServiceFactionId is null && membership?.SubfactionId is EntityId bloc
                && world.Crises.RecognizedBloc(bloc, faction);
        return (s.ServiceFactionId ?? membership?.FactionId) == faction;
    }

    private static bool Active(Office office) => office.Seat is { Occupied: false, ControllerId: not null };

    private (EntityId? Actor, int Limit) Authority(Office office)
    {
        if (!Active(office) || office.Mandate.Appointment is not { } appointment) return (null, 0);
        if (office.Mandate.Grant is { Status: GrantStatus.Active, SubfactionId: not null } grant
            && grant.OwnerId == appointment.CharacterId)
            return (appointment.CharacterId, EconomySystem.MaximumTaxPermille);
        return appointment.Delegated ? (appointment.CharacterId, AdministrationSystem.DelegatedTaxLimit) : (null, 0);
    }

    internal CampaignDate? AppointmentStart(EntityId id) =>
        offices.TryGetValue(id, out var office) && office.Mandate.Appointment is not null ? office.AcceptedOn : null;

    internal bool EnabledAt(CampaignCalendar period) => opening.Started is { } start && period.TurnIndex >= start.TurnIndex;

    public AdministrationWorldSnapshot CaptureSnapshot() => opening.Canonicalize() with
    {
        Decisions = decisions.ToArray(), Changes = changes.ToArray(),
    };

    public LocalAdministration? GetLocality(EntityId id) => offices.TryGetValue(id, out var office)
        ? new(office.Site, office.Mandate, office.Owner, Authority(office).Limit, office.Last) : null;

    public EntityId? GetLegalAppointee(EntityId id) => offices.TryGetValue(id, out var office)
        ? world.Geography.AppointeeAt(office.Seat.StopId) : null;

    public OfficerProfile? GetOfficer(EntityId id) => profiles.GetValueOrDefault(id);
    public long GetBalance(EntityId beneficiaryId) => balances.GetValueOrDefault(beneficiaryId);
}
