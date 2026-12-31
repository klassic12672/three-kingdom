using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Simulation.Core;

namespace Game.Content.Tests;

public sealed class RecruitmentContentTests
{
    private static readonly EntityId CatalogId = new("recruitment_catalog:fictional/river");
    private static readonly EntityId PackId = new("pack:recruitment/river");

    private static string Root()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
            directory = directory.Parent;
        return directory!.FullName;
    }

    private static string Read(string file, string fixture = "Recruitment") =>
        File.ReadAllText(Path.Combine(Root(), "tests", "Game.Content.Tests", "Fixtures", fixture, file));

    private static ContentRecord Record(string fixture = "Recruitment") =>
        Assert.Single(JsonSerializer.Deserialize<ContentRecordDocument>(Read("catalog.json", fixture), ContentJson.CreateOptions())!.Records);

    private static string WriteCatalog(ContentPackFixture fixture) =>
        fixture.WritePack(PackId, builtIn: true, records: [Record()], localizationCsv: Read("localization.csv"));

    [Fact]
    public void PublishedV1ChecksClosedRulesLimitsAndExplicitNulls()
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        var schema = JsonSchema.FromFile(Path.Combine(Root(), "data", "schemas", "content-record.schema.json"), options);
        var sample = JsonNode.Parse(Read("catalog.json"))!;
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(sample)).IsValid);
        void Reject(Action<JsonObject> mutate)
        {
            var copy = sample.DeepClone();
            mutate(copy["records"]![0]!["data"]!.AsObject());
            Assert.False(schema.Evaluate(JsonSerializer.SerializeToElement(copy)).IsValid);
        }
        Reject(data => data["contractVersion"] = 2);
        Reject(data => data["orders"] = new JsonArray());
        Reject(data => data["types"] = new JsonArray());
        Reject(data => data["types"]![0]!["typeId"] = "unit:river/spears");
        Reject(data => data["types"]![0]!["trainingDays"] = 366);
        Reject(data => data["types"]![0]!.AsObject().Remove("requiredFacility"));
        Reject(data => data["types"]![0]!["manpower"] = 0);
        Reject(data => data["types"]![0]!["category"] = "unknown");
        Reject(data => data["types"]![3]!["requirements"]![0]!["scope"] = "any");
        Reject(data => data["types"]![3]!["requirements"]![0]!["grant"]!["source"] = "cheat");
        Reject(data => data["generals"]![0]!["unitLimit"] = 7);
        Reject(data => data["generals"]![0]!["permissions"]![0]!["extraTrainingDays"] = 1);
        Reject(data => data["generals"]![0]!["permissions"]![1]!["extraTrainingDays"] = 0);
        Reject(data => data["generals"]![0]!["permissions"]![2]!["aptitudeId"] = "aptitude:river/archery");
        Reject(data => data["generals"]![0]!["permissions"]![3]!["unlock"] = null);
    }

    [Fact]
    public void FictionalCatalogResolvesCanonicalTypesScopedResearchAndBilingualExplanations()
    {
        using var fixture = new ContentPackFixture();
        var recruitment = WriteCatalog(fixture);
        var research = Record("Progression");
        var companion = fixture.WritePack(new("pack:river/research"), records: [research],
            localizationCsv: Read("localization.csv", "Progression"));
        var result = new ContentPackLoader().Load([companion, recruitment], "0.1.0", fixture.Root);
        Assert.Empty(result.Report.Diagnostics);
        var registry = result.Registry;
        var catalog = RecruitmentContentLoader.LoadCatalog(registry, CatalogId);
        Assert.Equal(4, catalog.Types.Count);
        Assert.Equal(2, catalog.Generals.Count);
        Assert.Equal(catalog.Types.Select(t => t.TypeId).Order(), catalog.Types.Select(t => t.TypeId));
        Assert.Equal(catalog.Generals.Select(g => g.GeneralId).Order(), catalog.Generals.Select(g => g.GeneralId));
        Assert.Equal(Enum.GetValues<RecruitmentAccess>(), catalog.Generals.SelectMany(g => g.Permissions)
            .Select(p => p.Access).Distinct().Order());
        var grants = catalog.Types.SelectMany(t => t.Requirements)
            .Concat(catalog.Generals.SelectMany(g => g.Permissions).Select(p => p.Unlock).OfType<RecruitmentRequirement>()).ToArray();
        Assert.Equal(Enum.GetValues<ResearchScope>(), grants.Select(g => g.Scope).Distinct().Order());
        var graph = ProgressionContentLoader.LoadCatalog(registry, research.Id);
        foreach (var requirement in grants)
        {
            var track = requirement.Scope == ResearchScope.Family ? ResearchTrack.Legacy : ResearchTrack.Institutional;
            Assert.Contains(graph.Nodes, n => n.Track == track && n.Unlocks.Contains(requirement.Grant));
        }
        foreach (var label in Enum.GetValues<RecruitmentAccess>().Select(RecruitmentSystem.AccessKey)
            .Concat(Enum.GetValues<RecruitmentIssue>().Select(RecruitmentSystem.IssueKey))
            .Concat(catalog.Types.Select(t => t.NameKey)))
        {
            Assert.True(registry.TryGetText(label, "ko-KR", out var korean));
            Assert.True(registry.TryGetText(label, "en-US", out var english));
            Assert.NotEqual(korean, english);
        }
        var marines = Assert.Single(catalog.Types, t => t.Category == UnitCategory.NavalInfantry);
        Assert.Equal(new EntityId("unit_type:river/guard"), marines.TypeId);
        Assert.Equal(new EntityId("unit:river/guard"), marines.Requirements[0].Grant.Id);
        Assert.True(registry.TryGetText(marines.NameKey, "ko-KR", out var name));
        Assert.Equal("여울 수군", name);
        Assert.True(registry.TryGetText(RecruitmentSystem.IssueKey(RecruitmentIssue.Marching), "ko-KR", out var reason));
        Assert.Equal("행군을 마친 뒤 모집할 수 있습니다.", reason);
        Assert.Throws<InvalidDataException>(() => RecruitmentContentLoader.LoadCatalog(registry, research.Id));
    }

    [Fact]
    public void RiverCatalogRequiresTheRightThreeOwnersAndRestoresItsActivePermissions()
    {
        using var fixture = new ContentPackFixture();
        var research = Record("Progression");
        var studyPack = fixture.WritePack(new("pack:river/research"), records: [research],
            localizationCsv: Read("localization.csv", "Progression"));
        var recruitment = WriteCatalog(fixture);
        var loaded = new ContentPackLoader().Load([studyPack, recruitment], "0.1.0", fixture.Root);
        Assert.Empty(loaded.Report.Diagnostics);
        var catalog = RecruitmentContentLoader.LoadCatalog(loaded.Registry, CatalogId);
        var graph = ProgressionContentLoader.LoadCatalog(loaded.Registry, research.Id);

        EntityId watch = new("character:river/watch"), scout = new("character:river/scout"), ruler = new("character:river/ruler");
        EntityId faction = new("faction:river"), bloc = new("subfaction:ford"), family = new("family:ferry");
        EntityId army = new("army:river"), locality = new("locality:river"), key = new("loc:river/ford");
        var sim = RiverCampaign(catalog, graph, watch, scout, ruler, faction, bloc, family, army, locality, key);
        RecruitmentAssessment Choice(EntityId general, string type) =>
            sim.World.Recruitment.Assess(army, general, new($"unit_type:river/{type}"))!;
        void Act(EntityId actor, ICampaignCommandPayload payload)
        {
            var order = CampaignCommand.Create(new($"command:river/t{sim.World.Calendar.TurnIndex}"),
                actor, sim.World.Calendar.Date, payload);
            Assert.True(sim.Submit(order).IsValid);
            Assert.DoesNotContain(sim.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        }
        void Study(EntityId actor, EntityId owner, string node) => Act(actor,
            new StudyCommandPayload(owner, new($"research:river/{node}"), sim.World.Progression.GetOwner(owner)!.Revision));

        Assert.Equal(23, Choice(watch, "bows").TrainingDays);
        Assert.Equal(18, Choice(scout, "bows").TrainingDays);
        Assert.Equal(RecruitmentAccess.Forbidden, Choice(watch, "scouts").EffectiveAccess);
        Assert.Contains(Choice(scout, "scouts").Blocks, b => b.Issue == RecruitmentIssue.FacilityRequired);
        var prior = Choice(watch, "guard");
        Assert.Contains(prior.Blocks, b => b.Issue == RecruitmentIssue.UnlockRequired);
        Act(ruler, new AdministrationCommandPayload(AdministrationAction.Nominate, faction, locality, 0, scout));
        Act(scout, new AdministrationCommandPayload(AdministrationAction.Accept, faction, locality, 1));
        Study(watch, family, "ferry");
        Assert.Equal(RecruitmentAccess.Normal, Choice(watch, "guard").EffectiveAccess);
        Assert.Equal(2, Choice(watch, "guard").Blocks.Count);
        Study(ruler, faction, "canals");
        Study(ruler, faction, "canals");
        Study(ruler, faction, "levies");
        Assert.Equal(ResearchScope.Subfaction, Assert.Single(Choice(watch, "guard").Blocks).Requirement!.Scope);
        Study(watch, bloc, "canals");
        Study(watch, bloc, "canals");
        for (int i = 0; i < 3; i++) Study(watch, bloc, "drill");
        Assert.Equal(16, Choice(watch, "guard").TrainingDays);
        Assert.False(Choice(scout, "guard").Permitted);
        Assert.False(prior.Permitted);
        Assert.Equal(0, sim.World.Armies.GetArmy(army)!.Revision);

        string path = Path.Combine(fixture.Root, "river.gz");
        var store = new SaveStore();
        var manifests = loaded.Registry.ToSaveManifestReferences();
        store.SaveAtomic(path, SaveEnvelope.Create("0.1.0", manifests, sim, DateTimeOffset.UnixEpoch));
        sim = new(WorldState.Restore(store.Load(path, manifests).Snapshot));
        Assert.Equal(16, Choice(watch, "guard").TrainingDays);
        Assert.Throws<SaveCompatibilityException>(() => store.Load(path, manifests.Where(m => m.PackId != PackId).ToArray()));
        Act(ruler, new ConstructionCommandPayload(ConstructionAction.Suspend, faction, locality, 0));
        Assert.False(Choice(watch, "guard").Permitted);
        Act(ruler, new ConstructionCommandPayload(ConstructionAction.Authorize, faction, locality, 1));
        Assert.Equal(16, Choice(watch, "guard").TrainingDays);
    }

    internal static CampaignSimulation RiverCampaign(RecruitmentCatalog catalog, ProgressionCatalog graph,
        EntityId watch, EntityId scout, EntityId ruler, EntityId faction, EntityId bloc, EntityId family,
        EntityId army, EntityId locality, EntityId key)
    {
        EntityId sector = new("region:river"), district = new("district:river"), stop = new("stop:ford");
        EntityId culture = new("culture:test/river");
        EntityId[] actors = [ruler, watch, scout];
        var characters = CharacterWorldSnapshot.Empty with
        {
            IdentityDefinitions = [new(CharacterContractVersions.Definition, new("aptitude:river/archery"),
                CharacterIdentityKind.Aptitude, key)],
            CharacterDefinitions = actors.Select(id => new CharacterDefinition(CharacterContractVersions.Definition,
                id, key, new(160, 1, 1), [], [], [], [], [], new(key, null), CharacterContentOrigin.LegacyUnknown(id),
                culture, locality, [])).ToArray(),
            CharacterStates = actors.Select(id => new CharacterState(CharacterContractVersions.State, id, [], [],
                CharacterConditionState.Default)).ToArray(),
            FamilyDefinitions = [new(CharacterContractVersions.Definition, family, key)],
            FamilyStates = [new(CharacterContractVersions.State, family, [watch])],
        };
        var location = new LocationState(stop, faction, null, 800, [], false, [], 10_000, 0);
        var map = GeographicWorldSnapshot.Empty with
        {
            Graph = new([new(sector, key, key, 500, culture, default)],
                [new(district, sector, key, key, 500, culture, default)],
                [new(locality, district, key, key, 500, culture, TerrainType.Plains, default)],
                [new(stop, locality, key, RouteStopType.Gate, TerrainType.Plains, default, [BattleFrontType.Gate])], []),
            Locations = [location],
            Armies = [new(army, faction, stop, null, null, null, 0, [], null, TransportMode.Foot, MovementStance.Normal,
                MovementFallback.Wait, 50, 200, 1000, 0)],
        };
        var initial = WorldState.Create(new(192, 1, 1), 17, [], map, characters).CaptureSnapshot();
        var world = WorldState.Restore(initial with
        {
            Politics = new(1, [new(1, faction, key, ruler)], [new(1, bloc, key, faction, watch)],
                actors.Select(id => new PoliticalMembership(1, id, faction, id == watch ? bloc : null)).ToArray(), []),
            Crises = new(1, [new(1, army, faction, watch, stop)], []),
            Population = PopulationWorldSnapshot.Open(initial.Calendar.Date, [new(locality, PopulationSeat.From(location),
                800, 800, [new(new("population:river"), culture, 100, 0, 5, 2, 1, 0)])]),
            Economy = EconomyWorldSnapshot.Open(initial.Calendar, [new(locality, 100, 0, 0, null)]),
        });
        ContingentState Wing(EntityId general, EntityId owner, string id) =>
            new(1, new($"contingent:river/{id}"), owner, general,
                [new(1, new($"unit:river/{id}"), new("unit_type:river/spears"), key, UnitCategory.SpearInfantry,
                    culture, locality, locality, ServiceObligation.Standing, 100, 100, 500, 800, 800, 800, 0,
                    new(new($"equipment_set:river/{id}"), new("equipment:river/spear"), null, null, 100, 1000), [], [])]);
        var period = world.Calendar;
        return new(WorldState.Restore(world.CaptureSnapshot() with
        {
            Administration = AdministrationWorldSnapshot.Open(world, [new(locality)], [new(scout, 800, 900)]),
            Construction = ConstructionWorldSnapshot.Open(period,
                [new(locality, [FacilityKind.CountyOffice, FacilityKind.Irrigation], true)]),
            Progression = ProgressionWorldSnapshot.Open(period, graph,
                [new(family, new("archetype:river/boatmen")), new(faction, new("archetype:river/district"), locality),
                    new(bloc, new("archetype:river/district"), locality)]),
            Armies = ArmyWorldSnapshot.Open(period, [new(1, army, key, faction, watch,
                [Wing(watch, bloc, "watch"), Wing(scout, faction, "scout")], [])]),
            Recruitment = RecruitmentWorldSnapshot.Open(period, catalog),
        }));
    }

    [Fact]
    public void ExplicitOverrideReplacesTheTrainingPenaltyInEitherDiscoveryOrder()
    {
        using var fixture = new ContentPackFixture();
        var original = WriteCatalog(fixture);
        var loader = new ContentPackLoader();
        var before = loader.Load([original], "0.1.0", fixture.Root).Registry;
        var generals = Record().Data["generals"]!;
        generals[0]!["permissions"]![1]!["extraTrainingDays"] = 8;
        var mod = fixture.WritePack(new("pack:extra_drill"), dependencies: [new(PackId, "1.0.0", true)],
            overrides: [new(1, CatalogId, [new("/data/generals", generals)])]);
        var first = loader.Load([mod, original], "0.1.0", fixture.Root);
        var second = loader.Load([original, mod], "0.1.0", fixture.Root);
        Assert.Empty(first.Report.Diagnostics);
        Assert.Empty(second.Report.Diagnostics);
        Assert.Equal(first.Registry.Checksum, second.Registry.Checksum);
        Assert.NotEqual(before.Checksum, first.Registry.Checksum);
        Assert.Equal(2, first.Registry.ToSaveManifestReferences().Count);
        static int Days(ContentRegistry registry) => RecruitmentContentLoader.LoadCatalog(registry, CatalogId)
            .Generals.Single(g => g.GeneralId == new EntityId("character:river/watch"))
            .Permissions.Single(p => p.Category == UnitCategory.Archers).ExtraTrainingDays;
        Assert.Equal(5, Days(before));
        Assert.Equal(8, Days(first.Registry));
        Assert.Equal(8, Days(second.Registry));
    }

    [Theory]
    [InlineData("namespace")]
    [InlineData("version")]
    [InlineData("duplicateProperty")]
    [InlineData("duplicateGeneral")]
    [InlineData("duplicateType")]
    [InlineData("nullRule")]
    [InlineData("extra")]
    [InlineData("references")]
    [InlineData("unknown")]
    [InlineData("combined")]
    [InlineData("integer")]
    [InlineData("case")]
    [InlineData("scope")]
    [InlineData("grant")]
    [InlineData("untyped")]
    [InlineData("omitted")]
    [InlineData("unitLimit")]
    [InlineData("penalty")]
    [InlineData("unlock")]
    [InlineData("undeclared")]
    [InlineData("name")]
    [InlineData("access")]
    [InlineData("issue")]
    public void InvalidOwningPackCannotCommitAnyRecordsOrTranslations(string fault)
    {
        using var fixture = new ContentPackFixture();
        var good = fixture.WritePack(new("pack:base"), builtIn: true, records: [ContentPackFixture.FictionalRecord("record:base")]);
        var record = Record();
        var text = Read("localization.csv");
        var types = record.Data["types"]!.AsArray();
        var generals = record.Data["generals"]!.AsArray();
        var permissions = generals[0]!["permissions"]!.AsArray();
        var requirement = types[3]!["requirements"]![0]!;
        switch (fault)
        {
            case "namespace":
                record = record with { Id = new("record:wrong") };
                text = text.Replace(CatalogId.Value, record.Id.Value, StringComparison.Ordinal);
                break;
            case "version": record.Data["contractVersion"] = 2; break;
            case "duplicateProperty":
                string duplicate = record.Data.ToJsonString().Replace("\"contractVersion\":1",
                    "\"contractVersion\":1,\"contractVersion\":1", StringComparison.Ordinal);
                record = record with { Data = JsonNode.Parse(duplicate)!.AsObject() };
                break;
            case "duplicateGeneral": generals.Add(generals[0]!.DeepClone()); break;
            case "duplicateType": types.Add(types[0]!.DeepClone()); break;
            case "nullRule": permissions[0] = null; break;
            case "extra": requirement["grant"]!["ownerId"] = "faction:river"; break;
            case "references": record.Data["references"] = new JsonArray(); break;
            case "unknown": types[0]!["category"] = "unknown"; break;
            case "combined": permissions[0]!["access"] = "normal, normal"; break;
            case "integer": permissions[0]!["access"] = 1; break;
            case "case": permissions[0]!["access"] = "Normal"; break;
            case "scope": requirement["scope"] = "regional"; break;
            case "grant": requirement["grant"]!["kind"] = "perk"; break;
            case "untyped": types[0]!["typeId"] = "unit:river/spears"; break;
            case "omitted": permissions[0]!.AsObject().Remove("aptitudeId"); break;
            case "unitLimit": generals[0]!["unitLimit"] = 7; break;
            case "penalty": permissions[1]!["extraTrainingDays"] = 0; break;
            case "unlock": permissions[3]!["unlock"] = null; break;
            case "undeclared": record = record with { LocalizationKeys = record.LocalizationKeys.Skip(1).ToArray() }; break;
            case "name":
            case "access":
            case "issue":
                string target = fault switch
                {
                    "name" => "loc:recruitment/river/bows,en-US,",
                    "access" => "loc:recruitment/access/normal,ko-KR,",
                    _ => "loc:recruitment/issue/unitlimit,en-US,",
                };
                text = string.Join('\n', text.Split('\n').Where(row => !row.StartsWith(target, StringComparison.Ordinal)));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        var bad = fixture.WritePack(PackId, records: [record, ContentPackFixture.FictionalRecord("record:collateral")],
            localizationCsv: text);
        var result = new ContentPackLoader().Load([bad, good], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "recruitment.catalog" && d.RecordId == record.Id);
        Assert.Equal(new EntityId("record:base"), Assert.Single(result.Registry.Records).Id);
        Assert.Empty(result.Registry.LocalizationEntries);
    }

    [Theory]
    [InlineData("rule")]
    [InlineData("keys")]
    [InlineData("duplicate")]
    public void InvalidModAndItsDependentLeavePriorCatalogAndManifestIntact(string fault)
    {
        using var fixture = new ContentPackFixture();
        var loader = new ContentPackLoader();
        var original = WriteCatalog(fixture);
        var prior = loader.Load([original], "0.1.0", fixture.Root);
        var generals = Record().Data["generals"]!;
        generals[0]!["unitLimit"] = 7;
        var mod = fault switch
        {
            "rule" => fixture.WritePack(new("pack:bad"), overrides: [new(1, CatalogId, [new("/data/generals", generals)])]),
            "keys" => fixture.WritePack(new("pack:bad"), overrides: [new(1, CatalogId, [new("/localizationKeys", new JsonArray())])]),
            "duplicate" => fixture.WritePack(new("pack:bad"), records: [Record() with { Id = new("recruitment_catalog:test/other") }]),
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
        var dependent = fixture.WritePack(new("pack:dependent"), dependencies: [new(new("pack:bad"), "1.0.0", true)]);
        var result = loader.Load([mod, original, dependent], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "recruitment.catalog");
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "dependency.invalid");
        Assert.Equal(prior.Registry.Checksum, result.Registry.Checksum);
        Assert.Equal(prior.Registry.ToSaveManifestReferences(), result.Registry.ToSaveManifestReferences());
        Assert.Equal(5, RecruitmentContentLoader.LoadCatalog(result.Registry, CatalogId)
            .Generals.Single(g => g.GeneralId == new EntityId("character:river/watch")).UnitLimit);
    }
}
