using System.Text.Json;
using static Simulation.Core.Tests.WarDecisionTests;
using static Simulation.Core.WarAction;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pact = Simulation.Core.Tests.DiplomaticDecisionTests;

namespace Simulation.Core.Tests;

public sealed class WarConsequenceTests
{
    private static WarParty Party(CampaignSimulation sim, EntityId faction) =>
        Current(sim).Parties.Single(p => p.FactionId == faction);

    private static LocationState Seat(CampaignSimulation sim) =>
        sim.World.Geography.Locations.Single(l => l.StopId == Objective);

    private static CampaignSimulation CoalitionCampaign(CaptivePolicy policy = CaptivePolicy.LeaderHolds,
        int attack = 1_100, int ally = 800)
    {
        var sim = Initial(attack: attack, ally: ally);
        Coalition(sim, captives: policy);
        WarDecisionTests.Declare(sim);
        CommitPrincipals(sim);
        Decide(sim, A, CallAlly, ally: C, treaty: Treaty);
        Decide(sim, C, Join, ArmyC, aim: WarAim.ClaimSeat);
        Decide(sim, A, BeginBattle);
        return sim;
    }

    private static PoliticalBattleResult SettleField(CampaignSimulation sim, WarAction a = Fight,
        WarAction b = Fight, WarAction? c = null)
    {
        Decide(sim, A, a);
        Decide(sim, B, b);
        if (c is WarAction ally) Decide(sim, C, ally);
        return Decide(sim, A, Resolve).Result.Result!;
    }

    [Fact]
    public void PrincipalCommitmentsCannotUseForeignCommandersOrAnUninvitedThirdParty()
    {
        var sim = Initial();
        WarDecisionTests.Declare(sim);
        Assert.False(sim.Submit(Order(sim, A, Commit, ArmyB)).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Commit, ArmyC)).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Join, ArmyC, aim: WarAim.Assist)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Commit, ArmyA) with { IssuingActor = CommanderA }).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Commit)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Commit, ArmyA, treaty: Treaty)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Commit, new("army:missing"))).IsValid);
        Decide(sim, A, Commit, ArmyA);
        Assert.False(sim.Submit(Order(sim, A, BeginBattle)).IsValid);
        Assert.Equal(CommanderA, Party(sim, A).CommanderId);
        Decide(sim, B, Commit, ArmyB);
        Decide(sim, A, StandDown);
        Assert.Equal(WarRole.Principal, Party(sim, A).Role);
        Assert.Null(Party(sim, A).CommanderId);
        Assert.Null(Party(sim, A).ArmyId);
        Assert.False(sim.Submit(Order(sim, A, BeginBattle)).IsValid);
        Decide(sim, A, Commit, ArmyA);
        Decide(sim, A, BeginBattle);
        Assert.Equal(WarStatus.Engaged, Current(sim).Status);
    }

    [Fact]
    public void ACompetingOrderMustReadTheNewWarRevisionAfterTheFirstResolves()
    {
        var sim = Initial();
        WarDecisionTests.Declare(sim);
        var second = Order(sim, B, Commit, ArmyB, priority: 1);
        var first = Order(sim, A, Commit, ArmyA, priority: -1);
        Submit(sim, second);
        Submit(sim, first);
        var changes = sim.ResolveTurn();
        Assert.Equal(first.CommandId, changes[0].CausalId);
        Assert.IsType<WarResolvedEventPayload>(changes[0].Payload);
        Assert.Equal(second.CommandId, changes[1].CausalId);
        Assert.IsType<CommandCancelledEventPayload>(changes[1].Payload);
        Assert.Equal(2, Current(sim).Revision);
        Assert.Null(Party(sim, B).ArmyId);
        Assert.False(sim.Submit(second with { IssuedDate = sim.World.Calendar.Date }).IsValid);
        Decide(sim, B, Commit, ArmyB);
        Assert.Equal(ArmyB, Party(sim, B).ArmyId);
    }

    [Fact]
    public void CallsRequireAnActiveDirectionalObligationAndAnIndependentAnswer()
    {
        var sim = Initial();
        WarDecisionTests.Declare(sim);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: C, treaty: Treaty)).IsValid);
        var obligation = TreatyLink(TreatyClauseKind.Alliance, C, A);
        Pact.Act(sim, A, DiplomaticAction.Propose, new(1, [A, C], [obligation]), treaty: Treaty);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: C, treaty: Treaty)).IsValid);
        Pact.Act(sim, C, DiplomaticAction.Ratify, treaty: Treaty);
        CommitPrincipals(sim);
        Assert.False(sim.Submit(Order(sim, B, CallAlly, ally: C, treaty: Treaty)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: A, treaty: Treaty)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: B, treaty: Treaty)).IsValid);
        Decide(sim, A, CallAlly, ally: C, treaty: Treaty);
        Assert.Equal(WarRole.Invited, Party(sim, C).Role);
        Assert.False(sim.World.Wars.AtWar(C, B));
        Assert.False(sim.Submit(Order(sim, A, BeginBattle)).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Join, ArmyC, aim: WarAim.Assist) with { IssuingActor = RulerA }).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Join, ArmyC, aim: WarAim.ClaimSeat)).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Join, ArmyA, aim: WarAim.Assist)).IsValid);
        var oldRisk = sim.World.Diplomacy.Evaluate(Treaty, A).Risk;
        Decide(sim, C, Decline);
        Assert.Equal(WarRole.Declined, Party(sim, C).Role);
        Assert.False(sim.World.Wars.AtWar(C, B));
        Assert.Equal(1, sim.World.Wars.GetRefusals(A, C));
        Assert.Equal(0, sim.World.Wars.GetRefusals(C, A));
        Assert.True(sim.World.Diplomacy.Evaluate(Treaty, A).Risk > oldRisk);
        Assert.Equal(TreatyStatus.Active, sim.World.Diplomacy.GetAgreement(Treaty)!.Status);
        Assert.Equal(0, sim.World.Diplomacy.GetBreachCount(C));
        Assert.False(sim.Submit(Order(sim, C, Join, ArmyC, aim: WarAim.Assist)).IsValid);
        Assert.Equal(2, Decide(sim, A, BeginBattle).Result.Setup!.Contingents.Count);
    }

    [Fact]
    public void AnAllianceInTheOtherDirectionCannotSummonTheBeneficiary()
    {
        var sim = Initial();
        Alliance(sim, leader: C, ally: A);
        WarDecisionTests.Declare(sim);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: C, treaty: Treaty)).IsValid);
    }

    [Fact]
    public void UnpaidOrWrongObjectivePledgesCannotMobilizeACoalition()
    {
        var mismatch = Initial();
        Coalition(mismatch, stop: Map.C);
        WarDecisionTests.Declare(mismatch);
        Assert.False(mismatch.Submit(Order(mismatch, A, CallAlly, ally: C, treaty: Treaty)).IsValid);

        var sim = Initial();
        Coalition(sim, paid: false);
        WarDecisionTests.Declare(sim);
        Assert.False(sim.Submit(Order(sim, A, CallAlly, ally: C, treaty: Treaty)).IsValid);
        Pact.Act(sim, C, DiplomaticAction.Pay, clause: Aid, treaty: Treaty);
        Decide(sim, A, CallAlly, ally: C, treaty: Treaty);
        Assert.Equal(10, sim.World.Diplomacy.GetAgreement(Treaty)!.CoalitionFund);
        Decide(sim, C, Join, ArmyC, aim: WarAim.ClaimSeat);
        Assert.Equal(WarAim.ClaimSeat, Party(sim, C).Aim);
        Assert.True(sim.World.Wars.AtWar(C, B));
        Assert.False(sim.World.Wars.AtWar(C, A));
        Assert.Equal(10, sim.World.Diplomacy.GetAgreement(Treaty)!.CoalitionFund);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("marching")]
    [InlineData("hungry")]
    [InlineData("leaderless")]
    public void CommitRequiresACommandedStationaryAndProvisionedArmyWithAValidRoute(string reason)
    {
        var opened = Initial();
        WarDecisionTests.Declare(opened);
        var world = opened.World.CaptureSnapshot();
        var map = world.Geography;
        var army = map.Armies.Single(a => a.ArmyId == ArmyA);
        if (reason == "blocked")
            map = map with { Routes = map.Routes.Select(r => r with
                { ControlState = RouteControlState.Blockaded, ControllerId = B }).ToArray() };
        if (reason == "marching")
            army = army with { PlannedRouteIds = [Map.RoadAb], DestinationStopId = Objective };
        if (reason == "hungry") army = army with { Supply = 0 };
        if (reason == "leaderless")
            world = world with { Crises = world.Crises with
                { Garrisons = world.Crises.Garrisons.Where(g => g.ArmyId != ArmyA).ToArray() } };
        var sim = new CampaignSimulation(WorldState.Restore(world with
        {
            Geography = map with { Armies = map.Armies.Select(a => a.ArmyId == ArmyA ? army : a).ToArray() },
        }));
        Assert.False(sim.Submit(Order(sim, A, Commit, ArmyA)).IsValid);
        Assert.Null(Party(sim, A).ArmyId);
    }

    [Fact]
    public void AnExecutiveCannotDismissACommittedAllyUntilThePledgeEnds()
    {
        var sim = Mobilized(withAlly: true);
        Assert.False(sim.Submit(Order(sim, A, StandDown, ally: C)).IsValid);
        Pact.Act(sim, C, DiplomaticAction.Withdraw, treaty: Treaty);
        Assert.False(sim.World.Wars.AtWar(C, B));
        Assert.False(sim.Submit(Order(sim, A, BeginBattle)).IsValid);
        Assert.False(sim.Submit(Order(sim, B, StandDown, ally: C)).IsValid);
        Decide(sim, A, StandDown, ally: C);
        Assert.Equal(WarRole.Released, Party(sim, C).Role);
        Assert.Null(Party(sim, C).ArmyId);
        Assert.Equal(2, Decide(sim, B, BeginBattle).Result.Setup!.Contingents.Count);
    }

    [Fact]
    public void AnExpiredAllianceCannotSendTroopsThroughAnOldInvitation()
    {
        var sim = Initial();
        Alliance(sim);
        WarDecisionTests.Declare(sim);
        Decide(sim, A, CallAlly, ally: C, treaty: Treaty);
        Submit(sim, Order(sim, C, Join, ArmyC, aim: WarAim.Assist));
        Submit(sim, Pact.Order(sim, C, DiplomaticAction.Withdraw, treaty: Treaty) with { Priority = -1 });
        var events = sim.ResolveTurn();
        Assert.IsType<DiplomaticResolvedEventPayload>(events[0].Payload);
        Assert.IsType<CommandCancelledEventPayload>(events[1].Payload);
        Assert.False(sim.World.Wars.AtWar(B, C));
        Assert.Equal(0, sim.World.Wars.GetRefusals(A, C));
        Decide(sim, A, StandDown, ally: C);
        Assert.Equal(WarRole.Released, Party(sim, C).Role);
    }

    [Fact]
    public void PoliticalSetupPreservesSeparateCommandAndActualApproachRoutes()
    {
        var sim = Engaged(withAlly: true);
        var setup = Current(sim).Setup!;
        Assert.Equal(1, setup.ContractVersion);
        Assert.Equal(Id, setup.WarId);
        Assert.Equal(setup.BeganOn.AddDays(WarSystem.OrderDays), setup.OrdersDue);
        Assert.Equal(Objective, setup.Location.LocationId);
        Assert.Equal(TerrainType.River, setup.Location.Terrain);
        Assert.Equal(CampaignWeather.Clear, setup.Location.Weather);
        Assert.Contains(BattleFrontType.Port, setup.Location.Fronts);
        Assert.Contains(BattleFrontType.RiverCrossing, setup.Location.Fronts);
        Assert.Equal(3, setup.Contingents.Count);
        Assert.Equal(3, setup.Contingents.Select(p => p.CommanderId).Distinct().Count());
        foreach (var contingent in setup.Contingents)
        {
            var f = contingent.FactionId;
            Assert.Equal(Army(f), contingent.ArmyId);
            Assert.Equal(Commander(f), contingent.CommanderId);
            Assert.Equal(f == B ? WarSide.Defense : WarSide.Attack, contingent.Side);
            Assert.Equal(f == B ? WarAim.HoldSeat : f == C ? WarAim.Assist : WarAim.SecureSeat, contingent.Aim);
            Assert.Equal(10_000, contingent.Supply);
            if (f == B)
            {
                Assert.Empty(contingent.ApproachRoutes);
                Assert.Equal(0, contingent.ApproachCost);
            }
            else
            {
                Assert.Equal(f == A ? Map.RoadAb : Map.RoadBc, Assert.Single(contingent.ApproachRoutes));
                Assert.InRange(contingent.ApproachCost, 1, WarSystem.MaximumApproachCost);
            }
        }

        Assert.False(sim.Submit(Order(sim, C, Fight) with { IssuingActor = CommanderA }).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Withdraw) with { IssuingActor = RulerA }).IsValid);
        Assert.False(sim.Submit(Order(sim, C, Fight) with { IssuingActor = RulerC }).IsValid);
        Assert.False(sim.Submit(Order(sim, A, Resolve)).IsValid);
        var command = Order(sim, A, Fight);
        var payload = Assert.IsType<WarCommandPayload>(command.Payload);
        Assert.False(sim.Submit(command with { Payload = payload with { BattleId = new("battle:other") } }).IsValid);
        Assert.False(sim.Submit(command with { Payload = payload with { BattleId = null } }).IsValid);
        Assert.False(sim.Submit(Order(sim, B, Fight) with { Phase = ResolutionPhase.WarReview }).IsValid);
        Decide(sim, C, Withdraw);
        Assert.Equal(FieldOrder.Withdraw, Party(sim, C).Order);
        Assert.Equal(FieldOrder.Undecided, Party(sim, A).Order);
        Assert.True(sim.World.Wars.AtWar(C, B));
        Assert.Equal(TreatyStatus.Active, sim.World.Diplomacy.GetAgreement(Treaty)!.Status);
    }

    [Fact]
    public void AnAlliedContingentCanMakeTheDifferenceButCannotBeForcedToStay()
    {
        var winning = Engaged(withAlly: true, attack: 1_100);
        var losing = Engaged(withAlly: true, attack: 1_100);
        var victory = SettleField(winning, c: Fight);
        var defeat = SettleField(losing, c: Withdraw);
        Assert.Equal(WarSide.Attack, victory.Winner);
        Assert.Equal(1_900, victory.AttackStrength);
        Assert.Equal(1_500, victory.DefenseStrength);
        Assert.Equal(WarSide.Defense, defeat.Winner);
        Assert.Equal(1_100, defeat.AttackStrength);
        Assert.Equal(1_500, defeat.DefenseStrength);
        var report = Assert.Single(defeat.Performance, p => p.CommanderId == CommanderC);
        Assert.Equal(FieldDisposition.Withdrew, report.Disposition);
        Assert.Equal(0, report.StrengthCommitted);
        Assert.Null(report.FightingSide);
        Assert.Equal(B, defeat.ControllerId);
        Assert.Equal(A, victory.ControllerId);
        Assert.Equal(CommanderA, defeat.Capture!.PrisonerId);
        Assert.Equal(CommanderB, defeat.Capture.CaptorId);
        Assert.Equal(3, defeat.Performance.Select(p => p.MemoryId).Distinct().Count());
    }

    [Fact]
    public void APostMusterTreatyExitRemovesTheForceEvenAfterItOrderedAnAttack()
    {
        var sim = Engaged(withAlly: true, attack: 1_100);
        Decide(sim, C, Fight);
        Pact.Act(sim, C, DiplomaticAction.Withdraw, treaty: Treaty);
        var outcome = SettleField(sim);
        var c = Assert.Single(outcome.Performance, row => row.FactionId == C);
        Assert.Equal(FieldDisposition.TreatyExit, c.Disposition);
        Assert.Equal(0, c.StrengthCommitted);
        Assert.Equal(1_100, outcome.AttackStrength);
        Assert.Equal(WarSide.Defense, outcome.Winner);
        Assert.Equal(3, Current(sim).Setup!.Contingents.Count);
        Assert.False(sim.World.Wars.AtWar(B, C));
    }

    [Fact]
    public void WaitingForUnansweredOrdersCannotTurnSilenceIntoAnAttack()
    {
        var sim = Engaged();
        Decide(sim, A, Fight);
        Assert.False(sim.Submit(Order(sim, A, Resolve)).IsValid);
        var until = Current(sim).Setup!.OrdersDue;
        while (sim.World.Calendar.Date.CompareTo(until) <= 0) sim.ResolveTurn();
        Assert.False(sim.Submit(Order(sim, B, Fight)).IsValid);
        var result = Decide(sim, A, Resolve).Result.Result!;
        Assert.Equal(0, result.DefenseStrength);
        Assert.Null(result.Capture);
        Assert.Equal(0, result.Performance.Single(p => p.FactionId == B).StrengthCommitted);
    }

    [Fact]
    public void AtParityTheDefendingForceHoldsAndAnAbsentDefenderDoesNotGetTheAcceptanceBonus()
    {
        var tie = Engaged(attack: 1_500);
        var held = SettleField(tie);
        Assert.Equal(held.AttackStrength, held.DefenseStrength);
        Assert.Equal(WarSide.Defense, held.Winner);
        Assert.Equal(B, Seat(tie).ControllerId);

        var uncontested = Engaged(attack: 50);
        var empty = SettleField(uncontested, b: Withdraw);
        Assert.Equal(0, empty.DefenseStrength);
        Assert.Equal(WarSide.Attack, empty.Winner);
        Assert.Null(empty.Capture);
        Assert.True(uncontested.World.Characters.TryGetCharacterProfile(CommanderB, out var released));
        Assert.Equal(CharacterCustodyStatus.Free, released.Condition.CustodyStatus);
    }

    [Fact]
    public void VictoryChangesOnlyOccupationAndLeavesACaptorMemoryAndPrestige()
    {
        var sim = Engaged();
        var before = sim.World.CaptureSnapshot();
        var result = SettleField(sim);
        Assert.Equal(WarStatus.Aftermath, Current(sim).Status);
        Assert.Equal(Current(sim).Setup!.BattleId, result.BattleId);
        Assert.Equal(A, result.ControllerId);
        Assert.True(Seat(sim).Occupied);
        var expected = before.Geography with
        {
            Locations = before.Geography.Locations.Select(l => l.StopId == Objective
                ? l with { ControllerId = A, Occupied = true } : l).ToArray(),
        };
        var after = sim.World.CaptureSnapshot();
        Assert.Equal(Encode(expected), Encode(after.Geography));
        Assert.Equal(Encode(before.Politics), Encode(after.Politics));
        Assert.Equal(Encode(before.CharacterResources), Encode(after.CharacterResources));
        Assert.Equal(Encode(before.Careers), Encode(after.Careers));
        var capture = Assert.IsType<OfficerCapture>(result.Capture);
        Assert.Equal(CommanderB, capture.PrisonerId);
        Assert.Equal(CommanderA, capture.CaptorId);
        Assert.Equal(CharacterConditionIds.DeriveActionEventId(result.ResolvedOn, capture.SourceCommandId), capture.SourceEventId);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(CommanderB, out var prisoner));
        Assert.Equal(CharacterCustodyStatus.Captive, prisoner.Condition.CustodyStatus);
        Assert.Equal(CommanderA, prisoner.Condition.CustodianId);
        Assert.True(sim.World.Relationships.TryGetSubjectHistory(CommanderB, out var history));
        var memory = Assert.Single(history.DetailedRelationships.Single(r => r.TargetCharacterId == CommanderA).Memories);
        Assert.Equal(capture.SourceEventId, memory.SourceEventId);
        Assert.Equal(RelationshipMemorySourceKind.CharacterCondition, memory.SourceKind);
        Assert.True(sim.World.Wars.GetPrestige(CommanderA) > 0);
        foreach (var p in result.Performance)
            Assert.Equal(p.PrestigeChange, sim.World.Wars.GetPrestige(p.CommanderId));
        Assert.False(sim.Submit(Order(sim, A, Resolve)).IsValid);
        Assert.False(sim.Submit(Order(sim, B, Resolve)).IsValid);
        Assert.Equal(SimulationChecksum.Compute(after), SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void AnActiveCharterAwardsTheObjectiveOnlyToItsContributingBeneficiary()
    {
        var sim = CoalitionCampaign();
        var setup = Current(sim).Setup!;
        var claimant = Assert.Single(setup.Contingents, c => c.FactionId == C);
        Assert.Equal(WarAim.ClaimSeat, claimant.Aim);
        Assert.Equal(CoalitionId, claimant.CoalitionId);
        var result = SettleField(sim, c: Fight);
        Assert.Equal(C, result.ControllerId);
        Assert.Equal(C, Seat(sim).ControllerId);
        Assert.Equal(CommanderA, result.Capture!.CaptorId);
        Assert.Equal(10, sim.World.Diplomacy.GetAgreement(Treaty)!.CoalitionFund);
        Assert.Equal(Gatekeeper(B), Seat(sim).LegalAppointeeId);
    }

    [Theory]
    [InlineData(CaptivePolicy.LeaderHolds)]
    [InlineData(CaptivePolicy.CaptorKeeps)]
    [InlineData(CaptivePolicy.Exchange)]
    public void CoalitionCaptivePolicyDistinguishesTheStrongestFighterFromThePrincipal(CaptivePolicy policy)
    {
        var sim = CoalitionCampaign(policy, ally: 2_100);
        var result = SettleField(sim, c: Fight);
        Assert.Equal(C, result.ControllerId);
        Assert.True(sim.World.Characters.TryGetCharacterProfile(CommanderB, out var prisoner));
        if (policy == CaptivePolicy.Exchange)
        {
            Assert.Null(result.Capture);
            Assert.Equal(CharacterCustodyStatus.Free, prisoner.Condition.CustodyStatus);
            Assert.Null(prisoner.Condition.CustodianId);
            return;
        }
        var expected = policy == CaptivePolicy.CaptorKeeps ? CommanderC : CommanderA;
        Assert.Equal(expected, result.Capture!.CaptorId);
        Assert.Equal(CharacterCustodyStatus.Captive, prisoner.Condition.CustodyStatus);
        Assert.Equal(expected, prisoner.Condition.CustodianId);
    }

    [Fact]
    public void AWithdrawnCharterBeneficiaryCannotReceiveAnAwardOrTakePrisoners()
    {
        var sim = CoalitionCampaign(CaptivePolicy.CaptorKeeps, attack: 2_000, ally: 2_100);
        var result = SettleField(sim, c: Withdraw);
        Assert.Equal(A, result.ControllerId);
        Assert.Equal(CommanderA, result.Capture!.CaptorId);
        Assert.Equal(A, Seat(sim).ControllerId);
    }

    [Fact]
    public void ACommanderLostAfterIssuingOrdersCannotContributeOrReceiveTheSeat()
    {
        var sim = CoalitionCampaign(attack: 2_000, ally: 2_100);
        Decide(sim, C, Fight);
        Submit(sim, CampaignCommand.Create(new("command:war/incapacity"), CharacterConditionSystem.AuthoritativeActorId,
            sim.World.Calendar.Date, new CharacterConditionActionCommandPayload(
                new IncapacitateCharacterAction(CommanderC, CharacterConditionState.Default))));
        Assert.IsType<CharacterConditionActionResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        var result = SettleField(sim);
        Assert.Equal(A, result.ControllerId);
        Assert.Equal(2_000, result.AttackStrength);
        Assert.Equal(FieldDisposition.Unavailable, result.Performance.Single(p => p.FactionId == C).Disposition);
    }

    [Fact]
    public void TheDefenderCanInviteASeparateAllyToHoldItsSeat()
    {
        var sim = Initial();
        Alliance(sim, leader: B);
        WarDecisionTests.Declare(sim);
        CommitPrincipals(sim);
        Decide(sim, B, CallAlly, ally: C, treaty: Treaty);
        Decide(sim, C, Join, ArmyC, aim: WarAim.Assist);
        Decide(sim, B, BeginBattle);
        var result = SettleField(sim, c: Fight);
        Assert.Equal(2_300, result.DefenseStrength);
        Assert.Equal(WarSide.Defense, result.Winner);
        Assert.Equal(B, result.ControllerId);
        Assert.Equal(WarSide.Defense, Assert.Single(result.Performance, p => p.FactionId == C).FightingSide);
    }

    [Theory]
    [InlineData(PeaceTerms.RestoreDefender)]
    [InlineData(PeaceTerms.KeepControl)]
    public void PeaceNeedsEveryParticipantAndResolvesControlExactlyOnce(PeaceTerms terms)
    {
        var sim = CoalitionCampaign();
        SettleField(sim, c: Fight);
        var start = Seat(sim);
        Decide(sim, B, ProposePeace, terms: terms);
        Assert.Equal(RulerB, Party(sim, B).PeaceSignerId);
        Assert.False(sim.Submit(Order(sim, B, AcceptPeace)).IsValid);
        Assert.False(sim.Submit(Order(sim, A, AcceptPeace) with { IssuingActor = RulerB }).IsValid);
        Decide(sim, A, AcceptPeace);
        Assert.True(Current(sim).Active);
        Assert.Equal(C, Seat(sim).ControllerId);
        Assert.True(Seat(sim).Occupied);
        var signed = sim.World.Calendar.Date;
        Decide(sim, C, AcceptPeace);
        Assert.False(Current(sim).Active);
        Assert.Equal(WarStatus.Settled, Current(sim).Status);
        Assert.Equal(WarExit.Peace, Current(sim).Exit);
        Assert.Equal(signed.AddDays(WarSystem.TruceDays), Current(sim).TruceUntil);
        Assert.False(sim.World.Wars.AtWar(A, B));
        Assert.False(sim.World.Wars.AtWar(C, B));
        Assert.Equal(terms == PeaceTerms.KeepControl ? C : B, Seat(sim).ControllerId);
        Assert.False(Seat(sim).Occupied);
        Assert.Equal(start.LegalAppointeeId, Seat(sim).LegalAppointeeId);
        Assert.Equal(start.LocalAcceptance, Seat(sim).LocalAcceptance);
        Assert.Equal(start.Stores, Seat(sim).Stores);
        Assert.Equal(start.Claims.ToArray(), Seat(sim).Claims.ToArray());
        Assert.False(sim.Submit(Order(sim, C, AcceptPeace)).IsValid);
    }

    [Fact]
    public void DepartingCharterBeneficiaryRetainsARequiredVoteOverItsCapturedSeat()
    {
        var sim = CoalitionCampaign();
        SettleField(sim, c: Fight);
        Assert.Equal(C, Seat(sim).ControllerId);
        Pact.Act(sim, C, DiplomaticAction.Withdraw, treaty: Treaty);
        Assert.Equal(TreatyStatus.Dissolved, sim.World.Diplomacy.GetAgreement(Treaty)!.Status);
        Assert.False(sim.World.Wars.AtWar(C, B));
        Assert.True(sim.World.Wars.CanParticipate(Id, C));
        Decide(sim, A, ProposePeace, terms: PeaceTerms.RestoreDefender);
        Decide(sim, B, AcceptPeace);
        Assert.True(Current(sim).Active);
        Assert.Null(Party(sim, C).PeaceSignerId);
        Assert.Equal(C, Seat(sim).ControllerId);
        Assert.True(Seat(sim).Occupied);
        Decide(sim, C, AcceptPeace);
        Assert.Equal(WarStatus.Settled, Current(sim).Status);
        Assert.Equal(B, Seat(sim).ControllerId);
        Assert.False(Seat(sim).Occupied);
    }

    [Fact]
    public void RejectingPeaceResetsAllSignaturesWithoutChangingOccupation()
    {
        var sim = Engaged(withAlly: true);
        SettleField(sim, c: Withdraw);
        Decide(sim, B, ProposePeace, terms: PeaceTerms.RestoreDefender);
        Decide(sim, A, AcceptPeace);
        var prior = Seat(sim);
        Decide(sim, C, RejectPeace);
        Assert.Null(Current(sim).Proposal);
        Assert.All(Current(sim).Parties, p => Assert.Null(p.PeaceSignerId));
        Assert.True(sim.World.Wars.AtWar(A, B));
        Assert.Equal(prior.ControllerId, Seat(sim).ControllerId);
        Assert.Equal(prior.Occupied, Seat(sim).Occupied);
        Assert.False(sim.Submit(Order(sim, A, AcceptPeace)).IsValid);
    }

    [Fact]
    public void TheArmisticeStopsASecondDeclarationWithAFreshWarAndCommandIdUntilExpiry()
    {
        var sim = Engaged();
        SettleField(sim);
        Decide(sim, A, ProposePeace, terms: PeaceTerms.RestoreDefender);
        Decide(sim, B, AcceptPeace);
        var until = Current(sim).TruceUntil!.Value;
        var source = new EntityId("command:war/new");
        var next = WarSystem.WarId(A, source);
        CampaignCommand NewDeclaration() => Opening(sim) with
        {
            CommandId = source,
            Payload = new WarCommandPayload(WarAction.Declare, next, A, 0, new(1, B, Objective, WarGround.Conquest)),
        };
        Assert.False(sim.Submit(NewDeclaration()).IsValid);
        while (sim.World.Calendar.Date.CompareTo(until) < 0) sim.ResolveTurn();
        Submit(sim, NewDeclaration());
        Assert.IsType<WarResolvedEventPayload>(Assert.Single(sim.ResolveTurn()).Payload);
        Assert.Equal(WarStatus.Mobilizing, sim.World.Wars.GetWar(next)!.Status);
    }

    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, SimulationJson.CreateOptions());
}
