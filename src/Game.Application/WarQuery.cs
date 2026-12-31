using Simulation.Core;

namespace Game.Application;

public sealed record WarCall(EntityId FactionId, WarRole Response, bool Eligible);

public sealed record WarForceView(
    EntityId ArmyId, EntityId CommanderId, int Strength, long Supply, FieldOrder Order,
    EntityId? BattleId, CampaignDate? OrdersDue, FieldDisposition? Disposition, int? PrestigeChange);

public sealed record WarPeaceView(EntityId ProposerFactionId, PeaceTerms Terms, CampaignDate ProposedOn, bool Signed);

public sealed record WarParticipation(
    EntityId FactionId, WarSide Side, WarRole Role, WarAim Aim, long Revision, bool Executive,
    WarForceView? Force, WarPeaceView? Proposal);

public sealed record WarView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId WarId, EntityId AttackerId, EntityId DefenderId,
    EntityId ObjectiveStopId, WarGround Ground, CampaignDate DeclaredOn, WarStatus Status,
    WarSide? Winner, EntityId? ControllerId, bool Occupied, WarExit? Exit, CampaignDate? TruceUntil,
    WarParticipation? Participation);

/// <summary>Public campaign news plus the controlled person's own current mandate.</summary>
public sealed class WarQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private WarView? cached;

    public IReadOnlyList<WarView> ReadKnown()
    {
        if (!TryActor(out var actor)) return [];
        var ids = world.Wars.GetWarIds();
        if (ids.Count == 0) return [];
        var seats = world.Geography.Locations.ToDictionary(l => l.StopId);
        return Array.AsReadOnly(ids.Order().Select(id => Project(actor, id, seats)).OfType<WarView>().ToArray());
    }

    public WarView? Read(EntityId warId)
    {
        if (!warId.IsValid || !TryActor(out var actor)) return cached = null;
        return Project(actor, warId);
    }

    public IReadOnlyList<WarCall> ReadCalls(EntityId warId)
    {
        if (!warId.IsValid || !TryActor(out var actor) || world.Wars.GetWar(warId) is not { Active: true } war)
            return [];
        var principal = war.Parties.SingleOrDefault(p =>
            (p.FactionId == war.AttackerId || p.FactionId == war.Declaration.DefenderId)
            && world.Wars.GetExecutive(p.FactionId) == actor);
        if (principal is null || !world.Wars.CanParticipate(warId, principal.FactionId)) return [];
        return Array.AsReadOnly(war.Parties.Where(p => p.Side == principal.Side && p.FactionId != war.AttackerId
                && p.FactionId != war.Declaration.DefenderId)
            .OrderBy(p => p.FactionId)
            .Select(p => new WarCall(p.FactionId, p.Role, world.Wars.CanParticipate(warId, p.FactionId)))
            .ToArray());
    }

    private bool TryActor(out EntityId actor) => observer.TryGetControlledCharacterId(out actor)
        && world.Characters.TryGetCharacterProfile(actor, out var profile)
        && profile.Condition is { VitalStatus: CharacterVitalStatus.Alive,
            CustodyStatus: CharacterCustodyStatus.Free, IsIncapacitated: false };

    private WarView? Project(EntityId actor, EntityId id, IReadOnlyDictionary<EntityId, LocationState>? seats = null)
    {
        if (world.Wars.GetWar(id) is not { } war) return cached = null;
        var d = war.Declaration;
        var seat = seats?[d.ObjectiveStopId] ?? world.Geography.Locations.Single(l => l.StopId == d.ObjectiveStopId);
        var brief = war.Active ? Brief(actor, war) : null;
        // An unrelated invitation or field order must not change an outsider's view.
        // Recheck control and allegiance even if the war itself has not advanced.
        if (cached is not null && cached.ControlledCharacterId == actor && cached.WarId == id
            && cached.Status == war.Status && cached.ControllerId == seat.ControllerId
            && cached.Occupied == seat.Occupied && cached.Participation == brief)
            return cached;
        return cached = new(Version, actor, id, war.AttackerId, d.DefenderId, d.ObjectiveStopId,
            d.Ground, war.DeclaredOn, war.Status, war.Result?.Winner, seat.ControllerId,
            seat.Occupied, war.Exit, war.TruceUntil, brief);
    }

    private WarParticipation? Brief(EntityId actor, CampaignWar war)
    {
        foreach (var p in war.Parties)
        {
            if (p.Role is WarRole.Declined or WarRole.Released) continue;
            bool executive = world.Wars.GetExecutive(p.FactionId) == actor;
            if ((!executive && p.CommanderId != actor) || !world.Wars.CanParticipate(war.WarId, p.FactionId)) continue;
            WarForceView? force = null;
            if (p.CommanderId is EntityId commander && p.ArmyId is EntityId army
                && world.Crises.GetMilitaryAllegiance(commander) == p.FactionId
                && world.Geography.Armies.SingleOrDefault(a => a.ArmyId == army && a.FactionId == p.FactionId) is { } troops)
            {
                var outcome = war.Result?.Performance.SingleOrDefault(row => row.ArmyId == army);
                var setup = war.Status == WarStatus.Engaged ? war.Setup : null;
                force = new(army, commander, troops.Strength, troops.Supply, p.Order, setup?.BattleId,
                    setup?.OrdersDue, outcome?.Disposition, outcome?.PrestigeChange);
            }
            if (!executive && force is null) continue;
            WarPeaceView? proposal = executive && p.Role != WarRole.Invited && war.Proposal is { } offer
                && world.Wars.HasValidProposal(war.WarId)
                ? new(offer.ProposerFactionId, offer.Terms, offer.ProposedOn, p.PeaceSignerId == actor)
                : null;
            return new(p.FactionId, p.Side, p.Role, p.Aim, war.Revision, executive, force, proposal);
        }
        return null;
    }
}
