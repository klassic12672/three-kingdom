using Simulation.Core;

namespace Game.Application;

public sealed record CouncilSeat(EntityId OfficeId, EntityId? HolderId, EntityId? NomineeId);
public sealed record CouncilStanding(int Influence, int Satisfaction, int? AppealCost, EntityId? AvailablePatronageBondId);
public sealed record CouncilMotion(EntityId SponsorId, EntityId ReviewerId, long ReserveFloor, CouncilStage Stage);

public sealed record CouncilView(
    int ContractVersion,
    EntityId ControlledCharacterId,
    PoliticalGroup Court,
    EntityId FactionId,
    EntityId? RulerId,
    CouncilSeat First,
    CouncilSeat Second,
    long ReserveFloor,
    long? UnallocatedReserve,
    long? Revision,
    CouncilStanding? PersonalStanding,
    CouncilMotion? Motion);

/// <summary>Keep one immutable view. Check live control, permissions and external facts before reusing it.</summary>
public sealed class CouncilQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private CacheKey? cachedKey;
    private CouncilView? cached;

    private readonly record struct CacheKey(
        EntityId Actor, CourtState Court, bool Available, EntityId? Ruler, EntityId? FirstHolder,
        EntityId? SecondHolder, EntityId? Candidate, long? Reserve, EntityId? Patronage);

    public CouncilView? Read()
    {
        if (!observer.TryGetControlledCharacterId(out var actor)
            || world.Politics.GetMembership(actor) is not { } affiliation
            || world.Courts.GetFactionCourt(affiliation.FactionId) is not { } state
            || world.Politics.GetFaction(affiliation.FactionId) is not { } faction
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition.VitalStatus != CharacterVitalStatus.Alive)
        {
            cachedKey = null;
            return cached = null;
        }

        EntityId? Living(EntityId? id) => id is EntityId value && world.Politics.GetMembership(value) is not null
            ? value : null;
        bool available = !person.Condition.IsIncapacitated && person.Condition.CustodyStatus == CharacterCustodyStatus.Free;
        var executive = world.Crises.GetCourtExecutive(faction.FactionId);
        bool ruler = available && actor == executive;
        var seat = available ? state.HeldBy(actor) : null;
        bool officer = seat is not null;
        bool nominee = available && state.Nomination?.CandidateId == actor;
        long? reserve = ruler || officer ? world.SubfactionGovernance.GetReserve(faction.FactionId) : null;
        bool mayAppeal = officer && state.Proposal is { Stage: CouncilStage.Opposed } ballot && ballot.SponsorId == actor;
        EntityId? bond = mayAppeal ? world.Careers.PatronageBonds
            .Where(b => b.IsActive && b.PatronCharacterId == executive && b.BeneficiaryCharacterId == actor)
            .Select(b => (EntityId?)b.BondId).Order().FirstOrDefault() : null;
        var key = new CacheKey(actor, state, available, Living(executive),
            Living(state.First?.HolderId), Living(state.Second?.HolderId),
            ruler || nominee ? Living(state.Nomination?.CandidateId) : null, reserve, bond);
        if (key == cachedKey)
        {
            return cached;
        }

        CouncilSeat Seat(EntityId office, EntityId? holder) =>
            new(office, holder, state.Nomination?.OfficeId == office ? key.Candidate : null);
        var d = state.Definition;
        var proposal = state.Proposal;
        bool mayRead = officer || (ruler && proposal?.Stage is CouncilStage.Supported or CouncilStage.Appealed);
        cached = new(Version, actor, new(d.CourtId, d.NameKey), faction.FactionId, key.Ruler,
            Seat(d.FirstOfficeId, key.FirstHolder), Seat(d.SecondOfficeId, key.SecondHolder),
            state.Ruling?.ReserveFloor ?? 0, reserve, ruler || officer || nominee ? state.Revision : null,
            seat is null ? null : new(seat.Influence, seat.Satisfaction,
                mayAppeal ? CourtWorldState.AppealCost(seat, bond.HasValue) : null, bond),
            mayRead && proposal is not null
                ? new(proposal.SponsorId, proposal.ReviewerId, proposal.ReserveFloor, proposal.Stage) : null);
        cachedKey = key;
        return cached;
    }
}
