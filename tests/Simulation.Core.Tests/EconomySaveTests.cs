using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class EconomySaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("economy-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "economy.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-38-sp06a-history-backed.json"));

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private CampaignSimulation Reload(SaveEnvelope input)
    {
        store.SaveAtomic(FileName, input);
        var saved = store.Load(FileName);
        Assert.Equal(input.Checksum, saved.Checksum);
        var replay = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Equal(input.Checksum, Save(replay).Checksum);
        return replay;
    }

    private void Write(JsonNode input)
    {
        using var file = File.Create(FileName);
        using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, input);
    }

    private void VerifyRecovery()
    {
        byte[] current = File.ReadAllBytes(FileName);
        byte[] backup = File.ReadAllBytes(FileName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(FileName));
        var recovered = store.LoadWithRecovery(FileName);
        Assert.Equal(FileName + ".1", recovered.SourcePath);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(current, File.ReadAllBytes(FileName));
        Assert.Equal(backup, File.ReadAllBytes(FileName + ".1"));
    }

    [Fact]
    public void ExactSchema38KeepsMigrationShipmentAndPendingResettlementWithoutRetroactiveProduction()
    {
        var bytes = Legacy();
        Assert.Equal(31_129, bytes.Length);
        Assert.Equal("145da9223e7d4dd2cc42b0a77d3ba290568f9cf0bf347212dfc668f536e3e4e2",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(38, original.SchemaVersion);
        Assert.Equal("sp06a@69130c5fd97770ea0af55748268caaeda2130071", original.GameVersion);
        Assert.Equal("7a6fd4b0b5c92e5e96e75a6798509e3d3498c33a2ac103b96bb62da0047a6160", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddEconomy(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 39;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 39).Value;
        var schema39 = new SaveMigrationV38ToV39().Migrate((JsonObject)input.DeepClone());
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
        Write(input);
        var before = File.ReadAllBytes(FileName);
        var loaded = store.Load(FileName);
        Assert.Equal(46, loaded.SchemaVersion);
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 38).Value);
        Assert.Single(loaded.Snapshot.Population.Movements);
        Assert.Equal(2, loaded.Snapshot.Population.SeatChanges.Count);
        Assert.Empty(loaded.Snapshot.Economy.Sites);
        Assert.Empty(loaded.Snapshot.Economy.Closings);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(1_100, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(30, Pop.At(sim, Pop.L2).Refugees);
        var pending = Assert.Single(loaded.Snapshot.PendingCommands);
        var resolved = Assert.Single(sim.ResolveTurn());
        Assert.Equal(pending.CommandId, resolved.CausalId);
        Assert.Equal(20, Assert.IsType<PopulationMovedEventPayload>(resolved.Payload).StoresSpent);
        Assert.Empty(sim.ResolveTurn());
        Assert.Equal(1_080, sim.World.Geography.StoresAt(Map.B));
        Assert.Equal(10, Pop.At(sim, Pop.L2).Refugees);
        Assert.Equal(0, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());

        var enabled = Enable(sim, Valley, Port);
        Close(enabled);
        Assert.Equal(1_080, Last(enabled, Pop.L2).OpeningStores);
        Assert.Equal(Last(enabled, Pop.L2), Last(Reload(Save(enabled)), Pop.L2));
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("register")]
    [InlineData("movement")]
    [InlineData("system")]
    [InlineData("state")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("closing")]
    [InlineData("phase")]
    [InlineData("cursor")]
    [InlineData("policy")]
    public void Schema38RequiresItsOwnVocabularyAndCompletePopulationHistory(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "register": snapshot["population"]!["registers"] = null; break;
            case "movement": snapshot["population"]!["movements"]![0]!["request"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = EconomySystem.SystemId, ["version"] = 1 }); break;
            case "state": snapshot["economy"] = null; break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = EconomySystem.PolicyCommand; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = EconomySystem.PolicyEvent; break;
            case "closing": data["diagnosticCommands"]![0]!["commandType"] = EconomySystem.CloseCommand; break;
            case "phase": data["diagnosticEvents"]![0]!["phase"] = (int)ResolutionPhase.Economy; break;
            case "cursor": snapshot["lastEventPhase"] = (int)ResolutionPhase.Economy; break;
            case "policy": data["diagnosticCommands"]![0]!["payload"]!["taxPermille"] = 100; break;
        }
        Write(data);
        VerifyRecovery();
    }

    private static CampaignSimulation Week()
    {
        var sim = Create();
        Close(sim, Policy(sim, Pop.L1, 175, true));
        Close(sim, Policy(sim, Pop.L2, 265), Pop.Order(sim, Pop.Migration(3) with { Action = PopulationAction.Evacuate }));
        return sim;
    }

    [Theory]
    [InlineData("state")]
    [InlineData("started")]
    [InlineData("period")]
    [InlineData("sites")]
    [InlineData("closings")]
    [InlineData("policies")]
    [InlineData("request")]
    [InlineData("version")]
    [InlineData("system")]
    [InlineData("duplicate")]
    [InlineData("false")]
    [InlineData("zero")]
    [InlineData("route")]
    public void CurrentShapeChecksRequiredZeroFalseAndNullableFields(string fault)
    {
        var good = Save(Week());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var econ = snapshot["economy"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == EconomySystem.SystemId)!;
        switch (fault)
        {
            case "state": snapshot.Remove("economy"); break;
            case "period": econ["closings"]![0]!["period"]!.AsObject().Remove("turnIndex"); break;
            case "request": econ["policies"]![0]!["request"] = null; break;
            case "version": version["version"] = 2; break;
            case "system": versions.Remove(version); break;
            case "duplicate": versions.Add(version.DeepClone()); break;
            case "false": econ["policies"]![1]!["request"]!.AsObject().Remove("fundRelief"); break;
            case "zero": econ["closings"]![0]!.AsObject().Remove("reliefPurchased"); break;
            case "route": econ["sites"]![0]!.AsObject().Remove("tradeRouteId"); break;
            default: Assert.True(econ.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("origin")]
    [InlineData("calendar")]
    [InlineData("cursor")]
    [InlineData("receipt")]
    [InlineData("crop")]
    [InlineData("cash")]
    [InlineData("aid")]
    [InlineData("shortage")]
    [InlineData("famine")]
    [InlineData("actor")]
    [InlineData("source")]
    [InlineData("policy")]
    [InlineData("future")]
    [InlineData("stores")]
    [InlineData("profile")]
    public void ANewOuterChecksumCannotMakeAnImpossibleSettlementHistoryValid(string fault)
    {
        var good = Save(Week());
        var snapshot = good.Snapshot;
        var econ = snapshot.Economy;
        var closes = econ.Closings.ToArray();
        var policies = econ.Policies.ToArray();
        switch (fault)
        {
            case "owner": policies[0] = policies[0] with { Request = policies[0].Request with { FactionId = War.B } }; break;
            case "missing": closes = [closes[0]]; break;
            case "extra": closes = [closes[0], closes[1], closes[1]]; break;
            case "origin": econ = econ with { Started = null }; break;
            case "calendar": closes[1] = closes[1] with { Period = closes[0].Period }; break;
            case "cursor": snapshot = snapshot with { LastEventPhase = ResolutionPhase.Commands }; break;
            case "receipt": closes[0] = closes[0] with { Checksum = new string('b', 64) }; break;
            case "crop": closes[1] = closes[1] with { Harvest = closes[1].Harvest + 1 }; break;
            case "cash": closes[1] = closes[1] with { TaxCollected = 0 }; break;
            case "aid": closes[0] = closes[0] with { ReliefPurchased = 100 }; break;
            case "shortage": closes[1] = closes[1] with { Shortfall = 1 }; break;
            case "famine": closes[0] = closes[0] with { DisplacedHouseholds = 1 }; break;
            case "actor": policies[0] = policies[0] with { ActorId = War.CommanderA }; break;
            case "source": policies[1] = policies[1] with { CommandId = policies[0].CommandId }; break;
            case "policy": policies[0] = policies[0] with { Request = policies[0].Request with { FundRelief = false } }; break;
            case "future": policies[1] = policies[1] with { Date = snapshot.Calendar.Date }; break;
            case "stores": snapshot = snapshot with { Geography = snapshot.Geography with
                { Locations = snapshot.Geography.Locations.Select(l => l.StopId == Map.B ? l with { Stores = l.Stores + 1 } : l).ToArray() } }; break;
            case "profile": econ = econ with { Sites = [Valley with { FarmPlots = 19 }, Port] }; break;
        }
        snapshot = snapshot with { Economy = econ with { Policies = policies, Closings = closes } };
        var tampered = good with { DiagnosticCommands = [], DiagnosticEvents = [], Snapshot = snapshot,
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, tampered));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void NeitherASecondCloseNorALateControllerChangeCanFollowTheLastReceipt()
    {
        var original = Week().World.CaptureSnapshot();
        var prior = original.Geography.Locations.Single(l => l.StopId == Map.A);
        var next = prior with { ControllerId = War.B, Occupied = true };
        var map = original.Geography with
        {
            Locations = original.Geography.Locations.Select(l => l == prior ? next : l).ToArray(),
        };
        var transfer = new PopulationSeatChange(new("event:test/late"), original.Calendar.Date, ResolutionPhase.Commands,
            0, PopulationSeat.From(next), 0, null);
        foreach (var item in new[]
        {
            transfer, transfer with { Phase = ResolutionPhase.Economy, Date = original.LastEventDate!.Value, Priority = 10 },
        })
        {
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(original with
            {
                Geography = map, Population = original.Population with { SeatChanges = [item] },
            }));
        }
        var movement = original.Population.Movements.Single();
        var late = movement with
        {
            Date = original.Calendar.Date, CommandId = new("command:test/late"),
            Request = movement.Request with { ExpectedRevision = 1, DestinationRevision = 1 },
            SourcePopulation = 70, DestinationPopulation = 70,
        };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(original with
        {
            Population = original.Population with { Movements = [movement, late] },
        }));
    }

    [Fact]
    public void AQueuedPolicySurvivesTierTransitionsButCannotSpendTwice()
    {
        var live = Create();
        var actor = live.World.Entities.Single().Id;
        var order = Policy(live, Pop.L1, 275, true) with { IssuedDate = live.World.Calendar.Date.AddDays(7) };
        War.Submit(live, order);
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate })
        {
            Close(live, CampaignCommand.Create(new($"command:test/tier{(int)tier}"), actor, live.World.Calendar.Date,
                new ChangeSimulationTierCommandPayload(actor, tier)));
            Assert.Equal(0, live.World.Economy.GetTreasury(War.A));
            live = Reload(Save(live));
            Assert.Equal(order.CommandId, Assert.Single(live.World.CaptureSnapshot().PendingCommands).CommandId);
        }
        var replay = Reload(Save(live));
        Assert.Equal(Close(live), Close(replay));
        Assert.Equal(1, Account(live, Pop.L1).Revision);
        Assert.Single(live.World.Economy.CaptureSnapshot().Policies);
        Assert.True(live.World.Economy.GetTreasury(War.A) > 0);
        var restored = Reload(Save(replay));
        Assert.Equal(Close(live), Close(restored));
        Assert.Equal(Save(live).Checksum, Save(restored).Checksum);
        Assert.Single(restored.World.Economy.CaptureSnapshot().Policies);
    }

    [Fact]
    public void AnAcceptedFutureOrderBecomesStaleAndCancelsAfterRestore()
    {
        var sim = Create();
        var future = Policy(sim, Pop.L1, 425, tag: "later") with { IssuedDate = sim.World.Calendar.Date.AddDays(3) };
        War.Submit(sim, future);
        Close(sim, Policy(sim, Pop.L1, 220));
        var current = Save(sim);
        var pending = Assert.Single(current.Snapshot.PendingCommands);
        var request = Assert.IsType<EconomicPolicyCommandPayload>(pending.Payload);
        foreach (var bad in new[]
        {
            pending with { IssuingActor = War.CommanderA },
            pending with { Payload = request with { TaxPermille = 600 } },
            pending with { Payload = request with { ExpectedRevision = 2 } },
            pending with { Payload = new EconomyCloseCommandPayload(current.Snapshot.Calendar) },
            pending with { Phase = ResolutionPhase.Economy },
        })
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(current.Snapshot with { PendingCommands = [bad] }));
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
            current with { DiagnosticCommands = [pending with { Payload = request with { FundRelief = true } }] }));
        var replay = Reload(current);
        var events = replay.ResolveTurn();
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(events, e => e.CausalId == future.CommandId).Payload);
        Assert.Equal(220, Account(Reload(Save(replay)), Pop.L1).TaxPermille);
    }

    [Fact]
    public void CorruptRetainedEvidenceCannotReplaceAValidSave()
    {
        var saved = Save(Week());
        Reload(saved with { DiagnosticCommands = [] });
        Reload(saved with { DiagnosticCommands = [], DiagnosticEvents = [] });
        var close = saved.DiagnosticEvents.Last();
        var receipt = Assert.IsType<EconomyClosedEventPayload>(close.Payload);
        var policy = saved.DiagnosticEvents.First();
        var request = Assert.IsType<EconomicPolicySetEventPayload>(policy.Payload);
        foreach (var corrupt in new[]
        {
            close with { Priority = 5 }, close with { CausalId = null }, close with { AffectedIds = [] },
            close with { Payload = receipt with { Harvest = 0 } },
            close with { Payload = new CommandCancelledEventPayload("command_invalidated", "cancelled") },
            policy with { Payload = request with { ActorId = War.CommanderB } },
            policy with { Payload = request with { Request = request.Request with { FundRelief = false } } },
        })
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
                saved with { DiagnosticCommands = [], DiagnosticEvents = [corrupt] }));
        var order = saved.DiagnosticCommands[^1];
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
            saved with { DiagnosticCommands = [order with { IssuingActor = War.RulerA }] }));
        Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void MoreThanTwoYearsOfTurnClosingsOutliveBothDiagnosticWindows()
    {
        var live = Week();
        var seed = Save(live).Checksum;
        for (int i = 0; i < CampaignSimulation.DiagnosticLimit + 4; i++)
            live.ResolveTurn();
        var report = Save(live);
        Assert.NotEqual(seed, report.Checksum);
        Assert.DoesNotContain(report.DiagnosticCommands, c => c.Payload is EconomicPolicyCommandPayload);
        Assert.DoesNotContain(report.DiagnosticEvents, e => e.Payload is EconomicPolicySetEventPayload);
        var replay = Reload(report);
        Assert.Equal(2, replay.World.Economy.CaptureSnapshot().Policies.Count);
        Assert.Equal(live.World.Economy.GetTreasury(War.A), replay.World.Economy.GetTreasury(War.A));
        Assert.Equal(Account(live, Pop.L1), Account(replay, Pop.L1));
        Assert.Equal(Account(live, Pop.L2), Account(replay, Pop.L2));
        Assert.Equal(Close(live), Close(replay));
        Assert.Equal(Save(live).Checksum, Save(replay).Checksum);
    }

    [Fact]
    public void SiteDeclarationOrderDoesNotChangeRoundingOrReload()
    {
        var original = Week().World.CaptureSnapshot();
        var reordered = original with { Economy = original.Economy with { Sites = original.Economy.Sites.Reverse().ToArray() } };
        Assert.Equal(SimulationChecksum.Compute(original), SimulationChecksum.Compute(reordered));
        var a = new CampaignSimulation(WorldState.Restore(original));
        var b = new CampaignSimulation(WorldState.Restore(reordered));
        Assert.Equal(Close(a), Close(b));
        Assert.Equal(Save(a).Checksum, Save(b).Checksum);
    }

    [Fact]
    public void AForeignOrUnchangedPendingPolicyCannotBorrowASavedRevision()
    {
        var live = Create();
        var order = Policy(live, Pop.L1) with { IssuedDate = live.World.Calendar.Date.AddDays(7) };
        var policy = Assert.IsType<EconomicPolicyCommandPayload>(order.Payload);
        var snapshot = live.World.CaptureSnapshot();
        foreach (var bad in new[]
        {
            order with { IssuingActor = War.RulerB, Payload = policy with { FactionId = War.B } },
            order with { Payload = policy with { TaxPermille = 0 } },
        })
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with { PendingCommands = [bad] }));

        // A real change of owner invalidates execution, but it must not invalidate a save.
        War.Submit(live, order);
        Close(live, CampaignCommand.Create(new("command:transfer/valley"), live.World.Entities.Single().Id,
            live.World.Calendar.Date, new ChangeControlCommandPayload(Map.A, War.B, null, 500, [], false)));
        var changed = Reload(Save(live));
        Close(changed);
        Close(changed);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(changed.RecentEvents, e => e.CausalId == order.CommandId).Payload);
        Assert.Equal(0, Account(changed, Pop.L1).TaxPermille);
    }

    [Fact]
    public void UnrepresentableClosingDayInDiagnosticsStillAllowsFallbackToBackup()
    {
        var good = Save(Week());
        store.SaveAtomic(FileName + ".1", good);
        var events = good.DiagnosticEvents.ToArray();
        var receipt = Assert.IsType<EconomyClosedEventPayload>(events[^1].Payload);
        events[^1] = events[^1] with { Payload = receipt with { Period = new(new(9999, 12, 31), 1) } };
        Write(JsonSerializer.SerializeToNode(good with { DiagnosticEvents = events }, CanonicalJson.Options)!);
        VerifyRecovery();
    }

    [Fact]
    public void ReservedCloseIdsDoNotDiscardUnrelatedLegacyPendingWork()
    {
        var legacy = JsonNode.Parse(Legacy())!.AsObject();
        var old = legacy.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        var source = old.Snapshot.Entities.Single();
        var command = CampaignCommand.Create(new("command:economy_close/legacy"), source.Id, old.Snapshot.Calendar.Date,
            new AdjustResourcesCommandPayload(source.Id, 0, 0, 1));
        var snapshot = old.Snapshot with { PendingCommands = [command] };
        legacy["snapshot"]!["pendingCommands"] = JsonSerializer.SerializeToNode(snapshot.PendingCommands, CanonicalJson.Options);
        legacy["diagnosticCommands"] = new JsonArray();
        legacy["checksum"] = SimulationChecksum.ComputeForSaveSchema(snapshot, 38).Value;
        Write(legacy);
        var sim = new CampaignSimulation(WorldState.Restore(store.Load(FileName).Snapshot));
        Assert.Equal(command.CommandId, Assert.Single(sim.ResolveTurn()).CausalId);
        Assert.Equal(source.Gold + 1, sim.World.Entities.Single().Gold);
        Assert.False(sim.Submit(command with { IssuedDate = sim.World.Calendar.Date }).IsValid);
    }
}
