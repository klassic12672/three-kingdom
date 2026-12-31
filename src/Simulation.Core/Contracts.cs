using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class ContractVersions
{
    public const int EntityId = 1;
    public const int CampaignCommand = 1;
    public const int CampaignEvent = 1;
    public const int WorldSnapshot = 1;
    public const int SaveEnvelope = 2;
}

public sealed record ValidationIssue(string Code, string Message);

public sealed record CommandValidationResult(bool IsValid, IReadOnlyList<ValidationIssue> Issues)
{
    public static CommandValidationResult Valid { get; } = new(true, []);

    public static CommandValidationResult Invalid(params ValidationIssue[] issues) => new(false, issues);
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(AdjustResourcesCommandPayload), "adjust_resources.v1")]
[JsonDerivedType(typeof(ChangeSimulationTierCommandPayload), "change_tier.v1")]
[JsonDerivedType(typeof(MovementOrderPayload), "movement_order.v1")]
[JsonDerivedType(typeof(RetreatOrderPayload), "retreat_order.v1")]
[JsonDerivedType(typeof(SupplyOrderPayload), "supply_order.v1")]
[JsonDerivedType(typeof(ChangeControlCommandPayload), "change_control.v1")]
[JsonDerivedType(typeof(RelationshipActionCommandPayload), "relationship_action.v1")]
[JsonDerivedType(typeof(CharacterActionCommandPayload), "character_action.v1")]
[JsonDerivedType(typeof(CharacterResourceActionCommandPayload), "character_resource_action.v1")]
[JsonDerivedType(typeof(CharacterMarriageActionCommandPayload), "character_marriage_action.v1")]
[JsonDerivedType(typeof(CharacterConditionActionCommandPayload), "character_condition_action.v1")]
[JsonDerivedType(typeof(HouseholdDecisionCommandPayload), "household_decision.v1")]
[JsonDerivedType(typeof(CharacterFamilyActionCommandPayload), "character_family_action.v1")]
[JsonDerivedType(typeof(CharacterComingOfAgeCommandPayload), "character_coming_of_age.v1")]
[JsonDerivedType(typeof(CharacterSuccessionActionCommandPayload), "character_succession_action.v1")]
[JsonDerivedType(typeof(CharacterSuccessionClaimActionCommandPayload), "character_succession_claim_action.v1")]
[JsonDerivedType(typeof(CharacterSuccessionSupportActionCommandPayload), "character_succession_support_action.v1")]
[JsonDerivedType(typeof(PoliticalServiceCommandPayload), "political_service.v1")]
[JsonDerivedType(typeof(SubfactionDecisionCommandPayload), SubfactionSystem.CommandType)]
[JsonDerivedType(typeof(CourtDecisionCommandPayload), CourtSystem.CommandType)]
[JsonDerivedType(typeof(ImperialCommandPayload), ImperialSystem.CommandType)]
[JsonDerivedType(typeof(DiplomaticCommandPayload), DiplomaticSystem.CommandType)]
[JsonDerivedType(typeof(EspionageCommandPayload), EspionageSystem.CommandType)]
[JsonDerivedType(typeof(CrisisCommandPayload), CrisisSystem.CommandType)]
[JsonDerivedType(typeof(WarCommandPayload), WarSystem.CommandType)]
[JsonDerivedType(typeof(PopulationCommandPayload), PopulationSystem.CommandType)]
[JsonDerivedType(typeof(EconomicPolicyCommandPayload), EconomySystem.PolicyCommand)]
[JsonDerivedType(typeof(EconomyCloseCommandPayload), EconomySystem.CloseCommand)]
[JsonDerivedType(typeof(AdministrationCommandPayload), AdministrationSystem.CommandType)]
[JsonDerivedType(typeof(ConstructionCommandPayload), ConstructionSystem.CommandType)]
[JsonDerivedType(typeof(StudyCommandPayload), ProgressionSystem.CommandType)]
[JsonDerivedType(typeof(LevyCommandPayload), LevySystem.CommandType)]
[JsonDerivedType(typeof(ArmyOrganizationCommandPayload), ArmySystem.CommandType)]
[JsonDerivedType(typeof(TrainingCommandPayload), TrainingSystem.CommandType)]
public interface ICampaignCommandPayload;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(ResourcesAdjustedEventPayload), "resources_adjusted.v1")]
[JsonDerivedType(typeof(SimulationTierChangedEventPayload), "tier_changed.v1")]
[JsonDerivedType(typeof(CommandCancelledEventPayload), "command_cancelled.v1")]
[JsonDerivedType(typeof(MovementEventPayload), "movement.v1")]
[JsonDerivedType(typeof(InterceptionEventPayload), "interception.v1")]
[JsonDerivedType(typeof(ControlChangedEventPayload), "control_changed.v1")]
[JsonDerivedType(typeof(SupplyTransferredEventPayload), "supply_transferred.v1")]
[JsonDerivedType(typeof(SupplyProducedEventPayload), "supply_produced.v1")]
[JsonDerivedType(typeof(ArmySupplyConsumedEventPayload), "army_supply_consumed.v1")]
[JsonDerivedType(typeof(RelationshipActionResolvedEventPayload), "relationship_action_resolved.v2")]
[JsonDerivedType(typeof(CharacterActionResolvedEventPayload), "character_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterResourceActionResolvedEventPayload), "character_resource_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterMarriageActionResolvedEventPayload), "character_marriage_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterConditionActionResolvedEventPayload), "character_condition_action_resolved.v1")]
[JsonDerivedType(typeof(HouseholdDecisionResolvedEventPayload), "household_decision_resolved.v1")]
[JsonDerivedType(typeof(CharacterFamilyActionResolvedEventPayload), "character_family_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterCameOfAgeEventPayload), "character_came_of_age.v1")]
[JsonDerivedType(typeof(CharacterSuccessionActionResolvedEventPayload), "character_succession_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterSuccessionClaimActionResolvedEventPayload), "character_succession_claim_action_resolved.v1")]
[JsonDerivedType(typeof(CharacterSuccessionSupportActionResolvedEventPayload), "character_succession_support_action_resolved.v1")]
[JsonDerivedType(typeof(PoliticalServiceResolvedEventPayload), "political_service_resolved.v1")]
[JsonDerivedType(typeof(SubfactionDecidedEventPayload), SubfactionSystem.EventType)]
[JsonDerivedType(typeof(CourtDecidedEventPayload), CourtSystem.EventType)]
[JsonDerivedType(typeof(ImperialResolvedEventPayload), ImperialSystem.EventType)]
[JsonDerivedType(typeof(DiplomaticResolvedEventPayload), DiplomaticSystem.EventType)]
[JsonDerivedType(typeof(EspionageResolvedEventPayload), EspionageSystem.EventType)]
[JsonDerivedType(typeof(CrisisResolvedEventPayload), CrisisSystem.EventType)]
[JsonDerivedType(typeof(WarResolvedEventPayload), WarSystem.EventType)]
[JsonDerivedType(typeof(PopulationMovedEventPayload), PopulationSystem.EventType)]
[JsonDerivedType(typeof(EconomicPolicySetEventPayload), EconomySystem.PolicyEvent)]
[JsonDerivedType(typeof(EconomyClosedEventPayload), EconomySystem.CloseEvent)]
[JsonDerivedType(typeof(AdministrationDecidedEventPayload), AdministrationSystem.EventType)]
[JsonDerivedType(typeof(ConstructionDecidedEventPayload), ConstructionSystem.EventType)]
[JsonDerivedType(typeof(ResearchAdvancedEventPayload), ProgressionSystem.EventType)]
[JsonDerivedType(typeof(LevyDecidedEventPayload), LevySystem.EventType)]
[JsonDerivedType(typeof(ArmyReorganizedEventPayload), ArmySystem.EventType)]
[JsonDerivedType(typeof(TrainingDecidedEventPayload), TrainingSystem.EventType)]
public interface ICampaignEventPayload;

public sealed record AdjustResourcesCommandPayload(EntityId Target, long PeopleDelta, long FoodDelta, long GoldDelta)
    : ICampaignCommandPayload;

public sealed record ChangeSimulationTierCommandPayload(EntityId Target, SimulationTier Tier)
    : ICampaignCommandPayload;

public sealed record ResourcesAdjustedEventPayload(EntityId Target, long PeopleDelta, long FoodDelta, long GoldDelta)
    : ICampaignEventPayload;

public sealed record SimulationTierChangedEventPayload(
    EntityId Target,
    SimulationTier PreviousTier,
    SimulationTier Tier,
    ConservationLedger Before,
    ConservationLedger After)
    : ICampaignEventPayload;

public sealed record CommandCancelledEventPayload(string ReasonCode, string Message)
    : ICampaignEventPayload;

public sealed record CampaignCommand(
    int ContractVersion,
    EntityId CommandId,
    EntityId IssuingActor,
    CampaignDate IssuedDate,
    ResolutionPhase Phase,
    int Priority,
    ICampaignCommandPayload Payload,
    CommandValidationResult Validation)
{
    public string CommandType => Payload switch
    {
        AdjustResourcesCommandPayload => "adjust_resources.v1",
        ChangeSimulationTierCommandPayload => "change_tier.v1",
        MovementOrderPayload => "movement_order.v1",
        RetreatOrderPayload => "retreat_order.v1",
        SupplyOrderPayload => "supply_order.v1",
        ChangeControlCommandPayload => "change_control.v1",
        ArmyOrganizationCommandPayload => ArmySystem.CommandType,
        TrainingCommandPayload => TrainingSystem.CommandType,
        LevyCommandPayload => LevySystem.CommandType,
        StudyCommandPayload => ProgressionSystem.CommandType,
        ConstructionCommandPayload => ConstructionSystem.CommandType,
        AdministrationCommandPayload => AdministrationSystem.CommandType,
        EconomicPolicyCommandPayload => EconomySystem.PolicyCommand,
        EconomyCloseCommandPayload => EconomySystem.CloseCommand,
        PopulationCommandPayload => PopulationSystem.CommandType,
        WarCommandPayload => WarSystem.CommandType,
        CrisisCommandPayload => CrisisSystem.CommandType,
        EspionageCommandPayload => EspionageSystem.CommandType,
        DiplomaticCommandPayload => DiplomaticSystem.CommandType,
        ImperialCommandPayload => ImperialSystem.CommandType,
        CourtDecisionCommandPayload => CourtSystem.CommandType,
        SubfactionDecisionCommandPayload => SubfactionSystem.CommandType,
        PoliticalServiceCommandPayload => "political_service.v1",
        RelationshipActionCommandPayload => "relationship_action.v1",
        CharacterActionCommandPayload => "character_action.v1",
        CharacterResourceActionCommandPayload => "character_resource_action.v1",
        CharacterMarriageActionCommandPayload => "character_marriage_action.v1",
        CharacterConditionActionCommandPayload => "character_condition_action.v1",
        HouseholdDecisionCommandPayload => "household_decision.v1",
        CharacterFamilyActionCommandPayload => "character_family_action.v1",
        CharacterComingOfAgeCommandPayload => "character_coming_of_age.v1",
        CharacterSuccessionActionCommandPayload => "character_succession_action.v1",
        CharacterSuccessionClaimActionCommandPayload => "character_succession_claim_action.v1",
        CharacterSuccessionSupportActionCommandPayload =>
            "character_succession_support_action.v1",
        _ => "unregistered",
    };

    public static CampaignCommand Create(
        EntityId commandId,
        EntityId issuingActor,
        CampaignDate issuedDate,
        ICampaignCommandPayload payload,
        ResolutionPhase phase = ResolutionPhase.Commands,
        int priority = 0) => new(
            ContractVersions.CampaignCommand,
            commandId,
            issuingActor,
            issuedDate,
            phase,
            priority,
            payload,
            CommandValidationResult.Valid);
}

public sealed record CampaignEvent(
    int ContractVersion,
    EntityId EventId,
    EntityId? CausalId,
    CampaignDate ResolutionDate,
    ResolutionPhase Phase,
    int Priority,
    IReadOnlyList<EntityId> AffectedIds,
    ICampaignEventPayload Payload)
{
    public string EventType => Payload switch
    {
        ResourcesAdjustedEventPayload => "resources_adjusted.v1",
        SimulationTierChangedEventPayload => "tier_changed.v1",
        CommandCancelledEventPayload => "command_cancelled.v1",
        MovementEventPayload => "movement.v1",
        InterceptionEventPayload => "interception.v1",
        ControlChangedEventPayload => "control_changed.v1",
        SupplyTransferredEventPayload => "supply_transferred.v1",
        SupplyProducedEventPayload => "supply_produced.v1",
        ArmySupplyConsumedEventPayload => "army_supply_consumed.v1",
        ArmyReorganizedEventPayload => ArmySystem.EventType,
        TrainingDecidedEventPayload => TrainingSystem.EventType,
        LevyDecidedEventPayload => LevySystem.EventType,
        ResearchAdvancedEventPayload => ProgressionSystem.EventType,
        ConstructionDecidedEventPayload => ConstructionSystem.EventType,
        AdministrationDecidedEventPayload => AdministrationSystem.EventType,
        EconomicPolicySetEventPayload => EconomySystem.PolicyEvent,
        EconomyClosedEventPayload => EconomySystem.CloseEvent,
        PopulationMovedEventPayload => PopulationSystem.EventType,
        WarResolvedEventPayload => WarSystem.EventType,
        CrisisResolvedEventPayload => CrisisSystem.EventType,
        EspionageResolvedEventPayload => EspionageSystem.EventType,
        DiplomaticResolvedEventPayload => DiplomaticSystem.EventType,
        ImperialResolvedEventPayload => ImperialSystem.EventType,
        CourtDecidedEventPayload => CourtSystem.EventType,
        SubfactionDecidedEventPayload => SubfactionSystem.EventType,
        PoliticalServiceResolvedEventPayload => "political_service_resolved.v1",
        RelationshipActionResolvedEventPayload => "relationship_action_resolved.v2",
        CharacterActionResolvedEventPayload => "character_action_resolved.v1",
        CharacterResourceActionResolvedEventPayload => "character_resource_action_resolved.v1",
        CharacterMarriageActionResolvedEventPayload => "character_marriage_action_resolved.v1",
        CharacterConditionActionResolvedEventPayload => "character_condition_action_resolved.v1",
        HouseholdDecisionResolvedEventPayload => "household_decision_resolved.v1",
        CharacterFamilyActionResolvedEventPayload => "character_family_action_resolved.v1",
        CharacterCameOfAgeEventPayload => "character_came_of_age.v1",
        CharacterSuccessionActionResolvedEventPayload => "character_succession_action_resolved.v1",
        CharacterSuccessionClaimActionResolvedEventPayload => "character_succession_claim_action_resolved.v1",
        CharacterSuccessionSupportActionResolvedEventPayload =>
            "character_succession_support_action_resolved.v1",
        _ => "unregistered",
    };
}

public enum SimulationTier
{
    Full = 0,
    Reduced = 1,
    Aggregate = 2,
}

public sealed record PendingWorkItem(EntityId WorkId, CampaignDate DueDate, long Amount);

public readonly record struct ConservationLedger(long People, long Food, long Gold, long PendingWorkAmount)
{
    public static ConservationLedger From(SyntheticEntitySnapshot entity) => new(
        entity.People,
        entity.Food,
        entity.Gold,
        entity.PendingWork.Sum(work => work.Amount));
}

public sealed record SyntheticEntitySnapshot(
    EntityId Id,
    SimulationTier Tier,
    long People,
    long Food,
    long Gold,
    IReadOnlyList<PendingWorkItem> PendingWork)
{
    public SyntheticEntitySnapshot Canonicalize() => this with
    {
        PendingWork = PendingWork.OrderBy(work => work.DueDate)
            .ThenBy(work => work.WorkId)
            .ToArray(),
    };
}

public sealed record SystemVersion(string SystemId, int Version);

public sealed record WorldSnapshot(
    int ContractVersion,
    CampaignCalendar Calendar,
    ulong RootSeed,
    IReadOnlyList<RandomStreamState> RandomStreams,
    IReadOnlyList<SyntheticEntitySnapshot> Entities,
    IReadOnlyList<CampaignCommand> PendingCommands,
    IReadOnlyList<SystemVersion> SystemVersions,
    CampaignDate? LastEventDate,
    ResolutionPhase? LastEventPhase,
    int? LastEventPriority,
    EntityId? LastEventId)
{
    public GeographicWorldSnapshot Geography { get; init; } = GeographicWorldSnapshot.Empty;

    public CharacterWorldSnapshot Characters { get; init; } = CharacterWorldSnapshot.Empty;

    public RelationshipWorldSnapshot Relationships { get; init; } = RelationshipWorldSnapshot.Empty;

    public CareerWorldSnapshot Careers { get; init; } = CareerWorldSnapshot.Empty;

    public CharacterResourceWorldSnapshot CharacterResources { get; init; } =
        CharacterResourceWorldSnapshot.Empty;

    public CharacterEstateHoldingWorldSnapshot CharacterEstateHoldings { get; init; } =
        CharacterEstateHoldingWorldSnapshot.Empty;

    public CharacterMarriageWorldSnapshot CharacterMarriages { get; init; } =
        CharacterMarriageWorldSnapshot.Empty;

    public CharacterGuardianshipWorldSnapshot CharacterGuardianships { get; init; } =
        CharacterGuardianshipWorldSnapshot.Empty;

    public CharacterPregnancyWorldSnapshot CharacterPregnancies { get; init; } =
        CharacterPregnancyWorldSnapshot.Empty;

    public CharacterSuccessionWorldSnapshot CharacterSuccessions { get; init; } =
        CharacterSuccessionWorldSnapshot.Empty;

    public PoliticalWorldSnapshot Politics { get; init; } = PoliticalWorldSnapshot.Empty;

    public SubfactionGovernanceSnapshot SubfactionGovernance { get; init; } = SubfactionGovernanceSnapshot.Empty;

    public CourtWorldSnapshot Courts { get; init; } = CourtWorldSnapshot.Empty;

    public ImperialWorldSnapshot Imperial { get; init; } = ImperialWorldSnapshot.Empty;

    public DiplomaticWorldSnapshot Diplomacy { get; init; } = DiplomaticWorldSnapshot.Empty;

    public EspionageWorldSnapshot Espionage { get; init; } = EspionageWorldSnapshot.Empty;

    public CrisisWorldSnapshot Crises { get; init; } = CrisisWorldSnapshot.Empty;

    public WarWorldSnapshot Wars { get; init; } = WarWorldSnapshot.Empty;

    public PopulationWorldSnapshot Population { get; init; } = PopulationWorldSnapshot.Empty;

    public EconomyWorldSnapshot Economy { get; init; } = EconomyWorldSnapshot.Empty;

    public AdministrationWorldSnapshot Administration { get; init; } = AdministrationWorldSnapshot.Empty;

    public ConstructionWorldSnapshot Construction { get; init; } = ConstructionWorldSnapshot.Empty;

    public ProgressionWorldSnapshot Progression { get; init; } = ProgressionWorldSnapshot.Empty;

    public LevyWorldSnapshot Levies { get; init; } = LevyWorldSnapshot.Empty;

    public ArmyWorldSnapshot Armies { get; init; } = ArmyWorldSnapshot.Empty;

    public RecruitmentWorldSnapshot Recruitment { get; init; } = RecruitmentWorldSnapshot.Empty;

    public TrainingWorldSnapshot Training { get; init; } = TrainingWorldSnapshot.Empty;
}
