using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.ConstructionDecisionTests;
using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ConstructionSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("construction-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "construction.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-40-sp06c-history-backed.json"));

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
    public void Schema40KeepsTheHereditaryGrantAndSpendsPendingInvestmentOnce()
    {
        var bytes = Legacy();
        Assert.Equal(43_689, bytes.Length);
        Assert.Equal("81768ee0672c6d8b8d7f38552a5a6fff1f96264839461e35aff1eb7812b6eaad",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(40, original.SchemaVersion);
        Assert.Equal("sp06c@19a9a4b0979391dfb41b2c2137f1d6ea87cad8ed", original.GameVersion);
        Assert.Equal("bda76ee352468d4e410f7ee7305edec2ffffdc8f709dece88c9a4ef2f5211b48", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddConstruction(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 41;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 41).Value;
        var schema41 = new SaveMigrationV40ToV41().Migrate((JsonObject)input.DeepClone());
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
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 40).Value);
        Assert.Empty(loaded.Snapshot.Construction.Sites);
        Assert.Null(loaded.Snapshot.Construction.Started);
        Assert.Equal(4, loaded.Snapshot.Economy.Closings.Count);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.True(Admin.Seat(sim).Mandate.Grant!.Hereditary);
        Assert.Equal(10, sim.World.Administration.GetBalance(War.CommanderA));
        var pending = Assert.Single(loaded.Snapshot.PendingCommands);
        var closed = Econ.Close(sim);
        Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(23, closed.TaxCollected);
        Assert.Equal("2a4e0fb7a74a211b0abcfa5ad27a53686053d1948cbd482661ff5ef74e4a87f1", closed.Checksum);
        Assert.Equal(7, sim.World.Administration.GetBalance(War.CommanderA));
        Assert.Equal(50, Admin.Seat(sim).Mandate.Cooperation);
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());

        var enabled = Enable(sim, new ConstructionSite(Pop.L1, [CountyOffice], true));
        Decide(enabled, Build, Irrigation);
        var replay = Reload(Save(enabled));
        Assert.Equal(Econ.Close(enabled), Econ.Close(replay));
        Assert.Equal(Save(enabled).Checksum, Save(replay).Checksum);
        Assert.Equal(50, Admin.Seat(replay).Mandate.Cooperation);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("registration")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("building")]
    [InlineData("project")]
    [InlineData("status")]
    [InlineData("decision")]
    [InlineData("checksum")]
    public void MigrationRejectsInjectedProjectsAndIncompleteCivilEvidence(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["construction"] = null; break;
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = ConstructionSystem.SystemId, ["version"] = 1 }); break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = ConstructionSystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = ConstructionSystem.EventType; break;
            case "building": data["diagnosticCommands"]![0]!["payload"]!["buildingId"] = null; break;
            case "project": data["diagnosticCommands"]![0]!["payload"]!["projectId"] = null; break;
            case "status": snapshot["administration"]!["openingStatus"] = null; break;
            case "decision": snapshot["administration"]!["decisions"]![0]!["result"] = null; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
        }
        Write(data);
        VerifyRecovery();
    }

    private static CampaignSimulation Queued()
    {
        var sim = Create(true, true, CountyOffice);
        Decide(sim, Build, Irrigation);
        Decide(sim, Build, MarketHall);
        Assert.Equal(14, Seat(sim).Queue[0].WorkDone);
        Assert.Equal(2, Seat(sim).Queue.Count);
        return sim;
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("started")]
    [InlineData("clock")]
    [InlineData("sites")]
    [InlineData("decisions")]
    [InlineData("availabilityChanges")]
    [InlineData("existing")]
    [InlineData("authorized")]
    [InlineData("request")]
    [InlineData("project")]
    [InlineData("revision")]
    [InlineData("priority")]
    public void RecoveryChecksCompleteConstructionShapeBeforeReplaying(string fault)
    {
        var good = Save(Queued());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == ConstructionSystem.SystemId)!;
        var works = snapshot["construction"]!.AsObject();
        var entry = works["decisions"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("construction"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "clock": works["started"]!.AsObject().Remove("turnIndex"); break;
            case "existing": works["sites"]![0]!.AsObject().Remove("existing"); break;
            case "authorized": works["sites"]![0]!.AsObject().Remove("authorized"); break;
            case "request": entry.Remove("request"); break;
            case "project": entry["request"]!.AsObject().Remove("projectId"); break;
            case "revision": entry["request"]!.AsObject().Remove("expectedRevision"); break;
            case "priority": entry.Remove("priority"); break;
            default: Assert.True(works.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Theory]
    [InlineData("funds")]
    [InlineData("calendar")]
    [InlineData("owner")]
    [InlineData("actor")]
    [InlineData("kind")]
    [InlineData("date")]
    [InlineData("priority")]
    [InlineData("project")]
    [InlineData("revision")]
    [InlineData("order")]
    [InlineData("receipt")]
    [InlineData("extra")]
    [InlineData("missing")]
    [InlineData("opening")]
    public void ARechecksummedSaveCannotChangeAnOrderOrRecoverSpentResources(string fault)
    {
        var good = Save(Queued());
        var snapshot = good.Snapshot;
        var works = snapshot.Construction;
        var orders = works.Decisions.ToArray();
        var p = orders[0];
        switch (fault)
        {
            case "funds": snapshot = snapshot with { Geography = snapshot.Geography with
                { Locations = snapshot.Geography.Locations.Select(l => l.StopId == Map.A ? l with { Stores = l.Stores + 14 } : l).ToArray() } }; break;
            case "calendar": works = works with { Started = snapshot.Calendar }; break;
            case "owner": orders[0] = p with { Request = p.Request with { FactionId = War.B } }; break;
            case "actor": orders[0] = p with { ActorId = War.CommanderA }; break;
            case "kind": orders[0] = p with { Request = p.Request with { Kind = CountyOffice } }; break;
            case "date": orders[0] = p with { Date = snapshot.Calendar.Date }; break;
            case "priority": orders[0] = p with { Priority = -1 }; break;
            case "project": orders[0] = p with { ProjectId = orders[1].ProjectId }; break;
            case "revision": orders[0] = p with { Revision = 999 }; break;
            case "order": Array.Reverse(orders); break;
            case "receipt": snapshot = snapshot with { Economy = snapshot.Economy with
                { Closings = [.. snapshot.Economy.Closings.SkipLast(1), snapshot.Economy.Closings[^1] with
                    { Checksum = new string('0', 64) }] } }; break;
            case "extra": orders = [.. orders, orders[1]]; break;
            case "missing": orders = [orders[0]]; break;
            case "opening": works = works with { Sites = [new(Pop.L1, [CountyOffice, MarketHall], true)] }; break;
        }
        snapshot = snapshot with { Construction = works with { Decisions = orders } };
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpeningCannotAuthorizeAnOccupiedOrUncontrolledSeat(bool occupied)
    {
        var sim = Admin.Create();
        var original = sim.World.Geography.WarSeat(Map.A);
        Econ.Close(sim, CampaignCommand.Create(new("command:works/lost"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new ChangeControlCommandPayload(Map.A, occupied ? War.B : null,
                original.LegalAppointeeId, original.LocalAcceptance, original.Claims, occupied)));
        var site = new ConstructionSite(Pop.L1, [CountyOffice], true);
        Assert.Throws<SimulationValidationException>(() => Enable(sim, site));
        var suspended = Enable(sim, site with { Authorized = false });
        Assert.False(Seat(Reload(Save(suspended))).Authorized);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingOrdersNeedAnExecutiveWhoHeldOfficeDuringThatRevision(bool prior)
    {
        var ready = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var economy = Econ.Enable(Pop.Open(ready), Econ.Valley, Econ.Port);
        var civil = AdministrationWorldSnapshot.Open(economy.World, [new(Pop.L1)], [new(Crisis.Gatekeeper, 800, 900)]);
        var sim = new CampaignSimulation(WorldState.Restore(economy.World.CaptureSnapshot() with { Administration = civil }));
        var site = new ConstructionSite(Pop.L1, [], false);
        if (prior) sim = Enable(sim, site);
        var original = CampaignCommand.Create(new("command:works/deposed"), War.RulerA, sim.World.Calendar.NextTurn().Date,
            new ConstructionCommandPayload(Authorize, War.A, Pop.L1, 0));
        if (prior) War.Submit(sim, original);
        Econ.Close(sim, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch));
        Assert.Equal(Crisis.Leader, sim.World.Wars.GetExecutive(War.A));
        if (!prior)
        {
            sim = Enable(sim, site);
            Assert.False(sim.Submit(original).IsValid);
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(
                sim.World.CaptureSnapshot() with { PendingCommands = [original] }));
            return;
        }
        var replay = Reload(Save(sim));
        var result = Assert.Single(replay.ResolveTurn(), x => x.CausalId == original.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(result.Payload);
        Assert.False(Seat(replay).Authorized);
    }

    [Fact]
    public void ANewSiteCannotHaveOrdersFromAnAlreadyCapturedExecutive()
    {
        var sim = Admin.Create();
        Econ.Close(sim, CampaignCommand.Create(new("command:works/prisoner"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(new EnterCharacterCustodyAction(
                War.RulerA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB))));
        var enabled = Enable(sim, new ConstructionSite(Pop.L1, [], false));
        Econ.Close(enabled);
        var original = Order(enabled, Authorize);
        Assert.False(enabled.Submit(original).IsValid);
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(
            enabled.World.CaptureSnapshot() with { PendingCommands = [original] }));
    }

    [Fact]
    public void OnlyRemainingDaysCanContributeWorkToALateBuildOrResumption()
    {
        var sim = Create();
        var lastDay = sim.World.Calendar.CurrentTurnDays().Last();
        War.Submit(sim, Order(sim, Build, CountyOffice) with { IssuedDate = lastDay });
        sim = Reload(Save(sim));
        Econ.Close(sim);
        Assert.Equal(2, Report(sim).WorkerDays);
        Assert.Equal(2, Assert.Single(Seat(sim).Queue).WorkDone);
        Decide(sim, Suspend);
        Assert.Equal(0, Report(sim).WorkerDays);
        var restart = Order(sim, Authorize) with { IssuedDate = sim.World.Calendar.CurrentTurnDays().Last() };
        Econ.Close(sim, restart);
        Assert.Equal(2, Report(sim).WorkerDays);
        Assert.Equal(4, Assert.Single(Seat(Reload(Save(sim))).Queue).WorkDone);
    }

    [Fact]
    public void ANewAdministratorCannotAssignLabourBeforeAcceptingThePost()
    {
        var sim = Create(appointed: false);
        Decide(sim, Build, CountyOffice);
        Admin.Decide(sim, War.RulerA, AdministrationAction.Nominate, War.CommanderA);
        var late = Admin.Order(sim, War.CommanderA, AdministrationAction.Accept) with
        {
            IssuedDate = sim.World.Calendar.CurrentTurnDays().Last(),
        };
        Econ.Close(sim, late);
        Assert.Equal(2, Report(sim).WorkerDays);
        Assert.Equal(2, Assert.Single(Seat(Reload(Save(sim))).Queue).WorkDone);
    }

    [Fact]
    public void FutureCancellationSurvivesCompletionAndCannotCancelADifferentProject()
    {
        var sim = Create();
        var build = Decide(sim, Build, CountyOffice);
        var old = Order(sim, Cancel, project: build.ProjectId) with { IssuedDate = sim.World.Calendar.NextTurn().Date };
        War.Submit(sim, old);
        Econ.Close(sim);
        Assert.Empty(Seat(sim).Queue);
        var resumed = Reload(Save(sim));
        var next = Order(resumed, Build, MarketHall);
        Econ.Close(resumed, next);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(resumed.RecentEvents, e => e.CausalId == old.CommandId).Payload);
        Assert.Equal(MarketHall, Assert.Single(Seat(Reload(Save(resumed))).Queue).Kind);
    }

    [Fact]
    public void PendingOrdersRequireShapeIdentityAndAReachableQueue()
    {
        var sim = Create();
        var order = Order(sim, Build, CountyOffice);
        var r = Assert.IsType<ConstructionCommandPayload>(order.Payload);
        foreach (var bad in new[]
        {
            order with { Phase = ResolutionPhase.StartOfDay }, order with { IssuingActor = War.CommanderA },
            order with { CommandId = EconomySystem.CloseId(sim.World.Calendar.Date) },
            order with { CommandId = new("command:war_review/forged") },
            order with { Payload = r with { ExpectedRevision = 10 } },
            order with { Payload = r with { Kind = MarketHall } },
            order with { Payload = r with { FactionId = War.B } },
        })
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(
                sim.World.CaptureSnapshot() with { PendingCommands = [bad] }));
        War.Submit(sim, order);
        var saved = Save(sim);
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
            saved with { DiagnosticCommands = [order with { Priority = 1 }] }));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void QueueAndMaterialsSurviveTierChangesWithoutRepeatingWork()
    {
        var sim = Queued();
        var actor = sim.World.Entities.Single().Id;
        var expected = Seat(sim).Queue[0].ProjectId;
        var pending = Order(sim, Suspend) with { IssuedDate = sim.World.Calendar.Date.AddDays(7) };
        War.Submit(sim, pending);
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate })
        {
            Econ.Close(sim, CampaignCommand.Create(new($"command:test/works/{(int)tier}"), actor, sim.World.Calendar.Date,
                new ChangeSimulationTierCommandPayload(actor, tier)));
            var restored = Reload(Save(sim));
            Assert.Equal(tier, restored.World.Entities.Single().Tier);
            Assert.Equal(Report(sim), Report(restored));
            Assert.Equal(Seat(sim).Queue.ToArray(), Seat(restored).Queue.ToArray());
            Assert.Equal(sim.World.Geography.StoresAt(Map.A), restored.World.Geography.StoresAt(Map.A));
            Assert.Equal(pending.CommandId, Assert.Single(restored.World.CaptureSnapshot().PendingCommands).CommandId);
            sim = restored;
        }
        Assert.Equal(expected, Report(sim).CompletedProjectId);
        Assert.Equal(1, Report(sim).Materials);
        var cancelled = Assert.Single(sim.ResolveTurn(), e => e.CausalId == pending.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Equal(6, Assert.Single(Seat(sim).Queue).WorkDone);
        Assert.True(Facility(sim, Irrigation).Operational);
        var replay = Reload(Save(sim));
        Assert.Equal(Econ.Close(sim), Econ.Close(replay));
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
    }

    [Fact]
    public void DiagnosticWindowsCannotChangeProjectsOrInventCancellations()
    {
        var saved = Save(Queued());
        Reload(saved with { DiagnosticCommands = [], DiagnosticEvents = [] });
        Reload(saved with { DiagnosticCommands = [] });
        var item = saved.DiagnosticEvents.First(e => e.Payload is ConstructionDecidedEventPayload);
        var decision = Assert.IsType<ConstructionDecidedEventPayload>(item.Payload);
        foreach (var wrong in new[]
        {
            item with { Priority = -1 }, item with { AffectedIds = [] }, item with { CausalId = null },
            item with { Payload = decision with { ProjectId = new("construction:fake/one") } },
            item with { Payload = new CommandCancelledEventPayload("command_invalidated", "cancelled") },
        })
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
                saved with { DiagnosticEvents = [wrong], DiagnosticCommands = [] }));
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
        {
            DiagnosticEvents = saved.DiagnosticEvents.Where(e => e.EventId != item.EventId).ToArray(),
        }));
        Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void DormantWorkOutlivesBothDiagnosticWindowsAndResumesFromItsActualProgress()
    {
        var sim = Create(true, true, CountyOffice);
        Decide(sim, Build, Irrigation);
        var queued = Assert.Single(Seat(sim).Queue);
        Decide(sim, Suspend);
        var target = sim.World.Entities.Single().Id;
        for (int i = 0; i < CampaignSimulation.DiagnosticLimit; i++)
            War.Submit(sim, CampaignCommand.Create(new($"command:works/age/{i}"), target, sim.World.Calendar.Date,
                new AdjustResourcesCommandPayload(target, 0, 0, 1)));
        Econ.Close(sim);
        var saved = Save(sim);
        Assert.DoesNotContain(saved.DiagnosticCommands, c => c.Payload is ConstructionCommandPayload);
        Assert.DoesNotContain(saved.DiagnosticEvents, e => e.Payload is ConstructionDecidedEventPayload);
        var restored = Reload(saved);
        Assert.Equal(queued, Assert.Single(Seat(restored).Queue));
        Assert.Equal(0, Report(restored).Materials);
        Decide(restored, Authorize);
        Assert.Equal(queued.WorkDone + Report(restored).WorkerDays, Assert.Single(Seat(restored).Queue).WorkDone);
        Assert.True(Report(restored).WorkerDays > 0);
    }

    [Fact]
    public void ReorderingSitesAndOpeningBuildingsDoesNotRewriteTheResult()
    {
        var sim = Admin.Create();
        Admin.Appoint(sim);
        sim = Enable(sim, new(Pop.L1, [MarketHall, CountyOffice, Irrigation], true), new(Pop.L2, [CountyOffice], true));
        Econ.Close(sim);
        var original = sim.World.CaptureSnapshot();
        var current = original.Construction;
        var alternate = original with { Construction = current with
        {
            Sites = current.Sites.Reverse().Select(site => site with { Existing = site.Existing.Reverse().ToArray() }).ToArray(),
        } };
        Assert.Equal(SimulationChecksum.Compute(original), SimulationChecksum.Compute(alternate));
        var replay = new CampaignSimulation(WorldState.Restore(alternate));
        Assert.Equal(Econ.Close(sim), Econ.Close(replay));
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
    }

    [Fact]
    public void EarlierMandateCanQueueAnOrderBeforeCaptureButCannotExecuteItWhileCaptive()
    {
        var sim = Create();
        var old = Order(sim, Build, CountyOffice) with { IssuedDate = sim.World.Calendar.Date.AddDays(7) };
        War.Submit(sim, old);
        var seizure = CampaignCommand.Create(new("command:works/seizure"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(new EnterCharacterCustodyAction(
                War.RulerA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB)));
        Econ.Close(sim, seizure);
        Econ.Close(sim);
        var saved = Save(sim);
        var custody = Assert.Single(saved.Snapshot.Construction.AvailabilityChanges);
        Assert.False(custody.Available);
        var damaged = saved.Snapshot with { Construction = saved.Snapshot.Construction with { AvailabilityChanges = [] } };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
        {
            Snapshot = damaged, Checksum = SimulationChecksum.Compute(damaged).Value,
            DiagnosticEvents = [], DiagnosticCommands = [],
        }));
        var replay = Reload(saved);
        var cancelled = Assert.Single(replay.ResolveTurn(), e => e.CausalId == old.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Empty(Seat(replay).Queue);
        Assert.True(replay.World.Characters.TryGetCharacterProfile(War.RulerA, out var captive));
        var free = CampaignCommand.Create(new("command:works/free"), CharacterConditionSystem.AuthoritativeActorId,
            replay.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ReleaseCharacterCustodyAction(War.RulerA, captive.Condition)));
        Econ.Close(replay, free);
        Decide(replay, Build, CountyOffice);
        var restored = Reload(Save(replay));
        Assert.Equal(2, restored.World.Construction.CaptureSnapshot().AvailabilityChanges.Count);
        Assert.Equal(6, Assert.Single(Seat(restored).Queue).WorkDone);
    }
}
