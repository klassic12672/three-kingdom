using Simulation.Core;

namespace Game.Application;

public sealed record SubfactionBrief(
    PoliticalGroup Group,
    EntityId? LeaderId,
    EntityId? StewardId,
    bool StewardConfirmed,
    bool HasInternalAutonomy,
    long? Revision,
    long? Treasury,
    SubfactionMotion? Motion);

public sealed record SubfactionSituationView(
    int ContractVersion,
    EntityId ControlledCharacterId,
    EntityId FactionId,
    long? Reserve,
    IReadOnlyList<SubfactionBrief> Subfactions,
    IReadOnlyList<PoliticalGroup> AidTargets);

/// <summary>Re-evaluate the current character's role for every read, including after succession.</summary>
public sealed class SubfactionSituationQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);

    public SubfactionSituationView? Read()
    {
        if (!observer.TryGetControlledCharacterId(out var actor)
            || world.Politics.GetMembership(actor) is not { } affiliation
            || world.Politics.GetFaction(affiliation.FactionId) is not { } parent
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition.VitalStatus != CharacterVitalStatus.Alive)
        {
            return null;
        }

        var governance = world.SubfactionGovernance;
        bool available = !person.Condition.IsIncapacitated && person.Condition.CustodyStatus == CharacterCustodyStatus.Free;
        bool ruler = available && parent.LeaderCharacterId == actor;
        var briefs = new List<SubfactionBrief>();
        var siblings = governance.GetSubfactions(parent.FactionId);
        var targets = new List<PoliticalGroup>();
        foreach (var bloc in siblings)
        {
            bool member = bloc.SubfactionId == affiliation.SubfactionId;
            if (!member && !ruler)
            {
                continue;
            }

            var state = governance.GetMandate(bloc.SubfactionId);
            bool leader = available && bloc.LeaderCharacterId == actor;
            bool named = available && state?.StewardId == actor;
            bool manages = leader || (named && state!.StewardConfirmed);
            bool seeNomination = leader || named || state?.StewardConfirmed == true;
            bool seeMotion = manages || (ruler && state?.Motion?.Endorsed == true);
            EntityId? steward = seeNomination && state?.StewardId is EntityId selected
                && world.Politics.GetMembership(selected) is not null ? selected : null;

            briefs.Add(new(new(bloc.SubfactionId, bloc.NameKey),
                world.Politics.GetMembership(bloc.LeaderCharacterId) is null ? null : bloc.LeaderCharacterId,
                steward, steward is not null && state!.StewardConfirmed, state?.Recognition is not null,
                ruler || leader || named ? state?.Revision ?? 0 : null,
                ruler || manages ? state?.Treasury ?? 0 : null,
                seeMotion ? state?.Motion : null));

            if (manages)
            {
                targets.AddRange(siblings.Where(b => b.SubfactionId != bloc.SubfactionId
                    && (state?.Recognition is not null || b.LeaderCharacterId != parent.LeaderCharacterId))
                    .Select(b => new PoliticalGroup(b.SubfactionId, b.NameKey)));
            }
        }

        return new(Version, actor, parent.FactionId, ruler ? governance.GetReserve(parent.FactionId) : null,
            briefs.AsReadOnly(), targets.AsReadOnly());
    }
}
