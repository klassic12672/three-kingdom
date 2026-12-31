using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using static Simulation.Core.ArmyOrganizationAction;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Levy = Simulation.Core.Tests.LevyDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ArmyOrganizationSaveTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("armies-");
    private readonly SaveStore store = new();
    private string FileName => Path.Combine(folder.FullName, "armies.gz");
    public void Dispose() => folder.Delete(true);

    private static byte[] Legacy() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "Fixtures", "save-schema-43-sp06f-history-backed.json"));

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
    public void Schema43PreservesTheGarrisonAndChargesThePendingResupplyOnce()
    {
        var bytes = Legacy();
        Assert.Equal(31_206, bytes.Length);
        Assert.Equal("7c0ea78557fd62a6904cc17995f9fd0afa914d39c543259264c3555efa5c21bd",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var input = JsonNode.Parse(bytes)!.AsObject();
        var original = input.Deserialize<SaveEnvelope>(CanonicalJson.Options)!;
        Assert.Equal(43, original.SchemaVersion);
        Assert.Equal("sp06f@33aa0b971919e63a6dd7ffdd6df765005a23f416", original.GameVersion);
        Assert.Equal("2d4c277afc1076762d4cbe9abadc310bec1e6d7a7078b7f8ea85923f152ff4ed", original.Checksum);
        var expected = input.DeepClone().AsObject();
        var migrated = new SaveSchemaRegistry().MigrateToCurrent(input);
        Assert.True(JsonNode.DeepEquals(input, expected));
        PoliticalSaveAssertions.AddArmies(expected["snapshot"]!.AsObject());
        expected["schemaVersion"] = 44;
        expected["checksum"] = SimulationChecksum.ComputeForSaveSchema(
            expected["snapshot"]!.Deserialize<WorldSnapshot>(CanonicalJson.Options)!, 44).Value;
        var schema44 = new SaveMigrationV43ToV44().Migrate((JsonObject)input.DeepClone());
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
        Assert.Equal(original.Checksum, SimulationChecksum.ComputeForSaveSchema(saved.Snapshot, 43).Value);
        Assert.Empty(saved.Snapshot.Armies.Armies);
        Assert.Null(saved.Snapshot.Armies.Started);
        Assert.Single(saved.Snapshot.Economy.Closings);
        var sim = new CampaignSimulation(WorldState.Restore(saved.Snapshot));
        Assert.Null(sim.World.Armies.GetArmy(War.ArmyA));
        Assert.Equal(10, Levy.Seat(sim).Ready);
        Assert.Equal(30, Levy.Seat(sim).RationTenths);
        var pending = Assert.Single(saved.Snapshot.PendingCommands);
        var outcomes = sim.ResolveTurn();
        var result = Assert.IsType<LevyDecidedEventPayload>(Assert.Single(outcomes, e => e.CausalId == pending.CommandId).Payload);
        Assert.Equal(LevyAction.Resupply, result.Request.Action);
        Assert.Equal(7, result.StoresSpent);
        Assert.Equal(70, Levy.Seat(sim).RationTenths);
        Assert.Equal(90, Pop.At(sim, Pop.L1).People);
        var close = Assert.IsType<EconomyClosedEventPayload>(outcomes[^1].Payload);
        Assert.Equal("46cf18edb649c3208ff4d16ece558afe406515e46f5600cd97bd31de9d70fecf", close.Checksum);
        Assert.Empty(sim.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(before, File.ReadAllBytes(FileName));
        Assert.Equal(bytes, Legacy());

        var now = Enable(sim, Build(War.A, 2000, 6, 6, 6));
        Decide(now, Exchange);
        var replay = Reload(now);
        Assert.Equal(2000, Status(replay).StandingStrength);
        Assert.Equal(10, Levy.Seat(replay).Ready);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("command")]
    [InlineData("event")]
    [InlineData("assignment")]
    [InlineData("checksum")]
    [InlineData("sites")]
    [InlineData("availability")]
    public void LegacyCannotBackdateAnArmyRegisterOrDropLevyEvidence(string fault)
    {
        var data = JsonNode.Parse(Legacy())!.AsObject();
        Write(data);
        File.Copy(FileName, FileName + ".1");
        var snapshot = data["snapshot"]!;
        switch (fault)
        {
            case "state": snapshot["armies"] = null; break;
            case "system": snapshot["systemVersions"]!.AsArray().Add(new JsonObject
                { ["systemId"] = ArmySystem.SystemId, ["version"] = 1 }); break;
            case "command": snapshot["pendingCommands"]![0]!["payload"]!["$type"] = ArmySystem.CommandType; break;
            case "event": data["diagnosticEvents"]![0]!["eventType"] = ArmySystem.EventType; break;
            case "assignment": data["diagnosticCommands"]![0]!["payload"]!["exchangeUnitId"] = null; break;
            case "checksum": data["checksum"] = new string('0', 64); break;
            case "sites": snapshot["levies"]!["sites"] = null; break;
            case "availability": snapshot["levies"]!["availabilityChanges"] = null; break;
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
        Assert.Equal(Json(Roster(sim)), Json(Roster(result)));
        Assert.Equal(Json(Status(sim)), Json(Status(result)));
        return result;
    }

    private static CampaignSimulation Pending()
    {
        var sim = Create();
        Decide(sim);
        var order = Order(sim, Exchange) with { IssuedDate = sim.World.Calendar.CurrentTurnDays().Last() };
        War.Submit(sim, order);
        return sim;
    }

    [Fact]
    public void ALastDayExchangeReplaysAfterCompressionWithoutChangingAnyUnit()
    {
        var sim = Pending();
        var restored = Reload(sim);
        var prior = Roster(sim);
        Assert.Equal(Json(prior), Json(Assert.Single(sim.World.CaptureSnapshot().Armies.Armies)));
        var first = Assert.Single(sim.ResolveTurn(), e => e.Payload is ArmyReorganizedEventPayload);
        var second = Assert.Single(restored.ResolveTurn(), e => e.Payload is ArmyReorganizedEventPayload);
        Assert.Equal(first.Payload, second.Payload);
        Assert.Equal(2, Roster(restored).Revision);
        Assert.Equal(Inventory(prior), Inventory(Roster(restored)));
        Assert.Empty(restored.World.CaptureSnapshot().PendingCommands);
        Assert.Equal(Save(sim).Checksum, Save(Reload(restored)).Checksum);
    }

    [Fact]
    public void FullRosterSurvivesBothDiagnosticWindowsAndKeepsItsNextRevision()
    {
        var sim = Create(true);
        var original = Inventory(Roster(sim));
        for (int i = 0; i < 260; i++) Decide(sim, Exchange);
        Assert.Equal(256, sim.RecentCommands.Count);
        Assert.Equal(256, sim.RecentEvents.Count);
        Assert.Equal(260, Save(sim).Snapshot.Armies.Decisions.Count);
        var replay = Reload(sim);
        Assert.Equal(Decide(sim, Exchange), Decide(replay, Exchange));
        Assert.Equal(261, Roster(replay).Revision);
        Assert.Equal(original, Inventory(Roster(replay)));
        Assert.Equal(Save(sim).Checksum, Save(replay).Checksum);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("system")]
    [InlineData("repeat")]
    [InlineData("version")]
    [InlineData("clock")]
    [InlineData("started")]
    [InlineData("armies")]
    [InlineData("contingents")]
    [InlineData("transport")]
    [InlineData("units")]
    [InlineData("equipment")]
    [InlineData("mountId")]
    [InlineData("ammunition")]
    [InlineData("formations")]
    [InlineData("fatigue")]
    [InlineData("availabilityChanges")]
    [InlineData("decisions")]
    [InlineData("request")]
    [InlineData("exchangeUnitId")]
    [InlineData("priority")]
    [InlineData("revision")]
    [InlineData("checksum")]
    public void CompleteRawMembersRequiredEvenWhenDefaultsMatch(string fault)
    {
        var good = Save(Pending());
        store.SaveAtomic(FileName + ".1", good);
        var data = JsonSerializer.SerializeToNode(good, CanonicalJson.Options)!;
        var snapshot = data["snapshot"]!.AsObject();
        var versions = snapshot["systemVersions"]!.AsArray();
        var version = versions.Single(v => v!["systemId"]!.GetValue<string>() == ArmySystem.SystemId)!;
        var register = snapshot["armies"]!.AsObject();
        var army = register["armies"]![0]!.AsObject();
        var wing = army["contingents"]![0]!.AsObject();
        var unit = wing["units"]![0]!.AsObject();
        var entry = register["decisions"]![0]!.AsObject();
        switch (fault)
        {
            case "state": snapshot.Remove("armies"); break;
            case "system": versions.Remove(version); break;
            case "repeat": versions.Add(version.DeepClone()); break;
            case "version": version["version"] = 2; break;
            case "clock": register["started"]!.AsObject().Remove("turnIndex"); break;
            case "contingents" or "transport": Assert.True(army.Remove(fault)); break;
            case "units": Assert.True(wing.Remove(fault)); break;
            case "equipment" or "ammunition" or "formations" or "fatigue": Assert.True(unit.Remove(fault)); break;
            case "mountId": Assert.True(unit["equipment"]!.AsObject().Remove(fault)); break;
            case "request" or "priority": Assert.True(entry.Remove(fault)); break;
            case "exchangeUnitId": Assert.True(entry["request"]!.AsObject().Remove(fault)); break;
            case "revision": Assert.True(entry["request"]!.AsObject().Remove("expectedRevision")); break;
            case "checksum": Assert.True(entry.Remove("rosterChecksum")); break;
            default: Assert.True(register.Remove(fault)); break;
        }
        Write(data);
        VerifyRecovery();
    }

    [Fact]
    public void APreexistingPrisonerCannotAppearInAnOpeningRosterBeforeRelease()
    {
        var sim = War.Engaged(attack: 1200);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        War.Decide(sim, War.A, WarAction.Resolve);
        var held = sim.World.Calendar;
        var roster = Build(War.A, 1200, 3, 2, 1);
        Assert.Throws<SimulationValidationException>(() => Enable(sim, roster));
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var prisoner));
        War.Submit(sim, CampaignCommand.Create(new("command:army/free"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ReleaseCharacterCustodyAction(War.CommanderA, prisoner.Condition))));
        sim.ResolveTurn();
        var current = Enable(sim, roster);
        Assert.True(Status(Reload(current)).CommanderAvailable);
        var snapshot = current.World.CaptureSnapshot();
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with
            { Armies = snapshot.Armies with { Started = held } }));
    }

    [Theory]
    [InlineData("capture")]
    [InlineData("release")]
    [InlineData("restore")]
    [InlineData("missing")]
    public void CampaignCustodyCannotMoveOrDisappearAfterBothDiagnosticWindowsExpire(string fault)
    {
        var sim = Enable(War.Engaged(attack: 1200), Build(War.A, 1200, 3, 2, 1));
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        War.Decide(sim, War.A, WarAction.Resolve);
        Assert.False(Status(sim).CommanderAvailable);
        sim.ResolveTurn();
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.CommanderA, out var prisoner));
        War.Submit(sim, CampaignCommand.Create(new("command:army/release"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new ReleaseCharacterCustodyAction(War.CommanderA, prisoner.Condition))));
        sim.ResolveTurn();
        Assert.True(Status(sim).CommanderAvailable);
        Decide(sim);
        var good = Save(sim) with { DiagnosticCommands = [], DiagnosticEvents = [] };
        store.SaveAtomic(FileName + ".1", good);
        Assert.Equal(1, Roster(new(WorldState.Restore(store.Load(FileName + ".1").Snapshot))).Revision);
        var changes = good.Snapshot.Armies.AvailabilityChanges.ToArray();
        Assert.Equal(2, changes.Length);
        switch (fault)
        {
            case "capture": changes[0] = changes[0] with { Date = changes[0].Date.AddDays(1) }; break;
            case "release": changes[1] = changes[1] with { Priority = changes[1].Priority - 1 }; break;
            case "restore": changes = [changes[0],
                changes[1] with { Date = changes[0].Date.AddDays(1) },
                changes[0] with { Date = changes[0].Date.AddDays(2) }, changes[1]]; break;
            case "missing": changes = []; break;
        }
        var snapshot = good.Snapshot with { Armies = good.Snapshot.Armies with { AvailabilityChanges = changes } };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, good with
            { Snapshot = snapshot, Checksum = SimulationChecksum.Compute(snapshot).Value }));
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("faction")]
    [InlineData("date")]
    [InlineData("priority")]
    [InlineData("revision")]
    [InlineData("reuse")]
    [InlineData("order")]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("source")]
    [InlineData("unit")]
    [InlineData("equipment")]
    [InlineData("experience")]
    [InlineData("transport")]
    [InlineData("assignment")]
    [InlineData("cursor")]
    [InlineData("seal")]
    public void ARecomputedWorldChecksumCannotConcealAChangedRosterOrOrder(string fault)
    {
        var sim = Pending();
        sim.ResolveTurn();
        var good = Save(sim);
        var snapshot = good.Snapshot;
        var register = snapshot.Armies;
        var army = Assert.Single(register.Armies);
        var wings = army.Contingents.ToArray();
        var units = wings[0].Units.ToArray();
        var orders = register.Decisions.ToArray();
        var p = orders[0];
        switch (fault)
        {
            case "actor": orders[0] = p with { ActorId = War.CommanderA }; break;
            case "faction": orders[0] = p with { Request = p.Request with { FactionId = War.B } }; break;
            case "date": orders[0] = p with { Date = p.Date.AddDays(1) }; break;
            case "priority": orders[0] = p with { Priority = 1 }; break;
            case "revision": army = army with { Revision = 1 }; break;
            case "reuse": orders[1] = orders[1] with { CommandId = p.CommandId }; break;
            case "order": Array.Reverse(orders); break;
            case "missing": orders = [p]; break;
            case "duplicate": orders = [p, p, orders[1]]; break;
            case "source": orders[0] = p with { FromGeneralId = War.CommanderB }; break;
            case "unit": units[0] = units[0] with { UnitId = new("unit:test/substitute") }; break;
            case "equipment": units[0] = units[0] with { Equipment = units[0].Equipment with { Equipped = 0 } }; break;
            case "experience": units[0] = units[0] with { Experience = 999 }; break;
            case "transport": army = army with { Transport = [] }; break;
            case "assignment": orders[0] = p with { Request = p.Request with { ToContingentId = wings[2].ContingentId } }; break;
            case "cursor": snapshot = snapshot with { LastEventDate = p.Date }; break;
            case "seal": orders[1] = orders[1] with { RosterChecksum = new string('0', 64) }; break;
        }
        wings[0] = wings[0] with { Units = units };
        army = army with { Contingents = wings };
        snapshot = snapshot with { Armies = register with { Armies = [army], Decisions = orders } };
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
    [InlineData("pending")]
    [InlineData("source")]
    [InlineData("missing")]
    public void PendingAndRetainedAssignmentsRequireMatchingSources(string fault)
    {
        var good = Save(Pending());
        var snapshot = good.Snapshot;
        var orders = good.DiagnosticCommands.ToArray();
        var events = good.DiagnosticEvents.ToArray();
        var pending = Assert.Single(snapshot.PendingCommands);
        var first = snapshot.Armies.Decisions[0];
        int i = Array.FindIndex(events, e => e.Payload is ArmyReorganizedEventPayload);
        switch (fault)
        {
            case "actor": pending = pending with { IssuingActor = War.CommanderB }; break;
            case "revision": pending = pending with { Payload = first.Request }; break;
            case "future": pending = pending with { IssuedDate = snapshot.Calendar.NextTurn().Date }; break;
            case "reused": pending = pending with { CommandId = first.CommandId }; break;
            case "event": events[i] = events[i] with { Payload = first with { ToGeneralId = War.CommanderB } }; break;
            case "causal": events[i] = events[i] with { CausalId = pending.CommandId }; break;
            case "affected": events[i] = events[i] with { AffectedIds = [] }; break;
            case "pending": orders[^1] = orders[^1] with { IssuingActor = War.CommanderB }; break;
            case "source": orders[0] = orders[0] with { Priority = -3 }; break;
            case "missing": events = events.Where(e => e != events[i]).ToArray(); break;
        }
        snapshot = snapshot with { PendingCommands = [pending] };
        var bad = good with { Snapshot = snapshot, DiagnosticCommands = orders, DiagnosticEvents = events,
            Checksum = SimulationChecksum.Compute(snapshot).Value };
        Assert.Throws<SaveCompatibilityException>(() => store.SaveAtomic(FileName, bad));
    }
}
