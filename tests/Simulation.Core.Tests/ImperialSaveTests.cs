using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.ImperialDecisionTests;
using Act = Simulation.Core.ImperialAction;
using Map = Simulation.Core.Tests.GeographyFixture;

namespace Simulation.Core.Tests;

public sealed class ImperialSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("imperial-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "edict.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-32-sp05c-history-backed.json"));

    private static void Write(string path, JsonNode node)
    {
        using var output = File.Create(path);
        using var stream = new GZipStream(output, CompressionLevel.Fastest);
        JsonSerializer.Serialize(stream, node);
    }

    private void AssertRecovery()
    {
        var primary = File.ReadAllBytes(FileName);
        var backup = File.ReadAllBytes(FileName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(FileName));
        var recovered = store.LoadWithRecovery(FileName);
        Assert.Equal(FileName + ".1", recovered.SourcePath);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(primary, File.ReadAllBytes(FileName));
        Assert.Equal(backup, File.ReadAllBytes(FileName + ".1"));
    }

    [Fact]
    public void PriorCourtRetainsBothOfficersAndPendingRulingWithoutAnInventedEmperor()
    {
        byte[] bytes = Legacy();
        Assert.Equal(45_630, bytes.Length);
        Assert.Equal("0b38bf1d7bdd753547860fbce64dea11e56cc3faeb75d7f27a6b03405726d7f2",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var source = JsonNode.Parse(bytes)!.AsObject();
        var old = source.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(32, old.SchemaVersion);
        Assert.Equal("sp05c@c754013f2fc21e616f1d51a71639eb5e436d1bb1", old.GameVersion);
        Assert.Equal("3f761c61e1ca0f08e5f78769c9071cc953754c37d9e0e4a266106ec54a2d6d26", old.Checksum);
        Assert.Null(WorldState.Restore(old.Snapshot).Imperial.Institution);
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(old.Snapshot with
        {
            Imperial = Create().World.Imperial.CaptureSnapshot(),
        }));

        var current = new SaveSchemaRegistry().MigrateToCurrent(source);
        var expected = JsonNode.Parse(bytes)!.AsObject();
        Assert.True(JsonNode.DeepEquals(expected, source));
        expected["schemaVersion"] = 33;
        PoliticalSaveAssertions.AddImperial(expected["snapshot"]!.AsObject());
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 33).Value;
        var schema33 = new SaveMigrationV32ToV33().Migrate((JsonObject)source.DeepClone());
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
        Assert.True(JsonNode.DeepEquals(expected, current));
        Write(FileName, source);
        var original = File.ReadAllBytes(FileName);
        var saved = store.Load(FileName);
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 32).Value);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Null(sim.World.Imperial.Institution);
        var court = Assert.Single(saved.Snapshot.Courts.Courts);
        Assert.NotNull(court.First);
        Assert.NotNull(court.Second);
        Assert.Equal(20, court.Ruling!.ReserveFloor);
        Assert.Equal(40, sim.World.SubfactionGovernance.GetReserve(court.Definition.FactionId));
        Assert.IsType<CourtDecidedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(30, sim.World.Courts.GetReserveFloor(court.Definition.FactionId));
        Assert.Equal(original, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("null-definition")]
    [InlineData("missing-courts")]
    [InlineData("early-state")]
    [InlineData("early-version")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("label")]
    [InlineData("instrumentId")]
    [InlineData("trustAtIssue")]
    [InlineData("witnessOfficeId")]
    [InlineData("issueRevision")]
    [InlineData("sealGeneration")]
    [InlineData("phase")]
    [InlineData("checksum")]
    public void Schema32RejectsImperialVocabularyAndDamagedCourtBeforeMigration(string change)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(FileName + ".1", data);
        var snapshot = data["snapshot"]!;
        switch (change)
        {
            case "null-definition": snapshot["courts"]!["courts"]![0]!["definition"] = null; break;
            case "missing-courts": snapshot.AsObject().Remove("courts"); break;
            case "early-state": snapshot["imperial"] = null; break;
            case "early-version": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = ImperialSystem.SystemId, ["version"] = 1 }); break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = ImperialSystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["payload"]!["$type"] = ImperialSystem.EventType; break;
            case "label": data["diagnosticCommands"]![0]!["commandType"] = ImperialSystem.CommandType; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "phase": snapshot["lastEventPhase"] = (int)ResolutionPhase.ImperialReview; break;
            default: data["unexpected"] = new JsonObject { [change] = null }; break;
        }
        var copy = data.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(data));
        Assert.True(JsonNode.DeepEquals(copy, data));
        Write(FileName, data);
        AssertRecovery();
    }

    [Fact]
    public void DeliveryAndAnswerSurviveCompressionAndTiersWithCanonicalGrantOrdering()
    {
        var sim = Delivered();
        Assert.True(sim.Submit(Order(sim, Recipient, Act.Comply)).IsValid);
        store.SaveAtomic(FileName, SaveEnvelope.Create("test", [], sim));
        var loaded = store.Load(FileName);
        Assert.Equal(46, loaded.SchemaVersion);
        var pending = Assert.Single(loaded.Snapshot.PendingCommands);
        Assert.Equal(ImperialSystem.CommandType, pending.CommandType);
        var replay = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        var events = sim.ResolveTurn();
        Assert.Equal(ImperialSystem.EventType, Assert.Single(events).EventType);
        Assert.Equal(JsonSerializer.Serialize(events, CanonicalJson.Options),
            JsonSerializer.Serialize(replay.ResolveTurn(), CanonicalJson.Options));
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
            SimulationChecksum.Compute(replay.World.CaptureSnapshot()));

        foreach (var id in new[] { Title, Office, Honor })
        {
            Decide(sim, Emperor, Act.Issue, id);
            Decide(sim, Witness, Act.Attest);
            Decide(sim, Courier, Act.Deliver);
            Decide(sim, Recipient, Act.Comply);
        }
        var save = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(FileName, save);
        var snapshot = store.Load(FileName).Snapshot;
        Assert.Equal(4, snapshot.Imperial.Grants.Count);
        var reversed = snapshot with
        {
            Imperial = snapshot.Imperial with
            {
                Grants = snapshot.Imperial.Grants.Reverse().ToArray(),
                Instruments = snapshot.Imperial.Instruments.Reverse().ToArray(),
            },
        };
        Assert.Equal(save.Checksum, SimulationChecksum.Compute(reversed).Value);
        EntityId actor = new("synthetic:test/imperial-tier");
        var tiered = new CampaignSimulation(WorldState.Restore(reversed with
        {
            Entities = [new SyntheticEntitySnapshot(actor, SimulationTier.Full, 1, 2, 3, [])],
        }));
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate, SimulationTier.Full })
        {
            Assert.True(tiered.Submit(CampaignCommand.Create(new($"command:test/imperial-tier-{(int)tier}"), actor,
                tiered.World.Calendar.Date, new ChangeSimulationTierCommandPayload(actor, tier))).IsValid);
            Assert.IsType<SimulationTierChangedEventPayload>(Assert.Single(tiered.ResolveTurn()).Payload);
            Assert.Equal(snapshot.Imperial.Grants, tiered.World.Imperial.GetActiveGrants());
            Assert.Equal(Recipient, tiered.World.Imperial.GetClaim(Map.C)!.AppointeeId);
        }
    }

    [Fact]
    public void ReservedReviewIdsCannotCollideWithUserOrdersAndAutomaticDisputeSurvivesReload()
    {
        var sim = Delivered();
        var pending = sim.World.Imperial.Institution!.Pending!;
        var order = Order(sim, Recipient, Act.Comply);
        var spoofed = order with { CommandId = ImperialSystem.AuditCommandId(order.IssuedDate, pending.DocumentId) };
        Assert.False(sim.Submit(spoofed).IsValid);
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(sim.World.CaptureSnapshot() with
        {
            PendingCommands = [spoofed],
        }));
        Assert.True(sim.Submit(order).IsValid);
        Assert.True(sim.Submit(CampaignCommand.Create(new("command:test/interrupt"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new IncapacitateCharacterAction(Witness, CharacterConditionState.Default)), priority: -10)).IsValid);
        var events = sim.ResolveTurn();
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.Equal(ResolutionPhase.Systems, events[2].Phase);
        var save = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(FileName, save);
        var restored = WorldState.Restore(store.Load(FileName).Snapshot);
        Assert.Equal(EdictDispute.WitnessUnavailable, restored.Imperial.Institution!.LastClosed!.Dispute);
        Assert.Empty(restored.Imperial.GetActiveGrants());
    }

    [Fact]
    public void RehashedForgedGrantsAreRejectedEvenWithNoDiagnostics()
    {
        var sim = Delivered();
        var original = Decide(sim, Recipient, Act.Comply).Result;
        var accepted = original.LastClosed!;
        var saved = SaveEnvelope.Create("test", [], sim) with { DiagnosticCommands = [], DiagnosticEvents = [] };
        store.SaveAtomic(FileName, saved);
        void Reject(ImperialInstitution institution, ImperialEdict grant)
        {
            var snapshot = saved.Snapshot with
            {
                Imperial = saved.Snapshot.Imperial with { Institution = institution, Grants = [grant] },
            };
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
            {
                Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value,
            }));
            Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
        }
        foreach (var changed in new[]
        {
            accepted with { WitnessTenureRevision = 3 },
            accepted with { WitnessTenureRevision = 4 },
            accepted with { WitnessAppointmentId = new("command:tampered/witness") },
            accepted with { PresentedSealId = new EntityId("seal:test/false") },
            accepted with { DeliveredOn = null },
            accepted with { CredibilityAtIssue = 0 },
        })
        {
            Reject(original with { LastClosed = changed, Credibility = Math.Min(3, changed.CredibilityAtIssue + 1) }, changed);
        }
        Reject(original with { Trust = 1 }, accepted);
        Reject(original with { Credibility = 1 }, accepted);
        Reject(original with { Revision = 5, LastCommandId = new EntityId("command:test/gap") }, accepted);

        Decide(sim, Emperor, Act.Issue, Title);
        Decide(sim, Witness, Act.Attest);
        var second = Decide(sim, Courier, Act.Deliver).Result;
        Reject(second with { Pending = second.Pending! with { InstrumentId = Appointment } }, accepted);
    }

    [Fact]
    public void DisputeCannotBeClearedByRehashingTheInstitutionWithoutRecovery()
    {
        var sim = Create();
        Decide(sim, Emperor, Act.Issue);
        var contested = Decide(sim, Emperor, Act.ContestSeal).Result;
        var save = SaveEnvelope.Create("test", [], sim) with { DiagnosticCommands = [], DiagnosticEvents = [] };
        store.SaveAtomic(FileName, save);
        var altered = save.Snapshot with
        {
            Imperial = save.Snapshot.Imperial with { Institution = contested with { SealContested = false } },
        };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, save with
        {
            Snapshot = altered, Checksum = SimulationChecksum.Compute(altered).Value,
        }));
        var restored = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.False(restored.World.Imperial.CanIssue(Emperor));
        Decide(restored, Emperor, Act.RecoverSeal);
        store.SaveAtomic(FileName, SaveEnvelope.Create("test", [], restored));
        Assert.True(WorldState.Restore(store.Load(FileName).Snapshot).Imperial.CanIssue(Emperor));
    }

    [Theory]
    [InlineData(ResolutionPhase.EndOfDay)]
    [InlineData(ResolutionPhase.BackgroundCommit)]
    public void LateSeatLossClosesTheEdictBeforeTheSeatCanBeRetaken(ResolutionPhase phase)
    {
        var snapshot = Delivered().World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Entities = [new SyntheticEntitySnapshot(Map.Actor, SimulationTier.Full, 1, 1, 1, [])],
        }));
        var last = sim.World.Calendar.CurrentTurnDays().Last();
        var old = sim.World.Imperial.Institution!.Pending!.DocumentId;
        var loss = CampaignCommand.Create(new("command:test/late-loss"), Map.Actor, last,
            new ChangeControlCommandPayload(Map.A, Map.FactionTwo, null, 0, [], true), phase, int.MaxValue);
        Assert.False(sim.Submit(loss with { Phase = ResolutionPhase.ImperialReview }).IsValid);
        Assert.True(sim.Submit(loss).IsValid);
        var audit = sim.ResolveTurn().Last();
        Assert.Equal(ResolutionPhase.ImperialReview, audit.Phase);
        Assert.Equal(last, audit.ResolutionDate);
        Assert.Equal(EdictDispute.SeatLost, sim.World.Imperial.Institution.LastClosed!.Dispute);
        store.SaveAtomic(FileName, SaveEnvelope.Create("test", [], sim));
        var replay = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.True(replay.Submit(CampaignCommand.Create(new("command:test/retake"), Map.Actor, replay.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, Map.FactionOne, null, 500, [], false))).IsValid);
        Assert.Single(replay.ResolveTurn());
        Assert.False(replay.Submit(Order(replay, Recipient, Act.Comply, document: old)).IsValid);
        Assert.Null(replay.World.Imperial.GetClaim(Map.C));
    }

    [Fact]
    public void SameDayLossRecaptureAndLossRetainTwoDistinctAutomaticReviews()
    {
        var snapshot = Delivered().World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Entities = [new SyntheticEntitySnapshot(Map.Actor, SimulationTier.Full, 1, 1, 1, [])],
        }));
        var date = sim.World.Calendar.Date;
        var edict = sim.World.Imperial.Institution!.Pending!;
        foreach (var phase in new[] { ResolutionPhase.Commands, ResolutionPhase.Systems, ResolutionPhase.EndOfDay })
        {
            var owner = phase == ResolutionPhase.Systems ? Map.FactionOne : Map.FactionTwo;
            Assert.True(sim.Submit(CampaignCommand.Create(new($"command:test/review-{(int)phase}"), Map.Actor, date,
                new ChangeControlCommandPayload(Map.A, owner, null, 0, [], true), phase, priority: -1)).IsValid);
        }
        var events = sim.ResolveTurn();
        var cancelled = Assert.Single(events, e => e.Payload is CommandCancelledEventPayload);
        var final = Assert.Single(events, e => e.Payload is ImperialResolvedEventPayload);
        Assert.Equal(ImperialSystem.AuditCommandId(date, edict.DocumentId), cancelled.CausalId);
        Assert.Equal(ImperialSystem.AuditCommandId(date, edict.DocumentId, ResolutionPhase.ImperialReview), final.CausalId);
        Assert.NotEqual(cancelled.EventId, final.EventId);
        var saved = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(FileName, saved);
        var reloaded = store.Load(FileName);
        Assert.Equal(saved.Checksum, reloaded.Checksum);
        Assert.Equal(EdictDispute.SeatLost, reloaded.Snapshot.Imperial.Institution!.LastClosed!.Dispute);
        Assert.Empty(reloaded.Snapshot.Imperial.Grants);
    }

    [Fact]
    public void DeadAppointeeLeavesAVacancyAndOnlyANewAcceptedDocumentReplacesTheClaim()
    {
        var sim = Delivered();
        var original = Decide(sim, Recipient, Act.Comply).Result.LastClosed!;
        Assert.True(sim.Submit(CampaignCommand.Create(new("command:test/holder-death"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(
                new ResolveCharacterDeathAction(Recipient, CharacterConditionState.Default)))).IsValid);
        Assert.Single(sim.ResolveTurn());
        Assert.Null(sim.World.Imperial.GetClaim(Map.C));
        Decide(sim, Emperor, Act.Issue, recipient: Ruler);
        Decide(sim, Witness, Act.Attest);
        Decide(sim, Courier, Act.Deliver);
        Assert.Null(sim.World.Imperial.GetClaim(Map.C));
        var replacement = Decide(sim, Ruler, Act.Comply);
        Assert.Equal(original, replacement.PreviousGrant);
        Assert.Equal(2, replacement.Result.AcceptedCount);
        Assert.Single(sim.World.Imperial.CaptureSnapshot().Grants);
        store.SaveAtomic(FileName, SaveEnvelope.Create("test", [], sim));
        var restored = WorldState.Restore(store.Load(FileName).Snapshot);
        Assert.Equal(Ruler, restored.Imperial.GetClaim(Map.C)!.AppointeeId);
        Assert.NotEqual(original.DocumentId, restored.Imperial.GetClaim(Map.C)!.DocumentId);
        Assert.Equal(Map.FactionTwo, restored.Geography.Locations.Single(l => l.StopId == Map.C).ControllerId);
    }

    [Fact]
    public void CaptiveProtestAndSealRecoveryPersistWithoutRestoringControllerPower()
    {
        var sim = Create();
        void Condition(ICharacterConditionAction action, string id)
        {
            Assert.True(sim.Submit(CampaignCommand.Create(new($"command:test/{id}"),
                CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
                new CharacterConditionActionCommandPayload(action))).IsValid);
            Assert.Single(sim.ResolveTurn());
        }
        Condition(new EnterCharacterCustodyAction(Emperor, CharacterConditionState.Default,
            CharacterCustodyStatus.Captive, Ruler), "capture");
        Decide(sim, Ruler, Act.SeizeSeal);
        Decide(sim, Ruler, Act.Issue);
        Decide(sim, Emperor, Act.ContestSeal);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(Emperor, out var emperor));
        Condition(new ReleaseCharacterCustodyAction(Emperor, emperor.Condition), "release");
        Decide(sim, Emperor, Act.RecoverSeal);
        Decide(sim, Emperor, Act.Issue, Title);
        store.SaveAtomic(FileName, SaveEnvelope.Create("test", [], sim));
        var restored = WorldState.Restore(store.Load(FileName).Snapshot);
        Assert.Equal(1, restored.Imperial.Institution!.Trust);
        Assert.Equal(2, restored.Imperial.Institution.Credibility);
        Assert.Equal(Emperor, restored.Imperial.Institution.Pending!.IssuerId);
        Assert.Equal(EdictDispute.SealContested, restored.Imperial.Institution.LastClosed!.Dispute);
        Assert.False(restored.Imperial.CanIssue(Ruler));
    }

    [Fact]
    public void AcceptedClaimSurvivesTheDiagnosticWindowAndAnIncompleteFirstRetainedDocument()
    {
        var sim = Delivered();
        Decide(sim, Recipient, Act.Comply);
        var claim = sim.World.Imperial.GetClaim(Map.C);
        Assert.NotNull(claim);
        for (int i = 0; i < 65; i++)
        {
            Decide(sim, Emperor, Act.Issue, Title);
            Decide(sim, Witness, Act.Attest);
            Decide(sim, Courier, Act.Deliver);
            Decide(sim, Recipient, Act.Refuse);
        }
        Decide(sim, Emperor, Act.Issue, Honor);
        var save = SaveEnvelope.Create("test", [], sim);
        Assert.Equal(CampaignSimulation.DiagnosticLimit, save.DiagnosticEvents.Count);
        Assert.Equal(Act.Attest, Assert.IsType<ImperialResolvedEventPayload>(save.DiagnosticEvents[0].Payload).Request.Action);
        store.SaveAtomic(FileName, save);
        var restored = WorldState.Restore(store.Load(FileName).Snapshot);
        Assert.Equal(claim, restored.Imperial.GetClaim(Map.C));
        Assert.Equal(65, restored.Imperial.Institution!.RefusedCount);
        Assert.Equal(0, restored.Imperial.Institution.Credibility);
        Assert.Equal(Honor, restored.Imperial.Institution.Pending!.InstrumentId);
        Assert.Single(restored.Imperial.GetActiveGrants());
    }

    [Fact]
    public void TamperedCurrentEvidenceRecoversFromUntouchedBackup()
    {
        var sim = Delivered();
        Decide(sim, Recipient, Act.Comply);
        Assert.True(sim.Submit(Order(sim, Emperor, Act.Issue, Title)).IsValid);
        var saved = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(FileName + ".1", saved);
        store.SaveAtomic(FileName, saved with { DiagnosticCommands = [] });
        Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
        foreach (Action<JsonNode> tamper in new Action<JsonNode>[]
        {
            n => n["snapshot"]!.AsObject().Remove("imperial"),
            n => n["snapshot"]!["imperial"]!["grants"]![0] = null,
            n => n["snapshot"]!["imperial"]!["institution"]!["lastClosed"]!.AsObject().Remove("witnessId"),
            n => n["snapshot"]!["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = ImperialSystem.SystemId, ["version"] = 1 }),
            n => n["snapshot"]!["pendingCommands"]![0]!["payload"]!.AsObject().Remove("expectedRevision"),
            n => n["diagnosticCommands"]![4]!["priority"] = 1,
            n => n["diagnosticEvents"]![2]!["affectedIds"] = new JsonArray(),
            n => n["diagnosticEvents"]![1]!["payload"]!["result"]!["pending"]!["witnessTenureRevision"] = 5,
            n =>
            {
                n["snapshot"]!["imperial"]!["grants"]![0]!["recipientId"] =
                    JsonSerializer.SerializeToNode(Ruler, CanonicalJson.Options);
                n["checksum"] = SimulationChecksum.Compute(n["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
            },
        })
        {
            var data = JsonSerializer.SerializeToNode(saved, CanonicalJson.Options)!;
            tamper(data);
            Write(FileName, data);
            AssertRecovery();
        }
    }
}
