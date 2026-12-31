using static Simulation.Core.ConstructionAction;
using static Simulation.Core.FacilityKind;
using static Simulation.Core.Tests.ProgressionDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class ProgressionIntegrationTests
{
    private static readonly EntityId Custom = new("family:tests/custom");

    private static WorldSnapshot Households()
    {
        var snapshot = War.Initial().World.CaptureSnapshot();
        EntityId household = new("household:tests/valley");
        return snapshot with
        {
            Characters = snapshot.Characters with
            {
                FamilyDefinitions = [new(CharacterContractVersions.Definition, Family, new("loc:tests/river")),
                    new(CharacterContractVersions.Definition, Custom, new("loc:tests/custom"))],
                FamilyStates =
                [
                    new(CharacterContractVersions.State, Family, new[] { War.CommanderA, Admin.Heir, Admin.Alternate }.Order().ToArray()),
                    new(CharacterContractVersions.State, Custom, [War.RulerB]),
                ],
                HouseholdDefinitions = [new(CharacterContractVersions.Definition, household, new("loc:tests/valley"))],
                HouseholdStates = [new(CharacterContractVersions.State, household, War.RulerA,
                    new[] { War.RulerA, Admin.Heir }.Order().ToArray())],
                CharacterDefinitions = snapshot.Characters.CharacterDefinitions.Select(p =>
                    p.Id == War.CommanderA ? p with { BirthDate = new(135, 1, 1) }
                    : p.Id == Admin.Alternate ? p with { BirthDate = new(180, 1, 1) } : p).ToArray(),
                CharacterStates = snapshot.Characters.CharacterStates.Select(p =>
                    p.CharacterId != Admin.Heir ? p : p with
                    {
                        ParentIds = [War.CommanderA],
                        ParentLinks = [new(War.CommanderA, ParentChildLinkKind.Biological)],
                    }).ToArray(),
            },
        };
    }

    [Fact]
    public void FamiliesShareArchetypesWithoutSharingProgressOrHouseholdAndPoliticalAuthority()
    {
        var sim = Open(Households(), [Heritage, Drills], new(Family, House), new(Custom, House), new(War.A, Academy));
        var query = sim.World.Progression;
        Assert.True(query.CanDirect(Family, Admin.Heir));
        Assert.False(query.CanDirect(Family, War.RulerA));
        Assert.False(query.CanDirect(Family, Admin.Alternate));
        Assert.False(query.CanDirect(Family, War.RulerB));
        Assert.False(query.CanDirect(War.A, Admin.Heir));
        Assert.False(sim.Submit(Request(sim, Family, War.RulerA, Heritage.NodeId)).IsValid);
        Assert.False(sim.Submit(Request(sim, Family, Admin.Alternate, Heritage.NodeId)).IsValid);
        Assert.False(sim.Submit(Request(sim, Family, Admin.Heir, Drills.NodeId)).IsValid);
        Assert.False(sim.Submit(Request(sim, War.A, War.RulerA, Heritage.NodeId)).IsValid);
        var grant = Assert.Single(Heritage.Unlocks);
        var first = Advance(sim, Request(sim, Family, Admin.Heir, Heritage.NodeId));
        Assert.True(query.HasCapability(Family, grant));
        Assert.False(query.HasCapability(Custom, grant));
        Assert.False(query.HasCapability(War.A, grant));
        var second = Advance(sim, Request(sim, Custom, War.RulerB, Heritage.NodeId));
        Assert.Equal(first.Sessions, second.Sessions);
        Assert.Equal(first.Unlocked.ToArray(), second.Unlocked.ToArray());
        Assert.True(Replay(sim).World.Progression.HasCapability(Custom, grant));
    }

    private static CampaignCommand Condition(CampaignSimulation sim, ICharacterConditionAction action) =>
        CampaignCommand.Create(new($"command:research/condition/{sim.World.Calendar.TurnIndex}"),
            CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
            new CharacterConditionActionCommandPayload(action), priority: -10);

    [Fact]
    public void SelectedHeirContinuesTheSameFamilyStudyAfterTheOriginalDirectorDies()
    {
        var sim = Open(Households(), [Heritage with { SessionsRequired = 2 }], new ResearchOwner(Family, House));
        Assert.False(Advance(sim, Request(sim, Family, War.CommanderA, Heritage.NodeId)).Completed);
        var rule = new SuccessionResolutionRule(CharacterSuccessionContractVersions.ResolutionRule,
            new(CharacterSuccessionContractVersions.CandidateEligibilityRule, [SuccessionCandidateBasis.BiologicalDescendant],
                8, 0, true, Enum.GetValues<CharacterCustodyStatus>()),
            [SuccessionLegalBasis.BiologicalDescendant], false, [], 0, SuccessionContestResolutionMode.RecordDispute,
            64, 16, true, SuccessionNoAcceptedSuccessorBehavior.ContinueWithoutControlledCharacter);
        var period = sim.World.Calendar;
        var state = sim.World.GetCharacterSuccessionResolutionStateId(War.CommanderA, rule, period.Date, period.TurnIndex);
        var death = Condition(sim, new ResolveCharacterSuccessionDeathAction(War.CommanderA,
            CharacterConditionState.Default, rule, state, null, null, null));
        var late = Request(sim, Family, War.CommanderA, Heritage.NodeId);
        War.Submit(sim, late);
        War.Submit(sim, death);
        var events = sim.ResolveTurn();
        var result = Assert.IsType<CharacterConditionActionResolvedEventPayload>(
            Assert.Single(events, e => e.CausalId == death.CommandId).Payload);
        var resolution = Assert.IsType<CharacterSuccessionDeathResolvedOutcome>(result.Outcome).Succession;
        Assert.Equal(SuccessionResolutionStatus.Selected, resolution.Status);
        Assert.Equal(Admin.Heir, resolution.SelectedCandidate!.CandidateCharacterId);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(events, e => e.CausalId == late.CommandId).Payload);
        sim = Replay(sim);
        Assert.False(sim.World.Progression.CanDirect(Family, War.CommanderA));
        Assert.Equal(1, Status(sim, Family, Heritage.NodeId).Sessions);
        Assert.True(Advance(sim, Request(sim, Family, Admin.Heir, Heritage.NodeId)).Completed);
        var history = Replay(sim).World.Progression.CaptureSnapshot().Decisions;
        Assert.Equal(new[] { War.CommanderA, Admin.Heir }, history.Select(d => d.ActorId));
        Assert.All(history, d => Assert.Equal(Family, d.Request.OwnerId));

        // The immutable succession date also constrains the sparse authority
        // history when no fiscal receipt or recent diagnostics are available.
        var snapshot = sim.World.CaptureSnapshot();
        var deathChange = Assert.Single(snapshot.Progression.AvailabilityChanges);
        var falsified = snapshot.Progression with
        {
            AvailabilityChanges = [deathChange with { Date = history[1].Date.AddDays(1) }],
            Decisions = [history[0], history[1] with { ActorId = War.CommanderA }],
        };
        Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with { Progression = falsified }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DirectorLossCancelsAnOutstandingOrderButRecoveryPermitsContinuation(bool captured)
    {
        var sim = Create();
        Study(sim);
        var invalidated = Order(sim);
        ICharacterConditionAction loss = captured
            ? new EnterCharacterCustodyAction(War.RulerA, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB)
            : new IncapacitateCharacterAction(War.RulerA, CharacterConditionState.Default);
        Econ.Close(sim, invalidated, Condition(sim, loss));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == invalidated.CommandId).Payload);
        sim = Replay(sim);
        Assert.False(sim.World.Progression.CanDirect(War.A, War.RulerA));
        Assert.False(sim.Submit(Order(sim)).IsValid);
        Assert.Equal(1, Status(sim, War.A, Canal).Sessions);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(War.RulerA, out var person));
        Econ.Close(sim, Condition(sim, captured
            ? new ReleaseCharacterCustodyAction(War.RulerA, person.Condition)
            : new RestoreCharacterCapacityAction(War.RulerA, person.Condition)));
        Assert.True(Study(sim).Completed);
        Assert.True(Replay(sim).World.Progression.HasCapability(War.A, Permit));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public void CoupSwitchesTheDirectorAtTheExactOrderBoundaryWithoutTransferringKnowledge(int launchPriority, bool studied)
    {
        var start = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var sim = Open(start, [Drills with { SessionsRequired = 2 }], new(Crisis.A, Academy), new(Crisis.Bloc, Academy));
        var incumbent = Request(sim, Crisis.A, Crisis.Ruler, Drills.NodeId);
        War.Submit(sim, incumbent);
        var change = Crisis.Decide(sim, Crisis.Leader, CrisisAction.Launch, launchPriority);
        Assert.Equal(CrisisStatus.CourtSeized, change.Result.Status);
        var item = Assert.Single(sim.RecentEvents, e => e.CausalId == incumbent.CommandId);
        if (studied) Assert.IsType<ResearchAdvancedEventPayload>(item.Payload);
        else Assert.IsType<CommandCancelledEventPayload>(item.Payload);
        sim = Replay(sim);
        Assert.False(sim.World.Progression.CanDirect(Crisis.A, Crisis.Ruler));
        Assert.True(sim.World.Progression.CanDirect(Crisis.A, Crisis.Leader));
        Assert.Equal(studied ? 1 : 0, Status(sim, Crisis.A, Drills.NodeId).Sessions);
        var next = Advance(sim, Request(sim, Crisis.A, Crisis.Leader, Drills.NodeId));
        Assert.Equal(studied, next.Completed);
        Assert.Equal(0, At(Replay(sim), Crisis.Bloc).Revision);
    }

    [Fact]
    public void DefectingArmyCannotBringAlongItsOldFactionsFormation()
    {
        var initial = Crisis.Ready(CrisisKind.Defection).World.CaptureSnapshot();
        var sim = Open(initial, [Drills], new(Crisis.A, Academy), new(Crisis.B, Academy));
        var formation = Assert.Single(Drills.Unlocks);
        Advance(sim, Request(sim, Crisis.A, Crisis.Ruler, Drills.NodeId));
        Assert.Equal(CrisisStatus.Defected, Crisis.Decide(sim, Crisis.Commander, CrisisAction.Launch).Result.Status);
        sim = Replay(sim);
        Assert.Equal(Crisis.B, sim.World.Crises.GetMilitaryAllegiance(Crisis.Commander));
        Assert.True(sim.World.Progression.HasCapability(Crisis.A, formation));
        Assert.False(sim.World.Progression.HasCapability(Crisis.B, formation));
        Assert.False(sim.World.Progression.CanDirect(Crisis.B, Crisis.Commander));
        Assert.True(Advance(sim, Request(sim, Crisis.B, Crisis.Receiver, Drills.NodeId)).Completed);
        Assert.Equal(1, At(Replay(sim), Crisis.A).Revision);
    }

    [Theory]
    [InlineData(Irrigation)]
    [InlineData(MarketHall)]
    public void OnlyTheTeachingFactionCanUseItsPermitForNewProjects(FacilityKind kind)
    {
        var office = Works.Create(true, true, CountyOffice);
        Econ.Close(office);
        var permit = kind == Irrigation ? Permit : new Capability(CapabilityKind.Building, ProgressionSystem.MarketPermit);
        var sim = Open(office.World.CaptureSnapshot(), [Water with { Unlocks = [permit], SessionsRequired = 1 }],
            new(Admin.Bloc, Academy, Pop.L1), new(War.A, Academy, Pop.L1));
        Assert.False(sim.World.Progression.CanDirect(Admin.Bloc, War.RulerA));
        Assert.False(sim.Submit(Works.Order(sim, Build, kind)).IsValid);
        Advance(sim, Request(sim, Admin.Bloc, War.CommanderA, Canal));
        Assert.True(sim.World.Progression.HasCapability(Admin.Bloc, permit));
        Assert.False(sim.World.Progression.HasCapability(War.A, permit));
        Assert.False(sim.Submit(Works.Order(sim, Build, kind)).IsValid);
        Assert.True(Study(sim).Completed);
        Assert.True(sim.World.Progression.HasCapability(War.A, permit));
        var result = Works.Decide(sim, Build, kind);
        Assert.Equal(result.ProjectId, Assert.Single(Works.Seat(sim).Queue).ProjectId);
        Assert.True(Works.Report(Replay(sim)).WorkerDays > 0);
    }

    [Fact]
    public void ExistingProjectsAndUnlistedBuildingTypesRemainAvailable()
    {
        var office = Works.Create(true, true, CountyOffice);
        var work = Works.Decide(office, Build, Irrigation);
        var sim = Open(office.World.CaptureSnapshot(), [Water], new ResearchOwner(War.A, Academy, Pop.L1));
        var market = Works.Decide(sim, Build, MarketHall);
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
        Assert.Equal(work.ProjectId, Works.Seat(sim).Queue[0].ProjectId);
        Assert.Equal(market.ProjectId, Works.Seat(sim).Queue[1].ProjectId);
        Econ.Close(sim);
        Econ.Close(sim);
        Assert.Equal(work.ProjectId, Works.Report(sim).CompletedProjectId);
        Assert.Equal(market.ProjectId, Assert.Single(Works.Seat(Replay(sim)).Queue).ProjectId);
    }

    [Fact]
    public void RepairingExistingIrrigationDoesNotRequireANewBuildPermit()
    {
        var start = Pop.Domestic();
        var census = Pop.Open(start with
        {
            Geography = start.Geography with
            {
                Locations = start.Geography.Locations.Select(s => s.StopId == Map.A ? s with { Stores = 43 } : s).ToArray(),
            },
        });
        var civil = Admin.Open(Econ.Enable(census, Econ.Valley, Econ.Port).World.CaptureSnapshot());
        Admin.Appoint(civil);
        var works = Works.Enable(civil, new ConstructionSite(Pop.L1, [CountyOffice, Irrigation], true));
        var sim = Open(works.World.CaptureSnapshot(), [Water], new ResearchOwner(War.A, Academy, Pop.L1));
        CampaignCommand Ship(long amount) => CampaignCommand.Create(
            new($"command:research/deliver/{sim.World.Calendar.TurnIndex}"), sim.World.Entities.Single().Id,
            sim.World.Calendar.Date, new SupplyOrderPayload(War.A, Map.B, Map.A, [Map.RoadAb], TransportMode.Foot, amount));
        // On both closes the store pays for food and the office, but falls short of canal upkeep.
        Econ.Close(sim);
        var canal = Works.Facility(sim, Irrigation);
        Assert.Equal(1, canal.MissedUpkeep);
        Econ.Close(sim, Ship(45 - Econ.Last(sim, Pop.L1).ClosingStores));
        Assert.True(Works.Facility(sim, Irrigation).Damaged);
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
        Econ.Close(sim, Ship(300), Works.Order(sim, Repair, Irrigation));
        Econ.Close(sim);
        Assert.True(Works.Report(sim).Repaired);
        var repaired = Works.Facility(Replay(sim), Irrigation);
        Assert.Equal(canal.BuildingId, repaired.BuildingId);
        Assert.False(repaired.Damaged);
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
    }

    [Fact]
    public void APendingBuildNeedsItsPermitAgainAtResolution()
    {
        var sim = Create();
        Study(sim);
        Study(sim);
        var delayed = Works.Order(sim, Build, Irrigation) with { IssuedDate = sim.World.Calendar.NextTurn().Date };
        Econ.Close(sim, delayed, Admin.Order(sim, War.RulerA, AdministrationAction.Dismiss));
        Assert.True(Status(sim, War.A, Canal).Completed);
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
        sim = Replay(sim);
        var result = Assert.Single(sim.ResolveTurn(), e => e.CausalId == delayed.CommandId);
        Assert.IsType<CommandCancelledEventPayload>(result.Payload);
        Assert.Empty(Works.Seat(sim).Queue);
        Admin.Appoint(sim);
        Works.Decide(sim, Build, Irrigation);
        Assert.True(Works.Report(Replay(sim)).WorkerDays > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClosingAnOfficeBlocksResearchBeforeSettlementAndReopeningResumesIt(bool suspend)
    {
        var sim = Create();
        Study(sim);
        var pending = Order(sim);
        var interruption = suspend ? Works.Order(sim, Suspend) : Admin.Order(sim, War.RulerA, AdministrationAction.Dismiss);
        Econ.Close(sim, pending, interruption with { Priority = -1 });
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        sim = Replay(sim);
        var delayed = Status(sim, War.A, Canal);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, delayed.Block);
        Assert.Equal(CountyOffice, delayed.MissingFacility);
        Assert.Equal(1, delayed.Sessions);
        Assert.False(sim.Submit(Order(sim)).IsValid);
        if (suspend) Works.Decide(sim, Authorize);
        else Admin.Appoint(sim);
        Assert.True(Study(sim).Completed);
        Assert.True(Replay(sim).World.Progression.HasCapability(War.A, Permit));
    }

    [Fact]
    public void TransitiveRequirementsSuspendCompletedCapabilitiesAtUnchangedBuildingRevision()
    {
        var office = Works.Create(true, true, CountyOffice);
        Econ.Close(office);
        var ledger = Node("ledger", CapabilityKind.Policy, Canal);
        var code = Node("code", CapabilityKind.Doctrine, ledger.NodeId);
        var sim = Open(office.World.CaptureSnapshot(), [code, ledger, Water with { SessionsRequired = 1 }, Drills],
            new ResearchOwner(War.A, Academy, Pop.L1));
        foreach (var id in new[] { Canal, ledger.NodeId, code.NodeId, Drills.NodeId })
            Advance(sim, Request(sim, War.A, War.RulerA, id));
        var original = At(sim, War.A);
        var worksRevision = Works.Seat(sim).Revision;
        var grant = Assert.Single(code.Unlocks);
        Assert.True(sim.World.Progression.HasCapability(War.A, grant));
        void Acceptance(int value)
        {
            var seat = sim.World.Geography.WarSeat(Map.A);
            var change = CampaignCommand.Create(new($"command:research/acceptance/{value}"), sim.World.Entities.Single().Id,
                sim.World.Calendar.Date, new ChangeControlCommandPayload(Map.A, War.A, seat.LegalAppointeeId, value, seat.Claims, false));
            Econ.Close(sim, change);
            Assert.Equal(worksRevision, Works.Seat(sim).Revision);
        }
        Acceptance(250);
        Assert.NotSame(original, At(sim, War.A));
        Assert.All(original.Nodes, n => Assert.True(n.Active));
        var dormant = Status(sim, War.A, code.NodeId);
        Assert.True(dormant.Completed);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, dormant.Block);
        Assert.Equal(Canal, dormant.BlockingNodeId);
        Assert.Equal(CountyOffice, dormant.MissingFacility);
        Assert.True(Status(sim, War.A, Drills.NodeId).Active);
        Assert.False(sim.World.Progression.HasCapability(War.A, grant));
        Assert.False(sim.Submit(Works.Order(sim, Build, Irrigation)).IsValid);
        sim = Replay(sim);
        Acceptance(500);
        Assert.True(sim.World.Progression.HasCapability(War.A, grant));
        Assert.Equal(original.Revision, At(sim, War.A).Revision);
        Assert.True(Status(Replay(sim), War.A, code.NodeId).Active);
    }

    private static void Appoint(CampaignSimulation sim, EntityId locality, EntityId faction, EntityId ruler, EntityId officer)
    {
        foreach (var action in new[] { AdministrationAction.Nominate, AdministrationAction.Accept })
        {
            bool offer = action == AdministrationAction.Nominate;
            var request = new AdministrationCommandPayload(action, faction, locality,
                sim.World.Administration.GetLocality(locality)!.Mandate.Revision, offer ? officer : null);
            Econ.Close(sim, CampaignCommand.Create(new($"command:research/office/{sim.World.Calendar.TurnIndex}"),
                offer ? ruler : officer, sim.World.Calendar.Date, request));
        }
        Assert.Equal(officer, sim.World.Administration.GetLocality(locality)!.Mandate.Appointment!.CharacterId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BreakawayKeepsTheBlocsOwnResearchAndMustRegainAnInstitution(bool recognized)
    {
        var start = Crisis.Initial().World.CaptureSnapshot();
        var economic = Econ.Enable(Pop.Open(start with
        {
            Geography = start.Geography with
            {
                Locations = start.Geography.Locations.Select(l => l with { Occupied = false }).ToArray(),
            },
        }), Econ.Valley, Econ.Port);
        // The suppression case uses the port, which stays with the parent during the revolt.
        var seat = recognized ? Pop.L1 : Pop.L2;
        var admin = AdministrationWorldSnapshot.Open(economic.World, [new(seat)],
            [new(Crisis.Gatekeeper, 900, 900), new(Crisis.Steward, 900, 900)]);
        var civil = new CampaignSimulation(WorldState.Restore(economic.World.CaptureSnapshot() with { Administration = admin }));
        Appoint(civil, seat, Crisis.A, Crisis.Ruler, Crisis.Gatekeeper);
        var works = Works.Enable(civil, new ConstructionSite(seat, [CountyOffice], true));
        Econ.Close(works);
        var sim = Open(works.World.CaptureSnapshot(), [Water with { SessionsRequired = 1 }],
            new(Crisis.Bloc, Academy, seat), new(Crisis.A, Academy, seat));
        Advance(sim, Request(sim, Crisis.Bloc, Crisis.Leader, Canal));
        Assert.True(sim.World.Progression.HasCapability(Crisis.Bloc, Permit));
        Econ.Close(sim, Crisis.Opening(sim, CrisisKind.Rebellion));
        Crisis.Decide(sim, Crisis.Gatekeeper, CrisisAction.OpenGate);
        Crisis.Decide(sim, Crisis.Witness, CrisisAction.Attest);
        Crisis.Decide(sim, Crisis.Commander, CrisisAction.PledgeTroops);
        Crisis.Decide(sim, Crisis.Steward, CrisisAction.CommitFunds);
        var launch = Crisis.Decide(sim, Crisis.Leader, CrisisAction.Launch);
        Assert.Equal(CrisisStatus.Revolt, launch.Result.Status);
        sim = Replay(sim);
        var blocked = Status(sim, Crisis.Bloc, Canal);
        Assert.True(blocked.Completed);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, blocked.Block);
        if (recognized)
        {
            var rebel = launch.Result.NewControllerId!.Value;
            Crisis.Decide(sim, Crisis.Receiver, CrisisAction.Recognize);
            Assert.Null(sim.World.Progression.GetOwner(rebel));
            Appoint(sim, seat, rebel, Crisis.Leader, Crisis.Steward);
            Econ.Close(sim, Works.Order(sim, Authorize) with
            {
                IssuingActor = Crisis.Leader,
                Payload = new ConstructionCommandPayload(Authorize, rebel, seat, Works.Seat(sim).Revision),
            });
        }
        else
        {
            Assert.True(sim.World.Construction.GetLocality(seat)!.Facilities.Single().Operational);
            Econ.Close(sim, CampaignCommand.Create(new("command:research/reclaim"), Map.Actor, sim.World.Calendar.Date,
                new ChangeControlCommandPayload(Map.A, Crisis.A, Crisis.Gatekeeper, 500, [], false)));
            Assert.Equal(CrisisStatus.Suppressed, Crisis.Current(sim).Status);
            Assert.False(sim.World.Crises.IsSeparated(Crisis.Bloc));
        }
        sim = Replay(sim);
        Assert.True(sim.World.Progression.HasCapability(Crisis.Bloc, Permit));
        Assert.False(sim.World.Progression.HasCapability(Crisis.A, Permit));
        Assert.Equal(1, At(sim, Crisis.Bloc).Revision);
    }

    [Fact]
    public void MilitaryCaptureDisablesTheDefendersKnowledgeWithoutGrantingItToTheVictor()
    {
        var economy = Econ.Enable(Pop.Open(War.Initial().World.CaptureSnapshot()), Econ.Valley, Econ.Port);
        var civil = AdministrationWorldSnapshot.Open(economy.World, [new(Pop.L2)], [new(War.CommanderB, 1_000, 1_000)]);
        var appointed = new CampaignSimulation(WorldState.Restore(economy.World.CaptureSnapshot() with { Administration = civil }));
        Appoint(appointed, Pop.L2, War.B, War.RulerB, War.CommanderB);
        var works = Works.Enable(appointed, new ConstructionSite(Pop.L2, [CountyOffice], true));
        War.Declare(works);
        var sim = Open(works.World.CaptureSnapshot(), [Water with { SessionsRequired = 1 }],
            new(War.A, Academy, Pop.L2), new(War.B, Academy, Pop.L2));
        Assert.Equal(ResearchBlock.InstitutionUnavailable, Status(sim, War.A, Canal).Block);
        Advance(sim, Request(sim, War.B, War.RulerB, Canal));
        Assert.True(sim.World.Progression.HasCapability(War.B, Permit));
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        War.Decide(sim, War.A, WarAction.Resolve);
        sim = Replay(sim);
        Assert.True(sim.World.Geography.WarSeat(Map.B).Occupied);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.B));
        Assert.True(Status(sim, War.B, Canal).Completed);
        Assert.Equal(ResearchBlock.InstitutionUnavailable, Status(sim, War.B, Canal).Block);
        Assert.False(sim.World.Progression.HasCapability(War.B, Permit));
        Assert.False(sim.World.Progression.HasCapability(War.A, Permit));
        Assert.False(sim.Submit(Request(sim, War.A, War.RulerA, Canal)).IsValid);
    }
}
