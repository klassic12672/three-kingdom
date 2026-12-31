using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Simulation.Core;

public interface IWorldQuery
{
    CampaignCalendar Calendar { get; }

    IReadOnlyList<SyntheticEntitySnapshot> Entities { get; }

    IGeographicWorldQuery Geography { get; }

    IAuthoritativeCharacterWorldQuery Characters { get; }

    IAuthoritativeRelationshipWorldQuery Relationships { get; }

    IAuthoritativeCareerWorldQuery Careers { get; }

    IAuthoritativeCharacterResourceWorldQuery CharacterResources { get; }

    IAuthoritativeCharacterEstateHoldingWorldQuery CharacterEstateHoldings { get; }

    IAuthoritativeCharacterMarriageWorldQuery CharacterMarriages { get; }

    IAuthoritativeCharacterGuardianshipWorldQuery CharacterGuardianships { get; }

    IAuthoritativeCharacterPregnancyWorldQuery CharacterPregnancies { get; }

    IAuthoritativeCharacterSuccessionWorldQuery CharacterSuccessions { get; }

    IAuthoritativePoliticalWorldQuery Politics { get; }

    IAuthoritativeSubfactionQuery SubfactionGovernance { get; }

    IAuthoritativeCourtQuery Courts { get; }

    IAuthoritativeImperialQuery Imperial { get; }

    IAuthoritativeDiplomaticQuery Diplomacy { get; }

    IAuthoritativeEspionageQuery Espionage { get; }

    IAuthoritativeCrisisQuery Crises { get; }

    IAuthoritativeWarQuery Wars { get; }

    IAuthoritativePopulationQuery Population { get; }

    IAuthoritativeEconomyQuery Economy { get; }

    IAuthoritativeAdministrationQuery Administration { get; }

    IAuthoritativeConstructionQuery Construction { get; }

    IAuthoritativeProgressionQuery Progression { get; }

    IAuthoritativeLevyQuery Levies { get; }

    IAuthoritativeArmyQuery Armies { get; }

    IAuthoritativeRecruitmentQuery Recruitment { get; }

    IAuthoritativeTrainingQuery Training { get; }

    bool TryGetEntity(EntityId id, [NotNullWhen(true)] out SyntheticEntitySnapshot? entity);
}

public sealed class WorldState : IWorldQuery
{
    private static readonly IReadOnlyList<SystemVersion> CurrentSystemVersions =
    [
        new("simulation.calendar", 1),
        new("simulation.synthetic_entities", 1),
        new("simulation.command_events", 1),
        new("simulation.geography", 1),
        new("simulation.characters", CharacterContractVersions.Snapshot),
        new("simulation.relationships", RelationshipContractVersions.Snapshot),
        new("simulation.character_careers", CareerContractVersions.Snapshot),
        new(CharacterResourceSystem.SystemId, CharacterResourceSystem.Version),
        new(CharacterEstateHoldingSystem.SystemId, CharacterEstateHoldingSystem.Version),
        new(CharacterMarriageSystem.SystemId, CharacterMarriageSystem.Version),
        new(CharacterGuardianshipSystem.SystemId, CharacterGuardianshipSystem.Version),
        new(CharacterPregnancySystem.SystemId, CharacterPregnancySystem.Version),
        new(CharacterSuccessionSystem.SystemId, CharacterSuccessionSystem.Version),
        new(PoliticalSystem.SystemId, PoliticalSystem.Version),
        new(SubfactionSystem.SystemId, SubfactionSystem.Version),
        new(CourtSystem.SystemId, CourtSystem.Version),
        new(ImperialSystem.SystemId, ImperialSystem.Version),
        new(DiplomaticSystem.SystemId, DiplomaticSystem.Version),
        new(EspionageSystem.SystemId, EspionageSystem.Version),
        new(CrisisSystem.SystemId, CrisisSystem.Version),
        new(WarSystem.SystemId, WarSystem.Version),
        new(PopulationSystem.SystemId, PopulationSystem.Version),
        new(EconomySystem.SystemId, EconomySystem.Version),
        new(AdministrationSystem.SystemId, AdministrationSystem.Version),
        new(ConstructionSystem.SystemId, ConstructionSystem.Version),
        new(ProgressionSystem.SystemId, ProgressionSystem.Version),
        new(LevySystem.SystemId, LevySystem.Version),
        new(ArmySystem.SystemId, ArmySystem.Version),
        new(RecruitmentSystem.SystemId, RecruitmentSystem.Version),
        new(TrainingSystem.SystemId, TrainingSystem.Version),
    ];

    private readonly SortedDictionary<EntityId, SyntheticEntitySnapshot> entities = [];
    private readonly List<CampaignCommand> pendingCommands = [];
    private CampaignDate? lastEventDate;
    private ResolutionPhase? lastEventPhase;
    private int? lastEventPriority;
    private EntityId? lastEventId;

    private WorldState(
        CampaignCalendar calendar,
        ulong rootSeed,
        IEnumerable<RandomStreamState>? streams,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings,
        CharacterMarriageWorldSnapshot characterMarriages,
        CharacterGuardianshipWorldSnapshot characterGuardianships,
        CharacterPregnancyWorldSnapshot characterPregnancies,
        CharacterSuccessionWorldSnapshot characterSuccessions,
        PoliticalWorldSnapshot politics,
        SubfactionGovernanceSnapshot subfactionGovernance,
        CourtWorldSnapshot courts,
        ImperialWorldSnapshot imperial,
        DiplomaticWorldSnapshot diplomacy,
        EspionageWorldSnapshot espionage,
        CrisisWorldSnapshot crises,
        WarWorldSnapshot wars,
        PopulationWorldSnapshot population,
        EconomyWorldSnapshot economy,
        AdministrationWorldSnapshot administration,
        ConstructionWorldSnapshot construction,
        ProgressionWorldSnapshot progression,
        LevyWorldSnapshot levies,
        ArmyWorldSnapshot armies,
        RecruitmentWorldSnapshot recruitment,
        TrainingWorldSnapshot training)
    {
        if (!calendar.Date.IsValid || calendar.TurnIndex < 0)
        {
            throw new SimulationValidationException("Campaign calendar is invalid.");
        }

        Calendar = calendar;
        RootSeed = rootSeed;
        Random = new DeterministicRandomStreams(rootSeed, streams);
        Geography = new GeographicWorldState(geography);
        Training = new TrainingWorldState(training, this);
        Geography.ConnectTraining(Training);
        Characters = new CharacterWorldState(characters, calendar.Date);
        Relationships = new RelationshipWorldState(relationships, Characters, calendar);
        Careers = new CharacterCareerWorldState(careers, Characters, calendar);
        CharacterResources = new CharacterResourceWorldState(
            characterResources,
            Characters,
            calendar);
        CharacterEstateHoldings = new CharacterEstateHoldingWorldState(
            characterEstateHoldings,
            Characters,
            calendar.Date);
        CharacterMarriages = new CharacterMarriageWorldState(
            characterMarriages,
            Characters,
            calendar);
        CharacterGuardianships = new CharacterGuardianshipWorldState(
            characterGuardianships,
            Characters,
            calendar);
        ValidateCharacterEducationAttainmentGuardianships();
        CharacterPregnancies = new CharacterPregnancyWorldState(
            characterPregnancies,
            Characters,
            CharacterMarriages,
            calendar);
        CharacterSuccessions = new CharacterSuccessionWorldState(
            characterSuccessions,
            Characters,
            calendar);
        ValidateSuccessionResolutionCrossSubsystemEvidence();
        Politics = new PoliticalWorldState(politics, Characters, calendar.Date);
        SubfactionGovernance = new SubfactionWorldState(subfactionGovernance, Politics, Characters, calendar.Date);
        Crises = new CrisisWorldState(crises, Politics, Characters, Relationships, CharacterSuccessions,
            SubfactionGovernance, Geography, courts, calendar.Date);
        Courts = new CourtWorldState(courts, Politics, Characters, Careers, SubfactionGovernance, Crises, calendar.Date);
        Imperial = new ImperialWorldState(imperial, Politics, Courts, Characters, Geography, calendar.Date);
        Crises.ValidateRestoredState(Courts, Imperial, calendar.Date);
        Espionage = new EspionageWorldState(espionage, rootSeed, Politics, Characters, Relationships,
            SubfactionGovernance, Geography, CharacterSuccessions, calendar.Date);
        Diplomacy = new DiplomaticWorldState(diplomacy, Politics, Characters, CharacterSuccessions,
            Geography.Graph, Espionage, Crises, calendar.Date);
        Wars = new WarWorldState(wars, this, calendar.Date);
        Diplomacy.ConnectWars(Wars);
        Population = new PopulationWorldState(population, this);
        Geography.ConnectPopulation(Population);
        Economy = new EconomyWorldState(economy, this, population.OpenedOn);
        Geography.ConnectEconomy(Economy);
        Administration = new AdministrationWorldState(administration, this, economy.Started);
        Construction = new ConstructionWorldState(construction, this, administration.Started);
        Progression = new ProgressionWorldState(progression, this, construction.Started);
        Levies = new LevyWorldState(levies, this, economy.Started);
        Recruitment = new RecruitmentWorldState(recruitment, this, armies.Started);
        Armies = new ArmyWorldState(armies, this);
        Recruitment.ValidateBindings(armies, progression.Catalog);
        Training.Bind(economy.Started, recruitment.Started, levies, progression.Catalog);
        Population.RestoreHistory(population, economy, administration, construction, progression, levies, training, armies);
        Levies.ValidateCoverage();
        Training.FinishRestore(training, armies);
        Administration.ValidateRestoredState();
        Construction.ValidateRestoredState();
    }

    private void ValidateCharacterEducationAttainmentGuardianships()
    {
        IReadOnlyDictionary<EntityId, CharacterGuardianshipState> guardianships =
            CharacterGuardianships.Guardianships.ToDictionary(item => item.GuardianshipId);
        foreach (CharacterEducationAttainment attainment in Characters.Profiles
                     .SelectMany(profile => profile.EducationAttainments))
        {
            if (!guardianships.TryGetValue(
                    attainment.PrimaryGuardianshipId,
                    out CharacterGuardianshipState? guardianship)
                || guardianship.WardCharacterId != attainment.WardCharacterId
                || guardianship.GuardianCharacterId != attainment.TeacherCharacterId
                || attainment.ResolutionDate.CompareTo(guardianship.EstablishedDate) < 0
                || attainment.ResolutionTurnIndex < guardianship.EstablishedTurnIndex
                || (guardianship.EndDate is CampaignDate endDate
                    && attainment.ResolutionDate.CompareTo(endDate) > 0)
                || (guardianship.EndTurnIndex is long endTurnIndex
                    && attainment.ResolutionTurnIndex > endTurnIndex))
            {
                throw new SimulationValidationException(
                    $"Character education attainment '{attainment.AttainmentId}' does not match its retained primary guardianship source.");
            }
        }
    }

    private void ValidateSuccessionResolutionCrossSubsystemEvidence()
    {
        IReadOnlyDictionary<EntityId, CharacterGuardianshipState> guardianships =
            CharacterGuardianships.Guardianships.ToDictionary(
                item => item.GuardianshipId);
        foreach (SuccessionResolutionState resolution in CharacterSuccessions.Resolutions)
        {
            if (!Characters.TryGetCharacterProfile(
                    resolution.SubjectCharacterId,
                    out AuthoritativeCharacterProfile? subject)
                || subject.Condition.VitalStatus != CharacterVitalStatus.Dead)
            {
                throw new SimulationValidationException(
                    $"Succession resolution '{resolution.ResolutionId}' must refer to its dead subject.");
            }

            foreach (SuccessionEstateTransfer transfer
                     in resolution.Inheritance.EstateTransfers)
            {
                if (!CharacterEstateHoldings.TryGetHolding(
                        transfer.EstateId,
                        out _))
                {
                    throw new SimulationValidationException(
                        $"Succession resolution '{resolution.ResolutionId}' refers to missing estate '{transfer.EstateId}'.");
                }
            }

            if (resolution.Regency is not SuccessionRegencyHook
                {
                    SourceGuardianshipId: EntityId guardianshipId,
                    SourceGuardianCharacterId: EntityId guardianId,
                } regency)
            {
                continue;
            }

            if (!guardianships.TryGetValue(
                    guardianshipId,
                    out CharacterGuardianshipState? guardianship)
                || guardianship.WardCharacterId
                    != regency.SuccessorCharacterId
                || guardianship.GuardianCharacterId != guardianId
                || guardianship.EstablishedDate.CompareTo(
                    resolution.ResolutionDate) > 0
                || guardianship.EstablishedTurnIndex
                    > resolution.ResolutionTurnIndex
                || guardianship.EndDate is CampaignDate endDate
                    && endDate.CompareTo(resolution.ResolutionDate) < 0
                || guardianship.EndTurnIndex is long endTurnIndex
                    && endTurnIndex < resolution.ResolutionTurnIndex)
            {
                throw new SimulationValidationException(
                    $"Succession resolution '{resolution.ResolutionId}' does not match its retained source guardianship.");
            }
        }
    }

    public CampaignCalendar Calendar { get; private set; }

    public ulong RootSeed { get; }

    internal DeterministicRandomStreams Random { get; }

    public GeographicWorldState Geography { get; }

    public CharacterWorldState Characters { get; }

    public RelationshipWorldState Relationships { get; }

    public CharacterCareerWorldState Careers { get; }

    public CharacterResourceWorldState CharacterResources { get; }

    public CharacterEstateHoldingWorldState CharacterEstateHoldings { get; }

    public CharacterMarriageWorldState CharacterMarriages { get; }

    public CharacterGuardianshipWorldState CharacterGuardianships { get; }

    public CharacterPregnancyWorldState CharacterPregnancies { get; }

    public CharacterSuccessionWorldState CharacterSuccessions { get; }

    public PoliticalWorldState Politics { get; }

    public SubfactionWorldState SubfactionGovernance { get; }

    public CourtWorldState Courts { get; }

    public ImperialWorldState Imperial { get; }

    public DiplomaticWorldState Diplomacy { get; }

    public EspionageWorldState Espionage { get; }

    public CrisisWorldState Crises { get; }

    public WarWorldState Wars { get; }

    public PopulationWorldState Population { get; }

    public EconomyWorldState Economy { get; }

    public AdministrationWorldState Administration { get; }

    public ConstructionWorldState Construction { get; }

    public ProgressionWorldState Progression { get; }

    public LevyWorldState Levies { get; }

    public ArmyWorldState Armies { get; }

    public RecruitmentWorldState Recruitment { get; }

    public TrainingWorldState Training { get; }

    IGeographicWorldQuery IWorldQuery.Geography => Geography;

    IAuthoritativeCharacterWorldQuery IWorldQuery.Characters => Characters;

    IAuthoritativeRelationshipWorldQuery IWorldQuery.Relationships => Relationships;

    IAuthoritativeCareerWorldQuery IWorldQuery.Careers => Careers;

    IAuthoritativeCharacterResourceWorldQuery IWorldQuery.CharacterResources => CharacterResources;

    IAuthoritativeCharacterEstateHoldingWorldQuery IWorldQuery.CharacterEstateHoldings =>
        CharacterEstateHoldings;

    IAuthoritativeCharacterMarriageWorldQuery IWorldQuery.CharacterMarriages =>
        CharacterMarriages;

    IAuthoritativeCharacterGuardianshipWorldQuery IWorldQuery.CharacterGuardianships =>
        CharacterGuardianships;

    IAuthoritativeCharacterPregnancyWorldQuery IWorldQuery.CharacterPregnancies =>
        CharacterPregnancies;

    IAuthoritativeCharacterSuccessionWorldQuery IWorldQuery.CharacterSuccessions =>
        CharacterSuccessions;

    IAuthoritativePoliticalWorldQuery IWorldQuery.Politics => Politics;

    IAuthoritativeSubfactionQuery IWorldQuery.SubfactionGovernance => SubfactionGovernance;

    IAuthoritativeCourtQuery IWorldQuery.Courts => Courts;

    IAuthoritativeImperialQuery IWorldQuery.Imperial => Imperial;

    IAuthoritativeDiplomaticQuery IWorldQuery.Diplomacy => Diplomacy;

    IAuthoritativeEspionageQuery IWorldQuery.Espionage => Espionage;

    IAuthoritativeCrisisQuery IWorldQuery.Crises => Crises;

    IAuthoritativeWarQuery IWorldQuery.Wars => Wars;

    IAuthoritativePopulationQuery IWorldQuery.Population => Population;

    IAuthoritativeEconomyQuery IWorldQuery.Economy => Economy;

    IAuthoritativeAdministrationQuery IWorldQuery.Administration => Administration;

    IAuthoritativeConstructionQuery IWorldQuery.Construction => Construction;

    IAuthoritativeProgressionQuery IWorldQuery.Progression => Progression;

    IAuthoritativeLevyQuery IWorldQuery.Levies => Levies;

    IAuthoritativeArmyQuery IWorldQuery.Armies => Armies;

    IAuthoritativeRecruitmentQuery IWorldQuery.Recruitment => Recruitment;

    IAuthoritativeTrainingQuery IWorldQuery.Training => Training;

    public IReadOnlyList<SyntheticEntitySnapshot> Entities => entities.Values.Select(CloneEntity).ToArray();

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot? geography = null) => Create(
            startDate,
            seed,
            initialEntities,
            geography ?? GeographicWorldSnapshot.Empty,
            CharacterWorldSnapshot.Empty,
            RelationshipWorldSnapshot.Empty,
            CareerWorldSnapshot.Empty,
            CharacterResourceWorldSnapshot.Empty,
            CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters) => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            RelationshipWorldSnapshot.Empty,
            CareerWorldSnapshot.Empty,
            CharacterResourceWorldSnapshot.Empty,
            CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships) => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            CareerWorldSnapshot.Empty,
            CharacterResourceWorldSnapshot.Empty,
            CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers) => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            careers,
            CharacterResourceWorldSnapshot.Empty,
            CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources) => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            careers,
            characterResources,
            CharacterEstateHoldingWorldSnapshot.Empty,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings) => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            careers,
            characterResources,
            characterEstateHoldings,
            CharacterMarriageWorldSnapshot.Empty,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings,
        CharacterMarriageWorldSnapshot characterMarriages)
        => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            careers,
            characterResources,
            characterEstateHoldings,
            characterMarriages,
            CharacterGuardianshipWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings,
        CharacterMarriageWorldSnapshot characterMarriages,
        CharacterGuardianshipWorldSnapshot characterGuardianships)
        => Create(
            startDate,
            seed,
            initialEntities,
            geography,
            characters,
            relationships,
            careers,
            characterResources,
            characterEstateHoldings,
            characterMarriages,
            characterGuardianships,
            CharacterPregnancyWorldSnapshot.Empty);

    public static WorldState Create(
        CampaignDate startDate,
        ulong seed,
        IEnumerable<SyntheticEntitySnapshot> initialEntities,
        GeographicWorldSnapshot geography,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings,
        CharacterMarriageWorldSnapshot characterMarriages,
        CharacterGuardianshipWorldSnapshot characterGuardianships,
        CharacterPregnancyWorldSnapshot characterPregnancies,
        CharacterSuccessionWorldSnapshot? characterSuccessions = null,
        PoliticalWorldSnapshot? politics = null,
        SubfactionGovernanceSnapshot? subfactionGovernance = null,
        CourtWorldSnapshot? courts = null,
        ImperialWorldSnapshot? imperial = null,
        DiplomaticWorldSnapshot? diplomacy = null,
        EspionageWorldSnapshot? espionage = null,
        CrisisWorldSnapshot? crises = null,
        WarWorldSnapshot? wars = null,
        PopulationWorldSnapshot? population = null,
        EconomyWorldSnapshot? economy = null,
        AdministrationWorldSnapshot? administration = null,
        ConstructionWorldSnapshot? construction = null,
        ProgressionWorldSnapshot? progression = null,
        LevyWorldSnapshot? levies = null,
        ArmyWorldSnapshot? armies = null,
        RecruitmentWorldSnapshot? recruitment = null,
        TrainingWorldSnapshot? training = null)
    {
        WorldState world = new(
            new CampaignCalendar(startDate, 0),
            seed,
            null,
            geography,
            characters,
            relationships,
            careers,
            characterResources,
            characterEstateHoldings,
            characterMarriages,
            characterGuardianships,
            characterPregnancies,
            characterSuccessions ?? CharacterSuccessionWorldSnapshot.Empty,
            politics ?? PoliticalWorldSnapshot.Empty,
            subfactionGovernance ?? SubfactionGovernanceSnapshot.Empty,
            courts ?? CourtWorldSnapshot.Empty,
            imperial ?? ImperialWorldSnapshot.Empty,
            diplomacy ?? DiplomaticWorldSnapshot.Empty,
            espionage ?? EspionageWorldSnapshot.Empty,
            crises ?? CrisisWorldSnapshot.Empty,
            wars ?? WarWorldSnapshot.Empty,
            population ?? PopulationWorldSnapshot.Empty,
            economy ?? EconomyWorldSnapshot.Empty,
            administration ?? AdministrationWorldSnapshot.Empty,
            construction ?? ConstructionWorldSnapshot.Empty,
            progression ?? ProgressionWorldSnapshot.Empty,
            levies ?? LevyWorldSnapshot.Empty,
            armies ?? ArmyWorldSnapshot.Empty,
            recruitment ?? RecruitmentWorldSnapshot.Empty,
            training ?? TrainingWorldSnapshot.Empty);
        foreach (SyntheticEntitySnapshot entity in initialEntities.OrderBy(item => item.Id))
        {
            SyntheticEntitySnapshot canonical = ValidateEntity(entity).Canonicalize();
            if (!world.entities.TryAdd(canonical.Id, canonical))
            {
                throw new SimulationValidationException($"Duplicate entity ID '{canonical.Id}'.");
            }
        }

        return world;
    }

    public static WorldState Restore(WorldSnapshot snapshot)
    {
        if (snapshot is null
            || snapshot.RandomStreams is null
            || snapshot.Entities is null
            || snapshot.PendingCommands is null
            || snapshot.SystemVersions is null
            || snapshot.Geography is null
            || snapshot.Characters is null
            || snapshot.Relationships is null
            || snapshot.Careers is null
            || snapshot.CharacterResources is null
            || snapshot.CharacterEstateHoldings is null
            || snapshot.CharacterMarriages is null
            || snapshot.CharacterGuardianships is null
            || snapshot.CharacterPregnancies is null
            || snapshot.CharacterSuccessions is null
            || snapshot.Politics is null
            || snapshot.SubfactionGovernance is null
            || snapshot.Courts is null
            || snapshot.Imperial is null
            || snapshot.Diplomacy is null
            || snapshot.Espionage is null
            || snapshot.Crises is null
            || snapshot.Wars is null
            || snapshot.Population is null
            || snapshot.Economy is null
            || snapshot.Administration is null
            || snapshot.Construction is null
            || snapshot.Progression is null
            || snapshot.Levies is null
            || snapshot.Armies is null
            || snapshot.Recruitment is null
            || snapshot.Training is null
            || snapshot.Entities.Any(entity => entity is null)
            || snapshot.PendingCommands.Any(command => command is null))
        {
            throw new SaveCompatibilityException("Snapshot is missing required objects or collections.");
        }

        if (snapshot.ContractVersion != ContractVersions.WorldSnapshot)
        {
            throw new SaveCompatibilityException($"Unsupported world snapshot contract version {snapshot.ContractVersion}.");
        }

        // A standalone pre-politics snapshot may omit the registration only with no political data.
        // Current save envelopes require an explicit snapshot and registration before deserialization.
        IReadOnlyList<SystemVersion> versions = snapshot.SystemVersions;
        if (!versions.Any(v => v?.SystemId == PoliticalSystem.SystemId)
            && snapshot.Politics is
            {
                ContractVersion: PoliticalSystem.ContractVersion,
                Factions.Count: 0, Subfactions.Count: 0, Memberships.Count: 0, Services.Count: 0,
            }
            && !snapshot.PendingCommands.Any(c => c.Payload is PoliticalServiceCommandPayload))
        {
            versions = [.. versions, new SystemVersion(PoliticalSystem.SystemId, PoliticalSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == SubfactionSystem.SystemId)
            && snapshot.SubfactionGovernance is { ContractVersion: SubfactionSystem.Version, Budgets.Count: 0, Mandates.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is SubfactionDecisionCommandPayload))
        {
            versions = [.. versions, new SystemVersion(SubfactionSystem.SystemId, SubfactionSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == CourtSystem.SystemId)
            && snapshot.Courts is { ContractVersion: CourtSystem.Version, Courts.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is CourtDecisionCommandPayload))
        {
            versions = [.. versions, new SystemVersion(CourtSystem.SystemId, CourtSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == ImperialSystem.SystemId)
            && snapshot.Imperial is { ContractVersion: ImperialSystem.Version, Institution: null, Instruments.Count: 0, Grants.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is ImperialCommandPayload))
        {
            versions = [.. versions, new SystemVersion(ImperialSystem.SystemId, ImperialSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == DiplomaticSystem.SystemId)
            && snapshot.Diplomacy is { ContractVersion: DiplomaticSystem.Version, Funds.Count: 0, Ledger.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is DiplomaticCommandPayload)
            && snapshot.LastEventPhase != ResolutionPhase.DiplomaticReview)
        {
            versions = [.. versions, new SystemVersion(DiplomaticSystem.SystemId, DiplomaticSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == EspionageSystem.SystemId)
            && snapshot.Espionage is { ContractVersion: EspionageSystem.Version, Operations.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is EspionageCommandPayload)
            && snapshot.LastEventPhase != ResolutionPhase.EspionageReview)
        {
            versions = [.. versions, new SystemVersion(EspionageSystem.SystemId, EspionageSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == CrisisSystem.SystemId)
            && snapshot.Crises is { ContractVersion: CrisisSystem.Version, Garrisons.Count: 0, Decisions.Count: 0, SeatChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is CrisisCommandPayload)
            && snapshot.LastEventPhase != ResolutionPhase.CrisisReview)
        {
            versions = [.. versions, new SystemVersion(CrisisSystem.SystemId, CrisisSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == WarSystem.SystemId)
            && snapshot.Wars is { ContractVersion: WarSystem.Version, Decisions.Count: 0, SeatChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is WarCommandPayload)
            && snapshot.LastEventPhase != ResolutionPhase.WarReview)
        {
            versions = [.. versions, new SystemVersion(WarSystem.SystemId, WarSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == PopulationSystem.SystemId)
            && snapshot.Population is { ContractVersion: PopulationSystem.Version, OpenedOn: null,
                Registers.Count: 0, Movements.Count: 0, SeatChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is PopulationCommandPayload))
        {
            versions = [.. versions, new SystemVersion(PopulationSystem.SystemId, PopulationSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == EconomySystem.SystemId)
            && snapshot.Economy is { ContractVersion: EconomySystem.Version, Started: null,
                Sites.Count: 0, Policies.Count: 0, Closings.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is EconomicPolicyCommandPayload or EconomyCloseCommandPayload)
            && snapshot.LastEventPhase != ResolutionPhase.Economy)
        {
            versions = [.. versions, new SystemVersion(EconomySystem.SystemId, EconomySystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == AdministrationSystem.SystemId)
            && snapshot.Administration is { ContractVersion: AdministrationSystem.Version, Started: null,
                Sites.Count: 0, Officers.Count: 0, OpeningStatus.Count: 0, OpeningEstates.Count: 0,
                Decisions.Count: 0, Changes.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is AdministrationCommandPayload))
        {
            versions = [.. versions, new SystemVersion(AdministrationSystem.SystemId, AdministrationSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == ConstructionSystem.SystemId)
            && snapshot.Construction is { ContractVersion: ConstructionSystem.Version, Started: null,
                Sites.Count: 0, Decisions.Count: 0, AvailabilityChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is ConstructionCommandPayload))
        {
            versions = [.. versions, new SystemVersion(ConstructionSystem.SystemId, ConstructionSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == ProgressionSystem.SystemId)
            && snapshot.Progression is { ContractVersion: ProgressionSystem.Version, Started: null,
                Catalog.Nodes.Count: 0, Owners.Count: 0, Decisions.Count: 0, AvailabilityChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is StudyCommandPayload))
        {
            versions = [.. versions, new SystemVersion(ProgressionSystem.SystemId, ProgressionSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == LevySystem.SystemId)
            && snapshot.Levies is { ContractVersion: LevySystem.Version, Started: null,
                Sites.Count: 0, Decisions.Count: 0, AvailabilityChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is LevyCommandPayload))
        {
            versions = [.. versions, new SystemVersion(LevySystem.SystemId, LevySystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == ArmySystem.SystemId)
            && snapshot.Armies is { ContractVersion: ArmySystem.Version, Started: null,
                Armies.Count: 0, Decisions.Count: 0, AvailabilityChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is ArmyOrganizationCommandPayload))
        {
            versions = [.. versions, new SystemVersion(ArmySystem.SystemId, ArmySystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == RecruitmentSystem.SystemId)
            && snapshot.Recruitment is { ContractVersion: RecruitmentSystem.Version, Started: null,
                Catalog.Types.Count: 0, Catalog.Generals.Count: 0 })
        {
            versions = [.. versions, new SystemVersion(RecruitmentSystem.SystemId, RecruitmentSystem.Version)];
        }

        if (!versions.Any(v => v?.SystemId == TrainingSystem.SystemId)
            && snapshot.Training is { ContractVersion: TrainingSystem.Version, Started: null, Sites.Count: 0,
                Forces.Count: 0, Decisions.Count: 0, Movements.Count: 0, StrengthChanges.Count: 0 }
            && !snapshot.PendingCommands.Any(c => c.Payload is TrainingCommandPayload))
        {
            versions = [.. versions, new SystemVersion(TrainingSystem.SystemId, TrainingSystem.Version)];
        }

        (CharacterWorldSnapshot characters, CareerWorldSnapshot careers, CharacterResourceWorldSnapshot characterResources, CharacterEstateHoldingWorldSnapshot characterEstateHoldings, CharacterMarriageWorldSnapshot characterMarriages, CharacterGuardianshipWorldSnapshot characterGuardianships, CharacterPregnancyWorldSnapshot characterPregnancies, CharacterSuccessionWorldSnapshot characterSuccessions) = ValidateSystemVersions(
            versions,
            snapshot.Characters,
            snapshot.Relationships,
            snapshot.Careers,
            snapshot.CharacterResources,
            snapshot.CharacterEstateHoldings,
            snapshot.CharacterMarriages,
            snapshot.CharacterGuardianships,
            snapshot.CharacterPregnancies,
            snapshot.CharacterSuccessions);
        ValidatePendingCommands(snapshot.PendingCommands);

        WorldState world = new(
            snapshot.Calendar,
            snapshot.RootSeed,
            snapshot.RandomStreams,
            snapshot.Geography,
            characters,
            snapshot.Relationships,
            careers,
            characterResources,
            characterEstateHoldings,
            characterMarriages,
            characterGuardianships,
            characterPregnancies,
            characterSuccessions,
            snapshot.Politics,
            snapshot.SubfactionGovernance,
            snapshot.Courts,
            snapshot.Imperial,
            snapshot.Diplomacy,
            snapshot.Espionage,
            snapshot.Crises,
            snapshot.Wars,
            snapshot.Population,
            snapshot.Economy,
            snapshot.Administration,
            snapshot.Construction,
            snapshot.Progression,
            snapshot.Levies,
            snapshot.Armies,
            snapshot.Recruitment,
            snapshot.Training)
        {
            lastEventDate = snapshot.LastEventDate,
            lastEventPhase = snapshot.LastEventPhase,
            lastEventPriority = snapshot.LastEventPriority,
            lastEventId = snapshot.LastEventId,
        };

        foreach (SyntheticEntitySnapshot entity in snapshot.Entities.OrderBy(item => item.Id))
        {
            SyntheticEntitySnapshot canonical = ValidateEntity(entity).Canonicalize();
            if (!world.entities.TryAdd(canonical.Id, canonical))
            {
                throw new SimulationValidationException($"Duplicate entity ID '{canonical.Id}' in snapshot.");
            }
        }

        foreach (var pending in snapshot.PendingCommands)
        {
            if (pending.Payload is PoliticalServiceCommandPayload service)
            {
                if (pending.Phase != ResolutionPhase.Commands || pending.IssuedDate.CompareTo(snapshot.Calendar.Date) < 0)
                {
                    throw new SimulationValidationException("Invalid pending political service date or phase.");
                }

                // An earlier decision may have made a valid pending request stale. Recheck its live state at resolution.
                world.Politics.ValidatePending(pending, service);
            }
            else if (pending.Payload is SubfactionDecisionCommandPayload decision)
            {
                if (pending.IssuedDate.CompareTo(snapshot.Calendar.Date) < 0)
                {
                    throw new SimulationValidationException("Subfaction decision predates the current calendar.");
                }
                world.SubfactionGovernance.ValidatePending(pending, decision);
            }
            else if (pending.Payload is CourtDecisionCommandPayload court)
            {
                if (pending.IssuedDate.CompareTo(snapshot.Calendar.Date) < 0)
                {
                    throw new SimulationValidationException("Court decision predates the current calendar.");
                }
                world.Courts.ValidatePending(pending, court);
            }
            else if (pending.Payload is ImperialCommandPayload imperial)
            {
                if (pending.IssuedDate.CompareTo(snapshot.Calendar.Date) < 0)
                {
                    throw new SimulationValidationException("Imperial action predates the current calendar.");
                }
                world.Imperial.ValidatePending(pending, imperial);
            }
            else if (pending.Payload is DiplomaticCommandPayload diplomatic)
            {
                world.Diplomacy.ValidatePending(pending, diplomatic, snapshot.Calendar.Date);
            }
            else if (pending.Payload is EspionageCommandPayload spy)
            {
                world.Espionage.ValidatePending(pending, spy, snapshot.Calendar.Date);
            }
            else if (pending.Payload is CrisisCommandPayload crisis)
            {
                world.Crises.ValidatePending(pending, crisis, snapshot.Calendar.Date);
            }
            else if (pending.Payload is WarCommandPayload war)
            {
                world.Wars.ValidatePending(pending, war, snapshot.Calendar.Date);
            }
            else if (pending.Payload is PopulationCommandPayload population)
            {
                world.Population.ValidatePending(pending, population);
            }
            else if (pending.Payload is EconomicPolicyCommandPayload policy)
            {
                world.Economy.ValidatePending(pending, policy);
            }
            else if (pending.Payload is AdministrationCommandPayload administration)
            {
                world.Administration.ValidatePending(pending, administration);
            }
            else if (pending.Payload is ConstructionCommandPayload construction)
            {
                world.Construction.ValidatePending(pending, construction);
            }
            else if (pending.Payload is StudyCommandPayload study)
            {
                world.Progression.ValidatePending(pending, study);
            }
            else if (pending.Payload is LevyCommandPayload levy)
            {
                world.Levies.ValidatePending(pending, levy);
            }
            else if (pending.Payload is TrainingCommandPayload training)
            {
                world.Training.ValidatePending(pending, training);
            }
            else if (pending.Payload is MovementOrderPayload move && world.Training.TracksArmy(move.ArmyId)
                && (pending.Phase != ResolutionPhase.Commands || move.Departure != pending.IssuedDate
                    || move.PlannedRouteIds is not { Count: > 0 }))
            {
                throw new SimulationValidationException("Invalid pending movement for a tracked army.");
            }
            else if (pending.Payload is RetreatOrderPayload retreat && world.Training.TracksArmy(retreat.ArmyId)
                && pending.Phase != ResolutionPhase.Commands)
            {
                throw new SimulationValidationException("Invalid pending retreat for a tracked army.");
            }
            else if (pending.Payload is ArmyOrganizationCommandPayload assignment)
            {
                world.Armies.ValidatePending(pending, assignment);
            }
        }

        world.Economy.ValidateLastEvent(snapshot);
        world.Progression.ValidateCursor(snapshot);
        world.Armies.ValidateCursor(snapshot);
        world.pendingCommands.AddRange(snapshot.PendingCommands.OrderBy(command => command, CommandComparer.Instance)
            .Select(CampaignSimulation.FreezeSeatOrder));
        return world;
    }

    public bool TryGetEntity(EntityId id, [NotNullWhen(true)] out SyntheticEntitySnapshot? entity)
    {
        if (entities.TryGetValue(id, out SyntheticEntitySnapshot? stored))
        {
            entity = CloneEntity(stored);
            return true;
        }

        entity = null;
        return false;
    }

    public EntityId GetCharacterSuccessionResolutionStateId(
        EntityId subjectCharacterId,
        SuccessionResolutionRule rule,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId? householdId = null,
        EntityId? replacementHeadCharacterId = null,
        EntityId? regentCharacterId = null)
    {
        SuccessionResolutionDecision decision =
            CharacterSuccessions.PlanResolutionDecision(
                subjectCharacterId,
                rule,
                CharacterMarriages,
                CharacterGuardianships,
                regentCharacterId,
                resolutionDate,
                authoritativeTurnIndex);
        EntityId? selectedId = decision.SelectedCandidate?.CandidateCharacterId;
        CharacterWealthAccountState? sourceAccount =
            CharacterResources.TryGetAccount(
                subjectCharacterId,
                out CharacterWealthAccountState? storedSourceAccount)
                    ? storedSourceAccount
                    : null;
        CharacterWealthAccountState? selectedAccount =
            selectedId is EntityId recipientId
            && CharacterResources.TryGetAccount(
                recipientId,
                out CharacterWealthAccountState? storedSelectedAccount)
                    ? storedSelectedAccount
                    : null;
        CharacterWealthHistoryAggregate? sourceHistory =
            CharacterResources.TryGetHistory(
                subjectCharacterId,
                out CharacterWealthHistoryAggregate? storedSourceHistory)
                    ? storedSourceHistory
                    : null;
        CharacterWealthHistoryAggregate? selectedHistory =
            selectedId is EntityId selectedCharacterId
            && CharacterResources.TryGetHistory(
                selectedCharacterId,
                out CharacterWealthHistoryAggregate? storedSelectedHistory)
                    ? storedSelectedHistory
                    : null;
        AuthoritativeCharacterProfile? regent =
            regentCharacterId is EntityId regentId
            && Characters.TryGetCharacterProfile(
                regentId,
                out AuthoritativeCharacterProfile? storedRegent)
                    ? storedRegent
                    : null;
        IReadOnlyList<WealthLedgerEntry> selectedLedger =
            selectedId is EntityId selectedLedgerId
                ? CharacterResources.GetLedgerEntries(selectedLedgerId)
                : Array.Empty<WealthLedgerEntry>();
        IReadOnlyList<CharacterEstateHoldingState> selectedEstates =
            selectedId is EntityId selectedEstateId
                ? CharacterEstateHoldings.GetHoldingsOwnedBy(selectedEstateId)
                : Array.Empty<CharacterEstateHoldingState>();
        CharacterSuccessionDeathStateEvidence deathEvidence =
            PlanCharacterSuccessionDeathStateEvidence(
                subjectCharacterId,
                rule,
                resolutionDate,
                authoritativeTurnIndex,
                householdId,
                replacementHeadCharacterId,
                regentCharacterId);
        JsonSerializerOptions options = SimulationJson.CreateOptions();
        return CharacterSuccessionIds.DeriveResolutionStateId(
            StableId.FormatDate(resolutionDate),
            authoritativeTurnIndex.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            subjectCharacterId.Value,
            householdId?.Value ?? string.Empty,
            replacementHeadCharacterId?.Value ?? string.Empty,
            regentCharacterId?.Value ?? string.Empty,
            JsonSerializer.Serialize(decision, options),
            JsonSerializer.Serialize(CharacterSuccessions.CampaignContinuity, options),
            JsonSerializer.Serialize(sourceAccount, options),
            JsonSerializer.Serialize(selectedAccount, options),
            JsonSerializer.Serialize(
                CharacterResources.GetLedgerEntries(subjectCharacterId),
                options),
            JsonSerializer.Serialize(selectedLedger, options),
            JsonSerializer.Serialize(sourceHistory, options),
            JsonSerializer.Serialize(selectedHistory, options),
            JsonSerializer.Serialize(
                CharacterEstateHoldings.GetHoldingsOwnedBy(subjectCharacterId),
                options),
            JsonSerializer.Serialize(selectedEstates, options),
            JsonSerializer.Serialize(regent, options),
            JsonSerializer.Serialize(deathEvidence, options));
    }

    private CharacterSuccessionDeathStateEvidence
        PlanCharacterSuccessionDeathStateEvidence(
            EntityId subjectCharacterId,
            SuccessionResolutionRule rule,
            CampaignDate resolutionDate,
            long authoritativeTurnIndex,
            EntityId? householdId,
            EntityId? replacementHeadCharacterId,
            EntityId? regentCharacterId)
    {
        if (!Characters.TryGetCharacterProfile(
                subjectCharacterId,
                out AuthoritativeCharacterProfile? subject))
        {
            throw new SimulationValidationException(
                $"Succession-resolution subject '{subjectCharacterId}' does not exist.");
        }

        EntityId probeCommandId =
            CharacterSuccessionIds.DeriveResolutionStateId(
                "death-consequence-probe.v1",
                StableId.FormatDate(resolutionDate),
                authoritativeTurnIndex.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
                subjectCharacterId.Value,
                householdId?.Value ?? string.Empty,
                replacementHeadCharacterId?.Value ?? string.Empty);
        EntityId probeEventId = CharacterConditionIds.DeriveActionEventId(
            resolutionDate,
            probeCommandId);
        ResolveCharacterSuccessionDeathAction probeAction = new(
            subjectCharacterId,
            subject.Condition,
            rule,
            probeCommandId,
            householdId,
            replacementHeadCharacterId,
            regentCharacterId);
        ValidateSuccessionHouseholdAction(probeAction);
        CharacterDeathMutationPlan character =
            Characters.PrepareSuccessionDeathAction(
                probeAction,
                resolutionDate,
                authoritativeTurnIndex,
                probeCommandId,
                probeEventId);
        CharacterMarriageLifecycleUpdatePlan marriage =
            CharacterMarriages.PrepareLifecycleChange(
                character.CharacterPlan.Candidate,
                subjectCharacterId,
                CharacterMarriageLifecycleReason.CharacterDied,
                resolutionDate,
                authoritativeTurnIndex,
                probeCommandId);
        CharacterGuardianshipDeathPlan guardianship =
            CharacterGuardianships.PrepareCharacterDeath(
                subjectCharacterId,
                character.CharacterPlan.Candidate,
                resolutionDate,
                authoritativeTurnIndex,
                probeCommandId,
                probeEventId);
        CharacterPregnancyDeathPlan pregnancy =
            CharacterPregnancies.PrepareCharacterDeath(
                subjectCharacterId,
                character.CharacterPlan.Candidate,
                marriage.MarriagePlan.Candidate,
                resolutionDate,
                authoritativeTurnIndex,
                probeCommandId,
                probeEventId);
        CharacterCareerDeathPlan career = Careers.PrepareCharacterDeath(
            subjectCharacterId,
            character.CharacterPlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            probeCommandId,
            probeEventId);
        return new(
            character.Change,
            character.ReleasedCustodyChanges,
            character.HouseholdHeadChange,
            marriage.Changes,
            guardianship.EndedGuardianships,
            pregnancy.RemovedPregnancies,
            career.Changes);
    }

    public WorldSnapshot CaptureSnapshot() => new(
        ContractVersions.WorldSnapshot,
        Calendar,
        RootSeed,
        Random.Capture(),
        entities.Values.Select(CloneEntity).ToArray(),
        pendingCommands.OrderBy(command => command, CommandComparer.Instance).ToArray(),
        CurrentSystemVersions.ToArray(),
        lastEventDate,
        lastEventPhase,
        lastEventPriority,
        lastEventId)
    {
        Geography = Geography.CaptureSnapshot(),
        Characters = Characters.CaptureSnapshot(),
        Relationships = Relationships.CaptureSnapshot(),
        Careers = Careers.CaptureSnapshot(),
        CharacterResources = CharacterResources.CaptureSnapshot(),
        CharacterEstateHoldings = CharacterEstateHoldings.CaptureSnapshot(),
        CharacterMarriages = CharacterMarriages.CaptureSnapshot(),
        CharacterGuardianships = CharacterGuardianships.CaptureSnapshot(),
        CharacterPregnancies = CharacterPregnancies.CaptureSnapshot(),
        CharacterSuccessions = CharacterSuccessions.CaptureSnapshot(),
        Politics = Politics.CaptureSnapshot(),
        SubfactionGovernance = SubfactionGovernance.CaptureSnapshot(),
        Courts = Courts.CaptureSnapshot(),
        Imperial = Imperial.CaptureSnapshot(),
        Diplomacy = Diplomacy.CaptureSnapshot(),
        Espionage = Espionage.CaptureSnapshot(),
        Crises = Crises.CaptureSnapshot(),
        Wars = Wars.CaptureSnapshot(),
        Population = Population.CaptureSnapshot(),
        Economy = Economy.CaptureSnapshot(),
        Administration = Administration.CaptureSnapshot(),
        Construction = Construction.CaptureSnapshot(),
        Progression = Progression.CaptureSnapshot(),
        Levies = Levies.CaptureSnapshot(),
        Armies = Armies.CaptureSnapshot(),
        Recruitment = Recruitment.CaptureSnapshot(),
        Training = Training.CaptureSnapshot(),
    };

    internal void Enqueue(CampaignCommand command)
    {
        if (pendingCommands.Any(existing => existing.CommandId == command.CommandId))
        {
            throw new SimulationValidationException($"Duplicate command ID '{command.CommandId}'.");
        }

        pendingCommands.Add(command);
    }

    internal bool ContainsCommand(EntityId commandId) =>
        pendingCommands.Any(command => command.CommandId == commandId);

    internal IReadOnlyList<CampaignCommand> DequeueCommandsFor(CampaignDate date, ResolutionPhase phase)
    {
        CampaignCommand[] due = pendingCommands
            .Where(command => command.IssuedDate == date && command.Phase == phase)
            .OrderBy(command => command, CommandComparer.Instance)
            .ToArray();
        foreach (CampaignCommand command in due)
        {
            pendingCommands.Remove(command);
        }

        return due;
    }

    internal void Apply(CampaignEvent campaignEvent)
    {
        ValidateEventOrder(campaignEvent);
        Population.ValidateSeatEvent(campaignEvent);
        if (Training.TracksMovement(campaignEvent.Payload)
            && campaignEvent.Phase is not (ResolutionPhase.Commands or ResolutionPhase.Systems))
            throw new SimulationValidationException("A training station requires an authoritative movement.");
        switch (campaignEvent.Payload)
        {
            case ResourcesAdjustedEventPayload adjustment:
                ApplyAdjustment(adjustment);
                break;
            case SimulationTierChangedEventPayload transition:
                ApplyTransition(transition);
                break;
            case CommandCancelledEventPayload:
                break;
            case MovementEventPayload
                or InterceptionEventPayload
                or SupplyProducedEventPayload
                or ArmySupplyConsumedEventPayload:
                Geography.Apply(campaignEvent.Payload, campaignEvent.ResolutionDate);
                break;
            case ControlChangedEventPayload control:
                Wars.CheckControl(campaignEvent, control);
                Crises.TrackSeat(campaignEvent, control);
                Wars.RecordControl(campaignEvent, control);
                Geography.Apply(control, campaignEvent.ResolutionDate);
                break;
            case SupplyTransferredEventPayload supply:
                if (Espionage.IsDepotDisrupted(supply.SourceStopId, campaignEvent.ResolutionDate))
                {
                    throw new SimulationValidationException("A disrupted depot cannot dispatch supplies.");
                }
                Geography.Apply(supply, campaignEvent.ResolutionDate);
                break;
            case ArmyReorganizedEventPayload assignment:
                Armies.Apply(campaignEvent, assignment);
                break;
            case TrainingDecidedEventPayload training:
                Training.Apply(campaignEvent, training);
                break;
            case LevyDecidedEventPayload levy:
                Levies.Apply(campaignEvent, levy);
                break;
            case ResearchAdvancedEventPayload research:
                Progression.Apply(campaignEvent, research);
                break;
            case ConstructionDecidedEventPayload construction:
                Construction.Apply(campaignEvent, construction);
                break;
            case AdministrationDecidedEventPayload administration:
                Administration.Apply(campaignEvent, administration);
                break;
            case EconomicPolicySetEventPayload policy:
                Economy.ApplyPolicy(campaignEvent, policy);
                break;
            case EconomyClosedEventPayload closing:
                Economy.ApplyClose(campaignEvent, closing);
                break;
            case PopulationMovedEventPayload movement:
                Population.Apply(campaignEvent, movement);
                break;
            case WarResolvedEventPayload war:
                Wars.Apply(campaignEvent, war);
                break;
            case CrisisResolvedEventPayload crisis:
                Crises.Apply(campaignEvent, crisis, Courts, Imperial);
                Wars.RecordDefection(campaignEvent, crisis);
                break;
            case EspionageResolvedEventPayload spy:
                Espionage.Apply(campaignEvent, spy);
                break;
            case DiplomaticResolvedEventPayload diplomatic:
                Diplomacy.Apply(campaignEvent, diplomatic);
                break;
            case ImperialResolvedEventPayload imperial:
                Imperial.Apply(campaignEvent, imperial);
                break;
            case CourtDecidedEventPayload court:
                Courts.Apply(campaignEvent, court);
                break;
            case SubfactionDecidedEventPayload subfaction:
                Courts.ValidateAllocation(subfaction.Request);
                SubfactionGovernance.Apply(campaignEvent, subfaction);
                break;
            case PoliticalServiceResolvedEventPayload service:
                Politics.Apply(campaignEvent, service);
                break;
            case RelationshipActionResolvedEventPayload:
                Relationships.Apply(campaignEvent, Calendar.TurnIndex);
                break;
            case CharacterActionResolvedEventPayload characterAction:
                ApplyCharacterAction(campaignEvent, characterAction);
                break;
            case CharacterResourceActionResolvedEventPayload resourceAction:
                ApplyCharacterResourceAction(campaignEvent, resourceAction);
                break;
            case CharacterMarriageActionResolvedEventPayload marriageAction:
                ApplyCharacterMarriageAction(campaignEvent, marriageAction);
                break;
            case CharacterConditionActionResolvedEventPayload conditionAction:
                ApplyCharacterConditionAction(campaignEvent, conditionAction);
                Wars.RecordRelease(campaignEvent, conditionAction);
                break;
            case CharacterFamilyActionResolvedEventPayload familyAction:
                ApplyCharacterFamilyAction(campaignEvent, familyAction);
                break;
            case HouseholdDecisionResolvedEventPayload householdDecision:
                ApplyHouseholdDecision(campaignEvent, householdDecision);
                break;
            case CharacterCameOfAgeEventPayload comingOfAge:
                ApplyCharacterCameOfAge(campaignEvent, comingOfAge);
                break;
            case CharacterSuccessionActionResolvedEventPayload successionAction:
                ApplyCharacterSuccessionAction(campaignEvent, successionAction);
                break;
            case CharacterSuccessionClaimActionResolvedEventPayload successionClaimAction:
                ApplyCharacterSuccessionClaimAction(campaignEvent, successionClaimAction);
                break;
            case CharacterSuccessionSupportActionResolvedEventPayload successionSupportAction:
                ApplyCharacterSuccessionSupportAction(campaignEvent, successionSupportAction);
                break;
            default:
                throw new SimulationValidationException($"Unregistered event payload '{campaignEvent.Payload.GetType().Name}'.");
        }

        Population.RecordExternalChanges(campaignEvent);
        Administration.RecordExternal(campaignEvent);
        Construction.RecordAvailability(campaignEvent);
        Progression.RecordAvailability(campaignEvent);
        Levies.RecordAvailability(campaignEvent);
        Training.ObserveMovement(campaignEvent);
        Armies.RecordAvailability(campaignEvent);
        lastEventDate = campaignEvent.ResolutionDate;
        lastEventPhase = campaignEvent.Phase;
        lastEventPriority = campaignEvent.Priority;
        lastEventId = campaignEvent.EventId;
    }

    internal void AdvanceCalendar()
    {
        Calendar = Calendar.NextTurn();
        Characters.UpdateCampaignDate(Calendar.Date);
        Careers.UpdateCampaignCalendar(Calendar);
        CharacterResources.UpdateCampaignCalendar(Calendar);
        CharacterMarriages.UpdateCampaignCalendar(Calendar);
        CharacterGuardianships.UpdateCampaignCalendar(Calendar);
        CharacterPregnancies.UpdateCampaignCalendar(Calendar);
        CharacterSuccessions.UpdateCampaignCalendar(Calendar);
    }

    internal IReadOnlyList<CampaignEvent> PlanGeographicEvents(CampaignDate date) =>
        Geography.PlanDailyEvents(date, Calendar.TurnIndex);

    internal IReadOnlyList<CampaignCommand> PlanCharacterComingOfAgeCommands(
        CampaignDate date) => CharacterComingOfAgePlanner.PlanCommands(
            date,
            Characters,
            CharacterGuardianships);

    internal CharacterComingOfAgeResolutionPlan PrepareCharacterComingOfAge(
        EntityId actingActorId,
        CharacterComingOfAgeCommandPayload payload,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId) => CharacterComingOfAgePlanner.PrepareResolution(
            actingActorId,
            payload,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId,
            Characters,
            CharacterGuardianships);

    internal CharacterConditionAggregatePlan PrepareCharacterConditionAction(
        EntityId actingActorId,
        CharacterConditionActionCommandPayload payload,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        if (actingActorId != CharacterConditionSystem.AuthoritativeActorId
            || payload?.Action is null
            || eventId != CharacterConditionIds.DeriveActionEventId(
                resolutionDate,
                commandId))
        {
            throw new SimulationValidationException(
                "Character-condition actions require the reserved authoritative simulation actor and exact event identity.");
        }

        if (payload.Action is ResolveCharacterDeathAction legacyDeath
                && IsActiveControlledCharacter(legacyDeath.CharacterId)
            || payload.Action is ResolveHouseholdHeadDeathAction legacyHeadDeath
                && IsActiveControlledCharacter(legacyHeadDeath.CharacterId))
        {
            throw new SimulationValidationException(
                "The active controlled character must die through succession resolution.");
        }

        if (payload.Action is ResolveCharacterDeathAction death)
        {
            return PrepareCharacterDeathAction(
                actingActorId,
                death,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        }

        if (payload.Action is ResolveHouseholdHeadDeathAction householdHeadDeath)
        {
            return PrepareHouseholdHeadDeathAction(
                actingActorId,
                householdHeadDeath,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        }

        if (payload.Action is ResolveCharacterSuccessionDeathAction successionDeath)
        {
            return PrepareCharacterSuccessionDeathAction(
                actingActorId,
                successionDeath,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        }

        CharacterConditionMutationPlan character = Characters.PrepareConditionAction(
            payload.Action,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterMarriageLifecycleUpdatePlan marriage = CharacterMarriages.PrepareLifecycleChange(
            character.CharacterPlan.Candidate,
            character.Change.CharacterId,
            CharacterMarriageLifecycleReason.ConditionChanged,
            resolutionDate,
            authoritativeTurnIndex,
            commandId);
        RelationshipMemoryConsequenceSpecification? consequence = null;
        RelationshipWorldUpdatePlan? relationship = null;
        if (payload.Action is EnterCharacterCustodyAction custody)
        {
            consequence = Relationships.PlanHarmfulConsequence(
                eventId,
                CharacterConditionIds.DeriveRelationshipConsequenceId(eventId, 0),
                character.Change.CharacterId,
                custody.CustodianCharacterId,
                new EntityId("memory_meaning:condition/entered_custody"),
                resolutionDate,
                authoritativeTurnIndex);
        }

        CharacterConditionActionResolvedEventPayload resolved = new(
            actingActorId,
            payload.Action,
            new CharacterConditionChangedOutcome(
                character.Change,
                marriage.Changes),
            consequence);
        if (consequence is not null)
        {
            relationship = Relationships.PrepareCharacterConditionConsequence(
                resolved,
                resolutionDate,
                authoritativeTurnIndex,
                eventId);
        }

        return new CharacterConditionAggregatePlan(
            resolved,
            character.CharacterPlan,
            marriage.MarriagePlan,
            relationship,
            null,
            null,
            null);
    }

    private CharacterConditionAggregatePlan PrepareCharacterDeathAction(
        EntityId actingActorId,
        ResolveCharacterDeathAction action,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        ValidateCharacterDeathBlockers(action.CharacterId);
        CharacterDeathMutationPlan character = Characters.PrepareDeathAction(
            action,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterMarriageLifecycleUpdatePlan marriage = CharacterMarriages.PrepareLifecycleChange(
            character.CharacterPlan.Candidate,
            character.Change.CharacterId,
            CharacterMarriageLifecycleReason.CharacterDied,
            resolutionDate,
            authoritativeTurnIndex,
            commandId);
        CharacterGuardianshipDeathPlan guardianship =
            CharacterGuardianships.PrepareCharacterDeath(
                action.CharacterId,
                character.CharacterPlan.Candidate,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        CharacterPregnancyDeathPlan pregnancy = CharacterPregnancies.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            marriage.MarriagePlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterCareerDeathPlan career = Careers.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterDeathChange death = new(
            CharacterConditionContractVersions.Death,
            CharacterConditionIds.DeriveDeathId(eventId, action.CharacterId),
            character.Change,
            character.ReleasedCustodyChanges,
            marriage.Changes,
            guardianship.EndedGuardianships,
            pregnancy.RemovedPregnancies,
            career.Changes,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterConditionActionResolvedEventPayload resolved = new(
            actingActorId,
            action,
            new CharacterDeathResolvedOutcome(death));
        return new CharacterConditionAggregatePlan(
            resolved,
            character.CharacterPlan,
            marriage.MarriagePlan,
            null,
            guardianship.GuardianshipPlan,
            pregnancy.PregnancyPlan,
            career.CareerPlan);
    }

    private CharacterConditionAggregatePlan PrepareHouseholdHeadDeathAction(
        EntityId actingActorId,
        ResolveHouseholdHeadDeathAction action,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        CharacterDeathMutationPlan character = Characters.PrepareHouseholdHeadDeathAction(
            action,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterMarriageLifecycleUpdatePlan marriage = CharacterMarriages.PrepareLifecycleChange(
            character.CharacterPlan.Candidate,
            character.Change.CharacterId,
            CharacterMarriageLifecycleReason.CharacterDied,
            resolutionDate,
            authoritativeTurnIndex,
            commandId);
        CharacterGuardianshipDeathPlan guardianship =
            CharacterGuardianships.PrepareCharacterDeath(
                action.CharacterId,
                character.CharacterPlan.Candidate,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        CharacterPregnancyDeathPlan pregnancy = CharacterPregnancies.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            marriage.MarriagePlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterCareerDeathPlan career = Careers.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterDeathChange death = new(
            CharacterConditionContractVersions.Death,
            CharacterConditionIds.DeriveDeathId(eventId, action.CharacterId),
            character.Change,
            character.ReleasedCustodyChanges,
            marriage.Changes,
            guardianship.EndedGuardianships,
            pregnancy.RemovedPregnancies,
            career.Changes,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        HouseholdHeadChange headChange = character.HouseholdHeadChange
            ?? throw new SimulationValidationException(
                "Household-head death planning did not produce head-change evidence.");
        CharacterConditionActionResolvedEventPayload resolved = new(
            actingActorId,
            action,
            new HouseholdHeadDeathResolvedOutcome(death, headChange));
        return new CharacterConditionAggregatePlan(
            resolved,
            character.CharacterPlan,
            marriage.MarriagePlan,
            null,
            guardianship.GuardianshipPlan,
            pregnancy.PregnancyPlan,
            career.CareerPlan);
    }

    private CharacterConditionAggregatePlan PrepareCharacterSuccessionDeathAction(
        EntityId actingActorId,
        ResolveCharacterSuccessionDeathAction action,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        ValidateSuccessionHouseholdAction(action);
        EntityId currentStateId = GetCharacterSuccessionResolutionStateId(
            action.CharacterId,
            action.Rule,
            resolutionDate,
            authoritativeTurnIndex,
            action.HouseholdId,
            action.ReplacementHeadCharacterId,
            action.RegentCharacterId);
        if (action.ExpectedResolutionStateId != currentStateId)
        {
            throw new SimulationValidationException(
                $"Character-succession death expected state is stale for '{action.CharacterId}'.");
        }

        SuccessionResolutionDecision decision =
            CharacterSuccessions.PlanResolutionDecision(
                action.CharacterId,
                action.Rule,
                CharacterMarriages,
                CharacterGuardianships,
                action.RegentCharacterId,
                resolutionDate,
                authoritativeTurnIndex);
        CharacterDeathMutationPlan character = Characters.PrepareSuccessionDeathAction(
            action,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterMarriageLifecycleUpdatePlan marriage = CharacterMarriages.PrepareLifecycleChange(
            character.CharacterPlan.Candidate,
            character.Change.CharacterId,
            CharacterMarriageLifecycleReason.CharacterDied,
            resolutionDate,
            authoritativeTurnIndex,
            commandId);
        CharacterGuardianshipDeathPlan guardianship =
            CharacterGuardianships.PrepareCharacterDeath(
                action.CharacterId,
                character.CharacterPlan.Candidate,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        CharacterPregnancyDeathPlan pregnancy = CharacterPregnancies.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            marriage.MarriagePlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterCareerDeathPlan career = Careers.PrepareCharacterDeath(
            action.CharacterId,
            character.CharacterPlan.Candidate,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterDeathChange death = new(
            CharacterConditionContractVersions.Death,
            CharacterConditionIds.DeriveDeathId(eventId, action.CharacterId),
            character.Change,
            character.ReleasedCustodyChanges,
            marriage.Changes,
            guardianship.EndedGuardianships,
            pregnancy.RemovedPregnancies,
            career.Changes,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);

        CharacterResourceInheritancePlan? resource = null;
        CharacterEstateInheritancePlan? estate = null;
        if (decision.SelectedCandidate is SuccessionResolutionCandidate selected)
        {
            resource = CharacterResources.PrepareInheritance(
                action.CharacterId,
                selected.CandidateCharacterId,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                CharacterResourceIds.DeriveActionEventId(
                    resolutionDate,
                    commandId));
            estate = CharacterEstateHoldings.PrepareInheritance(
                action.CharacterId,
                selected.CandidateCharacterId,
                resolutionDate);
        }

        SuccessionInheritanceChange inheritance = new(
            CharacterSuccessionContractVersions.Inheritance,
            resource?.WealthTransfer,
            estate?.Transfers ?? []);
        CharacterSuccessionResolutionPlan succession =
            CharacterSuccessions.PrepareResolution(
                decision,
                death.DeathId,
                inheritance,
                resolutionDate,
                authoritativeTurnIndex,
                commandId,
                eventId);
        CharacterConditionActionResolvedEventPayload resolved = new(
            actingActorId,
            action,
            new CharacterSuccessionDeathResolvedOutcome(
                death,
                character.HouseholdHeadChange,
                succession.Resolution));
        return new CharacterConditionAggregatePlan(
            resolved,
            character.CharacterPlan,
            marriage.MarriagePlan,
            null,
            guardianship.GuardianshipPlan,
            pregnancy.PregnancyPlan,
            career.CareerPlan,
            resource?.ResourcePlan,
            estate?.EstatePlan,
            succession.SuccessionPlan);
    }

    private bool IsActiveControlledCharacter(EntityId characterId) =>
        CharacterSuccessions.CampaignContinuity is
        {
            Status: PlayerCampaignContinuityStatus.Active,
            ControlledCharacterId: EntityId controlledCharacterId,
        }
        && controlledCharacterId == characterId;

    private void ValidateSuccessionHouseholdAction(
        ResolveCharacterSuccessionDeathAction action)
    {
        AuthoritativeHouseholdView? currentHeadHousehold = Characters.Households
            .SingleOrDefault(item => item.HeadCharacterId == action.CharacterId);
        bool suppliesHousehold = action.HouseholdId is not null
            || action.ReplacementHeadCharacterId is not null;
        if (currentHeadHousehold is null)
        {
            if (suppliesHousehold)
            {
                throw new SimulationValidationException(
                    "Non-head succession death cannot include household-head replacement data.");
            }

            return;
        }

        if (action.HouseholdId != currentHeadHousehold.HouseholdId
            || action.ReplacementHeadCharacterId is null)
        {
            throw new SimulationValidationException(
                "Household-head succession death requires the exact current household and an explicit same-household replacement.");
        }
    }

    private void ValidateCharacterDeathBlockers(EntityId characterId)
    {
        if (!characterId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-death target ID is invalid.");
        }

        if (Characters.Households.Any(item => item.HeadCharacterId == characterId))
        {
            throw new SimulationValidationException(
                $"Character-death target '{characterId}' is a household head and requires later succession policy.");
        }

    }

    internal CharacterFamilyAggregatePlan PrepareCharacterFamilyAction(
        EntityId actingActorId,
        CharacterFamilyActionCommandPayload payload,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        if (actingActorId != CharacterFamilySystem.AuthoritativeActorId
            || payload?.Action is null
            || eventId != CharacterFamilyIds.DeriveActionEventId(
                resolutionDate,
                commandId))
        {
            throw new SimulationValidationException(
                "Character-family actions require the reserved authoritative simulation actor and exact event identity.");
        }

        switch (payload.Action)
        {
            case EstablishLegalAdoptiveParentAction:
                {
                    CharacterFamilyMutationPlan character = Characters.PrepareFamilyAction(
                        payload.Action,
                        resolutionDate,
                        authoritativeTurnIndex,
                        commandId,
                        eventId);

                    // Every retained marriage record is revalidated against the candidate parent graph.
                    // Adoption is atomic: it is rejected rather than silently rewriting marriage history.
                    CampaignCalendar candidateCalendar = new(
                        resolutionDate.CompareTo(Calendar.Date) > 0 ? resolutionDate : Calendar.Date,
                        Math.Max(Calendar.TurnIndex, authoritativeTurnIndex));
                    _ = new CharacterMarriageWorldState(
                        CharacterMarriages.CaptureSnapshot(),
                        character.CharacterPlan.Candidate,
                        candidateCalendar);

                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new LegalAdoptiveParentEstablishedOutcome(character.Change));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        character.CharacterPlan,
                        null,
                        null);
                }
            case EstablishPrimaryGuardianshipAction guardianshipAction:
                {
                    CharacterGuardianshipEstablishmentPlan guardianship =
                        CharacterGuardianships.PrepareEstablishment(
                            guardianshipAction,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new PrimaryGuardianshipEstablishedOutcome(
                            guardianship.Guardianship));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        null,
                        guardianship.GuardianshipPlan,
                        null);
                }
            case EndPrimaryGuardianshipAction terminationAction:
                {
                    CharacterGuardianshipTerminationPlan termination =
                        CharacterGuardianships.PrepareTermination(
                            terminationAction,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new PrimaryGuardianshipEndedOutcome(
                            termination.EndedGuardianship));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        null,
                        termination.GuardianshipPlan,
                        null);
                }
            case ReplacePrimaryGuardianshipAction replacementAction:
                {
                    CharacterGuardianshipReplacementPlan replacement =
                        CharacterGuardianships.PrepareReplacement(
                            replacementAction,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new PrimaryGuardianshipReplacedOutcome(
                            replacement.EndedGuardianship,
                            replacement.ReplacementGuardianship));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        null,
                        replacement.GuardianshipPlan,
                        null);
                }
            case RegisterActivePregnancyAction pregnancyAction:
                {
                    CharacterPregnancyRegistrationPlan registration =
                        CharacterPregnancies.PrepareRegistration(
                            actingActorId,
                            pregnancyAction,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new ActivePregnancyRegisteredOutcome(
                            registration.Pregnancy));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        null,
                        null,
                        registration.PregnancyPlan);
                }
            case ResolvePregnancyBirthAction birthAction:
                {
                    CharacterPregnancyBirthResolutionPlan pregnancy =
                        CharacterPregnancies.PrepareBirthResolution(
                            birthAction.ExpectedPregnancyId,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterBirthMutationPlan character =
                        Characters.PreparePregnancyBirth(
                            pregnancy.ResolvedPregnancy,
                            birthAction.Newborn,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new PregnancyBirthResolvedOutcome(character.Birth));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        character.CharacterPlan,
                        null,
                        pregnancy.PregnancyPlan);
                }
            case CompletePrimaryGuardianEducationAction educationAction:
                {
                    if (!CharacterGuardianships.TryGetActivePrimaryGuardianshipForWard(
                            educationAction.WardCharacterId,
                            out CharacterGuardianshipState? guardianship)
                        || guardianship.GuardianshipId
                            != educationAction.ExpectedPrimaryGuardianshipId)
                    {
                        throw new SimulationValidationException(
                            $"Character education requires exact active primary guardianship '{educationAction.ExpectedPrimaryGuardianshipId}' for ward '{educationAction.WardCharacterId}'.");
                    }

                    CharacterEducationMutationPlan education =
                        Characters.PreparePrimaryGuardianEducation(
                            educationAction,
                            guardianship,
                            resolutionDate,
                            authoritativeTurnIndex,
                            commandId,
                            eventId);
                    CharacterFamilyActionResolvedEventPayload resolved = new(
                        actingActorId,
                        payload.Action,
                        new PrimaryGuardianEducationCompletedOutcome(
                            education.Attainment));
                    return new CharacterFamilyAggregatePlan(
                        resolved,
                        education.CharacterPlan,
                        null,
                        null);
                }
            default:
                throw new SimulationValidationException(
                    $"Unsupported character-family action '{payload.Action.GetType().Name}'.");
        }
    }

    internal CharacterDeathPreviewAggregatePlan PrepareCharacterDeathPreview(
        EntityId characterId,
        CharacterConditionState expectedCurrent,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        if (eventId != CharacterConditionIds.DeriveActionEventId(
                resolutionDate,
                commandId))
        {
            throw new SimulationValidationException(
                "Character-death preview requires the exact reserved condition event identity.");
        }

        CharacterConditionMutationPlan character = Characters.PrepareDeathPreview(
            characterId,
            expectedCurrent,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        CharacterMarriageLifecycleUpdatePlan marriage = CharacterMarriages.PrepareLifecycleChange(
            character.CharacterPlan.Candidate,
            characterId,
            CharacterMarriageLifecycleReason.CharacterDied,
            resolutionDate,
            authoritativeTurnIndex,
            commandId);
        return new CharacterDeathPreviewAggregatePlan(
            character.Change,
            marriage.Changes,
            character.CharacterPlan,
            marriage.MarriagePlan);
    }

    internal HouseholdDecisionAggregatePlan PrepareHouseholdDecision(
        EntityId actingCharacterId,
        HouseholdDecisionCommandPayload payload,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        if (payload?.Action is null
            || eventId != HouseholdDecisionIds.DeriveActionEventId(
                resolutionDate,
                commandId))
        {
            throw new SimulationValidationException(
                "Household decision requires a registered action and exact event identity.");
        }

        HouseholdDecisionMutationPlan character = Characters.PrepareHouseholdDecision(
            actingCharacterId,
            payload.Action,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        EntityId meaningId = character.Transition.Kind switch
        {
            HouseholdDecisionKind.Expulsion =>
                new EntityId("memory_meaning:household/expulsion"),
            HouseholdDecisionKind.CaptiveIncorporation =>
                new EntityId("memory_meaning:household/captive_incorporation"),
            _ => throw new SimulationValidationException(
                "Household decision produced an unregistered transition kind."),
        };
        RelationshipMemoryConsequenceSpecification consequence =
            Relationships.PlanHarmfulConsequence(
                eventId,
                HouseholdDecisionIds.DeriveRelationshipConsequenceId(eventId, 0),
                character.Transition.MemberCharacterId,
                actingCharacterId,
                meaningId,
                resolutionDate,
                authoritativeTurnIndex);
        HouseholdDecisionResolvedEventPayload resolved = new(
            actingCharacterId,
            payload.Action,
            new HouseholdMembershipChangedOutcome(character.Transition),
            consequence);
        RelationshipWorldUpdatePlan relationship =
            Relationships.PrepareHouseholdDecisionConsequence(
                resolved,
                resolutionDate,
                authoritativeTurnIndex,
                eventId);
        return new HouseholdDecisionAggregatePlan(
            resolved,
            character.CharacterPlan,
            relationship);
    }

    internal CharacterMarriageAggregatePlan PrepareCharacterMarriageAction(
        EntityId actingCharacterId,
        CharacterMarriageActionCommandPayload payload,
        CampaignDate resolutionDate,
        long authoritativeTurnIndex,
        EntityId commandId,
        EntityId eventId)
    {
        if (payload?.Action is null
            || eventId != CharacterMarriageIds.DeriveActionEventId(
                resolutionDate,
                commandId))
        {
            throw new SimulationValidationException(
                "Character-marriage action requires a registered action and exact event identity.");
        }

        CharacterMarriageActionResolvedEventPayload resolved = CharacterMarriages.PlanAction(
            actingCharacterId,
            payload,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        RelationshipWorldUpdatePlan? relationship = null;
        if (payload.Action is ImposeCoercedUnionAction coercive)
        {
            RelationshipMemoryConsequenceSpecification consequence =
                Relationships.PlanHarmfulConsequence(
                    eventId,
                    CharacterMarriageIds.DeriveRelationshipConsequenceId(eventId, 0),
                    coercive.RecipientCharacterId,
                    actingCharacterId,
                    new EntityId("memory_meaning:marriage/coerced_union"),
                    resolutionDate,
                    authoritativeTurnIndex);
            resolved = resolved with { RelationshipMemoryConsequence = consequence };
            relationship = Relationships.PrepareCharacterMarriageConsequence(
                resolved,
                resolutionDate,
                authoritativeTurnIndex,
                eventId);
        }

        CharacterMarriageWorldUpdatePlan marriage = CharacterMarriages.PrepareOutcome(
            resolved,
            resolutionDate,
            authoritativeTurnIndex,
            commandId,
            eventId);
        return new CharacterMarriageAggregatePlan(resolved, marriage, relationship);
    }

    private void ApplyAdjustment(ResourcesAdjustedEventPayload adjustment)
    {
        if (!entities.TryGetValue(adjustment.Target, out SyntheticEntitySnapshot? entity) || entity is null)
        {
            throw new SimulationValidationException($"Target entity '{adjustment.Target}' does not exist.");
        }

        SyntheticEntitySnapshot updated = entity with
        {
            People = checked(entity.People + adjustment.PeopleDelta),
            Food = checked(entity.Food + adjustment.FoodDelta),
            Gold = checked(entity.Gold + adjustment.GoldDelta),
        };
        entities[entity.Id] = ValidateEntity(updated);
    }

    private void ApplyTransition(SimulationTierChangedEventPayload transition)
    {
        if (!entities.TryGetValue(transition.Target, out SyntheticEntitySnapshot? entity) || entity is null)
        {
            throw new SimulationValidationException($"Tier target '{transition.Target}' does not exist.");
        }

        ConservationLedger actualBefore = ConservationLedger.From(entity);
        if (actualBefore != transition.Before || transition.Before != transition.After)
        {
            throw new SimulationValidationException($"Tier transition for '{transition.Target}' violates conservation.");
        }

        entities[entity.Id] = entity with { Tier = transition.Tier };
    }

    private void ApplyCharacterAction(
        CampaignEvent campaignEvent,
        CharacterActionResolvedEventPayload payload)
    {
        if (campaignEvent.CausalId is not EntityId commandId || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character action event requires a valid causal command ID.");
        }

        EntityId expectedEventId = CareerIds.DeriveCharacterActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterActionAffectedIds(payload, campaignEvent.EventId)))
        {
            throw new SimulationValidationException(
                "Character action event identity or affected IDs do not match its exact deterministic consequences.");
        }

        CharacterCareerWorldUpdatePlan careerPlan = Careers.PrepareOutcome(
            payload,
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        RelationshipWorldUpdatePlan relationshipPlan = Relationships.PrepareCharacterActionConsequences(
            payload,
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            campaignEvent.EventId);
        Careers.ApplyPrepared(careerPlan);
        Relationships.ApplyPrepared(relationshipPlan);
    }

    private void ApplyCharacterResourceAction(
        CampaignEvent campaignEvent,
        CharacterResourceActionResolvedEventPayload payload)
    {
        if (campaignEvent.CausalId is not EntityId commandId || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-resource action event requires a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterResourceIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterResourceActionAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Character-resource action event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterResourceWorldUpdatePlan resourcePlan = CharacterResources.PrepareOutcome(
            payload,
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        CharacterResources.ApplyPrepared(resourcePlan);
    }

    private void ApplyCharacterSuccessionAction(
        CampaignEvent campaignEvent,
        CharacterSuccessionActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-succession action events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterSuccessionIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterSuccessionActionAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Character-succession action event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterSuccessionWorldUpdatePlan successionPlan =
            CharacterSuccessions.PrepareOutcome(
                payload,
                campaignEvent.ResolutionDate,
                Calendar.TurnIndex,
                commandId,
                campaignEvent.EventId);
        CharacterSuccessions.ApplyPrepared(successionPlan);
    }

    private void ApplyCharacterSuccessionClaimAction(
        CampaignEvent campaignEvent,
        CharacterSuccessionClaimActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-succession claim events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterSuccessionIds.DeriveClaimActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterSuccessionClaimActionAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Character-succession claim event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterSuccessionWorldUpdatePlan successionPlan =
            CharacterSuccessions.PrepareClaimOutcome(
                payload,
                campaignEvent.ResolutionDate,
                Calendar.TurnIndex,
                commandId,
                campaignEvent.EventId);
        CharacterSuccessions.ApplyPrepared(successionPlan);
    }

    private void ApplyCharacterSuccessionSupportAction(
        CampaignEvent campaignEvent,
        CharacterSuccessionSupportActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-succession support events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId =
            CharacterSuccessionIds.DeriveSupportActionEventId(
                campaignEvent.ResolutionDate,
                commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterSuccessionSupportActionAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Character-succession support event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterSuccessionWorldUpdatePlan successionPlan =
            CharacterSuccessions.PrepareSupportOutcome(
                payload,
                campaignEvent.ResolutionDate,
                Calendar.TurnIndex,
                commandId,
                campaignEvent.EventId);
        CharacterSuccessions.ApplyPrepared(successionPlan);
    }

    private void ApplyCharacterMarriageAction(
        CampaignEvent campaignEvent,
        CharacterMarriageActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands)
        {
            throw new SimulationValidationException(
                "Character-marriage action events must resolve in the Commands phase.");
        }

        if (campaignEvent.CausalId is not EntityId commandId || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-marriage action event requires a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterMarriageIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterMarriageActionAffectedIds(payload, campaignEvent.EventId)))
        {
            throw new SimulationValidationException(
                "Character-marriage action event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterMarriageAggregatePlan aggregate = PrepareCharacterMarriageAction(
            payload.ActingCharacterId,
            new CharacterMarriageActionCommandPayload(payload.Action),
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        if (!PayloadsEqual(aggregate.ResolvedPayload, payload))
        {
            throw new SimulationValidationException(
                "Character-marriage action event payload does not match its exact deterministic plan.");
        }

        CharacterMarriages.ApplyPrepared(aggregate.MarriagePlan);
        if (aggregate.RelationshipPlan is not null)
        {
            Relationships.ApplyPrepared(aggregate.RelationshipPlan);
        }
    }

    private void ApplyCharacterConditionAction(
        CampaignEvent campaignEvent,
        CharacterConditionActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-condition action events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterConditionIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterConditionActionAffectedIds(payload, campaignEvent.EventId)))
        {
            throw new SimulationValidationException(
                "Character-condition action event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterConditionAggregatePlan aggregate = PrepareCharacterConditionAction(
            payload.ActingActorId,
            new CharacterConditionActionCommandPayload(payload.Action),
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        if (!PayloadsEqual(aggregate.ResolvedPayload, payload))
        {
            throw new SimulationValidationException(
                "Character-condition action event payload does not match its exact deterministic plan.");
        }

        CommitCharacterCondition(aggregate);
    }

    internal void CommitCharacterCondition(CharacterConditionAggregatePlan aggregate)
    {
        Characters.ApplyPrepared(aggregate.CharacterPlan);
        CharacterMarriages.ApplyPrepared(aggregate.MarriagePlan);
        if (aggregate.GuardianshipPlan is not null)
        {
            CharacterGuardianships.ApplyPrepared(aggregate.GuardianshipPlan);
        }

        if (aggregate.PregnancyPlan is not null)
        {
            CharacterPregnancies.ApplyPrepared(aggregate.PregnancyPlan);
        }

        if (aggregate.CareerPlan is not null)
        {
            Careers.ApplyPrepared(aggregate.CareerPlan);
        }

        if (aggregate.ResourcePlan is not null)
        {
            CharacterResources.ApplyPrepared(aggregate.ResourcePlan);
        }

        if (aggregate.EstatePlan is not null)
        {
            CharacterEstateHoldings.CommitPrepared(aggregate.EstatePlan);
        }

        if (aggregate.SuccessionPlan is not null)
        {
            CharacterSuccessions.ApplyPrepared(aggregate.SuccessionPlan);
        }

        if (aggregate.RelationshipPlan is not null)
        {
            Relationships.ApplyPrepared(aggregate.RelationshipPlan);
        }
    }

    private void ApplyCharacterFamilyAction(
        CampaignEvent campaignEvent,
        CharacterFamilyActionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-family action events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId = CharacterFamilyIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetCharacterFamilyActionAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Character-family action event identity or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterFamilyAggregatePlan aggregate = PrepareCharacterFamilyAction(
            payload.ActingActorId,
            new CharacterFamilyActionCommandPayload(payload.Action),
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        if (!PayloadsEqual(aggregate.ResolvedPayload, payload))
        {
            throw new SimulationValidationException(
                "Character-family action event payload does not match its exact deterministic plan.");
        }

        if (aggregate.CharacterPlan is not null)
        {
            Characters.ApplyPrepared(aggregate.CharacterPlan);
        }

        if (aggregate.GuardianshipPlan is not null)
        {
            CharacterGuardianships.ApplyPrepared(aggregate.GuardianshipPlan);
        }

        if (aggregate.PregnancyPlan is not null)
        {
            CharacterPregnancies.ApplyPrepared(aggregate.PregnancyPlan);
        }
    }

    private void ApplyHouseholdDecision(
        CampaignEvent campaignEvent,
        HouseholdDecisionResolvedEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Commands
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Household decision events require the Commands phase and a valid causal command ID.");
        }

        EntityId expectedEventId = HouseholdDecisionIds.DeriveActionEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                GetHouseholdDecisionAffectedIds(payload, campaignEvent.EventId)))
        {
            throw new SimulationValidationException(
                "Household decision event identity or affected IDs do not match its exact deterministic outcome.");
        }

        HouseholdDecisionAggregatePlan aggregate = PrepareHouseholdDecision(
            payload.ActingCharacterId,
            new HouseholdDecisionCommandPayload(payload.Action),
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        if (!PayloadsEqual(aggregate.ResolvedPayload, payload))
        {
            throw new SimulationValidationException(
                "Household decision event payload does not match its exact deterministic plan.");
        }

        Characters.ApplyPrepared(aggregate.CharacterPlan);
        Relationships.ApplyPrepared(aggregate.RelationshipPlan);
    }

    private void ApplyCharacterCameOfAge(
        CampaignEvent campaignEvent,
        CharacterCameOfAgeEventPayload payload)
    {
        if (campaignEvent.Phase != ResolutionPhase.Systems
            || campaignEvent.Priority != CharacterComingOfAgeSystem.Priority
            || campaignEvent.CausalId is not EntityId commandId
            || !commandId.IsValid)
        {
            throw new SimulationValidationException(
                "Coming-of-age events require the exact Systems-phase priority and a valid causal command ID.");
        }

        EntityId expectedCommandId = CharacterComingOfAgeIds.DeriveCommandId(
            campaignEvent.ResolutionDate,
            payload.CharacterId);
        EntityId expectedEventId = CharacterComingOfAgeIds.DeriveEventId(
            campaignEvent.ResolutionDate,
            commandId);
        if (commandId != expectedCommandId
            || campaignEvent.EventId != expectedEventId
            || campaignEvent.AffectedIds is null
            || !campaignEvent.AffectedIds.SequenceEqual(
                CharacterComingOfAgePlanner.GetAffectedIds(payload)))
        {
            throw new SimulationValidationException(
                "Coming-of-age event identities or affected IDs do not match its exact deterministic outcome.");
        }

        CharacterComingOfAgeCommandPayload commandPayload = new(
            payload.CharacterId,
            payload.EndedPrimaryGuardianship?.GuardianshipId);
        CharacterComingOfAgeResolutionPlan plan = PrepareCharacterComingOfAge(
            CharacterComingOfAgeSystem.AuthoritativeActorId,
            commandPayload,
            campaignEvent.ResolutionDate,
            Calendar.TurnIndex,
            commandId,
            campaignEvent.EventId);
        if (!PayloadsEqual(plan.Payload, payload))
        {
            throw new SimulationValidationException(
                "Coming-of-age event payload does not match its exact deterministic plan.");
        }

        if (plan.GuardianshipPlan is not null)
        {
            CharacterGuardianships.ApplyPrepared(plan.GuardianshipPlan);
        }
    }

    internal static EntityId[] GetCharacterMarriageActionAffectedIds(
        CharacterMarriageActionResolvedEventPayload payload,
        EntityId? eventId = null)
    {
        if (payload is null
            || payload.Action is null
            || payload.Outcome is null
            || !payload.ActingCharacterId.IsValid)
        {
            throw new SimulationValidationException(
                "Character-marriage action event contains null or invalid data.");
        }

        HashSet<EntityId> affected = [payload.ActingCharacterId];
        switch (payload.Action)
        {
            case ProposePoliticalMarriageAction action:
                affected.Add(action.RecipientCharacterId);
                affected.Add(action.PracticeId);
                if (action.ConcubinagePrincipalCharacterId is EntityId proposalPrincipal)
                {
                    affected.Add(proposalPrincipal);
                }

                break;
            case RespondToPoliticalMarriageProposalAction action:
                affected.Add(action.ProposalId);
                break;
            case WithdrawPoliticalMarriageProposalAction action:
                affected.Add(action.ProposalId);
                break;
            case CancelPoliticalBetrothalAction action:
                affected.Add(action.BetrothalId);
                break;
            case FulfillPoliticalBetrothalAction action:
                affected.Add(action.BetrothalId);
                break;
            case OfferRomanceRouteAction action:
                affected.Add(action.RecipientCharacterId);
                affected.Add(action.PracticeId);
                break;
            case RespondToRomanceInvitationAction action:
                affected.Add(action.InvitationId);
                break;
            case WithdrawRomanceInvitationAction action:
                affected.Add(action.InvitationId);
                break;
            case AdvanceRomanceRouteAction action:
                affected.Add(action.RouteId);
                break;
            case EndRomanceRouteAction action:
                affected.Add(action.RouteId);
                break;
            case ImposeCoercedUnionAction action:
                affected.Add(action.RecipientCharacterId);
                affected.Add(action.PracticeId);
                if (action.ConcubinagePrincipalCharacterId is EntityId coercivePrincipal)
                {
                    affected.Add(coercivePrincipal);
                }

                break;
            default:
                throw new SimulationValidationException(
                    $"Unregistered character-marriage action '{payload.Action.GetType().Name}'.");
        }

        switch (payload.Outcome)
        {
            case MarriageProposalCreatedOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                break;
            case MarriageProposalRefusedOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                break;
            case MarriageProposalWithdrawnOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                break;
            case MarriageProposalCancelledOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                break;
            case PoliticalBetrothalAcceptedOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                AddPoliticalBetrothal(affected, value.Betrothal);
                break;
            case DirectPoliticalUnionAcceptedOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                AddMarriageUnion(affected, value.Union);
                break;
            case PoliticalBetrothalCancelledOutcome value:
                AddPoliticalBetrothal(affected, value.Betrothal);
                break;
            case PoliticalBetrothalFulfilledOutcome value:
                AddPoliticalBetrothal(affected, value.Betrothal);
                AddMarriageProposal(affected, value.FulfillmentProposal);
                AddMarriageUnion(affected, value.Union);
                break;
            case RomanceInvitationCreatedOutcome value:
                AddRomanceInvitation(affected, value.Invitation);
                break;
            case RomanceInvitationRefusedOutcome value:
                AddRomanceInvitation(affected, value.Invitation);
                break;
            case RomanceInvitationWithdrawnOutcome value:
                AddRomanceInvitation(affected, value.Invitation);
                break;
            case RomanceInvitationCancelledOutcome value:
                AddRomanceInvitation(affected, value.Invitation);
                break;
            case RomanceRouteStartedOutcome value:
                affected.Add(value.InvitationId);
                AddRomanceRoute(affected, value.Route);
                break;
            case RomanceRouteAdvancedOutcome value:
                AddRomanceRoute(affected, value.Route);
                break;
            case RomanceRouteCompletedOutcome value:
                AddRomanceRoute(affected, value.Route);
                break;
            case RomanceRouteEndedOutcome value:
                AddRomanceRoute(affected, value.Route);
                break;
            case CoercedPoliticalUnionImposedOutcome value:
                AddMarriageProposal(affected, value.Proposal);
                AddMarriageUnion(affected, value.Union);
                if (value.InvalidatedRomanceRoute is not null)
                {
                    AddRomanceRoute(affected, value.InvalidatedRomanceRoute);
                }

                break;
            default:
                throw new SimulationValidationException(
                    $"Unregistered character-marriage outcome '{payload.Outcome.GetType().Name}'.");
        }

        if (payload.RelationshipMemoryConsequence is not null)
        {
            if (eventId is not EntityId sourceEventId || !sourceEventId.IsValid)
            {
                throw new SimulationValidationException(
                    "Character-marriage relationship consequences require their source event ID.");
            }

            AddRelationshipConsequence(
                affected,
                payload.RelationshipMemoryConsequence,
                sourceEventId,
                0);
        }

        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-marriage action event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    internal static EntityId[] GetCharacterConditionActionAffectedIds(
        CharacterConditionActionResolvedEventPayload payload,
        EntityId? eventId = null)
    {
        if (payload?.Action is null || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-condition action event contains null or unsupported data.");
        }

        HashSet<EntityId> affected = [payload.ActingActorId];
        switch (payload.Action, payload.Outcome)
        {
            case (ResolveCharacterDeathAction action, CharacterDeathResolvedOutcome outcome)
                when outcome.Death is not null
                    && outcome.Death.ConditionChange is not null
                    && outcome.Death.ReleasedCustodyChanges is not null
                    && outcome.Death.MarriageChanges is not null
                    && outcome.Death.EndedGuardianships is not null
                    && outcome.Death.RemovedPregnancies is not null
                    && outcome.Death.CareerChanges is not null
                    && outcome.Death.ConditionChange.CharacterId == action.CharacterId:
                AddCharacterDeath(affected, outcome.Death, eventId);
                break;
            case (ResolveHouseholdHeadDeathAction action, HouseholdHeadDeathResolvedOutcome outcome)
                when outcome.Death is not null
                    && outcome.HouseholdHeadChange is not null
                    && outcome.Death.ConditionChange is not null
                    && outcome.Death.ReleasedCustodyChanges is not null
                    && outcome.Death.MarriageChanges is not null
                    && outcome.Death.EndedGuardianships is not null
                    && outcome.Death.RemovedPregnancies is not null
                    && outcome.Death.CareerChanges is not null
                    && outcome.Death.ConditionChange.CharacterId == action.CharacterId:
                AddCharacterDeath(affected, outcome.Death, eventId);
                AddHouseholdHeadChange(
                    affected,
                    outcome.HouseholdHeadChange,
                    action,
                    outcome.Death,
                    eventId);
                break;
            case (ResolveCharacterSuccessionDeathAction action,
                CharacterSuccessionDeathResolvedOutcome outcome)
                when outcome.Death is not null
                    && outcome.Succession is not null
                    && outcome.Death.ConditionChange is not null
                    && outcome.Death.ReleasedCustodyChanges is not null
                    && outcome.Death.MarriageChanges is not null
                    && outcome.Death.EndedGuardianships is not null
                    && outcome.Death.RemovedPregnancies is not null
                    && outcome.Death.CareerChanges is not null
                    && outcome.Death.ConditionChange.CharacterId == action.CharacterId:
                AddCharacterDeath(affected, outcome.Death, eventId);
                if (outcome.HouseholdHeadChange is HouseholdHeadChange headChange)
                {
                    AddHouseholdHeadChange(
                        affected,
                        headChange,
                        action.CharacterId,
                        action.HouseholdId,
                        action.ReplacementHeadCharacterId,
                        outcome.Death,
                        eventId);
                }
                else if (action.HouseholdId is not null
                    || action.ReplacementHeadCharacterId is not null)
                {
                    throw new SimulationValidationException(
                        "Succession death action and household-head evidence do not match.");
                }

                AddSuccessionResolution(
                    affected,
                    action,
                    outcome.Succession,
                    outcome.Death,
                    eventId);
                break;
            case (ResolveCharacterDeathAction, _):
            case (_, CharacterDeathResolvedOutcome):
            case (ResolveHouseholdHeadDeathAction, _):
            case (_, HouseholdHeadDeathResolvedOutcome):
            case (ResolveCharacterSuccessionDeathAction, _):
            case (_, CharacterSuccessionDeathResolvedOutcome):
                throw new SimulationValidationException(
                    "Character-death action and outcome do not match.");
            case (_, CharacterConditionChangedOutcome outcome)
                when outcome.Change is not null && outcome.MarriageChanges is not null:
                affected.Add(outcome.Change.ChangeId);
                affected.Add(outcome.Change.CharacterId);
                AddConditionCustodian(affected, outcome.Change.PreviousCondition);
                AddConditionCustodian(affected, outcome.Change.CurrentCondition);
                AddMarriageLifecycleChanges(affected, outcome.MarriageChanges);
                break;
            default:
                throw new SimulationValidationException(
                    "Character-condition action event contains an unsupported outcome.");
        }

        if (payload.RelationshipMemoryConsequence is not null)
        {
            if (payload.Outcome is CharacterDeathResolvedOutcome
                or HouseholdHeadDeathResolvedOutcome
                or CharacterSuccessionDeathResolvedOutcome)
            {
                throw new SimulationValidationException(
                    "Character-death outcomes cannot contain a relationship consequence.");
            }

            if (eventId is not EntityId sourceEventId || !sourceEventId.IsValid)
            {
                throw new SimulationValidationException(
                    "Character-condition relationship consequences require their source event ID.");
            }

            AddRelationshipConsequence(
                affected,
                payload.RelationshipMemoryConsequence,
                sourceEventId,
                0);
        }

        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-condition action event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    private static void AddCharacterDeath(
        ISet<EntityId> affected,
        CharacterDeathChange death,
        EntityId? eventId)
    {
        CharacterConditionChange change = death.ConditionChange;
        if (eventId is not EntityId sourceEventId
            || !sourceEventId.IsValid
            || death.ContractVersion != CharacterConditionContractVersions.Death
            || death.DeathId != CharacterConditionIds.DeriveDeathId(
                sourceEventId,
                change.CharacterId)
            || death.SourceEventId != sourceEventId
            || death.SourceCommandId != change.SourceCommandId
            || death.ResolutionDate != change.ResolutionDate
            || death.ResolutionTurnIndex != change.ResolutionTurnIndex
            || change.ChangeId != CharacterConditionIds.DeriveChangeId(
                sourceEventId,
                change.CharacterId)
            || change.CurrentCondition?.VitalStatus != CharacterVitalStatus.Dead
            || !IsCanonicalUnique(
                death.ReleasedCustodyChanges,
                item => item.ChangeId)
            || !death.EndedGuardianships.SequenceEqual(
                death.EndedGuardianships.OrderBy(item => item.GuardianshipId))
            || !death.RemovedPregnancies.SequenceEqual(
                death.RemovedPregnancies.OrderBy(item => item.PregnancyId)))
        {
            throw new SimulationValidationException(
                "Character-death change contract, identity, coordinates, condition, or canonical order is invalid.");
        }

        affected.Add(death.DeathId);
        affected.Add(change.ChangeId);
        affected.Add(change.CharacterId);
        AddConditionCustodian(affected, change.PreviousCondition);
        AddConditionCustodian(affected, change.CurrentCondition);
        foreach (CharacterConditionChange release in death.ReleasedCustodyChanges)
        {
            if (release is null
                || release.ContractVersion != CharacterConditionContractVersions.Change
                || release.CharacterId == change.CharacterId
                || release.ChangeId != CharacterConditionIds.DeriveChangeId(
                    sourceEventId,
                    release.CharacterId)
                || release.ResolutionDate != death.ResolutionDate
                || release.ResolutionTurnIndex != death.ResolutionTurnIndex
                || release.SourceCommandId != death.SourceCommandId
                || release.PreviousCondition?.VitalStatus != CharacterVitalStatus.Alive
                || release.PreviousCondition.CustodyStatus is not (
                    CharacterCustodyStatus.Detained
                    or CharacterCustodyStatus.Captive
                    or CharacterCustodyStatus.Hostage)
                || release.PreviousCondition.CustodianId != change.CharacterId
                || release.CurrentCondition != release.PreviousCondition with
                {
                    CustodyStatus = CharacterCustodyStatus.Free,
                    CustodianId = null,
                })
            {
                throw new SimulationValidationException(
                    "Character-death custody-release evidence is invalid.");
            }

            affected.Add(release.ChangeId);
            affected.Add(release.CharacterId);
            AddConditionCustodian(affected, release.PreviousCondition);
            AddConditionCustodian(affected, release.CurrentCondition);
        }

        AddMarriageLifecycleChanges(affected, death.MarriageChanges);
        foreach (CharacterGuardianshipState guardianship in death.EndedGuardianships)
        {
            if (guardianship is null)
            {
                throw new SimulationValidationException(
                    "Character-death ended-guardianship evidence cannot contain null.");
            }

            affected.Add(guardianship.GuardianshipId);
            affected.Add(guardianship.WardCharacterId);
            affected.Add(guardianship.GuardianCharacterId);
        }

        foreach (CharacterPregnancyState pregnancy in death.RemovedPregnancies)
        {
            if (pregnancy is null)
            {
                throw new SimulationValidationException(
                    "Character-death removed-pregnancy evidence cannot contain null.");
            }

            affected.Add(pregnancy.PregnancyId);
            affected.Add(pregnancy.GestationalParentCharacterId);
            affected.Add(pregnancy.OtherBiologicalParentCharacterId);
            affected.Add(pregnancy.SourceUnionId);
        }


        AddCharacterCareerDeathChanges(
            affected,
            death.CareerChanges,
            change.CharacterId,
            death.ResolutionDate,
            death.ResolutionTurnIndex,
            death.SourceCommandId);
    }

    private static void AddHouseholdHeadChange(
        ISet<EntityId> affected,
        HouseholdHeadChange change,
        ResolveHouseholdHeadDeathAction action,
        CharacterDeathChange death,
        EntityId? eventId) => AddHouseholdHeadChange(
            affected,
            change,
            action.CharacterId,
            action.HouseholdId,
            action.ReplacementHeadCharacterId,
            death,
            eventId);

    private static void AddHouseholdHeadChange(
        ISet<EntityId> affected,
        HouseholdHeadChange change,
        EntityId characterId,
        EntityId? householdId,
        EntityId? replacementHeadCharacterId,
        CharacterDeathChange death,
        EntityId? eventId)
    {
        if (eventId is not EntityId sourceEventId
            || !sourceEventId.IsValid
            || householdId is not EntityId validHouseholdId
            || replacementHeadCharacterId is not EntityId validReplacementId
            || change.ContractVersion
                != CharacterConditionContractVersions.HouseholdHeadChange
            || change.ChangeId != CharacterConditionIds.DeriveHouseholdHeadChangeId(
                sourceEventId,
                validHouseholdId)
            || change.HouseholdId != validHouseholdId
            || change.PreviousHeadCharacterId != characterId
            || change.CurrentHeadCharacterId != validReplacementId
            || change.PreviousHeadCharacterId == change.CurrentHeadCharacterId
            || change.ResolutionDate != death.ResolutionDate
            || change.ResolutionTurnIndex != death.ResolutionTurnIndex
            || change.SourceCommandId != death.SourceCommandId
            || change.SourceEventId != death.SourceEventId
            || change.SourceEventId != sourceEventId)
        {
            throw new SimulationValidationException(
                "Household-head death change contract, identity, or head evidence is invalid.");
        }

        affected.Add(change.ChangeId);
        affected.Add(change.HouseholdId);
        affected.Add(change.PreviousHeadCharacterId);
        affected.Add(change.CurrentHeadCharacterId);
    }

    private static void AddSuccessionResolution(
        ISet<EntityId> affected,
        ResolveCharacterSuccessionDeathAction action,
        SuccessionResolutionState resolution,
        CharacterDeathChange death,
        EntityId? eventId)
    {
        if (eventId is not EntityId sourceEventId
            || !sourceEventId.IsValid
            || resolution.ContractVersion
                != CharacterSuccessionContractVersions.Resolution
            || resolution.SubjectCharacterId != action.CharacterId
            || resolution.DeathId != death.DeathId
            || resolution.ResolutionId != CharacterSuccessionIds.DeriveResolutionId(
                sourceEventId,
                action.CharacterId)
            || resolution.SourceCommandId != death.SourceCommandId
            || resolution.SourceEventId != sourceEventId
            || resolution.ResolutionDate != death.ResolutionDate
            || resolution.ResolutionTurnIndex != death.ResolutionTurnIndex
            || resolution.DisputedCandidates is null
            || resolution.Inheritance is null)
        {
            throw new SimulationValidationException(
                "Succession-death resolution identity or coordinates are invalid.");
        }

        affected.Add(resolution.ResolutionId);
        affected.Add(resolution.SubjectCharacterId);
        if (resolution.SelectedCandidate is SuccessionResolutionCandidate selected)
        {
            AddSuccessionCandidate(affected, selected);
        }

        foreach (SuccessionResolutionCandidate disputed in resolution.DisputedCandidates)
        {
            AddSuccessionCandidate(affected, disputed);
        }

        if (resolution.Inheritance.WealthTransfer is WealthTransferredOutcome wealth)
        {
            affected.Add(wealth.Transfer.TransferId);
            affected.Add(wealth.Transfer.SourceCharacterId);
            affected.Add(wealth.Transfer.RecipientCharacterId);
            affected.Add(CharacterResourceIds.DeriveWealthAccountId(
                wealth.Transfer.SourceCharacterId));
            affected.Add(CharacterResourceIds.DeriveWealthAccountId(
                wealth.Transfer.RecipientCharacterId));
            affected.Add(wealth.OutgoingEntry.EntryId);
            affected.Add(wealth.IncomingEntry.EntryId);
        }

        foreach (SuccessionEstateTransfer transfer in resolution.Inheritance.EstateTransfers)
        {
            affected.Add(transfer.EstateId);
            affected.Add(transfer.PreviousOwnerCharacterId);
            affected.Add(transfer.CurrentOwnerCharacterId);
        }

        if (resolution.Regency is SuccessionRegencyHook regency)
        {
            affected.Add(regency.SuccessorCharacterId);
            if (regency.RegentCharacterId is EntityId regentId)
            {
                affected.Add(regentId);
            }

            if (regency.SourceGuardianshipId is EntityId guardianshipId)
            {
                affected.Add(guardianshipId);
            }

            if (regency.SourceGuardianCharacterId is EntityId guardianId)
            {
                affected.Add(guardianId);
            }

            if (regency.SourceCustodianCharacterId is EntityId custodianId)
            {
                affected.Add(custodianId);
            }
        }

        AddContinuityCharacter(affected, resolution.PreviousCampaignContinuity);
        AddContinuityCharacter(affected, resolution.CurrentCampaignContinuity);
    }

    private static void AddSuccessionCandidate(
        ISet<EntityId> affected,
        SuccessionResolutionCandidate candidate)
    {
        affected.Add(candidate.CandidateCharacterId);
        if (candidate.ActiveClaimId is EntityId claimId)
        {
            affected.Add(claimId);
        }

        foreach (EntityId supportId in candidate.ActiveSupportIds)
        {
            affected.Add(supportId);
        }

        foreach (SuccessionLegalBasisEvidence basis in candidate.LegalBases)
        {
            if (basis.SourceDesignationId is EntityId designationId)
            {
                affected.Add(designationId);
            }

            if (basis.SourceMarriageUnionId is EntityId unionId)
            {
                affected.Add(unionId);
            }

            if (basis.SharedAncestorCharacterId is EntityId ancestorId)
            {
                affected.Add(ancestorId);
            }
        }
    }

    private static void AddContinuityCharacter(
        ISet<EntityId> affected,
        PlayerCampaignContinuityState? continuity)
    {
        if (continuity?.ControlledCharacterId is EntityId characterId)
        {
            affected.Add(characterId);
        }
    }

    private static void AddCharacterCareerDeathChanges(
        ISet<EntityId> affected,
        CharacterCareerDeathChangeSet changes,
        EntityId characterId,
        CampaignDate resolutionDate,
        long resolutionTurnIndex,
        EntityId sourceCommandId)
    {
        if (changes.ContractVersion != CareerContractVersions.DeathChange
            || changes.InvalidatedProposals is null
            || changes.EndedRetinueMemberships is null
            || changes.EndedPatronageBonds is null
            || changes.EndedEmploymentTenures is null
            || !IsCanonicalUnique(changes.InvalidatedProposals, item => item.ProposalId)
            || !IsCanonicalUnique(changes.EndedRetinueMemberships, item => item.MembershipId)
            || !IsCanonicalUnique(changes.EndedPatronageBonds, item => item.BondId)
            || !IsCanonicalUnique(changes.EndedEmploymentTenures, item => item.TenureId))
        {
            throw new SimulationValidationException(
                "Character-career death changes are incomplete, unsupported, or noncanonical.");
        }

        foreach (CareerProposalState proposal in changes.InvalidatedProposals)
        {
            if (proposal is null
                || proposal.ContractVersion != CareerContractVersions.State
                || proposal.Status != CareerProposalStatus.Invalidated
                || proposal.ResolutionDate != resolutionDate
                || proposal.ResolutionTurnIndex != resolutionTurnIndex
                || proposal.ResolutionCommandId != sourceCommandId
                || proposal.ProposerCharacterId != characterId
                    && proposal.RecipientCharacterId != characterId
                    && (proposal.Principal.Kind != ServicePrincipalKind.Character
                        || proposal.Principal.PrincipalId != characterId))
            {
                throw new SimulationValidationException(
                    "Character-death invalidated-proposal evidence is invalid.");
            }

            AddProposal(affected, proposal);
        }

        foreach (RetinueMembershipState membership in changes.EndedRetinueMemberships)
        {
            if (membership is null)
            {
                throw new SimulationValidationException(
                    "Character-death retinue-membership evidence cannot contain null.");
            }

            CareerServiceEndReason expectedReason = membership.LeaderCharacterId == characterId
                ? CareerServiceEndReason.LeaderDied
                : CareerServiceEndReason.MemberDied;
            if (membership.ContractVersion != CareerContractVersions.State
                || membership.LeaderCharacterId != characterId
                    && membership.MemberCharacterId != characterId
                || membership.EndDate != resolutionDate
                || membership.EndTurnIndex != resolutionTurnIndex
                || membership.EndCommandId != sourceCommandId
                || membership.EndReason != expectedReason)
            {
                throw new SimulationValidationException(
                    "Character-death retinue-membership evidence is invalid.");
            }

            affected.Add(membership.MembershipId);
            affected.Add(membership.RetinueId);
            affected.Add(membership.LeaderCharacterId);
            affected.Add(membership.MemberCharacterId);
        }

        foreach (PatronageBondState bond in changes.EndedPatronageBonds)
        {
            if (bond is null)
            {
                throw new SimulationValidationException(
                    "Character-death patronage-bond evidence cannot contain null.");
            }

            CareerServiceEndReason expectedReason = bond.PatronCharacterId == characterId
                ? CareerServiceEndReason.PatronDied
                : CareerServiceEndReason.BeneficiaryDied;
            if (bond.ContractVersion != CareerContractVersions.State
                || bond.PatronCharacterId != characterId
                    && bond.BeneficiaryCharacterId != characterId
                || bond.EndDate != resolutionDate
                || bond.EndTurnIndex != resolutionTurnIndex
                || bond.EndCommandId != sourceCommandId
                || bond.EndReason != expectedReason)
            {
                throw new SimulationValidationException(
                    "Character-death patronage-bond evidence is invalid.");
            }

            affected.Add(bond.BondId);
            affected.Add(bond.PatronCharacterId);
            affected.Add(bond.BeneficiaryCharacterId);
        }

        foreach (EmploymentTenure tenure in changes.EndedEmploymentTenures)
        {
            if (tenure is null)
            {
                throw new SimulationValidationException(
                    "Character-death employment-tenure evidence cannot contain null.");
            }

            CareerServiceEndReason expectedReason = tenure.EmployeeCharacterId == characterId
                ? CareerServiceEndReason.EmployeeDied
                : CareerServiceEndReason.EmployerDied;
            if (tenure.ContractVersion != CareerContractVersions.State
                || tenure.EmployeeCharacterId != characterId
                    && (tenure.Employer.Kind != ServicePrincipalKind.Character
                        || tenure.Employer.PrincipalId != characterId)
                || tenure.EndDate != resolutionDate
                || tenure.EndTurnIndex != resolutionTurnIndex
                || tenure.EndCommandId != sourceCommandId
                || tenure.EndReason != expectedReason)
            {
                throw new SimulationValidationException(
                    "Character-death employment-tenure evidence is invalid.");
            }

            affected.Add(tenure.TenureId);
            affected.Add(tenure.EmployeeCharacterId);
            affected.Add(tenure.Employer.PrincipalId);
            affected.Add(tenure.RoleId);
        }
    }

    private static bool IsCanonicalUnique<T>(
        IReadOnlyList<T> records,
        Func<T, EntityId> id)
        where T : class => records.All(item => item is not null)
        && records.Select(id).SequenceEqual(records.Select(id).Order())
        && records.Select(id).Distinct().Count() == records.Count;

    internal static EntityId[] GetCharacterFamilyActionAffectedIds(
        CharacterFamilyActionResolvedEventPayload payload)
    {
        if (payload?.Action is null || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-family action event contains null or unsupported data.");
        }

        EntityId[] affected = (payload.Action, payload.Outcome) switch
        {
            (EstablishLegalAdoptiveParentAction action,
                LegalAdoptiveParentEstablishedOutcome outcome)
                when outcome.Change is not null
                    && outcome.Change.AdoptedCharacterId == action.AdoptedCharacterId =>
            [
                payload.ActingActorId,
                outcome.Change.ChangeId,
                action.AdoptiveParentCharacterId,
                action.AdoptedCharacterId,
            ],
            (EstablishPrimaryGuardianshipAction action,
                PrimaryGuardianshipEstablishedOutcome outcome)
                when outcome.Guardianship is not null
                    && outcome.Guardianship.GuardianCharacterId
                        == action.GuardianCharacterId
                    && outcome.Guardianship.WardCharacterId
                        == action.WardCharacterId =>
            [
                payload.ActingActorId,
                outcome.Guardianship.GuardianshipId,
                action.GuardianCharacterId,
                action.WardCharacterId,
            ],
            (EndPrimaryGuardianshipAction action,
                PrimaryGuardianshipEndedOutcome outcome)
                when outcome.EndedGuardianship is not null
                    && outcome.EndedGuardianship.GuardianshipId
                        == action.ExpectedCurrentPrimaryGuardianshipId
                    && outcome.EndedGuardianship.WardCharacterId
                        == action.WardCharacterId
                    && outcome.EndedGuardianship.EndReason == action.EndReason =>
            [
                payload.ActingActorId,
                outcome.EndedGuardianship.GuardianshipId,
                outcome.EndedGuardianship.GuardianCharacterId,
                action.WardCharacterId,
            ],
            (ReplacePrimaryGuardianshipAction action,
                PrimaryGuardianshipReplacedOutcome outcome)
                when outcome.EndedGuardianship is not null
                    && outcome.ReplacementGuardianship is not null
                    && outcome.EndedGuardianship.GuardianshipId
                        == action.ExpectedCurrentPrimaryGuardianshipId
                    && outcome.EndedGuardianship.WardCharacterId
                        == action.WardCharacterId
                    && outcome.EndedGuardianship.EndReason
                        == CharacterGuardianshipEndReason.Replaced
                    && outcome.ReplacementGuardianship.WardCharacterId
                        == action.WardCharacterId
                    && outcome.ReplacementGuardianship.GuardianCharacterId
                        == action.ReplacementGuardianCharacterId =>
            [
                payload.ActingActorId,
                outcome.EndedGuardianship.GuardianshipId,
                outcome.ReplacementGuardianship.GuardianshipId,
                outcome.EndedGuardianship.GuardianCharacterId,
                action.ReplacementGuardianCharacterId,
                action.WardCharacterId,
            ],
            (RegisterActivePregnancyAction action,
                ActivePregnancyRegisteredOutcome outcome)
                when outcome.Pregnancy is not null
                    && outcome.Pregnancy.GestationalParentCharacterId
                        == action.GestationalParentCharacterId
                    && outcome.Pregnancy.OtherBiologicalParentCharacterId
                        == action.OtherBiologicalParentCharacterId
                    && outcome.Pregnancy.SourceUnionId == action.SourceUnionId =>
            [
                payload.ActingActorId,
                outcome.Pregnancy.PregnancyId,
                action.GestationalParentCharacterId,
                action.OtherBiologicalParentCharacterId,
                action.SourceUnionId,
            ],
            (ResolvePregnancyBirthAction action,
                PregnancyBirthResolvedOutcome outcome)
                when outcome.Birth is not null
                    && outcome.Birth.ResolvedPregnancy is not null
                    && outcome.Birth.ChildDefinition is not null
                    && outcome.Birth.ChildState is not null
                    && outcome.Birth.ResolvedPregnancy.PregnancyId
                        == action.ExpectedPregnancyId
                    && outcome.Birth.ChildDefinition.Id
                        == outcome.Birth.ChildState.CharacterId =>
            [
                payload.ActingActorId,
                outcome.Birth.BirthId,
                outcome.Birth.ResolvedPregnancy.PregnancyId,
                outcome.Birth.ChildDefinition.Id,
                outcome.Birth.ResolvedPregnancy.GestationalParentCharacterId,
                outcome.Birth.ResolvedPregnancy.OtherBiologicalParentCharacterId,
                outcome.Birth.ResolvedPregnancy.SourceUnionId,
                .. outcome.Birth.FamilyId is EntityId familyId
                    ? new[] { familyId }
                    : [],
                .. outcome.Birth.HouseholdId is EntityId householdId
                    ? new[] { householdId }
                    : [],
            ],
            (CompletePrimaryGuardianEducationAction action,
                PrimaryGuardianEducationCompletedOutcome outcome)
                when outcome.Attainment is not null
                    && outcome.Attainment.WardCharacterId == action.WardCharacterId
                    && outcome.Attainment.PrimaryGuardianshipId
                        == action.ExpectedPrimaryGuardianshipId
                    && outcome.Attainment.AbilityId == action.AbilityId =>
            [
                payload.ActingActorId,
                outcome.Attainment.AttainmentId,
                outcome.Attainment.WardCharacterId,
                outcome.Attainment.TeacherCharacterId,
                outcome.Attainment.PrimaryGuardianshipId,
                outcome.Attainment.AbilityId,
            ],
            _ => throw new SimulationValidationException(
                "Character-family action event contains mismatched action and outcome data."),
        };
        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-family action event contains an invalid affected ID.");
        }

        return affected.Distinct().Order().ToArray();
    }

    internal static EntityId[] GetHouseholdDecisionAffectedIds(
        HouseholdDecisionResolvedEventPayload payload,
        EntityId eventId)
    {
        if (payload?.Action is null
            || payload.Outcome is not HouseholdMembershipChangedOutcome outcome
            || outcome.Transition is null
            || payload.RelationshipMemoryConsequence is null
            || !eventId.IsValid)
        {
            throw new SimulationValidationException(
                "Household decision event contains null or unsupported data.");
        }

        HouseholdMembershipTransition transition = outcome.Transition;
        HashSet<EntityId> affected =
        [
            payload.ActingCharacterId,
            transition.TransitionId,
            transition.MemberCharacterId,
        ];
        if (transition.SourceHouseholdId is EntityId source)
        {
            affected.Add(source);
        }

        if (transition.DestinationHouseholdId is EntityId destination)
        {
            affected.Add(destination);
        }

        AddRelationshipConsequence(
            affected,
            payload.RelationshipMemoryConsequence,
            eventId,
            0);
        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Household decision event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    private static void AddConditionCustodian(
        ISet<EntityId> affected,
        CharacterConditionState condition)
    {
        if (condition?.CustodianId is EntityId custodian)
        {
            affected.Add(custodian);
        }
    }

    private static void AddMarriageLifecycleChanges(
        ISet<EntityId> affected,
        CharacterMarriageLifecycleChangeSet changes)
    {
        if (changes.ContractVersion
                != CharacterMarriageContractVersions.LifecycleChangeSet
            || changes.InvalidatedProposals is null
            || changes.InvalidatedBetrothals is null
            || changes.EndedUnions is null
            || changes.CancelledInvitations is null
            || changes.InvalidatedRomanceRoutes is null)
        {
            throw new SimulationValidationException(
                "Character-marriage lifecycle changes are malformed.");
        }

        foreach (MarriageProposalState proposal in changes.InvalidatedProposals)
        {
            AddMarriageProposal(affected, proposal);
        }

        foreach (PoliticalBetrothalState betrothal in changes.InvalidatedBetrothals)
        {
            AddPoliticalBetrothal(affected, betrothal);
        }

        foreach (MarriageUnionState union in changes.EndedUnions)
        {
            AddMarriageUnion(affected, union);
        }

        foreach (RomanceInvitationState invitation in changes.CancelledInvitations)
        {
            AddRomanceInvitation(affected, invitation);
        }

        foreach (RomanceRouteState route in changes.InvalidatedRomanceRoutes)
        {
            AddRomanceRoute(affected, route);
        }
    }

    private static void AddRelationshipConsequence(
        ISet<EntityId> affected,
        RelationshipMemoryConsequenceSpecification consequence,
        EntityId eventId,
        int zeroBasedIndex)
    {
        affected.Add(consequence.ConsequenceId);
        affected.Add(consequence.SubjectCharacterId);
        affected.Add(consequence.TargetCharacterId);
        affected.Add(RelationshipIds.DeriveRelationshipId(
            consequence.SubjectCharacterId,
            consequence.TargetCharacterId));
        affected.Add(RelationshipIds.DeriveMemoryId(
            eventId,
            consequence.SubjectCharacterId,
            consequence.TargetCharacterId,
            zeroBasedIndex));
    }

    private static void AddMarriageProposal(
        ISet<EntityId> affected,
        MarriageProposalState proposal)
    {
        affected.Add(proposal.ProposalId);
        affected.Add(proposal.ProposerCharacterId);
        affected.Add(proposal.RecipientCharacterId);
        affected.Add(proposal.PracticeId);
        if (proposal.ConcubinagePrincipalCharacterId is EntityId principal)
        {
            affected.Add(principal);
        }
    }

    private static void AddPoliticalBetrothal(
        ISet<EntityId> affected,
        PoliticalBetrothalState betrothal)
    {
        affected.Add(betrothal.BetrothalId);
        affected.Add(betrothal.FirstCharacterId);
        affected.Add(betrothal.SecondCharacterId);
        affected.Add(betrothal.PracticeId);
        affected.Add(betrothal.SourceProposalId);
        if (betrothal.ConcubinagePrincipalCharacterId is EntityId principal)
        {
            affected.Add(principal);
        }

        if (betrothal.FulfillmentUnionId is EntityId unionId)
        {
            affected.Add(unionId);
        }
    }

    private static void AddMarriageUnion(
        ISet<EntityId> affected,
        MarriageUnionState union)
    {
        affected.Add(union.UnionId);
        affected.Add(union.FirstCharacterId);
        affected.Add(union.SecondCharacterId);
        affected.Add(union.PracticeId);
        affected.Add(union.SourceProposalId);
        if (union.ConcubinagePrincipalCharacterId is EntityId principal)
        {
            affected.Add(principal);
        }
    }

    private static void AddRomanceInvitation(
        ISet<EntityId> affected,
        RomanceInvitationState invitation)
    {
        affected.Add(invitation.InvitationId);
        affected.Add(invitation.InitiatorCharacterId);
        affected.Add(invitation.RecipientCharacterId);
        affected.Add(invitation.PracticeId);
    }

    private static void AddRomanceRoute(
        ISet<EntityId> affected,
        RomanceRouteState route)
    {
        affected.Add(route.RouteId);
        affected.Add(route.FirstCharacterId);
        affected.Add(route.SecondCharacterId);
        affected.Add(route.PracticeId);
        if (route.SourceInvitationId is EntityId invitationId)
        {
            affected.Add(invitationId);
        }
    }

    internal static EntityId[] GetCharacterResourceActionAffectedIds(
        CharacterResourceActionResolvedEventPayload payload)
    {
        if (payload is null
            || payload.Action is not TransferWealthAction action
            || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-resource action event contains null or unsupported data.");
        }

        HashSet<EntityId> affected =
        [
            payload.ActingCharacterId,
            action.RecipientCharacterId,
        ];
        switch (payload.Outcome)
        {
            case WealthTransferredOutcome value:
                affected.Add(value.Transfer.TransferId);
                affected.Add(value.Transfer.SourceCharacterId);
                affected.Add(value.Transfer.RecipientCharacterId);
                affected.Add(CharacterResourceIds.DeriveWealthAccountId(
                    value.Transfer.SourceCharacterId));
                affected.Add(CharacterResourceIds.DeriveWealthAccountId(
                    value.Transfer.RecipientCharacterId));
                affected.Add(value.OutgoingEntry.EntryId);
                affected.Add(value.IncomingEntry.EntryId);
                break;
            case WealthTransferCancelledOutcome value when Enum.IsDefined(value.Reason):
                break;
            default:
                throw new SimulationValidationException(
                    $"Unregistered character-resource action outcome '{payload.Outcome.GetType().Name}'.");
        }

        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-resource action event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    internal static EntityId[] GetCharacterSuccessionActionAffectedIds(
        CharacterSuccessionActionResolvedEventPayload payload)
    {
        if (payload?.Action is null || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-succession action event contains null or unsupported data.");
        }

        HashSet<EntityId> affected = [payload.ActingCharacterId];
        if (payload.Outcome is HeirDesignatedOutcome { CurrentDesignation: null }
            or HeirDesignationReplacedOutcome
            {
                PreviousDesignation: null,
            }
            or HeirDesignationReplacedOutcome
            {
                CurrentDesignation: null,
            }
            or HeirDesignationRevokedOutcome { PreviousDesignation: null })
        {
            throw new SimulationValidationException(
                "Character-succession outcome contains a null designation record.");
        }

        switch ((payload.Action, payload.Outcome))
        {
            case (DesignateHeirAction action, HeirDesignatedOutcome outcome)
                when outcome.CurrentDesignation.DesignatorCharacterId
                        == payload.ActingCharacterId
                    && outcome.CurrentDesignation.HeirCharacterId
                        == action.HeirCharacterId:
                AddDesignationAffectedIds(affected, outcome.CurrentDesignation);
                break;
            case (DesignateHeirAction action, HeirDesignationReplacedOutcome outcome)
                when outcome.PreviousDesignation.DesignatorCharacterId
                        == payload.ActingCharacterId
                    && outcome.CurrentDesignation.DesignatorCharacterId
                        == payload.ActingCharacterId
                    && outcome.CurrentDesignation.HeirCharacterId
                        == action.HeirCharacterId
                    && action.ExpectedCurrentDesignationId
                        == outcome.PreviousDesignation.DesignationId:
                AddDesignationAffectedIds(affected, outcome.PreviousDesignation);
                AddDesignationAffectedIds(affected, outcome.CurrentDesignation);
                break;
            case (RevokeHeirDesignationAction action, HeirDesignationRevokedOutcome outcome)
                when outcome.PreviousDesignation.DesignatorCharacterId
                        == payload.ActingCharacterId
                    && action.ExpectedCurrentDesignationId
                        == outcome.PreviousDesignation.DesignationId:
                AddDesignationAffectedIds(affected, outcome.PreviousDesignation);
                break;
            default:
                throw new SimulationValidationException(
                    "Character-succession action/outcome pairing is invalid.");
        }

        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-succession action event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    internal static EntityId[] GetCharacterSuccessionClaimActionAffectedIds(
        CharacterSuccessionClaimActionResolvedEventPayload payload)
    {
        if (payload?.Action is null || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-succession claim event contains null or unsupported data.");
        }

        SuccessionClaimState claim = payload.Outcome switch
        {
            SuccessionClaimAssertedOutcome value => value.CurrentClaim,
            SuccessionClaimWithdrawnOutcome value => value.PreviousClaim,
            _ => throw new SimulationValidationException(
                "Character-succession claim outcome is unsupported."),
        } ?? throw new SimulationValidationException(
            "Character-succession claim outcome contains a null record.");
        bool exactPair = (payload.Action, payload.Outcome) switch
        {
            (AssertSuccessionClaimAction action, SuccessionClaimAssertedOutcome) =>
                action.SubjectCharacterId == claim.SubjectCharacterId
                && payload.ActingCharacterId == claim.ClaimantCharacterId,
            (WithdrawSuccessionClaimAction action, SuccessionClaimWithdrawnOutcome) =>
                action.SubjectCharacterId == claim.SubjectCharacterId
                && action.ExpectedCurrentClaimId == claim.ClaimId
                && payload.ActingCharacterId == claim.ClaimantCharacterId,
            _ => false,
        };
        if (!exactPair)
        {
            throw new SimulationValidationException(
                "Character-succession claim action/outcome pairing is invalid.");
        }

        EntityId[] affected =
        [
            claim.ClaimId,
            claim.SubjectCharacterId,
            claim.ClaimantCharacterId,
        ];
        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-succession claim event contains an invalid affected ID.");
        }

        return affected.Distinct().Order().ToArray();
    }

    internal static EntityId[] GetCharacterSuccessionSupportActionAffectedIds(
        CharacterSuccessionSupportActionResolvedEventPayload payload)
    {
        if (payload?.Action is null || payload.Outcome is null)
        {
            throw new SimulationValidationException(
                "Character-succession support event contains null or unsupported data.");
        }

        SuccessionSupportState[] records = payload.Outcome switch
        {
            SuccessionSupportDeclaredOutcome value =>
                value.CurrentSupport is null
                    ? throw new SimulationValidationException(
                        "Character-succession support outcome contains a null record.")
                    : [value.CurrentSupport],
            SuccessionSupportReplacedOutcome value =>
                value.PreviousSupport is null || value.CurrentSupport is null
                    ? throw new SimulationValidationException(
                        "Character-succession support outcome contains a null record.")
                    : [value.PreviousSupport, value.CurrentSupport],
            SuccessionSupportWithdrawnOutcome value =>
                value.PreviousSupport is null
                    ? throw new SimulationValidationException(
                        "Character-succession support outcome contains a null record.")
                    : [value.PreviousSupport],
            _ => throw new SimulationValidationException(
                "Character-succession support outcome is unsupported."),
        };
        bool exactPair = (payload.Action, payload.Outcome) switch
        {
            (
                DeclareSuccessionSupportAction action,
                SuccessionSupportDeclaredOutcome outcome) =>
                action.ExpectedCurrentSupportId is null
                && action.SubjectId == outcome.CurrentSupport.SubjectId
                && action.SupportedCandidateId
                    == outcome.CurrentSupport.SupportedCandidateId
                && payload.ActingCharacterId == outcome.CurrentSupport.SupporterId,
            (
                DeclareSuccessionSupportAction action,
                SuccessionSupportReplacedOutcome outcome) =>
                action.ExpectedCurrentSupportId
                    == outcome.PreviousSupport.SupportId
                && action.SubjectId == outcome.PreviousSupport.SubjectId
                && action.SubjectId == outcome.CurrentSupport.SubjectId
                && action.SupportedCandidateId
                    == outcome.CurrentSupport.SupportedCandidateId
                && payload.ActingCharacterId == outcome.PreviousSupport.SupporterId
                && payload.ActingCharacterId == outcome.CurrentSupport.SupporterId,
            (
                WithdrawSuccessionSupportAction action,
                SuccessionSupportWithdrawnOutcome outcome) =>
                action.SubjectId == outcome.PreviousSupport.SubjectId
                && action.ExpectedCurrentSupportId
                    == outcome.PreviousSupport.SupportId
                && payload.ActingCharacterId == outcome.PreviousSupport.SupporterId,
            _ => false,
        };
        if (!exactPair)
        {
            throw new SimulationValidationException(
                "Character-succession support action/outcome pairing is invalid.");
        }

        EntityId[] affected = records
            .SelectMany(item => new[]
            {
                item.SupportId,
                item.SubjectId,
                item.SupporterId,
                item.SupportedCandidateId,
            })
            .Distinct()
            .Order()
            .ToArray();
        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character-succession support event contains an invalid affected ID.");
        }

        return affected;
    }

    private static void AddDesignationAffectedIds(
        ISet<EntityId> affected,
        HeirDesignationState designation)
    {
        if (designation is null)
        {
            throw new SimulationValidationException(
                "Character-succession outcome contains a null designation record.");
        }

        affected.Add(designation.DesignationId);
        affected.Add(designation.DesignatorCharacterId);
        affected.Add(designation.HeirCharacterId);
    }

    internal static EntityId[] GetCharacterActionAffectedIds(
        CharacterActionResolvedEventPayload payload,
        EntityId eventId)
    {
        if (payload is null
            || payload.Outcome is null
            || payload.RelationshipMemoryConsequences is null)
        {
            throw new SimulationValidationException(
                "Character action event contains null consequence data.");
        }

        HashSet<EntityId> affected = [payload.ActingCharacterId];
        switch (payload.Outcome)
        {
            case CareerProposalCreatedOutcome value:
                AddProposal(affected, value.Proposal);
                break;
            case CareerProposalRefusedOutcome value:
                AddProposal(affected, value.Proposal);
                break;
            case CareerProposalWithdrawnOutcome value:
                AddProposal(affected, value.Proposal);
                break;
            case CareerProposalInvalidatedOutcome value:
                AddProposal(affected, value.Proposal);
                break;
            case RetinueInvitationAcceptedOutcome value:
                AddProposal(affected, value.Proposal);
                affected.Add(value.Retinue.RetinueId);
                affected.Add(value.Retinue.LeaderCharacterId);
                affected.Add(value.Membership.MembershipId);
                affected.Add(value.Membership.MemberCharacterId);
                break;
            case RetinueMembershipEndedOutcome value:
                affected.Add(value.Membership.MembershipId);
                affected.Add(value.Membership.RetinueId);
                affected.Add(value.Membership.LeaderCharacterId);
                affected.Add(value.Membership.MemberCharacterId);
                break;
            case PatronageOfferAcceptedOutcome value:
                AddProposal(affected, value.Proposal);
                affected.Add(value.Bond.BondId);
                affected.Add(value.Bond.PatronCharacterId);
                affected.Add(value.Bond.BeneficiaryCharacterId);
                break;
            case PatronageBondEndedOutcome value:
                affected.Add(value.Bond.BondId);
                affected.Add(value.Bond.PatronCharacterId);
                affected.Add(value.Bond.BeneficiaryCharacterId);
                break;
            case RecommendationRecordedOutcome value:
                affected.Add(value.Recommendation.RecommendationId);
                affected.Add(value.Recommendation.RecommenderCharacterId);
                affected.Add(value.Recommendation.BeneficiaryCharacterId);
                affected.Add(value.Recommendation.Principal.PrincipalId);
                if (value.Recommendation.RecommendedRoleId is EntityId roleId)
                {
                    affected.Add(roleId);
                }

                break;
            case EmploymentOfferAcceptedOutcome value:
                AddProposal(affected, value.Proposal);
                affected.Add(value.Tenure.TenureId);
                affected.Add(value.Tenure.EmployeeCharacterId);
                affected.Add(value.Tenure.Employer.PrincipalId);
                affected.Add(value.Tenure.RoleId);
                break;
            case EmploymentTenureEndedOutcome value:
                affected.Add(value.Tenure.TenureId);
                affected.Add(value.Tenure.EmployeeCharacterId);
                affected.Add(value.Tenure.Employer.PrincipalId);
                affected.Add(value.Tenure.RoleId);
                break;
            default:
                throw new SimulationValidationException(
                    $"Unregistered character action outcome '{payload.Outcome.GetType().Name}'.");
        }

        for (int index = 0; index < payload.RelationshipMemoryConsequences.Count; index++)
        {
            RelationshipMemoryConsequenceSpecification consequence =
                payload.RelationshipMemoryConsequences[index];
            affected.Add(consequence.ConsequenceId);
            affected.Add(consequence.SubjectCharacterId);
            affected.Add(consequence.TargetCharacterId);
            affected.Add(RelationshipIds.DeriveRelationshipId(
                consequence.SubjectCharacterId,
                consequence.TargetCharacterId));
            affected.Add(RelationshipIds.DeriveMemoryId(
                eventId,
                consequence.SubjectCharacterId,
                consequence.TargetCharacterId,
                index));
        }

        if (affected.Any(id => !id.IsValid))
        {
            throw new SimulationValidationException(
                "Character action event contains an invalid affected ID.");
        }

        return affected.Order().ToArray();
    }

    private static void AddProposal(ISet<EntityId> affected, CareerProposalState proposal)
    {
        affected.Add(proposal.ProposalId);
        affected.Add(proposal.ProposerCharacterId);
        affected.Add(proposal.RecipientCharacterId);
        affected.Add(proposal.Principal.PrincipalId);
        if (proposal.ProposedRoleId is EntityId roleId)
        {
            affected.Add(roleId);
        }
    }

    private static bool PayloadsEqual<T>(T expected, T actual) =>
        StringComparer.Ordinal.Equals(
            JsonSerializer.Serialize(expected, SimulationJson.CreateOptions()),
            JsonSerializer.Serialize(actual, SimulationJson.CreateOptions()));

    private void ValidateEventOrder(CampaignEvent campaignEvent)
    {
        if (campaignEvent.ContractVersion != ContractVersions.CampaignEvent)
        {
            throw new SimulationValidationException("Unsupported event contract version.");
        }

        if (!campaignEvent.EventId.IsValid || !campaignEvent.ResolutionDate.IsValid)
        {
            throw new SimulationValidationException("Event has an invalid ID or resolution date.");
        }

        if (!Enum.IsDefined(campaignEvent.Phase))
        {
            throw new SimulationValidationException($"Event '{campaignEvent.EventId}' has an unregistered resolution phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.Economy && campaignEvent.Payload is not EconomyClosedEventPayload)
        {
            throw new SimulationValidationException("Only the automatic economic close may use this phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.WarReview
            && campaignEvent.Payload is not WarResolvedEventPayload { Decision.Request.Action: WarAction.Review })
        {
            throw new SimulationValidationException("Only automatic war reviews may use this phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.CrisisReview
            && campaignEvent.Payload is not CrisisResolvedEventPayload { Decision.Request.Action: CrisisAction.Review })
        {
            throw new SimulationValidationException("Only automatic crisis reviews may use this phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.EspionageReview
            && campaignEvent.Payload is not EspionageResolvedEventPayload { Decision.Request.Action: SpyAction.Review })
        {
            throw new SimulationValidationException("Only automatic spy reviews may use the espionage review phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.DiplomaticReview
            && campaignEvent.Payload is not DiplomaticResolvedEventPayload { Decision.Request.Action: DiplomaticAction.Review })
        {
            throw new SimulationValidationException("Only the automatic treaty review may use the diplomatic review phase.");
        }

        if (campaignEvent.Phase == ResolutionPhase.ImperialReview
            && campaignEvent.Payload is not ImperialResolvedEventPayload { Request.Action: ImperialAction.Audit })
        {
            throw new SimulationValidationException("Only an automatic imperial dispute may execute in final review.");
        }

        EntityId[] canonicalAffected = campaignEvent.AffectedIds.Order().ToArray();
        if (canonicalAffected.Any(id => !id.IsValid)
            || canonicalAffected.Distinct().Count() != canonicalAffected.Length
            || !canonicalAffected.SequenceEqual(campaignEvent.AffectedIds))
        {
            throw new SimulationValidationException($"Event '{campaignEvent.EventId}' has invalid or non-canonical affected IDs.");
        }

        if (lastEventDate is null)
        {
            return;
        }

        CampaignDate previousDate = lastEventDate.GetValueOrDefault();
        ResolutionPhase previousPhase = lastEventPhase.GetValueOrDefault();
        int previousPriority = lastEventPriority.GetValueOrDefault();
        EntityId previousId = lastEventId.GetValueOrDefault();
        int dateComparison = campaignEvent.ResolutionDate.CompareTo(previousDate);
        bool before = dateComparison < 0
            || (dateComparison == 0 && campaignEvent.Phase < previousPhase)
            || (dateComparison == 0 && campaignEvent.Phase == previousPhase && campaignEvent.Priority < previousPriority)
            || (dateComparison == 0 && campaignEvent.Phase == previousPhase && campaignEvent.Priority == previousPriority && campaignEvent.EventId.CompareTo(previousId) <= 0);
        if (before)
        {
            throw new SimulationValidationException($"Event '{campaignEvent.EventId}' is out of authoritative order.");
        }
    }

    private static SyntheticEntitySnapshot ValidateEntity(SyntheticEntitySnapshot entity)
    {
        if (!entity.Id.IsValid)
        {
            throw new SimulationValidationException("Entity has an invalid ID.");
        }

        if (entity.People < 0 || entity.Food < 0 || entity.Gold < 0 || entity.PendingWork.Any(work => work.Amount < 0))
        {
            throw new SimulationValidationException($"Entity '{entity.Id}' has negative conserved values.");
        }

        if (entity.PendingWork.Select(work => work.WorkId).Distinct().Count() != entity.PendingWork.Count)
        {
            throw new SimulationValidationException($"Entity '{entity.Id}' has duplicate pending work IDs.");
        }

        if (entity.PendingWork.Any(work => !work.WorkId.IsValid || !work.DueDate.IsValid))
        {
            throw new SimulationValidationException($"Entity '{entity.Id}' has invalid pending work.");
        }

        return entity;
    }

    private static (
        CharacterWorldSnapshot Characters,
        CareerWorldSnapshot Careers,
        CharacterResourceWorldSnapshot CharacterResources,
        CharacterEstateHoldingWorldSnapshot CharacterEstateHoldings,
        CharacterMarriageWorldSnapshot CharacterMarriages,
        CharacterGuardianshipWorldSnapshot CharacterGuardianships,
        CharacterPregnancyWorldSnapshot CharacterPregnancies,
        CharacterSuccessionWorldSnapshot CharacterSuccessions) ValidateSystemVersions(
        IReadOnlyList<SystemVersion> versions,
        CharacterWorldSnapshot characters,
        RelationshipWorldSnapshot relationships,
        CareerWorldSnapshot careers,
        CharacterResourceWorldSnapshot characterResources,
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings,
        CharacterMarriageWorldSnapshot characterMarriages,
        CharacterGuardianshipWorldSnapshot characterGuardianships,
        CharacterPregnancyWorldSnapshot characterPregnancies,
        CharacterSuccessionWorldSnapshot characterSuccessions)
    {
        if (versions is null || versions.Any(version => version is null))
        {
            throw new SaveCompatibilityException("Snapshot system versions are missing or contain null entries.");
        }

        if (characters is null)
        {
            throw new SaveCompatibilityException("Snapshot character state is missing.");
        }

        if (relationships is null)
        {
            throw new SaveCompatibilityException("Snapshot relationship state is missing.");
        }

        if (careers is null)
        {
            throw new SaveCompatibilityException("Snapshot character-career state is missing.");
        }

        if (characterResources is null)
        {
            throw new SaveCompatibilityException("Snapshot character-resource state is missing.");
        }

        if (characterEstateHoldings is null)
        {
            throw new SaveCompatibilityException("Snapshot character-estate-holding state is missing.");
        }

        if (characterMarriages is null)
        {
            throw new SaveCompatibilityException("Snapshot character-marriage state is missing.");
        }

        if (characterGuardianships is null)
        {
            throw new SaveCompatibilityException("Snapshot character-guardianship state is missing.");
        }

        if (characterPregnancies is null)
        {
            throw new SaveCompatibilityException("Snapshot character-pregnancy state is missing.");
        }

        if (characterSuccessions is null)
        {
            throw new SaveCompatibilityException("Snapshot character-succession state is missing.");
        }

        string[] expectedCore = CurrentSystemVersions
            .Where(version => version.SystemId is not "simulation.characters"
                and not "simulation.relationships"
                and not "simulation.character_careers"
                and not CharacterResourceSystem.SystemId
                and not CharacterEstateHoldingSystem.SystemId
                and not CharacterMarriageSystem.SystemId
                and not CharacterGuardianshipSystem.SystemId
                and not CharacterPregnancySystem.SystemId
                and not CharacterSuccessionSystem.SystemId)
            .Select(version => $"{version.SystemId}@{version.Version}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        string[] actualCore = versions
            .Where(version => version.SystemId is not "simulation.characters"
                and not "simulation.relationships"
                and not "simulation.character_careers"
                and not CharacterResourceSystem.SystemId
                and not CharacterEstateHoldingSystem.SystemId
                and not CharacterMarriageSystem.SystemId
                and not CharacterGuardianshipSystem.SystemId
                and not CharacterPregnancySystem.SystemId
                and not CharacterSuccessionSystem.SystemId)
            .Select(version => $"{version.SystemId}@{version.Version}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (!expectedCore.SequenceEqual(actualCore, StringComparer.Ordinal))
        {
            throw new SaveCompatibilityException(
                $"Snapshot core system versions are incompatible. Expected [{string.Join(", ", expectedCore)}], "
                + $"found [{string.Join(", ", actualCore)}].");
        }

        SystemVersion[] characterVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(version.SystemId, "simulation.characters"))
            .ToArray();
        CharacterWorldSnapshot normalizedCharacters;
        if (characterVersions.Length == 1
            && characterVersions[0].Version == CharacterContractVersions.Snapshot)
        {
            if (characters.ContractVersion != CharacterContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares 'simulation.characters@{CharacterContractVersions.Snapshot}' but contains "
                    + $"character contract {characters.ContractVersion}.");
            }

            normalizedCharacters = characters;
        }
        else if (characterVersions.Length == 0
            || (characterVersions.Length == 1
                && characterVersions[0].Version == CharacterContractVersions.LegacySnapshot))
        {
            if (!IsCompleteEmptyCharacterSnapshot(characters))
            {
                throw new SaveCompatibilityException(
                    $"A legacy snapshot without current 'simulation.characters@{CharacterContractVersions.Snapshot}' data must contain a complete, valid, empty character snapshot.");
            }

            normalizedCharacters = CharacterWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character system version is incompatible. Expected 'simulation.characters@{CharacterContractVersions.Snapshot}'.");
        }

        SystemVersion[] relationshipVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(version.SystemId, "simulation.relationships"))
            .ToArray();
        if (relationshipVersions.Length == 0)
        {
            if (!IsCompleteEmptyRelationshipSnapshot(relationships))
            {
                throw new SaveCompatibilityException(
                    $"A legacy snapshot without 'simulation.relationships@{RelationshipContractVersions.Snapshot}' must contain a complete, valid, empty relationship snapshot.");
            }
        }
        else if (relationshipVersions.Length != 1
            || relationshipVersions[0].Version != RelationshipContractVersions.Snapshot)
        {
            throw new SaveCompatibilityException(
                $"Snapshot relationship system version is incompatible. Expected 'simulation.relationships@{RelationshipContractVersions.Snapshot}'.");
        }

        SystemVersion[] careerVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                "simulation.character_careers"))
            .ToArray();
        CareerWorldSnapshot normalizedCareers;
        if (careerVersions.Length == 1
            && careerVersions[0].Version == CareerContractVersions.Snapshot)
        {
            if (careers.ContractVersion != CareerContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares 'simulation.character_careers@{CareerContractVersions.Snapshot}' but contains career contract {careers.ContractVersion}.");
            }

            normalizedCareers = careers;
        }
        else if (careerVersions.Length == 0)
        {
            if (!IsCompleteEmptyCareerSnapshot(careers))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-career data must contain a complete, valid, empty career snapshot.");
            }

            normalizedCareers = CareerWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot career system version is incompatible. Expected 'simulation.character_careers@{CareerContractVersions.Snapshot}'.");
        }

        SystemVersion[] characterResourceVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterResourceSystem.SystemId))
            .ToArray();
        CharacterResourceWorldSnapshot normalizedCharacterResources;
        if (characterResourceVersions.Length == 1
            && characterResourceVersions[0].Version == CharacterResourceSystem.Version)
        {
            if (characterResources.ContractVersion != CharacterResourceContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterResourceSystem.SystemId}@{CharacterResourceSystem.Version}' but contains character-resource contract {characterResources.ContractVersion}.");
            }

            normalizedCharacterResources = characterResources;
        }
        else if (characterResourceVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterResourceSnapshot(characterResources))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-resource data must contain a complete, valid, empty character-resource snapshot.");
            }

            normalizedCharacterResources = CharacterResourceWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-resource system version is incompatible. Expected '{CharacterResourceSystem.SystemId}@{CharacterResourceSystem.Version}'.");
        }

        SystemVersion[] characterEstateHoldingVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterEstateHoldingSystem.SystemId))
            .ToArray();
        CharacterEstateHoldingWorldSnapshot normalizedCharacterEstateHoldings;
        if (characterEstateHoldingVersions.Length == 1
            && characterEstateHoldingVersions[0].Version == CharacterEstateHoldingSystem.Version)
        {
            if (characterEstateHoldings.ContractVersion
                != CharacterEstateHoldingContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterEstateHoldingSystem.SystemId}@{CharacterEstateHoldingSystem.Version}' but contains character-estate-holding contract {characterEstateHoldings.ContractVersion}.");
            }

            normalizedCharacterEstateHoldings = characterEstateHoldings;
        }
        else if (characterEstateHoldingVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterEstateHoldingSnapshot(characterEstateHoldings))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-estate-holding data must contain a complete, valid, empty character-estate-holding snapshot.");
            }

            normalizedCharacterEstateHoldings = CharacterEstateHoldingWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-estate-holding system version is incompatible. Expected '{CharacterEstateHoldingSystem.SystemId}@{CharacterEstateHoldingSystem.Version}'.");
        }

        SystemVersion[] characterMarriageVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterMarriageSystem.SystemId))
            .ToArray();
        CharacterMarriageWorldSnapshot normalizedCharacterMarriages;
        if (characterMarriageVersions.Length == 1
            && characterMarriageVersions[0].Version == CharacterMarriageSystem.Version)
        {
            if (characterMarriages.ContractVersion != CharacterMarriageContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterMarriageSystem.SystemId}@{CharacterMarriageSystem.Version}' but contains character-marriage contract {characterMarriages.ContractVersion}.");
            }

            normalizedCharacterMarriages = characterMarriages;
        }
        else if (characterMarriageVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterMarriageSnapshot(characterMarriages))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-marriage data must contain a complete, valid, empty character-marriage snapshot.");
            }

            normalizedCharacterMarriages = CharacterMarriageWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-marriage system version is incompatible. Expected '{CharacterMarriageSystem.SystemId}@{CharacterMarriageSystem.Version}'.");
        }

        SystemVersion[] characterGuardianshipVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterGuardianshipSystem.SystemId))
            .ToArray();
        CharacterGuardianshipWorldSnapshot normalizedCharacterGuardianships;
        if (characterGuardianshipVersions.Length == 1
            && characterGuardianshipVersions[0].Version == CharacterGuardianshipSystem.Version)
        {
            if (characterGuardianships.ContractVersion
                != CharacterGuardianshipContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterGuardianshipSystem.SystemId}@{CharacterGuardianshipSystem.Version}' but contains character-guardianship contract {characterGuardianships.ContractVersion}.");
            }

            normalizedCharacterGuardianships = characterGuardianships;
        }
        else if (characterGuardianshipVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterGuardianshipSnapshot(characterGuardianships))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-guardianship data must contain a complete, valid, empty character-guardianship snapshot.");
            }

            normalizedCharacterGuardianships = CharacterGuardianshipWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-guardianship system version is incompatible. Expected '{CharacterGuardianshipSystem.SystemId}@{CharacterGuardianshipSystem.Version}'.");
        }

        SystemVersion[] characterPregnancyVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterPregnancySystem.SystemId))
            .ToArray();
        CharacterPregnancyWorldSnapshot normalizedCharacterPregnancies;
        if (characterPregnancyVersions.Length == 1
            && characterPregnancyVersions[0].Version == CharacterPregnancySystem.Version)
        {
            if (characterPregnancies.ContractVersion
                != CharacterPregnancyContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterPregnancySystem.SystemId}@{CharacterPregnancySystem.Version}' but contains character-pregnancy contract {characterPregnancies.ContractVersion}.");
            }

            normalizedCharacterPregnancies = characterPregnancies;
        }
        else if (characterPregnancyVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterPregnancySnapshot(characterPregnancies))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-pregnancy data must contain a complete, valid, empty character-pregnancy snapshot.");
            }

            normalizedCharacterPregnancies = CharacterPregnancyWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-pregnancy system version is incompatible. Expected '{CharacterPregnancySystem.SystemId}@{CharacterPregnancySystem.Version}'.");
        }

        SystemVersion[] characterSuccessionVersions = versions
            .Where(version => StringComparer.Ordinal.Equals(
                version.SystemId,
                CharacterSuccessionSystem.SystemId))
            .ToArray();
        CharacterSuccessionWorldSnapshot normalizedCharacterSuccessions;
        if (characterSuccessionVersions.Length == 1
            && characterSuccessionVersions[0].Version == CharacterSuccessionSystem.Version)
        {
            if (characterSuccessions.ContractVersion
                != CharacterSuccessionContractVersions.Snapshot)
            {
                throw new SaveCompatibilityException(
                    $"Snapshot declares '{CharacterSuccessionSystem.SystemId}@{CharacterSuccessionSystem.Version}' but contains character-succession contract {characterSuccessions.ContractVersion}.");
            }

            normalizedCharacterSuccessions = characterSuccessions;
        }
        else if (characterSuccessionVersions.Length == 0)
        {
            if (!IsCompleteEmptyCharacterSuccessionSnapshot(characterSuccessions))
            {
                throw new SaveCompatibilityException(
                    "A legacy snapshot without current character-succession data must contain a complete, valid, empty character-succession snapshot.");
            }

            normalizedCharacterSuccessions = CharacterSuccessionWorldSnapshot.Empty;
        }
        else
        {
            throw new SaveCompatibilityException(
                $"Snapshot character-succession system version is incompatible. Expected '{CharacterSuccessionSystem.SystemId}@{CharacterSuccessionSystem.Version}'.");
        }

        return (
            normalizedCharacters,
            normalizedCareers,
            normalizedCharacterResources,
            normalizedCharacterEstateHoldings,
            normalizedCharacterMarriages,
            normalizedCharacterGuardianships,
            normalizedCharacterPregnancies,
            normalizedCharacterSuccessions);
    }

    private static bool IsCompleteEmptyCharacterSnapshot(CharacterWorldSnapshot characters) =>
        characters.ContractVersion is CharacterContractVersions.LegacySnapshot or CharacterContractVersions.Snapshot
        && characters.IdentityDefinitions is { Count: 0 }
        && characters.CharacterDefinitions is { Count: 0 }
        && characters.FamilyDefinitions is { Count: 0 }
        && characters.HouseholdDefinitions is { Count: 0 }
        && characters.CharacterStates is { Count: 0 }
        && characters.FamilyStates is { Count: 0 }
        && characters.HouseholdStates is { Count: 0 };

    private static bool IsCompleteEmptyRelationshipSnapshot(RelationshipWorldSnapshot relationships) =>
        relationships.ContractVersion == RelationshipContractVersions.Snapshot
        && relationships.Subjects is { Count: 0 };

    private static bool IsCompleteEmptyCareerSnapshot(CareerWorldSnapshot careers) =>
        careers.ContractVersion == CareerContractVersions.Snapshot
        && careers.Proposals is { Count: 0 }
        && careers.Retinues is { Count: 0 }
        && careers.RetinueMemberships is { Count: 0 }
        && careers.PatronageBonds is { Count: 0 }
        && careers.Recommendations is { Count: 0 }
        && careers.EmploymentTenures is { Count: 0 }
        && careers.History is { Count: 0 };

    private static bool IsCompleteEmptyCharacterResourceSnapshot(
        CharacterResourceWorldSnapshot characterResources) =>
        characterResources.ContractVersion == CharacterResourceContractVersions.Snapshot
        && characterResources.Accounts is { Count: 0 }
        && characterResources.LedgerEntries is { Count: 0 }
        && characterResources.History is { Count: 0 };

    private static bool IsCompleteEmptyCharacterEstateHoldingSnapshot(
        CharacterEstateHoldingWorldSnapshot characterEstateHoldings) =>
        characterEstateHoldings.ContractVersion
            == CharacterEstateHoldingContractVersions.Snapshot
        && characterEstateHoldings.Holdings is { Count: 0 };

    private static bool IsCompleteEmptyCharacterMarriageSnapshot(
        CharacterMarriageWorldSnapshot characterMarriages) =>
        characterMarriages.ContractVersion == CharacterMarriageContractVersions.Snapshot
        && characterMarriages.Practices is { Count: 0 }
        && characterMarriages.Proposals is { Count: 0 }
        && characterMarriages.Betrothals is { Count: 0 }
        && characterMarriages.Unions is { Count: 0 }
        && characterMarriages.Invitations is { Count: 0 }
        && characterMarriages.RomanceRoutes is { Count: 0 }
        && characterMarriages.History is { Count: 0 };

    private static bool IsCompleteEmptyCharacterGuardianshipSnapshot(
        CharacterGuardianshipWorldSnapshot characterGuardianships) =>
        characterGuardianships.ContractVersion
            == CharacterGuardianshipContractVersions.Snapshot
        && characterGuardianships.Guardianships is { Count: 0 };

    private static bool IsCompleteEmptyCharacterPregnancySnapshot(
        CharacterPregnancyWorldSnapshot characterPregnancies) =>
        characterPregnancies.ContractVersion
            == CharacterPregnancyContractVersions.Snapshot
        && characterPregnancies.ActivePregnancies is { Count: 0 };

    private static bool IsCompleteEmptyCharacterSuccessionSnapshot(
        CharacterSuccessionWorldSnapshot characterSuccessions) =>
        characterSuccessions.ContractVersion
            == CharacterSuccessionContractVersions.Snapshot
        && characterSuccessions.Designations is { Count: 0 }
        && characterSuccessions.History is { Count: 0 }
        && characterSuccessions.Claims is { Count: 0 }
        && characterSuccessions.ClaimHistory is { Count: 0 }
        && characterSuccessions.Supports is { Count: 0 }
        && characterSuccessions.SupportHistory is { Count: 0 };

    private static void ValidatePendingCommands(IReadOnlyList<CampaignCommand> commands)
    {
        if (commands.Select(command => command.CommandId).Distinct().Count() != commands.Count)
        {
            throw new SimulationValidationException("Snapshot contains duplicate pending command IDs.");
        }

        if (commands.Any(command => command.ContractVersion != ContractVersions.CampaignCommand
            || !command.CommandId.IsValid
            || !command.IssuingActor.IsValid
            || !command.IssuedDate.IsValid
            || !Enum.IsDefined(command.Phase)
            || command.Phase is ResolutionPhase.ImperialReview or ResolutionPhase.DiplomaticReview or ResolutionPhase.EspionageReview or ResolutionPhase.CrisisReview or ResolutionPhase.WarReview or ResolutionPhase.Economy
            || command.Payload is EconomyCloseCommandPayload
            || command.Payload is null))
        {
            throw new SimulationValidationException("Snapshot contains an invalid pending command.");
        }

        if (commands.Any(command => command.Payload is CharacterComingOfAgeCommandPayload))
        {
            throw new SimulationValidationException(
                "Snapshot cannot persist internally generated coming-of-age commands as pending work.");
        }

        foreach (CampaignCommand command in commands.Where(
            command => command.Payload is RelationshipActionCommandPayload
                or CharacterActionCommandPayload
                or CharacterResourceActionCommandPayload
                or CharacterMarriageActionCommandPayload
                or CharacterConditionActionCommandPayload
                or CharacterFamilyActionCommandPayload
                or CharacterSuccessionActionCommandPayload
                or CharacterSuccessionClaimActionCommandPayload
                or CharacterSuccessionSupportActionCommandPayload
                or HouseholdDecisionCommandPayload))
        {
            try
            {
                _ = command.Payload switch
                {
                    RelationshipActionCommandPayload => RelationshipWorldState.DeriveEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterActionCommandPayload => CareerIds.DeriveCharacterActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterResourceActionCommandPayload => CharacterResourceIds.DeriveActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterMarriageActionCommandPayload => CharacterMarriageIds.DeriveActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterConditionActionCommandPayload => CharacterConditionIds.DeriveActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterFamilyActionCommandPayload => CharacterFamilyIds.DeriveActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    CharacterSuccessionActionCommandPayload =>
                        CharacterSuccessionIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId),
                    CharacterSuccessionClaimActionCommandPayload =>
                        CharacterSuccessionIds.DeriveClaimActionEventId(
                            command.IssuedDate,
                            command.CommandId),
                    CharacterSuccessionSupportActionCommandPayload =>
                        CharacterSuccessionIds.DeriveSupportActionEventId(
                            command.IssuedDate,
                            command.CommandId),
                    HouseholdDecisionCommandPayload => HouseholdDecisionIds.DeriveActionEventId(
                        command.IssuedDate,
                        command.CommandId),
                    _ => throw new SimulationValidationException(
                        "Snapshot character-domain command payload is unregistered."),
                };
            }
            catch (Exception exception) when (exception is SimulationValidationException
                or ArgumentException)
            {
                throw new SimulationValidationException(
                    $"Snapshot contains a character-domain command with invalid event identity: {exception.Message}");
            }
        }
    }

    private static SyntheticEntitySnapshot CloneEntity(SyntheticEntitySnapshot entity) => entity with
    {
        PendingWork = entity.PendingWork.ToArray(),
    };
}

internal sealed record CharacterConditionAggregatePlan(
    CharacterConditionActionResolvedEventPayload ResolvedPayload,
    CharacterWorldUpdatePlan CharacterPlan,
    CharacterMarriageWorldUpdatePlan MarriagePlan,
    RelationshipWorldUpdatePlan? RelationshipPlan,
    CharacterGuardianshipWorldUpdatePlan? GuardianshipPlan,
    CharacterPregnancyWorldUpdatePlan? PregnancyPlan,
    CharacterCareerWorldUpdatePlan? CareerPlan,
    CharacterResourceWorldUpdatePlan? ResourcePlan = null,
    CharacterEstateHoldingWorldUpdatePlan? EstatePlan = null,
    CharacterSuccessionWorldUpdatePlan? SuccessionPlan = null);

internal sealed record CharacterSuccessionDeathStateEvidence(
    CharacterConditionChange ConditionChange,
    IReadOnlyList<CharacterConditionChange> ReleasedCustodyChanges,
    HouseholdHeadChange? HouseholdHeadChange,
    CharacterMarriageLifecycleChangeSet MarriageChanges,
    IReadOnlyList<CharacterGuardianshipState> EndedGuardianships,
    IReadOnlyList<CharacterPregnancyState> RemovedPregnancies,
    CharacterCareerDeathChangeSet CareerChanges);

internal sealed record CharacterFamilyAggregatePlan(
    CharacterFamilyActionResolvedEventPayload ResolvedPayload,
    CharacterWorldUpdatePlan? CharacterPlan,
    CharacterGuardianshipWorldUpdatePlan? GuardianshipPlan,
    CharacterPregnancyWorldUpdatePlan? PregnancyPlan);

internal sealed record CharacterDeathPreviewAggregatePlan(
    CharacterConditionChange Change,
    CharacterMarriageLifecycleChangeSet MarriageChanges,
    CharacterWorldUpdatePlan CharacterPlan,
    CharacterMarriageWorldUpdatePlan MarriagePlan);

internal sealed record HouseholdDecisionAggregatePlan(
    HouseholdDecisionResolvedEventPayload ResolvedPayload,
    CharacterWorldUpdatePlan CharacterPlan,
    RelationshipWorldUpdatePlan RelationshipPlan);

internal sealed record CharacterMarriageAggregatePlan(
    CharacterMarriageActionResolvedEventPayload ResolvedPayload,
    CharacterMarriageWorldUpdatePlan MarriagePlan,
    RelationshipWorldUpdatePlan? RelationshipPlan);

internal sealed class CommandComparer : IComparer<CampaignCommand>
{
    public static CommandComparer Instance { get; } = new();

    public int Compare(CampaignCommand? left, CampaignCommand? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        int result = left.IssuedDate.CompareTo(right.IssuedDate);
        result = result != 0 ? result : left.Phase.CompareTo(right.Phase);
        result = result != 0 ? result : left.Priority.CompareTo(right.Priority);
        return result != 0 ? result : left.CommandId.CompareTo(right.CommandId);
    }
}
