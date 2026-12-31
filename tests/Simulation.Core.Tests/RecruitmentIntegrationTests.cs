using static Simulation.Core.ArmyOrganizationAction;
using static Simulation.Core.RecruitmentAccess;
using static Simulation.Core.RecruitmentIssue;
using static Simulation.Core.Tests.RecruitmentDecisionTests;
using Admin = Simulation.Core.Tests.AdministrationDecisionTests;
using Army = Simulation.Core.Tests.ArmyOrganizationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Levy = Simulation.Core.Tests.LevyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using Study = Simulation.Core.Tests.ProgressionDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;
using Works = Simulation.Core.Tests.ConstructionDecisionTests;

namespace Simulation.Core.Tests;

public sealed class RecruitmentIntegrationTests
{
    private static readonly EntityId Aptitude = new("aptitude:recruitment/spears");
    private static readonly ResearchNode Manual = Study.Node("manual", CapabilityKind.Doctrine) with
        { Unlocks = [Drill.Grant] };

    private static CampaignSimulation Restore(CampaignSimulation sim)
    {
        var replay = Army.Replay(sim);
        Assert.Equal(Army.Json(Options(sim)), Army.Json(Options(replay)));
        return replay;
    }

    private static void Learn(CampaignSimulation sim, ResearchNode node) =>
        Study.Advance(sim, Study.Request(sim, War.A, War.RulerA, node.NodeId));

    private static RecruitmentAssessment DeputyAccess(CampaignSimulation sim) =>
        Assert.IsType<RecruitmentAssessment>(sim.World.Recruitment.Assess(War.ArmyA, Deputy, Spears.TypeId));

    [Theory]
    [InlineData(Normal)]
    [InlineData(Penalized)]
    [InlineData(Unlockable)]
    public void DifferentGeneralsCanStartWithDifferentTrainingTermsAndLaterShareFactionStudy(RecruitmentAccess access)
    {
        var initial = Standing().World.CaptureSnapshot();
        var people = initial.Characters;
        var withSkill = initial with
        {
            Characters = people with
            {
                IdentityDefinitions = [.. people.IdentityDefinitions,
                    new(CharacterContractVersions.Definition, Aptitude, CharacterIdentityKind.Aptitude, new("loc:test/drill"))],
                CharacterDefinitions = people.CharacterDefinitions.Select(c => c.Id == War.CommanderA
                    ? c with { AptitudeIds = [.. c.AptitudeIds, Aptitude] } : c).ToArray(),
            },
        };
        var study = Study.Open(withSkill, [Manual], new ResearchOwner(War.A, Study.Academy));
        var rule = access == Normal ? Standard : Standard with
        {
            Access = access, ExtraTrainingDays = access == Penalized ? 5 : 0, AptitudeId = Aptitude, Unlock = Drill,
        };
        var sim = Enable(study, new(1, [Spears], [new(War.CommanderA, 6, 1800, [rule]), new(Deputy, 6, 1800, [rule])]));
        var commander = Evaluate(sim);
        Assert.Equal(access, commander.BaseAccess);
        Assert.Equal(Normal, commander.EffectiveAccess);
        Assert.Equal(14, commander.TrainingDays);
        var earlier = DeputyAccess(sim);
        Assert.Equal(access, earlier.EffectiveAccess);
        if (access == Unlockable)
        {
            var block = Block(earlier, UnlockRequired);
            Assert.Equal(Aptitude, block.AptitudeId);
            Assert.Equal(Drill, block.Requirement);
        }
        else Assert.Equal(access == Normal ? 14 : 19, earlier.TrainingDays);
        var oldRoster = Army.Roster(sim);
        Learn(sim, Manual);
        Assert.Same(oldRoster, Army.Roster(sim));
        var qualified = DeputyAccess(sim);
        Assert.Equal(access, qualified.BaseAccess);
        Assert.Equal(Normal, qualified.EffectiveAccess);
        Assert.True(qualified.Permitted);
        Assert.Equal(14, qualified.TrainingDays);
        Assert.Equal(access, earlier.EffectiveAccess);
        Assert.Equal(Army.Json(qualified), Army.Json(DeputyAccess(Restore(sim))));
    }

    [Fact]
    public void TypedUnitAndTechnologyAreBothRequiredAfterAnUnlockWithoutInventingAStandingUnit()
    {
        var unit = Study.Node("spears", CapabilityKind.Unit);
        var tech = Study.Node("training", CapabilityKind.Technology);
        var unitGate = new RecruitmentRequirement(ResearchScope.Faction, unit.Unlocks.Single());
        var techGate = new RecruitmentRequirement(ResearchScope.Faction, tech.Unlocks.Single());
        var gates = new[] { unitGate, techGate };
        var study = Study.Open(Standing().World.CaptureSnapshot(), [Manual, unit, tech], new ResearchOwner(War.A, Study.Academy));
        var rule = Standard with { Access = Unlockable, Unlock = Drill };
        var sim = Enable(study, WithRule(rule, Spears with { Requirements = gates }));
        var before = Army.Inventory(Army.Roster(sim));
        var initial = Evaluate(sim);
        Block(initial, UnlockRequired);
        Learn(sim, Manual);
        var unlocked = Evaluate(sim);
        Assert.Equal(Normal, unlocked.EffectiveAccess);
        Assert.Equal(2, unlocked.Blocks.Count);
        Assert.Contains(unlocked.Blocks, b => b.Issue == CapabilityRequired && b.Requirement == techGate);
        Assert.Contains(unlocked.Blocks, b => b.Issue == CapabilityRequired && b.Requirement == unitGate);
        gates[0] = Drill;
        Learn(sim, unit);
        Assert.Equal(techGate, Block(Evaluate(sim), CapabilityRequired).Requirement);
        Learn(sim, tech);
        Assert.True(Evaluate(sim).Permitted);
        Assert.Equal(14, Evaluate(sim).TrainingDays);
        Assert.Equal(2, unlocked.Blocks.Count);
        Assert.Equal(before, Army.Inventory(Army.Roster(Restore(sim))));
        Assert.Equal(0, Army.Roster(sim).Revision);
    }

    [Fact]
    public void AStandingUnitCannotDoubleAsARecruitmentGrant()
    {
        var initial = Standing();
        var unit = Army.Roster(initial).Contingents[0].Units[0];
        var gate = new RecruitmentRequirement(ResearchScope.Faction, new(CapabilityKind.Unit, unit.UnitId));
        var node = Study.Node("collision", CapabilityKind.Unit) with { Unlocks = [gate.Grant] };
        var study = Study.Open(initial.World.CaptureSnapshot(), [node], new ResearchOwner(War.A, Study.Academy));
        Learn(study, node);
        Assert.Throws<SimulationValidationException>(() =>
            Enable(study, WithRule(Standard, Spears with { Requirements = [gate] })));
        Assert.Equal(0, Army.Roster(study).Revision);
    }

    [Fact]
    public void AFamilyTraditionQualifiesOnlyTheMemberWhoLeadsThatContingent()
    {
        var initial = Standing().World.CaptureSnapshot();
        var family = initial with
        {
            Characters = initial.Characters with
            {
                FamilyDefinitions = [new(CharacterContractVersions.Definition, Study.Family, new("loc:tests/ferry"))],
                FamilyStates = [new(CharacterContractVersions.State, Study.Family, [War.CommanderA])],
            },
        };
        var legacy = new RecruitmentRequirement(ResearchScope.Family, Study.Heritage.Unlocks.Single());
        var rule = Standard with { Access = Unlockable, Unlock = legacy };
        var study = Study.Open(family, [Study.Heritage, Manual],
            new(Study.Family, Study.House), new(War.A, Study.Academy));
        Assert.Throws<SimulationValidationException>(() =>
            Enable(study, WithRule(rule with { Unlock = legacy with { Scope = ResearchScope.Faction } }, Spears)));
        Assert.Throws<SimulationValidationException>(() =>
            Enable(study, WithRule(rule, Spears with { Requirements = [Drill with { Scope = ResearchScope.Family }] })));
        var sim = Enable(study, new(1, [Spears], [new(War.CommanderA, 6, 1800, [rule]), new(Deputy, 6, 1800, [rule])]));
        Block(Evaluate(sim), UnlockRequired);
        Study.Advance(sim, Study.Request(sim, Study.Family, War.CommanderA, Study.Heritage.NodeId));
        Assert.True(Evaluate(sim).Permitted);
        Block(DeputyAccess(sim), UnlockRequired);
        Restore(sim);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABlocLicenseFollowsTheContingentOwnerAndNotTheGeneralsMembershipAlone(bool blocOwned)
    {
        var initial = Admin.Create();
        var roster = Army.Build(War.A, 2000, 3, 2, 1);
        if (blocOwned)
        {
            var wings = roster.Contingents.ToArray();
            wings[0] = wings[0] with { OwnerId = Admin.Bloc };
            roster = roster with { Contingents = wings };
        }
        var army = Army.Enable(initial, roster);
        var study = Study.Open(army.World.CaptureSnapshot(), [Manual],
            new(Admin.Bloc, Study.Academy), new(War.A, Study.Academy));
        var requirement = Drill with { Scope = ResearchScope.Subfaction };
        var sim = Enable(study, WithRule(Standard, Spears with { Requirements = [requirement] }));
        Learn(sim, Manual);
        Block(Evaluate(sim), CapabilityRequired);
        Study.Advance(sim, Study.Request(sim, Admin.Bloc, War.CommanderA, Manual.NodeId));
        Assert.Equal(blocOwned, Evaluate(sim).Permitted);
        Assert.Equal(blocOwned, Evaluate(Restore(sim)).Permitted);
    }

    [Fact]
    public void ADefectionRevokesBothFormerFactionAndParentSponsoredBlocGrants()
    {
        var crisis = Crisis.Initial();
        var opening = Pop.Open(crisis.World.CaptureSnapshot());
        var roster = Army.Build(Crisis.A, 3000, 2, 2);
        var army = Army.Enable(opening, roster with
        {
            ArmyId = Crisis.Army, CommanderId = Crisis.Commander,
            Contingents = [roster.Contingents[0] with { GeneralId = Crisis.Commander },
                roster.Contingents[1] with { GeneralId = Crisis.Leader, OwnerId = Crisis.Bloc }],
        });
        var study = Study.Open(army.World.CaptureSnapshot(), [Manual],
            new(Crisis.A, Study.Academy), new(Crisis.B, Study.Academy), new(Crisis.Bloc, Study.Academy));
        var bloc = Drill with { Scope = ResearchScope.Subfaction };
        var sim = Enable(study, new(1, [Spears with { Requirements = [Drill, bloc] }], [new(Crisis.Leader, 6, 3000, [Standard])]));
        RecruitmentAssessment Result(CampaignSimulation run) =>
            run.World.Recruitment.Assess(Crisis.Army, Crisis.Leader, Spears.TypeId)!;
        Study.Advance(sim, Study.Request(sim, Crisis.A, Crisis.Ruler, Manual.NodeId));
        Study.Advance(sim, Study.Request(sim, Crisis.Bloc, Crisis.Leader, Manual.NodeId));
        Assert.True(Result(sim).Permitted);
        Crisis.Submit(sim, Crisis.Opening(sim, CrisisKind.Defection));
        sim.ResolveTurn();
        Crisis.Decide(sim, Crisis.Gatekeeper, CrisisAction.OpenGate);
        Crisis.Decide(sim, Crisis.Witness, CrisisAction.Attest);
        Crisis.Decide(sim, Crisis.Receiver, CrisisAction.Admit);
        var before = sim.World.Recruitment.GetOptions(Crisis.Army, Crisis.Leader)!;
        Crisis.Decide(sim, Crisis.Commander, CrisisAction.Launch);
        var transferred = sim.World.Recruitment.GetOptions(Crisis.Army, Crisis.Leader)!;
        Assert.Equal(Crisis.B, transferred.FactionId);
        Assert.Equal(before.ArmyRevision, transferred.ArmyRevision);
        Assert.Equal(Crisis.A, before.FactionId);
        Assert.Contains(Result(sim).Blocks, b => b.Issue == CapabilityRequired && b.Requirement == Drill);
        Assert.Contains(Result(sim).Blocks, b => b.Issue == CapabilityRequired && b.Requirement == bloc);
        Study.Advance(sim, Study.Request(sim, Crisis.B, Crisis.Receiver, Manual.NodeId));
        Assert.Equal(bloc, Block(Result(Army.Replay(sim)), CapabilityRequired).Requirement);
    }

    [Fact]
    public void RecognizedIndependenceRestoresTheBlocsOwnLicenseWithoutCopyingItToTheNewFaction()
    {
        var initial = Pop.Open(Crisis.Initial().World.CaptureSnapshot());
        var roster = Army.Build(Crisis.A, 3000, 2, 2);
        var army = Army.Enable(initial, roster with
        {
            ArmyId = Crisis.Army, CommanderId = Crisis.Commander,
            Contingents = [roster.Contingents[0] with { GeneralId = Crisis.Commander },
                roster.Contingents[1] with { GeneralId = Crisis.Leader, OwnerId = Crisis.Bloc }],
        });
        var study = Study.Open(army.World.CaptureSnapshot(), [Manual], new ResearchOwner(Crisis.Bloc, Study.Academy));
        var bloc = Drill with { Scope = ResearchScope.Subfaction };
        var sim = Enable(study, new(1, [Spears with { Requirements = [bloc] }], [new(Crisis.Leader, 6, 3000, [Standard])]));
        RecruitmentAssessment Result(CampaignSimulation run) =>
            run.World.Recruitment.Assess(Crisis.Army, Crisis.Leader, Spears.TypeId)!;
        Study.Advance(sim, Study.Request(sim, Crisis.Bloc, Crisis.Leader, Manual.NodeId));
        Assert.True(Result(sim).Permitted);

        Crisis.Submit(sim, Crisis.Opening(sim, CrisisKind.Rebellion));
        sim.ResolveTurn();
        Crisis.Decide(sim, Crisis.Gatekeeper, CrisisAction.OpenGate);
        Crisis.Decide(sim, Crisis.Witness, CrisisAction.Attest);
        Crisis.Decide(sim, Crisis.Commander, CrisisAction.PledgeTroops);
        Crisis.Decide(sim, Crisis.Steward, CrisisAction.CommitFunds);
        var launch = Crisis.Decide(sim, Crisis.Leader, CrisisAction.Launch);
        var rebel = launch.Result.NewControllerId!.Value;
        Assert.Equal(CrisisStatus.Revolt, launch.Result.Status);
        Assert.Equal(rebel, sim.World.Recruitment.GetOptions(Crisis.Army, Crisis.Leader)!.FactionId);
        Assert.Equal(bloc, Block(Result(sim), CapabilityRequired).Requirement);
        Crisis.Decide(sim, Crisis.Receiver, CrisisAction.Recognize);
        Assert.Null(sim.World.Progression.GetOwner(rebel));
        Assert.True(Result(sim).Permitted);
        Assert.True(Result(Army.Replay(sim)).Permitted);
    }

    [Theory]
    [InlineData(Penalized)]
    [InlineData(Unlockable)]
    public void AClosedOfficeWithdrawsOnlyTheStudyExceptionAndReopeningRestoresIt(RecruitmentAccess access)
    {
        var office = Works.Create(true, true, FacilityKind.CountyOffice);
        Econ.Close(office);
        var army = Army.Enable(office, Army.Build(War.A, 2000, 3, 2, 1));
        var node = Manual with { RequiredFacility = FacilityKind.CountyOffice };
        var study = Study.Open(army.World.CaptureSnapshot(), [node], new ResearchOwner(War.A, Study.Academy, Pop.L1));
        var rule = Standard with { Access = access, ExtraTrainingDays = access == Penalized ? 5 : 0, Unlock = Drill };
        var sim = Enable(study, WithRule(rule, Spears));
        Learn(sim, node);
        var qualified = Evaluate(sim);
        Assert.Equal(14, qualified.TrainingDays);
        Works.Decide(sim, ConstructionAction.Suspend);
        var suspended = Evaluate(sim);
        Assert.Equal(access, suspended.EffectiveAccess);
        if (access == Penalized) Assert.Equal(19, suspended.TrainingDays);
        else Assert.Equal(Drill, Block(suspended, UnlockRequired).Requirement);
        Assert.Equal(Normal, qualified.EffectiveAccess);
        Works.Decide(sim, ConstructionAction.Authorize);
        Assert.Equal(14, Evaluate(Restore(sim)).TrainingDays);
        Assert.Single(sim.World.CaptureSnapshot().Progression.Decisions);
    }

    [Fact]
    public void SuspensionClosesAnInstitutionAndItsDownstreamDoctrineWithoutDeletingResearch()
    {
        var office = Works.Create(true, true, FacilityKind.CountyOffice);
        Econ.Close(office);
        var army = Army.Enable(office, Army.Build(War.A, 2000, 3, 2, 1));
        var parent = Study.Water with { SessionsRequired = 1 };
        var dependent = Manual with { Prerequisites = [parent.NodeId] };
        var study = Study.Open(army.World.CaptureSnapshot(), [dependent, parent], new ResearchOwner(War.A, Study.Academy, Pop.L1));
        var sim = Enable(study, WithRule(Standard,
            Spears with { RequiredFacility = FacilityKind.CountyOffice, Requirements = [Drill] }));
        Learn(sim, parent);
        Block(Evaluate(sim), CapabilityRequired);
        Learn(sim, dependent);
        var available = Evaluate(sim);
        Assert.True(available.Permitted);
        var revision = Study.At(sim, War.A).Revision;
        Works.Decide(sim, ConstructionAction.Suspend);
        Assert.Equal(FacilityKind.CountyOffice, Block(Evaluate(sim), FacilityRequired).Facility);
        Assert.Equal(Drill, Block(Evaluate(sim), CapabilitySuspended).Requirement);
        Assert.True(available.Permitted);
        Assert.Equal(0, Army.Roster(sim).Revision);
        sim = Restore(sim);
        Works.Decide(sim, ConstructionAction.Authorize);
        Assert.True(Evaluate(sim).Permitted);
        Assert.Equal(revision, Study.At(sim, War.A).Revision);
        Assert.Equal(0, Army.Roster(sim).Revision);
    }

    [Fact]
    public void UnconfiguredAndCommissioningSitesCannotImpersonateAWorkingFacility()
    {
        var catalog = WithRule(Standard, Spears with { RequiredFacility = FacilityKind.CountyOffice });
        Block(Evaluate(Enable(Standing(), catalog)), FacilityRequired);
        var office = Works.Create(true, true, FacilityKind.CountyOffice);
        var sim = Enable(Army.Enable(office, Army.Build(War.A, 2000, 3, 2, 1)), catalog);
        var commissioned = Evaluate(sim);
        Block(commissioned, FacilityRequired);
        Econ.Close(sim);
        Assert.True(Evaluate(sim).Permitted);
        Assert.False(commissioned.Permitted);
    }

    [Fact]
    public void MigrantsBringCultureAccessOnlyAfterActualRegistration()
    {
        var sim = Enable(Army.Enable(Pop.Create(), Army.Build(War.A, 2000, 3, 2, 1)),
            WithRule(Standard, Spears with { CultureId = River }));
        Block(Evaluate(sim), NoLocalRecruits);
        var evacuate = new PopulationCommandPayload(PopulationAction.Evacuate, War.A, Pop.L2, Pop.GroupB,
            3, 0, Pop.L1, 0, Map.RoadAb);
        Pop.Execute(sim, evacuate);
        var old = Evaluate(sim);
        Block(old, NoLocalRecruits);
        Pop.Execute(sim, new(PopulationAction.Settle, War.A, Pop.L1, Pop.GroupB, 3, 1));
        Assert.True(Evaluate(sim).Permitted);
        Assert.False(old.Permitted);
        Assert.Equal(0, Options(Restore(sim)).ArmyRevision);
    }

    [Fact]
    public void RegisteredHouseholdsWithoutMilitaryAgeMembersDoNotQualifyTheLocalCulture()
    {
        var initial = Standing().World.CaptureSnapshot();
        var changed = initial with
        {
            Population = initial.Population with
            {
                Registers = initial.Population.Registers.Select(r => r.LocalityId == Pop.L1
                    ? r with { Groups = [Assert.Single(r.Groups) with { MilitaryAgePerHousehold = 0 }] } : r).ToArray(),
            },
        };
        var sim = Enable(new(WorldState.Restore(changed)), Catalog());
        Assert.Equal(100, Pop.At(sim, Pop.L1).People);
        Assert.Equal(0, Pop.At(sim, Pop.L1).MilitaryAge);
        Block(Evaluate(sim), NoLocalRecruits);
    }

    [Fact]
    public void ADeployedWorkersDependantsCannotFillAnotherRecruitmentOrder()
    {
        var sim = Enable(Army.Enable(Levy.Create(), Army.Build(War.A, 2000, 3, 2, 1)), Catalog());
        Assert.True(Evaluate(sim).Permitted);
        Levy.Decide(sim, LevyAction.Raise, 20);
        Assert.True(Pop.At(sim, Pop.L1).MilitaryAge >= Spears.Manpower);
        Block(Evaluate(sim), NoLocalRecruits);
        Levy.Decide(sim, LevyAction.Disband);
        Assert.True(Evaluate(Restore(sim)).Permitted);
    }

    [Theory]
    [InlineData(RecruitmentIssue.ForeignControl)]
    [InlineData(RecruitmentIssue.Occupied)]
    [InlineData(RecruitmentIssue.NoSeat)]
    public void UnusableSeatsCannotRevealTheLocalRecruitPoolOrInstitutionStatus(RecruitmentIssue issue)
    {
        var initial = War.Initial(1800).World.CaptureSnapshot();
        var geo = initial.Geography;
        var changed = initial with
        {
            Geography = geo with
            {
                Locations = geo.Locations.Select(l => l.StopId != Map.A ? l : l with
                {
                    ControllerId = issue == ForeignControl ? War.B : War.A, Occupied = issue == Occupied,
                }).ToArray(),
            },
        };
        var source = issue == NoSeat ? new CampaignSimulation(WorldState.Restore(changed)) : Pop.Open(changed);
        var sim = Enable(Army.Enable(source, Army.Build(War.A, 1800, 3, 2, 1)),
            WithRule(Standard, Spears with { CultureId = River, RequiredFacility = FacilityKind.CountyOffice }));
        var result = Evaluate(sim);
        Assert.Equal(issue, Assert.Single(result.Blocks).Issue);
        Assert.Null(result.TrainingDays);
    }

    [Fact]
    public void ARealMarchChangesTheRecruitmentSiteAndLeavesThePreviousReportIntact()
    {
        var sim = Enable(Army.Enable(Pop.Create(), Army.Build(War.A, 2000, 3, 2, 1)),
            WithRule(Standard, Spears, Spears with { TypeId = new("unit_type:test/river"), CultureId = River }));
        var home = Options(sim);
        Assert.Equal(Pop.L1, home.LocalityId);
        Assert.True(Evaluate(sim).Permitted);
        var late = sim.World.Calendar.CurrentTurnDays().Last();
        War.Submit(sim, CampaignCommand.Create(new("command:recruitment/road"), sim.World.Entities.Single().Id, late,
            new MovementOrderPayload(War.ArmyA, [Map.RoadAb], TransportMode.Foot, MovementStance.Normal,
                late, MovementFallback.Wait)));
        sim.ResolveTurn();
        Block(Evaluate(sim), Marching);
        sim = Restore(sim);
        sim.ResolveTurn();
        var port = Options(sim);
        Assert.Equal(Pop.L2, port.LocalityId);
        Assert.Equal(home.ArmyRevision, port.ArmyRevision);
        Block(Evaluate(sim), NoLocalRecruits);
        Assert.True(Assert.Single(port.Types, t => t.Type.CultureId == River).Permitted);
        Assert.True(Assert.Single(home.Types, t => t.Type.CultureId == Han).Permitted);
    }

    [Fact]
    public void WarCommitmentTemporarilyBarsNewRecruitmentForEveryGeneral()
    {
        var sim = Create();
        War.Declare(sim);
        var initial = Options(sim);
        War.Decide(sim, War.A, WarAction.Commit, War.ArmyA);
        Block(Evaluate(sim), ArmyCommitted);
        Block(DeputyAccess(sim), ArmyCommitted);
        sim = Restore(sim);
        War.Decide(sim, War.A, WarAction.StandDown);
        Assert.True(Evaluate(sim).Permitted);
        Assert.Equal(21, DeputyAccess(sim).TrainingDays);
        Assert.Equal(initial.ArmyRevision, Options(sim).ArmyRevision);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACommanderAndASubordinateHaveDifferentAvailabilityEffects(bool commander)
    {
        var sim = Create();
        var affected = commander ? War.CommanderA : Deputy;
        void Change(ICharacterConditionAction action)
        {
            War.Submit(sim, CampaignCommand.Create(new($"command:recruitment/condition/{sim.World.Calendar.TurnIndex}"),
                CharacterConditionSystem.AuthoritativeActorId, sim.World.Calendar.Date,
                new CharacterConditionActionCommandPayload(action)));
            sim.ResolveTurn();
        }
        Change(new EnterCharacterCustodyAction(affected, CharacterConditionState.Default, CharacterCustodyStatus.Captive, War.RulerB));
        Block(DeputyAccess(sim), commander ? CommanderUnavailable : GeneralUnavailable);
        Assert.Equal(!commander, Evaluate(sim).Permitted);
        sim = Restore(sim);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(affected, out var person));
        Change(new ReleaseCharacterCustodyAction(affected, person.Condition));
        Assert.True(Evaluate(sim).Permitted);
        Assert.True(DeputyAccess(sim).Permitted);
    }

    [Theory]
    [InlineData(3, 1800)]
    [InlineData(6, 1199)]
    public void TransfersCannotExceedEitherCeilingEvenWhenTheArmyHasFreeSlots(int limit, int men)
    {
        var sim = Create(limit, men);
        var before = Army.Roster(sim);
        var wrong = Army.Request(sim, before, War.RulerA, War.A, Transfer, from: 1, to: 0);
        Assert.False(sim.Submit(wrong).IsValid);
        Assert.Same(before, Army.Roster(sim));
        var first = Options(sim).Capacity;
        Army.Decide(sim, Transfer);
        var smaller = Options(sim);
        Assert.Equal(first.Units - 1, smaller.Capacity.Units);
        Assert.Equal(first.Manpower - 300, smaller.Capacity.Manpower);
        Assert.Equal(1, smaller.ArmyRevision);
        var back = Army.Request(sim, Army.Roster(sim), War.RulerA, War.A, Transfer, from: 1, to: 0);
        Army.Execute(sim, back);
        Assert.Equal(first, Options(Restore(sim)).Capacity);
        Assert.Equal(Army.Inventory(before), Army.Inventory(Army.Roster(sim)));
    }

    [Fact]
    public void ReducedLimitsAllowRecoveryAndNeutralExchangeButNeverIncreaseAnOverage()
    {
        var sim = Create(2, 600);
        Assert.True(Options(sim).Capacity.OverCapacity);
        var before = Army.Inventory(Army.Roster(sim));
        Army.Decide(sim, Exchange);
        Assert.True(Options(sim).Capacity.OverCapacity);
        Assert.False(sim.Submit(Army.Request(sim, Army.Roster(sim), War.RulerA, War.A, Transfer, from: 1, to: 0)).IsValid);
        Army.Decide(sim, Transfer);
        Assert.False(Options(sim).Capacity.OverCapacity);
        Assert.Equal(0, Options(sim).Capacity.FreeSlots);
        Army.Decide(sim, Transfer);
        Assert.Equal(1, Options(sim).Capacity.FreeSlots);
        Assert.True(Evaluate(Restore(sim)).Permitted);
        Assert.Equal(before, Army.Inventory(Army.Roster(sim)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnExchangeCannotHideAnExtraSoldierOnEitherSide(bool reverse)
    {
        var army = Army.Enable(Pop.Open(War.Initial(1801).World.CaptureSnapshot()), Army.Build(War.A, 1801, 3, 2, 1));
        var profile = new GeneralCommandProfile(Deputy, 6, 600, [Standard]);
        var sim = Enable(army, new(1, [Spears], [profile]));
        var before = Army.Roster(sim);
        Assert.Equal(301, before.Contingents[0].Units[0].Manpower);
        Assert.Equal(300, before.Contingents[1].Units[0].Manpower);
        var exchange = Army.Request(sim, before, War.RulerA, War.A, Exchange, from: reverse ? 1 : 0, to: reverse ? 0 : 1);
        Assert.False(sim.Submit(exchange).IsValid);
        Assert.Same(before, Army.Roster(sim));
        var allowed = Enable(army, new(1, [Spears], [profile with { ManpowerLimit = 601 }]));
        Army.Execute(allowed, exchange);
        Assert.Equal(601, Army.Replay(allowed).World.Recruitment.GetOptions(War.ArmyA, Deputy)!.Capacity.Manpower);
    }

    [Fact]
    public void LaterActivationPreservesPastAssignmentsButGovernsTheNextOne()
    {
        var previous = Standing();
        var moved = Army.Request(previous, Army.Roster(previous), War.RulerA, War.A, Transfer, from: 1, to: 0);
        var result = Army.Execute(previous, moved);
        var sim = Enable(previous, Catalog(3, 900));
        Assert.True(Options(sim).Capacity.OverCapacity);
        Assert.Equal(4, Options(sim).Capacity.Units);
        Assert.Equal(result, Assert.Single(sim.World.Armies.CaptureSnapshot().Decisions));
        Army.Decide(sim);
        Assert.Equal(3, Options(Restore(sim)).Capacity.Units);
        Assert.False(sim.Submit(Army.Request(sim, Army.Roster(sim), War.RulerA, War.A, Transfer, from: 1, to: 0)).IsValid);
    }

    [Fact]
    public void ARecruitmentBanDoesNotDisbandOrPreventReorganizingExistingPersonnel()
    {
        var sim = Enable(Standing(), WithRule(Standard with { Access = Forbidden }, Spears, Bows));
        var before = Army.Inventory(Army.Roster(sim));
        var request = Army.Request(sim, Army.Roster(sim), War.CommanderA, War.A, Transfer, from: 1, to: 0);
        var unitId = Army.Roster(sim).Contingents[1].Units[0].UnitId;
        Army.Execute(sim, request);
        var roster = Army.Roster(sim);
        Assert.Contains(roster.Contingents[0].Units, u => u.UnitId == unitId);
        Assert.Equal(before, Army.Inventory(roster));
        Assert.All(Options(Restore(sim)).Types, t => Block(t, CategoryForbidden));
    }
}
