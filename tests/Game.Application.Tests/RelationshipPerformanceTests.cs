using System.Diagnostics;
using Simulation.Core;
using Xunit.Abstractions;

namespace Game.Application.Tests;

public sealed class RelationshipPerformanceTests(ITestOutputHelper output)
{
    private const int CharacterCount = 1_000;
    private const int DetailedLinksPerCharacter = 16;
    private const int InitialMemoriesPerCharacter = 64;
    private const int ActiveHouses = 10;
    private static readonly EntityId Practice = new("marriage_practice:performance/principal");
    private static readonly CampaignDate Date = new(191, 7, 15);
    private static readonly EntityId MeaningId = new("memory_meaning:performance/relationship_action");

    [Fact]
    public void ThousandCharacterRelationshipFixtureRecordsRawLocalPerformance()
    {
        CampaignSimulation simulation = CreateFixture();
        EstablishHouseholds(simulation);
        Assert.Equal(CharacterCount, simulation.World.Characters.Profiles.Count);
        Assert.Equal(CharacterCount, simulation.World.Relationships.Subjects.Count);
        Assert.Equal(
            CharacterCount * DetailedLinksPerCharacter,
            simulation.World.Relationships.Subjects.Sum(subject => subject.DetailedRelationships.Count));
        Assert.Equal(
            CharacterCount * InitialMemoriesPerCharacter,
            simulation.World.Relationships.Subjects
                .SelectMany(subject => subject.DetailedRelationships)
                .Sum(relationship => relationship.Memories.Count));

        var observer = new ControlledCharacterObserverFacade(simulation.World, Character(0));
        var timings = Enumerable.Range(0, 3).Select(turn => MeasureTurn(simulation, observer, turn)).ToArray();

        Stopwatch stopwatch = Stopwatch.StartNew();
        WorldSnapshot snapshot = simulation.World.CaptureSnapshot();
        SimulationChecksum checksum = SimulationChecksum.Compute(snapshot);
        stopwatch.Stop();
        TimeSpan snapshotChecksumElapsed = stopwatch.Elapsed;
        Assert.Equal(ActiveHouses, snapshot.Careers.RetinueMemberships.Count);
        Assert.Equal(ActiveHouses, snapshot.Careers.EmploymentTenures.Count);
        Assert.Equal(ActiveHouses * 3, snapshot.Careers.Proposals.Count(p => p.Status == CareerProposalStatus.Active));
        Assert.Equal(ActiveHouses, snapshot.CharacterMarriages.Unions.Count);
        Assert.Equal(ActiveHouses, snapshot.CharacterSuccessions.Designations.Count);
        Assert.Equal(ActiveHouses * 3, snapshot.CharacterSuccessions.Supports.Count);
        Assert.Equal(ActiveHouses * 3 * 2, snapshot.CharacterResources.LedgerEntries.Count);

        SaveEnvelope envelope = SaveEnvelope.Create(
            "0.1.0",
            [],
            simulation,
            DateTimeOffset.UnixEpoch);
        string path = Path.Combine(
            Path.GetTempPath(),
            $"relationship-performance-{Guid.NewGuid():N}.save.gz");
        SaveStore store = new();
        TimeSpan saveElapsed;
        TimeSpan loadElapsed;
        try
        {
            stopwatch.Restart();
            store.SaveAtomic(path, envelope);
            stopwatch.Stop();
            saveElapsed = stopwatch.Elapsed;

            stopwatch.Restart();
            SaveEnvelope loaded = store.Load(path);
            stopwatch.Stop();
            loadElapsed = stopwatch.Elapsed;
            Assert.Equal(checksum.Value, loaded.Checksum);
        }
        finally
        {
            File.Delete(path);
        }

        output.WriteLine($"fixture.characters={CharacterCount}");
        output.WriteLine($"fixture.detailed_relationships={CharacterCount * DetailedLinksPerCharacter}");
        output.WriteLine($"fixture.initial_memories={CharacterCount * InitialMemoriesPerCharacter}");
        output.WriteLine($"families={snapshot.Characters.FamilyStates.Count} households={snapshot.Characters.HouseholdStates.Count} " +
            $"accounts={snapshot.CharacterResources.Accounts.Count} estates={snapshot.CharacterEstateHoldings.Holdings.Count} " +
            $"marriages={snapshot.CharacterMarriages.Unions.Count} memberships={snapshot.Careers.RetinueMemberships.Count} " +
            $"tenures={snapshot.Careers.EmploymentTenures.Count} designations={snapshot.CharacterSuccessions.Designations.Count} " +
            $"supports={snapshot.CharacterSuccessions.Supports.Count}");
        output.WriteLine($"snapshot_checksum_ms={snapshotChecksumElapsed.TotalMilliseconds:F3}");
        output.WriteLine($"save_ms={saveElapsed.TotalMilliseconds:F3}");
        output.WriteLine($"load_ms={loadElapsed.TotalMilliseconds:F3}");
        output.WriteLine($"checksum={checksum.Value}");
        Assert.Equal("d135746729937bfff8b255ec27562e049df79b9548573f904332a9c3032dc8a9", checksum.Value);

#if !DEBUG
        // Enforce the budget on the development Mac. CI runs the same workload and verifies its checksum.
        if (OperatingSystem.IsMacOS()
            && !string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Assert.All(timings, sample =>
            {
                Assert.True(sample.Total < TimeSpan.FromSeconds(3), $"SP-04 turn took {sample.Total}.");
                Assert.True(sample.Query < TimeSpan.FromMilliseconds(100), $"SP-04 character query took {sample.Query}.");
            });
        }
#endif
    }

    private (TimeSpan Total, TimeSpan Query) MeasureTurn(
        CampaignSimulation simulation, ControlledCharacterObserverFacade observer, int turn)
    {
        var date = simulation.World.Calendar.Date;
        var timer = Stopwatch.StartNew();
        SubmitTurn(simulation, turn);
        TimeSpan submission = timer.Elapsed;
        var events = simulation.ResolveTurn();
        TimeSpan elapsed = timer.Elapsed;
        Assert.Equal(CharacterCount + 3 * ActiveHouses, events.Count);
        Assert.Equal(CharacterCount, events.Count(e => e.Payload is RelationshipActionResolvedEventPayload));
        Assert.DoesNotContain(events, e => e.Payload is CommandCancelledEventPayload);

        timer.Restart();
        Assert.True(observer.TryGetCharacter(Character(0), out var person));
        Assert.True(observer.TryGetHousehold(Household(0), out var home));
        Assert.True(observer.TryGetSuccession(Character(0), out var plan));
        Assert.True(observer.TryGetRelationship(Character(0), out var social));
        TimeSpan query = timer.Elapsed;
        Assert.Single(person.LegalUnions);
        Assert.Equal(10, home.TotalMemberCount);
        Assert.Equal(Character(1), plan.CurrentDesignation!.HeirCharacterId);
        Assert.Equal(turn + 1, plan.ActiveSupports.Count);
        Assert.Equal(DetailedLinksPerCharacter, social.DetailedRelationships.Count);

        var subjects = simulation.World.Relationships.Subjects;
        AssertBoundedHistories(subjects, turn);
        long folded = subjects.Sum(s => s.DetailedRelationships[0].FoldedMemories.MemoryCount);
        output.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"turn={turn + 1} date={date} events={events.Count} submit_ms={submission.TotalMilliseconds:F3} " +
            $"resolve_ms={(elapsed - submission).TotalMilliseconds:F3} total_ms={elapsed.TotalMilliseconds:F3} " +
            $"detailed_query_ms={query.TotalMilliseconds:F3} folded={folded}"));
        return (elapsed, query);
    }

    private static void SubmitTurn(CampaignSimulation simulation, int turn)
    {
        var date = simulation.World.Calendar.Date;
        for (int index = 0; index < CharacterCount; index++)
        {
            Submit(simulation, $"memory-{turn}", index, new RelationshipActionCommandPayload(
                Character((index + 1) % CharacterCount), new(0, 1, 0, 0, 0, 0, 0, 0, 0),
                MeaningId, 25, MemoryPublicity.Private, 0, []));
        }
        for (int house = 0; house < ActiveHouses; house++)
        {
            int head = house * 10;
            Submit(simulation, $"pay-{turn}", head, new CharacterResourceActionCommandPayload(
                new TransferWealthAction(Character(head + 7), 1)));
            Submit(simulation, $"support-{turn}", head + 2 + turn, new CharacterSuccessionSupportActionCommandPayload(
                new DeclareSuccessionSupportAction(Character(head), Character(head + 1), null)));
            // Exercise both career-only invitations and ones carrying a linked memory.
            EntityId actor = Character(head);
            EntityId invitee = Character(head + 2 + turn);
            EntityId command = new($"command:performance/invite-{turn}/{head:D4}");
            EntityId eventId = CareerIds.DeriveCharacterActionEventId(date, command);
            RelationshipMemoryConsequenceSpecification[] memories = house % 2 == 0
                ? [new(CareerContractVersions.RelationshipConsequence,
                    CareerIds.DeriveRelationshipConsequenceId(eventId, 0), actor, invitee,
                    new(0, 0, 1, 0, 0, 0, 0, 0, 0), MeaningId, 20, MemoryPublicity.Participants, 0, [])]
                : [];
            Assert.True(simulation.Submit(CampaignCommand.Create(command, actor, date,
                new CharacterActionCommandPayload(new RetinueInviteAction(invitee), memories))).IsValid);
        }
    }

    private static void AssertBoundedHistories(IReadOnlyList<SubjectRelationshipHistory> subjects, int turn)
    {
        // The busiest link starts at 14. Its 17th memory must fold, even with all other links live.
        Assert.Equal(CharacterCount, subjects.Count);
        for (int index = 0; index < subjects.Count; index++)
        {
            var subject = subjects[index];
            Assert.Equal(Character(index), subject.SubjectCharacterId);
            Assert.Equal(DetailedLinksPerCharacter, subject.DetailedRelationships.Count);
            var busiest = subject.DetailedRelationships[0];
            Assert.Equal(Math.Min(15 + turn, 16), busiest.Memories.Count);
            Assert.Equal(turn == 2 ? 1 : 0, busiest.FoldedMemories.MemoryCount);
            Assert.Equal(turn + 1, busiest.Dimensions.Trust);
            int linked = index < 10 * ActiveHouses && index % 20 == 0 ? turn + 1 : 0;
            Assert.Equal(InitialMemoriesPerCharacter + turn + 1 + linked,
                subject.DetailedRelationships.Sum(r => r.Memories.Count + r.FoldedMemories.MemoryCount));
            Assert.Equal(linked, subject.DetailedRelationships.Sum(r => r.Dimensions.Respect));
        }
    }

    private static void Submit(CampaignSimulation simulation, string action, int actor, ICampaignCommandPayload payload)
    {
        EntityId id = new($"command:performance/{action}/{actor:D4}");
        var validation = simulation.Submit(CampaignCommand.Create(id, Character(actor), simulation.World.Calendar.Date, payload));
        Assert.True(validation.IsValid, string.Join(", ", validation.Issues.Select(i => i.Message)));
    }

    private static void EstablishHouseholds(CampaignSimulation simulation)
    {
        for (int house = 0; house < ActiveHouses; house++)
        {
            int head = house * 10;
            Submit(simulation, "invite", head, new CharacterActionCommandPayload(new RetinueInviteAction(Character(head + 6))));
            Submit(simulation, "offer", head, new CharacterActionCommandPayload(new EmploymentOfferAction(
                Character(head + 7), new(ServicePrincipalKind.Character, Character(head)), new("role:performance/scribe"))));
            Submit(simulation, "propose", head, new CharacterMarriageActionCommandPayload(new ProposePoliticalMarriageAction(
                Character(head + 5), MarriageProposalKind.LegalUnion, MarriageUnionForm.PrincipalSpouse, null, Practice)));
            Submit(simulation, "designate", head, new CharacterSuccessionActionCommandPayload(
                new DesignateHeirAction(Character(head + 1), null)));
        }
        Assert.DoesNotContain(simulation.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
        foreach (var proposal in simulation.World.Careers.CaptureSnapshot().Proposals)
        {
            ICharacterAction accept = proposal.Kind == CareerProposalKind.RetinueInvitation
                ? new RespondToRetinueInvitationAction(proposal.ProposalId, CareerProposalResponse.Accept)
                : new RespondToEmploymentOfferAction(proposal.ProposalId, CareerProposalResponse.Accept);
            Assert.True(simulation.Submit(CampaignCommand.Create(
                new($"command:performance/accept/{proposal.ProposalId.Value.Replace(':', '/')}"),
                proposal.RecipientCharacterId, simulation.World.Calendar.Date, new CharacterActionCommandPayload(accept))).IsValid);
        }
        foreach (var proposal in simulation.World.CharacterMarriages.CaptureSnapshot().Proposals)
        {
            Assert.True(simulation.Submit(CampaignCommand.Create(
                new($"command:performance/union/{proposal.ProposalId.Value.Replace(':', '/')}"),
                proposal.RecipientCharacterId, simulation.World.Calendar.Date, new CharacterMarriageActionCommandPayload(
                    new RespondToPoliticalMarriageProposalAction(proposal.ProposalId, MarriageProposalResponse.Accept)))).IsValid);
        }
        Assert.DoesNotContain(simulation.ResolveTurn(), e => e.Payload is CommandCancelledEventPayload);
    }

    private static EntityId Household(int index) => new($"household:performance/{index:D3}");

    private static CampaignSimulation CreateFixture()
    {
        EntityId[] characterIds = Enumerable.Range(0, CharacterCount).Select(Character).ToArray();
        CharacterDefinition[] definitions = characterIds.Select((id, index) =>
        {
            EntityId nameKey = new($"loc:{id.Value.Replace(':', '/')}/name");
            // Synthetic test IDs exercise both historical-record and generated provenance shapes.
            CharacterContentOrigin origin = index % 2 == 0
                ? new(CharacterOriginKind.Authored, CharacterHistoricalClassification.Historical,
                    id, new("test:performance"), [], [new("source:test/fixture")])
                : new(CharacterOriginKind.Generated, CharacterHistoricalClassification.Fictional, id, null, [], []);
            return new CharacterDefinition(CharacterContractVersions.Definition, id, nameKey,
                new CampaignDate(index % 5 == 0 ? 140 : 165, 1, 1), [], [], [], [], [],
                new StructuredCharacterName(nameKey, null), origin, null, null, []);
        }).ToArray();
        var families = Enumerable.Range(0, CharacterCount / 5).Select(i => new FamilyDefinition(
            CharacterContractVersions.Definition, new($"family:performance/{i:D3}"), new($"loc:performance/family/{i:D3}"))).ToArray();
        var houses = Enumerable.Range(0, CharacterCount / 10).Select(i => new HouseholdDefinition(
            CharacterContractVersions.Definition, Household(i), new($"loc:performance/house/{i:D3}"))).ToArray();
        CharacterWorldSnapshot characters = new(CharacterContractVersions.Snapshot, [], definitions, families, houses,
            characterIds.Select((id, i) => new CharacterState(CharacterContractVersions.State, id,
                i % 5 == 1 ? [Character(i - 1)] : [],
                i % 5 == 1 ? [new CharacterParentLink(Character(i - 1), ParentChildLinkKind.Biological)] : [],
                CharacterConditionState.Default)).ToArray(),
            families.Select((family, i) => new FamilyState(CharacterContractVersions.State, family.Id,
                characterIds[(i * 5)..(i * 5 + 5)])).ToArray(),
            houses.Select((house, i) => new HouseholdState(CharacterContractVersions.State, house.Id,
                Character(i * 10), characterIds[(i * 10)..(i * 10 + 10)])).ToArray());

        var resources = CharacterResourceWorldSnapshot.Empty with
        {
            Accounts = characterIds.Select(id => new CharacterWealthAccountState(CharacterResourceContractVersions.State,
                CharacterResourceIds.DeriveWealthAccountId(id), id, 100)).ToArray(),
        };
        var estates = CharacterEstateHoldingWorldSnapshot.Empty with
        {
            Holdings = houses.Select((_, i) => new CharacterEstateHoldingState(CharacterEstateHoldingContractVersions.State,
                new($"estate:performance/{i:D3}"), Character(i * 10))).ToArray(),
        };
        var practice = new MarriagePracticeState(CharacterMarriageContractVersions.Practice, Practice, 18, 18, 1, 1, 1,
            false, true, MarriageProhibitedKinship.DirectLine | MarriageProhibitedKinship.Siblings);

        SubjectRelationshipHistory[] subjects = Enumerable.Range(0, CharacterCount)
            .Select(subjectIndex => CreateSubjectHistory(subjectIndex))
            .ToArray();
        RelationshipWorldSnapshot relationships = new(
            RelationshipContractVersions.Snapshot,
            subjects);
        WorldState world = WorldState.Create(
            Date,
            20260715,
            [],
            GeographicWorldSnapshot.Empty,
            characters,
            relationships, CareerWorldSnapshot.Empty, resources, estates,
            CharacterMarriageWorldSnapshot.Empty with { Practices = [practice] });
        return new CampaignSimulation(world);
    }

    private static SubjectRelationshipHistory CreateSubjectHistory(int subjectIndex)
    {
        EntityId subject = Character(subjectIndex);
        DetailedDirectionalRelationship[] detailed = Enumerable.Range(0, DetailedLinksPerCharacter)
            .Select(linkIndex => CreateRelationship(subjectIndex, linkIndex))
            .ToArray();
        return new SubjectRelationshipHistory(
            RelationshipContractVersions.State,
            subject,
            detailed,
            [],
            DistantRelationshipHistoryAggregate.Empty);
    }

    private static DetailedDirectionalRelationship CreateRelationship(int subjectIndex, int linkIndex)
    {
        EntityId subject = Character(subjectIndex);
        EntityId target = Character((subjectIndex + linkIndex + 1) % CharacterCount);
        // 14 + 5 × 2 + 10 × 4 preserves the 64,000-memory workload.
        int count = linkIndex switch { 0 => 14, <= 5 => 2, _ => 4 };
        ConsequentialMemory[] memories = Enumerable.Range(0, count)
            .Select(memoryIndex => CreateMemory(subjectIndex, linkIndex, memoryIndex, subject, target))
            .ToArray();
        int memorySeverity = memories.Sum(memory => memory.InitialSeverity);
        RelationshipDimensions dimensions = new(4, 0, 0, 0, 0, 0, 0, 0, 0);
        return new DetailedDirectionalRelationship(
            RelationshipContractVersions.State,
            RelationshipIds.DeriveRelationshipId(subject, target),
            subject,
            target,
            dimensions,
            dimensions.Affection + memorySeverity,
            Date,
            0,
            memories,
            FoldedMemorySummary.Empty);
    }

    private static ConsequentialMemory CreateMemory(
        int subjectIndex,
        int linkIndex,
        int memoryIndex,
        EntityId subject,
        EntityId target)
    {
        EntityId commandId = new(
            $"command:performance/fixture/{subjectIndex:D4}/{linkIndex:D2}/{memoryIndex:D2}");
        EntityId eventId = new(
            $"event:relationship_action/0191-07-15/{commandId.Value.Replace(':', '/')}");
        return new ConsequentialMemory(
            RelationshipContractVersions.Memory,
            RelationshipIds.DeriveMemoryId(Date, commandId),
            subject,
            target,
            [],
            Date,
            0,
            MeaningId,
            20 + memoryIndex,
            MemoryPublicity.Private,
            0,
            new RelationshipImpact(1, 0, 0, 0, 0, 0, 0, 0, 0),
            eventId,
            RelationshipMemorySourceKind.RelationshipAction,
            RelationshipMemoryIdentityScheme.LegacyRelationshipActionV1,
            0);
    }

    private static EntityId Character(int index) => new($"character:performance/{index:D4}");
}
