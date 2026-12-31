using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.TrainingDecisionTests;
using static Simulation.Core.TrainingAction;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Study = Simulation.Core.Tests.ProgressionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class TrainingSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("training-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "training.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-45-sp07b-history-backed.json"));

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
    public void ExactSchema45PreservesThePendingTransferAndAddsNoTrainingSites()
    {
        var bytes = Legacy();
        Assert.Equal(37_100, bytes.Length);
        Assert.Equal("b34af98307e624cea2412022f0630d5a5d16e1b87ca7f0463a58f608808e3abc",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(45, original.SchemaVersion);
        Assert.Equal("sp07b@d167145ae1d66c615bee2b5c13b37d041f36de6b", original.GameVersion);
        Assert.Equal("7f5e62d494c1e345f9ac3a2f1bf004f46649525d55257e9076bc97921f899e83", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddTraining(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 46;
        expected["checksum"] = SimulationChecksum.Compute(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
        Assert.True(JsonNode.DeepEquals(expected, migrated));

        Write(input);
        var before = File.ReadAllBytes(FileName);
        var saved = store.Load(FileName);
        Assert.Equal(46, saved.SchemaVersion);
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 45).Value);
        Assert.Empty(saved.Snapshot.Training.Sites);
        Assert.Null(saved.Snapshot.Training.Started);
        Assert.Single(saved.Snapshot.Armies.Decisions);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        var pending = Assert.Single(saved.Snapshot.PendingCommands);
        var result = Assert.Single(sim.ResolveTurn(), e => e.CausalId == pending.CommandId);
        var assignment = Assert.IsType<ArmyReorganizedEventPayload>(result.Payload);
        Assert.Equal(ArmyOrganizationAction.Transfer, assignment.Request.Action);
        Assert.Equal(2, assignment.Revision);
        Assert.Equal("56ae19da7ea583a5bd66b3f7705fb19da610c6fcbc177aa429673f82076ac62e", assignment.RosterChecksum);
        Assert.Equal(new CommandCapacity(3, 3, 900, 900), RecruitmentDecisionTests.Options(sim).Capacity);
        var after = sim.World.CaptureSnapshot();
        Assert.Empty(after.PendingCommands);
        Assert.Equal("405502b73149f1f7ba260096b955c3d3a7b9a2a676f7749a383b170377403fd5",
            SimulationChecksum.ComputeForSaveSchema(after, 45).Value);
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("state")]
    [InlineData("registration")]
    [InlineData("stock")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("checksum")]
    [InlineData("recruitment")]
    public void MigrationRejectsPrematureOrDamagedRecords(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["training"] = null; break;
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = TrainingSystem.SystemId, ["version"] = 1 }); break;
            case "stock": snapshot["pendingCommands"]![0]!["payload"]!["roundsPerKit"] = 0; break;
            case "command": data["diagnosticCommands"]![0]!["commandType"] = TrainingSystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = TrainingSystem.EventType; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "recruitment": snapshot["recruitment"]!["catalog"]!["generals"] = null; break;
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
        Assert.Equal(Army.Json(Seat(sim)), Army.Json(Seat(replay)));
        Assert.Equal(Army.Json(Army.Roster(sim)), Army.Json(Army.Roster(replay)));
        return replay;
    }

    private static CampaignSimulation Pending()
    {
        var sim = Create();
        var first = Decide(sim);
        War.Submit(sim, Order(sim, Cancel, first.OrderId));
        return sim;
    }

    [Fact]
    public void PendingCancellationReturnsPeopleAndKitsExactlyOnce()
    {
        var sim = Pending();
        var replay = Reload(sim);
        Assert.Equal(3, Assert.Single(Seat(replay).Queue).DaysDone);
        Assert.Equal(34, Kits(replay));
        Assert.Equal(94, Pop.At(replay, Pop.L1).People);
        Assert.Equal(Econ.Close(sim), Econ.Close(replay));
        Assert.Empty(Seat(replay).Queue);
        Assert.Equal(24, Coins(replay));
        Assert.Equal(40, Kits(replay));
        Assert.Equal(100, Pop.At(replay, Pop.L1).People);
        Assert.Equal(Save(sim).Checksum, Save(Reload(replay)).Checksum);
    }

    [Fact]
    public void GraduationAndTransfersOnEitherSideOfActivationSurviveDiagnosticEviction()
    {
        var initial = RecruitmentDecisionTests.Enable(Army.Enable(Base(), HomeRoster()), Catalog());
        Army.Decide(initial, ArmyOrganizationAction.Transfer);
        var sim = Enable(initial, Valley);
        var first = Decide(sim);
        var replay = Reload(sim);
        Assert.Equal(Econ.Close(sim), Econ.Close(replay));
        Assert.Equal(6, Unit(replay, first.UnitId).Manpower);
        Assert.Equal(1806, Strength(replay));
        Assert.Equal(34, Kits(replay));
        Assert.Equal(Save(sim).Checksum, Save(Reload(replay)).Checksum);
        Army.Decide(replay, ArmyOrganizationAction.Transfer);
        for (int i = 0; i < 260; i++) Econ.Close(replay, Econ.Policy(replay, Pop.L1, i % 2 == 0 ? 250 : 0));
        Assert.DoesNotContain(replay.RecentCommands, c => c.Payload is TrainingCommandPayload);
        Assert.DoesNotContain(replay.RecentEvents, e => e.Payload is TrainingDecidedEventPayload);
        var end = Reload(replay);
        Assert.Equal(1806, Strength(end));
        Assert.Equal(6, Unit(end, first.UnitId).Manpower);
        Assert.Single(end.World.CaptureSnapshot().Training.StrengthChanges);
    }

    [Fact]
    public void ReplacementRetainsVeteranIdentityAcrossTrainingIntegrationAndDisbandment()
    {
        var sim = Create();
        var id = Veteran(sim).UnitId;
        Decide(sim, Replace, id, 6);
        sim = Reload(sim);
        Econ.Close(sim);
        sim = Reload(sim);
        Assert.Equal(306, Unit(sim, id).Manpower);
        Assert.Equal(7, sim.World.Training.IntegrationRemaining(id));
        Econ.Close(sim);
        sim = Reload(sim);
        Assert.Equal(4, sim.World.Training.IntegrationRemaining(id));
        Econ.Close(sim);
        sim = Reload(sim);
        Assert.Equal(0, sim.World.Training.IntegrationRemaining(id));
        Decide(sim, Disband, id);
        sim = Reload(sim);
        Assert.Equal(1500, Strength(sim));
        Assert.Equal(400, Pop.At(sim, Pop.L1).People);
        Assert.Equal(340, Kits(sim));
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("started")]
    [InlineData("forces")]
    [InlineData("sites")]
    [InlineData("strengthChanges")]
    [InlineData("movements")]
    [InlineData("decisions")]
    [InlineData("marching")]
    [InlineData("stock")]
    [InlineData("roundsPerKit")]
    [InlineData("mountId")]
    [InlineData("kits")]
    [InlineData("amount")]
    [InlineData("censusRevision")]
    [InlineData("coins")]
    public void MissingOrUnsupportedFieldsRecoverWithoutRewritingEitherFile(string fault)
    {
        var good = Save(Pending());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == TrainingSystem.SystemId)!;
        var register = snapshot["training"]!.AsObject();
        var site = register["sites"]![0]!.AsObject();
        var decision = register["decisions"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("training"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "marching": Assert.True(register["forces"]![0]!.AsObject().Remove(fault)); break;
            case "stock": Assert.True(site.Remove(fault)); break;
            case "roundsPerKit" or "mountId" or "kits": Assert.True(site["stock"]![0]!.AsObject().Remove(fault)); break;
            case "amount" or "censusRevision": Assert.True(decision["request"]!.AsObject().Remove(fault)); break;
            case "coins": Assert.True(decision.Remove(fault)); break;
            default: Assert.True(register.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    private void Reject(SaveEnvelope good, WorldSnapshot snapshot)
    {
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stock")]
    [InlineData("capacity")]
    [InlineData("station")]
    [InlineData("revision")]
    [InlineData("coins")]
    [InlineData("provisions")]
    [InlineData("kits")]
    [InlineData("days")]
    [InlineData("people")]
    [InlineData("unit")]
    [InlineData("actor")]
    [InlineData("duplicate")]
    [InlineData("omitted")]
    [InlineData("strength")]
    [InlineData("phase")]
    [InlineData("missingChange")]
    [InlineData("receipt")]
    [InlineData("roster")]
    public void RechecksummedSnapshotsMustStillReproduceServiceAndFiscalHistory(string fault)
    {
        var sim = Create();
        Decide(sim);
        Econ.Close(sim);
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var history = snapshot.Training;
        var force = Assert.Single(history.Forces);
        var d = Assert.Single(history.Decisions);
        var delta = Assert.Single(history.StrengthChanges);
        switch (fault)
        {
            case "start": history = history with { Started = snapshot.Calendar }; break;
            case "stock": history = history with { Sites = [Valley with { Stock = [Spears with { Kits = 41 }] }] }; break;
            case "capacity": history = history with { Sites = [Valley with { Capacity = 21 }] }; break;
            case "station": history = history with { Forces = [force with { StopId = Map.B }] }; break;
            case "revision": history = history with { Decisions = [d with { Request = d.Request with { SiteRevision = 1 } }] }; break;
            case "coins": history = history with { Decisions = [d with { Coins = 0 }] }; break;
            case "provisions": history = history with { Decisions = [d with { Provisions = 0 }] }; break;
            case "kits": history = history with { Decisions = [d with { Kits = 0 }] }; break;
            case "days": history = history with { Decisions = [d with { Days = 1 }] }; break;
            case "people": history = history with { Decisions = [d with { People = 7 }] }; break;
            case "unit": history = history with { Decisions = [d with { UnitId = force.Roster.Contingents[0].Units[0].UnitId }] }; break;
            case "actor": history = history with { Decisions = [d with { ActorId = War.RulerB }] }; break;
            case "duplicate": history = history with { Decisions = [d, d] }; break;
            case "omitted": history = history with { Decisions = [] }; break;
            case "strength": history = history with { StrengthChanges = [delta with { Strength = 1807 }] }; break;
            case "phase": history = history with { StrengthChanges = [delta with { Phase = ResolutionPhase.Commands }] }; break;
            case "missingChange": history = history with { StrengthChanges = [] }; break;
            case "receipt":
                var receipts = snapshot.Economy.Closings.ToArray();
                receipts[^2] = receipts[^2] with { Checksum = new string('0', 64) };
                snapshot = snapshot with { Economy = snapshot.Economy with { Closings = receipts } };
                break;
            case "roster":
                snapshot = snapshot with { Armies = snapshot.Armies with { Armies = [force.Roster] } };
                break;
        }
        Reject(good, snapshot with { Training = history });
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("decision")]
    [InlineData("cancellation")]
    [InlineData("source")]
    public void PendingAndRetainedCommandsCannotContradictTheRegister(string fault)
    {
        var good = Save(Pending());
        var snapshot = good.Snapshot;
        var command = Assert.Single(snapshot.PendingCommands);
        var item = Assert.Single(good.DiagnosticEvents, e => e.Payload is TrainingDecidedEventPayload);
        var decision = (TrainingDecidedEventPayload)item.Payload;
        if (fault == "pending")
        {
            Reject(good, snapshot with { PendingCommands = [command with { IssuingActor = War.RulerB }] });
            return;
        }
        var bad = fault == "source"
            ? good with { DiagnosticCommands = good.DiagnosticCommands.Select(c => c.CommandId == command.CommandId
                ? c with { Priority = 8 } : c).ToArray() }
            : good with { DiagnosticEvents = good.DiagnosticEvents.Select(e => e != item ? e : e with
                { Payload = fault == "decision" ? decision with { Coins = 0 }
                    : new CommandCancelledEventPayload("command_invalidated", "Invalid.") }).ToArray() };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BackgroundResultsCannotMoveAnArmyOrModifyItsQueue(bool interception)
    {
        var sim = Pending();
        var before = Save(sim);
        var map = sim.World.Geography;
        ICampaignEventPayload forged = interception
            ? new InterceptionEventPayload(War.ArmyB, War.ArmyA, Map.RoadAb, 0, War.ArmyB,
                map.Graph.GetBattleLocation(Map.RoadAb, map.Weather))
            : new MovementEventPayload(War.ArmyA, MovementEventKind.Arrived, Map.D, null, null, null, 0, [], null,
                TransportMode.Foot, MovementStance.Normal, MovementFallback.Wait, "forged");
        var item = new CampaignEvent(1, new("event:training/forged"), null, sim.World.Calendar.Date,
            ResolutionPhase.BackgroundCommit, 0, [War.ArmyA], forged);
        Assert.Throws<SimulationValidationException>(() => sim.ResolveTurn([item]));
        Assert.Equal(before.Checksum, Save(sim).Checksum);
        Assert.Single(Seat(Reload(sim)).Queue);
    }

    [Fact]
    public void AResearchGrantCannotDoubleAsTheIdentityOfANewUnit()
    {
        var original = Create();
        var command = Order(original);
        var id = TrainingSystem.UnitId(TrainingSystem.OrderId(command.CommandId));
        var grant = Study.Node("collision", CapabilityKind.Unit) with { Unlocks = [new(CapabilityKind.Unit, id)] };
        var sim = Study.Open(original.World.CaptureSnapshot(), [grant], new ResearchOwner(War.A, Study.Academy));
        Assert.False(sim.Submit(command).IsValid);
        Assert.Equal(40, Kits(sim));
        Assert.Equal(30, Coins(Reload(sim)));
    }

    [Fact]
    public void ATrackedRetreatIsPhaseCheckedAndRevalidatedBeforeAnArmyCanMoveAgain()
    {
        var sim = Create(days: 10);
        Decide(sim);
        var order = CampaignCommand.Create(new("command:training/retreat"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new RetreatOrderPayload(War.ArmyA, Map.B, TransportMode.Foot));
        Assert.False(sim.Submit(order with { Phase = ResolutionPhase.EndOfDay }).IsValid);
        War.Submit(sim, order);
        var good = Save(sim);
        var pending = Assert.Single(good.Snapshot.PendingCommands);
        Reject(good, good.Snapshot with { PendingCommands = [pending with { Phase = ResolutionPhase.EndOfDay }] });
        War.Submit(sim, order with { CommandId = new("command:training/again"), Priority = 1 });
        sim = Reload(sim);
        var events = sim.ResolveTurn();
        Assert.Single(events, e => e.Payload is MovementEventPayload { Kind: MovementEventKind.Retreated });
        Assert.Single(events, e => e.Payload is CommandCancelledEventPayload { ReasonCode: "retreat_invalidated" });
        Assert.Equal(Map.B, Army.Status(sim).CurrentStopId);
        Assert.Equal(TrainingIssue.NotStationed, Assert.Single(Seat(Reload(sim)).Queue).BlockedBy);
    }

    [Theory]
    [InlineData("routes")]
    [InlineData("stop")]
    [InlineData("phase")]
    [InlineData("missing")]
    public void RoutesAreFrozenAndOnlyAuthoritativeStationRecordsCanPauseTraining(string fault)
    {
        var sim = Create(days: 10);
        Decide(sim);
        var late = sim.World.Calendar.CurrentTurnDays().Last();
        var routes = new[] { Map.RoadAb };
        War.Submit(sim, CampaignCommand.Create(new("command:training/away"), sim.World.Entities.Single().Id, late,
            new MovementOrderPayload(War.ArmyA, routes, TransportMode.Foot, MovementStance.Normal, late, MovementFallback.Wait)));
        routes[0] = Map.RiverBd;
        Econ.Close(sim);
        Assert.True(Army.Status(sim).Marching);
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var t = snapshot.Training;
        var movement = Assert.Single(t.Movements);
        if (fault == "routes")
        {
            store.SaveAtomic(FileName + ".1", good);
            var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
            var item = data["diagnosticEvents"]!.AsArray().Single(e =>
                e!["eventId"]!["value"]!.GetValue<string>() == movement.EventId.Value)!;
            item["payload"]!["remainingRouteIds"] = null;
            Write(data);
            VerifyRecovery();
            return;
        }
        t = fault switch
        {
            "stop" => t with { Movements = [movement with { StopId = Map.D }] },
            "phase" => t with { Movements = [movement with { Phase = ResolutionPhase.BackgroundCommit }] },
            _ => t with { Movements = [] },
        };
        Reject(good, snapshot with { Training = t });
    }
}
