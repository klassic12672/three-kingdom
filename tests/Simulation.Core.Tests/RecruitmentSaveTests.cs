using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.RecruitmentDecisionTests;
using static Simulation.Core.ArmyOrganizationAction;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class RecruitmentSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("recruitment-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "recruitment.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-44-sp07a-history-backed.json"));

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private void Write(JsonNode data)
    {
        using var file = File.Create(FileName);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, data);
    }

    private void VerifyRecovery()
    {
        var source = File.ReadAllBytes(FileName);
        var backup = File.ReadAllBytes(FileName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(FileName));
        var recovered = store.LoadWithRecovery(FileName);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(FileName + ".1", recovered.SourcePath);
        Assert.Equal(source, File.ReadAllBytes(FileName));
        Assert.Equal(backup, File.ReadAllBytes(FileName + ".1"));
    }

    [Fact]
    public void ExactSchema44PreservesThePendingExchangeAndAddsNoRestrictions()
    {
        var bytes = Legacy();
        Assert.Equal(35_379, bytes.Length);
        Assert.Equal("1e471e4aed316933883eef91abcdb955561c9c48e2e11c804061ef59c7d0f8b4",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(44, original.SchemaVersion);
        Assert.Equal("sp07a@ebc95bb019028a1c6815d5a9fcf8efcd375e6366", original.GameVersion);
        Assert.Equal("a1b942b4332668bd0902db9cfe2fdaa3e5dbe24f4952f800a88f8d18c474db5f", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddRecruitment(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 45;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 45).Value;
        var schema45 = new SaveMigrationV44ToV45().Migrate((JsonObject)input.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema45));
        PoliticalSaveAssertions.AddTraining(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 46;
        expected["checksum"] = SimulationChecksum.Compute(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Assert.True(JsonNode.DeepEquals(expected, migrated));

        Write(input);
        var before = File.ReadAllBytes(FileName);
        var saved = store.Load(FileName);
        Assert.Equal(46, saved.SchemaVersion);
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 44).Value);
        Assert.Empty(saved.Snapshot.Recruitment.Catalog.Generals);
        Assert.Empty(saved.Snapshot.Recruitment.Catalog.Types);
        Assert.Null(saved.Snapshot.Recruitment.Started);
        Assert.Single(saved.Snapshot.Armies.Decisions);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Null(sim.World.Recruitment.GetOptions(War.ArmyA, War.CommanderA));
        var inventory = Army.Inventory(Army.Roster(sim));
        var pending = Assert.Single(saved.Snapshot.PendingCommands);
        var outcome = Assert.Single(sim.ResolveTurn(), e => e.CausalId == pending.CommandId);
        var assignment = Assert.IsType<ArmyReorganizedEventPayload>(outcome.Payload);
        Assert.Equal(Exchange, assignment.Request.Action);
        Assert.Equal(2, assignment.Revision);
        Assert.Equal("5fd97a88c4b84d119c1ca6a01257b90dd61fb82b15897dc73f0787802e6a8576", assignment.RosterChecksum);
        var after = sim.World.CaptureSnapshot();
        Assert.Empty(after.PendingCommands);
        Assert.Equal("0d443c66443245e68ab1c055ba784f6353b8e3d401ab30d91ae2f022035da953",
            SimulationChecksum.ComputeForSaveSchema(after, 44).Value);
        Assert.Equal(inventory, Army.Inventory(Army.Roster(sim)));
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());

        // The old assignments remain verifiable when the new, lower ceiling
        // takes effect after both orders. A neutral exchange is still possible.
        var current = Enable(sim, Catalog(1, 300));
        Assert.True(Options(current).Capacity.OverCapacity);
        Army.Decide(current, Exchange);
        Assert.Equal(3, Army.Roster(Reload(current)).Revision);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("registration")]
    [InlineData("permission")]
    [InlineData("command")]
    [InlineData("checksum")]
    [InlineData("equipment")]
    [InlineData("authority")]
    public void MigrationAuthenticatesTheOldArmyAndRejectsPrematurePolicy(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["recruitment"] = null; break;
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = RecruitmentSystem.SystemId, ["version"] = 1 }); break;
            case "permission": data["diagnosticCommands"]![0]!["payload"]!["extraTrainingDays"] = 0; break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["unitLimit"] = 6; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "equipment": snapshot["armies"]!["armies"]![0]!["contingents"]![0]!["units"]![0]!["equipment"] = null; break;
            case "authority": snapshot["armies"]!["availabilityChanges"] = null; break;
        }
        Write(data);
        VerifyRecovery();
    }

    private CampaignSimulation Reload(CampaignSimulation sim)
    {
        var input = Save(sim);
        store.SaveAtomic(FileName, input);
        var saved = store.Load(FileName);
        var replay = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Equal(input.Checksum, saved.Checksum);
        Assert.Equal(input.Checksum, Save(replay).Checksum);
        Assert.Equal(Army.Json(Options(sim)), Army.Json(Options(replay)));
        return replay;
    }

    private static CampaignSimulation Pending()
    {
        var sim = Create(3, 900);
        Army.Decide(sim, Transfer);
        var next = Army.Request(sim, Army.Roster(sim), War.RulerA, War.A, Transfer, "back", 1, 0);
        War.Submit(sim, next with { IssuedDate = sim.World.Calendar.CurrentTurnDays().Last() });
        return sim;
    }

    [Fact]
    public void ADelayedTransferReusesTheOriginalLimitsAndUpdatesTheRestoredForecast()
    {
        var sim = Pending();
        var replay = Reload(sim);
        var before = Options(replay);
        Assert.True(Assert.Single(before.Types).Permitted);
        var left = Assert.Single(sim.ResolveTurn(), e => e.Payload is ArmyReorganizedEventPayload);
        var right = Assert.Single(replay.ResolveTurn(), e => e.Payload is ArmyReorganizedEventPayload);
        Assert.Equal(left.Payload, right.Payload);
        Assert.Equal(Save(sim).Checksum, Save(Reload(replay)).Checksum);
        Assert.Equal(new CommandCapacity(3, 3, 900, 900), Options(replay).Capacity);
        Assert.False(Evaluate(replay).Permitted);
        Assert.Equal(2, before.Capacity.Units);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("clock")]
    [InlineData("started")]
    [InlineData("catalog")]
    [InlineData("types")]
    [InlineData("generals")]
    [InlineData("permissions")]
    [InlineData("requirements")]
    [InlineData("requiredFacility")]
    [InlineData("extraTrainingDays")]
    [InlineData("aptitudeId")]
    [InlineData("cultures")]
    [InlineData("unlock")]
    public void MissingAndUnsupportedShapesRecoverFromBackupWithoutFileChanges(string fault)
    {
        var good = Save(Pending());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == RecruitmentSystem.SystemId)!;
        var recruitment = snapshot["recruitment"]!.AsObject();
        var catalog = recruitment["catalog"]!.AsObject();
        var type = catalog["types"]![0]!.AsObject();
        var general = catalog["generals"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("recruitment"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "clock": recruitment["started"]!.AsObject().Remove("turnIndex"); break;
            case "started" or "catalog": Assert.True(recruitment.Remove(fault)); break;
            case "types" or "generals": Assert.True(catalog.Remove(fault)); break;
            case "requirements" or "requiredFacility": Assert.True(type.Remove(fault)); break;
            case "permissions": Assert.True(general.Remove(fault)); break;
            default: Assert.True(general["permissions"]![0]!.AsObject().Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Theory]
    [InlineData("delayed")]
    [InlineData("earlier")]
    [InlineData("future")]
    [InlineData("omitted")]
    [InlineData("slots")]
    [InlineData("manpower")]
    [InlineData("unknown")]
    [InlineData("type")]
    [InlineData("unregistered")]
    public void AnOuterChecksumCannotChangeLimitsUsedByHistoricalAssignments(string fault)
    {
        var original = Standing();
        original.ResolveTurn();
        var sim = Enable(original, Catalog(3, 900));
        Army.Decide(sim, Transfer);
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var rules = snapshot.Recruitment;
        var profile = rules.Catalog.Generals.Single(g => g.GeneralId == War.CommanderA);
        switch (fault)
        {
            case "delayed": rules = rules with { Started = snapshot.Calendar }; break;
            case "earlier": rules = rules with { Started = snapshot.Armies.Started }; break;
            case "future": rules = rules with { Started = snapshot.Calendar.NextTurn() }; break;
            case "omitted": rules = RecruitmentWorldSnapshot.Empty; break;
            case "slots": rules = rules with { Catalog = Catalog(4, 900) }; break;
            case "manpower": rules = rules with { Catalog = Catalog(3, 901) }; break;
            case "unknown": rules = rules with { Catalog = new(1, [Spears], [profile with { GeneralId = War.RulerB }]) }; break;
            case "type": rules = rules with { Catalog = rules.Catalog with { Types = [Spears with { TrainingDays = 0 }] } }; break;
            case "unregistered": snapshot = snapshot with
                { SystemVersions = snapshot.SystemVersions.Where(s => s.SystemId != RecruitmentSystem.SystemId).ToArray() }; break;
        }
        snapshot = snapshot with { Recruitment = rules };
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void RechecksummedPendingOrderCannotOverfillARecentlyActivatedProfile()
    {
        var initial = Standing();
        var transfer = Army.Request(initial, Army.Roster(initial), War.RulerA, War.A, Transfer, "invalid", 1, 0);
        War.Submit(initial, transfer);
        var saved = Save(initial);
        var snapshot = saved.Snapshot with { Recruitment = RecruitmentWorldSnapshot.Open(initial.World.Calendar, Catalog(3, 900)) };
        var bad = saved with { Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }
}
