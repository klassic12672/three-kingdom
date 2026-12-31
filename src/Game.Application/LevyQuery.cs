using Simulation.Core;

namespace Game.Application;

public sealed record LevyStatementView(
    CampaignCalendar Period, int Raised, int StoresSpent, int RationsConsumedTenths, int RationsLostTenths,
    int Killed, int Captured, int Repatriated, int Returned, LevyRelease Release,
    int StoresRaided, bool HouseholdsDisplaced, bool Fought);

public sealed record LevyView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId LocalityId, EntityId NameKey, EntityId LabelKey,
    EntityId SeatId, EntityId GroupId, EntityId ArmyId, int Capacity, long Revision, LevyOptions Options,
    int Active, int Ready, int RationTenths, int UnfedDays, long Killed, int Captives, LevyStatementView? LastStatement);

/// <summary>Local manpower and provisions visible under the controlled character's current levy mandate.</summary>
public sealed class LevyQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private (LocalLevy? Source, LevyView? View) cached;

    public LevyView? Read(EntityId localityId)
    {
        // Appointment, grant, controller, captivity and player continuity can change between orders.
        if (!localityId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || world.Levies.Options(localityId, actor) is not { } options
            || world.Levies.GetLocality(localityId) is not { } levy
            || world.Population.GetSeat(localityId) is not { } seat
            || !world.Geography.Graph.TryGetLocality(localityId, out var locality))
        {
            cached = default;
            return null;
        }

        // A shipment or a household movement can change capacity with no levy order.
        if (cached.Source == levy && cached.View is { } prior && prior.ControlledCharacterId == actor
            && prior.Options == options && prior.SeatId == seat.StopId)
            return prior;

        var site = levy.Site;
        var view = new LevyView(Version, actor, localityId, locality.NameKey, locality.LabelKey, seat.StopId,
            site.GroupId, site.ArmyId, site.Capacity, levy.Revision, options, levy.Active, levy.Ready,
            levy.RationTenths, levy.UnfedDays, options.FactionDeaths, levy.Captives,
            options.CanReadStatement ? Project(levy.LastStatement) : null);
        cached = (levy, view);
        return view;
    }

    // An authorized officer may inspect the consequences without receiving another
    // lineage's identity, the war journal or the rest of the household register.
    private static LevyStatementView? Project(LevyStatement? s) => s is null ? null : new(s.Period,
        s.Raised, s.StoresSpent, s.RationsConsumedTenths, s.RationsLostTenths, s.Killed, s.Captured,
        s.Repatriated, s.Returned, s.Release, s.StoresRaided, s.DisplacedGroupId.HasValue, s.BattleId.HasValue);
}
