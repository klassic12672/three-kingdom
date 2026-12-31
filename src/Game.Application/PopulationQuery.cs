using Simulation.Core;

namespace Game.Application;

public sealed record PopulationView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId FactionId, EntityId LocalityId,
    EntityId SeatId, bool Occupied, long Revision, long RegisteredHouseholds, long RefugeeHouseholds,
    long People, long Refugees, long MilitaryAge, long SkilledLabor, long LocalElites,
    int PublicOrder, int Health, int FoodSecurity, IReadOnlyList<PopulationGroup> Groups);

/// <summary>Private household register of the acting executive at the designated census seat.</summary>
public sealed class PopulationQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private CachedRegister? cached;

    public PopulationView? Read(EntityId localityId)
    {
        // A coup, succession or capture can change access without moving a single household.
        if (!localityId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition is not { VitalStatus: CharacterVitalStatus.Alive,
                CustodyStatus: CharacterCustodyStatus.Free, IsIncapacitated: false }
            || world.Population.GetSeat(localityId) is not { ControllerId: EntityId faction } seat
            || world.Wars.GetExecutive(faction) != actor
            || world.Population.GetLocality(localityId) is not { } population)
        {
            cached = null;
            return null;
        }

        // The immutable summary also reflects food security as the live depot changes.
        if (cached is { } prior && prior.View.ControlledCharacterId == actor
            && prior.Seat == seat && ReferenceEquals(prior.Population, population))
            return prior.View;

        var view = new PopulationView(Version, actor, faction, localityId, seat.StopId, seat.Occupied,
            population.Revision, population.RegisteredHouseholds, population.RefugeeHouseholds,
            population.People, population.Refugees, population.MilitaryAge, population.SkilledLabor,
            population.LocalElites, population.PublicOrder, population.Health, population.FoodSecurity,
            Array.AsReadOnly(population.Groups.ToArray()));
        cached = new(seat, population, view);
        return view;
    }

    private sealed record CachedRegister(PopulationSeat Seat, LocalityPopulation Population, PopulationView View);
}
