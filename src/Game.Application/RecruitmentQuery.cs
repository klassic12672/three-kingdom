using Simulation.Core;

namespace Game.Application;

public sealed record RecruitmentTypeView(
    EntityId TypeId, EntityId NameKey, UnitCategory Category, EntityId CultureId, int Manpower,
    FacilityKind? RequiredFacility, IReadOnlyList<RecruitmentRequirement> Requirements,
    CategoryPermission? Permission, RecruitmentAccess BaseAccess, RecruitmentAccess EffectiveAccess, EntityId AccessKey,
    int BaseTrainingDays, int? TrainingDays, bool Permitted, IReadOnlyList<RecruitmentBlock> Blocks);

public sealed record RecruitmentView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId ArmyId, EntityId ArmyNameKey,
    EntityId ContingentId, EntityId GeneralId, EntityId GeneralNameKey, EntityId FactionId,
    EntityId? LocalityId, EntityId? LocalityNameKey, long ArmyRevision,
    CommandCapacity Capacity, IReadOnlyList<RecruitmentTypeView> Types);

/// <summary>Private forecast for one serving general. Reading it never places a recruitment order.</summary>
public sealed class RecruitmentQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private readonly Dictionary<(EntityId Army, EntityId General),
        (RecruitmentOptions Source, bool Director, RecruitmentView View)> cache = [];

    public RecruitmentView? Read(EntityId armyId, EntityId generalId)
    {
        var key = (armyId, generalId);
        if (!armyId.IsValid || !generalId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Armies.CanInspect(armyId, actor)
            || world.Recruitment.GetOptions(armyId, generalId) is not { } options)
        {
            cache.Remove(key);
            return null;
        }

        // Control, research and local conditions can change independently of the roster revision.
        bool director = world.Progression.CanDirect(options.FactionId, actor);
        if (cache.TryGetValue(key, out var previous) && ReferenceEquals(previous.Source, options)
            && previous.Director == director && previous.View.ControlledCharacterId == actor)
            return previous.View;

        var roster = world.Armies.GetArmy(armyId);
        if (roster is null || !world.Characters.TryGetCharacterProfile(generalId, out var general)) return null;
        EntityId? localityName = options.LocalityId is { } id && world.Geography.Graph.TryGetLocality(id, out var place)
            ? place.NameKey : null;
        var view = new RecruitmentView(Version, actor, armyId, roster.NameKey, options.ContingentId,
            generalId, general.NameKey, options.FactionId, options.LocalityId, localityName, options.ArmyRevision,
            options.Capacity, Array.AsReadOnly(options.Types.Select(t => Project(t, director)).ToArray()));
        cache[key] = (options, director, view);
        return view;
    }

    private static RecruitmentTypeView Project(RecruitmentAssessment assessment, bool director)
    {
        // An officer may know the required capability without knowing whether another
        // branch ever learned it. Expose suspension only to the faction's own director.
        var blocks = assessment.Blocks.Select(b => b.Issue == RecruitmentIssue.CapabilitySuspended
            && (!director || b.Requirement?.Scope != ResearchScope.Faction)
                ? new RecruitmentBlock(RecruitmentIssue.CapabilityRequired, b.Requirement) : b);
        var type = assessment.Type;
        return new(type.TypeId, type.NameKey, type.Category, type.CultureId, type.Manpower,
            type.RequiredFacility, Array.AsReadOnly(type.Requirements.ToArray()),
            assessment.Permission, assessment.BaseAccess, assessment.EffectiveAccess, assessment.AccessKey, type.TrainingDays,
            assessment.TrainingDays, assessment.Permitted, Array.AsReadOnly(blocks.ToArray()));
    }
}
