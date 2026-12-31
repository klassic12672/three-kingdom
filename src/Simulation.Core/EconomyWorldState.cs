using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class EconomyWorldState : IAuthoritativeEconomyQuery
{
    private readonly WorldState world;
    private readonly CampaignCalendar? started;
    private CampaignCalendar? next;
    private readonly Dictionary<EntityId, int> byLocality = [];
    private readonly Dictionary<EntityId, int> bySeat = [];
    private readonly LocalityEconomy[] accounts;
    private readonly EntityId[] seatIds;
    private readonly int[] partners;
    private readonly (EntityId? Controller, bool Occupied)[] holders;
    private readonly Dictionary<EntityId, long> treasury = [];
    private readonly List<EconomicPolicySetEventPayload> policies = [];
    private readonly List<EconomyClosedEventPayload> closings = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly Dictionary<int, (EntityId? Actor, int Limit)> delegates = [];
    private readonly record struct Mandate(EntityId? Owner, bool Occupied, int TaxPermille, bool Relief,
        (EntityId? Actor, int Limit) Delegation)
    {
        internal bool Allows(EntityId actor, EconomicPolicyCommandPayload policy) =>
            Delegation.Actor == actor && policy.TaxPermille <= Delegation.Limit && policy.FundRelief == Relief;
    }
    private readonly Dictionary<(int Index, long Revision), Mandate> priorMandates = [];

    private Mandate CurrentMandate(int i) => new(holders[i].Controller, holders[i].Occupied,
        accounts[i].TaxPermille, accounts[i].FundRelief, delegates.GetValueOrDefault(i));

    internal void SetDelegate(EntityId id, EntityId? actor, int limit)
    {
        int index = byLocality[id];
        if (delegates.GetValueOrDefault(index) == (actor, limit)) return;
        PreserveMandate(index);
        if (actor.HasValue) delegates[index] = (actor, limit);
        else delegates.Remove(index);
        var account = accounts[index];
        accounts[index] = account with { Revision = account.Revision + 1 };
    }

    private void PreserveMandate(int i) => priorMandates.Add((i, accounts[i].Revision), CurrentMandate(i));

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    internal EconomyWorldState(EconomyWorldSnapshot snapshot, WorldState world, CampaignDate? censusDate)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: EconomySystem.Version, Sites: not null,
            Policies: not null, Closings: not null }, "Missing economic state.");
        started = next = snapshot.Started;
        int count = snapshot.Sites.Count;
        Require(count == 0
            ? started is null && snapshot.Policies.Count == 0 && snapshot.Closings.Count == 0
            : started is { Date.IsValid: true, TurnIndex: >= 0 } start && censusDate.HasValue
                && start.Date.CompareTo(censusDate.Value) >= 0 && start.Date.CompareTo(world.Calendar.Date) <= 0
                && world.Calendar.TurnIndex - start.TurnIndex == snapshot.Closings.Count,
            "The fiscal calendar must begin with a census and cover each turn exactly once.");

        accounts = new LocalityEconomy[count];
        seatIds = new EntityId[count];
        partners = new int[count];
        holders = new (EntityId?, bool)[count];
        Array.Fill(partners, -1);
        Require(snapshot.Sites.All(s => s is not null), "Missing production profile.");
        int i = 0;
        long marketLimit = 0;
        foreach (var site in snapshot.Sites.OrderBy(s => s.LocalityId))
        {
            var seat = world.Population.OpeningSeat(site.LocalityId);
            Require(site.FarmPlots is >= 0 and <= 1_000_000 && site.Workshops is >= 0 and <= 1_000_000
                && site.MarketStalls is >= 0 and <= 1_000_000
                && seat is not null
                && byLocality.TryAdd(site.LocalityId, i) && bySeat.TryAdd(seat.StopId, i),
                "Invalid production capacity or missing unique census seat.");
            marketLimit += site.MarketStalls;
            seatIds[i] = seat.StopId;
            holders[i] = (seat.ControllerId, seat.Occupied);
            accounts[i++] = new(site, 0, 0, false, 0, 0, 0, 0, null);
        }

        // Even a single faction receiving every sale for the entire calendar fits.
        Require(marketLimit <= long.MaxValue / 3_652_059, "Total market capacity is too large.");
        for (i = 0; i < count; i++)
        {
            if (accounts[i].Site.TradeRouteId is not EntityId road) continue;
            var graph = world.Geography.Graph;
            Require(graph.TryGetRoute(road, out var route) && route.PermittedModes.Contains(TransportMode.Foot),
                "Missing foot route for the market.");
            Require(bySeat.TryGetValue(graph.GetOtherStop(route, seatIds[i]), out int partner)
                && accounts[partner].Site.TradeRouteId == road, "A market needs a matching direct foot connection.");
            partners[i] = partner;
        }
    }

    internal bool Enabled => started.HasValue;
    internal bool HasSeat(EntityId seatId) => bySeat.ContainsKey(seatId);
    internal CampaignDate? ReplacesDailyProduction(EntityId seatId) => HasSeat(seatId) ? started?.Date : null;

    public LocalityEconomy? GetLocality(EntityId id) => byLocality.TryGetValue(id, out int i) ? accounts[i] : null;
    public long GetTreasury(EntityId factionId) => treasury.GetValueOrDefault(factionId);

    public EconomyWorldSnapshot CaptureSnapshot() => new(EconomySystem.Version, started,
        accounts.Select(a => a.Site).ToArray(), policies.ToArray(), closings.ToArray());

    internal void TrackSeat(PopulationSeat seat, CampaignDate date)
    {
        if (!bySeat.TryGetValue(seat.StopId, out var index)) return;
        var now = (seat.ControllerId, seat.Occupied);
        if (holders[index] == now) return;
        if (date.CompareTo(started!.Value.Date) < 0)
        {
            holders[index] = now;
            return;
        }
        PreserveMandate(index);
        delegates.Remove(index);
        holders[index] = now;
        // Grain, hunger and agricultural fractions stay in the locality. The
        // former holder keeps past receipts. A new mandate starts tax-free.
        var old = accounts[index];
        accounts[index] = old with
        {
            Revision = old.Revision + 1, TaxPermille = 0, TaxRemainder = 0, FundRelief = false, LastStatement = null,
        };
    }

    private static WarMoment At(EconomicPolicySetEventPayload p) =>
        new(p.Date, ResolutionPhase.Commands, p.Priority, EconomySystem.PolicyEventId(p.Date, p.CommandId));

    private static WarMoment At(CampaignCalendar period)
    {
        var date = period.Date.AddDays(period.DaysInCurrentTurn - 1);
        return new(date, ResolutionPhase.Economy, 0, EconomySystem.CloseEventId(date));
    }

    private void CheckOrder(CampaignCommand command, EconomicPolicyCommandPayload r)
    {
        Require(command.CommandId.IsValid && !command.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal)
            && !sources.Contains(command.CommandId) && command.IssuingActor.IsValid && command.IssuedDate.IsValid
            && command.Phase == ResolutionPhase.Commands && r.FactionId.IsValid && byLocality.ContainsKey(r.LocalityId)
            && command.IssuedDate.CompareTo(started!.Value.Date) >= 0 && r.ExpectedRevision >= 0
            && r.TaxPermille is >= 0 and <= EconomySystem.MaximumTaxPermille,
            "Unsupported economic policy order.");
    }

    internal void ValidatePending(CampaignCommand command, EconomicPolicyCommandPayload r)
    {
        CheckOrder(command, r);
        // A future order may be stale. Its faction must still have held the
        // unoccupied seat at the requested revision, with a different policy.
        int index = byLocality[r.LocalityId];
        var prior = accounts[index].Revision == r.ExpectedRevision
            ? CurrentMandate(index) : priorMandates.GetValueOrDefault((index, r.ExpectedRevision));
        Require(command.Validation is { IsValid: true, Issues.Count: 0 }
            && command.IssuedDate.CompareTo(world.Calendar.Date) >= 0
            && prior.Owner == r.FactionId && !prior.Occupied
            && (prior.TaxPermille != r.TaxPermille || prior.Relief != r.FundRelief)
            && (world.Crises.WasExecutive(r.FactionId, command.IssuingActor)
                || prior.Allows(command.IssuingActor, r)), "Invalid pending economic policy.");
    }

    internal EconomicPolicySetEventPayload PlanPolicy(CampaignCommand command, EconomicPolicyCommandPayload r)
    {
        CheckOrder(command, r);
        Require((world.Wars.GetExecutive(r.FactionId) == command.IssuingActor
                || CurrentMandate(byLocality[r.LocalityId]).Allows(command.IssuingActor, r))
            && world.Characters.TryGetCharacterProfile(command.IssuingActor, out var person)
            && person.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free }, "No fiscal mandate.");
        ValidatePolicy(r);
        return new(EconomySystem.Version, command.CommandId, command.IssuingActor, command.IssuedDate, command.Priority, r);
    }

    private void ValidatePolicy(EconomicPolicyCommandPayload r)
    {
        int i = byLocality[r.LocalityId];
        var account = accounts[i];
        Require(holders[i] == (r.FactionId, false) && account.Revision == r.ExpectedRevision
            && (account.TaxPermille != r.TaxPermille || account.FundRelief != r.FundRelief),
            "The policy is unchanged, stale or lacks control.");
    }

    private void RecordPolicy(EconomicPolicySetEventPayload p)
    {
        var r = p.Request;
        int i = byLocality[r.LocalityId];
        PreserveMandate(i);
        accounts[i] = accounts[i] with
        {
            Revision = r.ExpectedRevision + 1, TaxPermille = r.TaxPermille, FundRelief = r.FundRelief,
        };
        sources.Add(p.CommandId);
        policies.Add(p);
    }

    internal static EntityId[] AffectedIds(EconomicPolicySetEventPayload p) =>
        new[] { p.ActorId, p.Request.FactionId, p.Request.LocalityId }.Distinct().Order().ToArray();

    internal EntityId[] AffectedLocalities() => accounts.Select(a => a.Site.LocalityId).ToArray();

    internal void ApplyPolicy(CampaignEvent item, EconomicPolicySetEventPayload p)
    {
        VerifyPolicyEnvelope(item, p);
        var command = CampaignCommand.Create(p.CommandId, p.ActorId, p.Date, p.Request, item.Phase, item.Priority);
        Require(PlanPolicy(command, p.Request) == p, "Fiscal policy does not follow from the command.");
        RecordPolicy(p);
    }

    internal CampaignCommand CloseOrder(CampaignDate date) => CampaignCommand.Create(EconomySystem.CloseId(date),
        EconomySystem.CloseActor, date, new EconomyCloseCommandPayload(world.Calendar), ResolutionPhase.Economy);
}
