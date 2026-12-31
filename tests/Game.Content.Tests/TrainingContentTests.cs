using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Simulation.Core;

namespace Game.Content.Tests;

public sealed class TrainingContentTests
{
    private static readonly EntityId CatalogId = new("training_catalog:fictional/river");
    private static readonly EntityId PackId = new("pack:training/river");

    private static string Root()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
            directory = directory.Parent;
        return directory!.FullName;
    }

    private static string Read(string file, string fixture = "Training") =>
        File.ReadAllText(Path.Combine(Root(), "tests", "Game.Content.Tests", "Fixtures", fixture, file));

    private static ContentRecord Record(string fixture = "Training") =>
        Assert.Single(JsonSerializer.Deserialize<ContentRecordDocument>(Read("catalog.json", fixture), ContentJson.CreateOptions())!.Records);

    private static string WriteCatalog(ContentPackFixture fixture) =>
        fixture.WritePack(PackId, builtIn: true, records: [Record()], localizationCsv: Read("localization.csv"));

    [Fact]
    public void PublishedVersionOneKeepsRuntimeOrdersAndInvalidStockOutOfTheCatalog()
    {
        var schema = JsonSchema.FromFile(Path.Combine(Root(), "data", "schemas", "content-record.schema.json"),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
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
        Reject(data => data["sites"] = new JsonArray());
        Reject(data => data["sites"]![0]!["queue"] = new JsonArray());
        Reject(data => data["sites"]![0]!["localityId"] = "stop:river");
        Reject(data => data["sites"]![0]!["groupId"] = "culture:river");
        Reject(data => data["sites"]![0]!["capacity"] = 0);
        Reject(data => data["sites"]![0]!["capacity"] = 1_000_001);
        Reject(data => data["sites"]![0]!["stock"] = new JsonArray());
        Reject(data => data["sites"]![0]!["stock"]![0]!["typeId"] = "unit:river/guard");
        Reject(data => data["sites"]![0]!["stock"]![0]!["weaponId"] = "item:river/spear");
        Reject(data => data["sites"]![0]!["stock"]![0]!["armorId"] = "item:river/coat");
        Reject(data => data["sites"]![0]!["stock"]![0]!.AsObject().Remove("mountId"));
        Reject(data => data["sites"]![0]!["stock"]![0]!["roundsPerKit"] = 1001);
        Reject(data => data["sites"]![0]!["stock"]![0]!["kits"] = -1);
        Reject(data => data["sites"]![0]!["stock"]![0]!["kits"] = 1_000_001);
        Reject(data => data["sites"]![0]!["stock"]![0]!["reserved"] = 40);
    }

    [Fact]
    public void RiverStoresMatchTheRecruitmentCatalogAndExplainEveryOutcomeInBothLanguages()
    {
        using var fixture = new ContentPackFixture();
        var training = WriteCatalog(fixture);
        var recruitment = Record("Recruitment");
        var companion = fixture.WritePack(new("pack:river/units"), records: [recruitment],
            localizationCsv: Read("localization.csv", "Recruitment"));
        var result = new ContentPackLoader().Load([companion, training], "0.1.0", fixture.Root);
        Assert.Empty(result.Report.Diagnostics);
        var registry = result.Registry;
        var catalog = TrainingContentLoader.LoadCatalog(registry, CatalogId);
        var unitTypes = RecruitmentContentLoader.LoadCatalog(registry, recruitment.Id).Types;
        Assert.Equal(TrainingSystem.Version, catalog.ContractVersion);
        var site = Assert.Single(catalog.Sites);
        Assert.Equal(new EntityId("locality:river"), site.LocalityId);
        Assert.Equal(new EntityId("population:river"), site.GroupId);
        Assert.Equal(100, site.Capacity);
        Assert.Equal(unitTypes.Select(t => t.TypeId), site.Stock.Select(k => k.TypeId));
        foreach (var type in unitTypes)
        {
            var kit = Assert.Single(site.Stock, k => k.TypeId == type.TypeId);
            Assert.True(kit.Kits >= type.Manpower);
            Assert.Equal(type.Category == UnitCategory.LightCavalry, kit.MountId.HasValue);
            Assert.Equal(type.Category == UnitCategory.Archers ? 30 : 0, kit.RoundsPerKit);
        }
        foreach (var issue in Enum.GetValues<TrainingIssue>())
        {
            var key = TrainingSystem.IssueKey(issue);
            Assert.True(registry.TryGetText(key, "ko-KR", out var korean));
            Assert.True(registry.TryGetText(key, "en-US", out var english));
            Assert.NotEqual(korean, english);
        }
        Assert.True(registry.TryGetText(TrainingSystem.IssueKey(TrainingIssue.Equipment), "ko-KR", out var reason));
        Assert.Equal("해당 병종의 장비가 부족합니다.", reason);
        Assert.Throws<InvalidDataException>(() => TrainingContentLoader.LoadCatalog(registry, recruitment.Id));
        Assert.Throws<NotSupportedException>(() => ((IList<TrainingSite>)catalog.Sites).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<TrainingStock>)site.Stock).Clear());
    }

    [Fact]
    public void ResolvedRiverStockNeedsCompatibleTypesAndRealCampaignMoney()
    {
        using var fixture = new ContentPackFixture();
        string Companion(string name)
        {
            var record = Record(name);
            return fixture.WritePack(new($"pack:river/{name.ToLowerInvariant()}"), records: [record],
                localizationCsv: Read("localization.csv", name));
        }
        var loaded = new ContentPackLoader().Load([WriteCatalog(fixture), Companion("Recruitment"),
            Companion("Progression")], "0.1.0", fixture.Root);
        Assert.Empty(loaded.Report.Diagnostics);
        var registry = loaded.Registry;
        var catalog = RecruitmentContentLoader.LoadCatalog(registry, Record("Recruitment").Id);
        var graph = ProgressionContentLoader.LoadCatalog(registry, Record("Progression").Id);
        var sites = TrainingContentLoader.LoadCatalog(registry, CatalogId).Sites;
        EntityId watch = new("character:river/watch"), scout = new("character:river/scout"), ruler = new("character:river/ruler");
        EntityId faction = new("faction:river"), army = new("army:river"), locality = new("locality:river");
        var original = RecruitmentContentTests.RiverCampaign(catalog, graph, watch, scout, ruler,
            faction, new("subfaction:ford"), new("family:ferry"), army, locality, new("loc:river/ford"));
        var snapshot = original.World.CaptureSnapshot();
        WorldState Open(IReadOnlyList<TrainingSite> entries) => WorldState.Restore(snapshot with
        {
            Training = TrainingWorldSnapshot.Open(original.World, entries),
        });
        var sim = new CampaignSimulation(Open(sites));
        var before = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        var type = new EntityId("unit_type:river/spears");
        var post = Assert.IsType<LocalTraining>(sim.World.Training.GetLocality(locality));
        Assert.Equal(160, Assert.Single(post.Site.Stock, k => k.TypeId == type).Kits);
        Assert.Equal(100, post.FreeCapacity);
        Assert.True(sim.World.Recruitment.Assess(army, watch, type)!.Permitted);
        Assert.Equal(0, sim.World.Economy.GetTreasury(faction));
        var order = new TrainingCommandPayload(TrainingAction.Recruit, faction, locality, army, watch, type, 0, 0, 0);
        var quote = sim.World.Training.Preview(ruler, order);
        Assert.Equal(TrainingIssue.Funds, quote.Issue);
        Assert.True(registry.TryGetText(quote.ReasonKey, "ko-KR", out var text));
        Assert.Equal("세력의 금고에 자금이 부족합니다.", text);
        Assert.False(sim.Submit(CampaignCommand.Create(new("command:river/muster"), ruler, sim.World.Calendar.Date, order)).IsValid);
        Assert.Equal(before, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));

        // The catalog can be deserialized before any scenario is selected.
        // Only the selected army, census and recruitment types can validate these bindings.
        var site = Assert.Single(sites);
        var bows = Assert.Single(site.Stock, s => s.TypeId.Value == "unit_type:river/bows");
        var cavalry = Assert.Single(site.Stock, s => s.TypeId.Value == "unit_type:river/scouts");
        Assert.Throws<SimulationValidationException>(() => Open([site with { GroupId = new("population:absent") }]));
        Assert.Throws<SimulationValidationException>(() => Open([site with { Stock = [bows with { RoundsPerKit = 0 }] }]));
        Assert.Throws<SimulationValidationException>(() => Open([site with { Stock = [cavalry with { MountId = null }] }]));
        Assert.Throws<SimulationValidationException>(() => Open([site with { Stock = [bows with { TypeId = new("unit_type:absent") }] }]));
    }

    [Fact]
    public void ExplicitStockOverrideKeepsCanonicalOrderAndUpdatesTheRequiredManifest()
    {
        using var fixture = new ContentPackFixture();
        var original = WriteCatalog(fixture);
        var loader = new ContentPackLoader();
        var before = loader.Load([original], "0.1.0", fixture.Root).Registry;
        var sites = Record().Data["sites"]!.AsArray();
        var first = sites[0]!.DeepClone();
        first["localityId"] = "locality:crossing";
        first["groupId"] = "population:crossing";
        first["stock"]![0]!["kits"] = 0;
        sites.Add(first);
        var mod = fixture.WritePack(new("pack:crossing"), dependencies: [new(PackId, "1.0.0", true)],
            overrides: [new(1, CatalogId, [new("/data/sites", sites)])]);
        var forward = loader.Load([original, mod], "0.1.0", fixture.Root);
        var reverse = loader.Load([mod, original], "0.1.0", fixture.Root);
        Assert.Empty(forward.Report.Diagnostics);
        Assert.Empty(reverse.Report.Diagnostics);
        Assert.NotEqual(before.Checksum, forward.Registry.Checksum);
        Assert.Equal(forward.Registry.Checksum, reverse.Registry.Checksum);
        Assert.Equal(2, forward.Registry.ToSaveManifestReferences().Count);
        foreach (var registry in new[] { forward.Registry, reverse.Registry })
        {
            var catalog = TrainingContentLoader.LoadCatalog(registry, CatalogId);
            Assert.Equal(new[] { "locality:crossing", "locality:river" }, catalog.Sites.Select(s => s.LocalityId.Value));
            Assert.All(catalog.Sites, s => Assert.Equal(s.Stock.Select(k => k.TypeId).Order(), s.Stock.Select(k => k.TypeId)));
            Assert.Equal(new long[] { 0, 160 }, catalog.Sites.Select(
                s => Assert.Single(s.Stock, k => k.TypeId == new EntityId("unit_type:river/spears")).Kits));
        }
    }

    [Theory]
    [InlineData("namespace")]
    [InlineData("version")]
    [InlineData("duplicateProperty")]
    [InlineData("undeclared")]
    [InlineData("english")]
    [InlineData("korean")]
    [InlineData("references")]
    [InlineData("queue")]
    [InlineData("nullSite")]
    [InlineData("emptySites")]
    [InlineData("locality")]
    [InlineData("group")]
    [InlineData("duplicateLocality")]
    [InlineData("duplicateGroup")]
    [InlineData("zeroCapacity")]
    [InlineData("excessCapacity")]
    [InlineData("emptyStock")]
    [InlineData("nullStock")]
    [InlineData("duplicateType")]
    [InlineData("type")]
    [InlineData("weapon")]
    [InlineData("armor")]
    [InlineData("mount")]
    [InlineData("omitted")]
    [InlineData("rounds")]
    [InlineData("negative")]
    [InlineData("excess")]
    [InlineData("extra")]
    public void BrokenCatalogCannotCommitCollateralRecordsOrTranslations(string fault)
    {
        using var fixture = new ContentPackFixture();
        var good = fixture.WritePack(new("pack:base"), builtIn: true, records: [ContentPackFixture.FictionalRecord("record:base")]);
        var record = Record();
        var text = Read("localization.csv");
        var sites = record.Data["sites"]!.AsArray();
        var site = sites[0]!.AsObject();
        var stock = site["stock"]!.AsArray();
        var kit = stock[0]!.AsObject();
        switch (fault)
        {
            case "namespace":
                record = record with { Id = new("record:wrong") };
                text = text.Replace(CatalogId.Value, record.Id.Value, StringComparison.Ordinal);
                break;
            case "version": record.Data["contractVersion"] = 2; break;
            case "duplicateProperty":
                var duplicate = record.Data.ToJsonString().Replace("\"kits\":160", "\"kits\":160,\"kits\":160", StringComparison.Ordinal);
                record = record with { Data = JsonNode.Parse(duplicate)!.AsObject() };
                break;
            case "undeclared": record = record with { LocalizationKeys = record.LocalizationKeys.Skip(1).ToArray() }; break;
            case "english":
            case "korean":
                string locale = fault == "english" ? "en-US" : "ko-KR";
                text = string.Join('\n', text.Split('\n').Where(row =>
                    !row.StartsWith($"loc:training/issue/equipment,{locale},", StringComparison.Ordinal)));
                break;
            case "references": record.Data["references"] = new JsonArray(); break;
            case "queue": site["queue"] = new JsonArray(); break;
            case "nullSite": sites[0] = null; break;
            case "emptySites": sites.Clear(); break;
            case "locality": site["localityId"] = "stop:river"; break;
            case "group": site["groupId"] = "culture:river"; break;
            case "duplicateLocality":
            case "duplicateGroup":
                var other = site.DeepClone();
                if (fault == "duplicateLocality") other["groupId"] = "population:other";
                else other["localityId"] = "locality:other";
                sites.Add(other);
                break;
            case "zeroCapacity": site["capacity"] = 0; break;
            case "excessCapacity": site["capacity"] = 1_000_001; break;
            case "emptyStock": stock.Clear(); break;
            case "nullStock": stock[0] = null; break;
            case "duplicateType":
                var copy = kit.DeepClone();
                copy["kits"] = 5;
                stock.Add(copy);
                break;
            case "type": kit["typeId"] = "unit:river/spears"; break;
            case "weapon": kit["weaponId"] = "item:river/spear"; break;
            case "armor": kit["armorId"] = "item:river/coat"; break;
            case "mount": kit["mountId"] = "item:river/horse"; break;
            case "omitted": kit.Remove("mountId"); break;
            case "rounds": kit["roundsPerKit"] = 1_001; break;
            case "negative": kit["kits"] = -1; break;
            case "excess": kit["kits"] = 1_000_001; break;
            case "extra": kit["issued"] = 10; break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        var bad = fixture.WritePack(PackId, records: [record, ContentPackFixture.FictionalRecord("record:collateral")],
            localizationCsv: text);
        var result = new ContentPackLoader().Load([bad, good], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "training.catalog" && d.RecordId == record.Id);
        Assert.Equal(new EntityId("record:base"), Assert.Single(result.Registry.Records).Id);
        Assert.Empty(result.Registry.LocalizationEntries);
    }

    [Theory]
    [InlineData("kits")]
    [InlineData("keys")]
    [InlineData("locality")]
    [InlineData("group")]
    public void InvalidModAndDependentLeaveTheBaseCatalogIntact(string fault)
    {
        using var fixture = new ContentPackFixture();
        var loader = new ContentPackLoader();
        var original = WriteCatalog(fixture);
        var prior = loader.Load([original], "0.1.0", fixture.Root);
        var duplicate = Record() with { Id = new("training_catalog:test/other") };
        var site = duplicate.Data["sites"]![0]!;
        if (fault == "locality") site["groupId"] = "population:another";
        else if (fault == "group") site["localityId"] = "locality:another";
        else site["stock"]![0]!["kits"] = -1;
        var invalid = new EntityId("pack:invalid");
        var mod = fault switch
        {
            "kits" => fixture.WritePack(invalid, overrides: [new(1, CatalogId, [new("/data/sites", duplicate.Data["sites"])])]),
            "keys" => fixture.WritePack(invalid, overrides: [new(1, CatalogId, [new("/localizationKeys", new JsonArray())])]),
            "group" or "locality" => fixture.WritePack(invalid, records: [duplicate]),
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
        var dependent = fixture.WritePack(new("pack:dependent"), dependencies: [new(invalid, "1.0.0", true)]);
        var result = loader.Load([mod, dependent, original], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "training.catalog");
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "dependency.invalid");
        Assert.Equal(prior.Registry.Checksum, result.Registry.Checksum);
        Assert.Equal(prior.Registry.ToSaveManifestReferences(), result.Registry.ToSaveManifestReferences());
        Assert.Equal(160, Assert.Single(Assert.Single(TrainingContentLoader.LoadCatalog(result.Registry, CatalogId)
            .Sites).Stock, k => k.TypeId == new EntityId("unit_type:river/spears")).Kits);
    }
}
