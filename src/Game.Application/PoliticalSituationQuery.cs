using Simulation.Core;

namespace Game.Application;

public sealed record PoliticalGroup(EntityId Id, EntityId NameKey);

public sealed record PoliticalServiceView(
    PoliticalGroup Faction, EntityId CharacterId, PoliticalServiceStatus Status, long Revision);

public sealed record PoliticalSituationView(
    int ContractVersion,
    EntityId ControlledCharacterId,
    PoliticalGroup? Allegiance,
    PoliticalGroup? Subfaction,
    IReadOnlyList<EntityId> RetinueMembers,
    IReadOnlyList<ServicePrincipalReference> PersonalEmployers,
    IReadOnlyList<PoliticalServiceView> PersonalService,
    IReadOnlyList<PoliticalServiceView> ServiceAsFactionLeader);

/// <summary>Only the current character and the faction they personally lead are in scope.</summary>
public sealed class PoliticalSituationQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);

    public PoliticalSituationView? Read()
    {
        if (!observer.TryGetControlledCharacterId(out var actor)
            || !observer.TryGetCharacter(actor, out var profile)
            || profile.VitalStatus != CharacterVitalStatus.Alive)
        {
            return null;
        }

        var politics = world.Politics;
        var affiliation = politics.GetMembership(actor);
        var faction = affiliation is null ? null : politics.GetFaction(affiliation.FactionId);
        var bloc = affiliation?.SubfactionId is EntityId id ? politics.GetSubfaction(id) : null;
        var own = politics.GetCurrentServices(actor);
        var led = faction?.LeaderCharacterId == actor ? politics.GetFactionServices(faction.FactionId) : [];

        PoliticalServiceView Project(ServiceRelationship service) => new(
            new(service.FactionId, politics.GetFaction(service.FactionId)!.NameKey),
            service.CharacterId, service.Status, service.Revision);

        return new(Version, actor,
            faction is null ? null : new(faction.FactionId, faction.NameKey),
            bloc is null ? null : new(bloc.SubfactionId, bloc.NameKey),
            Array.AsReadOnly(world.Careers.RetinueMemberships
                .Where(m => m.LeaderCharacterId == actor && m.IsActive)
                .Select(m => m.MemberCharacterId).Order().ToArray()),
            Array.AsReadOnly(world.Careers.EmploymentTenures
                .Where(t => t.EmployeeCharacterId == actor && t.IsActive)
                .Select(t => t.Employer).Distinct().OrderBy(e => e.Kind).ThenBy(e => e.PrincipalId).ToArray()),
            Array.AsReadOnly(own.Select(Project).ToArray()),
            Array.AsReadOnly(led.Select(Project).ToArray()));
    }
}
