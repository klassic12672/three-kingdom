using Simulation.Core;

namespace Game.Application;

public sealed record LocalityEconomyView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId FactionId, EntityId LocalityId,
    EntityId SeatId, long People, long RegisteredHouseholds, long RefugeeHouseholds, long SkilledLabor,
    int PublicOrder, int Health, int FoodSecurity, int LocalAcceptance, long Stores,
    int FarmPlots, int Workshops, int MarketStalls, EntityId? TradeRouteId,
    long Revision, int TaxPermille, bool FundRelief, int ShortageDays, long Treasury,
    LocalityStatement? LastStatement);

/// <summary>Private fiscal report for the current executive at an unoccupied census seat.</summary>
public sealed class LocalityEconomyQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly PopulationQuery population = new(world, initialControlledCharacterId);
    private CachedReport? cached;

    public LocalityEconomyView? Read(EntityId localityId)
    {
        // PopulationQuery rechecks the live character, condition, controller and mandate.
        if (population.Read(localityId) is not { Occupied: false } census
            || world.Population.GetSeat(localityId) is not { } seat
            || world.Economy.GetLocality(localityId) is not { } account)
        {
            cached = null;
            return null;
        }

        // Another locality can pay into or draw from the same faction treasury.
        var treasury = world.Economy.GetTreasury(census.FactionId);
        if (cached is { } prior && ReferenceEquals(prior.Census, census)
            && prior.Account == account && prior.View.Treasury == treasury)
            return prior.View;

        var site = account.Site;
        var statement = account.LastStatement is { Occupied: false } last
            && last.ControllerId == census.FactionId ? last : null;
        var view = new LocalityEconomyView(Version, census.ControlledCharacterId, census.FactionId, localityId,
            seat.StopId, census.People, census.RegisteredHouseholds, census.RefugeeHouseholds, census.SkilledLabor,
            census.PublicOrder, census.Health, census.FoodSecurity, seat.LocalAcceptance, seat.Stores,
            site.FarmPlots, site.Workshops, site.MarketStalls, site.TradeRouteId,
            account.Revision, account.TaxPermille, account.FundRelief, account.ShortageDays, treasury, statement);
        cached = new(census, account, view);
        return view;
    }

    private sealed record CachedReport(PopulationView Census, LocalityEconomy Account, LocalityEconomyView View);
}
