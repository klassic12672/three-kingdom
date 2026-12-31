using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.LevyDecisionTests;
using static Simulation.Core.LevyAction;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Study = Simulation.Core.Tests.ProgressionDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class LevySaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("levy-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "levy.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-42-sp06e-history-backed.json"));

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
    public void Schema42KeepsTheCanalStudyAndIssuesThePendingPermitExactlyOnce()
    {
        var bytes = Legacy();
        Assert.Equal(34_843, bytes.Length);
        Assert.Equal("58bfe552198efbac19a29e94d325d87da505135f721c967026979a435a475856",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(42, original.SchemaVersion);
        Assert.Equal("sp06e@49e9077eb37584215d17b8d3d300391f1d2b5b9f", original.GameVersion);
        Assert.Equal("a2b883984c60f2e09993d14f4f323d15423a366ea7f99c9438529eed81b8ed05", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddLevies(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 43;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 43).Value;
        var schema43 = new SaveMigrationV42ToV43().Migrate((JsonObject)input.DeepClone());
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
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 42).Value);
        Assert.Empty(saved.Snapshot.Levies.Sites);
        Assert.Null(saved.Snapshot.Levies.Started);
        Assert.Equal(4, saved.Snapshot.Economy.Closings.Count);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Null(sim.World.Levies.GetLocality(Pop.L1));
        var pending = Assert.Single(saved.Snapshot.PendingCommands);
        Assert.Equal(1, Study.Status(sim, War.A, Study.Canal).Sessions);
        var outcomes = sim.ResolveTurn();
        var result = Assert.IsType<ResearchAdvancedEventPayload>(
            Assert.Single(outcomes, e => e.CausalId == pending.CommandId).Payload);
        Assert.Equal(Study.Permit, Assert.Single(result.Unlocked));
        var close = Assert.IsType<EconomyClosedEventPayload>(outcomes[^1].Payload);
        Assert.Equal("f0f61b3753086807d53e00fa77bb0d3a7fb2092f8fc5e8937ede6c372aa772e9", close.Checksum);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.True(sim.World.Progression.HasCapability(War.A, Study.Permit));
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
        var current = Enable(sim, Valley);
        Decide(current, Raise, 8);
        var replay = Reload(current);
        Assert.True(replay.World.Progression.HasCapability(War.A, Study.Permit));
        Assert.Equal(8, Seat(replay).Ready);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("levy")]
    [InlineData("checksum")]
    [InlineData("catalog")]
    [InlineData("availability")]
    public void LegacySourcesCannotContainLeviesOrDropResearchEvidence(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["levies"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = LevySystem.SystemId, ["version"] = 1 }); break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = LevySystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = LevySystem.EventType; break;
            case "levy": data["diagnosticCommands"]![0]!["payload"]!["levy"] = null; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "catalog": snapshot["progression"]!["catalog"]!["nodes"] = null; break;
            case "availability": snapshot["progression"]!["availabilityChanges"] = null; break;
        }
        Write(data);
        VerifyRecovery();
    }

    private CampaignSimulation Reload(CampaignSimulation sim)
    {
        var input = Save(sim);
        store.SaveAtomic(FileName, input);
        var saved = store.Load(FileName);
        var result = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Equal(input.Checksum, saved.Checksum);
        Assert.Equal(input.Checksum, Save(result).Checksum);
        Assert.Equal(Seat(sim), Seat(result));
        return result;
    }

    private static CampaignSimulation Pending()
    {
        var sim = Create();
        Decide(sim, Raise, 10);
        War.Submit(sim, Order(sim, Resupply, 7));
        return sim;
    }

    [Fact]
    public void QueuedDeliveryAfterEnlistmentSurvivesCompressionAndDisbandsWithoutDuplicatingPeople()
    {
        var original = Pending();
        var replay = Reload(original);
        foreach (var sim in new[] { original, replay })
        {
            var result = sim.ResolveTurn();
            var shipment = Assert.Single(result.Select(e => e.Payload).OfType<LevyDecidedEventPayload>());
            Assert.Equal(7, shipment.StoresSpent);
            Assert.Equal(70, Seat(sim).RationTenths);
            Assert.Equal(90, Pop.At(sim, Pop.L1).People);
            Decide(sim, Disband);
            Assert.Equal(100, Pop.At(sim, Pop.L1).People);
            Assert.Equal(20, Assert.Single(Pop.At(sim, Pop.L1).Groups).RegisteredHouseholds);
            Assert.Equal(10, Last(sim).Returned);
            Assert.Equal(70, Last(sim).RationsLostTenths);
        }
        Assert.Equal(Save(original).Checksum, Save(Reload(replay)).Checksum);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("clock")]
    [InlineData("started")]
    [InlineData("sites")]
    [InlineData("lineage")]
    [InlineData("availabilityChanges")]
    [InlineData("decisions")]
    [InlineData("request")]
    [InlineData("bloc")]
    [InlineData("priority")]
    [InlineData("revision")]
    [InlineData("censusRevision")]
    [InlineData("amount")]
    public void RawShapesRejectMissingMembersAndRecoverWithoutOverwritingEitherFile(string fault)
    {
        var good = Save(Pending());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == LevySystem.SystemId)!;
        var levies = snapshot["levies"]!.AsObject();
        var entry = levies["decisions"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("levies"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "clock": levies["started"]!.AsObject().Remove("turnIndex"); break;
            case "lineage": levies["sites"]![0]!.AsObject().Remove("groupId"); break;
            case "request" or "priority": Assert.True(entry.Remove(fault)); break;
            case "bloc": Assert.True(entry.Remove("subfactionId")); break;
            case "revision": entry["request"]!.AsObject().Remove("expectedRevision"); break;
            case "censusRevision" or "amount": Assert.True(entry["request"]!.AsObject().Remove(fault)); break;
            default: Assert.True(levies.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    private void Reject(SaveEnvelope original, WorldSnapshot snapshot)
    {
        var bad = original with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData("date")]
    [InlineData("actor")]
    [InlineData("army")]
    [InlineData("lineage")]
    [InlineData("bloc")]
    [InlineData("revision")]
    [InlineData("priority")]
    [InlineData("amount")]
    [InlineData("census")]
    [InlineData("cost")]
    [InlineData("capacity")]
    [InlineData("reuse")]
    [InlineData("order")]
    [InlineData("missing")]
    [InlineData("cursor")]
    [InlineData("receipt")]
    public void OuterChecksumCannotInventEnlistmentsOrRefundTheirFood(string fault)
    {
        var sim = Pending();
        sim.ResolveTurn();
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var levies = snapshot.Levies;
        var orders = levies.Decisions.ToArray();
        var p = orders[0];
        switch (fault)
        {
            case "date": orders[0] = p with { Date = snapshot.Calendar.Date }; break;
            case "actor": orders[0] = p with { ActorId = War.CommanderA }; break;
            case "army": orders[0] = p with { ArmyId = War.ArmyB }; break;
            case "lineage": orders[0] = p with { GroupId = Pop.GroupB }; break;
            case "bloc": orders[0] = p with { SubfactionId = AdministrationDecisionTests.Bloc }; break;
            case "revision": orders[0] = p with { Revision = 10 }; break;
            case "priority": orders[0] = p with { Priority = -1 }; break;
            case "amount": orders[0] = p with { Request = p.Request with { Amount = 11 } }; break;
            case "census": orders[0] = p with { Request = p.Request with { CensusRevision = 2 } }; break;
            case "cost": orders[0] = p with { StoresSpent = 0 }; break;
            case "capacity": levies = levies with { Sites = [Valley with { Capacity = 15 }] }; break;
            case "reuse": orders[1] = orders[1] with { CommandId = p.CommandId }; break;
            case "order": Array.Reverse(orders); break;
            case "missing": orders = [orders[0]]; break;
            case "cursor": levies = levies with { Started = snapshot.Calendar }; break;
            case "receipt": snapshot = snapshot with { Economy = snapshot.Economy with
                { Closings = [.. snapshot.Economy.Closings.SkipLast(1), snapshot.Economy.Closings[^1] with
                    { Checksum = new string('0', 64) }] } }; break;
        }
        Reject(good, snapshot with { Levies = levies with { Decisions = orders } });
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
    public void PendingOrdersAndDiagnosticsMustMatchTheActualRegister(string fault)
    {
        var good = Save(Pending());
        var snapshot = good.Snapshot;
        var orders = good.DiagnosticCommands.ToArray();
        var events = good.DiagnosticEvents.ToArray();
        var pending = Assert.Single(snapshot.PendingCommands);
        var first = snapshot.Levies.Decisions[0];
        int i = Array.FindIndex(events, e => e.Payload is LevyDecidedEventPayload);
        switch (fault)
        {
            case "actor": pending = pending with { IssuingActor = War.CommanderA }; break;
            case "revision": pending = pending with { Payload = new LevyCommandPayload(Resupply, War.A, Pop.L1, 0, 1, 7) }; break;
            case "future": pending = pending with { IssuedDate = snapshot.Calendar.NextTurn().Date }; break;
            case "reused": pending = pending with { CommandId = first.CommandId }; break;
            case "event": events[i] = events[i] with { Payload = first with { StoresSpent = 0 } }; break;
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

    [Fact]
    public void ALoadedBattlePaysLossesOnceAndOnlyReturnsCaptivesAtSettlement()
    {
        var sim = LevyIntegrationTests.Battle();
        var replay = Reload(sim);
        foreach (var branch in new[] { sim, replay })
        {
            War.Decide(branch, War.A, WarAction.Resolve);
            Assert.Equal(2, Seat(branch).Killed);
            Assert.Equal(18, Seat(branch).Active);
            var port = branch.World.Levies.GetLocality(Pop.L2)!;
            Assert.Equal(3, port.Killed);
            Assert.Equal(2, port.Captives);
            Assert.Equal(5, port.LastStatement!.Returned);
        }
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
        var after = Reload(replay);
        War.Decide(after, War.A, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        Assert.Equal(2, after.World.Levies.GetLocality(Pop.L2)!.Captives);
        War.Decide(after, War.B, WarAction.AcceptPeace);
        var released = Reload(after).World.Levies.GetLocality(Pop.L2)!;
        Assert.Equal(2, released.LastStatement!.Repatriated);
        Assert.Equal(0, released.Captives);
        Assert.Equal(3, released.Killed);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("site")]
    [InlineData("count")]
    [InlineData("version")]
    [InlineData("oversized")]
    public void AValidStandingForceCannotInventOrConcealLevySupport(string fault)
    {
        var original = Save(LevyIntegrationTests.Battle());
        var snapshot = original.Snapshot;
        var entries = snapshot.Wars.Decisions.ToArray();
        int index = Array.FindIndex(entries, e => e.Decision.Request.Action == WarAction.Commit);
        var entry = entries[index];
        var data = entry.Decision.Evidence;
        var force = Assert.Single(data.Forces);
        var levy = Assert.IsType<LevySupport>(force.Levy);
        var changed = fault switch
        {
            "absent" => null,
            "site" => levy with { LocalityId = Pop.L2 },
            "count" => levy with { Strength = 19 },
            "version" => levy with { ContractVersion = 2 },
            _ => levy with { Strength = int.MaxValue },
        };
        entries[index] = entry with { Decision = entry.Decision with
            { Evidence = data with { Forces = [force with { Levy = changed }] } } };
        Reject(original, snapshot with { Wars = snapshot.Wars with { Decisions = entries } });
    }

    [Fact]
    public void AWarOrderCannotBeSmuggledIntoTheNextUnsettledPeriod()
    {
        var sim = Enable(EconomyDecisionTests.Enable(Pop.Open(War.Initial().World.CaptureSnapshot()),
            EconomyDecisionTests.Valley, EconomyDecisionTests.Port), Valley);
        var original = Save(sim);
        War.Declare(sim);
        Reject(original, original.Snapshot with { Wars = sim.World.Wars.CaptureSnapshot() });
    }
}
