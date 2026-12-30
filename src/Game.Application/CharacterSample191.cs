using Simulation.Core;

namespace Game.Application;

/// <summary>Illustrative decisions in a separate development scenario. No historical outcome is forced.</summary>
public static class CharacterSample191
{
    public static readonly EntityId CaoCao = new("character:year191/cao_cao");
    private static readonly EntityId CaoSong = new("character:year191/cao_song");
    private static readonly EntityId CaoAng = new("character:year191/cao_ang");
    private static readonly EntityId Bian = new("character:year191/lady_bian");
    private static readonly EntityId CaoPi = new("character:year191/cao_pi");
    private static readonly EntityId ShenAn = new("character:custom/shen_an");
    private static readonly EntityId ShenYue = new("character:custom/shen_yue");
    private static readonly EntityId ShenYi = new("character:custom/shen_yi");

    internal static IReadOnlyList<EntityId> Roster { get; } =
        Array.AsReadOnly<EntityId>([CaoCao, CaoSong, Bian, CaoAng, CaoPi, ShenAn, ShenYue, ShenYi]);

    public static CampaignSimulation CreateSimulation(CharacterWorldSnapshot characters)
    {
        if (!Roster.Order().SequenceEqual(characters.CharacterDefinitions.Select(c => c.Id).Order()))
        {
            throw new InvalidDataException("Unexpected roster for the development household scenario.");
        }

        CampaignDate start = new(191, 12, 1);
        var practice = new MarriagePracticeState(CharacterMarriageContractVersions.Practice,
            new("marriage_practice:households_191/sample"), 18, 18, 1, 1, 1, false, true,
            MarriageProhibitedKinship.DirectLine | MarriageProhibitedKinship.Siblings);
        CampaignSimulation simulation = new(WorldState.Create(
            start, 191, [], GeographicWorldSnapshot.Empty, characters, RelationshipWorldSnapshot.Empty,
            CareerWorldSnapshot.Empty, CharacterResourceWorldSnapshot.Empty, CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty with { Practices = [practice] }));
        EntityId Submit(string action, EntityId actor, ICampaignCommandPayload payload)
        {
            EntityId id = new($"command:households_191/{action}");
            var validation = simulation.Submit(CampaignCommand.Create(id, actor, simulation.World.Calendar.Date, payload));
            if (!validation.IsValid)
            {
                throw new InvalidDataException($"{action}: {string.Join(", ", validation.Issues.Select(i => i.Message))}");
            }
            return id;
        }

        void Resolve()
        {
            foreach (var item in simulation.ResolveTurn())
            {
                if (item.Payload is CommandCancelledEventPayload cancelled)
                {
                    throw new InvalidDataException($"Invalid sample action: {cancelled.ReasonCode}");
                }
            }
        }

        void Remember(string action, EntityId actor, EntityId target, MemoryPublicity visibility, int trust, int respect, int resentment = 0)
        {
            Submit(action, actor, new RelationshipActionCommandPayload(
                target, new RelationshipImpact(0, trust, respect, 0, 0, 0, resentment, 0, 0),
                new EntityId($"memory_meaning:households_191/{action}"), 30, visibility, 0, []));
        }

        EntityId invitation = Submit("invite", CaoCao, new CharacterActionCommandPayload(new RetinueInviteAction(ShenYue)));
        EntityId proposal = Submit("household", CaoCao, new CharacterMarriageActionCommandPayload(
            new ProposePoliticalMarriageAction(Bian, MarriageProposalKind.LegalUnion, MarriageUnionForm.Concubinage,
                CaoCao, practice.PracticeId)));
        EntityId offer = Submit("offer", CaoCao, new CharacterActionCommandPayload(new EmploymentOfferAction(
            ShenYi, new ServicePrincipalReference(ServicePrincipalKind.Character, CaoCao), new("role:households_191/scribe"))));
        Submit("designation", CaoCao, new CharacterSuccessionActionCommandPayload(new DesignateHeirAction(CaoAng, null)));
        Submit("claim", CaoCao, new CharacterSuccessionClaimActionCommandPayload(new AssertSuccessionClaimAction(CaoSong)));
        Submit("support", CaoSong, new CharacterSuccessionSupportActionCommandPayload(
            new DeclareSuccessionSupportAction(CaoCao, CaoAng, null)));
        Submit("family_designation", ShenAn, new CharacterSuccessionActionCommandPayload(new DesignateHeirAction(ShenYue, null)));
        Remember("steadfast", Bian, CaoCao, MemoryPublicity.Public, 2, 4);
        Remember("recommendation", ShenAn, ShenYue, MemoryPublicity.Public, 5, 4);
        Remember("doubt", ShenAn, ShenYi, MemoryPublicity.Private, 0, 0, 4);
        Resolve();

        Submit("join", ShenYue, new CharacterActionCommandPayload(new RespondToRetinueInvitationAction(
            CareerIds.DeriveProposalId(CareerProposalKind.RetinueInvitation, start, invitation), CareerProposalResponse.Accept)));
        Submit("record_union", Bian, new CharacterMarriageActionCommandPayload(new RespondToPoliticalMarriageProposalAction(
            CharacterMarriageIds.DeriveProposalId(MarriageProposalKind.LegalUnion, start, proposal), MarriageProposalResponse.Accept)));
        Submit("accept", ShenYi, new CharacterActionCommandPayload(new RespondToEmploymentOfferAction(
            CareerIds.DeriveProposalId(CareerProposalKind.EmploymentOffer, start, offer), CareerProposalResponse.Accept)));
        Remember("entrust", CaoCao, ShenYue, MemoryPublicity.Participants, 12, 5);
        Remember("accounts", CaoCao, ShenYi, MemoryPublicity.Private, 6, 3);
        Remember("pledge", ShenYue, CaoCao, MemoryPublicity.Participants, 7, 10);
        Remember("report", ShenYi, CaoCao, MemoryPublicity.Public, 3, 2);
        Resolve();
        return simulation;
    }
}
