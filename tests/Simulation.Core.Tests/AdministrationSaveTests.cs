using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.AdministrationDecisionTests;
using static Simulation.Core.AdministrationAction;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class AdministrationSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("administration-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "administration.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-39-sp06b-history-backed.json"));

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
    public void ExactSchema39KeepsPastReceiptsAndRunsThePendingFiscalOrderOnce()
    {
        var bytes = Legacy();
        Assert.Equal(32_963, bytes.Length);
        Assert.Equal("bc1913b2ab66735ff881e0a560b955a7e2f138fb71342b3c36592351e43437df",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(39, original.SchemaVersion);
        Assert.Equal("sp06b@24ea9a65a60eb9848c7e1d4adaf7cee3f1a84052", original.GameVersion);
        Assert.Equal("d82c9376fc9e60b8c1817dfd2404f8df87878985cdec01dbb32b83686afa63e1", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddAdministration(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 40;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 40).Value;
        var schema40 = new SaveMigrationV39ToV40().Migrate((JsonObject)input.DeepClone());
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
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(loaded.Snapshot, 39).Value);
        Assert.Empty(loaded.Snapshot.Administration.Sites);
        Assert.Null(loaded.Snapshot.Administration.Started);
        var sim = new CampaignSimulation(WorldState.Restore(loaded.Snapshot));
        Assert.Equal(2, loaded.Snapshot.Economy.Closings.Count);
        Assert.Equal(70, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(1_750_000, Econ.Account(sim, Pop.L1).HarvestRemainder);
        var pending = Assert.Single(loaded.Snapshot.PendingCommands);
        var closed = Econ.Close(sim);
        Assert.Equal(44, closed.TaxCollected);
        Assert.Equal("b69c4d5c1971649ff3e92e33fe517a3910a58659b789237c0cf536a462542b7c", closed.Checksum);
        Assert.Equal(114, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(240, Econ.Account(sim, Pop.L1).TaxPermille);
        Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId);
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());

        var enabled = Open(sim.World.CaptureSnapshot());
        Appoint(enabled);
        var restored = Reload(Save(enabled));
        Assert.Equal(Seat(enabled), Seat(restored));
        Assert.Equal(Econ.Close(enabled), Econ.Close(restored));
        Assert.Equal(Save(enabled).Checksum, Save(restored).Checksum);
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("state")]
    [InlineData("registration")]
    [InlineData("pending")]
    [InlineData("diagnostic")]
    [InlineData("receipt")]
    [InlineData("policy")]
    [InlineData("status")]
    public void Schema39RequiresTheOldFiscalStateAndRejectsNewVocabulary(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "state": snapshot["administration"] = null; break;
            case "registration": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = AdministrationSystem.SystemId, ["version"] = 1 }); break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = AdministrationSystem.CommandType; break;
            case "diagnostic": data["diagnosticEvents"]![0]!["eventType"] = AdministrationSystem.EventType; break;
            case "receipt": snapshot["economy"]!["closings"]![0]!["period"] = null; break;
            case "policy": snapshot["economy"]!["policies"]![0]!["request"] = null; break;
            case "status": data["diagnosticCommands"]![0]!["payload"]!["openingStatus"] = new JsonArray(); break;
        }
        Write(data);
        VerifyRecovery();
    }

    private static CampaignSimulation Funded()
    {
        var sim = Create();
        Appoint(sim);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        Decide(sim, War.RulerA, Grant, kind: GrantKind.Personal, hereditary: true);
        Econ.Close(sim, Econ.Policy(sim, Pop.L1, 275) with { IssuingActor = War.CommanderA });
        Econ.Close(sim);
        Assert.True(sim.World.Administration.GetBalance(War.CommanderA) >= AdministrationSystem.InvestmentCost);
        return sim;
    }

    [Theory]
    [InlineData("state")]
    [InlineData("started")]
    [InlineData("registration")]
    [InlineData("repeat")]
    [InlineData("contract")]
    [InlineData("sites")]
    [InlineData("officers")]
    [InlineData("openingEstates")]
    [InlineData("openingStatus")]
    [InlineData("changes")]
    [InlineData("decisions")]
    [InlineData("office")]
    [InlineData("grant")]
    [InlineData("delegated")]
    [InlineData("service")]
    [InlineData("carry")]
    public void CurrentSaveRequiresACompleteRegisterAndExplicitEmptyOrZeroValues(string fault)
    {
        var good = Save(Funded());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == AdministrationSystem.SystemId)!;
        var civil = snapshot["administration"]!.AsObject();
        var accepted = civil["decisions"]![1]!["result"]!;
        switch (fault)
        {
            case "state": snapshot.Remove("administration"); break;
            case "registration": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "contract": version["version"] = 2; break;
            case "office": accepted.AsObject().Remove("appointment"); break;
            case "grant": accepted.AsObject().Remove("grant"); break;
            case "delegated": accepted["appointment"]!.AsObject().Remove("delegated"); break;
            case "service": civil["openingStatus"]![0]!.AsObject().Remove("serviceFactionId"); break;
            case "carry": accepted.AsObject().Remove("cooperation"); break;
            default: Assert.True(civil.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    private void Reject(SaveEnvelope good, WorldSnapshot snapshot)
    {
        var bad = good with
        {
            Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value,
            DiagnosticCommands = [], DiagnosticEvents = [],
        };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
        Assert.False(File.Exists(FileName));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("status")]
    [InlineData("competence")]
    [InlineData("controller")]
    [InlineData("actor")]
    [InlineData("revision")]
    [InlineData("result")]
    [InlineData("date")]
    [InlineData("delegation")]
    [InlineData("kind")]
    [InlineData("inheritance")]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("fictitious")]
    public void RechecksummedInvalidRulingsCannotRedirectOrCreateRevenue(string fault)
    {
        var good = Save(Funded());
        var snapshot = good.Snapshot;
        var civil = snapshot.Administration;
        var decisions = civil.Decisions.ToArray();
        var appointment = decisions[1];
        var grant = decisions[3];
        switch (fault)
        {
            case "owner": civil = civil with
                { OpeningEstates = [civil.OpeningEstates[0] with { OwnerCharacterId = Heir }] }; break;
            case "status": civil = civil with { OpeningStatus = civil.OpeningStatus.Skip(1).ToArray() }; break;
            case "competence": civil = civil with
                { Officers = civil.Officers.Select(p => p.CharacterId == Heir ? p with { Competence = 900 } : p).ToArray() }; break;
            case "controller": decisions[0] = decisions[0] with
                { Request = decisions[0].Request with { FactionId = War.B } }; break;
            case "actor": decisions[1] = appointment with { ActorId = War.RulerA }; break;
            case "revision": decisions[1] = appointment with
                { Request = appointment.Request with { ExpectedRevision = 0 } }; break;
            case "result": decisions[1] = appointment with { Result = appointment.Result with { Cooperation = 50 } }; break;
            case "date": decisions[1] = appointment with { Date = snapshot.Calendar.Date }; break;
            case "delegation": decisions[2] = decisions[2] with { Result = decisions[2].Result with
                { Appointment = decisions[2].Result.Appointment! with { Delegated = false } } }; break;
            case "kind": decisions[3] = grant with { Request = grant.Request with { Kind = GrantKind.Tributary } }; break;
            case "inheritance": decisions[3] = grant with
                { Result = grant.Result with { Grant = grant.Result.Grant! with { Hereditary = false } } }; break;
            case "missing": decisions = decisions.Take(3).ToArray(); break;
            case "duplicate": decisions = [.. decisions, grant]; break;
            case "fictitious":
                var day = civil.Started!.Value.Date;
                var official = civil.OpeningStatus.Single(s => s.CharacterId == Alternate);
                civil = civil with { Changes =
                [
                    new(new("event:test/fake_capture"), day, ResolutionPhase.Commands, 1,
                        [official with { Availability = CivilAvailability.Unavailable }], []),
                    new(new("event:test/fake_release"), day, ResolutionPhase.Commands, 2, [official], []),
                ] };
                break;
        }
        Reject(good, snapshot with { Administration = civil with { Decisions = decisions } });
    }

    [Fact]
    public void ADelegatedRateAndAWithdrawalOfAuthorityRemainOrderedAcrossTierChanges()
    {
        var sim = Funded();
        var synthetic = sim.World.Entities.Single();
        var due = sim.World.Calendar.Date.AddDays(7);
        var recall = Order(sim, War.RulerA, Recall) with { IssuedDate = due, Priority = -1 };
        var rate = Econ.Policy(sim, Pop.L1, 200) with { IssuingActor = War.CommanderA, IssuedDate = due };
        War.Submit(sim, recall);
        War.Submit(sim, rate);
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate })
        {
            Econ.Close(sim, CampaignCommand.Create(new($"command:test/tier{(int)tier}"), synthetic.Id,
                sim.World.Calendar.Date, new ChangeSimulationTierCommandPayload(synthetic.Id, tier)));
            sim = Reload(Save(sim));
            Assert.Equal(2, sim.World.CaptureSnapshot().PendingCommands.Count);
            Assert.Equal(tier, sim.World.Entities.Single().Tier);
        }
        var replay = Reload(Save(sim));
        Assert.Equal(Econ.Close(sim), Econ.Close(replay));
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.Equal(275, Econ.Account(sim, Pop.L1).TaxPermille);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == rate.CommandId).Payload);
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
        Assert.Empty(Reload(Save(sim)).World.CaptureSnapshot().PendingCommands);
    }

    [Fact]
    public void AStaleNominationSurvivesReloadAndLosesToTheFirstAcceptedDecision()
    {
        var sim = Create();
        var late = Order(sim, War.RulerA, Nominate, Alternate, tag: "later") with
        {
            IssuedDate = sim.World.Calendar.NextTurn().Date,
        };
        War.Submit(sim, late);
        Decide(sim, War.RulerA, Nominate, War.CommanderA);
        var saved = Save(sim);
        var replay = Reload(saved);
        Econ.Close(replay);
        Assert.Equal(War.CommanderA, Seat(replay).Mandate.NomineeId);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(replay.RecentEvents, e => e.CausalId == late.CommandId).Payload);
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
            saved with { DiagnosticCommands = [late with { Priority = 1 }] }));
    }

    [Fact]
    public void PendingCivilOrdersRequireTheirOwnMandateAndEstateBinding()
    {
        var sim = Create();
        var original = sim.World.CaptureSnapshot();
        var nomination = Order(sim, War.RulerA, Nominate, War.CommanderA);
        var request = Assert.IsType<AdministrationCommandPayload>(nomination.Payload);
        foreach (var bad in new[]
        {
            nomination with { IssuingActor = War.CommanderB },
            nomination with { Phase = ResolutionPhase.EndOfDay },
            nomination with { Payload = request with { NomineeId = War.CommanderB } },
            nomination with { Payload = request with { ExpectedRevision = 1 } },
            nomination with { Payload = request with { Hereditary = true } },
        })
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(original with { PendingCommands = [bad] }));

        var second = Open(Econ.Create().World.CaptureSnapshot(), withBloc: false);
        Appoint(second);
        var illegalTribute = Order(second, War.RulerA, Grant, kind: GrantKind.Tributary);
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(
            second.World.CaptureSnapshot() with { PendingCommands = [illegalTribute] }));

        CampaignCommand Port(EntityId actor, AdministrationAction action) => CampaignCommand.Create(
            new($"command:port/request/{(int)action}"), actor, sim.World.Calendar.Date, new AdministrationCommandPayload(
                action, War.A, Pop.L2, sim.World.Administration.GetLocality(Pop.L2)!.Mandate.Revision,
                action == Nominate ? Alternate : null, action == Grant ? GrantKind.Personal : null));
        Econ.Close(sim, Port(War.RulerA, Nominate));
        Econ.Close(sim, Port(Alternate, Accept));
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(
            sim.World.CaptureSnapshot() with { PendingCommands = [Port(War.RulerA, Grant)] }));
    }

    [Fact]
    public void MissingOrdersAndFalsifiedCancellationCannotOverwriteThePreviousSave()
    {
        var saved = Save(Funded());
        var restored = Reload(saved with { DiagnosticCommands = [], DiagnosticEvents = [] });
        Assert.Equal(Seat(restored).Mandate.Grant, saved.Snapshot.Administration.Decisions.Last().Result.Grant);
        Reload(saved with { DiagnosticCommands = [] });
        var item = saved.DiagnosticEvents.First(e => e.Payload is AdministrationDecidedEventPayload);
        var payload = Assert.IsType<AdministrationDecidedEventPayload>(item.Payload);
        foreach (var bad in new[]
        {
            item with { Priority = -1 }, item with { AffectedIds = [] }, item with { CausalId = null },
            item with { Payload = payload with { ActorId = War.RulerB } },
            item with { Payload = new CommandCancelledEventPayload("command_invalidated", "cancelled") },
        })
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName,
                saved with { DiagnosticEvents = [bad], DiagnosticCommands = [] }));
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, saved with
        {
            DiagnosticEvents = saved.DiagnosticEvents.Where(e => e.EventId != item.EventId).ToArray(),
        }));
        Assert.Equal(saved.Checksum, store.Load(FileName).Checksum);
    }

    [Fact]
    public void CaptivityRevokesDelegationAcrossDiagnosticEvictionAndRelease()
    {
        var sim = Funded();
        var late = Econ.Policy(sim, Pop.L1, 240) with
        {
            IssuingActor = War.CommanderA, IssuedDate = sim.World.Calendar.NextTurn().Date,
        };
        War.Submit(sim, late);
        var capture = CampaignCommand.Create(new("command:test/civil-capture"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(new EnterCharacterCustodyAction(
                War.CommanderA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB)));
        Econ.Close(sim, capture);
        var snapshot = sim.World.CaptureSnapshot();
        var record = Assert.Single(snapshot.Administration.Changes);
        Reject(Save(sim), snapshot with { Administration = snapshot.Administration with
            { Changes = [record with { EventId = new("event:test/forged") }] } });
        var replay = Reload(Save(sim));
        Assert.Equal(VacancyReason.Unavailable, Seat(replay).Mandate.Vacancy);
        Assert.True(replay.World.Characters.TryGetCharacterProfile(War.CommanderA, out var prisoner));
        var release = CampaignCommand.Create(new("command:test/civil-release"), CharacterConditionSystem.AuthoritativeActorId,
            replay.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ReleaseCharacterCustodyAction(War.CommanderA, prisoner.Condition)));
        Econ.Close(replay, release);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(replay.RecentEvents, e => e.CausalId == late.CommandId).Payload);
        for (int i = 0; i <= CampaignSimulation.DiagnosticLimit; i++) replay.ResolveTurn();
        var old = Save(replay);
        Assert.DoesNotContain(old.DiagnosticEvents, e => e.Payload is CharacterConditionActionResolvedEventPayload);
        var end = Reload(old);
        Assert.Equal(2, end.World.Administration.CaptureSnapshot().Changes.Count);
        Assert.Null(Seat(end).Mandate.Appointment);
        Assert.Equal(0, Seat(end).DelegatedTaxLimit);
        Assert.Equal(replay.World.Administration.GetBalance(War.CommanderA), end.World.Administration.GetBalance(War.CommanderA));
        Assert.Equal(Econ.Close(replay), Econ.Close(end));
    }

    [Fact]
    public void OpeningOrderIsCanonicalAndDetachedFromCallers()
    {
        var live = Funded();
        var snapshot = live.World.CaptureSnapshot();
        var a = snapshot.Administration;
        var reversed = snapshot with { Administration = a with { Sites = a.Sites.Reverse().ToArray(),
            Officers = a.Officers.Reverse().ToArray(), OpeningStatus = a.OpeningStatus.Reverse().ToArray() } };
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(reversed));
        var replay = new CampaignSimulation(WorldState.Restore(reversed));
        var first = (OfficerProfile[])reversed.Administration.Officers;
        first[0] = first[0] with { Competence = 0 };
        Assert.Equal(Save(live).Checksum, Save(replay).Checksum);
        Assert.Equal(Econ.Close(live), Econ.Close(replay));
    }
}
