using Simulation.Core;

namespace Game.Application;

public sealed record ContingentSummary(
    EntityId ContingentId, EntityId GeneralId, EntityId GeneralNameKey, bool GeneralAvailable,
    int UnitCount, int Manpower, long AuthorizedStrength, int Equipped, int ReadinessPermille);

public sealed record ArmyOrganizationView(
    int ContractVersion, EntityId ControlledCharacterId, ArmyStatus Status,
    IReadOnlyList<ContingentSummary> Contingents, int UnitCount, long AuthorizedStrength,
    int Equipped, int ReadinessPermille);

/// <summary>The acting executive and commander can inspect the standing army under its current flag.</summary>
public sealed class ArmyOrganizationQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private readonly Dictionary<EntityId, ArmyOrganizationView> cache = [];

    public ArmyOrganizationView? Read(EntityId armyId)
    {
        // A change of government, custody or player continuity can revoke access
        // even when no unit changed its assignment.
        if (!armyId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Armies.CanInspect(armyId, actor) || world.Armies.GetStatus(armyId) is not { } status)
        {
            cache.Remove(armyId);
            return null;
        }
        if (cache.TryGetValue(armyId, out var previous) && previous.ControlledCharacterId == actor
            && ReferenceEquals(status, previous.Status)) return previous;

        // The domain supplies immutable unit and readiness records. Weight by
        // actual manpower and round only after summing the whole formation.
        var readiness = status.Readiness.ToDictionary(r => r.UnitId, r => r.ReadinessPermille);
        var totals = new List<ContingentSummary>(status.Roster.Contingents.Count);
        long armyScore = 0;
        foreach (var contingent in status.Roster.Contingents)
        {
            if (!world.Characters.TryGetCharacterProfile(contingent.GeneralId, out var general)) return null;
            int manpower = 0, equipped = 0;
            long authorized = 0, score = 0;
            foreach (var unit in contingent.Units)
            {
                manpower += unit.Manpower;
                equipped += unit.Equipment.Equipped;
                authorized += unit.AuthorizedStrength;
                score += (long)unit.Manpower * readiness[unit.UnitId];
            }
            totals.Add(new(contingent.ContingentId, contingent.GeneralId, general.NameKey,
                !status.UnavailableGenerals.Contains(contingent.GeneralId), contingent.Units.Count,
                manpower, authorized, equipped, (int)(score / manpower)));
            armyScore += score;
        }

        return cache[armyId] = new(Version, actor, status, totals.AsReadOnly(), totals.Sum(c => c.UnitCount),
            totals.Sum(c => c.AuthorizedStrength), totals.Sum(c => c.Equipped), (int)(armyScore / status.StandingStrength));
    }
}
