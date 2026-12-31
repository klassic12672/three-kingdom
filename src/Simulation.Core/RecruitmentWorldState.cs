using System.Diagnostics.CodeAnalysis;

namespace Simulation.Core;

public sealed partial class RecruitmentWorldState : IAuthoritativeRecruitmentQuery
{
    private readonly WorldState world;
    private readonly RecruitmentWorldSnapshot rules;
    private readonly Dictionary<EntityId, GeneralCommandProfile> profiles = [];
    private readonly Dictionary<EntityId, int> typeIndexes = [];

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    // Immutable limits must be ready before the army register replays
    // historical assignments. Bind the IDs only after the rosters validate.
    internal RecruitmentWorldState(RecruitmentWorldSnapshot snapshot, WorldState world, CampaignCalendar? armyStart)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: RecruitmentSystem.Version, Catalog.ContractVersion: RecruitmentSystem.Version,
            Catalog.Types: not null, Catalog.Generals: not null }, "Missing or unsupported recruitment register.");
        if (snapshot.Started is not { } start)
        {
            Require(snapshot.Catalog is { Types.Count: 0, Generals.Count: 0 }, "An inactive catalog must be empty.");
            rules = RecruitmentWorldSnapshot.Empty;
            return;
        }
        Require(start.Date.IsValid && start.TurnIndex >= 0 && armyStart?.TurnIndex <= start.TurnIndex
            && start.TurnIndex <= world.Calendar.TurnIndex, "Recruitment rules require an army register.");
        long turns = world.Calendar.TurnIndex - start.TurnIndex;
        Require(turns <= 3_652_059 && world.Calendar.Date.DaysSince(start.Date)
            == turns / 2 * 7 + turns % 2 * start.DaysInCurrentTurn, "Invalid recruitment start date.");
        snapshot.Catalog.Validate();
        rules = snapshot.Canonicalize();
        foreach (var profile in rules.Catalog.Generals) profiles.Add(profile.GeneralId, profile);
        for (int i = 0; i < rules.Catalog.Types.Count; i++) typeIndexes.Add(rules.Catalog.Types[i].TypeId, i);
    }

    internal void ValidateBindings(ArmyWorldSnapshot armies, ProgressionCatalog research)
    {
        if (rules.Started is null) return;
        var wings = armies.Armies.SelectMany(a => a.Contingents).ToArray();
        var generals = wings.Select(c => c.GeneralId).ToHashSet();
        var grants = research.Nodes.SelectMany(n => n.Unlocks.Select(g => (n.Track, Grant: g))).ToHashSet();

        var standing = wings.SelectMany(c => c.Units).Select(u => u.UnitId).ToHashSet();
        bool Defined(RecruitmentRequirement r) => !standing.Contains(r.Grant.Id) && grants.Contains((
            r.Scope == ResearchScope.Family ? ResearchTrack.Legacy : ResearchTrack.Institutional, r.Grant));
        foreach (var profile in profiles.Values)
        {
            Require(generals.Contains(profile.GeneralId), "Command profile has no assigned contingent.");
            foreach (var permission in profile.Permissions)
            {
                Require(permission.AptitudeId is not { } skill || world.Characters.HasAptitudeDefinition(skill),
                    "The ability is not a registered aptitude.");
                Require(permission.Unlock is not { } unlock || Defined(unlock), "Unknown general research exception.");
            }
        }
        foreach (var type in rules.Catalog.Types)
            Require(type.Requirements.All(Defined), "Unknown recruitment capability or incorrect research track.");
        foreach (var unit in wings.SelectMany(c => c.Units))
            Require(!typeIndexes.TryGetValue(unit.TypeId, out int index) || rules.Catalog.Types[index].Category == unit.Category,
                "A standing unit and its recruitment type use different categories.");
    }

    public RecruitmentWorldSnapshot CaptureSnapshot() => rules;

    private static CommandCapacity Capacity(GeneralCommandProfile profile, ContingentState wing) =>
        new(wing.Units.Count, profile.UnitLimit, wing.Units.Sum(u => u.Manpower), profile.ManpowerLimit);

    internal sealed record CommandLimit(EntityId GeneralId, int UnitLimit, int ManpowerLimit);
    internal sealed record AssignmentLimits(CampaignCalendar Start, IReadOnlyList<CommandLimit> Limits);

    // Reorganization moves existing personnel. Admission rules and facilities
    // apply to new recruitment only. A reduced command may shed an excess or
    // make a neutral exchange, but neither limit can be exceeded further.
    internal AssignmentLimits? CheckAssignment(ArmyState before, ArmyState after, CampaignDate when)
    {
        if (rules.Started is not { } start || when.CompareTo(start.Date) < 0) return null;
        List<CommandLimit> limits = [];
        for (int i = 0; i < before.Contingents.Count; i++)
        {
            var wing = before.Contingents[i];
            var next = after.Contingents[i];
            if (ReferenceEquals(wing, next) || !profiles.TryGetValue(wing.GeneralId, out var profile)) continue;
            var old = Capacity(profile, wing);
            var current = Capacity(profile, next);
            Require(current.Units <= Math.Max(old.Units, profile.UnitLimit)
                && current.Manpower <= Math.Max(old.Manpower, profile.ManpowerLimit),
                "The assignment exceeds the general's command capacity.");
            limits.Add(new(wing.GeneralId, profile.UnitLimit, profile.ManpowerLimit));
        }
        return limits.Count == 0 ? null : new(start, limits.AsReadOnly());
    }
}
