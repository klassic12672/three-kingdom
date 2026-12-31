using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Simulation.Core;

namespace Game.Content.Tests;

public sealed class ProgressionContentTests
{
    private static readonly EntityId CatalogId = new("progression_catalog:fictional/river");
    private static readonly EntityId PackId = new("pack:river");

    private static string Root()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
            directory = directory.Parent;
        return directory!.FullName;
    }

    private static string Read(string name) => File.ReadAllText(
        Path.Combine(Root(), "tests", "Game.Content.Tests", "Fixtures", "Progression", name));

    private static ContentRecord Record() => Assert.Single(JsonSerializer.Deserialize<ContentRecordDocument>(
        Read("catalog.json"), ContentJson.CreateOptions())!.Records);

    private static string WriteCatalog(ContentPackFixture fixture) =>
        fixture.WritePack(PackId, builtIn: true, records: [Record()], localizationCsv: Read("localization.csv"));

    [Fact]
    public void PublishedCatalogV1KeepsAcquiredStateAndInvalidTermsOutOfAuthoredData()
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        var schema = JsonSchema.FromFile(Path.Combine(Root(), "data", "schemas", "content-record.schema.json"), options);
        var sample = JsonNode.Parse(Read("catalog.json"))!;
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(sample)).IsValid);
        void Reject(Action<JsonObject> mutate)
        {
            var candidate = sample.DeepClone();
            mutate(candidate["records"]![0]!["data"]!.AsObject());
            Assert.False(schema.Evaluate(JsonSerializer.SerializeToElement(candidate)).IsValid);
        }
        Reject(data => data["contractVersion"] = 2);
        Reject(data => data["decisions"] = new JsonArray());
        Reject(data => data["nodes"]![0]!["sessions"] = 1);
        Reject(data => data["nodes"]![0]!["requiredFacility"] = "countyOffice");
        Reject(data => data["nodes"]![0]!["sessionsRequired"] = 105);
        Reject(data => data["nodes"]![0]!["unlocks"]![0]!["kind"] = "modifier");
        Reject(data => data["nodes"]![0]!["prerequisites"] = new JsonArray("family:river"));
    }

    [Fact]
    public void ResolvesBilingualBranchesAndAllTenTypedGrantsInStableOrder()
    {
        using var fixture = new ContentPackFixture();
        var result = new ContentPackLoader().Load([WriteCatalog(fixture)], "0.1.0", fixture.Root);
        Assert.Empty(result.Report.Diagnostics);
        var catalog = ProgressionContentLoader.LoadCatalog(result.Registry, CatalogId);
        Assert.Equal(6, catalog.Nodes.Count);
        Assert.Equal(catalog.Nodes.Select(n => n.NodeId).Order(), catalog.Nodes.Select(n => n.NodeId));
        Assert.Equal(Enum.GetValues<CapabilityKind>(), catalog.Nodes.SelectMany(n => n.Unlocks).Select(u => u.Kind).Distinct().Order());
        foreach (var group in catalog.Nodes.GroupBy(n => n.Track))
        {
            var root = Assert.Single(group, node => node.Prerequisites.Count == 0);
            Assert.Equal(2, group.Count(node => node.Prerequisites.Contains(root.NodeId)));
        }

        var canals = Assert.Single(catalog.Nodes, n => n.NodeId.Value == "research:river/canals");
        Assert.Equal(ResearchTrack.Institutional, canals.Track);
        Assert.Equal(FacilityKind.CountyOffice, canals.RequiredFacility);
        Assert.Contains(new Capability(CapabilityKind.Building, ProgressionSystem.IrrigationPermit), canals.Unlocks);
        Assert.True(result.Registry.TryGetText(canals.NameKey, "ko-KR", out var korean));
        Assert.True(result.Registry.TryGetText(canals.NameKey, "en-US", out var english));
        Assert.Equal("관개 수로", korean);
        Assert.Equal("Irrigation Canals", english);
        Assert.Throws<InvalidDataException>(() => ProgressionContentLoader.LoadCatalog(result.Registry, new("progression_catalog:absent")));
    }

    [Fact]
    public void AResolvedOverrideChangesTheFamilyStudyCostInSimulation()
    {
        using var fixture = new ContentPackFixture();
        string original = WriteCatalog(fixture);
        var nodes = Record().Data["nodes"]!;
        nodes[0]!["sessionsRequired"] = 2;
        string mod = fixture.WritePack(new("pack:longer"), dependencies: [new(PackId, "1.0.0", true)],
            overrides: [new(1, CatalogId, [new("/data/nodes", nodes)])]);
        var result = new ContentPackLoader().Load([mod, original], "0.1.0", fixture.Root);
        Assert.Empty(result.Report.Diagnostics);
        Assert.Equal(2, result.Registry.ToSaveManifestReferences().Count);
        var catalog = ProgressionContentLoader.LoadCatalog(result.Registry, CatalogId);
        EntityId actor = new("character:test/boatman"), key = new("loc:test/boatman"), family = new("family:test/river");
        var people = CharacterWorldSnapshot.Empty with
        {
            CharacterDefinitions = [new(CharacterContractVersions.Definition, actor, key, new(160, 1, 1),
                [], [], [], [], [], new(key, null), CharacterContentOrigin.LegacyUnknown(actor), null, null, [])],
            CharacterStates = [new(CharacterContractVersions.State, actor, [], [], CharacterConditionState.Default)],
            FamilyDefinitions = [new(CharacterContractVersions.Definition, family, new("loc:test/river"))],
            FamilyStates = [new(CharacterContractVersions.State, family, [actor])],
        };
        var initial = WorldState.Create(new(191, 1, 1), 42, [], GeographicWorldSnapshot.Empty, people).CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Progression = ProgressionWorldSnapshot.Open(initial.Calendar, catalog, [new(family, new("archetype:river/boatmen"))]),
        }));
        var grant = new Capability(CapabilityKind.Tradition, new("tradition:river/ferry_service"));
        for (int revision = 0; revision < 2; revision++)
        {
            var command = CampaignCommand.Create(new($"command:test/study/{revision}"), actor, sim.World.Calendar.Date,
                new StudyCommandPayload(family, new("research:river/ferry"), revision));
            Assert.True(sim.Submit(command).IsValid);
            var outcome = Assert.IsType<ResearchAdvancedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
            Assert.Equal(revision == 1, outcome.Completed);
            Assert.Equal(outcome.Completed, sim.World.Progression.HasCapability(family, grant));
        }
        var store = new SaveStore();
        string file = Path.Combine(fixture.Root, "study.gz");
        var manifests = result.Registry.ToSaveManifestReferences();
        store.SaveAtomic(file, SaveEnvelope.Create("0.1.0", manifests, sim, DateTimeOffset.UnixEpoch));
        var restored = WorldState.Restore(store.Load(file, manifests).Snapshot);
        Assert.True(restored.Progression.HasCapability(family, grant));
        var withoutMod = new ContentPackLoader().Load([original], "0.1.0", fixture.Root);
        Assert.Throws<SaveCompatibilityException>(() => store.Load(file, withoutMod.Registry.ToSaveManifestReferences()));
    }

    [Theory]
    [InlineData("namespace")]
    [InlineData("version")]
    [InlineData("repeated")]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("state")]
    [InlineData("references")]
    [InlineData("unknown")]
    [InlineData("integer")]
    [InlineData("combined")]
    [InlineData("kind")]
    [InlineData("facility")]
    [InlineData("omitted")]
    [InlineData("empty")]
    [InlineData("cycle")]
    [InlineData("cross")]
    [InlineData("undeclared")]
    [InlineData("english")]
    [InlineData("korean")]
    public void InvalidOrUntranslatedCatalogIsRejectedAtomically(string fault)
    {
        using var fixture = new ContentPackFixture();
        string good = fixture.WritePack(new("pack:base"), builtIn: true, records: [ContentPackFixture.FictionalRecord("record:base")]);
        var record = Record();
        string text = Read("localization.csv");
        var root = record.Data["nodes"]![0]!.AsObject();
        switch (fault)
        {
            case "namespace":
                record = record with { Id = new("record:wrong") };
                text = text.Replace(CatalogId.Value, record.Id.Value, StringComparison.Ordinal);
                break;
            case "version": record.Data["contractVersion"] = 2; break;
            case "repeated":
                string duplicate = record.Data.ToJsonString().Replace("\"contractVersion\":1",
                    "\"contractVersion\":1,\"contractVersion\":1", StringComparison.Ordinal);
                record = record with { Data = JsonNode.Parse(duplicate)!.AsObject() };
                break;
            case "missing": record.Data["nodes"]![2] = null; break;
            case "extra": root["sessions"] = 100; break;
            case "state": record.Data["owners"] = new JsonArray(); break;
            case "references": record.Data["references"] = new JsonArray(); break;
            case "unknown": root["track"] = "imperial"; break;
            case "integer": root["track"] = 1; break;
            case "combined": root["track"] = "legacy, legacy"; break;
            case "kind": root["unlocks"]![0]!["kind"] = "perk"; break;
            case "facility": root["requiredFacility"] = "ferry"; break;
            case "omitted": root.Remove("requiredFacility"); break;
            case "empty": root["unlocks"] = new JsonArray(); break;
            case "cycle": root["prerequisites"] = new JsonArray("research:river/archives"); break;
            case "cross": root["prerequisites"] = new JsonArray("research:river/canals"); break;
            case "undeclared": record = record with { LocalizationKeys = record.LocalizationKeys.Skip(1).ToArray() }; break;
            case "english":
            case "korean":
                var locale = fault == "english" ? "en-US" : "ko-KR";
                text = string.Join('\n', text.Split('\n').Where(row => !row.StartsWith($"loc:river/ferry,{locale},", StringComparison.Ordinal)));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        string bad = fixture.WritePack(PackId, records: [record, ContentPackFixture.FictionalRecord("record:collateral")],
            localizationCsv: text);
        var result = new ContentPackLoader().Load([bad, good], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "progression.catalog" && d.RecordId == record.Id);
        Assert.Equal(new EntityId("record:base"), Assert.Single(result.Registry.Records).Id);
        Assert.Empty(result.Registry.LocalizationEntries);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("keys")]
    [InlineData("duplicate")]
    public void InvalidModLeavesTheEarlierCatalogAndManifestIntact(string fault)
    {
        using var fixture = new ContentPackFixture();
        var loader = new ContentPackLoader();
        string original = WriteCatalog(fixture);
        var initial = loader.Load([original], "0.1.0", fixture.Root);
        var record = Record();
        var nodes = record.Data["nodes"]!;
        nodes[0]!["prerequisites"] = new JsonArray("research:river/archives");
        string mod = fault switch
        {
            "cycle" => fixture.WritePack(new("pack:bad"), overrides: [new(1, CatalogId, [new("/data/nodes", nodes)])]),
            "keys" => fixture.WritePack(new("pack:bad"), overrides: [new(1, CatalogId, [new("/localizationKeys", new JsonArray())])]),
            "duplicate" => fixture.WritePack(new("pack:bad"), records: [Record() with { Id = new("progression_catalog:test/other") }]),
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
        string dependent = fixture.WritePack(new("pack:requires_bad"), dependencies: [new(new("pack:bad"), "1.0.0", true)]);
        var result = loader.Load([dependent, mod, original], "0.1.0", fixture.Root);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "progression.catalog");
        Assert.Contains(result.Report.Diagnostics, d => d.Code == "dependency.invalid");
        Assert.Equal(initial.Registry.Checksum, result.Registry.Checksum);
        Assert.Equal(initial.Registry.ToSaveManifestReferences(), result.Registry.ToSaveManifestReferences());
        var catalog = ProgressionContentLoader.LoadCatalog(result.Registry, CatalogId);
        Assert.Empty(Assert.Single(catalog.Nodes, node => node.NodeId.Value == "research:river/ferry").Prerequisites);
    }
}
