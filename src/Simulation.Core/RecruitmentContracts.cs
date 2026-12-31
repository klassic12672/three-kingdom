using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class RecruitmentSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.recruitment";
    public const int MaximumTypes = 512;
    public const int MaximumGenerals = 4096;
    public const int MaximumDays = 365;
    public const int MaximumRequirements = 16;

    public static EntityId AccessKey(RecruitmentAccess access) => new($"loc:recruitment/access/{access.ToString().ToLowerInvariant()}");
    public static EntityId IssueKey(RecruitmentIssue issue) => new($"loc:recruitment/issue/{issue.ToString().ToLowerInvariant()}");
}

public enum RecruitmentAccess { Normal = 1, Penalized, Forbidden, Unlockable }
public enum ResearchScope { Faction = 1, Subfaction, Family }
public enum RecruitmentIssue
{
    CommanderUnavailable = 1, GeneralUnavailable, ArmyCommitted, Marching, NoSeat, ForeignControl, Occupied,
    CategoryForbidden, CultureRestricted, NoLocalRecruits, FacilityRequired, UnlockRequired,
    CapabilityRequired, CapabilitySuspended, UnitLimit, ManpowerLimit,
}

// A research grant is an explicit scoped capability, never the type or ID of
// a standing unit. A category exception cannot bypass mandatory type gates.
public sealed record RecruitmentRequirement(ResearchScope Scope, Capability Grant);

public sealed record RecruitmentType(
    EntityId TypeId, EntityId NameKey, UnitCategory Category, EntityId CultureId, int Manpower,
    int TrainingDays, [property: JsonRequired] FacilityKind? RequiredFacility,
    IReadOnlyList<RecruitmentRequirement> Requirements);

public sealed record CategoryPermission(
    UnitCategory Category, RecruitmentAccess Access, [property: JsonRequired] int ExtraTrainingDays,
    IReadOnlyList<EntityId> Cultures, [property: JsonRequired] EntityId? AptitudeId,
    [property: JsonRequired] RecruitmentRequirement? Unlock);

public sealed record GeneralCommandProfile(
    EntityId GeneralId, int UnitLimit, int ManpowerLimit, IReadOnlyList<CategoryPermission> Permissions);

public sealed partial record RecruitmentCatalog(
    int ContractVersion, IReadOnlyList<RecruitmentType> Types, IReadOnlyList<GeneralCommandProfile> Generals);

public sealed record RecruitmentWorldSnapshot(
    int ContractVersion, [property: JsonRequired] CampaignCalendar? Started, RecruitmentCatalog Catalog)
{
    public static RecruitmentWorldSnapshot Empty { get; } = new(RecruitmentSystem.Version, null,
        new(RecruitmentSystem.Version, [], []));

    public static RecruitmentWorldSnapshot Open(CampaignCalendar start, RecruitmentCatalog catalog) =>
        new(RecruitmentSystem.Version, start, catalog);

    public RecruitmentWorldSnapshot Canonicalize() => this with { Catalog = Catalog.Canonicalize() };
}

public sealed record CommandCapacity(int Units, int UnitLimit, int Manpower, int ManpowerLimit)
{
    public int FreeSlots => Math.Max(0, UnitLimit - Units);
    public int FreeManpower => Math.Max(0, ManpowerLimit - Manpower);
    public bool OverCapacity => Units > UnitLimit || Manpower > ManpowerLimit;
}

public sealed record RecruitmentBlock(RecruitmentIssue Issue,
    RecruitmentRequirement? Requirement = null, FacilityKind? Facility = null, EntityId? AptitudeId = null)
{
    public EntityId ReasonKey => RecruitmentSystem.IssueKey(Issue);
}

public sealed record RecruitmentAssessment(RecruitmentType Type, RecruitmentAccess BaseAccess,
    RecruitmentAccess EffectiveAccess, int? TrainingDays, IReadOnlyList<RecruitmentBlock> Blocks)
{
    public CategoryPermission? Permission { get; init; }
    public bool Permitted => Blocks.Count == 0;
    public EntityId AccessKey => RecruitmentSystem.AccessKey(EffectiveAccess);
}

public sealed record RecruitmentOptions(EntityId ArmyId, EntityId ContingentId, EntityId GeneralId, EntityId FactionId,
    EntityId? LocalityId, long ArmyRevision, CommandCapacity Capacity, IReadOnlyList<RecruitmentAssessment> Types);

public interface IAuthoritativeRecruitmentQuery
{
    RecruitmentOptions? GetOptions(EntityId armyId, EntityId generalId);
    RecruitmentAssessment? Assess(EntityId armyId, EntityId generalId, EntityId typeId);
}
