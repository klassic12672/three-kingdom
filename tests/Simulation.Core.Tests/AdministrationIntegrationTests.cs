using static Simulation.Core.AdministrationAction;
using static Simulation.Core.Tests.AdministrationDecisionTests;
using Crisis = Simulation.Core.Tests.CrisisDecisionTests;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class AdministrationIntegrationTests
{
    [Fact]
    public void DirectRuleProfessionalServiceAndAVacancyProduceDifferentHarvests()
    {
        var direct = Create();
        var capable = Create();
        var novice = Open(Econ.Create().World.CaptureSnapshot(), competence: 0);
        Appoint(capable);
        Appoint(novice);
        Econ.Close(direct);
        Econ.Close(direct);
        Assert.Equal(750, Statement(direct).Efficiency);
        Assert.Equal(1_000, Statement(capable).Efficiency);
        Assert.Equal(500, Statement(novice).Efficiency);
        Assert.True(Econ.Last(capable, Pop.L1).Harvest > Econ.Last(direct, Pop.L1).Harvest);
        Assert.True(Econ.Last(direct, Pop.L1).Harvest > Econ.Last(novice, Pop.L1).Harvest);
        Assert.Equal(500, Statement(capable).EffectiveAcceptance);
        Assert.Equal(700, Statement(capable).Commitment);
        Assert.Equal(War.CommanderA, Statement(capable).AdministratorId);
        Decide(capable, War.CommanderA, Resign);
        Assert.Equal(500, Statement(capable).Efficiency);
        Assert.Null(Statement(capable).AdministratorId);
        Assert.Equal(500, capable.World.Geography.AcceptanceAt(Map.A));
        Restore(capable);
    }

    [Fact]
    public void CorruptionUsesCommitmentAndCarriesFractionalLeakageAcrossCloses()
    {
        var sim = Open(Econ.Create().World.CaptureSnapshot(), integrity: 250);
        Appoint(sim);
        long gross = 0, leakage = 0, net = 0;
        for (int turn = 0; turn < 10; turn++)
        {
            if (turn == 0) Econ.Close(sim, Econ.Policy(sim, Pop.L1, 333));
            else Econ.Close(sim);
            var report = Statement(sim);
            Assert.Equal(700, report.Commitment);
            Assert.Equal(report.GrossTax, report.Leakage + report.Retained + report.Remitted);
            Assert.Equal(0, report.Retained);
            Assert.Equal(report.Remitted, Econ.Last(sim, Pop.L1).TaxCollected);
            gross += report.GrossTax;
            leakage += report.Leakage;
            net += report.Remitted;
            if (turn == 4) sim = Restore(sim);
        }
        Assert.True(leakage > 0);
        Assert.Equal(gross * 750 * 300 / 1_000_000, leakage);
        Assert.Equal(net, sim.World.Economy.GetTreasury(War.A));
        Assert.Equal(0, sim.World.Administration.GetBalance(War.CommanderA));
        Restore(sim);
    }

    [Theory]
    [InlineData(GrantKind.Personal, false)]
    [InlineData(GrantKind.Personal, true)]
    [InlineData(GrantKind.Tributary, false)]
    [InlineData(GrantKind.Tributary, true)]
    public void GrantsSplitExistingTaxAndFundCooperationWhileRevocationEndsOnlyFutureRights(GrantKind kind, bool hereditary)
    {
        var sim = Create();
        var beneficiary = kind == GrantKind.Personal ? War.CommanderA : Bloc;
        var other = kind == GrantKind.Personal ? Bloc : War.CommanderA;
        long reserve = sim.World.SubfactionGovernance.GetReserve(War.A);
        long treatyFunds = sim.World.Diplomacy.GetBalance(War.A);
        long privateFunds = sim.World.CharacterResources.GetWealth(War.CommanderA);
        Appoint(sim);
        var issued = Decide(sim, War.RulerA, Grant, kind: kind, hereditary: hereditary);
        var grant = Assert.IsType<LandGrant>(issued.Result.Grant);
        Assert.Equal(AdministrationSystem.GrantId(Estate, issued.CommandId), grant.GrantId);
        Assert.Equal(Estate, grant.EstateId);
        Assert.Equal(War.CommanderA, grant.OwnerId);
        Assert.Equal(beneficiary, grant.SubfactionId ?? grant.OwnerId);
        Assert.Equal(GrantStatus.Active, grant.Status);
        Assert.Equal(hereditary, grant.Hereditary);
        Assert.Equal(850, Statement(sim).Commitment);
        Assert.False(sim.Submit(Order(sim, War.CommanderA, Invest)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant, kind: kind)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.CommanderA, Revoke)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Confirm)).IsValid);
        long collected = 0, retained = 0;
        for (int turn = 0; turn < 5; turn++)
        {
            if (turn == 0) Econ.Close(sim, Econ.Policy(sim, Pop.L1, 333));
            else Econ.Close(sim);
            var report = Statement(sim);
            Assert.Equal(beneficiary, report.BeneficiaryId);
            Assert.Equal(0, report.Leakage);
            Assert.Equal(report.GrossTax, report.Retained + report.Remitted);
            Assert.Equal(report.Remitted, Econ.Last(sim, Pop.L1).TaxCollected);
            collected += report.GrossTax;
            retained += report.Retained;
            if (turn == 1) sim = Restore(sim);
        }
        Assert.Equal(collected / (kind == GrantKind.Personal ? 4 : 2), retained);
        Assert.Equal(retained, sim.World.Administration.GetBalance(beneficiary));
        Assert.Equal(0, sim.World.Administration.GetBalance(other));
        Assert.Equal(collected, retained + sim.World.Economy.GetTreasury(War.A));
        Assert.False(sim.Submit(Order(sim, Heir, Invest)).IsValid);
        Decide(sim, War.CommanderA, Invest);
        Assert.Equal(50, Seat(sim).Mandate.Cooperation);
        Assert.Equal(550, Statement(sim).EffectiveAcceptance);
        Assert.Equal(500, sim.World.Geography.AcceptanceAt(Map.A));
        var balance = retained - AdministrationSystem.InvestmentCost + Statement(sim).Retained;
        Assert.Equal(balance, sim.World.Administration.GetBalance(beneficiary));

        Decide(sim, War.RulerA, Revoke);
        Assert.Null(Seat(sim).Mandate.Grant);
        Assert.Equal(hereditary ? -150 : -50, Seat(sim).Mandate.Cooperation);
        Assert.Equal(hereditary ? 350 : 450, Statement(sim).EffectiveAcceptance);
        Assert.Equal(0, Statement(sim).Retained);
        Assert.Equal(Statement(sim).GrossTax, Statement(sim).Remitted);
        Assert.Equal(balance, sim.World.Administration.GetBalance(beneficiary));
        Assert.Equal(War.CommanderA, Seat(sim).EstateOwnerId);
        Assert.Equal(War.CommanderA, Assert.Single(sim.World.CharacterEstateHoldings.Holdings).OwnerCharacterId);
        Assert.Equal(reserve, sim.World.SubfactionGovernance.GetReserve(War.A));
        Assert.Equal(treatyFunds, sim.World.Diplomacy.GetBalance(War.A));
        Assert.Equal(privateFunds, sim.World.CharacterResources.GetWealth(War.CommanderA));
        Restore(sim);
    }

    [Fact]
    public void ATributaryLeaderCanSetTheFullRateButCannotSpendTheParentTreasury()
    {
        var sim = Create();
        Appoint(sim);
        Decide(sim, War.RulerA, Grant, kind: GrantKind.Tributary);
        Assert.Equal(500, Seat(sim).DelegatedTaxLimit);
        var tax = Econ.Policy(sim, Pop.L1, 500) with { IssuingActor = War.CommanderA };
        Assert.False(sim.Submit(tax with
        {
            Payload = ((EconomicPolicyCommandPayload)tax.Payload) with { FundRelief = true },
        }).IsValid);
        Econ.Close(sim, tax);
        Assert.Equal(500, Econ.Last(sim, Pop.L1).TaxPermille);
        Assert.True(sim.World.Administration.GetBalance(Bloc) > 0);
        Decide(sim, War.RulerA, Revoke);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.False(sim.Submit(Econ.Policy(sim, Pop.L1, 250) with { IssuingActor = War.CommanderA }).IsValid);
        Restore(sim);
    }

    [Fact]
    public void AGrantRequiresAnAppointedOwnerAndATributaryRequiresABlocLeader()
    {
        var sim = Open(Econ.Create().World.CaptureSnapshot(), withBloc: false);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant, kind: GrantKind.Personal)).IsValid);
        Decide(sim, War.RulerA, Nominate, Heir);
        Decide(sim, Heir, Accept);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant, kind: GrantKind.Personal)).IsValid);
        Decide(sim, Heir, Resign);
        Appoint(sim);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant, kind: GrantKind.Tributary)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Grant, kind: (GrantKind)99)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.CommanderA, Grant, kind: GrantKind.Personal)).IsValid);
        Decide(sim, War.RulerA, Grant, kind: GrantKind.Personal);
        Restore(sim);
    }

    private static void Serve(CampaignSimulation sim, EntityId faction, EntityId person, PoliticalServiceAction action)
    {
        var actor = action == PoliticalServiceAction.Offer ? War.Ruler(faction) : person;
        long revision = sim.World.Politics.GetService(person, faction)?.Revision ?? 0;
        var command = CampaignCommand.Create(new($"command:civil/service/{sim.World.Calendar.TurnIndex}"), actor,
            sim.World.Calendar.Date, new PoliticalServiceCommandPayload(faction, person, action, revision));
        Econ.Close(sim, command);
        Assert.IsType<PoliticalServiceResolvedEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == command.CommandId).Payload);
    }

    [Fact]
    public void AcceptedServiceCanAuthorizeAForeignerAndResignationEndsOnlyTheCivilMandate()
    {
        var sim = Create();
        var guest = War.CommanderB;
        Serve(sim, War.A, guest, PoliticalServiceAction.Offer);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Nominate, guest)).IsValid);
        Serve(sim, War.A, guest, PoliticalServiceAction.Accept);
        Decide(sim, War.RulerA, Nominate, guest);
        Decide(sim, guest, Accept);
        Assert.Equal(600, Statement(sim).Commitment);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        Serve(sim, War.A, guest, PoliticalServiceAction.Resign);
        Assert.Equal(War.B, sim.World.Politics.GetMembership(guest)!.FactionId);
        Assert.Equal(VacancyReason.Allegiance, Seat(sim).Mandate.Vacancy);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Nominate, guest)).IsValid);
        Restore(sim);
    }

    [Fact]
    public void ForeignServiceOverridesPrimaryMembershipWithoutRewritingIt()
    {
        var sim = Create();
        Appoint(sim);
        Serve(sim, War.B, War.CommanderA, PoliticalServiceAction.Offer);
        Assert.NotNull(Seat(sim).Mandate.Appointment);
        Serve(sim, War.B, War.CommanderA, PoliticalServiceAction.Accept);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(VacancyReason.Allegiance, Seat(sim).Mandate.Vacancy);
        Assert.Equal(War.A, sim.World.Politics.GetMembership(War.CommanderA)!.FactionId);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Nominate, War.CommanderA)).IsValid);
        Restore(sim);
    }

    [Fact]
    public void ACoupReplacesTheAppointingAuthorityAtResolution()
    {
        var initial = Crisis.Ready(CrisisKind.Coup).World.CaptureSnapshot();
        var economic = Econ.Enable(Pop.Open(initial), Econ.Valley, Econ.Port);
        var admin = AdministrationWorldSnapshot.Open(economic.World,
            [new(Pop.L1)], [new(Crisis.Gatekeeper, 800, 900)]);
        var sim = new CampaignSimulation(WorldState.Restore(economic.World.CaptureSnapshot() with { Administration = admin }));
        var pending = Order(sim, Crisis.Ruler, Nominate, Crisis.Gatekeeper);
        Econ.Close(sim, pending, Crisis.Order(sim, Crisis.Leader, CrisisAction.Launch, priority: -1));
        Assert.Equal(Crisis.Leader, sim.World.Wars.GetExecutive(War.A));
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.Null(Seat(sim).Mandate.NomineeId);
        Assert.False(sim.Submit(Order(sim, Crisis.Ruler, Nominate, Crisis.Gatekeeper)).IsValid);
        Decide(sim, Crisis.Leader, Nominate, Crisis.Gatekeeper);
        Decide(sim, Crisis.Gatekeeper, Accept);
        Restore(sim);
    }

    [Theory]
    [InlineData(299, false, false)]
    [InlineData(300, false, true)]
    [InlineData(800, true, false)]
    public void AFormalAppointeeCannotBypassRejectionOrOccupation(int acceptance, bool occupied, bool eligible)
    {
        var initial = Pop.Domestic();
        var map = initial.Geography;
        var economic = Econ.Enable(Pop.Open(initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId != Map.A ? l : l with
                {
                    Occupied = occupied, LocalAcceptance = acceptance,
                }).ToArray(),
            },
        }), Econ.Valley, Econ.Port);
        var sim = Open(economic.World.CaptureSnapshot());
        Assert.Equal(Alternate, sim.World.Administration.GetLegalAppointee(Pop.L1));
        Assert.Equal(eligible, sim.Submit(Order(sim, War.RulerA, Nominate, Alternate)).IsValid);
        if (eligible)
        {
            Econ.Close(sim);
            Decide(sim, Alternate, Accept);
            Assert.Equal(acceptance, Statement(sim).EffectiveAcceptance);
        }
        Restore(sim);
    }

    private static void Battle(CampaignSimulation sim)
    {
        War.Declare(sim);
        War.CommitPrincipals(sim);
        War.Decide(sim, War.A, WarAction.BeginBattle);
        War.Decide(sim, War.A, WarAction.Fight);
        War.Decide(sim, War.B, WarAction.Fight);
        War.Decide(sim, War.A, WarAction.Resolve);
    }

    [Fact]
    public void BattlefieldCaptureVacatesARemoteOfficeEvenWhenTheHomeSeatNeverChangedHands()
    {
        var sim = Open(Econ.Enable(Pop.Open(War.Initial(attack: 900).World.CaptureSnapshot()),
            Econ.Valley, Econ.Port).World.CaptureSnapshot());
        Appoint(sim);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        Battle(sim);
        var battle = War.Current(sim).Result!;
        Assert.Equal(WarSide.Defense, battle.Winner);
        Assert.Equal(War.CommanderA, battle.Capture!.PrisonerId);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.A));
        Assert.Equal(VacancyReason.Unavailable, Seat(sim).Mandate.Vacancy);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.Equal(War.CommanderA, Seat(sim).EstateOwnerId);
        Restore(sim);
    }

    [Fact]
    public void SimultaneousCaptureAndOccupationDoNotTransferPrivatePropertyOrReinstateRightsAtPeace()
    {
        var economic = Econ.Enable(Pop.Open(War.Initial().World.CaptureSnapshot()), Econ.Valley, Econ.Port);
        var seed = WorldState.Restore(economic.World.CaptureSnapshot() with
        {
            CharacterEstateHoldings = new(1, [new(1, Estate, War.CommanderB)]),
        });
        var opening = AdministrationWorldSnapshot.Open(seed, [new(Pop.L2, Estate)],
            [new(War.CommanderB, 850, 1_000), new(War.Gatekeeper(War.B), 800, 1_000)]);
        var sim = new CampaignSimulation(WorldState.Restore(seed.CaptureSnapshot() with { Administration = opening }));
        LocalAdministration Port() => sim.World.Administration.GetLocality(Pop.L2)!;
        void Act(EntityId actor, AdministrationAction action)
        {
            var request = new AdministrationCommandPayload(action, War.B, Pop.L2, Port().Mandate.Revision,
                action == Nominate ? War.CommanderB : null, action == Grant ? GrantKind.Personal : null, action == Grant);
            var command = CampaignCommand.Create(new($"command:administration/port/{(int)action}"), actor,
                sim.World.Calendar.Date, request);
            Econ.Close(sim, command);
            Assert.IsType<AdministrationDecidedEventPayload>(Assert.Single(sim.RecentEvents,
                e => e.CausalId == command.CommandId).Payload);
        }
        Act(War.RulerB, Nominate);
        Act(War.CommanderB, Accept);
        Act(War.RulerB, Grant);
        Assert.NotNull(Port().Mandate.Grant);
        Battle(sim);
        Assert.Equal(War.CommanderB, War.Current(sim).Result!.Capture!.PrisonerId);
        Assert.Equal(War.A, sim.World.Geography.ControllerAt(Map.B));
        Assert.True(sim.World.Geography.WarSeat(Map.B).Occupied);
        Assert.Null(Port().Mandate.Appointment);
        Assert.Null(Port().Mandate.Grant);
        Assert.Equal(War.CommanderB, Port().EstateOwnerId);
        var occupied = sim.World.CaptureSnapshot();
        sim = new(WorldState.Restore(occupied));
        Assert.Equal(SimulationChecksum.Compute(occupied), SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
        War.Decide(sim, War.A, WarAction.ProposePeace, terms: PeaceTerms.RestoreDefender);
        War.Decide(sim, War.B, WarAction.AcceptPeace);
        Assert.Equal(War.B, sim.World.Geography.ControllerAt(Map.B));
        Assert.False(sim.World.Geography.WarSeat(Map.B).Occupied);
        Assert.Null(Port().Mandate.Appointment);
        Assert.Null(Port().Mandate.Grant);
        Assert.Equal(War.CommanderB, Port().EstateOwnerId);
        Assert.Equal(War.Gatekeeper(War.B), sim.World.Administration.GetLegalAppointee(Pop.L2));
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(Port(), restored.Administration.GetLocality(Pop.L2));
    }

    [Fact]
    public void RebellionEndsAnAttachedBlocsMandateEvenOutsideTheRebelSeat()
    {
        var initial = Crisis.Initial().World.CaptureSnapshot();
        var map = initial.Geography;
        var economic = Econ.Enable(Pop.Open(initial with
        {
            Geography = map with
            {
                Locations = map.Locations.Select(l => l.StopId == Map.B ? l with { Occupied = false } : l).ToArray(),
            },
        }), Econ.Valley, Econ.Port);
        var opening = AdministrationWorldSnapshot.Open(economic.World,
            [new(Pop.L1), new(Pop.L2)], [new(Crisis.Steward, 850, 950)]);
        var sim = new CampaignSimulation(WorldState.Restore(economic.World.CaptureSnapshot() with { Administration = opening }));
        CivilMandate PortOffice() => sim.World.Administration.GetLocality(Pop.L2)!.Mandate;
        CampaignCommand PortOrder(EntityId actor, AdministrationAction action) => CampaignCommand.Create(
            new($"command:administration/rebel/{sim.World.Calendar.TurnIndex}"), actor, sim.World.Calendar.Date,
            new AdministrationCommandPayload(action, Crisis.A, Pop.L2, PortOffice().Revision,
                action == Nominate ? Crisis.Steward : null));
        Econ.Close(sim, PortOrder(Crisis.Ruler, Nominate));
        Econ.Close(sim, PortOrder(Crisis.Steward, Accept));
        Econ.Close(sim, PortOrder(Crisis.Ruler, AdministrationAction.Delegate));
        Assert.True(PortOffice().Appointment!.Delegated);

        Econ.Close(sim, Crisis.Opening(sim, CrisisKind.Rebellion));
        Crisis.Decide(sim, Crisis.Gatekeeper, CrisisAction.OpenGate);
        Crisis.Decide(sim, Crisis.Witness, CrisisAction.Attest);
        Crisis.Decide(sim, Crisis.Commander, CrisisAction.PledgeTroops);
        Crisis.Decide(sim, Crisis.Steward, CrisisAction.CommitFunds);
        Assert.NotNull(PortOffice().Appointment);
        var result = Crisis.Decide(sim, Crisis.Leader, CrisisAction.Launch);
        Assert.Equal(CrisisStatus.Revolt, result.Result.Status);
        Assert.True(sim.World.Crises.IsSeparated(Crisis.Bloc));
        Assert.Equal(Crisis.A, sim.World.Geography.ControllerAt(Map.B));
        Assert.Equal(VacancyReason.Allegiance, PortOffice().Vacancy);
        Assert.Null(PortOffice().Appointment);
        Assert.False(sim.Submit(PortOrder(Crisis.Ruler, Nominate)).IsValid);
        var restored = WorldState.Restore(sim.World.CaptureSnapshot());
        Assert.Equal(PortOffice(), restored.Administration.GetLocality(Pop.L2)!.Mandate);

        var independent = result.Result.NewControllerId!.Value;
        CampaignCommand RebelOrder(EntityId actor, AdministrationAction action) => CampaignCommand.Create(
            new($"command:administration/independent/{sim.World.Calendar.TurnIndex}"), actor, sim.World.Calendar.Date,
            new AdministrationCommandPayload(action, independent, Pop.L1, Seat(sim).Mandate.Revision,
                action == Nominate ? Crisis.Steward : null));
        Assert.False(sim.Submit(RebelOrder(Crisis.Leader, Nominate)).IsValid);
        Crisis.Decide(sim, Crisis.Receiver, CrisisAction.Recognize);
        Econ.Close(sim, RebelOrder(Crisis.Leader, Nominate));
        Econ.Close(sim, RebelOrder(Crisis.Steward, Accept));
        Assert.Equal(independent, Seat(sim).Mandate.Appointment!.FactionId);
        Assert.Equal(Crisis.Steward, Seat(Restore(sim)).Mandate.Appointment!.CharacterId);
        Assert.Null(PortOffice().Appointment);
    }
}
