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
    }

    private sealed record Batch(
        LocalityEconomy[] Accounts, Dictionary<EntityId, long> Balances, EconomyClosedEventPayload Receipt);

    private readonly Dictionary<EntityId, long> civilianTraffic = [];

    internal void RecordTraffic(EntityId road, CampaignDate date, long people)
    {
        if (started.HasValue && date.CompareTo(started.Value.Date) >= 0)
            civilianTraffic[road] = civilianTraffic.GetValueOrDefault(road) + people;
    }

    private Output Produce(int index, int days, PopulationSeat seat)
    {
        var account = accounts[index];
        var site = account.Site;
        var inputs = world.Population.ProductionInputs(site.LocalityId);
        long fields = Math.Min(site.FarmPlots, inputs.Registered);
        long workshops = Math.Min(site.Workshops, inputs.Skilled);
        int efficiency = Math.Max(0, Math.Min(inputs.Health, seat.LocalAcceptance) - (seat.Occupied ? 250 : 0));
        long crop = fields * days * efficiency * (2_000 - account.TaxPermille) + account.HarvestRemainder;
        long harvest = Math.Min(long.MaxValue - seat.Stores, crop / 2_000_000);
        Int128 needs = (Int128)inputs.People * days + account.DemandRemainder;

        long capacity = 0;
        int other = partners[index];
        if (other >= 0 && seat.ControllerId is EntityId owner && !seat.Occupied
            && holders[other] == (owner, false))
        {
            capacity = world.Geography.CivilianCapacity(site.TradeRouteId!.Value, seat.StopId, seatIds[other], owner);
        }
        // Household movement gets first use. Each market can use at most half
        // of the remaining capacity. The rest can carry purchased relief grain.
        long traffic = site.TradeRouteId is EntityId road ? civilianTraffic.GetValueOrDefault(road) : 0;
        long remaining = Math.Max(0, capacity * days - traffic);
        long offers = Math.Min(inputs.Registered, site.MarketStalls) + workshops;
        long sales = Math.Min(remaining / 2, Math.Min(Math.Min(offers, site.MarketStalls), capacity / 2) * days);
        long tax = sales * account.TaxPermille + account.TaxRemainder;
        return new()
        {
            Seat = seat, Harvest = harvest, Available = seat.Stores + harvest,
            HarvestCarry = (int)(crop % 2_000_000), Demand = (long)(needs / 10), DemandCarry = (int)(needs % 10),
            NeedsFractionalCover = needs % 10 != 0 && inputs.People > 0,
            Crafts = workshops * days, Sales = sales, Capacity = remaining,
            Taxes = tax / 1000, TaxCarry = (int)(tax % 1000), Vulnerable = inputs.LargestGroup,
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
        var output = new Output[accounts.Length];
        var balances = new Dictionary<EntityId, long>(treasury);
        int days = period.DaysInCurrentTurn;
        for (int i = 0; i < accounts.Length; i++)
        {
            var seat = read(seatIds[i]);
            Require(holders[i] == (seat.ControllerId, seat.Occupied), "Unexpected economic control change.");
            output[i] = Produce(i, days, seat);
        }
        BuyRelief(output, balances, At(period).Date);

        var result = new LocalityEconomy[accounts.Length];
        long harvest = 0, consumed = 0, deficit = 0, taxes = 0, bought = 0;
        int displaced = 0;
        for (int i = 0; i < result.Length; i++)
        {
            ref readonly var row = ref output[i];
            var account = accounts[i];
            long available = row.Available + row.Received - row.Sent;
            long eaten = Math.Min(row.Demand, available);
            long shortfall = row.Demand - eaten;
            // Tiny settlements may owe less than one unit for a whole turn.
            // Require one remaining unit to cover a resident fraction, without
            // consuming it until a full unit has accrued.
            int hunger = available >= row.Cover ? 0 : account.ShortageDays + days;
            EntityId? affected = null;
            if (hunger >= 7)
            {
                hunger -= 7;
                affected = row.Vulnerable;
                if (affected.HasValue) displaced++;
            }
            if (row.Taxes > 0)
            {
                var owner = row.Seat.ControllerId!.Value;
                balances[owner] = checked(balances.GetValueOrDefault(owner) + row.Taxes);
            }
            var statement = new LocalityStatement(period, row.Seat.ControllerId, row.Seat.Occupied, row.Seat.Stores,
                row.Harvest, row.Crafts, row.Sales, row.Taxes, row.Demand, eaten, shortfall, row.Received, row.Sent,
                available - eaten, affected, account.TaxPermille, account.FundRelief);
            result[i] = account with
            {
                LastStatement = statement, ShortageDays = hunger, HarvestRemainder = row.HarvestCarry,
                DemandRemainder = row.DemandCarry, TaxRemainder = row.TaxCarry,
            };
            harvest += row.Harvest;
            consumed += eaten;
            deficit += shortfall;
            taxes += row.Taxes;
            bought += row.Received;
        }

        var canonical = new { Sites = result, Funds = balances.OrderBy(p => p.Key).ToArray() };
        string digest = Convert.ToHexStringLower(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(canonical, CanonicalJson.Options)));
        return new(result, balances, new(EconomySystem.Version, period, harvest, consumed, deficit, taxes, bought,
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
        civilianTraffic.Clear();
        treasury.Clear();
        foreach (var (id, balance) in batch.Balances) treasury.Add(id, balance);
        closings.Add(receipt);
        next = following;
    }
}
