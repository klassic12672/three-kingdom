using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.SpyAction;
using static Simulation.Core.Tests.EspionageDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EspionageSaveTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("spy-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(directory.FullName, "dispatch.gz");
    public void Dispose() => directory.Delete(true);

    private static byte[] Prior() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-34-sp05e-history-backed.json"));

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private void Write(JsonNode node)
    {
        using var file = File.Create(FileName);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, node);
    }

    private void VerifyRecovery()
    {
        var original = File.ReadAllBytes(FileName);
        var backup = File.ReadAllBytes(FileName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(FileName));
        var recovered = store.LoadWithRecovery(FileName);
        Assert.Equal(FileName + ".1", recovered.SourcePath);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(original, File.ReadAllBytes(FileName));
        Assert.Equal(backup, File.ReadAllBytes(FileName + ".1"));
    }

    [Fact]
    public void ExactSchema34KeepsRatifiedTermsAndQueuedPledgeWithoutInventingSpies()
    {
        var bytes = Prior();
        Assert.Equal(27_057, bytes.Length);
        Assert.Equal("219dbe642bd3c926dfd0471a6c4d7c60dffe698c7b58372215a5d170768d89c6",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var before = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(34, before.SchemaVersion);
        Assert.Equal("sp05e@c082c18111a52b1339687860efe60c1ae6166d83", before.GameVersion);
        Assert.Equal("2415d501a87443d44d0f91dede92e0a19f1a5d2171605460e9d892c9140d29b2", before.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddEspionage(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 35;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 35).Value;
        var schema35 = new SaveMigrationV34ToV35().Migrate((JsonObject)input.DeepClone());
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
        Assert.Empty(WorldState.Restore(before.Snapshot).Espionage.CaptureSnapshot().Operations);
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(before.Snapshot with
        {
            Espionage = Active().World.Espionage.CaptureSnapshot(),
        }));

        Write(input);
        var original = File.ReadAllBytes(FileName);
        var loaded = store.Load(FileName);
        Assert.Equal(before.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 34).Value);
        Assert.Empty(loaded.Snapshot.Espionage.Operations);
        Assert.Equal(3, loaded.DiagnosticEvents.Count);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(TreatyStatus.Active, Pact.Accord(sim).Status);
        Assert.Equal(50, sim.World.Diplomacy.GetBalance(Pact.B));
        Assert.Equal(0, Pact.Accord(sim).CoalitionFund);
        Assert.IsType<DiplomaticResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(10, sim.World.Diplomacy.GetBalance(Pact.B));
        Assert.Equal(40, Pact.Accord(sim).CoalitionFund);
        Assert.Empty(sim.ResolveTurn());
        Assert.Equal(40, Pact.Accord(sim).CoalitionFund);
        Assert.Equal(original, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Prior());
    }

    [Theory]
    [InlineData("registration")]
    [InlineData("snapshot")]
    [InlineData("decision")]
    [InlineData("phase")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("commandType")]
    [InlineData("checksum")]
    [InlineData("missionId")]
    [InlineData("handlerRevision")]
    [InlineData("contactTrust")]
    [InlineData("serviceRevision")]
    [InlineData("blockedUntil")]
    [InlineData("reportId")]
    public void Schema34RejectsFutureVocabularyAndDamagedTreatyHistory(string fault)
    {
        var old = JsonNode.Parse(Prior())!.AsObject();
        Write(old);
        File.Copy(FileName, FileName + ".1");
        var snapshot = old["snapshot"]!;
        switch (fault)
        {
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = EspionageSystem.SystemId, ["version"] = 1 }); break;
            case "snapshot": snapshot["espionage"] = null; break;
            case "decision": snapshot["diplomacy"]!["ledger"]![0]!["request"] = null; break;
            case "phase": snapshot["lastEventPhase"] = (int)ResolutionPhase.EspionageReview; break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = EspionageSystem.CommandType; break;
            case "event": old["diagnosticEvents"]![0]!["payload"]!["$type"] = EspionageSystem.EventType; break;
            case "commandType": old["diagnosticCommands"]![0]!["commandType"] = EspionageSystem.CommandType; break;
            case "checksum": old["checksum"] = new string('0', 64); break;
            default: old["extra"] = new JsonObject { [fault] = null }; break;
        }
        var copy = old.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(old));
        Assert.True(JsonNode.DeepEquals(copy, old));
        Write(old);
        VerifyRecovery();
    }

    [Fact]
    public void ADoubleAgentsUnsentReportSurvivesCompressionAndTierChangeWithTheSameDelivery()
    {
        var sim = Active();
        Decide(sim, Agent, OfferDouble);
        Decide(sim, Defender, AcceptDouble);
        var report = Decide(sim, Agent, ObserveStores).Mission!.Pending!;
        Assert.Equal(ReportOrigin.Fabricated, report.Origin);
        var actor = sim.World.Entities.Single().Id;
        Pact.Submit(sim, Order(sim, Agent, Send));
        Pact.Submit(sim, CampaignCommand.Create(new("command:test/tier"), actor, sim.World.Calendar.Date,
            new ChangeSimulationTierCommandPayload(actor, SimulationTier.Aggregate)));
        var snapshot = Save(sim);
        var reversed = snapshot.Snapshot with { PendingCommands = snapshot.Snapshot.PendingCommands.Reverse().ToArray() };
        Assert.Equal(snapshot.Checksum, SimulationChecksum.Compute(reversed).Value);
        store.SaveAtomic(FileName, snapshot with { Snapshot = reversed });
        var other = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        foreach (var branch in new[] { sim, other })
        {
            Assert.Equal(SpyAllegiance.Double, Mission(branch).Allegiance);
            Assert.Equal(report, Mission(branch).Pending);
            Assert.Null(Mission(branch).Delivered);
            Assert.Equal(2, branch.ResolveTurn().Count);
            Assert.Equal(SimulationTier.Aggregate, branch.World.Entities.Single().Tier);
            Assert.Equal(report, Mission(branch).Delivered!.Observation);
            Assert.Null(Mission(branch).Pending);
            Assert.False(branch.Submit(Order(branch, Agent, Send)).IsValid);
        }
        Assert.Equal(Save(sim).Checksum, Save(other).Checksum);
    }

    [Theory]
    [InlineData("priority")]
    [InlineData("wrong-agent")]
    [InlineData("reordered")]
    [InlineData("missing-consent")]
    [InlineData("extra-report")]
    [InlineData("loyalty")]
    [InlineData("suspicion")]
    [InlineData("confidence")]
    [InlineData("report-source")]
    [InlineData("outcome")]
    [InlineData("contact")]
    [InlineData("watch")]
    [InlineData("pending")]
    [InlineData("diagnostic")]
    [InlineData("affected")]
    [InlineData("before-order")]
    [InlineData("absent-proof")]
    public void RehashedInvalidHistoryOrTamperedRetainedEvidenceIsRejected(string fault)
    {
        var sim = Active();
        Decide(sim, Agent, ObserveStores);
        Decide(sim, Defender, Sweep);
        Pact.Submit(sim, Order(sim, Agent, Send));
        var original = Save(sim);
        store.SaveAtomic(FileName, original);
        File.Copy(FileName, FileName + ".1");
        var root = JsonSerializer.SerializeToNode(original, CanonicalJson.Options)!;
        var snapshot = root["snapshot"]!;
        var entries = snapshot["espionage"]!["operations"]!.AsArray();
        var note = entries[2]!["mission"]!["pending"]!;
        switch (fault)
        {
            case "priority": entries[2]!["decision"]!["priority"] = -7; break;
            case "wrong-agent": entries[2]!["decision"]!["actorId"]!["value"] = Handler.Value; break;
            case "reordered": (entries[0], entries[1]) = (entries[1]!.DeepClone(), entries[0]!.DeepClone()); break;
            case "missing-consent": entries.RemoveAt(1); break;
            case "extra-report": entries.Add(entries[2]!.DeepClone()); break;
            case "loyalty": entries[1]!["decision"]!["evidence"]!["loyalty"] = 99; break;
            case "suspicion": entries[2]!["mission"]!["suspicion"] = 0; break;
            case "confidence": note["confidence"] = 101; break;
            case "report-source": note["reportId"]!["value"] = "report:test/altered"; break;
            case "outcome": note["origin"] = (int)ReportOrigin.Fabricated; break;
            case "contact": entries[2]!["mission"]!["contactId"] = JsonSerializer.SerializeToNode(Contact, CanonicalJson.Options); break;
            case "watch": entries[3]!["watch"]!["until"]!["day"] = 27; break;
            case "pending": snapshot["pendingCommands"]![0]!["priority"] = 12; break;
            case "diagnostic": root["diagnosticEvents"]![2]!["payload"]!["mission"]!["loyalty"] = 1; break;
            case "affected": root["diagnosticEvents"]![2]!["affectedIds"] = new JsonArray(); break;
            case "before-order": root["diagnosticCommands"]![1]!["issuingActor"]!["value"] = Defender.Value; break;
            case "absent-proof": entries[2]!["decision"]!["evidence"] = null; break;
        }
        if (fault is not ("priority" or "pending" or "diagnostic" or "affected" or "before-order"))
        {
            root["diagnosticCommands"] = new JsonArray();
            root["diagnosticEvents"] = new JsonArray();
        }
        if (root["diagnosticCommands"]!.AsArray().Count == 0) snapshot["pendingCommands"] = new JsonArray();
        root["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Write(root);
        VerifyRecovery();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecordedDispatchCannotBecomeACancellation(bool retainOrder)
    {
        var sim = Active();
        Decide(sim, Agent, ObserveStores);
        Decide(sim, Agent, Send);
        var valid = Save(sim);
        var events = valid.DiagnosticEvents.ToArray();
        events[^1] = events[^1] with { Payload = new CommandCancelledEventPayload("cancelled", "forged") };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, valid with
        {
            DiagnosticCommands = retainOrder ? valid.DiagnosticCommands : [],
            DiagnosticEvents = events,
        }));
    }

    [Theory]
    [InlineData(AcceptDouble)]
    [InlineData(Expose)]
    public void RehashedPendingAnswersRequireAnActualApproach(SpyAction action)
    {
        var sim = Active();
        var impossible = Order(sim, Defender, action);
        var before = Save(sim);
        var snapshot = before.Snapshot with { PendingCommands = [impossible] };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, before with
        {
            Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value,
            DiagnosticEvents = [], DiagnosticCommands = [],
        }));
    }

    [Theory]
    [InlineData("missing-registration")]
    [InlineData("missing-operations")]
    [InlineData("missing-state")]
    [InlineData("missing-zero")]
    [InlineData("missing-null")]
    public void CurrentSchemaRequiresEvenEmptyOrDefaultSpyFields(string fault)
    {
        var original = Save(Active());
        store.SaveAtomic(FileName, original);
        File.Copy(FileName, FileName + ".1");
        var data = JsonSerializer.SerializeToNode(original, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!;
        var spy = snapshot["espionage"]!;
        var versions = snapshot["systemVersions"]!.AsArray();
        switch (fault)
        {
            case "missing-registration":
                versions.Remove(versions.Single(v => v!["systemId"]!.GetValue<string>() == EspionageSystem.SystemId));
                break;
            case "missing-operations": spy.AsObject().Remove("operations"); break;
            case "missing-state": snapshot.AsObject().Remove("espionage"); break;
            case "missing-zero": spy["operations"]![0]!["mission"]!.AsObject().Remove("suspicion"); break;
            case "missing-null": spy["operations"]![0]!["mission"]!.AsObject().Remove("delivered"); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Fact]
    public void LaterDismissalCannotValidateAnAlreadyClosedMissionThatUsedExpiredCover()
    {
        var sim = Pact.Create();
        Service(sim, Defender, PoliticalServiceAction.Offer);
        Service(sim, Agent, PoliticalServiceAction.Accept);
        Decide(sim, Handler, Recruit, Assignment(SpyCover.Clerk));
        Decide(sim, Agent, Accept);
        Decide(sim, Handler, Recall);
        Service(sim, Defender, PoliticalServiceAction.Dismiss);
        var valid = Save(sim);
        store.SaveAtomic(FileName, valid);
        Assert.Equal(SpyStatus.Recalled, store.Load(FileName).Snapshot.Espionage.Operations[^1].Mission!.Status);
        var entries = valid.Snapshot.Espionage.Operations.ToArray();
        var latest = entries[^1];
        var dismissal = sim.World.Politics.GetService(Agent, Pact.B)!;
        entries[^1] = latest with { Decision = latest.Decision with { Date = dismissal.ChangedOn.AddDays(1) } };
        var snapshot = valid.Snapshot with { Espionage = new(1, entries) };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, valid with
        {
            Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value,
            DiagnosticCommands = [], DiagnosticEvents = [],
        }));
        Assert.Equal(valid.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void AStaleDelayedOrderRestoresWithoutReusingTheEarlierObservation()
    {
        var sim = Active();
        var later = Order(sim, Agent, ObserveStores) with
        {
            CommandId = new("command:test/later"), IssuedDate = sim.World.Calendar.Date.AddDays(4),
        };
        Pact.Submit(sim, later);
        Decide(sim, Agent, ObserveStores);
        store.SaveAtomic(FileName, Save(sim));
        var restored = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(restored.ResolveTurn()).Payload);
        Assert.Equal(2, Mission(restored).HandlerRevision);
        Assert.Equal(Mission(sim).Pending, Mission(restored).Pending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExposureOrDisruptionPersistsAfterDiagnosticEviction(bool denounced)
    {
        var sim = Active();
        Decide(sim, Agent, Invite, contact: Contact);
        Decide(sim, Contact, denounced ? Denounce : Join);
        if (!denounced) Decide(sim, Agent, DisruptSupply);
        var actor = sim.World.Entities.Single().Id;
        for (int i = 0; i < 260; i++)
            Pact.Submit(sim, CampaignCommand.Create(new($"command:test/age/{i}"), actor, sim.World.Calendar.Date,
                new AdjustResourcesCommandPayload(actor, 0, 1, 0)));
        sim.ResolveTurn();
        var input = Save(sim);
        Assert.Equal(256, input.DiagnosticEvents.Count);
        Assert.DoesNotContain(input.DiagnosticEvents, e => e.Payload is EspionageResolvedEventPayload);
        store.SaveAtomic(FileName, input);
        var restored = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.Equal(Mission(sim), Mission(restored));
        Assert.Equal(denounced ? 1 : 0, restored.World.Espionage.GetExposureCount(Pact.A, Pact.B));
        if (!denounced)
        {
            var m = Mission(restored);
            Assert.True(restored.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, m.DisruptedOn!.Value));
            Assert.False(restored.World.Espionage.IsSupplyBlocked(Pact.B, Map.C, m.BlockedUntil!.Value));
        }
    }
}
