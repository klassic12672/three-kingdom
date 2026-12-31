using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.PopulationAction;
using static Simulation.Core.Tests.PopulationDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class PopulationSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("population-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "census.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-37-sp05h-history-backed.json"));

    private static SaveEnvelope Save(CampaignSimulation sim) =>
        SaveEnvelope.Create("test", [], sim, DateTimeOffset.UnixEpoch);

    private CampaignSimulation Reload(SaveEnvelope original)
    {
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

    private void CheckRecovery()
    {
        var bad = File.ReadAllBytes(FileName);
        var backup = File.ReadAllBytes(FileName + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(FileName));
        var result = store.LoadWithRecovery(FileName);
        Assert.Equal(FileName + ".1", result.SourcePath);
        Assert.Equal(46, result.Envelope.SchemaVersion);
        Assert.Equal(bad, File.ReadAllBytes(FileName));
        Assert.Equal(backup, File.ReadAllBytes(FileName + ".1"));
    }

    [Fact]
    public void ExactSchema37PreservesTheEngagementAndExecutesTheAlliedOrderOnce()
    {
        var bytes = Legacy();
        Assert.Equal(65_943, bytes.Length);
        Assert.Equal("244bc86e853cf60535ee34d2ef1cf6b9706ecd41cb673ae3d6859f13ff1487e8",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var before = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(37, before.SchemaVersion);
        Assert.Equal("sp05h@30b6621ca27b54db8d871cdbb0f6d2b71aac3729", before.GameVersion);
        Assert.Equal("c174d25b14447ab25b8fa6ad7d495981abb42bb3072a31eebecb68c85172ddba", before.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddPopulation(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 38;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 38).Value;
        var schema38 = new SaveMigrationV37ToV38().Migrate((JsonObject)input.DeepClone());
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

        Write(input);
        var original = File.ReadAllBytes(FileName);
        var loaded = store.Load(FileName);
        Assert.Equal(before.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 37).Value);
        Assert.Empty(loaded.Snapshot.Population.Registers);
        Assert.Null(loaded.Snapshot.Population.OpenedOn);
        Assert.Equal(8, loaded.DiagnosticEvents.Count);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(WarStatus.Engaged, War.Current(sim).Status);
        var command = Assert.Single(loaded.Snapshot.PendingCommands);
        var decision = Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(command.CommandId, decision.Decision.CommandId);
        Assert.Equal(WarAction.Fight, decision.Decision.Request.Action);
        Assert.Empty(sim.ResolveTurn());
        Assert.Equal(FieldOrder.Fight, War.Current(sim).Parties.Single(p => p.FactionId == War.C).Order);
        Assert.Empty(sim.World.Population.GetLocalityIds());
        Assert.Equal(original, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("population")]
    [InlineData("system")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("checksum")]
    [InlineData("war")]
    [InlineData("group")]
    public void LegacySavesRejectFutureStateAndIncompleteWartimeEvidence(string fault)
    {
        var prior = JsonNode.Parse(Legacy())!.AsObject();
        Write(prior);
        File.Copy(FileName, FileName + ".1");
        var snapshot = prior["snapshot"]!;
        switch (fault)
        {
            case "population": snapshot["population"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = PopulationSystem.SystemId, ["version"] = 1 }); break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = PopulationSystem.CommandType; break;
            case "event": prior["diagnosticEvents"]![0]!["eventType"] = PopulationSystem.EventType; break;
            case "checksum": prior["checksum"] = new string('0', 64); break;
            case "war": snapshot["wars"]!.AsObject().Remove("decisions"); break;
            case "group": snapshot["geography"]!["graph"]!["localities"]![0]!["registeredHouseholds"] = 1; break;
        }
        Write(prior);
        CheckRecovery();
    }

    private static CampaignSimulation Settled()
    {
        var sim = Create();
        Execute(sim, Migration(6) with { Action = Evacuate });
        Execute(sim, new(Settle, War.A, L2, Group, 4, 1));
        return sim;
    }

    [Theory]
    [InlineData("population")]
    [InlineData("registration")]
    [InlineData("duplicate")]
    [InlineData("version")]
    [InlineData("openedOn")]
    [InlineData("registers")]
    [InlineData("movements")]
    [InlineData("seatChanges")]
    [InlineData("groups")]
    [InlineData("refugees")]
    [InlineData("amount")]
    [InlineData("seat")]
    public void CurrentSavesRequireEveryCensusFieldIncludingExplicitZeroes(string fault)
    {
        var original = Save(Settled());
        store.SaveAtomic(FileName + ".1", original);
        var data = JsonSerializer.SerializeToNode(original, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var register = snapshot["population"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == PopulationSystem.SystemId)!;
        switch (fault)
        {
            case "population": snapshot.Remove("population"); break;
            case "registration": versions.Remove(version); break;
            case "duplicate": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "groups": register["registers"]![0]!["groups"] = null; break;
            case "refugees": register["registers"]![0]!["groups"]![0]!.AsObject().Remove("refugeeHouseholds"); break;
            case "amount": register["movements"]![0]!.AsObject().Remove("storesSpent"); break;
            case "seat": register["registers"]![0]!["seat"]!.AsObject().Remove("occupied"); break;
            default: Assert.True(register.Remove(fault)); break;
        }
        Write(data);
        CheckRecovery();
    }

    [Theory]
    [InlineData("count")]
    [InlineData("request")]
    [InlineData("route")]
    [InlineData("actor")]
    [InlineData("amount")]
    [InlineData("stores")]
    [InlineData("source")]
    [InlineData("order")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    [InlineData("owner")]
    [InlineData("future")]
    public void InvalidLedgerIsRejectedEvenWhenRechecksummedWithoutDiagnostics(string fault)
    {
        var envelope = Save(Settled());
        var snapshot = envelope.Snapshot;
        var ledger = snapshot.Population.Movements.ToArray();
        var (first, last) = (ledger[0], ledger[1]);
        switch (fault)
        {
            case "count": ledger[0] = first with { DestinationPopulation = 0 }; break;
            case "request": ledger[1] = last with { Request = last.Request with { Households = 99 } }; break;
            case "route": ledger[0] = first with { Request = first.Request with { RouteId = Map.RoadBc } }; break;
            case "actor": ledger[1] = last with { ActorId = War.RulerB }; break;
            case "amount": ledger[1] = last with { StoresSpent = 0 }; break;
            case "source": ledger[1] = last with { CommandId = first.CommandId }; break;
            case "order": Array.Reverse(ledger); break;
            case "duplicate": ledger = [first, last, last]; break;
            case "missing": ledger = [first]; break;
            case "future": ledger[1] = last with { Date = snapshot.Calendar.Date.AddDays(2) }; break;
            case "owner":
            case "stores":
                var geography = snapshot.Geography;
                snapshot = snapshot with
                {
                    Geography = geography with
                    {
                        Locations = geography.Locations.Select(l => l.StopId != Map.B ? l : fault == "owner"
                            ? l with { ControllerId = War.B } : l with { Stores = l.Stores + 20 }).ToArray(),
                    },
                };
                break;
        }
        snapshot = snapshot with { Population = snapshot.Population with { Movements = ledger } };
        var bad = envelope with { Snapshot = snapshot, DiagnosticCommands = [], DiagnosticEvents = [],
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void FutureMovementAcrossTierChangesAndRestoreSpendsExactlyOnce()
    {
        var sim = Create();
        Execute(sim, Migration() with { Action = Evacuate });
        var proposal = Order(sim, new(Settle, War.A, L2, Group, 2, 1)) with
        {
            IssuedDate = sim.World.Calendar.Date.AddDays(7),
        };
        War.Submit(sim, proposal);
        var entity = sim.World.Entities.Single();
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate })
        {
            War.Submit(sim, CampaignCommand.Create(new($"command:population/tier{(int)tier}"), entity.Id,
                sim.World.Calendar.Date, new ChangeSimulationTierCommandPayload(entity.Id, tier)));
            sim.ResolveTurn();
            sim = Reload(Save(sim));
            Assert.Equal(tier, Assert.Single(sim.World.Entities).Tier);
            Assert.Equal(1_000, sim.World.Geography.StoresAt(Map.B));
            Assert.Equal(10, At(sim, L2).Refugees);
            Assert.Equal(proposal.CommandId, Assert.Single(sim.World.CaptureSnapshot().PendingCommands).CommandId);
        }
        Assert.Equal(proposal.CommandId, Assert.Single(sim.ResolveTurn()).CausalId);
        var loaded = Reload(Save(sim));
        Assert.Empty(loaded.ResolveTurn());
        Assert.Equal(990, loaded.World.Geography.StoresAt(Map.B));
        Assert.Equal(0, At(loaded, L2).Refugees);
        Assert.Equal(140, At(loaded, L1).People + At(loaded, L2).People);
    }

    [Fact]
    public void AQueuedOrderCanBecomeStaleWhileOfflineAndCancelsOnItsOriginalDate()
    {
        var sim = Create();
        var future = Order(sim, Migration(20), "later") with { IssuedDate = sim.World.Calendar.Date.AddDays(3) };
        War.Submit(sim, future);
        Execute(sim, Migration());
        var saved = Save(sim);
        var replay = Reload(saved);
        var cancelled = Assert.Single(replay.ResolveTurn());
        Assert.Equal(future.CommandId, cancelled.CausalId);
        Assert.IsType<CommandCancelledEventPayload>(cancelled.Payload);
        Assert.Equal(90, At(replay, L1).People);
        Assert.Equal(50, At(replay, L2).People);
        var invalid = future with { Payload = Migration(21) };
        var changed = saved.Snapshot with { PendingCommands = [invalid] };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(changed));
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
            saved with { DiagnosticCommands = [invalid] }));
    }

    [Fact]
    public void AcceptedDiagnosticsAreMatchedEvenWhenTheirWindowsHaveDifferentLengths()
    {
        var saved = Save(Settled());
        var order = saved.DiagnosticCommands[^1];
        var outcome = saved.DiagnosticEvents[^1];
        var p = Assert.IsType<PopulationMovedEventPayload>(outcome.Payload);
        Reload(saved with { DiagnosticCommands = [] });
        Reload(saved with { DiagnosticEvents = [], DiagnosticCommands = [] });
        Reload(saved with { DiagnosticCommands = [order] });
        foreach (var changed in new[]
        {
            outcome with { CausalId = null },
            outcome with { AffectedIds = [] },
            outcome with { Payload = p with { StoresSpent = 1 } },
            outcome with { Payload = new CommandCancelledEventPayload("command_invalidated", "cancelled") },
        })
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
            {
                DiagnosticEvents = [saved.DiagnosticEvents[0], changed],
            }));
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
        {
            DiagnosticCommands = [order with { IssuingActor = War.RulerB }],
        }));
        Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void MovementAndStockRecordsSurviveEvictionOfBothDiagnosticWindows()
    {
        var sim = Settled();
        var target = sim.World.Entities.Single().Id;
        for (int i = 0; i < CampaignSimulation.DiagnosticLimit; i++)
            War.Submit(sim, CampaignCommand.Create(new($"command:population/age/{i}"), target, sim.World.Calendar.Date,
                new AdjustResourcesCommandPayload(target, 0, 0, 1)));
        sim.ResolveTurn();
        var saved = Save(sim);
        Assert.DoesNotContain(saved.DiagnosticCommands, c => c.Payload is PopulationCommandPayload);
        Assert.DoesNotContain(saved.DiagnosticEvents, e => e.Payload is PopulationMovedEventPayload);
        var restored = Reload(saved);
        Assert.Equal(980, restored.World.Geography.StoresAt(Map.B));
        Assert.Equal(10, At(restored, L2).Refugees);
        Assert.Equal(2, restored.World.Population.CaptureSnapshot().Movements.Count);
    }

    [Fact]
    public void OpeningOrderAndReadModelsNeverRewriteTheUnderlyingCensus()
    {
        var sim = Settled();
        var snapshot = sim.World.CaptureSnapshot();
        var prior = SimulationChecksum.Compute(snapshot);
        var population = snapshot.Population;
        var reversed = snapshot with { Population = population with { Registers = population.Registers.Reverse().ToArray() } };
        Assert.Equal(prior, SimulationChecksum.Compute(reversed));
        Assert.Equal(prior, SimulationChecksum.Compute(WorldState.Restore(reversed).CaptureSnapshot()));
        Assert.Throws<NotSupportedException>(() => ((IList<PopulationGroup>)population.Registers[0].Groups).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<PopulationGroup>)At(sim, L2).Groups).Clear());
        Assert.Equal(prior, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void PriorLoopOrderIsCancelledOnceWithoutCreatingOrDestroyingStock()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "save-schema-37-sp05h-pending-supply.json"));
        Assert.Equal(10_337, bytes.Length);
        Assert.Equal("d8a6efcf8333166a161be1dc0da820aa0d85ac3564955e779ababa12236a7cec",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Write(JsonNode.Parse(bytes)!);
        var loaded = store.Load(FileName);
        Assert.Equal(46, loaded.SchemaVersion);
        Assert.Equal("bf49522c5e951918bb2087c1be891ffa1c05a537768e82571333671ee9e902b1",
            SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 37).Value);
        var prior = Assert.Single(loaded.Snapshot.PendingCommands);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        var cancellation = Assert.Single(sim.ResolveTurn());
        Assert.Equal(prior.CommandId, cancellation.CausalId);
        Assert.Equal("supply_loop", Assert.IsType<CommandCancelledEventPayload>(cancellation.Payload).ReasonCode);
        Assert.Equal(13_000, sim.World.Geography.Locations.Sum(l => l.Stores));
        Assert.Empty(Reload(Save(sim)).ResolveTurn());
    }

    private static CampaignCommand Transfer(CampaignSimulation sim) => CampaignCommand.Create(
        new("command:population/normal_transfer"), sim.World.Entities.Single().Id, sim.World.Calendar.Date,
        new SupplyOrderPayload(War.A, Map.A, Map.B, [Map.RoadAb], TransportMode.Foot, 100));

    [Fact]
    public void SeparateDaysDisambiguateAReusedGeographicEventId()
    {
        var sim = Create();
        for (int day = 0; day < 2; day++)
        {
            War.Submit(sim, Transfer(sim));
            Assert.IsType<SupplyTransferredEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }
        var good = Save(sim);
        Assert.Equal(good.DiagnosticEvents.First().EventId, good.DiagnosticEvents.Last().EventId);
        Assert.NotEqual(good.DiagnosticEvents.First().ResolutionDate, good.DiagnosticEvents.Last().ResolutionDate);
        var restored = Reload(good);
        Assert.Equal(9_800, restored.World.Geography.StoresAt(Map.A));
        Assert.Equal(1_200, restored.World.Geography.StoresAt(Map.B));
        var event2 = good.DiagnosticEvents.Last();
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, good with
        {
            DiagnosticEvents = [event2 with { Priority = 1 }],
        }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AOneSidedTransferFailsEvenAfterAllCommandDiagnosticsExpire(bool omitSource)
    {
        var sim = Create();
        War.Submit(sim, Transfer(sim));
        sim.ResolveTurn();
        var good = Save(sim);
        var pop = good.Snapshot.Population;
        Assert.Equal(2, pop.SeatChanges.Count);
        var missing = omitSource ? Map.A : Map.B;
        var map = good.Snapshot.Geography;
        var altered = good.Snapshot with
        {
            Population = pop with { SeatChanges = pop.SeatChanges.Where(c => c.Seat.StopId != missing).ToArray() },
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == missing
                    ? l with { Stores = omitSource ? 10_000 : 1_000 } : l).ToArray(),
            },
        };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, good with
        {
            Snapshot = altered, Checksum = SimulationChecksum.Compute(altered).Value, DiagnosticCommands = [], DiagnosticEvents = [],
        }));
        var removed = Create().World.CaptureSnapshot() with { Calendar = good.Snapshot.Calendar };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, good with
        {
            Snapshot = removed, Checksum = SimulationChecksum.Compute(removed).Value,
        }));
    }

    [Fact]
    public void OnlyOneCensusSeatAlongASupplyRouteStillTracksItsOwnDebit()
    {
        var world = Create().World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(world with
        {
            Population = world.Population with { Registers = [world.Population.Registers[0]] },
        }));
        War.Submit(sim, Transfer(sim));
        sim.ResolveTurn();
        var saved = Save(sim);
        var change = Assert.Single(saved.Snapshot.Population.SeatChanges);
        Assert.Equal(-100, change.SupplyDelta);
        Assert.Equal(9_900, Reload(saved).World.Population.GetSeat(L1)!.Stores);
        Assert.Throws<NotSupportedException>(() => ((IList<EntityId>)change.Shipment!.RouteIds).Clear());
        var altered = saved.Snapshot with
        {
            Population = saved.Snapshot.Population with
            {
                SeatChanges = [change with { Shipment = change.Shipment! with { RouteIds = [Map.RoadBc] } }],
            },
        };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(altered));
    }

    [Fact]
    public void RejectionDoesNotConfirmAnUnseenHouseholdOrRegister()
    {
        var sim = Create();
        ValidationIssue Probe(EntityId actor, EntityId locality, EntityId group)
        {
            var order = Order(sim, new(Settle, War.A, locality, group, 1, 0)) with { IssuingActor = actor };
            return Assert.Single(sim.Submit(order).Issues);
        }
        var missing = new EntityId("population:test/unknown");
        Assert.Equal(Probe(War.RulerB, L1, Group), Probe(War.RulerB, L1, missing));
        Assert.Equal(Probe(War.RulerB, L1, Group), Probe(War.RulerB, new("locality:test/unknown"), Group));
        Assert.Equal(Probe(War.RulerA, L1, GroupB), Probe(War.RulerA, L1, missing));
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
    }

    [Fact]
    public void InvalidChangesCannotQueueAtACensusSeatOrCorruptTheNextSave()
    {
        var sim = Create();
        var valid = new ChangeControlCommandPayload(Map.B, War.B, null, 500, [], true);
        foreach (var invalid in new[]
        {
            valid with { ControllerId = default(EntityId) }, valid with { LegalAppointeeId = default(EntityId) },
            valid with { Claims = [new(War.A, (ClaimStrength)88, "claim")] },
            valid with { Claims = [null!] }, valid with { Claims = null! },
        })
        {
            var command = CampaignCommand.Create(new("command:population/bad_owner"),
                sim.World.Entities.Single().Id, sim.World.Calendar.Date, invalid);
            Assert.False(sim.Submit(command).IsValid);
        }
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Empty(sim.World.Population.CaptureSnapshot().SeatChanges);
        var restored = Reload(Save(sim));
        Assert.Equal(140, restored.World.Population.GetLocalityIds().Sum(id => At(restored, id).People));
    }

    [Fact]
    public void MalformedSupplyCannotEnterTheRegisterOrPoisonDiagnostics()
    {
        var sim = Create();
        var order = Transfer(sim);
        var request = Assert.IsType<SupplyOrderPayload>(order.Payload);
        foreach (var invalid in new[]
        {
            request with { FactionId = default }, request with { RouteIds = null! },
            request with { RouteIds = [default] },
        })
            Assert.False(sim.Submit(order with { Payload = invalid }).IsValid);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Reload(Save(sim));
    }

    [Fact]
    public void ASubmittedRouteCannotBeRewrittenByTheCaller()
    {
        var sim = Create();
        var order = Transfer(sim);
        var routes = new[] { Map.RoadAb };
        var request = (SupplyOrderPayload)order.Payload;
        War.Submit(sim, order with { Payload = request with { RouteIds = routes } });
        routes[0] = Map.RoadBc;
        var sent = Assert.IsType<SupplyTransferredEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(Map.RoadAb, Assert.Single(sent.RouteIds));
        Assert.Equal(9_900, Reload(Save(sim)).World.Geography.StoresAt(Map.A));
    }
}
