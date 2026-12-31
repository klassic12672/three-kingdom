using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.SubfactionDecisionTests;
using Act = Simulation.Core.SubfactionAction;

namespace Simulation.Core.Tests;

public sealed class SubfactionSaveTests
{
    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(
        AppContext.BaseDirectory, "Fixtures", "save-schema-30-sp05a-history-backed.json"));

    [Fact]
    public void ExactServiceSaveMigratesWithoutMoneyAppointmentsOrRecognitionAndContinues()
    {
        byte[] bytes = Legacy();
        Assert.Equal(13_423, bytes.Length);
        Assert.Equal("90a659d0483f2e2afc1cf26064493434b9d57da08e7c354eb399f6b52ac840cc",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var source = JsonNode.Parse(bytes)!.AsObject();
        var old = source.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(30, old.SchemaVersion);
        Assert.Equal("sp05a@050fccdac092d729ec9017d2ef09a2d2d1675c43", old.GameVersion);
        Assert.Equal("06d558d2551d41f02c7023ae93a058b5b65894a90cd1d5d0fcd35a7415caa09a", old.Checksum);
        var standalone = WorldState.Restore(old.Snapshot);
        Assert.Empty(standalone.SubfactionGovernance.CaptureSnapshot().Mandates);
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(old.Snapshot with
        {
            SubfactionGovernance = new(1, [new(1, old.Snapshot.Politics.Factions[0].FactionId, 1)], []),
        }));
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(source);
        var expected = JsonNode.Parse(bytes)!.AsObject();
        Assert.True(JsonNode.DeepEquals(expected, source));
        expected["schemaVersion"] = 31;
        PoliticalSaveAssertions.AddGovernance(expected["snapshot"]!.AsObject());
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 31).Value;
        var schema31 = new SaveMigrationV30ToV31().Migrate((JsonObject)source.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema31));
        PoliticalSaveAssertions.AddCourt(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 32;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 32).Value;
        var schema32 = new SaveMigrationV31ToV32().Migrate((JsonObject)schema31.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema32));
        PoliticalSaveAssertions.AddImperial(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 33;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 33).Value;
        var schema33 = new SaveMigrationV32ToV33().Migrate((JsonObject)schema32.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema33));
        PoliticalSaveAssertions.AddDiplomacy(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 34;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 34).Value;
        var schema34 = new SaveMigrationV33ToV34().Migrate((JsonObject)schema33.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema34));
        PoliticalSaveAssertions.AddEspionage(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 35;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 35).Value;
        var schema35 = new SaveMigrationV34ToV35().Migrate((JsonObject)schema34.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema35));
        PoliticalSaveAssertions.AddCrisis(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 36;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 36).Value;
        var schema36 = new SaveMigrationV35ToV36().Migrate((JsonObject)schema35.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema36));
        PoliticalSaveAssertions.AddWar(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 37;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 37).Value;
        var schema37 = new SaveMigrationV36ToV37().Migrate((JsonObject)schema36.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema37));
        PoliticalSaveAssertions.AddPopulation(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 38;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 38).Value;
        var schema38 = new SaveMigrationV37ToV38().Migrate((JsonObject)schema37.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema38));
        PoliticalSaveAssertions.AddEconomy(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 39;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 39).Value;
        var schema39 = new SaveMigrationV38ToV39().Migrate((JsonObject)schema38.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema39));
        PoliticalSaveAssertions.AddAdministration(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 40;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 40).Value;
        var schema40 = new SaveMigrationV39ToV40().Migrate((JsonObject)schema39.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema40));
        PoliticalSaveAssertions.AddConstruction(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 41;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 41).Value;
        var schema41 = new SaveMigrationV40ToV41().Migrate((JsonObject)schema40.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema41));
        PoliticalSaveAssertions.AddProgression(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 42;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 42).Value;
        var schema42 = new SaveMigrationV41ToV42().Migrate((JsonObject)schema41.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema42));
        PoliticalSaveAssertions.AddLevies(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 43;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 43).Value;
        var schema43 = new SaveMigrationV42ToV43().Migrate((JsonObject)schema42.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema43));
        PoliticalSaveAssertions.AddArmies(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 44;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 44).Value;
        var schema44 = new SaveMigrationV43ToV44().Migrate((JsonObject)schema43.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema44));
        PoliticalSaveAssertions.AddRecruitment(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 45;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 45).Value;
        var schema45 = new SaveMigrationV44ToV45().Migrate((JsonObject)schema44.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema45));
        PoliticalSaveAssertions.AddTraining(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 46;
        expected["checksum"] = SimulationChecksum.Compute(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Assert.True(JsonNode.DeepEquals(expected, migrated));
        var envelope = migrated.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(envelope.Snapshot, 30).Value);
        Assert.Empty(envelope.Snapshot.SubfactionGovernance.Budgets);
        Assert.Empty(envelope.Snapshot.SubfactionGovernance.Mandates);
        Assert.Equal(2, envelope.Snapshot.Politics.Services.Count);
        var replay = new CampaignSimulation(WorldState.Restore(envelope.Snapshot));
        Assert.IsType<PoliticalServiceResolvedEventPayload>(Assert.Single(replay.ResolveTurn()).Payload);
        Assert.All(replay.World.Politics.CaptureSnapshot().Services, row => Assert.Equal(PoliticalServiceStatus.Serving, row.Status));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("missing-politics")]
    [InlineData("early-state")]
    [InlineData("registration")]
    [InlineData("discriminator")]
    [InlineData("event-label")]
    [InlineData("command-label")]
    [InlineData("early-budgets")]
    [InlineData("null-field")]
    [InlineData("invalid-checksum")]
    public void Schema30RejectsPrematureStateAndVocabularyAndPreservesSource(string fault)
    {
        var source = JsonNode.Parse(Legacy())!.AsObject();
        var snapshot = source["snapshot"]!;
        switch (fault)
        {
            case "missing-politics": snapshot.AsObject().Remove("politics"); break;
            case "early-state": snapshot["subfactionGovernance"] = null; break;
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = SubfactionSystem.SystemId, ["version"] = 1 }); break;
            case "discriminator": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = SubfactionSystem.CommandType; break;
            case "event-label": source["diagnosticEvents"]![0]!["eventType"] = SubfactionSystem.EventType; break;
            case "command-label": source["diagnosticCommands"]![0]!["commandType"] = SubfactionSystem.CommandType; break;
            case "early-budgets": source["unexpected"] = new JsonObject { ["budgets"] = null }; break;
            case "null-field": source["diagnosticCommands"]![0]!["payload"]!["stewardConfirmed"] = null; break;
            case "invalid-checksum": source["checksum"] = new string('0', 64); break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        var copy = source.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(source));
        Assert.True(JsonNode.DeepEquals(copy, source));
    }

    [Fact]
    public void InvalidLegacyPoliticsRecoverBeforeSortingAndLeaveBothFilesAlone()
    {
        var folder = Directory.CreateTempSubdirectory("sp05b-legacy-");
        try
        {
            string path = Path.Combine(folder.FullName, "schema30.gz");
            static void Write(string file, JsonNode data)
            {
                using var stream = File.Create(file);
                using var gzip = new GZipStream(stream, CompressionLevel.Fastest);
                JsonSerializer.Serialize(gzip, data);
            }
            Write(path + ".1", JsonNode.Parse(Legacy())!);
            var backup = File.ReadAllBytes(path + ".1");
            var store = new SaveStore();
            foreach (string key in new[] { "factions", "subfactions", "memberships", "services" })
            {
                var broken = JsonNode.Parse(Legacy())!;
                broken["snapshot"]!["politics"]![key]![0] = null;
                Write(path, broken);
                var before = File.ReadAllBytes(path);
                Assert.Throws<SaveCompatibilityException>(() => store.Load(path));
                var recovered = store.LoadWithRecovery(path);
                Assert.Equal(path + ".1", recovered.SourcePath);
                Assert.Equal(46, recovered.Envelope.SchemaVersion);
                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.Equal(backup, File.ReadAllBytes(path + ".1"));
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void TwoFreshAllocationsCannotShareATransferSourceWithoutDiagnostics()
    {
        var sim = Create();
        var first = Decide(sim, Ruler, Act.Allocate, 30).Result;
        var second = Decide(sim, Ruler, Act.Allocate, 10, bloc: Right).Result;
        var snapshot = sim.World.CaptureSnapshot();
        var spoofed = second with { LastCommandId = first.LastCommandId, ChangedOn = first.ChangedOn };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
        {
            SubfactionGovernance = snapshot.SubfactionGovernance with { Mandates = [first, spoofed] },
        }));
    }

    [Fact]
    public void InvalidMandatesAreRejectedEvenAfterDiagnosticEviction()
    {
        var sim = Funded();
        var funded = sim.World.CaptureSnapshot();
        var initial = Assert.Single(funded.SubfactionGovernance.Mandates);
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(funded with
        {
            SubfactionGovernance = funded.SubfactionGovernance with { Mandates = [initial with { Revision = 2 }] },
        }));

        Decide(sim, Leader, Act.ProposeAutonomy, 20);
        Decide(sim, Steward, Act.Endorse);
        var approved = Decide(sim, Ruler, Act.Approve).Result;
        Assert.Equal(6, approved.Revision);
        var envelope = SaveEnvelope.Create("test", [], sim) with { DiagnosticCommands = [], DiagnosticEvents = [] };
        var folder = Directory.CreateTempSubdirectory("sp05b-grant-");
        try
        {
            var store = new SaveStore();
            var path = Path.Combine(folder.FullName, "campaign.gz");
            store.SaveAtomic(path, envelope);
            foreach (var invalid in new[]
            {
                approved with { Treasury = Total - 19 },
                approved with { StewardId = null, StewardConfirmed = false },
                approved with { LastCommandId = new("command:test/other") },
                approved with { ChangedOn = approved.ChangedOn.AddDays(1) },
                approved with { Motion = new(SubfactionObjective.AidSibling, 1, Right, false) },
                approved with { Recognition = approved.Recognition! with { ApprovalRevision = 5 } },
            })
            {
                var altered = envelope.Snapshot with
                {
                    SubfactionGovernance = envelope.Snapshot.SubfactionGovernance with { Mandates = [invalid] },
                };
                Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(path,
                    envelope with { Snapshot = altered, Checksum = SimulationChecksum.Compute(altered).Value }));
                Assert.Equal(envelope.Checksum, store.Load(path).Checksum);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void UnreachablePendingDecisionsFailButLegitimateCompetingAllocationsCanBecomeStale()
    {
        var sim = Funded();
        var snapshot = sim.World.CaptureSnapshot();
        foreach (var impossible in new[]
        {
            Order(sim, Ruler, Act.Approve) with { Payload = new SubfactionDecisionCommandPayload(Left, Act.Approve, 0) },
            Order(sim, Ruler, Act.Allocate, Total + 1),
        })
        {
            Assert.Throws<SimulationValidationException>(() =>
                WorldState.Restore(snapshot with { PendingCommands = [impossible] }));
        }

        var deferred = Order(sim, Ruler, Act.Allocate, 30, bloc: Right) with
        {
            IssuedDate = sim.World.Calendar.Date.AddDays(5),
        };
        Assert.True(sim.Submit(deferred).IsValid);
        Decide(sim, Ruler, Act.Allocate, 1);
        var replay = new CampaignSimulation(WorldState.Restore(sim.World.CaptureSnapshot()));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(replay.ResolveTurn()).Payload);
        Assert.Equal(29, replay.World.SubfactionGovernance.GetReserve(Parent));
    }

    [Fact]
    public void PendingApprovalSaveReloadAndTierChangesPreserveBothMandates()
    {
        var original = Funded();
        Decide(original, Leader, Act.ProposeAutonomy, 20);
        Decide(original, Steward, Act.Endorse);
        var approval = Order(original, Ruler, Act.Approve);
        Assert.True(original.Submit(approval).IsValid);
        var folder = Directory.CreateTempSubdirectory("sp05b-replay-");
        try
        {
            string path = Path.Combine(folder.FullName, "save.gz");
            var store = new SaveStore();
            store.SaveAtomic(path, SaveEnvelope.Create("test", [], original));
            var saved = store.Load(path);
            Assert.Equal(46, saved.SchemaVersion);
            Assert.Equal(SubfactionSystem.CommandType, Assert.Single(saved.Snapshot.PendingCommands).CommandType);
            var replay = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
            Assert.Equal(JsonSerializer.Serialize(original.ResolveTurn(), CanonicalJson.Options),
                JsonSerializer.Serialize(replay.ResolveTurn(), CanonicalJson.Options));
            Decide(replay, Leader, Act.ProposeAid, 15, Right);
            Decide(replay, Steward, Act.Endorse);
            var result = SaveEnvelope.Create("test", [], replay);
            store.SaveAtomic(path, result);
            var loaded = store.Load(path);
            Assert.Equal(result.Checksum, loaded.Checksum);
            var snapshot = loaded.Snapshot;
            var rows = snapshot.SubfactionGovernance.Mandates;
            Assert.Equal(2, rows.Count);
            var reversed = snapshot with
            {
                SubfactionGovernance = snapshot.SubfactionGovernance with { Mandates = rows.Reverse().ToArray() },
            };
            Assert.Equal(loaded.Checksum, SimulationChecksum.Compute(reversed).Value);
            EntityId id = new("synthetic:probe/tier");
            var tiered = new CampaignSimulation(WorldState.Restore(reversed with
            {
                Entities = [new SyntheticEntitySnapshot(id, SimulationTier.Full, 1, 2, 3, [])],
            }));
            foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate, SimulationTier.Full })
            {
                Assert.True(tiered.Submit(CampaignCommand.Create(
                    new($"command:probe/tier-{(int)tier}"), id, tiered.World.Calendar.Date,
                    new ChangeSimulationTierCommandPayload(id, tier))).IsValid);
                Assert.IsType<SimulationTierChangedEventPayload>(Assert.Single(tiered.ResolveTurn()).Payload);
                Assert.Equal(rows, tiered.World.SubfactionGovernance.CaptureSnapshot().Mandates);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void CorruptOrRehashedInconsistentStateRecoversWithoutRewritingTheCandidate()
    {
        var sim = Funded();
        Decide(sim, Leader, Act.ProposeAid, 12, Right);
        Decide(sim, Steward, Act.Endorse);
        Decide(sim, Ruler, Act.Approve);
        Assert.True(sim.Submit(Order(sim, Leader, Act.ProposeAutonomy, 8)).IsValid);
        var valid = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("sp05b-recovery-");
        try
        {
            var store = new SaveStore();
            string path = Path.Combine(folder.FullName, "save.gz");
            store.SaveAtomic(path + ".1", valid);
            store.SaveAtomic(path, valid with { DiagnosticCommands = [] });
            Assert.Equal(valid.Checksum, store.Load(path).Checksum);
            foreach (Action<JsonNode> tamper in new Action<JsonNode>[]
            {
                n => n["snapshot"]!.AsObject().Remove("subfactionGovernance"),
                n => n["snapshot"]!["subfactionGovernance"]!["mandates"] = null,
                n => n["snapshot"]!["systemVersions"]!.AsArray().Add(new JsonObject
                    { ["systemId"] = SubfactionSystem.SystemId, ["version"] = 1 }),
                n => n["snapshot"]!["pendingCommands"]![0]!["payload"]!.AsObject().Remove("expectedRevision"),
                n => n["diagnosticCommands"]![6]!["payload"]!["amount"] = 9,
                n => n["diagnosticEvents"]![5]!["affectedIds"] = new JsonArray(),
                n => n["diagnosticEvents"]![5]!["payload"]!["recipientResult"]!["treasury"] = 18,
                n => n["diagnosticEvents"]![5]!["payload"]!["before"]!["treasury"] = 71,
                n => n["diagnosticEvents"]![3]!["payload"]!["result"]!["motion"]!["amount"] = 11,
                n =>
                {
                    n["snapshot"]!["subfactionGovernance"]!["mandates"]![0]!["treasury"] = 50;
                    n["checksum"] = SimulationChecksum.Compute(n["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
                },
            })
            {
                var broken = JsonSerializer.SerializeToNode(valid, CanonicalJson.Options)!;
                tamper(broken);
                using (var file = File.Create(path))
                using (var gz = new GZipStream(file, CompressionLevel.Fastest))
                {
                    JsonSerializer.Serialize(gz, broken);
                }
                byte[] bytes = File.ReadAllBytes(path);
                Assert.Throws<SaveCompatibilityException>(() => store.Load(path));
                var recovered = store.LoadWithRecovery(path);
                Assert.Equal(path + ".1", recovered.SourcePath);
                Assert.Equal(valid.Checksum, recovered.Envelope.Checksum);
                Assert.Equal(bytes, File.ReadAllBytes(path));
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
