using static Simulation.Core.RecruitmentAccess;
using static Simulation.Core.RecruitmentIssue;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class RecruitmentDecisionTests
{
    internal static readonly EntityId Han = new("culture:test/han");
    internal static readonly EntityId River = new("culture:test/river");
    internal static readonly EntityId Deputy = War.Witness(War.A);
    internal static readonly RecruitmentType Spears = new(new("unit_type:test/spears"), new("loc:test/spears"),
        UnitCategory.SpearInfantry, Han, 10, 14, null, []);
    internal static readonly RecruitmentType Bows = new(new("unit_type:test/bows"), new("loc:test/bows"),
        UnitCategory.Archers, Han, 12, 21, null, []);
    internal static readonly CategoryPermission Standard = new(Spears.Category, Normal, 0, [], null, null);
    internal static readonly RecruitmentRequirement Drill = new(ResearchScope.Faction,
        new(CapabilityKind.Doctrine, new("doctrine:test/levy_drill")));

    internal static RecruitmentCatalog Catalog(int unitLimit = 6, int manpowerLimit = 1800) =>
        new(1, [Spears], [new(War.CommanderA, unitLimit, manpowerLimit, [Standard]),
            new(Deputy, 6, 1800, [Standard with { Access = Penalized, ExtraTrainingDays = 7 }])]);

    internal static CampaignSimulation Enable(CampaignSimulation sim, RecruitmentCatalog catalog)
    {
        var snapshot = sim.World.CaptureSnapshot();
        return new(WorldState.Restore(snapshot with
        {
            Recruitment = RecruitmentWorldSnapshot.Open(snapshot.Calendar, catalog),
        }));
    }

    internal static CampaignSimulation Standing() => Army.Enable(Pop.Open(War.Initial(1800).World.CaptureSnapshot()),
        Army.Build(War.A, 1800, 3, 2, 1));

    internal static CampaignSimulation Create(int unitLimit = 6, int manpowerLimit = 1800) =>
        Enable(Standing(), Catalog(unitLimit, manpowerLimit));

    internal static RecruitmentOptions Options(CampaignSimulation sim) =>
        Assert.IsType<RecruitmentOptions>(sim.World.Recruitment.GetOptions(War.ArmyA, War.CommanderA));

    internal static RecruitmentAssessment Evaluate(CampaignSimulation sim) =>
        Assert.IsType<RecruitmentAssessment>(sim.World.Recruitment.Assess(War.ArmyA, War.CommanderA, Spears.TypeId));

    internal static RecruitmentCatalog WithRule(CategoryPermission rule, params RecruitmentType[] types) =>
        new(1, types, [new(War.CommanderA, 6, 1800, [rule])]);

    internal static RecruitmentBlock Block(RecruitmentAssessment result, RecruitmentIssue issue)
    {
        Assert.False(result.Permitted);
        Assert.Null(result.TrainingDays);
        var block = Assert.Single(result.Blocks, b => b.Issue == issue);
        Assert.Equal(RecruitmentSystem.IssueKey(issue), block.ReasonKey);
        return block;
    }

    [Fact]
    public void AnArmyRequiresAnExplicitProfileForThisGeneralAndARegisteredType()
    {
        var empty = Standing();
        Assert.Null(empty.World.Recruitment.GetOptions(War.ArmyA, War.CommanderA));
        Assert.Null(empty.World.Recruitment.Assess(War.ArmyA, War.CommanderA, Spears.TypeId));
        var sim = Create();
        var rules = sim.World.Recruitment;
        Assert.Null(rules.GetOptions(War.ArmyB, War.CommanderA));
        Assert.Null(rules.GetOptions(War.ArmyA, War.Gatekeeper(War.A)));
        Assert.Null(rules.GetOptions(default, default));
        Assert.Null(rules.Assess(War.ArmyA, War.CommanderA, default));
        Assert.Null(rules.Assess(War.ArmyA, War.CommanderA, Bows.TypeId));
        Assert.Null(rules.Assess(War.ArmyA, War.CommanderA, Army.Roster(sim).Contingents[0].Units[1].UnitId));
        Assert.Null(rules.Assess(War.ArmyB, War.CommanderA, Spears.TypeId));
    }

    [Fact]
    public void IdenticalTypeHasDifferentTermsUnderTwoGeneralsAndPreflightSpendsNothing()
    {
        var sim = Create();
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var report = Options(sim);
        Assert.Equal(War.ArmyA, report.ArmyId);
        Assert.Equal(War.A, report.FactionId);
        Assert.Equal(War.CommanderA, report.GeneralId);
        Assert.Equal(Army.Roster(sim).Contingents[0].ContingentId, report.ContingentId);
        Assert.Equal(Pop.L1, report.LocalityId);
        Assert.Equal(0, report.ArmyRevision);
        Assert.Equal(new CommandCapacity(3, 6, 900, 1800), report.Capacity);
        var normal = Evaluate(sim);
        Assert.Equal(Normal, normal.BaseAccess);
        Assert.Equal(Normal, normal.EffectiveAccess);
        Assert.Equal(RecruitmentSystem.AccessKey(Normal), normal.AccessKey);
        Assert.Equal(14, normal.TrainingDays);
        Assert.True(normal.Permitted);
        Assert.Empty(normal.Blocks);
        var deputy = sim.World.Recruitment.GetOptions(War.ArmyA, Deputy)!;
        Assert.Equal(new CommandCapacity(2, 6, 600, 1800), deputy.Capacity);
        var slow = Assert.Single(deputy.Types);
        Assert.Equal(normal.Type.TypeId, slow.Type.TypeId);
        Assert.Equal(Penalized, slow.BaseAccess);
        Assert.Equal(Penalized, slow.EffectiveAccess);
        Assert.Equal(21, slow.TrainingDays);
        Assert.True(slow.Permitted);
        Assert.Same(report, Options(sim));
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        Assert.Empty(sim.RecentCommands);
        Assert.Empty(sim.RecentEvents);
    }

    [Fact]
    public void ExplicitAndImplicitBansNeverFallBackToAnotherGeneralsPermission()
    {
        var sim = Enable(Standing(), WithRule(Standard with { Access = Forbidden }, Spears, Bows));
        var report = Options(sim);
        Assert.Equal(2, report.Types.Count);
        Assert.All(report.Types, result =>
        {
            Assert.Equal(Forbidden, result.EffectiveAccess);
            Block(result, CategoryForbidden);
        });
        var restricted = Enable(Standing(), WithRule(Standard with { Cultures = [River] }, Spears));
        Block(Evaluate(restricted), CultureRestricted);
        var allowed = Enable(Standing(), WithRule(Standard with { Cultures = [River, Han] }, Spears));
        Assert.True(Evaluate(allowed).Permitted);
    }

    [Theory]
    [InlineData(4, 910, true, false, false)]
    [InlineData(3, 910, false, true, false)]
    [InlineData(4, 909, false, false, true)]
    [InlineData(2, 899, false, true, true)]
    public void CommandCeilingsUseActualPeopleAndOneSlotPerProposedUnit(
        int limit, int men, bool permitted, bool slots, bool headcount)
    {
        var sim = Create(limit, men);
        var report = Options(sim);
        Assert.Equal(Math.Max(0, limit - 3), report.Capacity.FreeSlots);
        Assert.Equal(Math.Max(0, men - 900), report.Capacity.FreeManpower);
        Assert.Equal(limit < 3 || men < 900, report.Capacity.OverCapacity);
        var result = Evaluate(sim);
        Assert.Equal(permitted, result.Permitted);
        Assert.Equal(slots, result.Blocks.Any(b => b.Issue == UnitLimit));
        Assert.Equal(headcount, result.Blocks.Any(b => b.Issue == ManpowerLimit));
        if (permitted) Assert.Equal(14, result.TrainingDays);
        else Assert.Null(result.TrainingDays);
        Assert.True(Assert.Single(sim.World.Recruitment.GetOptions(War.ArmyA, Deputy)!.Types).Permitted);
    }

    [Fact]
    public void AFullContingentAndAnOversizeRequestCannotWrapThroughTheCeilings()
    {
        var army = Army.Enable(Pop.Open(War.Initial(1800).World.CaptureSnapshot()), Army.Build(War.A, 1800, 6, 6, 6));
        var catalog = Catalog(6, int.MaxValue) with { Types = [Spears with { Manpower = int.MaxValue }] };
        var sim = Enable(army, catalog);
        Block(Evaluate(sim), UnitLimit);
        Block(Evaluate(sim), ManpowerLimit);
        Assert.Equal(0, Options(sim).Capacity.FreeSlots);
        Assert.Equal(int.MaxValue - 600, Options(sim).Capacity.FreeManpower);
        Assert.Equal(18, Army.Roster(sim).Contingents.Sum(c => c.Units.Count));
    }

    [Fact]
    public void EveryUnitCategoryRequiresItsOwnExplicitEntry()
    {
        var categories = Enum.GetValues<UnitCategory>();
        var types = categories.Select(c => Spears with
        {
            TypeId = new($"unit_type:test/c{(int)c}"), Category = c, NameKey = new($"loc:test/c{(int)c}"),
        }).ToArray();
        var permissions = categories.Select(c => Standard with { Category = c }).ToArray();
        var sim = Enable(Standing(), new(1, types, [new(War.CommanderA, 6, 1800, permissions)]));
        var report = Options(sim);
        Assert.Equal(categories.Length, report.Types.Count);
        Assert.All(report.Types, result => Assert.True(result.Permitted));
    }

    [Fact]
    public void CatalogRejectsMistypedDuplicateAndUnboundedDefinitions()
    {
        var catalog = Catalog();
        RecruitmentType[] invalid =
        [
            null!, Spears with { TypeId = default }, Spears with { TypeId = new("unit:test/instance") },
            Spears with { NameKey = War.A }, Spears with { Category = (UnitCategory)999 },
            Spears with { CultureId = War.A }, Spears with { Manpower = 0 }, Spears with { TrainingDays = 0 },
            Spears with { TrainingDays = RecruitmentSystem.MaximumDays + 1 },
            Spears with { RequiredFacility = (FacilityKind)999 }, Spears with { Requirements = null! },
            Spears with { Requirements = [null!] }, Spears with { Requirements = [Drill, Drill] },
            Spears with { Requirements = [Drill with { Grant = null! }] },
            Spears with { Requirements = [Drill with { Scope = (ResearchScope)99 }] },
            Spears with { Requirements = [Drill with { Grant = new(CapabilityKind.Perk, Drill.Grant.Id) }] },
            Spears with { Requirements = [Drill with { Grant = new((CapabilityKind)999, Drill.Grant.Id) }] },
        ];
        foreach (var type in invalid)
            Assert.Throws<SimulationValidationException>(() => (catalog with { Types = [type] }).Validate());
        foreach (var malformed in new[]
        {
            catalog with { ContractVersion = 2 }, catalog with { Types = null! }, catalog with { Types = [] },
            catalog with { Types = [Spears, Spears] }, catalog with { Generals = null! },
            catalog with { Generals = [] }, catalog with { Generals = [null!] },
            catalog with { Generals = [catalog.Generals[0], catalog.Generals[0]] },
        }) Assert.Throws<SimulationValidationException>(() => malformed.Validate());

        var profile = catalog.Generals[0];
        foreach (var general in new[]
        {
            profile with { GeneralId = War.A }, profile with { UnitLimit = 0 }, profile with { UnitLimit = 7 },
            profile with { ManpowerLimit = 0 }, profile with { Permissions = null! },
            profile with { Permissions = [Standard, Standard] },
        }) Assert.Throws<SimulationValidationException>(() => (catalog with { Generals = [general] }).Validate());
    }

    [Fact]
    public void AccessModesRejectContradictoryCostsAndBypasses()
    {
        CategoryPermission[] invalid =
        [
            null!, Standard with { Category = (UnitCategory)999 }, Standard with { Access = (RecruitmentAccess)999 },
            Standard with { Cultures = null! }, Standard with { Cultures = [War.A] },
            Standard with { Cultures = [Han, Han] }, Standard with { ExtraTrainingDays = 1 },
            Standard with { Unlock = Drill }, Standard with { AptitudeId = new("aptitude:test/archer") },
            Standard with { Access = Forbidden, ExtraTrainingDays = 1 },
            Standard with { Access = Forbidden, Unlock = Drill },
            Standard with { Access = Penalized }, Standard with { Access = Penalized, ExtraTrainingDays = -1 },
            Standard with { Access = Penalized, ExtraTrainingDays = 366 },
            Standard with { Access = Penalized, ExtraTrainingDays = 1, AptitudeId = War.CommanderA },
            Standard with { Access = Unlockable }, Standard with { Access = Unlockable, ExtraTrainingDays = 1, Unlock = Drill },
            Standard with { Access = Unlockable, Unlock = Drill with { Grant = null! } },
        ];
        foreach (var permission in invalid)
            Assert.Throws<SimulationValidationException>(() => WithRule(permission, Spears).Validate());
    }

    [Fact]
    public void CatalogSizesAndMultipleGatesHaveInclusiveBounds()
    {
        var catalog = Catalog();
        var types = Enumerable.Range(0, RecruitmentSystem.MaximumTypes + 1)
            .Select(n => Spears with { TypeId = new($"unit_type:test/t{n}") }).ToArray();
        var generals = Enumerable.Range(0, RecruitmentSystem.MaximumGenerals + 1)
            .Select(n => catalog.Generals[0] with { GeneralId = new($"character:test/g{n}") }).ToArray();
        var requirements = Enumerable.Range(0, RecruitmentSystem.MaximumRequirements + 1)
            .Select(n => new RecruitmentRequirement(ResearchScope.Faction, new(CapabilityKind.Perk, new($"perk:test/p{n}")))).ToArray();
        new RecruitmentCatalog(1, types[..^1], generals[..^1]).Validate();
        WithRule(Standard, Spears with { Requirements = requirements[..^1] }).Validate();
        Assert.Throws<SimulationValidationException>(() => (catalog with { Types = types }).Validate());
        Assert.Throws<SimulationValidationException>(() => (catalog with { Generals = generals }).Validate());
        Assert.Throws<SimulationValidationException>(() => WithRule(Standard, Spears with { Requirements = requirements }).Validate());
    }

    [Fact]
    public void ValidCatalogStillRequiresStandingGeneralsKnownAptitudesAndRealGrantDefinitions()
    {
        var sim = Standing();
        var general = Catalog().Generals[0];
        RecruitmentCatalog[] unknown =
        [
            new(1, [Spears], [general with { GeneralId = War.CommanderB }]),
            new(1, [Spears], [general with { GeneralId = new("character:test/unknown") }]),
            WithRule(Standard, Spears with { Category = UnitCategory.Ships }),
            WithRule(Standard, Spears with { Requirements = [Drill] }),
            WithRule(Standard with { Access = Unlockable, Unlock = Drill }, Spears),
            WithRule(Standard with { Access = Penalized, ExtraTrainingDays = 1, AptitudeId = new("aptitude:test/unknown") }, Spears),
        ];
        foreach (var catalog in unknown)
        {
            catalog.Validate();
            Assert.Throws<SimulationValidationException>(() => Enable(sim, catalog));
        }
        Assert.Throws<SimulationValidationException>(() => Enable(War.Initial(), Catalog()));
    }

    [Fact]
    public void AuthoredAndReturnedCollectionsCannotMutateTheRosterOrTheCatalog()
    {
        var inputCultures = new[] { Han, River };
        var permissions = new[] { Standard with { Cultures = inputCultures }, Standard with { Category = Bows.Category } };
        var generals = new[] { new GeneralCommandProfile(War.CommanderA, 6, 1800, permissions), Catalog().Generals[1] };
        var types = new[] { Spears, Bows };
        var left = Enable(Standing(), new(1, types, generals));
        var reverse = Enable(Standing(), new(1, [Bows, Spears], [generals[1], generals[0] with
        {
            Permissions = [permissions[1], Standard with { Cultures = [River, Han] }],
        }]));
        var expected = SimulationChecksum.Compute(left.World.CaptureSnapshot());
        Assert.Equal(expected, SimulationChecksum.Compute(reverse.World.CaptureSnapshot()));
        Assert.Equal(Army.Json(Options(left)), Army.Json(Options(reverse)));
        inputCultures[0] = War.A;
        permissions[0] = null!;
        generals[0] = null!;
        types[0] = null!;
        Assert.True(Evaluate(left).Permitted);
        var report = Options(left);
        Assert.Equal(report.Types.Select(t => t.Type.TypeId).Order(), report.Types.Select(t => t.Type.TypeId));
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentAssessment>)report.Types)[0] = null!);
        var blocked = left.World.Recruitment.Assess(War.ArmyA, Deputy, Bows.TypeId)!;
        Block(blocked, CategoryForbidden);
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentBlock>)blocked.Blocks)[0] = null!);
        var stored = left.World.CaptureSnapshot().Recruitment.Catalog;
        Assert.Throws<NotSupportedException>(() => ((IList<RecruitmentType>)stored.Types)[0] = null!);
        var list = stored.Generals.Single(g => g.GeneralId == War.CommanderA)
            .Permissions.Single(r => r.Category == Spears.Category).Cultures;
        Assert.Throws<NotSupportedException>(() => ((IList<EntityId>)list)[0] = default);
        Assert.Equal(expected, SimulationChecksum.Compute(left.World.CaptureSnapshot()));
    }
}
