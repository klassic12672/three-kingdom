using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionKind = Simulation.Core.PoliticalServiceAction;
using Status = Simulation.Core.PoliticalServiceStatus;

namespace Simulation.Core.Tests;

public sealed partial class PoliticalServiceTests
{
    private static byte[] LegacyBytes() => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "save-schema-29-x2-history-backed.json"));

    [Fact]
    public void ExactSchema29PreservesWoundsPendingWorkAndWorldWithoutInventingAllegiance()
    {
        var bytes = LegacyBytes();
        Assert.Equal("33b928c6fb875e4bc310138e0a7af38dfa94d4ad3d6e6525f9de44469d1c2f81",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        JsonObject original = JsonNode.Parse(bytes)!.AsObject();
        var old = original.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(29, old.SchemaVersion);
        Assert.Empty(WorldState.Restore(old.Snapshot).Politics.CaptureSnapshot().Services);
        var unregistered = Create().World.CaptureSnapshot().Politics;
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(old.Snapshot with { Politics = unregistered }));
        Assert.Equal("sp04x2@ca7d7b8d1b38f41dba706291dd95bf85510c33a4", old.GameVersion);
        Assert.Equal("6a032ed9213dbe983551df9456f03bd5bb849f907bea54ddf922c34f466f7a0e", old.Checksum);
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(old.Snapshot, 29).Value);
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(original);
        var expected = JsonNode.Parse(bytes)!.AsObject();
        Assert.True(JsonNode.DeepEquals(expected, original));
        expected["schemaVersion"] = 30;
        PoliticalSaveAssertions.AddSchema30Politics(expected["snapshot"]!.AsObject());
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 30).Value;
        var schema30 = new SaveMigrationV29ToV30().Migrate((JsonObject)original.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema30));
        PoliticalSaveAssertions.AddGovernance(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 31;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 31).Value;
        var schema31 = new SaveMigrationV30ToV31().Migrate((JsonObject)schema30.DeepClone());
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
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(envelope.Snapshot, 29).Value);
        Assert.Contains(envelope.DiagnosticEvents, e => e.Payload is CharacterConditionActionResolvedEventPayload
            { Action: ApplyCharacterWoundAction });
        var simulation = new CampaignSimulation(WorldState.Restore(envelope.Snapshot));
        Assert.Empty(simulation.World.Politics.CaptureSnapshot().Memberships);
        Assert.IsType<RelationshipActionResolvedEventPayload>(Assert.Single(simulation.ResolveTurn()).Payload);
        Assert.Equal(bytes, LegacyBytes());
    }

    [Theory]
    [InlineData("null-graph")]
    [InlineData("system")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("event-label")]
    [InlineData("command-label")]
    [InlineData("pending")]
    [InlineData("null-field")]
    [InlineData("checksum")]
    public void Schema29RejectsInjectedPoliticsAndCorruptionBeforeMigrating(string field)
    {
        var source = JsonNode.Parse(LegacyBytes())!.AsObject();
        JsonNode snapshot = source["snapshot"]!;
        switch (field)
        {
            case "null-graph": snapshot["politics"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = PoliticalSystem.SystemId, ["version"] = 1 }); break;
            case "command": source["diagnosticCommands"]![0]!["payload"]!["$type"] = "political_service.v1"; break;
            case "event": source["diagnosticEvents"]![0]!["payload"]!["$type"] = "political_service_resolved.v1"; break;
            case "event-label": source["diagnosticEvents"]![0]!["eventType"] = "political_service_resolved.v1"; break;
            case "command-label": source["diagnosticCommands"]![0]!["commandType"] = "political_service.v1"; break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = "political_service.v1"; break;
            case "null-field": source["diagnosticCommands"]![0]!["payload"]!["expectedRevision"] = null; break;
            case "checksum": source["checksum"] = new string('0', 64); break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
        var before = source.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(source));
        Assert.True(JsonNode.DeepEquals(before, source));
    }

    [Fact]
    public void PendingServiceReplaysAndSurvivesAtomicSaveAndTierChanges()
    {
        var initial = Create().World.CaptureSnapshot();
        EntityId synthetic = new("synthetic:test/tier");
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Entities = [new SyntheticEntitySnapshot(synthetic, SimulationTier.Full, 1, 2, 3, [])],
        }));
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Submit(sim, Order(sim, Officer, Host, ActionKind.Accept, 1));
        var folder = Directory.CreateTempSubdirectory("sp05a-");
        try
        {
            var store = new SaveStore();
            string path = Path.Combine(folder.FullName, "campaign.gz");
            store.SaveAtomic(path, SaveEnvelope.Create("test", [], sim));
            var loaded = store.Load(path);
            Assert.Equal(46, loaded.SchemaVersion);
            Assert.Equal("political_service.v1", Assert.Single(loaded.Snapshot.PendingCommands).CommandType);
            var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
            var events = sim.ResolveTurn();
            Assert.Equal("political_service_resolved.v1", Assert.Single(events).EventType);
            Assert.Equal(Serialize(events), Serialize(replay.ResolveTurn()));
            Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
                SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
            string active = Serialize(sim.World.Politics.CaptureSnapshot());
            foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate, SimulationTier.Full })
            {
                Submit(sim, CampaignCommand.Create(new($"command:politics/tier-{(int)tier}"), synthetic,
                    sim.World.Calendar.Date, new ChangeSimulationTierCommandPayload(synthetic, tier)));
                Assert.IsType<SimulationTierChangedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
                Assert.Equal(active, Serialize(sim.World.Politics.CaptureSnapshot()));
            }
            store.SaveAtomic(path, SaveEnvelope.Create("test", [], sim));
            var restored = WorldState.Restore(store.Load(path).Snapshot);
            Assert.Equal(active, Serialize(restored.Politics.CaptureSnapshot()));
            Assert.Equal(Status.Serving, Assert.Single(restored.Politics.GetCurrentServices(Officer)).Status);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void RestoredStaleAnswersCancelButUnreachableRevisionsFail()
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Submit(sim, Order(sim, Officer, Host, ActionKind.Accept, 1) with
        {
            IssuedDate = sim.World.Calendar.Date.AddDays(5),
        });
        Resolve(sim, HostLeader, ActionKind.Withdraw, 1, Status.Withdrawn);
        var saved = sim.World.CaptureSnapshot();
        var pending = Assert.Single(saved.PendingCommands);
        var invalid = pending with { Payload = new PoliticalServiceCommandPayload(Host, Officer, ActionKind.Accept, 0) };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(saved with { PendingCommands = [invalid] }));
        var restored = new CampaignSimulation(WorldState.Restore(saved));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(restored.ResolveTurn()).Payload);
        Assert.Empty(restored.World.Politics.GetCurrentServices(Officer));
    }

    [Fact]
    public void RetainedServiceSourcesAreGlobalEvenForReplayedEvents()
    {
        var sim = Create();
        var before = sim.World.CaptureSnapshot();
        var change = Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        var world = WorldState.Restore(before);
        world.Apply(change);
        var payload = Assert.IsType<PoliticalServiceResolvedEventPayload>(change.Payload);
        var forged = change with
        {
            Priority = change.Priority + 1,
            AffectedIds = new[] { Host, HostLeader, Follower }.Order().ToArray(),
            Payload = payload with
            {
                Request = payload.Request with { CharacterId = Follower },
                Result = payload.Result with { CharacterId = Follower },
            },
        };
        var checksum = SimulationChecksum.Compute(world.CaptureSnapshot());
        Assert.Throws<SimulationValidationException>(() => world.Apply(forged));
        Assert.Equal(checksum, SimulationChecksum.Compute(world.CaptureSnapshot()));
    }

    [Fact]
    public void ReoffersAndIndependentDiagnosticEvictionSurviveRoundTrip()
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Resolve(sim, Officer, ActionKind.Accept, 1, Status.Serving);
        Resolve(sim, Officer, ActionKind.Resign, 2, Status.Resigned);
        Resolve(sim, HostLeader, ActionKind.Offer, 3, Status.Offered);
        var reply = Order(sim, Officer, Host, ActionKind.Accept, 4);
        Submit(sim, reply);
        Assert.False(sim.Submit(reply).IsValid);
        Assert.Single(sim.ResolveTurn());
        var save = SaveEnvelope.Create("test", [], sim);
        var folder = Directory.CreateTempSubdirectory("sp05a-diagnostics-");
        try
        {
            string path = Path.Combine(folder.FullName, "history.gz");
            var store = new SaveStore();
            store.SaveAtomic(path, save);
            Assert.Equal(5, Assert.Single(store.Load(path).Snapshot.Politics.Services).Revision);
            store.SaveAtomic(path, save with { DiagnosticCommands = [] });
            Assert.Equal(save.Checksum, store.Load(path).Checksum);

            var actions = save.DiagnosticEvents.ToArray();
            var old = Assert.IsType<PoliticalServiceResolvedEventPayload>(actions[1].Payload);
            actions[1] = actions[1] with
            {
                Payload = old with { Result = old.Result with { OfferCommandId = new("command:test/fake") } },
            };
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(path, save with { DiagnosticEvents = actions }));
            Assert.Equal(save.Checksum, store.Load(path).Checksum);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void MalformedOrForgedServiceEvidenceRecoversWithoutOverwritingPrimary()
    {
        var sim = Create();
        Resolve(sim, HostLeader, ActionKind.Offer, 0, Status.Offered);
        Resolve(sim, Officer, ActionKind.Accept, 1, Status.Serving);
        Submit(sim, Order(sim, Officer, Host, ActionKind.Resign, 2));
        var saved = SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);
        var folder = Directory.CreateTempSubdirectory("sp05a-recover-");
        try
        {
            var store = new SaveStore();
            string path = Path.Combine(folder.FullName, "primary.gz");
            store.SaveAtomic(path + ".1", saved);
            foreach (Action<JsonNode> tamper in new Action<JsonNode>[]
            {
                n => n["snapshot"]!.AsObject().Remove("politics"),
                n => n["snapshot"]!["politics"]!["services"] = null,
                n => n["snapshot"]!["politics"]!["contractVersion"] = 2,
                n => n["snapshot"]!["politics"]!["memberships"]![0]!.AsObject().Remove("subfactionId"),
                n => n["snapshot"]!["systemVersions"]!.AsArray().Add(new JsonObject
                    { ["systemId"] = PoliticalSystem.SystemId, ["version"] = 1 }),
                n => n["snapshot"]!["pendingCommands"]![0]!["payload"]!.AsObject().Remove("expectedRevision"),
                n => n["snapshot"]!["politics"]!["services"]![0]!["revision"] = 0,
                n =>
                {
                    n["snapshot"]!["politics"]!["services"]![0]!["revision"] = 4;
                    n["checksum"] = SimulationChecksum.Compute(n["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
                },
                n => n["diagnosticCommands"]![0]!["priority"] = 7,
                n => n["diagnosticCommands"]![0]!["validation"] = null,
                n => n["diagnosticCommands"]![0]!["commandId"] = JsonSerializer.SerializeToNode(
                    new EntityId("command:test/forged"), CanonicalJson.Options),
                n => n["diagnosticCommands"]![2]!["payload"]!["action"] = (int)ActionKind.Decline,
                n => n["diagnosticEvents"]![1]!["affectedIds"] = new JsonArray(),
                n => n["diagnosticEvents"]![1]!["payload"]!["result"]!["status"] = (int)Status.Resigned,
                n => n["diagnosticEvents"]![1]!["payload"]!["request"]!["expectedRevision"] = 5,
                n =>
                {
                    var offer = JsonSerializer.SerializeToNode(new EntityId("command:test/stolen"), CanonicalJson.Options);
                    n["snapshot"]!["politics"]!["services"]![0]!["offerCommandId"] = offer!.DeepClone();
                    n["diagnosticEvents"]![1]!["payload"]!["result"]!["offerCommandId"] = offer;
                    n["checksum"] = SimulationChecksum.Compute(n["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
                },
            })
            {
                var invalid = JsonSerializer.SerializeToNode(saved, CanonicalJson.Options)!;
                tamper(invalid);
                using (var file = File.Create(path))
                using (var gz = new GZipStream(file, CompressionLevel.Fastest))
                {
                    JsonSerializer.Serialize(gz, invalid);
                }
                byte[] before = File.ReadAllBytes(path);
                Assert.Throws<SaveCompatibilityException>(() => store.Load(path));
                var recovered = store.LoadWithRecovery(path);
                Assert.Equal(path + ".1", recovered.SourcePath);
                Assert.Equal(saved.Checksum, recovered.Envelope.Checksum);
                Assert.Equal(before, File.ReadAllBytes(path));
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
