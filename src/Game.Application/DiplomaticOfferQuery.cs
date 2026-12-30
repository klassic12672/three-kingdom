using Simulation.Core;

namespace Game.Application;

public sealed record DiplomaticSignature(EntityId FactionId, bool Ratified, bool Withdrew, bool PeaceVote);

public sealed record DiplomaticOfferView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId FactionId, EntityId TreatyId,
    long Revision, TreatyStatus Status, EntityId ProposerFactionId, CampaignDate OfferedOn,
    CampaignDate? ActivatedOn, int CounterCount, TreatyTerms Terms,
    IReadOnlyList<DiplomaticSignature> Signatures, IReadOnlyList<TreatyObligation> Obligations,
    int Cohesion, long CoalitionFund, long Balance, OfferEvaluation? Assessment);

/// <summary>Only a current representative may inspect the terms and their own faction's assessment.</summary>
public sealed class DiplomaticOfferQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private DiplomaticOfferView? cached;

    public DiplomaticOfferView? Read(EntityId treatyId)
    {
        if (!treatyId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Characters.TryGetCharacterProfile(actor, out var person)
            || person.Condition is not { VitalStatus: CharacterVitalStatus.Alive, IsIncapacitated: false,
                CustodyStatus: CharacterCustodyStatus.Free }
            || world.Politics.GetMembership(actor) is not { } membership
            || world.Diplomacy.GetAgreement(treatyId) is not { } agreement
            || !agreement.Parties.Any(p => p.FactionId == membership.FactionId
                && p.RepresentativeId == actor && !p.Withdrew))
        {
            return cached = null;
        }

        // Other agreements can change both the available funds and the risk of this offer.
        var faction = membership.FactionId;
        long balance = world.Diplomacy.GetBalance(faction);
        var assessment = agreement.Status == TreatyStatus.Offered ? world.Diplomacy.Evaluate(treatyId, faction) : null;
        if (cached is not null && cached.ControlledCharacterId == actor && cached.FactionId == faction
            && cached.TreatyId == treatyId && cached.Revision == agreement.Revision
            && cached.Balance == balance && cached.Assessment == assessment)
        {
            return cached;
        }

        var signatures = agreement.Parties.Select(p => new DiplomaticSignature(
            p.FactionId, p.Ratified, p.Withdrew, p.PeaceVote)).ToArray();
        return cached = new(Version, actor, faction, treatyId, agreement.Revision, agreement.Status,
            agreement.ProposerFactionId, agreement.OfferedOn, agreement.ActivatedOn, agreement.CounterCount,
            agreement.Terms, Array.AsReadOnly(signatures), Array.AsReadOnly(agreement.Obligations.ToArray()),
            agreement.Cohesion, agreement.CoalitionFund, balance, assessment);
    }
}
