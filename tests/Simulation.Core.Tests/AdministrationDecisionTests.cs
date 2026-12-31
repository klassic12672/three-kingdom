using static Simulation.Core.AdministrationAction;
using Econ = Simulation.Core.Tests.EconomyDecisionTests;
using Map = Simulation.Core.Tests.GeographyFixture;
using Pop = Simulation.Core.Tests.PopulationDecisionTests;
using War = Simulation.Core.Tests.WarDecisionTests;

namespace Simulation.Core.Tests;

public sealed class AdministrationDecisionTests
{
    internal static readonly EntityId Estate = new("estate:administration/valley");
    internal static readonly EntityId Bloc = new("subfaction:administration/valley");
    internal static readonly EntityId Heir = War.Witness(War.A);
    internal static readonly EntityId Alternate = War.Gatekeeper(War.A);

    internal static CampaignSimulation Create() => Open(Econ.Create().World.CaptureSnapshot());

    internal static CampaignSimulation Open(WorldSnapshot initial, int competence = 1_000, int integrity = 1_000,
        bool withBloc = true)
    {
        var politics = initial.Politics;
        if (withBloc)
        {
            politics = politics with
            {
                Subfactions = [.. politics.Subfactions, new(1, Bloc, new("loc:administration/valley"), War.A, War.CommanderA)],
                Memberships = politics.Memberships.Select(m => m.CharacterId == War.CommanderA
                    ? m with { SubfactionId = Bloc } : m).ToArray(),
            };
        }
        var world = WorldState.Restore(initial with
        {
            Politics = politics,
            CharacterEstateHoldings = new(1, [new(1, Estate, War.CommanderA)]),
        });
        var civil = AdministrationWorldSnapshot.Open(world, [new(Pop.L1, Estate), new(Pop.L2)],
            [new(War.CommanderA, competence, integrity), new(Heir, 800, 1_000),
                new(Alternate, 600, 900), new(War.CommanderB, 700, 1_000)]);
        return new(WorldState.Restore(world.CaptureSnapshot() with { Administration = civil }));
    }

    internal static LocalAdministration Seat(CampaignSimulation sim) =>
        Assert.IsType<LocalAdministration>(sim.World.Administration.GetLocality(Pop.L1));

    internal static AdministrationStatement Statement(CampaignSimulation sim) =>
        Assert.IsType<AdministrationStatement>(Seat(sim).LastStatement);

    internal static CampaignCommand Order(CampaignSimulation sim, EntityId actor, AdministrationAction action,
        EntityId? nominee = null, GrantKind? kind = null, bool hereditary = false, string tag = "order") =>
        CampaignCommand.Create(new($"command:administration/{tag}/{(int)action}/{sim.World.Calendar.TurnIndex}"),
            actor, sim.World.Calendar.Date, new AdministrationCommandPayload(action, War.A, Pop.L1,
                Seat(sim).Mandate.Revision, nominee, kind, hereditary));

    internal static AdministrationDecidedEventPayload Decide(CampaignSimulation sim, EntityId actor, AdministrationAction action,
        EntityId? nominee = null, GrantKind? kind = null, bool hereditary = false, string tag = "order")
    {
        var order = Order(sim, actor, action, nominee, kind, hereditary, tag);
        var before = Seat(sim).Mandate.Revision;
        War.Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        var decided = Assert.IsType<AdministrationDecidedEventPayload>(item.Payload);
        Assert.Equal(AdministrationSystem.CommandType, order.CommandType);
        Assert.Equal(AdministrationSystem.EventType, item.EventType);
        Assert.Equal(AdministrationSystem.EventId(order.IssuedDate, order.CommandId), item.EventId);
        Assert.Equal(AdministrationSystem.Version, decided.ContractVersion);
        Assert.Equal(order.CommandId, decided.CommandId);
        Assert.Equal(order.IssuingActor, decided.ActorId);
        Assert.Equal(order.Payload, decided.Request);
        Assert.Equal(before + 1, decided.Result.Revision);
        Assert.Equal(decided.Result, Seat(sim).Mandate);
        return decided;
    }

    internal static void Appoint(CampaignSimulation sim)
    {
        Decide(sim, War.RulerA, Nominate, War.CommanderA);
        Decide(sim, War.CommanderA, Accept);
    }

    internal static CampaignSimulation Restore(CampaignSimulation sim)
    {
        var snapshot = sim.World.CaptureSnapshot();
        var replay = new CampaignSimulation(WorldState.Restore(snapshot));
        Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.World.CaptureSnapshot()));
        Assert.Equal(Seat(sim), Seat(replay));
        Assert.Equal(sim.World.Economy.GetTreasury(War.A), replay.World.Economy.GetTreasury(War.A));
        foreach (var id in new[] { War.CommanderA, Bloc, Heir })
            Assert.Equal(sim.World.Administration.GetBalance(id), replay.World.Administration.GetBalance(id));
        return replay;
    }

    [Fact]
    public void AdministrationIsExplicitAndTheSeatAndEstateBindingsAreUnique()
    {
        var bare = Econ.Create();
        Assert.Null(bare.World.Administration.GetLocality(Pop.L1));
        Assert.Empty(bare.World.CaptureSnapshot().Administration.Sites);
        var sim = Create();
        Assert.Equal(War.CommanderA, Seat(sim).EstateOwnerId);
        Assert.Equal(VacancyReason.Direct, Seat(sim).Mandate.Vacancy);
        Assert.Equal(0, Seat(sim).Mandate.Revision);
        var snapshot = sim.World.CaptureSnapshot();
        var civil = snapshot.Administration;
        foreach (var invalid in new[]
        {
            civil with { Sites = [new(Pop.L1, Estate), new(Pop.L1)] },
            civil with { Sites = [new(Pop.L1, Estate), new(Pop.L2, Estate)] },
            civil with { Sites = [new(new("locality:test/missing"), Estate)] },
            civil with { Sites = [new(Pop.L1, new("estate:test/missing"))] },
            civil with { Officers = [.. civil.Officers, civil.Officers[0]] },
            civil with { Officers = civil.Officers.Select(o => o with { Integrity = -1 }).ToArray() },
            civil with { Officers = civil.Officers.Select(o => o with { Competence = 1_001 }).ToArray() },
            civil with { OpeningStatus = [] },
            civil with { OpeningEstates = [] },
        })
            Assert.Throws<SimulationValidationException>(() => WorldState.Restore(snapshot with { Administration = invalid }));
    }

    [Fact]
    public void AcceptanceRequiresTheNomineeAndChangesNeitherLegalTitleNorOwnership()
    {
        var sim = Create();
        var geographic = sim.World.Geography.WarSeat(Map.A);
        var offered = Decide(sim, War.RulerA, Nominate, War.CommanderA);
        Assert.Equal(War.CommanderA, offered.Result.NomineeId);
        Assert.Null(offered.Result.Appointment);
        Assert.False(sim.Submit(Order(sim, War.RulerA, Accept)).IsValid);
        Assert.False(sim.Submit(Order(sim, Heir, Decline)).IsValid);
        Assert.False(sim.Submit(Order(sim, War.RulerA, AdministrationAction.Delegate)).IsValid);
        var declined = Decide(sim, War.CommanderA, Decline);
        Assert.Null(declined.Result.NomineeId);
        Assert.Null(declined.Result.Appointment);
        Assert.False(sim.Submit(Order(sim, War.CommanderA, Accept)).IsValid);
        Decide(sim, War.RulerA, Nominate, War.CommanderA);
        var accepted = Decide(sim, War.CommanderA, Accept);
        var appointment = Assert.IsType<CivilAppointment>(accepted.Result.Appointment);
        Assert.Equal(AdministrationSystem.AppointmentId(Pop.L1, accepted.CommandId), appointment.AppointmentId);
        Assert.Equal(War.A, appointment.FactionId);
        Assert.Equal(War.CommanderA, appointment.CharacterId);
        Assert.False(appointment.Delegated);
        Assert.Null(accepted.Result.NomineeId);
        var seat = sim.World.Geography.WarSeat(Map.A);
        Assert.Equal(geographic.ControllerId, seat.ControllerId);
        Assert.Equal(geographic.LegalAppointeeId, seat.LegalAppointeeId);
        Assert.NotEqual(appointment.CharacterId, seat.LegalAppointeeId);
        Assert.Equal(geographic.LocalAcceptance, seat.LocalAcceptance);
        Assert.Equal(geographic.Claims.ToArray(), seat.Claims.ToArray());
        Assert.Equal(War.CommanderA, Assert.Single(sim.World.CharacterEstateHoldings.Holdings).OwnerCharacterId);
        Restore(sim);
    }

    [Fact]
    public void InvalidActorsTargetsAndExtraneousTermsCannotReserveAnOffice()
    {
        var sim = Create();
        var order = Order(sim, War.RulerA, Nominate, War.CommanderA);
        var request = Assert.IsType<AdministrationCommandPayload>(order.Payload);
        var opening = SimulationChecksum.Compute(sim.World.CaptureSnapshot());
        foreach (var invalid in new[]
        {
            order with { IssuingActor = Heir },
            order with { IssuingActor = War.RulerB },
            order with { IssuingActor = War.CommanderA },
            order with { Phase = ResolutionPhase.BackgroundCommit },
            order with { Payload = request with { FactionId = War.B } },
            order with { Payload = request with { NomineeId = null } },
            order with { Payload = request with { NomineeId = War.RulerA } },
            order with { Payload = request with { NomineeId = War.CommanderB } },
            order with { Payload = request with { NomineeId = War.Witness(War.B) } },
            order with { Payload = request with { LocalityId = new("locality:test/missing") } },
            order with { Payload = request with { Kind = GrantKind.Personal } },
            order with { Payload = request with { Hereditary = true } },
            order with { Payload = request with { ExpectedRevision = -1 } },
            order with { Payload = request with { ExpectedRevision = 1 } },
            order with { Payload = request with { Action = (AdministrationAction)255 } },
        })
            Assert.False(sim.Submit(invalid).IsValid);
        Assert.Equal(opening, SimulationChecksum.Compute(sim.World.CaptureSnapshot()));
    }

    [Fact]
    public void OneOfficerCannotReceiveConcurrentAssignmentsAtTwoSeats()
    {
        SimulationChecksum Resolve(bool reverse)
        {
            var sim = Create();
            var valley = Order(sim, War.RulerA, Nominate, War.CommanderA) with { Priority = -1 };
            var port = Order(sim, War.RulerA, Nominate, War.CommanderA, tag: "port");
            port = port with { Payload = ((AdministrationCommandPayload)port.Payload) with { LocalityId = Pop.L2 } };
            Econ.Close(sim, reverse ? [port, valley] : [valley, port]);
            Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == port.CommandId).Payload);
            Assert.Equal(War.CommanderA, Seat(sim).Mandate.NomineeId);
            Assert.Null(sim.World.Administration.GetLocality(Pop.L2)!.Mandate.NomineeId);
            Decide(sim, War.CommanderA, Accept);
            Assert.False(sim.Submit(port with { IssuedDate = sim.World.Calendar.Date }).IsValid);
            return SimulationChecksum.Compute(Restore(sim).World.CaptureSnapshot());
        }
        Assert.Equal(Resolve(false), Resolve(true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecallDismissalAndResignationInvalidateOutstandingFiscalOrders(bool dismissal)
    {
        var sim = Create();
        Appoint(sim);
        CampaignCommand Tax(int amount, bool relief = false) => Econ.Policy(sim, Pop.L1, amount, relief, "local")
            with { IssuingActor = War.CommanderA };
        Assert.False(sim.Submit(Tax(100)).IsValid);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        Assert.Equal(300, Seat(sim).DelegatedTaxLimit);
        Assert.False(sim.Submit(Tax(301)).IsValid);
        Assert.False(sim.Submit(Tax(100, relief: true)).IsValid);
        Econ.Close(sim, Tax(300));
        Assert.Equal(300, Econ.Account(sim, Pop.L1).TaxPermille);
        var stale = Tax(200);
        Econ.Close(sim, stale, Order(sim, War.RulerA, Recall) with { Priority = -1 });
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == stale.CommandId).Payload);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.False(sim.Submit(Tax(200)).IsValid);
        Decide(sim, War.RulerA, AdministrationAction.Delegate);
        var pending = Tax(200);
        War.Submit(sim, pending);
        var vacate = dismissal ? Order(sim, War.RulerA, Dismiss) : Order(sim, War.CommanderA, Resign);
        Econ.Close(sim, vacate with { Priority = -2 });
        Assert.Equal(dismissal ? VacancyReason.Dismissed : VacancyReason.Resigned, Seat(sim).Mandate.Vacancy);
        Assert.Null(Seat(sim).Mandate.Appointment);
        Assert.Equal(0, Seat(sim).DelegatedTaxLimit);
        Assert.IsType<CommandCancelledEventPayload>(Assert.Single(sim.RecentEvents, e => e.CausalId == pending.CommandId).Payload);
        Assert.False(sim.Submit(Tax(100)).IsValid);
        Restore(sim);
    }

    [Fact]
    public void AlteredCivilEventsCannotInstallAnOfficerOrBypassTheOrderPhase()
    {
        var sim = Create();
        Decide(sim, War.RulerA, Nominate, War.CommanderA);
        var snapshot = sim.World.CaptureSnapshot();
        var order = Order(sim, War.CommanderA, Accept);
        War.Submit(sim, order);
        var item = Assert.Single(sim.ResolveTurn(), e => e.CausalId == order.CommandId);
        var result = Assert.IsType<AdministrationDecidedEventPayload>(item.Payload);
        var replay = WorldState.Restore(snapshot);
        foreach (var forged in new[]
        {
            item with { Priority = 1 }, item with { CausalId = null }, item with { AffectedIds = [] },
            item with { Phase = ResolutionPhase.BackgroundCommit },
            item with { Payload = result with { ActorId = War.RulerA } },
            item with { Payload = result with { Result = result.Result with { Cooperation = 500 } } },
        })
        {
            Assert.Throws<SimulationValidationException>(() => replay.Apply(forged));
            Assert.Equal(SimulationChecksum.Compute(snapshot), SimulationChecksum.Compute(replay.CaptureSnapshot()));
        }
        replay.Apply(item);
        Assert.Equal(War.CommanderA, replay.Administration.GetLocality(Pop.L1)!.Mandate.Appointment!.CharacterId);
        Assert.Throws<SimulationValidationException>(() => replay.Apply(item));
    }
}
