using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.WarDecisionTests;
using Act = Simulation.Core.WarAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;

namespace Simulation.Core.Tests;

public sealed class WarSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("campaign-war-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "campaign.gz");
    public void Dispose() => folder.Delete(true);

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-36-sp05g-history-backed.json"));

    private CampaignSimulation Reopen(CampaignSimulation sim)
    {
        var original = Save(sim);
        store.SaveAtomic(FileName, original);
        var loaded = store.Load(FileName);
        Assert.Equal(original.Checksum, loaded.Checksum);
        var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(original.Checksum, Save(replay).Checksum);
        return replay;
    }

    private void Write(JsonNode data)
    {
        using var file = File.Create(FileName);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, data);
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
    public void Schema36KeepsTheSuccessfulRevoltAndPendingRecognitionWithoutInventingAWar()
    {
        var bytes = Legacy();
        Assert.Equal(71_196, bytes.Length);
        Assert.Equal("437a724aa2ce45d41138bd8f231de693c8228ab3c6dd9cfe7616d8a8fca8fca6",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var before = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(36, before.SchemaVersion);
        Assert.Equal("sp05g@1f2c70cee9f91035ae301705187a6f692eed75d8", before.GameVersion);
        Assert.Equal("1d365d02e6cd689b10482f07183cfcbd3d715060f5b85a2067a0203c4a7d558d", before.Checksum);
        var expected = input.DeepClone().AsObject();
        var current = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddWar(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 37;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 37).Value;
        var schema37 = new SaveMigrationV36ToV37().Migrate((JsonObject)input.DeepClone());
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
        expected["checksum"] = SimulationChecksum.Compute(expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Assert.True(JsonNode.DeepEquals(expected, current));
        Assert.Empty(WorldState.Restore(before.Snapshot).Wars.GetWarIds());
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(before.Snapshot with
        {
            Wars = Mobilized().World.Wars.CaptureSnapshot(),
        }));
        Write(input);
        var original = File.ReadAllBytes(FileName);
        var loaded = store.Load(FileName);
        Assert.Equal(before.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 36).Value);
        Assert.Empty(loaded.Snapshot.Wars.Decisions);
        Assert.Empty(loaded.Snapshot.Wars.SeatChanges);
        Assert.Equal(13, loaded.DiagnosticEvents.Count);
        var rebellion = loaded.Snapshot.Crises.Decisions[^1].Result;
        Assert.Equal(CrisisStatus.Revolt, rebellion.Status);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        var change = Assert.IsType<CrisisResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(CrisisStatus.Independent, change.Result.Status);
        Assert.Equal(change.Result.Network.OrganizerId, sim.World.Wars.GetExecutive(change.Result.NewControllerId!.Value));
        Assert.Empty(sim.ResolveTurn());
        Assert.Empty(sim.World.Wars.GetWarIds());
        Assert.Equal(original, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("registration")]
    [InlineData("state")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("phase")]
    [InlineData("checksum")]
    [InlineData("crisis-evidence")]
    [InlineData("warId")]
    [InlineData("battleId")]
    [InlineData("peaceSignerId")]
    [InlineData("truceUntil")]
    [InlineData("strengthCommitted")]
    public void Schema36RejectsFutureVocabularyAndInvalidCrisisHistory(string fault)
    {
        var prior = JsonNode.Parse(Legacy())!.AsObject();
        Write(prior);
        File.Copy(FileName, FileName + ".1");
        var snapshot = prior["snapshot"]!;
        switch (fault)
        {
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = WarSystem.SystemId, ["version"] = 1 }); break;
            case "state": snapshot["wars"] = null; break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = WarSystem.CommandType; break;
            case "event": prior["diagnosticEvents"]![0]!["payload"]!["$type"] = WarSystem.EventType; break;
            case "phase": snapshot["lastEventPhase"] = (int)ResolutionPhase.WarReview; break;
            case "checksum": prior["checksum"] = new string('0', 64); break;
            case "crisis-evidence": snapshot["crises"]!["decisions"]![0]!["result"]!["network"] = null; break;
            default: prior["future"] = new JsonObject { [fault] = null }; break;
        }
        var copy = prior.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(prior));
        Assert.True(JsonNode.DeepEquals(copy, prior));
        Write(prior);
        VerifyRecovery();
    }

    private static CampaignSimulation Occupied()
    {
        var sim = Engaged();
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        Decide(sim, A, Act.Resolve);
        return sim;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PendingResolutionAcrossTiersReplaysWithRealDefectionOrWithdrawal(bool defect)
    {
        var sim = defect ? WarIntegrationTests.Turncoat() : Engaged(withAlly: true);
        if (!defect) Decide(sim, C, Act.Withdraw);
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        Submit(sim, Order(sim, A, Act.Resolve));
        var actor = sim.World.Entities.Single().Id;
        Submit(sim, CampaignCommand.Create(new("command:war/tier"), actor, sim.World.Calendar.Date,
            new ChangeSimulationTierCommandPayload(actor, SimulationTier.Aggregate)));
        var snapshot = sim.World.CaptureSnapshot();
        Assert.Equal(SimulationChecksum.Compute(snapshot),
            SimulationChecksum.Compute(snapshot with { PendingCommands = snapshot.PendingCommands.Reverse().ToArray() }));
        var restored = Reopen(sim);
        foreach (var branch in new[] { sim, restored })
        {
            Assert.Equal(2, branch.ResolveTurn().Count);
            var result = Current(branch).Result!;
            Assert.Equal(defect ? WarSide.Defense : WarSide.Attack, result.Winner);
            Assert.Equal(defect ? FieldDisposition.Defected : FieldDisposition.Withdrew,
                result.Performance.Single(p => p.FactionId == C).Disposition);
            Assert.Equal(SimulationTier.Aggregate, branch.World.Entities.Single().Tier);
            Assert.False(branch.Submit(Order(branch, B, Act.Resolve)).IsValid);
        }
        Assert.Equal(Save(sim).Checksum, Save(restored).Checksum);
        Assert.Equal(Save(sim).Checksum, Save(Reopen(restored)).Checksum);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASubsequentReleaseOrCaptorDeathDoesNotEraseTheBattle(bool death)
    {
        var sim = Occupied();
        var original = Current(sim).Result!.Capture!;
        Assert.True(sim.World.Characters.TryGetCharacterProfile(CommanderB, out var prisoner));
        ICharacterConditionAction action = death
            ? new ResolveCharacterDeathAction(CommanderA, CharacterConditionState.Default)
            : new ReleaseCharacterCustodyAction(CommanderB, prisoner.Condition);
        Submit(sim, CampaignCommand.Create(new("command:war/release"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(action)));
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var restored = Reopen(sim);
        Assert.True(restored.World.Characters.TryGetCharacterProfile(CommanderB, out var freed));
        Assert.Equal(CharacterCustodyStatus.Free, freed.Condition.CustodyStatus);
        Assert.Equal(original, Current(restored).Result!.Capture);
        Assert.Single(restored.World.Wars.CaptureSnapshot().Releases!);
    }

    [Fact]
    public void ReplayingAnAlteredResultCannotCaptureAnOfficerOrTransferASeat()
    {
        var sim = Engaged();
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        var before = sim.World.CaptureSnapshot();
        Submit(sim, Order(sim, A, Act.Resolve));
        var item = Assert.Single(sim.ResolveTurn());
        var payload = Assert.IsType<WarResolvedEventPayload>(item.Payload);
        var winner = payload.Result.Result!;
        var replay = WorldState.Restore(before);
        CampaignEvent[] altered =
        [
            item with { AffectedIds = [] }, item with { CausalId = new("command:war/forged") },
            item with { Phase = ResolutionPhase.BackgroundCommit }, item with { Priority = -1 },
            item with { Payload = payload with { Transfer = payload.Transfer! with { ControllerId = C } } },
            item with { Payload = payload with { Result = payload.Result with { Result = winner with { Capture = null } } } },
            item with { Payload = payload with { Result = payload.Result with { Result = winner with { Winner = WarSide.Defense } } } },
        ];
        foreach (var fake in altered)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(fake));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(item);
        Assert.Equal(A, replay.Geography.ControllerAt(Objective));
        Assert.True(replay.Characters.TryGetCharacterProfile(CommanderB, out var prisoner));
        Assert.Equal(CommanderA, prisoner.Condition.CustodianId);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
    }

    [Theory]
    [InlineData("supply")]
    [InlineData("access")]
    [InlineData("attacker")]
    [InlineData("capture")]
    [InlineData("custody")]
    [InlineData("erased-relationship")]
    [InlineData("acceptance")]
    [InlineData("occupation")]
    [InlineData("memory")]
    [InlineData("allegiance")]
    [InlineData("strength")]
    [InlineData("site")]
    [InlineData("role")]
    [InlineData("path")]
    [InlineData("order")]
    [InlineData("omitted")]
    [InlineData("duplicate")]
    [InlineData("result")]
    [InlineData("affected")]
    [InlineData("priority")]
    [InlineData("cancellation")]
    public void RehashedOutcomesAndAlteredDiagnosticsAreRejectedWithoutLosingTheBackup(string fault)
    {
        var sim = Occupied();
        var valid = Save(sim);
        store.SaveAtomic(FileName, valid);
        File.Copy(FileName, FileName + ".1");
        var root = JsonSerializer.SerializeToNode(valid, CanonicalJson.Options)!;
        var snapshot = root["snapshot"]!;
        var entries = snapshot["wars"]!["decisions"]!.AsArray();
        var last = entries[^1]!;
        var seat = snapshot["geography"]!["locations"]!.AsArray()
            .Single(l => l!["stopId"]!["value"]!.GetValue<string>() == Objective.Value)!;
        var person = snapshot["characters"]!["characterStates"]!.AsArray()
            .Single(c => c!["characterId"]!["value"]!.GetValue<string>() == CommanderB.Value)!;
        switch (fault)
        {
            case "supply": entries[1]!["decision"]!["evidence"]!["forces"]![0]!["supply"] = 1; break;
            case "access": entries[1]!["decision"]!["evidence"]!["forces"]![0]!["commanderCondition"]!["custodianId"] =
                JsonSerializer.SerializeToNode(CommanderB, CanonicalJson.Options); break;
            case "attacker": entries[0]!["decision"]!["actorId"]!["value"] = RulerC.Value; break;
            case "capture": last["result"]!["result"]!["capture"]!["captorId"]!["value"] = CommanderC.Value; break;
            case "erased-relationship":
                snapshot["relationships"] = JsonSerializer.SerializeToNode(RelationshipWorldSnapshot.Empty, CanonicalJson.Options);
                break;
            case "custody": person["condition"] = JsonSerializer.SerializeToNode(CharacterConditionState.Default, CanonicalJson.Options); break;
            case "acceptance": entries[0]!["decision"]!["evidence"]!["acceptance"] = 900; break;
            case "occupation": seat["occupied"] = false; break;
            case "memory": last["result"]!["result"]!["performance"]![0]!["prestigeChange"] = 100; break;
            case "allegiance": last["decision"]!["evidence"]!["forces"]![0]!["factionId"]!["value"] = C.Value; break;
            case "strength": last["decision"]!["evidence"]!["forces"]![0]!["strength"] = 99; break;
            case "site": seat["controllerId"]!["value"] = B.Value; break;
            case "role": last["result"]!["parties"]![0]!["role"] = (int)WarRole.Declined; break;
            case "path": entries[3]!["result"]!["setup"]!["contingents"]![0]!["approachRoutes"] = new JsonArray(); break;
            case "order": (entries[1], entries[2]) = (entries[2]!.DeepClone(), entries[1]!.DeepClone()); break;
            case "omitted": entries.RemoveAt(1); break;
            case "duplicate": entries.Add(last.DeepClone()); break;
            case "result": root["diagnosticEvents"]!.AsArray()[^1]!["payload"]!["transfer"] = null; break;
            case "affected": root["diagnosticEvents"]!.AsArray()[^1]!["affectedIds"] = new JsonArray(); break;
            case "priority": root["diagnosticCommands"]!.AsArray()[^1]!["priority"] = 27; break;
            case "cancellation": root["diagnosticEvents"]!.AsArray()[^1]!["payload"] =
                JsonSerializer.SerializeToNode<ICampaignEventPayload>(new CommandCancelledEventPayload("cancelled", "forged"), CanonicalJson.Options); break;
        }
        if (fault is not ("result" or "affected" or "priority" or "cancellation"))
        {
            root["diagnosticCommands"] = new JsonArray();
            root["diagnosticEvents"] = new JsonArray();
        }
        root["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Write(root);
        VerifyRecovery();
    }

    [Fact]
    public void AClaimAtAnotherStopCannotJustifyWarEvenWithRewrittenDeclarationAndChecksum()
    {
        var sim = Initial();
        Declare(sim, WarGround.TerritorialClaim);
        var original = Save(sim);
        var map = original.Snapshot.Geography;
        var fake = original.Snapshot with { Geography = map with
        {
            Locations = map.Locations.Select(s => s.StopId == Objective ? s with { Claims = [] } : s).ToArray(),
        }};
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, original with
        {
            Snapshot = fake, DiagnosticEvents = [], DiagnosticCommands = [], Checksum = SimulationChecksum.Compute(fake).Value,
        }));
    }

    [Theory]
    [InlineData("missing-state")]
    [InlineData("missing-history")]
    [InlineData("missing-registration")]
    [InlineData("duplicate-registration")]
    [InlineData("missing-force")]
    [InlineData("priority")]
    [InlineData("actor")]
    [InlineData("future-revision")]
    public void AnIncompleteWorldOrAlteredQueuedResultCannotBeLoaded(string fault)
    {
        var sim = Engaged();
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        Submit(sim, Order(sim, A, Act.Resolve));
        var valid = Save(sim);
        store.SaveAtomic(FileName, valid);
        File.Copy(FileName, FileName + ".1");
        var root = JsonSerializer.SerializeToNode(valid, CanonicalJson.Options)!;
        var snapshot = root["snapshot"]!;
        var versions = snapshot["systemVersions"]!.AsArray();
        var system = versions.Single(v => v!["systemId"]!.GetValue<string>() == WarSystem.SystemId)!;
        var pending = snapshot["pendingCommands"]![0]!;
        switch (fault)
        {
            case "missing-state": snapshot.AsObject().Remove("wars"); break;
            case "missing-history": snapshot["wars"]!.AsObject().Remove("decisions"); break;
            case "missing-registration": versions.Remove(system); break;
            case "duplicate-registration": versions.Add(system.DeepClone()); break;
            case "missing-force": snapshot["wars"]!["decisions"]![1]!["decision"]!["evidence"]!.AsObject().Remove("forces"); break;
            case "priority": pending["priority"] = -5; break;
            case "actor": pending["issuingActor"]!["value"] = CommanderB.Value; break;
            case "future-revision": pending["payload"]!["expectedRevision"] = 200; break;
        }
        if (fault is "priority" or "actor" or "future-revision")
            root["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Write(root);
        VerifyRecovery();
    }

    [Fact]
    public void PeaceAndOriginalClaimsSurviveALaterConquestAndBothDiagnosticWindows()
    {
        var sim = Initial();
        Declare(sim, WarGround.TerritorialClaim);
        CommitPrincipals(sim);
        Decide(sim, A, Act.BeginBattle);
        Decide(sim, A, Act.Fight);
        Decide(sim, B, Act.Fight);
        Decide(sim, A, Act.Resolve);
        Decide(sim, A, Act.ProposePeace, terms: PeaceTerms.KeepControl);
        Submit(sim, Order(sim, B, Act.AcceptPeace));
        var restored = Reopen(sim);
        Assert.Single(restored.ResolveTurn());
        var actor = restored.World.Entities.Single().Id;
        Submit(restored, CampaignCommand.Create(new("command:war/recapture"), actor, restored.World.Calendar.Date,
            new ChangeControlCommandPayload(Objective, C, null, 415, [], true)));
        restored.ResolveTurn();
        for (int i = 0; i < 260; i++)
            Submit(restored, CampaignCommand.Create(new($"command:war/padding/{i}"), actor, restored.World.Calendar.Date,
                new AdjustResourcesCommandPayload(actor, 0, 1, 0)));
        restored.ResolveTurn();
        var saved = Save(restored);
        Assert.Equal(256, saved.DiagnosticEvents.Count);
        Assert.DoesNotContain(saved.DiagnosticEvents, e => e.Payload is WarResolvedEventPayload);
        var final = Reopen(restored);
        Assert.Equal(C, final.World.Geography.ControllerAt(Objective));
        Assert.Equal(WarStatus.Settled, Current(final).Status);
        Assert.Equal(A, Current(final).Result!.ControllerId);
        Assert.True(final.World.Wars.GetPrestige(CommanderA) > 0);
        Assert.Equal(2, final.World.Wars.GetLegitimacy(A));
    }
}
