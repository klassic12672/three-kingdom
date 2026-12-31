using static Simulation.Core.RecruitmentAccess;

namespace Simulation.Core;

public sealed partial record RecruitmentCatalog
{
    public void Validate()
    {
        if (ContractVersion != RecruitmentSystem.Version
            || Types is not { Count: >= 1 and <= RecruitmentSystem.MaximumTypes }
            || Generals is not { Count: >= 1 and <= RecruitmentSystem.MaximumGenerals })
            throw new SimulationValidationException("Invalid recruitment catalog version or size.");

        HashSet<EntityId> types = [], generals = [];
        foreach (var type in Types)
        {
            if (type is not { Manpower: > 0, TrainingDays: >= 1 and <= RecruitmentSystem.MaximumDays,
                    Requirements.Count: <= RecruitmentSystem.MaximumRequirements }
                || !Is(type.TypeId, "unit_type:") || !types.Add(type.TypeId) || !Is(type.NameKey, "loc:")
                || !Is(type.CultureId, "culture:") || !Enum.IsDefined(type.Category)
                || type.RequiredFacility is { } facility && !Enum.IsDefined(facility)
                || !type.Requirements.All(Valid) || type.Requirements.Distinct().Count() != type.Requirements.Count)
                throw new SimulationValidationException("Malformed or duplicate recruitment type.");
        }
        foreach (var profile in Generals)
        {
            if (profile is not { UnitLimit: >= 1 and <= ArmySystem.UnitsPerGeneral,
                    ManpowerLimit: > 0, Permissions: not null }
                || !Is(profile.GeneralId, "character:") || !generals.Add(profile.GeneralId))
                throw new SimulationValidationException("Invalid general, duplicate profile or invalid command limit.");
            HashSet<UnitCategory> categories = [];
            foreach (var rule in profile.Permissions)
            {
                if (rule is not { Cultures: not null } || !Enum.IsDefined(rule.Category) || !categories.Add(rule.Category)
                    || rule.Cultures.Any(id => !Is(id, "culture:")) || rule.Cultures.Distinct().Count() != rule.Cultures.Count
                    || rule.AptitudeId is { } skill && !Is(skill, "aptitude:")
                    || rule.Unlock is not null && !Valid(rule.Unlock) || !ValidTerms(rule))
                    throw new SimulationValidationException("Invalid category permission or conflicting training terms.");
            }
        }
    }

    private static bool Is(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    private static bool Valid(RecruitmentRequirement requirement) =>
        requirement is { Grant: { } grant } && Enum.IsDefined(requirement.Scope) && Enum.IsDefined(grant.Kind)
        && Is(grant.Id, grant.Kind.ToString().ToLowerInvariant() + ":");

    private static bool ValidTerms(CategoryPermission rule) => rule.Access switch
    {
        Normal or Forbidden => rule is { ExtraTrainingDays: 0, Unlock: null, AptitudeId: null },
        Penalized => rule.ExtraTrainingDays is >= 1 and <= RecruitmentSystem.MaximumDays,
        Unlockable => rule is { ExtraTrainingDays: 0, Unlock: not null },
        _ => false,
    };

    public RecruitmentCatalog Canonicalize() => this with
    {
        Types = Array.AsReadOnly(Types.OrderBy(t => t.TypeId).Select(t => t with
        {
            Requirements = Array.AsReadOnly(t.Requirements.OrderBy(r => r.Scope).ThenBy(r => r.Grant.Id).ToArray()),
        }).ToArray()),
        Generals = Array.AsReadOnly(Generals.OrderBy(g => g.GeneralId).Select(g => g with
        {
            Permissions = Array.AsReadOnly(g.Permissions.OrderBy(r => r.Category).Select(r => r with
            {
                Cultures = Array.AsReadOnly(r.Cultures.Order().ToArray()),
            }).ToArray()),
        }).ToArray()),
    };
}
