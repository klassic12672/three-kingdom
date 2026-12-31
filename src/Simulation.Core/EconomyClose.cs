using System.Security.Cryptography;
using System.Text.Json;

namespace Simulation.Core;

public sealed partial class EconomyWorldState
{
    private struct Output
    {
        public PopulationSeat Seat;
        public long Harvest, Crafts, Sales, Demand, Available, Taxes, Received, Sent;
        public int HarvestCarry, DemandCarry, TaxCarry;
        public long Capacity;
        public bool NeedsFractionalCover;
        public readonly long Cover => Demand + (NeedsFractionalCover ? 1 : 0);
        public EntityId? Vulnerable;
        public LocalConstruction? Construction;
    }

    private sealed record Batch(
        LocalityEconomy[] Accounts, Dictionary<EntityId, long> Balances,
        IReadOnlyList<AdministrationStatement> Assessments, IReadOnlyList<LocalConstruction> Works,
        LevyWorldState.Settlement? Levies, TrainingWorldState.Settlement? Training, EconomyClosedEventPayload Receipt);

    private readonly Dictionary<EntityId, long> civilianTraffic = [];

    internal void RecordTraffic(EntityId road, CampaignDate date, long people)
    {
        if (started.HasValue && date.CompareTo(started.Value.Date) >= 0)
            civilianTraffic[road] = civilianTraffic.GetValueOrDefault(road) + people;
    }

    private Output Produce(int index, CampaignCalendar period, PopulationSeat seat)
    {
        int days = period.DaysInCurrentTurn;
        var account = accounts[index];
        var site = account.Site;
        var inputs = world.Population.ProductionInputs(site.LocalityId);
        var (capacityFactor, acceptance) = world.Administration.Productivity(site.LocalityId, seat.LocalAcceptance, period);
        Int128 needs = (Int128)inputs.People * days + account.DemandRemainder;
        long capacity = 0;
        int other = partners[index];
        if (other >= 0 && seat.ControllerId is EntityId owner && !seat.Occupied
            && holders[other] == (owner, false))
        {
            capacity = world.Geography.CivilianCapacity(site.TradeRouteId!.Value, seat.StopId, seatIds[other], owner);
        }
        long cover = inputs.People > 0 ? (long)((needs + 9) / 10) : 0;
        var works = world.Construction.Calculate(site, period, seat, acceptance, cover, capacity > 0);
        var spending = works?.LastStatement;
        int labor = spending?.WorkerDays ?? 0;
        long openingStock = seat.Stores - (spending?.Upkeep ?? 0) - (spending?.Materials ?? 0);
        int plots = ConstructionWorldState.Operates(works, FacilityKind.Irrigation)
            ? site.FarmPlots : (site.FarmPlots + 1) / 2;
        // A crew takes one registered household and one of its skilled workers
        // for exactly the days worked. Spare labor can still operate a workshop.
        Int128 fieldLabor = (Int128)inputs.Registered * days - labor;
        Int128 artisanLabor = (Int128)inputs.Skilled * days - labor;
        long fieldDays = (long)Int128.Min(plots * days, fieldLabor);
        long crafts = (long)Int128.Min(site.Workshops * days, artisanLabor);
        int efficiency = Math.Max(0, Math.Min(inputs.Health, acceptance) - (seat.Occupied ? 250 : 0))
            * capacityFactor / 1000;
        long crop = fieldDays * efficiency * (2_000 - account.TaxPermille) + account.HarvestRemainder;
        long harvest = Math.Min(long.MaxValue - openingStock, crop / 2_000_000);

        // Household movement gets first use. Each market can use at most half
        // of the remaining capacity. The rest can carry purchased relief grain.
        long traffic = site.TradeRouteId is EntityId road ? civilianTraffic.GetValueOrDefault(road) : 0;
        long remaining = Math.Max(0, capacity * days - traffic);
        long offers = (long)Int128.Min(fieldLabor + crafts, site.MarketStalls * days);
        long sales = Math.Min(remaining / 2, Math.Min(offers, capacity / 2 * days));
        return new()
        {
            Seat = seat, Harvest = harvest, Available = openingStock + harvest, Construction = works,
            HarvestCarry = (int)(crop % 2_000_000), Demand = (long)(needs / 10), DemandCarry = (int)(needs % 10),
            NeedsFractionalCover = needs % 10 != 0 && inputs.People > 0,
            Crafts = crafts, Sales = sales, Capacity = remaining, Vulnerable = inputs.LargestGroup,
        };
    }

    private void BuyRelief(Output[] outputs, Dictionary<EntityId, long> balances, CampaignDate date)
    {
        // The largest absolute uncovered demand goes first. Site order breaks ties.
        var requests = Enumerable.Range(0, outputs.Length).Where(i => accounts[i].FundRelief
            && outputs[i].Capacity > 0 && outputs[i].Cover > outputs[i].Available)
            .OrderByDescending(i => outputs[i].Cover - outputs[i].Available).ThenBy(i => i);
        foreach (int i in requests)
        {
            ref var buyer = ref outputs[i];
            ref var supplier = ref outputs[partners[i]];
            var faction = buyer.Seat.ControllerId!.Value;
            if (world.Espionage.DisruptedAt(faction, supplier.Seat.StopId, date)) continue;
            long budget = balances.GetValueOrDefault(faction);
            long surplus = Math.Max(0, supplier.Available - supplier.Cover);
            long room = buyer.Capacity - buyer.Sales - supplier.Sales;
            long amount = Math.Min(Math.Min(budget, surplus), Math.Min(room, buyer.Cover - buyer.Available));
            if (amount == 0) continue;
            balances[faction] = budget - amount;
            supplier.Sent = amount;
            buyer.Received = amount;
        }
    }

    private Batch Calculate(CampaignCalendar period, Func<EntityId, PopulationSeat> read)
    {
        Require(period == next && period is { Date.IsValid: true, TurnIndex: >= 0 },
            "The economic period is missing or has already closed.");
        var levies = world.Levies.Calculate(period, read);
        var training = world.Training.Calculate(period, read);
        var output = new Output[accounts.Length];
        var balances = new Dictionary<EntityId, long>(treasury);
        int days = period.DaysInCurrentTurn;
        for (int i = 0; i < accounts.Length; i++)
        {
            var seat = read(seatIds[i]);
            Require(holders[i] == (seat.ControllerId, seat.Occupied), "Unexpected economic control change.");
            int raid = levies?.Results.GetValueOrDefault(accounts[i].Site.LocalityId)?.LastStatement?.StoresRaided ?? 0;
            output[i] = Produce(i, period, raid == 0 ? seat : seat with { Stores = seat.Stores - raid });
        }
        // Both endpoints use the same pre-commit closing state. A market
        // outage prevents sales but leaves the road open for emergency aid.
        for (int i = 0; i < output.Length; i++)
        {
            ref var row = ref output[i];
            bool partnerReady = partners[i] >= 0
                && ConstructionWorldState.Operates(output[partners[i]].Construction, FacilityKind.MarketHall);
            if (row.Construction is { } site)
            {
                var hall = site.Facilities.FirstOrDefault(f => f.Kind == FacilityKind.MarketHall);
                var reason = hall?.Reason ?? FacilityReason.NotBuilt;
                if (reason == FacilityReason.None && !partnerReady) reason = FacilityReason.PartnerUnavailable;
                row.Construction = site with { LastStatement = site.LastStatement! with { TradeBlockedBy = reason } };
            }
            if (!partnerReady || !ConstructionWorldState.Operates(row.Construction, FacilityKind.MarketHall))
                row.Sales = 0;
            long tax = row.Sales * accounts[i].TaxPermille + accounts[i].TaxRemainder;
            row.Taxes = tax / 1000;
            row.TaxCarry = (int)(tax % 1000);
        }
        BuyRelief(output, balances, At(period).Date);

        var result = new LocalityEconomy[accounts.Length];
        List<AdministrationStatement> assessments = [];
        List<LocalConstruction> works = [];
        long harvest = 0, consumed = 0, deficit = 0, taxes = 0, bought = 0;
        int displaced = 0;
        for (int i = 0; i < result.Length; i++)
        {
            ref readonly var row = ref output[i];
            if (row.Construction is { } site) works.Add(site);
            var account = accounts[i];
            long available = row.Available + row.Received - row.Sent;
            long eaten = Math.Min(row.Demand, available);
            long shortfall = row.Demand - eaten;
            // Tiny settlements may owe less than one unit for a whole turn.
            // Require one remaining unit to cover a resident fraction, without
            // consuming it until a full unit has accrued.
            int hunger = available >= row.Cover ? 0 : account.ShortageDays + days;
            // One household may be displaced at a close, even when a raid and
            // a week of food shortage would both select the same household.
            var levy = levies?.Results.GetValueOrDefault(account.Site.LocalityId)?.LastStatement;
            EntityId? affected = levy?.DisplacedGroupId;
            if (hunger >= 7)
            {
                hunger -= 7;
                affected ??= row.Vulnerable;
            }
            if (affected.HasValue) displaced++;
            var assessment = world.Administration.Assess(account.Site.LocalityId, row.Seat, row.Taxes, period);
            if (assessment is not null) assessments.Add(assessment);
            long remitted = assessment?.Remitted ?? row.Taxes;
            if (remitted > 0)
            {
                var owner = row.Seat.ControllerId!.Value;
                balances[owner] = checked(balances.GetValueOrDefault(owner) + remitted);
            }
            var statement = new LocalityStatement(period, row.Seat.ControllerId, row.Seat.Occupied, row.Seat.Stores + (levy?.StoresRaided ?? 0),
                row.Harvest, row.Crafts, row.Sales, remitted, row.Demand, eaten, shortfall, row.Received, row.Sent,
                available - eaten, affected, account.TaxPermille, account.FundRelief);
            result[i] = account with
            {
                LastStatement = statement, ShortageDays = hunger, HarvestRemainder = row.HarvestCarry,
                DemandRemainder = row.DemandCarry, TaxRemainder = row.TaxCarry,
            };
            harvest += row.Harvest;
            consumed += eaten;
            deficit += shortfall;
            taxes += remitted;
            bought += row.Received;
        }

        var canonical = new { Sites = result, Funds = balances.OrderBy(p => p.Key).ToArray() };
        // Preserve the exact SP-06B and SP-06C receipt shapes for all prior
        // periods, including when a scenario enables public works later.
        object ledger = works.Count > 0
            ? new { Economy = canonical, Administration = world.Administration.Receipt(assessments, period),
                Construction = world.Construction.Receipt(works, period) }
            : assessments.Count > 0
                ? new { Economy = canonical, Administration = world.Administration.Receipt(assessments, period) }
                : canonical;
        if (world.Progression.Receipt(period) is { } study)
            ledger = new { Accounts = ledger, Progression = study };
        if (levies is not null)
            ledger = new { Accounts = ledger, Levies = levies.Receipt };
        if (training is not null)
            ledger = new { Accounts = ledger, Training = training.Receipt };
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(ledger, CanonicalJson.Options);
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return new(result, balances, assessments, works, levies, training, new(EconomySystem.Version, period, harvest, consumed, deficit, taxes, bought,
            displaced, digest));
    }

    private PopulationSeat ReadLive(EntityId id) => PopulationSeat.From(world.Geography.WarSeat(id));

    internal EconomyClosedEventPayload PlanClose(EconomyCloseCommandPayload close) =>
        Calculate(close.Period, ReadLive).Receipt;

    internal void ApplyClose(CampaignEvent item, EconomyClosedEventPayload receipt)
    {
        VerifyCloseEnvelope(item, receipt);
        Require(receipt.Period == world.Calendar, "A closing belongs to a different campaign turn.");
        Commit(Calculate(receipt.Period, ReadLive), receipt, world.Geography.CommitEconomicStores);
    }

    private void Commit(Batch batch, EconomyClosedEventPayload receipt, Action<EntityId, long> write)
    {
        Require(receipt == batch.Receipt, "The fiscal receipt does not match the household and store accounts.");
        var following = receipt.Period.NextTurn();
        for (int i = 0; i < accounts.Length; i++)
        {
            var updated = batch.Accounts[i];
            var statement = updated.LastStatement!;
            write(seatIds[i], statement.ClosingStores);
            if (statement.DisplacedGroupId is EntityId group)
                world.Population.DisplaceHousehold(updated.Site.LocalityId, group);
            accounts[i] = updated;
        }
        foreach (var entry in batch.Assessments) world.Administration.CommitRevenue(entry);
        if (batch.Assessments.Count > 0) world.Administration.SealPeriod();
        if (batch.Works.Count > 0) world.Construction.Commit(batch.Works);
        world.Progression.SealPeriod(receipt.Period);
        if (batch.Levies is not null) world.Levies.Commit(batch.Levies, receipt.Period);
        if (batch.Training is not null) world.Training.Commit(batch.Training);
        civilianTraffic.Clear();
        treasury.Clear();
        foreach (var (id, balance) in batch.Balances) treasury.Add(id, balance);
        closings.Add(receipt);
        next = following;
    }
}
