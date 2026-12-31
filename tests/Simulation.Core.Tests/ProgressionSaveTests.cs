using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.ProgressionDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ProgressionSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("progression-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "progression.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-41-sp06d-history-backed.json"));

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
    public void ExactSchema41KeepsThePartiallyBuiltCanalAndProcessesTheMarketOrderOnce()
    {
        var bytes = Legacy();
        Assert.Equal(34_229, bytes.Length);
        Assert.Equal("5a288b505278e8014909e7907ede593905794d1c8a2aa64951e7a4fd70badbc2",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(41, original.SchemaVersion);
        Assert.Equal("sp06d@d5bd146fc5e1d5a4ce33576258f9b1136e8499b4", original.GameVersion);
        Assert.Equal("36c8121ab94361d6f0fe0b51247224bc4edae683767684b5661a2dd939825ea5", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddProgression(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 42;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 42).Value;
        var schema42 = new SaveMigrationV41ToV42().Migrate((JsonObject)input.DeepClone());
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

        Write(input);
        var before = File.ReadAllBytes(FileName);
        var saved = store.Load(FileName);
        Assert.Equal(46, saved.SchemaVersion);
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 41).Value);
        Assert.Empty(saved.Snapshot.Progression.Owners);
        Assert.Empty(saved.Snapshot.Progression.Catalog.Nodes);
        Assert.Null(saved.Snapshot.Progression.Started);
        Assert.Equal(3, saved.Snapshot.Economy.Closings.Count);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        var pending = Assert.Single(saved.Snapshot.PendingCommands);
        var prior = Assert.Single(Works.Seat(sim).Queue);
        Assert.Equal(6, prior.WorkDone);
        var outcomes = sim.ResolveTurn();
        Assert.Single(outcomes, e => e.CausalId == pending.CommandId);
        var close = Assert.IsType<EconomyClosedEventPayload>(outcomes[^1].Payload);
        Assert.Equal("41254a76d1fe334532b16aac8e25eb6eb860350c795b3637f7988c1b845a3d3b", close.Checksum);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        var queue = Works.Seat(sim).Queue;
        Assert.Equal(2, queue.Count);
        Assert.Equal(prior with { WorkDone = 14 }, queue[0]);
        Assert.Equal(FacilityKind.MarketHall, queue[1].Kind);
        Assert.Equal(0, queue[1].WorkDone);
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("grant")]
    [InlineData("checksum")]
    [InlineData("site")]
    [InlineData("availability")]
    public void CannotBackdateResearchOrDropConstructionEvidence(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["progression"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = ProgressionSystem.SystemId, ["version"] = 1 }); break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = ProgressionSystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = ProgressionSystem.EventType; break;
            case "grant": data["diagnosticCommands"]![0]!["payload"]!["unlocked"] = new JsonArray(); break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "site": snapshot["construction"]!["sites"]![0]!["existing"] = null; break;
            case "availability": snapshot["construction"]!["availabilityChanges"] = null; break;
        }
        Write(data);
        VerifyRecovery();
    }

    private static CampaignSimulation Pending()
    {
        var sim = Create();
        Study(sim);
        var order = Order(sim) with { IssuedDate = sim.World.Calendar.Date.AddDays(2) };
        Assert.True(sim.Submit(order).IsValid);
        return sim;
    }

    [Fact]
    public void LaterDayStudySurvivesCompressionAndUnlocksExactlyOnce()
    {
        var sim = Pending();
        var input = Save(sim);
        store.SaveAtomic(FileName, input);
        var saved = store.Load(FileName);
        Assert.Equal(input.Checksum, saved.Checksum);
        var replay = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.False(replay.World.Progression.HasCapability(War.A, Permit));
        var next = sim.ResolveTurn();
        var actual = replay.ResolveTurn();
        Assert.Equal(next[^1].Payload, actual[^1].Payload);
        var unlock = Assert.Single(actual.Select(e => e.Payload).OfType<ResearchAdvancedEventPayload>());
        Assert.Equal(Permit, Assert.Single(unlock.Unlocked));
        Assert.Equal(2, unlock.Sessions);
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
        store.SaveAtomic(FileName, Save(replay));
        var resumed = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.True(resumed.World.Progression.HasCapability(War.A, Permit));
        Assert.False(resumed.Submit(Order(resumed)).IsValid);
        Works.Decide(resumed, ConstructionAction.Build, FacilityKind.Irrigation);
        Assert.Equal(8, Assert.Single(Works.Seat(Replay(resumed)).Queue).WorkDone);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("clock")]
    [InlineData("started")]
    [InlineData("owners")]
    [InlineData("locality")]
    [InlineData("catalog")]
    [InlineData("nodes")]
    [InlineData("prerequisites")]
    [InlineData("unlocks")]
    [InlineData("requiredFacility")]
    [InlineData("availabilityChanges")]
    [InlineData("decisions")]
    [InlineData("request")]
    [InlineData("unlocked")]
    [InlineData("completed")]
    [InlineData("priority")]
    [InlineData("revision")]
    public void MissingRawMembersFailEvenWhenTheirDefaultsWouldMatch(string fault)
    {
        var good = Save(Pending());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == ProgressionSystem.SystemId)!;
        var study = snapshot["progression"]!.AsObject();
        var node = study["catalog"]!["nodes"]![0]!.AsObject();
        var entry = study["decisions"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("progression"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "clock": study["started"]!.AsObject().Remove("turnIndex"); break;
            case "locality": study["owners"]![0]!.AsObject().Remove("localityId"); break;
            case "nodes": study["catalog"]!.AsObject().Remove("nodes"); break;
            case "prerequisites" or "unlocks" or "requiredFacility": Assert.True(node.Remove(fault)); break;
            case "request" or "unlocked" or "completed" or "priority": Assert.True(entry.Remove(fault)); break;
            case "revision": entry["request"]!.AsObject().Remove("expectedRevision"); break;
            default: Assert.True(study.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Fact]
    public void ResearchRequiresAValidEventCursorEvenWithoutAnEconomy()
    {
        var sim = Open(War.Initial().World.CaptureSnapshot(), [Drills], new ResearchOwner(War.A, Academy));
        var outcome = Advance(sim, Request(sim, War.A, War.RulerA, Drills.NodeId));
        var snapshot = Replay(sim).World.CaptureSnapshot();
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with { LastEventDate = null }));
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
            { LastEventDate = outcome.Date, LastEventPhase = ResolutionPhase.StartOfDay }));
    }

    [Fact]
    public void ThreeYearsOfStudyOutliveBothDiagnosticWindowsAndRestoresTheNextBranch()
    {
        var chain = Enumerable.Range(0, 4).Select(i => Node($"year_{i}", CapabilityKind.Doctrine,
            i == 0 ? [] : [new($"research:tests/year_{i - 1}")]) with { SessionsRequired = 104 }).ToArray();
        var sim = Open(War.Initial().World.CaptureSnapshot(), chain, new ResearchOwner(War.A, Academy));
        for (int i = 0; i < 312; i++)
            Advance(sim, Request(sim, War.A, War.RulerA, chain[i / 104].NodeId));
        var input = Save(sim);
        Assert.Equal(256, input.DiagnosticCommands.Count);
        Assert.Equal(256, input.DiagnosticEvents.Count);
        Assert.Equal(312, input.Snapshot.Progression.Decisions.Count);
        store.SaveAtomic(FileName, input);
        var replay = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.Equal(3, At(replay, War.A).Nodes.Count(n => n.Active));
        foreach (var current in new[] { sim, replay })
            Advance(current, Request(current, War.A, War.RulerA, chain[3].NodeId));
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
    }

    [Fact]
    public void InjectedBuildCannotAnticipateAResearchPermitAtAnEarlierRevision()
    {
        var initial = Works.Create(true, true, FacilityKind.CountyOffice);
        var sim = Open(initial.World.CaptureSnapshot(), [Water],
            new ResearchOwner(War.A, Academy, PopulationDecisionTests.L1));
        sim.ResolveTurn();
        Study(sim);
        var command = Works.Order(sim, ConstructionAction.Build, FacilityKind.Irrigation) with
            { IssuedDate = sim.World.Calendar.NextTurn().Date };
        var good = Save(sim);
        var injected = good.Snapshot with { PendingCommands = [command] };
        var bad = good with { Snapshot = injected, Checksum = SimulationChecksum.Compute(injected).Value,
            DiagnosticCommands = [], DiagnosticEvents = [] };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Study(sim);
        Assert.True(sim.Submit(command).IsValid);
        store.SaveAtomic(FileName, Save(sim));
        var replay = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        var outcome = Assert.Single(replay.ResolveTurn(), e => e.CausalId == command.CommandId);
        Assert.IsType<ConstructionDecidedEventPayload>(outcome.Payload);
    }

    [Fact]
    public void ResearchBeforeTheFirstCensusCanAuthorizeANewWorksSite()
    {
        var initial = War.Initial();
        var sim = Open(initial.World.CaptureSnapshot(), [Water with { RequiredFacility = null, SessionsRequired = 1 }],
            new ResearchOwner(War.A, Academy));
        Study(sim);
        var census = PopulationDecisionTests.Open(sim.World.CaptureSnapshot());
        var economy = EconomyDecisionTests.Enable(census, EconomyDecisionTests.Valley, EconomyDecisionTests.Port);
        var civil = AdministrationDecisionTests.Open(economy.World.CaptureSnapshot());
        var works = Works.Enable(civil, new ConstructionSite(PopulationDecisionTests.L1, [FacilityKind.CountyOffice], true));
        var order = Works.Order(works, ConstructionAction.Build, FacilityKind.Irrigation);
        Assert.True(works.Submit(order).IsValid);
        store.SaveAtomic(FileName, Save(works));
        var replay = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.IsType<ConstructionDecidedEventPayload>(Assert.Single(replay.ResolveTurn(), e => e.CausalId == order.CommandId).Payload);
        Assert.True(Replay(replay).World.Progression.HasCapability(War.A, Permit));
    }

    [Theory]
    [InlineData("date")]
    [InlineData("actor")]
    [InlineData("turn")]
    [InlineData("revision")]
    [InlineData("wrongowner")]
    [InlineData("priority")]
    [InlineData("reuse")]
    [InlineData("order")]
    [InlineData("missing")]
    [InlineData("progress")]
    [InlineData("early")]
    [InlineData("remove")]
    [InlineData("substitute")]
    [InlineData("site")]
    [InlineData("grants")]
    [InlineData("catalog")]
    [InlineData("renamed")]
    [InlineData("receipt")]
    public void RecomputedOuterChecksumCannotChangeTheStudyOrItsGrants(string fault)
    {
        var sim = Pending();
        sim.ResolveTurn();
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var study = snapshot.Progression;
        var orders = study.Decisions.ToArray();
        var p = orders[1];
        switch (fault)
        {
            case "date": orders[1] = p with { Date = snapshot.Calendar.Date }; break;
            case "actor": orders[1] = p with { ActorId = War.CommanderA }; break;
            case "turn": orders[1] = p with { TurnIndex = 0 }; break;
            case "revision": orders[1] = p with { Revision = 1 }; break;
            case "wrongowner": orders[1] = p with { Request = p.Request with { OwnerId = War.B } }; break;
            case "priority": orders[1] = p with { Priority = -1 }; break;
            case "reuse": orders[1] = p with { CommandId = orders[0].CommandId }; break;
            case "order": Array.Reverse(orders); break;
            case "missing": orders = [orders[0]]; break;
            case "progress": orders[0] = orders[0] with { Sessions = 2 }; break;
            case "early": orders[0] = orders[0] with { Completed = true, Unlocked = [Permit] }; break;
            case "remove": orders[1] = p with { Unlocked = [] }; break;
            case "substitute": orders[1] = p with { Unlocked = [new(CapabilityKind.Policy, new("policy:test/other"))] }; break;
            case "site": study = study with { Owners = [new(War.A, Academy)] }; break;
            case "grants": study = study with { Catalog = new(1, [Water with { Unlocks = [Permit, Permit] }]) }; break;
            case "catalog": study = study with { Catalog = new(1, [Water with { SessionsRequired = 1 }]) }; break;
            case "renamed": study = study with { Catalog = new(1, [Water with { NameKey = new("loc:test/other") }]) }; break;
            case "receipt": snapshot = snapshot with { Economy = snapshot.Economy with
                { Closings = [.. snapshot.Economy.Closings.SkipLast(1), snapshot.Economy.Closings[^1] with
                    { Checksum = new string('0', 64) }] } }; break;
        }
        snapshot = snapshot with { Progression = study with { Decisions = orders } };
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("revision")]
    [InlineData("future")]
    [InlineData("reused")]
    [InlineData("event")]
    [InlineData("causal")]
    [InlineData("affected")]
    [InlineData("order")]
    [InlineData("source")]
    [InlineData("missing")]
    public void PendingAndDiagnosticRecordsMustAgreeWithTheRegister(string fault)
    {
        var good = Save(Pending());
        var snapshot = good.Snapshot;
        var orders = good.DiagnosticCommands.ToArray();
        var events = good.DiagnosticEvents.ToArray();
        var pending = Assert.Single(snapshot.PendingCommands);
        var first = snapshot.Progression.Decisions[0];
        int i = Array.FindIndex(events, e => e.Payload is ResearchAdvancedEventPayload);
        switch (fault)
        {
            case "actor": pending = pending with { IssuingActor = War.CommanderA }; break;
            case "revision": pending = pending with { Payload = new StudyCommandPayload(War.A, Canal, 0) }; break;
            case "future": pending = pending with { IssuedDate = snapshot.Calendar.NextTurn().Date }; break;
            case "reused": pending = pending with { CommandId = first.CommandId }; break;
            case "event": events[i] = events[i] with { Payload = first with { Completed = true } }; break;
            case "causal": events[i] = events[i] with { CausalId = pending.CommandId }; break;
            case "affected": events[i] = events[i] with { AffectedIds = [] }; break;
            case "order": orders[^1] = orders[^1] with { IssuingActor = War.CommanderA }; break;
            case "source": orders[0] = orders[0] with { Priority = 3 }; break;
            case "missing": events = events.Where(e => e != events[i]).ToArray(); break;
        }
        snapshot = snapshot with { PendingCommands = [pending] };
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = orders, DiagnosticEvents = events,
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
    }
}
