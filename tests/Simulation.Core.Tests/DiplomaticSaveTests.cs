using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.DiplomaticDecisionTests;
using static Simulation.Core.DiplomaticAction;

namespace Simulation.Core.Tests;

public sealed class DiplomaticSaveTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("diplomacy-");
    private readonly SaveStore store = new();
    private string PathName => Path.Combine(directory.FullName, "pact.gz");
    private static byte[] Previous() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-33-sp05d-history-backed.json"));
    public void Dispose() => directory.Delete(true);

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private void Write(JsonNode node)
    {
        using var file = File.Create(PathName);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, node);
    }

    [Fact]
    public void ExactSchema33KeepsTheDeliveredEdictAndPendingAcceptanceWithoutInventingAnAlliance()
    {
        byte[] bytes = Previous();
        Assert.Equal(32_739, bytes.Length);
        Assert.Equal("70435771ba31d0c7d8f5aabca5a7ef2658a1617ffab7159630062c1fee5684bf",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var old = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(33, old.SchemaVersion);
        Assert.Equal("sp05d@dbe31009fa337ddd8a4efc8a8d27284159e4fb4d", old.GameVersion);
        Assert.Equal("c500209cbc3f0f1c265bbc68e56148105806600eda4bf7109a783a5605899542", old.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddDiplomacy(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 34;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 34).Value;
        var schema34 = new SaveMigrationV33ToV34().Migrate((JsonObject)input.DeepClone());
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
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(old.Snapshot with
        {
            Diplomacy = Create().World.Diplomacy.CaptureSnapshot(),
        }));
        Write(input);
        var original = File.ReadAllBytes(PathName);
        var loaded = store.Load(PathName);
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 33).Value);
        Assert.Empty(loaded.Snapshot.Diplomacy.Funds);
        Assert.Empty(loaded.Snapshot.Diplomacy.Ledger);
        Assert.Equal(3, loaded.DiagnosticEvents.Count);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(EdictStatus.Delivered, sim.World.Imperial.Institution!.Pending!.Status);
        Assert.IsType<ImperialResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.NotNull(sim.World.Imperial.GetClaim(GeographyFixture.C));
        Assert.Equal(original, File.ReadAllBytes(PathName));
        Assert.Equal(bytes, Previous());
    }

    [Theory]
    [InlineData("missing-imperial")]
    [InlineData("early-registration")]
    [InlineData("state")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("phase")]
    [InlineData("checksum")]
    [InlineData("treatyId")]
    [InlineData("coalitionId")]
    [InlineData("survivesSuccession")]
    [InlineData("handoffs")]
    public void EarlyVocabularyOrCorruptionFailsBeforeMigrationAndRecoversWithoutRewriting(string change)
    {
        var old = JsonNode.Parse(Previous())!.AsObject();
        Write(old);
        File.Copy(PathName, PathName + ".1");
        var snapshot = old["snapshot"]!;
        switch (change)
        {
            case "missing-imperial": snapshot.AsObject().Remove("imperial"); break;
            case "early-registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = DiplomaticSystem.SystemId, ["version"] = 1 }); break;
            case "state": snapshot["diplomacy"] = null; break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = DiplomaticSystem.CommandType; break;
            case "event": old["diagnosticEvents"]![0]!["payload"]!["$type"] = DiplomaticSystem.EventType; break;
            case "phase": snapshot["lastEventPhase"] = (int)ResolutionPhase.DiplomaticReview; break;
            case "checksum": old["checksum"] = new string('f', 64); break;
            default: old["unexpected"] = new JsonObject { [change] = null }; break;
        }
        var copy = old.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(old));
        Assert.True(JsonNode.DeepEquals(copy, old));
        Write(old);
        Recovery();
    }

    private void Recovery()
    {
        var primary = File.ReadAllBytes(PathName);
        var backup = File.ReadAllBytes(PathName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(PathName));
        var recovered = store.LoadWithRecovery(PathName);
        Assert.Equal(PathName + ".1", recovered.SourcePath);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(primary, File.ReadAllBytes(PathName));
        Assert.Equal(backup, File.ReadAllBytes(PathName + ".1"));
    }

    [Fact]
    public void CanonicalTermsAndFundsSurviveTierChangesPendingOrdersAndCompressedReplay()
    {
        var sim = League();
        Submit(sim, Order(sim, B, Pay, clause: Pledge));
        var world = sim.World;
        var actor = world.Entities.Single();
        Submit(sim, CampaignCommand.Create(new("command:test/tier"), actor.Id, world.Calendar.Date,
            new ChangeSimulationTierCommandPayload(actor.Id, SimulationTier.Aggregate)));
        var envelope = Save(sim);
        var snapshot = envelope.Snapshot;
        var terms = Pact();
        var draft = snapshot.Diplomacy.Ledger[0];
        var request = draft.Request with
        {
            Terms = new(1, terms.Parties.Reverse().ToArray(), terms.Clauses.Reverse().ToArray(), terms.Coalition),
        };
        var reordered = snapshot with
        {
            PendingCommands = snapshot.PendingCommands.Reverse().ToArray(),
            Diplomacy = snapshot.Diplomacy with
            {
                Funds = snapshot.Diplomacy.Funds.Reverse().ToArray(),
                Ledger = [draft with { Request = request }, .. snapshot.Diplomacy.Ledger.Skip(1)],
            },
        };
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(reordered));
        store.SaveAtomic(PathName, envelope with { Snapshot = reordered });
        var loaded = store.Load(PathName);
        var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        foreach (var branch in new[] { sim, replay })
        {
            Assert.Equal(2, branch.ResolveTurn().Count);
            Assert.Equal(SimulationTier.Aggregate, branch.World.Entities.Single().Tier);
            Assert.Equal(40, Accord(branch).CoalitionFund);
            Act(branch, C, Pay, clause: Aid);
        }
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
    }

    [Fact]
    public void ReplayedDecisionMustMatchSourcePartiesPaymentAndEventOrderBeforeAnyDebit()
    {
        var sim = League();
        var initial = sim.World.CaptureSnapshot();
        Submit(sim, Order(sim, C, Pay, clause: Aid));
        var item = Assert.Single(sim.ResolveTurn());
        var data = Assert.IsType<DiplomaticResolvedEventPayload>(item.Payload);
        var replay = WorldState.Restore(initial);
        CampaignEvent[] invalid = [
            item with { CausalId = new("command:test/forged") },
            item with { Priority = 42 }, item with { Phase = ResolutionPhase.DiplomaticReview },
            item with { AffectedIds = [A] }, item with { Payload = data with { CoalitionFund = 800 } },
            item with { Payload = data with { Decision = data.Decision with { ActorId = Leader(A) } } },
            item with { Payload = data with { BreachedClauses = [Pledge.ClauseId] } },
        ];
        foreach (var change in invalid)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(change));
            Assert.Equal(SimulationChecksum.Compute(initial), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(item);
        Assert.Equal(10, replay.Diplomacy.GetAgreement(Id)!.CoalitionFund);
        Assert.Equal(70, replay.Diplomacy.GetBalance(C));
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
        Assert.Equal(70, replay.Diplomacy.GetBalance(C));
    }

    [Theory]
    [InlineData("order")]
    [InlineData("actor")]
    [InlineData("debt")]
    [InlineData("balance")]
    [InlineData("fund-duplicate")]
    [InlineData("duplicate-payment")]
    [InlineData("missing-party")]
    [InlineData("decision")]
    [InlineData("diagnostic")]
    [InlineData("pending")]
    public void ForgedLedgerOrMismatchedDiagnosticRejectedEvenWithRecomputedChecksum(string fault)
    {
        var sim = League();
        Act(sim, C, Pay, clause: Aid);
        Submit(sim, Order(sim, B, Pay, clause: Pledge));
        var valid = Save(sim);
        store.SaveAtomic(PathName, valid);
        File.Copy(PathName, PathName + ".1");
        var node = JsonSerializer.SerializeToNode(valid, CanonicalJson.Options)!;
        var snapshot = node["snapshot"]!;
        var ledger = snapshot["diplomacy"]!["ledger"]!.AsArray();
        var funds = snapshot["diplomacy"]!["funds"]!.AsArray();
        switch (fault)
        {
            case "order": (ledger[2], ledger[1]) = (ledger[1]!.DeepClone(), ledger[2]!.DeepClone()); break;
            case "actor": ledger[3]!["actorId"]!["value"] = Leader(A).Value; break;
            case "debt": ledger[3]!["request"]!["clauseId"]!["value"] = Pledge.ClauseId.Value; break;
            case "balance": foreach (var f in funds) f!["initialAmount"] = 0; break;
            case "fund-duplicate": funds.Add(funds[0]!.DeepClone()); break;
            case "duplicate-payment": ledger.Add(ledger[3]!.DeepClone()); break;
            case "missing-party": ledger[0]!["request"]!["terms"]!["parties"]!.AsArray().RemoveAt(0); break;
            case "decision": node["diagnosticEvents"]![3]!["payload"]!["coalitionFund"] = 11; break;
            case "diagnostic": node["diagnosticCommands"]![3]!["priority"] = 4; break;
            case "pending": snapshot["pendingCommands"]![0]!["priority"] = 5; break;
        }
        if (fault is not ("decision" or "diagnostic" or "pending"))
        {
            node["diagnosticCommands"] = new JsonArray();
            node["diagnosticEvents"] = new JsonArray();
        }
        node["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Write(node);
        Recovery();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecordedPaymentCannotBecomeACancellationInRecentEvents(bool retainOrder)
    {
        var sim = League();
        Act(sim, C, Pay, clause: Aid);
        var valid = Save(sim);
        var events = valid.DiagnosticEvents.ToArray();
        events[^1] = events[^1] with { Payload = new CommandCancelledEventPayload("cancelled", "forged") };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(PathName, valid with
        {
            DiagnosticCommands = retainOrder ? valid.DiagnosticCommands : [],
            DiagnosticEvents = events,
        }));
    }

    [Fact]
    public void AClosedPaymentRemainsInTheLedgerAfterTheDiagnosticWindowRollsOver()
    {
        var sim = League();
        Act(sim, C, Pay, clause: Aid);
        Act(sim, B, Pay, clause: Pledge);
        Act(sim, C, Withdraw);
        Act(sim, B, Withdraw);
        var actor = sim.World.Entities.Single().Id;
        for (int i = 0; i < 260; i++)
            Submit(sim, CampaignCommand.Create(new($"command:test/padding/{i}"), actor, sim.World.Calendar.Date,
                new AdjustResourcesCommandPayload(actor, 0, 1, 0)));
        sim.ResolveTurn();
        var saved = Save(sim);
        Assert.Equal(256, saved.DiagnosticEvents.Count);
        Assert.DoesNotContain(saved.DiagnosticEvents, e => e.Payload is DiplomaticResolvedEventPayload);
        store.SaveAtomic(PathName, saved);
        var branch = new CampaignSimulation(WorldState.Restore(store.Load(PathName).Snapshot));
        Assert.Equal(TreatyStatus.Dissolved, Accord(branch).Status);
        Assert.Equal(50, Accord(branch).CoalitionFund);
        Assert.Equal(10, branch.World.Diplomacy.GetBalance(B));
        Assert.False(branch.Submit(Order(branch, B, Pay, clause: Pledge)).IsValid);
    }

    [Fact]
    public void AStaleFuturePaymentRestoresButCancelsAfterAnEarlierDecision()
    {
        var sim = League();
        var future = Order(sim, B, Pay, clause: Pledge) with { IssuedDate = sim.World.Calendar.Date.AddDays(4) };
        Submit(sim, future);
        Act(sim, C, Pay, clause: Aid);
        store.SaveAtomic(PathName, Save(sim));
        var restored = new CampaignSimulation(WorldState.Restore(store.Load(PathName).Snapshot));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(restored.ResolveTurn()).Payload);
        Assert.Equal(10, Accord(restored).CoalitionFund);
        Assert.Equal(50, restored.World.Diplomacy.GetBalance(B));
    }
}
