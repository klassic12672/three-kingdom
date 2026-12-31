using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.CrisisAction;
using static Simulation.Core.CrisisKind;
using static Simulation.Core.Tests.CrisisDecisionTests;
using Council = Simulation.Core.Tests.CourtDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;

namespace Simulation.Core.Tests;

public sealed class CrisisSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("crisis-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "crisis.gz");
    public void Dispose() => folder.Delete(true);

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-35-sp05f-history-backed.json"));

    private CampaignSimulation Reopen(CampaignSimulation sim)
    {
        var original = Save(sim);
        store.SaveAtomic(FileName, original);
        var loaded = store.Load(FileName);
        Assert.Equal(original.Checksum, loaded.Checksum);
        var restored = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(original.Checksum, Save(restored).Checksum);
        return restored;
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
    public void Schema35RetainsTheUnsentIntelligenceAndDeliversExactlyOnceWithoutInventingPosts()
    {
        var bytes = Legacy();
        Assert.Equal(27_584, bytes.Length);
        Assert.Equal("3062c84a9d2feaf285313d18ebb2a913c2a008ebb39bd08e188303baa0ea2a46",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var before = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(35, before.SchemaVersion);
        Assert.Equal("sp05f@b8839d50e89c6d83e205d969c265684a966adf2d", before.GameVersion);
        Assert.Equal("bebda1fc255fa9dfa7e65d98730122e34341ab7b9b049762abff059850e2e855", before.Checksum);
        var expected = input.DeepClone().AsObject();
        var current = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddCrisis(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 36;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 36).Value;
        var schema36 = new SaveMigrationV35ToV36().Migrate((JsonObject)input.DeepClone());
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
        expected["checksum"] = SimulationChecksum.Compute(expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Assert.True(JsonNode.DeepEquals(expected, current));
        Assert.Empty(WorldState.Restore(before.Snapshot).Crises.CaptureSnapshot().Garrisons);
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(before.Snapshot with
        {
            Crises = Initial().World.Crises.CaptureSnapshot(),
        }));
        Write(input);
        var original = File.ReadAllBytes(FileName);
        var loaded = store.Load(FileName);
        Assert.Equal(before.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 35).Value);
        Assert.Empty(loaded.Snapshot.Crises.Garrisons);
        Assert.Empty(loaded.Snapshot.Crises.Decisions);
        Assert.Empty(loaded.Snapshot.Crises.SeatChanges);
        var agent = loaded.Snapshot.Espionage.Operations.Last().Mission!;
        Assert.Equal(3, loaded.DiagnosticEvents.Count);
        Assert.Equal(IntelligenceBand.Moderate, agent.Pending!.Claim);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        var delivery = Assert.IsType<EspionageResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(agent.Pending, delivery.Mission!.Delivered!.Observation);
        Assert.Null(delivery.Mission.Pending);
        Assert.Empty(sim.ResolveTurn());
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
    [InlineData("spy-evidence")]
    [InlineData("crisisId")]
    [InlineData("gatekeeperId")]
    [InlineData("seatChanges")]
    [InlineData("legitimacyChange")]
    [InlineData("breakawayFactionId")]
    public void FutureVocabularyAndDamagedPriorEvidenceFailBeforeMigration(string fault)
    {
        var prior = JsonNode.Parse(Legacy())!.AsObject();
        Write(prior);
        File.Copy(FileName, FileName + ".1");
        var snapshot = prior["snapshot"]!;
        switch (fault)
        {
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = CrisisSystem.SystemId, ["version"] = 1 }); break;
            case "state": snapshot["crises"] = null; break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = CrisisSystem.CommandType; break;
            case "event": prior["diagnosticEvents"]![0]!["payload"]!["$type"] = CrisisSystem.EventType; break;
            case "phase": snapshot["lastEventPhase"] = (int)ResolutionPhase.CrisisReview; break;
            case "checksum": prior["checksum"] = new string('0', 64); break;
            case "spy-evidence": snapshot["espionage"]!["operations"]![0]!["decision"]!["evidence"] = null; break;
            default: prior["future"] = new JsonObject { [fault] = null }; break;
        }
        var copy = prior.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(prior));
        Assert.True(JsonNode.DeepEquals(copy, prior));
        Write(prior);
        VerifyRecovery();
    }

    [Theory]
    [InlineData(Coup)]
    [InlineData(Defection)]
    [InlineData(Rebellion)]
    public void QueuedContestAndTierTransitionReplayWithIdenticalAuthorityAndTerritory(CrisisKind kind)
    {
        var sim = Ready(kind);
        Submit(sim, Order(sim, Organizer(kind), Launch));
        Submit(sim, CampaignCommand.Create(new("command:crisis/tier"), Map.Actor, sim.World.Calendar.Date,
            new ChangeSimulationTierCommandPayload(Map.Actor, SimulationTier.Aggregate)));
        var snapshot = sim.World.CaptureSnapshot();
        Assert.Equal(SimulationChecksum.Compute(snapshot),
            SimulationChecksum.Compute(snapshot with { PendingCommands = snapshot.PendingCommands.Reverse().ToArray() }));
        var restored = Reopen(sim);
        foreach (var branch in new[] { sim, restored })
        {
            var events = branch.ResolveTurn();
            Assert.Equal(2, events.Count);
            Assert.DoesNotContain(events, c => c.Payload is CommandCancelledEventPayload);
            Assert.Equal(SimulationTier.Aggregate, branch.World.Entities.Single().Tier);
            if (kind == Rebellion) Decide(branch, Receiver, Recognize);
        }
        Assert.Equal(Current(sim), Current(restored));
        Assert.Equal(Save(sim).Checksum, Save(restored).Checksum);
        var final = Reopen(sim);
        Assert.Equal(Current(sim), Current(final));
        Assert.Equal(sim.World.Crises.GetCourtExecutive(A), final.World.Crises.GetCourtExecutive(A));
        Assert.Equal(sim.World.Crises.GetMilitaryAllegiance(Commander), final.World.Crises.GetMilitaryAllegiance(Commander));
        Assert.False(final.Submit(Order(final, Organizer(kind), Launch)).IsValid);
    }

    [Fact]
    public void CoupPreservesPriorRulingsAndRejectsAnOutgoingRulersFutureVoteAfterLoad()
    {
        var sim = Initial();
        Council.Decide(sim, Witness, CourtAction.ProposeReserve, floor: 25);
        Council.Decide(sim, SecondOfficer, CourtAction.Support);
        Council.Decide(sim, Ruler, CourtAction.Adopt);
        Submit(sim, Opening(sim, Coup));
        Assert.Single(sim.ResolveTurn());
        Decide(sim, Gatekeeper, OpenGate);
        Decide(sim, Witness, Attest);
        Decide(sim, Commander, PledgeTroops);
        Council.Decide(sim, Witness, CourtAction.ProposeReserve, floor: 30);
        Council.Decide(sim, SecondOfficer, CourtAction.Support);
        var delayed = Council.Order(sim, Ruler, CourtAction.Adopt) with { IssuedDate = sim.World.Calendar.Date.AddDays(4) };
        Submit(sim, delayed);
        Decide(sim, Leader, Launch);
        var after = Reopen(sim);
        Assert.Equal(Leader, after.World.Crises.GetCourtExecutive(A));
        Assert.Equal(Ruler, after.World.Courts.GetCourt(Court)!.Ruling!.RulerId);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(after.ResolveTurn()).Payload);
        Assert.Equal(25, after.World.Courts.GetReserveFloor(A));
        Council.Decide(after, Leader, CourtAction.Adopt);
        var final = Reopen(after);
        Assert.Equal(Leader, final.World.Courts.GetCourt(Court)!.Ruling!.RulerId);
        Assert.Equal(30, final.World.Courts.GetReserveFloor(A));
    }

    [Fact]
    public void RehashedCoupDatedAfterTheNewExecutivesDismissalCannotRestore()
    {
        var sim = Ready(Coup);
        Decide(sim, Leader, Launch);
        Council.Decide(sim, Leader, CourtAction.Dismiss, First);
        var after = Reopen(sim);
        var snapshot = after.World.CaptureSnapshot();
        var steps = snapshot.Crises.Decisions.ToArray();
        var late = after.World.Courts.GetCourt(Court)!.ChangedOn!.Value.AddDays(1);
        steps[^1] = steps[^1] with { Decision = steps[^1].Decision with { Date = late } };
        var fake = snapshot with { Crises = snapshot.Crises with { Decisions = steps } };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, Save(after) with
        {
            Snapshot = fake, Checksum = SimulationChecksum.Compute(fake).Value, DiagnosticCommands = [], DiagnosticEvents = [],
        }));
        Assert.Equal(Save(after).Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void ReplayedLaunchChecksEvidenceAndAffectedIdsBeforeTransferringAnything()
    {
        var sim = Ready(Defection);
        var before = sim.World.CaptureSnapshot();
        Submit(sim, Order(sim, Commander, Launch));
        var change = Assert.Single(sim.ResolveTurn());
        var value = Assert.IsType<CrisisResolvedEventPayload>(change.Payload);
        var d = value.Decision;
        var contest = d.Contest!;
        var replay = WorldState.Restore(before);
        CampaignEvent[] forgeries =
        [
            change with { AffectedIds = [] },
            change with { EventId = new("event:fake") },
            change with { Priority = -1 },
            change with { Payload = value with { Decision = d with { ActorId = Leader } } },
            change with { Payload = value with { Decision = d with { Contest = contest with { Troops = contest.Troops + 1 } } } },
            change with { Payload = value with { Result = value.Result with { NewControllerId = A } } },
            change with { Payload = value with { Aftermath = null } },
        ];
        foreach (var fake in forgeries)
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(fake));
            Assert.Equal(SimulationChecksum.Compute(before), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(change);
        Assert.Equal(B, replay.Geography.ControllerAt(Map.A));
        Assert.Equal(B, replay.Geography.Armies.Single().FactionId);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(change));
    }

    [Theory]
    [InlineData("wrong-commander")]
    [InlineData("duplicate")]
    [InlineData("missing-signature")]
    [InlineData("document")]
    [InlineData("actor")]
    [InlineData("reordered")]
    [InlineData("prestige")]
    [InlineData("troops")]
    [InlineData("recognition")]
    [InlineData("wrong-seat")]
    [InlineData("allegiance")]
    [InlineData("treasury")]
    [InlineData("revised-treasury")]
    [InlineData("steward")]
    [InlineData("evidence")]
    [InlineData("diagnostic")]
    [InlineData("priority")]
    [InlineData("cancellation")]
    public void RecomputedChecksumCannotExcuseInvalidBackingOrOutcomes(string fault)
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        Decide(sim, Receiver, Recognize);
        var valid = Save(sim);
        store.SaveAtomic(FileName, valid);
        File.Copy(FileName, FileName + ".1");
        var root = JsonSerializer.SerializeToNode(valid, CanonicalJson.Options)!;
        var snapshot = root["snapshot"]!;
        var post = snapshot["crises"]!["garrisons"]![0]!;
        var entries = snapshot["crises"]!["decisions"]!.AsArray();
        var takeover = entries[^2]!;
        var mandate = snapshot["subfactionGovernance"]!["mandates"]![0]!;
        var events = root["diagnosticEvents"]!.AsArray();
        switch (fault)
        {
            case "wrong-commander": post["commanderId"]!["value"] = Leader.Value; break;
            case "duplicate": snapshot["crises"]!["garrisons"]!.AsArray().Add(post.DeepClone()); break;
            case "missing-signature": entries.RemoveAt(1); break;
            case "document": takeover["result"]!["documentId"]!["value"] = "document:tampered"; break;
            case "actor": takeover["decision"]!["actorId"]!["value"] = Ruler.Value; break;
            case "reordered": (entries[1], entries[2]) = (entries[2]!.DeepClone(), entries[1]!.DeepClone()); break;
            case "prestige": takeover["aftermath"]!["prestigeChange"] = 9; break;
            case "troops": takeover["decision"]!["contest"]!["troops"] = 3_001; break;
            case "recognition": entries[^1]!["result"]!["recognition"]!["recognizingRulerId"]!["value"] = Leader.Value; break;
            case "wrong-seat": snapshot["geography"]!["locations"]![0]!["controllerId"]!["value"] = A.Value; break;
            case "allegiance": snapshot["geography"]!["armies"]![0]!["factionId"]!["value"] = A.Value; break;
            case "treasury": mandate["treasury"] = 5; break;
            case "revised-treasury": mandate["revision"] = 4; mandate["treasury"] = 5; break;
            case "steward": mandate["stewardConfirmed"] = false; break;
            case "evidence": takeover["decision"]!["contest"] = null; break;
            case "diagnostic": events[^1]!["payload"]!["result"]!["status"] = (int)CrisisStatus.Revolt; break;
            case "priority": root["diagnosticCommands"]!.AsArray()[^1]!["priority"] = 17; break;
            case "cancellation": events[^1]!["payload"] = JsonSerializer.SerializeToNode<ICampaignEventPayload>(
                new CommandCancelledEventPayload("cancelled", "forged"), CanonicalJson.Options); break;
        }
        if (fault is not ("diagnostic" or "priority" or "cancellation"))
        {
            root["diagnosticCommands"] = new JsonArray();
            root["diagnosticEvents"] = new JsonArray();
        }
        root["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Write(root);
        VerifyRecovery();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecaptureMustAgreeWithTheRetainedControlEvent(bool cancelled)
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        Submit(sim, CampaignCommand.Create(new("command:test/retake"), Map.Actor, sim.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, A, Gatekeeper, 500, [], false)));
        sim.ResolveTurn();
        Assert.Equal(CrisisStatus.Suppressed, Current(Reopen(sim)).Status);
        var input = Save(sim);
        var events = input.DiagnosticEvents.ToArray();
        int i = Array.FindIndex(events, item => item.Payload is ControlChangedEventPayload);
        var control = Assert.IsType<ControlChangedEventPayload>(events[i].Payload);
        events[i] = events[i] with { Payload = cancelled
            ? new CommandCancelledEventPayload("cancelled", "forged") : control with { ControllerId = B } };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, input with { DiagnosticEvents = events }));
        Assert.Equal(input.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void AnInventedImperialClaimCannotSupplyTwentyExtraPointsWithoutAGrant()
    {
        var sim = Ready(Coup);
        Decide(sim, Leader, Launch);
        var original = Save(sim);
        var decisions = original.Snapshot.Crises.Decisions.ToArray();
        var last = decisions[^1];
        var decision = last.Decision;
        decisions[^1] = last with
        {
            Decision = decision with { Contest = decision.Contest! with { ImperialClaimId = new("claim:imperial/forged") } },
            Aftermath = last.Aftermath! with { SupportScore = last.Aftermath.SupportScore + 20 },
        };
        var fake = original.Snapshot with { Crises = original.Snapshot.Crises with { Decisions = decisions } };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, original with
        {
            Snapshot = fake, Checksum = SimulationChecksum.Compute(fake).Value,
            DiagnosticCommands = [], DiagnosticEvents = [],
        }));
    }

    private static void Death(CampaignSimulation sim, EntityId actor)
    {
        Submit(sim, CampaignCommand.Create(new("command:test/death"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ResolveCharacterDeathAction(actor, CharacterConditionState.Default))));
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is CharacterConditionActionResolvedEventPayload);
        Assert.Single(events, e => e.Phase == ResolutionPhase.CrisisReview);
    }

    [Fact]
    public void DeathEndsTheExecutiveMandateWithoutInvalidatingItsRulings()
    {
        var sim = Ready(Coup);
        Decide(sim, Leader, Launch);
        Council.Decide(sim, Witness, CourtAction.ProposeReserve, floor: 25);
        Council.Decide(sim, SecondOfficer, CourtAction.Support);
        Council.Decide(sim, Leader, CourtAction.Adopt);
        Death(sim, Leader);
        Assert.Equal(CrisisStatus.ExecutiveVacated, Current(sim).Status);
        Assert.Equal(CrisisReason.OrganizerDied, Current(sim).Reason);
        Assert.Equal(Ruler, sim.World.Crises.GetCourtExecutive(A));
        Assert.Equal(Leader, sim.World.Courts.GetCourt(Court)!.Ruling!.RulerId);
        var restored = Reopen(sim);
        Assert.Equal(Ruler, restored.World.Crises.GetCourtExecutive(A));
        Council.Decide(restored, Ruler, CourtAction.Dismiss, Second);
        Assert.Equal(25, Reopen(restored).World.Courts.GetReserveFloor(A));
    }

    [Fact]
    public void DeathWhileInRevoltLeavesNoEligibleClaimantButNoAutomaticRecapture()
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        Death(sim, Leader);
        var restored = Reopen(sim);
        Assert.Equal(CrisisStatus.LeaderlessRevolt, Current(restored).Status);
        Assert.False(restored.Submit(Order(restored, Receiver, Recognize)).IsValid);
        Assert.Equal(CrisisSystem.RebelFactionId(Id(Rebellion)), restored.World.Geography.ControllerAt(Map.A));
        Assert.True(restored.World.Crises.IsSeparated(Bloc));
        Submit(restored, CampaignCommand.Create(new("command:crisis/reoccupy"), Map.Actor, restored.World.Calendar.Date,
            new ChangeControlCommandPayload(Map.A, A, Gatekeeper, 500, [], false)));
        restored.ResolveTurn();
        Assert.Equal(CrisisStatus.Suppressed, Current(Reopen(restored)).Status);
        Assert.False(restored.World.Crises.IsSeparated(Bloc));
    }

    [Fact]
    public void PoliticalConsequencesSurviveBothDiagnosticWindows()
    {
        var sim = Ready(Rebellion);
        Decide(sim, Leader, Launch);
        Decide(sim, Receiver, Recognize);
        for (int i = 0; i < 260; i++)
            Submit(sim, CampaignCommand.Create(new($"command:test/padding/{i}"), Map.Actor, sim.World.Calendar.Date,
                new AdjustResourcesCommandPayload(Map.Actor, 0, 1, 0)));
        sim.ResolveTurn();
        var snapshot = Save(sim);
        Assert.Equal(256, snapshot.DiagnosticEvents.Count);
        Assert.DoesNotContain(snapshot.DiagnosticEvents, e => e.Payload is CrisisResolvedEventPayload);
        var restored = Reopen(sim);
        Assert.Equal(CrisisStatus.Independent, Current(restored).Status);
        Assert.True(restored.World.Crises.IsSeparated(Bloc));
        Assert.Equal(2, restored.World.Crises.GetMemories(Leader).Count);
        Assert.Equal(Current(sim).Recognition, Current(restored).Recognition);
    }
}
