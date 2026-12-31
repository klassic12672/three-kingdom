using System.Text.Json;
using Game.Application;
using Game.Content;
using Simulation.Core;
using Tools.ContentPipeline;

namespace Repository.Tests;

public sealed class CharacterInspectorTests
{
    private static readonly string Root = ArchitectureBoundariesTests.FindRepositoryRoot();
    private static readonly string Data = Path.Combine(Root, "data");
    private static readonly EntityId Cao = CharacterSample191.CaoCao;
    private static readonly EntityId Bian = new("character:year191/lady_bian");
    private static readonly EntityId Shen = new("character:custom/shen_an");
    private static readonly EntityId Yue = new("character:custom/shen_yue");
    private static readonly EntityId Yi = new("character:custom/shen_yi");
    private static readonly Lazy<ContentRegistry> Development = new(() =>
    {
        var result = new ContentPackLoader().LoadDevelopmentRepository(Data, "0.1.0");
        Assert.Empty(result.Report.Diagnostics);
        return result.Registry;
    });
    internal static ContentRegistry Registry => Development.Value;
    internal static CharacterRuntimeArtifact Sample => CharacterRuntimeArtifact.Create(Registry);

    [Fact]
    public void HistoricalAndCustomIdsSourcesAndNamesAreIsolated()
    {
        var artifact = Sample;
        Assert.Equal(2, Registry.Packs.Count);
        Assert.Equal("core:base", Registry.Packs[0].Manifest.PackId.Value);
        Assert.Equal(CharacterRuntimeArtifact.PackId, Registry.Packs[1].Manifest.PackId);
        Assert.False(Registry.Packs[1].Manifest.ReleaseEligible);
        Assert.Equal(1324, Registry.RecordCount);
        Assert.Equal(2998, Registry.LocalizationCount);
        Assert.Equal(3, artifact.Characters.FamilyStates.Count);
        Assert.Equal(3, artifact.Characters.HouseholdStates.Count);
        Assert.Equal(8, artifact.Characters.CharacterDefinitions.Count);
        var old = new ContentPackLoader().LoadRepository(Data, "0.1.0").Registry;
        var records = Registry.Records.Where(r => r.OwningPackId == CharacterRuntimeArtifact.PackId).ToArray();
        Assert.Equal(29, records.Length);
        foreach (var record in records)
        {
            Assert.False(old.TryGet(record.Id, out _));
            Assert.False(record.ReleaseMarked);
            Assert.Empty(record.AppliedOverridePackIds);
            foreach (EntityId key in record.LocalizationKeys)
            {
                foreach (string locale in new[] { "ko-KR", "en-US" })
                {
                    Assert.True(Registry.TryGetText(key, locale, out var text) && !string.IsNullOrWhiteSpace(text));
                }
            }
        }

        var translated = Registry.LocalizationEntries.Where(e => !old.TryGetText(e.Key, e.Locale, out _));
        foreach (var group in translated.GroupBy(e => e.Key))
        {
            Assert.Equal(["en-US", "ko-KR"], group.Select(e => e.Locale).Order(StringComparer.Ordinal));
        }
        foreach (var person in artifact.Characters.CharacterDefinitions)
        {
            var origin = Assert.IsType<CharacterContentOrigin>(person.ContentOrigin);
            Assert.Equal(CharacterRuntimeArtifact.PackId, origin.OwningPackId);
            if (person.Id.Value.StartsWith("character:custom/", StringComparison.Ordinal))
            {
                Assert.Equal(CharacterOriginKind.Custom, origin.OriginKind);
                Assert.Equal(CharacterHistoricalClassification.Fictional, origin.HistoricalClassification);
            }
            else
            {
                Assert.Equal(CharacterOriginKind.Authored, origin.OriginKind);
                Assert.NotEmpty(origin.SourceIds);
                Assert.DoesNotContain(origin.HistoricalClassification, new CharacterHistoricalClassification?[]
                    { CharacterHistoricalClassification.Romance, CharacterHistoricalClassification.Fictional });
                Assert.Contains(Registry.Sources, s => origin.SourceIds.Contains(s.SourceId) &&
                    s.SourceTier == "primary_historical_text" && !string.IsNullOrWhiteSpace(s.Citation));
            }
        }
    }

    [Fact]
    public void GeneratedPairRoundTripsAndReleaseRestagingRemovesTheDevelopmentSample()
    {
        DirectoryInfo dir = Directory.CreateTempSubdirectory("households-");
        try
        {
            string peoplePath = Path.Combine(dir.FullName, "characters-191.json");
            string mapPath = Path.Combine(dir.FullName, "geography-191.json");
            ContentArtifacts.WriteCampaign(Registry, dir.FullName);
            var people = JsonSerializer.Deserialize<CharacterRuntimeArtifact>(
                File.ReadAllText(peoplePath), ContentJson.CreateOptions())!;
            var geo = JsonSerializer.Deserialize<GeographicRuntimeArtifact>(
                File.ReadAllText(mapPath), ContentJson.CreateOptions())!;
            people.ValidateAgainst(geo.ContentChecksum);
            Assert.Equal(Registry.Checksum, geo.ContentChecksum);
            Assert.Equal(8, people.Characters.CharacterStates.Count);
            Assert.Throws<InvalidDataException>(() => (people with { SchemaVersion = 0 }).ValidateAgainst(Registry.Checksum));
            Assert.Throws<InvalidDataException>(() => (people with { Manifests = [people.Manifests[0]] }).ValidateAgainst(Registry.Checksum));
            Assert.Throws<InvalidDataException>(() => (people with
            {
                Manifests = [people.Manifests[0], people.Manifests[1] with { Version = "9.9.9" }],
            }).ValidateAgainst(Registry.Checksum));
            var release = new ContentPackLoader().LoadRepository(Data, "0.1.0").Registry;
            Assert.Throws<InvalidDataException>(() => people.ValidateAgainst(release.Checksum));
            Assert.Throws<InvalidDataException>(() => CharacterRuntimeArtifact.Create(release));
            string staleManifest = Path.Combine(dir.FullName, "build-manifest.json");
            File.WriteAllText(staleManifest, "stale");
            ContentArtifacts.WriteCampaign(release, dir.FullName);
            Assert.False(File.Exists(staleManifest));
            Assert.False(File.Exists(peoplePath));
            Assert.DoesNotContain("loc:ui/inspector/", File.ReadAllText(mapPath), StringComparison.Ordinal);
            Assert.Contains(release.Checksum, File.ReadAllText(mapPath), StringComparison.Ordinal);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("ko-KR", "조조", "심월", "심의", "조앙", "변씨")]
    [InlineData("en-US", "Cao Cao", "Shen Yue", "Shen Yi", "Cao Ang", "Lady Bian")]
    public void InspectorSeparatesVisibleMemoriesServiceAndSuccession(
        string locale, string name, string member, string employee, string heir, string partner)
    {
        var query = Query(CharacterSample191.CreateSimulation(Sample.Characters).World);
        string Value(CharacterInspectorView view, string key) => Assert.Single(view.Sections.SelectMany(s => s.Rows),
            row => row.Label == query.Text(key, locale)).Value;
        var view = query.Read(null, locale)!;
        Assert.Equal(CharacterInspectorQuery.Version, view.ContractVersion);
        Assert.Equal(name, view.Name);
        Assert.Equal(Cao, view.ControlledId);
        Assert.Equal(4, view.Sections.Count);
        Assert.Equal(3, view.Roster.Count(person => person.IsCustom));
        Assert.Equal(member, Value(view, "retinue"));
        Assert.Equal(employee, Value(view, "employees"));
        Assert.Equal(heir, Value(view, "designation"));
        Assert.EndsWith(heir, Value(view, "support"), StringComparison.Ordinal);
        Assert.Equal(query.Text("unresolved", locale), Value(view, "successor"));
        Assert.Equal(partner, Value(view, "concubinage"));
        Assert.DoesNotContain(view.Sections.SelectMany(s => s.Rows), row => row.Label == query.Text("romance", locale));
        Assert.Contains(view.Sections[1].Rows, row => row.Value.Contains("+12", StringComparison.Ordinal));
        var stranger = query.Read(Shen, locale)!;
        Assert.Equal(query.Text("unknown", locale), Value(stranger, "designation"));
        Assert.Equal(query.Text("unknown", locale), Value(stranger, "abilities"));
        Assert.True(Registry.TryGetText(new("memory_meaning:households_191/recommendation"), locale, out var visible));
        Assert.Equal(visible, Assert.Single(stranger.Sections[1].Rows).Value);
        Assert.Equal(name, Value(query.Read(Yue, locale)!, "leader"));
        Assert.Equal(name, Value(query.Read(Yi, locale)!, "employer"));
        Assert.Equal(name, Value(query.Read(Bian, locale)!, "head"));
        Assert.NotEqual(Value(view, "family"), Value(query.Read(Bian, locale)!, "family"));
        Assert.True(Registry.TryGetText(new("memory_meaning:households_191/doubt"), locale, out var hidden));
        foreach (var person in view.Roster)
        {
            var info = query.Read(person.Id, locale)!;
            Assert.Equal(person.Id, info.SelectedId);
            Assert.Equal(person.Name, info.Name);
            Assert.DoesNotContain(info.Sections.SelectMany(s => s.Rows), r =>
                r.Value.Contains(hidden!, StringComparison.Ordinal) || r.Value.Contains("loc:", StringComparison.Ordinal));
        }
        Assert.Equal(Cao, query.Read(new EntityId("character:absent"), locale)!.SelectedId);
    }

    [Fact]
    public void SubfactionViewsLimitDraftsMoneyAndNominationsToTheCurrentRole()
    {
        // Fictional roles on the 191 sample, without changing its authored content.
        EntityId group = new("faction:test/assembly");
        EntityId left = new("subfaction:test/river");
        EntityId right = new("subfaction:test/hills");
        EntityId ruler = new("character:year191/cao_song");
        var politics = new PoliticalWorldSnapshot(1, [new(1, group, new("loc:test/assembly"), ruler)],
            [new(1, right, new("loc:test/hills"), group, Shen), new(1, left, new("loc:test/river"), group, Cao)],
            [new(1, ruler, group, null), new(1, Cao, group, left), new(1, Yue, group, left),
             new(1, Yi, group, left), new(1, Shen, group, right)], []);
        var initial = CharacterSample191.CreateSimulation(Sample.Characters).World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(initial with
        {
            Politics = politics,
            SubfactionGovernance = new(1, [new(1, group, 100)], []),
        }));
        var parent = new SubfactionSituationQuery(sim.World, ruler);
        var leader = new SubfactionSituationQuery(sim.World, Cao);
        var steward = new SubfactionSituationQuery(sim.World, Yue);
        var member = new SubfactionSituationQuery(sim.World, Yi);
        var sibling = new SubfactionSituationQuery(sim.World, Shen);
        SubfactionBrief Read(SubfactionSituationQuery query) =>
            Assert.Single(query.Read()!.Subfactions, b => b.Group.Id == left);

        void Decide(EntityId actor, SubfactionAction action, long amount = 0, EntityId? target = null)
        {
            long revision = Read(leader).Revision!.Value;
            var order = CampaignCommand.Create(new($"command:test/governance/{revision}"), actor, sim.World.Calendar.Date,
                new SubfactionDecisionCommandPayload(left, action, revision, amount, target));
            Assert.True(sim.Submit(order).IsValid);
            Assert.IsType<SubfactionDecidedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        }

        Assert.Null(new SubfactionSituationQuery(sim.World, Bian).Read());
        Assert.Null(new SubfactionSituationQuery(sim.World).Read());
        Assert.Equal(100, parent.Read()!.Reserve);
        Decide(ruler, SubfactionAction.Allocate, 60);
        Decide(Cao, SubfactionAction.NominateSteward, target: Yue);
        Assert.Equal(Yue, Read(steward).StewardId);
        Assert.Null(Read(steward).Treasury);
        Assert.Null(Read(member).StewardId);
        Assert.Null(Read(parent).StewardId);
        Decide(Yue, SubfactionAction.AcceptSteward);
        Decide(Cao, SubfactionAction.ProposeAutonomy, 20);
        var draft = Read(steward);
        Assert.Equal(60, draft.Treasury);
        Assert.Equal(20, draft.Motion!.Amount);
        Assert.False(draft.Motion.Endorsed);
        Assert.Null(Read(member).Motion);
        Assert.Null(Read(member).Revision);
        Assert.Null(Read(member).Treasury);
        Assert.Null(Read(parent).Motion);
        Assert.Null(leader.Read()!.Reserve);
        Assert.Equal(right, Assert.Single(leader.Read()!.AidTargets).Id);
        Assert.Equal(right, Assert.Single(sibling.Read()!.Subfactions).Group.Id);
        Decide(Yue, SubfactionAction.Endorse);
        Assert.True(Read(parent).Motion!.Endorsed);
        Decide(ruler, SubfactionAction.Approve);
        Assert.Equal(60, parent.Read()!.Reserve);
        Assert.Equal(40, Read(leader).Treasury);
        Assert.True(Read(member).HasInternalAutonomy);
        Assert.False(draft.HasInternalAutonomy);
        Assert.Null(Read(parent).Motion);

        var snapshot = sim.World.CaptureSnapshot();
        SubfactionSituationView? Transfer(EntityId? successor)
        {
            var control = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
                successor is null ? PlayerCampaignContinuityStatus.Ended : PlayerCampaignContinuityStatus.Active,
                successor, new(191, 12, 1), 0, new("command:test/transfer"), new("event:test/transfer"));
            var world = WorldState.Restore(snapshot with
            {
                CharacterSuccessions = snapshot.CharacterSuccessions with { CampaignContinuity = control },
            });
            return new SubfactionSituationQuery(world, Cao).Read();
        }

        Assert.Null(Transfer(null));
        Assert.Null(Assert.Single(Transfer(Yi)!.Subfactions).Treasury);
        Assert.Equal(right, Assert.Single(Transfer(Shen)!.Subfactions).Group.Id);
    }

    [Fact]
    public void PoliticalViewsSeparatePersonalServiceFromCrossFactionOffersAndRecheckControl()
    {
        // Fictional test-only allegiances over the X1 roster. Do not alter the development pack.
        EntityId north = new("faction:test/north");
        EntityId south = new("faction:test/south");
        EntityId bloc = new("subfaction:test/river");
        EntityId elder = new("character:year191/cao_song");
        var politics = new PoliticalWorldSnapshot(1,
            [new(1, north, new("loc:test/north"), elder), new(1, south, new("loc:test/south"), Shen)],
            [new(1, bloc, new("loc:test/river"), north, Cao)],
            [new(1, elder, north, null), new(1, Cao, north, bloc), new(1, Shen, south, null)], []);
        var sample = CharacterSample191.CreateSimulation(Sample.Characters).World.CaptureSnapshot();
        var sim = new CampaignSimulation(WorldState.Restore(sample with { Politics = politics }));
        var officer = new PoliticalSituationQuery(sim.World, Cao);
        var leader = new PoliticalSituationQuery(sim.World, Shen);
        var outsider = new PoliticalSituationQuery(sim.World, elder);
        Assert.Null(new PoliticalSituationQuery(sim.World).Read());
        Assert.Equal(Cao, Assert.Single(new PoliticalSituationQuery(sim.World, Yi).Read()!.PersonalEmployers).PrincipalId);

        foreach (var person in new[] { Cao, Yue })
        {
            var offer = CampaignCommand.Create(new($"command:test/invite/{person.Value.Replace(':', '/')}"),
                Shen, sim.World.Calendar.Date, new PoliticalServiceCommandPayload(south, person, PoliticalServiceAction.Offer, 0));
            Assert.True(sim.Submit(offer).IsValid);
        }
        Assert.Equal(2, sim.ResolveTurn().Count);
        Assert.Equal(2, leader.Read()!.ServiceAsFactionLeader.Count);
        Assert.Empty(outsider.Read()!.ServiceAsFactionLeader);
        Assert.Empty(outsider.Read()!.PersonalService);
        var prior = officer.Read()!;
        Assert.Equal(north, prior.Allegiance!.Id);
        Assert.Equal(bloc, prior.Subfaction!.Id);
        Assert.Equal(Yue, Assert.Single(prior.RetinueMembers));
        var invitation = Assert.Single(prior.PersonalService);
        Assert.Equal(PoliticalServiceStatus.Offered, invitation.Status);
        Assert.Equal(south, invitation.Faction.Id);
        Assert.True(sim.Submit(CampaignCommand.Create(new("command:test/accept-service"), Cao,
            sim.World.Calendar.Date, new PoliticalServiceCommandPayload(south, Cao,
                PoliticalServiceAction.Accept, invitation.Revision))).IsValid);
        Assert.Single(sim.ResolveTurn());
        Assert.Equal(PoliticalServiceStatus.Serving, Assert.Single(officer.Read()!.PersonalService).Status);
        Assert.Equal(PoliticalServiceStatus.Offered, Assert.Single(prior.PersonalService).Status);
        Assert.Equal(north, officer.Read()!.Allegiance!.Id);
        Assert.Equal(Yue, Assert.Single(officer.Read()!.RetinueMembers));

        var current = sim.World.CaptureSnapshot();
        PoliticalSituationView? AfterTransfer(EntityId? successor)
        {
            var state = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
                successor is null ? PlayerCampaignContinuityStatus.Ended : PlayerCampaignContinuityStatus.Active,
                successor, new(191, 12, 1), 0, new("command:test/transfer"), new("event:test/transfer"));
            WorldState restored = WorldState.Restore(current with
            {
                CharacterSuccessions = current.CharacterSuccessions with { CampaignContinuity = state },
            });
            return new PoliticalSituationQuery(restored, Cao).Read();
        }
        Assert.Null(AfterTransfer(null));
        var transferred = AfterTransfer(Yue)!;
        Assert.Equal(Yue, transferred.ControlledCharacterId);
        Assert.Null(transferred.Allegiance);
        Assert.Empty(transferred.RetinueMembers);
        Assert.Equal(PoliticalServiceStatus.Offered, Assert.Single(transferred.PersonalService).Status);
    }

    [Fact]
    public void OptionalMemoryTextFallsBackInBothLanguagesWithoutExposingPrivateMemories()
    {
        var sample = Sample;
        var simulation = CharacterSample191.CreateSimulation(sample.Characters);
        var query = new CharacterInspectorQuery(simulation.World, sample.Characters,
            GeographicContentLoader.CreateRuntimeArtifact(Registry).Geography.Graph,
            (key, locale) => key.Value.StartsWith("memory_meaning:", StringComparison.Ordinal)
                ? null : Registry.TryGetText(key, locale, out var text) ? text : null, Cao);

        foreach (string locale in new[] { "ko-KR", "en-US" })
        {
            var observer = query.Read(Shen, locale)!;
            Assert.Equal(query.Text("memory", locale), Assert.Single(observer.Sections[1].Rows).Value);
            Assert.Contains(query.Read(Cao, locale)!.Sections[1].Rows, row =>
                row.Value.Contains(query.Text("memory", locale), StringComparison.Ordinal)
                && row.Value.Contains("+12", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void InactiveControlHidesTheRosterAndTransferReplacesPrivateDetails()
    {
        var snapshot = CharacterSample191.CreateSimulation(Sample.Characters).World.CaptureSnapshot();
        CharacterInspectorQuery WithControl(EntityId? id)
        {
            var continuity = new PlayerCampaignContinuityState(CharacterSuccessionContractVersions.CampaignContinuity,
                id is null ? PlayerCampaignContinuityStatus.Ended : PlayerCampaignContinuityStatus.Active,
                id, new(191, 12, 1), 0, new("command:sample/control"), new("event:sample/control"));
            return Query(WorldState.Restore(snapshot with
            {
                CharacterSuccessions = snapshot.CharacterSuccessions with { CampaignContinuity = continuity },
            }));
        }
        Assert.Null(WithControl(null).Read(Cao, "en-US"));
        var transferred = WithControl(Shen);
        Assert.Equal(Shen, transferred.Read(null, "en-US")!.SelectedId);
        var plan = transferred.Read(Shen, "en-US")!.Sections[3];
        Assert.Contains(plan.Rows, row => row.Value == "Shen Yue");
        Assert.DoesNotContain(transferred.Read(Cao, "en-US")!.Sections[1].Rows,
            row => row.Value.Contains("+12", StringComparison.Ordinal) || row.Label is "Employees" or "Retinue");
    }

    [Fact]
    public void TierChangesPreserveThePopulatedCharacterSample()
    {
        var sample = CharacterSample191.CreateSimulation(Sample.Characters).World.CaptureSnapshot();
        EntityId actor = new("synthetic:test/character-tier");
        var simulation = new CampaignSimulation(WorldState.Restore(sample with
        {
            Entities = [new SyntheticEntitySnapshot(actor, SimulationTier.Full, 1, 2, 3, [])],
        }));
        static string CharacterState(WorldSnapshot snapshot) => JsonSerializer.Serialize(new
        {
            snapshot.Characters, snapshot.Relationships, snapshot.Careers,
            snapshot.CharacterMarriages, snapshot.CharacterSuccessions,
        }, SimulationJson.CreateOptions());

        string before = CharacterState(sample);
        foreach (var tier in new[] { SimulationTier.Reduced, SimulationTier.Aggregate, SimulationTier.Full })
        {
            Assert.True(simulation.Submit(CampaignCommand.Create(
                new($"command:test/character-tier-{(int)tier}"), actor, simulation.World.Calendar.Date,
                new ChangeSimulationTierCommandPayload(actor, tier))).IsValid);
            Assert.IsType<SimulationTierChangedEventPayload>(Assert.Single(simulation.ResolveTurn()).Payload);
            Assert.Equal(tier, Assert.Single(simulation.World.Entities).Tier);
            Assert.Equal(before, CharacterState(simulation.World.CaptureSnapshot()));
        }
    }

    [Fact]
    public void SaveRoundTripPreservesTheViewsAndBlocksOnlyMissingOrChangedRequiredPacks()
    {
        var data = Sample;
        var original = CharacterSample191.CreateSimulation(data.Characters);
        var envelope = SaveEnvelope.Create("0.1.0", data.Manifests, original, DateTimeOffset.UnixEpoch);
        Assert.Equal(46, envelope.SchemaVersion);
        Assert.Equal(envelope.Checksum, SimulationChecksum.Compute(
            CharacterSample191.CreateSimulation(data.Characters).World.CaptureSnapshot()).Value);
        var folder = Directory.CreateTempSubdirectory("characters-191-");
        try
        {
            var store = new SaveStore();
            string path = Path.Combine(folder.FullName, "sample.gz");
            store.SaveAtomic(path, envelope);
            byte[] bytes = File.ReadAllBytes(path);
            var restored = WorldState.Restore(store.Load(path, data.Manifests.Reverse()).Snapshot);
            Assert.Equal(envelope.Checksum, SimulationChecksum.Compute(restored.CaptureSnapshot()).Value);
            var before = Query(original.World);
            var after = Query(restored);
            foreach (string locale in new[] { "ko-KR", "en-US" })
            {
                foreach (var person in before.Read(null, locale)!.Roster)
                {
                    Assert.Equal(JsonSerializer.Serialize(before.Read(person.Id, locale)),
                        JsonSerializer.Serialize(after.Read(person.Id, locale)));
                }
            }

            ContentManifestReference[] coreOnly = [data.Manifests.Single(m => m.PackId.Value == "core:base")];
            Assert.Throws<SaveCompatibilityException>(() => store.Load(path, coreOnly));
            var changed = data.Manifests.Select(m => m.PackId == CharacterRuntimeArtifact.PackId
                ? m with { Checksum = new string('a', 64) } : m);
            Assert.Throws<SaveCompatibilityException>(() => store.Load(path, changed));
            Assert.Equal(bytes, File.ReadAllBytes(path));
            var old = SaveEnvelope.Create("0.1.0", coreOnly, new CampaignSimulation(SyntheticSimulation.CreateWorld(2, 7)));
            string legacyPath = Path.Combine(folder.FullName, "legacy.gz");
            store.SaveAtomic(legacyPath, old);
            Assert.Equal(old.Checksum, store.Load(legacyPath, data.Manifests).Checksum);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static CharacterInspectorQuery Query(WorldState world) => new(world, Sample.Characters,
        GeographicContentLoader.CreateRuntimeArtifact(Registry).Geography.Graph,
        (key, locale) => Registry.TryGetText(key, locale, out var text) ? text : null, Cao);
}
