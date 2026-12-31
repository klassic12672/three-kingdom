using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using static Simulation.Core.WarAction;
using static Simulation.Core.WarStatus;

namespace Simulation.Core;

public sealed partial class WarWorldState : IAuthoritativeWarQuery
{
    private readonly WorldState world;
    private readonly Dictionary<EntityId, CampaignWar> campaigns = [];
    private readonly SortedDictionary<EntityId, CampaignWar> active = [];
    private readonly List<WarResolvedEventPayload> ledger = [];
    private readonly Dictionary<EntityId, long> lastSupply = [];
    private readonly Dictionary<EntityId, WarResolvedEventPayload> events = [];
    private readonly HashSet<EntityId> sources = [];
    private readonly Dictionary<EntityId, EntityId?> controllers = [];
    private readonly List<WarSeatChange> changes = [];
    private readonly List<WarRelease> releases = [];
    private readonly Dictionary<EntityId, (OfficerCapture Capture, WarMoment At)> prisoners = [];
    private readonly Dictionary<EntityId, int> prestige = [];
    private readonly Dictionary<EntityId, int> legitimacy = [];
    private readonly Dictionary<(EntityId, EntityId), int> refusals = [];

    internal WarWorldState(WarWorldSnapshot snapshot, WorldState world, CampaignDate today)
    {
        this.world = world;
        Require(snapshot is { ContractVersion: WarSystem.Version, Decisions: not null, SeatChanges: not null },
            "Missing or unsupported campaign war register.");
        int index = 0, released = 0;
        foreach (var item in snapshot.Decisions)
        {
            Require(item is { Decision: { Request: not null, Evidence.Forces: not null }, Result: not null }
                && item.Decision.CommandId.IsValid && item.Decision.Date.IsValid && item.Decision.Date.CompareTo(today) <= 0,
                "Invalid campaign war evidence.");
            while (snapshot.Releases is { } previous && released < previous.Count
                && ReleaseMoment(previous[released]).CompareTo(WarMoment.Of(item.Decision)) < 0)
                RestoreRelease(previous[released++], today);
            while (index < snapshot.SeatChanges.Count && Earlier(snapshot.SeatChanges[index], item.Decision))
                RestoreChange(snapshot.SeatChanges[index++], today);
            var d = item.Decision;
            Require(d.Evidence.Forces.All(f => f is { Routes: not null }), "Missing army evidence.");
            var frozen = d.Evidence with
            {
                Forces = ReadOnly(d.Evidence.Forces.Select(f => f with { Routes = ReadOnly(f.Routes) })),
            };
            var expected = Reduce(d with { Evidence = frozen });
            Require(Same(item, expected), "The war journal does not reproduce the recorded outcome.");
            if (expected.Transfer is { } transfer)
            {
                var when = WarMoment.Of(d);
                if (transfer.ControllerId != transfer.PreviousControllerId && world.Crises.TracksSeat(transfer.StopId, when))
                    Require(world.Crises.HasSeatChange(new(transfer.StopId, when.EventId, when.Date, when.Phase,
                        when.Priority, transfer.PreviousControllerId, transfer.ControllerId)), "Missing crisis seat transfer.");
            }
            Record(expected);
        }
        while (index < snapshot.SeatChanges.Count) RestoreChange(snapshot.SeatChanges[index++], today);
        if (snapshot.Releases is { } remaining)
        {
            Require(remaining.Count > 0, "Empty release history is not canonical.");
            while (released < remaining.Count) RestoreRelease(remaining[released++], today);
        }
        ValidateConsequences();
        foreach (var (stop, controller) in controllers)
            Require(world.Geography.ControllerAt(stop) == controller, "Control differs from the war journal.");
        foreach (var war in active.Values)
            Require(war.ExpiresOn.CompareTo(today) >= 0 && Controller(war) == world.Geography.ControllerAt(war.Declaration.ObjectiveStopId)
                && (war.Status == Armistice || !world.Diplomacy.PreventsWar(war.AttackerId, war.Declaration.DefenderId, null))
                && InvalidSigner(war) is null, "Missing final war review.");
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new SimulationValidationException(message);
    }

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> input) => Array.AsReadOnly(input.ToArray());
    private static bool Same<T>(T left, T right) => JsonSerializer.SerializeToUtf8Bytes(left, CanonicalJson.Options)
        .AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right, CanonicalJson.Options));

    public WarWorldSnapshot CaptureSnapshot() =>
        new(WarSystem.Version, ledger.ToArray())
        {
            SeatChanges = changes.ToArray(),
            Releases = releases.Count == 0 ? null : releases.ToArray(),
        };

    public CampaignWar? GetWar(EntityId warId) => campaigns.GetValueOrDefault(warId);
    public IReadOnlyList<EntityId> GetWarIds() => ReadOnly(campaigns.Keys.Order());
    public EntityId? GetExecutive(EntityId factionId) => world.Crises.WarExecutive(factionId, null);
    public int GetPrestige(EntityId commanderId) => prestige.GetValueOrDefault(commanderId);
    public int GetLegitimacy(EntityId factionId) => legitimacy.GetValueOrDefault(factionId);
    public int GetRefusals(EntityId factionId, EntityId allyId) => refusals.GetValueOrDefault((factionId, allyId));

    private static bool IsPrincipal(CampaignWar war, EntityId faction) =>
        faction == war.AttackerId || faction == war.Declaration.DefenderId;

    private static EntityId PrincipalOf(CampaignWar war, WarSide side) =>
        side == WarSide.Attack ? war.AttackerId : war.Declaration.DefenderId;

    private static EntityId Controller(CampaignWar war) => war.Result?.ControllerId ?? war.Declaration.DefenderId;

    private static WarParty? Party(CampaignWar war, EntityId id) =>
        war.Parties.FirstOrDefault(p => p.FactionId == id);

    private bool Free(EntityId? id) => id is EntityId actor && world.Characters.TryGetCharacterProfile(actor, out var person)
        && person.Condition is { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
            CustodyStatus: CharacterCustodyStatus.Free };

    private static CampaignDate After(CampaignDate date, int days)
    {
        try { return date.AddDays(days); }
        catch (ArgumentOutOfRangeException) { throw new SimulationValidationException("War deadline exceeds the calendar."); }
    }

    private static bool HasPledge(TreatyAgreement? agreement, EntityId ally, EntityId principal, EntityId stop)
    {
        if (agreement is not { Status: TreatyStatus.Active }
            || !agreement.Parties.Any(p => p.FactionId == principal && p.Ratified && !p.Withdrew)
            || !agreement.Parties.Any(p => p.FactionId == ally && p.Ratified && !p.Withdrew)) return false;
        if (agreement.Terms.Coalition is { } charter)
            return charter.LeaderFactionId == principal && charter.ObjectiveStopId == stop
                && agreement.Obligations.Any(o => o.Status == ObligationStatus.Fulfilled
                    && o.Clause.Kind == TreatyClauseKind.WarContribution && o.Clause.FromFactionId == ally
                    && o.Clause.ToFactionId == principal);
        return agreement.Obligations.Any(o => o.Status == ObligationStatus.Binding
            && o.Clause.Kind == TreatyClauseKind.Alliance && o.Clause.FromFactionId == ally && o.Clause.ToFactionId == principal);
    }

    private bool Eligible(CampaignWar war, WarParty p, WarMoment? when, bool settlement = true)
    {
        // Leaving an alliance ends military participation. It cannot let other signatories
        // dispose of territory the former ally now holds without that faction's signature.
        if (IsPrincipal(war, p.FactionId) || (settlement && war.Result?.ControllerId == p.FactionId)) return true;
        return p.Role is WarRole.Invited or WarRole.Committed && p.TreatyId is EntityId treaty
            && HasPledge(world.Diplomacy.TreatyAt(treaty, when), p.FactionId, PrincipalOf(war, p.Side), war.Declaration.ObjectiveStopId)
            && !PeaceBetween(p, p.Side == WarSide.Attack ? war.Declaration.DefenderId : war.AttackerId, when);
    }

    private bool PeaceBetween(WarParty party, EntityId opponent, WarMoment? when) =>
        party.Side == WarSide.Attack ? world.Diplomacy.PreventsWar(party.FactionId, opponent, when)
            : world.Diplomacy.PreventsWar(opponent, party.FactionId, when);

    public bool CanParticipate(EntityId warId, EntityId factionId) =>
        GetWar(warId) is { Active: true } war && Party(war, factionId) is { } p && Eligible(war, p, null);

    private bool Opposed(CampaignWar war, EntityId a, EntityId b, WarMoment? when) =>
        Party(war, a) is { Role: WarRole.Principal or WarRole.Committed } first
        && Party(war, b) is { Role: WarRole.Principal or WarRole.Committed } second
        && first.Side != second.Side && Eligible(war, first, when, settlement: false) && Eligible(war, second, when, settlement: false);

    public bool AtWar(EntityId a, EntityId b) => active.Values.Any(w => w.Status != Armistice && Opposed(w, a, b, null));

    private EntityId? InvalidSigner(CampaignWar war) => war.Proposal is null ? null : war.Parties.FirstOrDefault(p =>
        p.PeaceSignerId is EntityId id && (!Free(id) || id != GetExecutive(p.FactionId)))?.PeaceSignerId;

    public bool HasValidProposal(EntityId warId) =>
        GetWar(warId) is { Active: true, Proposal: not null } war && InvalidSigner(war) is null;

    private WarExit? EndReason(CampaignWar war, CampaignDate date, EntityId? controller, WarMoment? when)
    {
        if (controller != Controller(war)) return WarExit.SeatChanged;
        if (date.CompareTo(war.ExpiresOn) >= 0) return WarExit.Expired;
        if (war.Status != Armistice && world.Diplomacy.PreventsWar(war.AttackerId, war.Declaration.DefenderId, when))
            return WarExit.TreatyPeace;
        return null;
    }

    internal CampaignCommand[] PlanReviews(CampaignDate date)
    {
        if (active.Count == 0) return [];
        List<CampaignCommand> orders = [];
        foreach (var w in active.Values)
        {
            if (EndReason(w, date, world.Geography.ControllerAt(w.Declaration.ObjectiveStopId), null) is null
                && InvalidSigner(w) is null) continue;
            orders.Add(CampaignCommand.Create(WarSystem.ReviewId(date, w.WarId), WarSystem.ReviewActor, date,
                new WarCommandPayload(Review, w.WarId, w.AttackerId, w.Revision), ResolutionPhase.WarReview));
        }
        return orders.ToArray();
    }

    private void Record(WarResolvedEventPayload outcome)
    {
        var w = outcome.Result;
        var d = outcome.Decision;
        var r = d.Request;
        ledger.Add(outcome);
        foreach (var force in d.Evidence.Forces) lastSupply[force.ArmyId] = force.Supply;
        events.Add(WarSystem.EventId(d.Date, d.CommandId), outcome);
        sources.Add(d.CommandId);
        TrackCommitments(GetWar(w.WarId), w, WarMoment.Of(d));
        campaigns[w.WarId] = w;
        if (w.Active) active[w.WarId] = w;
        else active.Remove(w.WarId);
        if (r.Action == Declare)
        {
            controllers[w.Declaration.ObjectiveStopId] = w.Declaration.DefenderId;
            legitimacy[w.AttackerId] = GetLegitimacy(w.AttackerId) + (w.Declaration.Ground == WarGround.Conquest ? -2 : 1);
        }
        if (outcome.Transfer is { } transfer) controllers[transfer.StopId] = transfer.ControllerId;
        if (r.Action == Decline)
        {
            var leader = PrincipalOf(w, Party(w, r.FactionId)!.Side);
            refusals[(leader, r.FactionId)] = GetRefusals(leader, r.FactionId) + 1;
        }
        if (r.Action == Resolve)
        {
            if (w.Result!.Capture is { } captured)
                prisoners.Add(captured.PrisonerId, (captured, WarMoment.Of(d)));
            foreach (var soldier in w.Result!.Performance)
                prestige[soldier.CommanderId] = GetPrestige(soldier.CommanderId) + soldier.PrestigeChange;
            var winner = PrincipalOf(w, w.Result.Winner);
            legitimacy[winner] = GetLegitimacy(winner) + 1;
        }
    }
}
