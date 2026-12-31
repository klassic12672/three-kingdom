using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.CourtDecisionTests;
using Blocs = Simulation.Core.Tests.SubfactionDecisionTests;
using Act = Simulation.Core.CourtAction;

namespace Simulation.Core.Tests;

public sealed class CourtSaveTests : IDisposable
{
    private static readonly EntityId Ruler = Blocs.Ruler;
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("court-");
    private readonly SaveStore store = new();
    private string SavePath => Path.Combine(folder.FullName, "court.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(
        AppContext.BaseDirectory, "Fixtures", "save-schema-31-sp05b-history-backed.json"));

    private static void Write(string path, JsonNode data)
    {
        using var stream = File.Create(path);
        using var gzip = new GZipStream(stream, CompressionLevel.Fastest);
        JsonSerializer.Serialize(gzip, data);
    }

    [Fact]
    public void ExactSchema31PreservesEndorsedPetitionAndPendingApprovalWithoutInventingOffices()
    {
        var bytes = Legacy();
        Assert.Equal(19_278, bytes.Length);
        Assert.Equal("a44329511c765392760afa67f242439676c0f2a6199da3bab4c93fc55f9ef9d3",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var source = JsonNode.Parse(bytes)!.AsObject();
        var old = source.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(31, old.SchemaVersion);
        Assert.Equal("sp05b@789d17c44e92eeeb443ea5f2a8dc7f5ebd194562", old.GameVersion);
        Assert.Equal("62543a0e89236956adcf5fb5690fbaa7a66224d28813060dbfb80eb7e30d132b", old.Checksum);
        Assert.Empty(WorldState.Restore(old.Snapshot).Courts.CaptureSnapshot().Courts);
        Assert.Throws<SaveCompatibilityException>(() => WorldState.Restore(old.Snapshot with
        {
            Courts = Create().World.Courts.CaptureSnapshot(),
        }));

        var current = new SaveSchemaRegistry().MigrateToCurrent(source);
        var expected = JsonNode.Parse(bytes)!.AsObject();
        Assert.True(JsonNode.DeepEquals(expected, source));
        expected["schemaVersion"] = 32;
        PoliticalSaveAssertions.AddCourt(expected["snapshot"]!.AsObject());
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 32).Value;
        var schema32 = new SaveMigrationV31ToV32().Migrate((JsonObject)source.DeepClone());
        Assert.True(JsonNode.DeepEquals(expected, schema32));
        PoliticalSaveAssertions.AddImperial(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 33;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 33).Value;
        var schema33 = new SaveMigrationV32ToV33().Migrate((JsonObject)schema32.DeepClone());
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
        Write(SavePath, source);
        byte[] original = File.ReadAllBytes(SavePath);
        var saved = store.Load(SavePath);
        Assert.Equal(old.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 31).Value);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Empty(sim.World.Courts.CaptureSnapshot().Courts);
        var before = Assert.Single(saved.Snapshot.SubfactionGovernance.Mandates);
        Assert.True(before.Motion!.Endorsed);
        Assert.Equal(70, before.Treasury);
        Assert.IsType<SubfactionDecidedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(50, sim.World.SubfactionGovernance.GetMandate(before.SubfactionId)!.Treasury);
        Assert.Equal(20, sim.World.SubfactionGovernance.GetMandate(before.SubfactionId)!.Recognition!.Pledge);
        Assert.Equal(original, File.ReadAllBytes(SavePath));
        Assert.Equal(bytes, Legacy());
    }

    [Theory]
    [InlineData("early")]
    [InlineData("version")]
    [InlineData("pending")]
    [InlineData("event")]
    [InlineData("label")]
    [InlineData("field")]
    [InlineData("nomination-field")]
    [InlineData("null-mandate")]
    [InlineData("checksum")]
    public void LegacyCorruptionAndFutureVocabularyFailBeforeMigrationAndRecover(string fault)
    {
        var original = JsonNode.Parse(Legacy())!.AsObject();
        Write(SavePath + ".1", original);
        var snapshot = original["snapshot"]!;
        switch (fault)
        {
            case "early": snapshot["courts"] = null; break;
            case "version": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = CourtSystem.SystemId, ["version"] = 1 }); break;
            case "pending": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = CourtSystem.CommandType; break;
            case "event": original["diagnosticEvents"]![0]!["payload"]!["$type"] = CourtSystem.EventType; break;
            case "label": original["diagnosticCommands"]![0]!["commandType"] = CourtSystem.CommandType; break;
            case "field": original["extra"] = new JsonObject { ["reserveFloor"] = null }; break;
            case "nomination-field": original["extra"] = new JsonObject { ["nominationRevision"] = null }; break;
            case "null-mandate": snapshot["subfactionGovernance"]!["mandates"]![0] = null; break;
            case "checksum": original["checksum"] = new string('0', 64); break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        var before = original.DeepClone();
        Assert.Throws<SaveCompatibilityException>(() => new SaveSchemaRegistry().MigrateToCurrent(original));
        Assert.True(JsonNode.DeepEquals(before, original));
        Write(SavePath, original);
        AssertRecover();
    }

    private void AssertRecover()
    {
        byte[] corrupt = File.ReadAllBytes(SavePath);
        byte[] fallback = File.ReadAllBytes(SavePath + ".1");
        Assert.Throws<SaveCompatibilityException>(() => store.Load(SavePath));
        var recovered = store.LoadWithRecovery(SavePath);
        Assert.Equal(SavePath + ".1", recovered.SourcePath);
        Assert.Equal(46, recovered.Envelope.SchemaVersion);
        Assert.Equal(corrupt, File.ReadAllBytes(SavePath));
        Assert.Equal(fallback, File.ReadAllBytes(SavePath + ".1"));
    }

    [Fact]
    public void PendingRulingReplaysThenLowersFloorAndAllowsSpendingAcrossSaveAndTierChanges()
    {
        var sim = Seated();
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 10);
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 60);
        Decide(sim, Reviewer, Act.Support);
        var approval = Order(sim, Ruler, Act.Adopt);
        Assert.True(sim.Submit(approval).IsValid);
        store.SaveAtomic(SavePath, SaveEnvelope.Create("test", [], sim));
        var pending = store.Load(SavePath);
        Assert.Equal(CourtSystem.CommandType, Assert.Single(pending.Snapshot.PendingCommands).CommandType);
        var replay = new CampaignSimulation(WorldState.Restore(pending.Snapshot));
        var events = sim.ResolveTurn();
        Assert.Equal(CourtSystem.EventType, Assert.Single(events).EventType);
        Assert.Equal(JsonSerializer.Serialize(events, CanonicalJson.Options),
            JsonSerializer.Serialize(replay.ResolveTurn(), CanonicalJson.Options));
        Assert.Equal(SimulationChecksum.Compute(sim.World.CaptureSnapshot()),
            SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 30);
        Decide(sim, Reviewer, Act.ProposeReserve, floor: 0);
        Decide(sim, Sponsor, Act.Support);
        Decide(sim, Ruler, Act.Adopt);
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 60, bloc: Blocs.Right);

        var saved = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(SavePath, saved);
        var snapshot = store.Load(SavePath).Snapshot;
        Assert.Equal(saved.Checksum, SimulationChecksum.Compute(snapshot).Value);
        var id = new EntityId("synthetic:court/tier");
        var tiered = new CampaignSimulation(WorldState.Restore(snapshot with
        {
            Entities = [new SyntheticEntitySnapshot(id, SimulationTier.Full, 1, 2, 3, [])],
        }));
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate, SimulationTier.Full })
        {
            Assert.True(tiered.Submit(CampaignCommand.Create(new($"command:court/tier-{(int)tier}"),
                id, tiered.World.Calendar.Date, new ChangeSimulationTierCommandPayload(id, tier))).IsValid);
            Assert.IsType<SimulationTierChangedEventPayload>(Assert.Single(tiered.ResolveTurn()).Payload);
            Assert.Equal(sim.World.Courts.GetCourt(Court), tiered.World.Courts.GetCourt(Court));
            Assert.Equal(0, tiered.World.SubfactionGovernance.GetReserve(Blocs.Parent));
        }
    }

    [Fact]
    public void InconsistentCourtDiagnosticsAndRehashedRecordsRecoverWithoutPartialReplacement()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 40);
        Decide(sim, Reviewer, Act.Support);
        Decide(sim, Ruler, Act.Adopt);
        Assert.True(sim.Submit(Order(sim, Ruler, Act.Dismiss, office: First)).IsValid);
        var save = SaveEnvelope.Create("test", [], sim);
        store.SaveAtomic(SavePath + ".1", save);
        store.SaveAtomic(SavePath, save with { DiagnosticCommands = [] });
        Assert.Equal(save.Checksum, store.Load(SavePath).Checksum);

        foreach (Action<JsonNode> tamper in new Action<JsonNode>[]
        {
            n => n["snapshot"]!.AsObject().Remove("courts"),
            n => n["snapshot"]!["courts"]!["courts"]![0] = null,
            n => n["snapshot"]!["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = CourtSystem.SystemId, ["version"] = 1 }),
            n => n["snapshot"]!["pendingCommands"]![0]!["payload"]!.AsObject().Remove("expectedRevision"),
            n => n["diagnosticCommands"]![7]!["priority"] = 10,
            n => n["diagnosticEvents"]![6]!["affectedIds"] = new JsonArray(),
            n => n["diagnosticEvents"]![6]!["payload"]!["before"]!["first"]!["influence"] = 3,
            n => n["diagnosticEvents"]![4]!["payload"]!["result"]!["proposal"]!["reserveFloor"] = 30,
            n =>
            {
                var snapshot = n["snapshot"]!;
                snapshot["courts"]!["courts"]![0]!["ruling"]!["reserveFloor"] = 30;
                n["checksum"] = SimulationChecksum.Compute(snapshot.Deserialize<WorldSnapshot>(CanonicalJson.Options)!).Value;
            },
        })
        {
            var data = JsonSerializer.SerializeToNode(save, CanonicalJson.Options)!;
            tamper(data);
            Write(SavePath, data);
            AssertRecover();
        }
    }

    [Fact]
    public void DiscountMustBelongToTheSponsorAtAppealTimeButMayEndBeforeRatification()
    {
        var sim = Seated();
        EntityId EstablishBond(EntityId beneficiary, string suffix)
        {
            var date = sim.World.Calendar.Date;
            EntityId source = new($"command:test/offer-{suffix}");
            Assert.True(sim.Submit(CampaignCommand.Create(source, Ruler, date,
                new CharacterActionCommandPayload(new PatronageOfferAction(beneficiary)))).IsValid);
            Assert.Single(sim.ResolveTurn());
            var proposal = CareerIds.DeriveProposalId(CareerProposalKind.PatronageOffer, date, source);
            Assert.True(sim.Submit(CampaignCommand.Create(new($"command:test/agree-{suffix}"),
                beneficiary, sim.World.Calendar.Date, new CharacterActionCommandPayload(
                    new RespondToPatronageOfferAction(proposal, CareerProposalResponse.Accept)))).IsValid);
            Assert.Single(sim.ResolveTurn());
            return CareerIds.DerivePatronageBondId(proposal);
        }

        var bond = EstablishBond(Sponsor, "sponsor");
        var unrelated = EstablishBond(Reviewer, "reviewer");
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 30);
        Decide(sim, Reviewer, Act.Object);
        var appealed = Decide(sim, Sponsor, Act.Appeal, bond: bond).Result;
        var snapshot = sim.World.CaptureSnapshot();
        foreach (var invalid in new EntityId?[] { null, unrelated, new("patronage_bond:fake") })
        {
            var row = appealed with { Proposal = appealed.Proposal! with { PatronageBondId = invalid } };
            Assert.Throws<SimulationValidationException>(() =>
                WorldState.Restore(snapshot with { Courts = new(1, [row]) }));
        }

        Assert.True(sim.Submit(CampaignCommand.Create(new("command:test/end"), Ruler, sim.World.Calendar.Date,
            new CharacterActionCommandPayload(new EndPatronageAction(bond)))).IsValid);
        Assert.Single(sim.ResolveTurn());
        store.SaveAtomic(SavePath, SaveEnvelope.Create("test", [], sim));
        var replay = new CampaignSimulation(WorldState.Restore(store.Load(SavePath).Snapshot));
        Decide(replay, Ruler, Act.Adopt);
        Assert.Equal(30, replay.World.Courts.GetReserveFloor(Blocs.Parent));
    }

    [Fact]
    public void PriorGrantCanInvalidateAQueuedRulingAndDoesNotBlockWithdrawal()
    {
        var sim = Seated();
        Decide(sim, Sponsor, Act.ProposeReserve, floor: 40);
        Decide(sim, Reviewer, Act.Support);
        var future = Order(sim, Ruler, Act.Adopt) with { IssuedDate = sim.World.Calendar.Date.AddDays(5) };
        Assert.True(sim.Submit(future).IsValid);
        Blocs.Decide(sim, Ruler, SubfactionAction.Allocate, 61);
        store.SaveAtomic(SavePath, SaveEnvelope.Create("test", [], sim));
        var restored = new CampaignSimulation(WorldState.Restore(store.Load(SavePath).Snapshot));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(restored.ResolveTurn()).Payload);
        Assert.Equal(0, restored.World.Courts.GetReserveFloor(Blocs.Parent));
        Assert.Equal(39, restored.World.SubfactionGovernance.GetReserve(Blocs.Parent));
        Decide(restored, Sponsor, Act.WithdrawProposal);
        Assert.Null(restored.World.Courts.GetCourt(Court)!.Proposal);
    }

    [Fact]
    public void EvictedDiagnosticsCannotManufactureStandingAppointmentsOrPrematureRepeal()
    {
        var sim = Create();
        var nominated = Decide(sim, Ruler, Act.Nominate, First, Sponsor).Result;
        Reject(nominated with { LastCommandId = new EntityId("command:fake/source") });
        Reject(nominated with { Revision = 2 });
        sim = Seated();
        var seated = sim.World.Courts.GetCourt(Court)!;
        Reject(seated with { First = seated.First! with { Influence = 2 } });
        Reject(seated with { Second = seated.Second! with { Satisfaction = 2 } });
        var filed = Decide(sim, Sponsor, Act.ProposeReserve, floor: 20).Result;
        Reject(filed with { Proposal = filed.Proposal! with { FiledOn = seated.First!.AppointedOn } });
        Decide(sim, Reviewer, Act.Support);
        var adopted = Decide(sim, Ruler, Act.Adopt).Result;
        Reject(adopted with { Ruling = adopted.Ruling! with { ReserveFloor = 0 } });
        Reject(adopted with { First = adopted.First! with { Influence = 0 } });
        Reject(adopted with { Second = adopted.Second! with { Influence = 0 } });
        Reject(adopted with { Second = adopted.Second! with { AppointmentRevision = 5 } });

        void Reject(CourtState invalid)
        {
            var save = SaveEnvelope.Create("test", [], sim) with { DiagnosticEvents = [], DiagnosticCommands = [] };
            store.SaveAtomic(SavePath, save);
            var changed = save.Snapshot with { Courts = new(1, [invalid]) };
            Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(SavePath, save with
            {
                Snapshot = changed, Checksum = SimulationChecksum.Compute(changed).Value,
            }));
            Assert.Equal(save.Checksum, store.Load(SavePath).Checksum);
        }
    }
}
