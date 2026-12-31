namespace Simulation.Core;

public sealed class CampaignSimulation
{
    internal const int DiagnosticLimit = 256;
    private static readonly ResolutionPhase[] OrderedPhases = Enum.GetValues<ResolutionPhase>()
        .Order()
        .ToArray();

    private readonly Queue<CampaignCommand> recentCommands = new(DiagnosticLimit);
    private readonly Queue<CampaignEvent> recentEvents = new(DiagnosticLimit);

    public CampaignSimulation(WorldState world)
    {
        World = world;
    }

    public WorldState World { get; }

    public IReadOnlyList<CampaignCommand> RecentCommands => recentCommands.ToArray();

    public IReadOnlyList<CampaignEvent> RecentEvents => recentEvents.ToArray();

    public CommandValidationResult Submit(CampaignCommand command)
    {
        command = FreezeSeatOrder(command);
        CommandValidationResult validation = ValidateForSubmission(command);
        CampaignCommand validated = command with { Validation = validation };
        if (validation.IsValid || CanRetainRejection(command)) AddBounded(recentCommands, validated);
        if (validation.IsValid)
        {
            World.Enqueue(validated);
        }

        return validation;
    }

    // Queued routes and claims may outlive the caller's editable selection.
    internal static CampaignCommand FreezeSeatOrder(CampaignCommand command) => command.Payload switch
    {
        MovementOrderPayload { PlannedRouteIds: not null } m => command with
        {
            Payload = m with { PlannedRouteIds = Array.AsReadOnly(m.PlannedRouteIds.ToArray()) },
        },
        SupplyOrderPayload { RouteIds: not null } s => command with
        {
            Payload = s with { RouteIds = Array.AsReadOnly(s.RouteIds.ToArray()) },
        },
        ChangeControlCommandPayload { Claims: not null } c => command with
        {
            Payload = c with { Claims = Array.AsReadOnly(c.Claims.ToArray()) },
        },
        _ => command,
    };

    // A default value-type ID has no JSON representation accepted by EntityId.
    // Return the validation error but keep that malformed input out of the save.
    private static bool CanRetainRejection(CampaignCommand command) =>
        command.CommandId.IsValid && command.IssuingActor.IsValid && command.IssuedDate.IsValid
        && command.Payload switch
        {
            MovementOrderPayload m => m.ArmyId.IsValid && m.Departure.IsValid
                && m.PlannedRouteIds is not null && m.PlannedRouteIds.All(id => id.IsValid),
            RetreatOrderPayload r => r.ArmyId.IsValid && r.PreferredStopId.IsValid,
            ChangeControlCommandPayload c => c.StopId.IsValid && c.ControllerId is not { IsValid: false }
                && c.LegalAppointeeId is not { IsValid: false } && c.Claims is not null
                && c.Claims.All(x => x is not null && x.ClaimantId.IsValid),
            SupplyOrderPayload s => s.FactionId.IsValid && s.SourceStopId.IsValid && s.DestinationStopId.IsValid
                && s.RouteIds is not null && s.RouteIds.All(id => id.IsValid),
            EconomyCloseCommandPayload close => close.Period.Date.IsValid,
            ArmyOrganizationCommandPayload move => move.ArmyId.IsValid && move.FactionId.IsValid
                && move.FromContingentId.IsValid && move.ToContingentId.IsValid && move.UnitId.IsValid
                && move.ExchangeUnitId is not { IsValid: false },
            TrainingCommandPayload train => train.ArmyId.IsValid && train.FactionId.IsValid
                && train.LocalityId.IsValid && train.GeneralId.IsValid && train.TypeId.IsValid
                && train.TargetId is not { IsValid: false },
            LevyCommandPayload levy => levy.FactionId.IsValid && levy.LocalityId.IsValid,
            StudyCommandPayload study => study.OwnerId.IsValid && study.NodeId.IsValid,
            ConstructionCommandPayload c => c.FactionId.IsValid && c.LocalityId.IsValid
                && c.ProjectId is not { IsValid: false },
            AdministrationCommandPayload a => a.FactionId.IsValid && a.LocalityId.IsValid
                && a.NomineeId is not { IsValid: false },
            EconomicPolicyCommandPayload policy => policy.LocalityId.IsValid && policy.FactionId.IsValid,
            PopulationCommandPayload p => p.FactionId.IsValid && p.LocalityId.IsValid && p.GroupId.IsValid
                && p.DestinationId is not { IsValid: false } && p.RouteId is not { IsValid: false },
            _ => true,
        };

    public IReadOnlyList<CampaignEvent> ResolveTurn() => ResolveTurn([]);

    public IReadOnlyList<CampaignEvent> ResolveTurn(IEnumerable<CampaignEvent> backgroundEvents)
    {
        CampaignEvent[] proposed = backgroundEvents.ToArray();
        CampaignDate[] turnDays = World.Calendar.CurrentTurnDays().ToArray();
        if (proposed.Any(campaignEvent => campaignEvent.Phase != ResolutionPhase.BackgroundCommit
            || !turnDays.Contains(campaignEvent.ResolutionDate)))
        {
            throw new SimulationValidationException(
                "Background events must target the BackgroundCommit phase of the current turn.");
        }

        if (proposed.Any(e => World.Population.NeedsRegisteredSource(e.Payload) || World.Training.TracksMovement(e.Payload)
            || e.Payload is EconomyClosedEventPayload or EconomicPolicySetEventPayload
                or AdministrationDecidedEventPayload or ConstructionDecidedEventPayload or ResearchAdvancedEventPayload
                or LevyDecidedEventPayload or ArmyReorganizedEventPayload or TrainingDecidedEventPayload))
        {
            throw new SimulationValidationException("A background result cannot replace a registered campaign decision.");
        }

        List<CampaignEvent> resolved = [];
        foreach (CampaignDate date in turnDays)
        {
            foreach (ResolutionPhase phase in OrderedPhases)
            {
                // A seat can still change hands in BackgroundCommit or EndOfDay.
                // Keep the final review after all external decisions, including maximum priority.
                if (phase == ResolutionPhase.ImperialReview && World.Imperial.Institution?.Pending is null)
                {
                    continue;
                }
                if (phase == ResolutionPhase.Economy && (date != turnDays[^1] || !World.Economy.Enabled))
                {
                    continue;
                }
                CampaignCommand[] generatedCommands = phase switch
                {
                    ResolutionPhase.Systems => World.PlanCharacterComingOfAgeCommands(date)
                        .Concat(World.Imperial.PlanAudits(date, phase)).ToArray(),
                    ResolutionPhase.ImperialReview => World.Imperial.PlanAudits(date, phase).ToArray(),
                    ResolutionPhase.DiplomaticReview => World.Diplomacy.PlanReviews(date),
                    ResolutionPhase.EspionageReview => World.Espionage.PlanReviews(date),
                    ResolutionPhase.CrisisReview => World.Crises.PlanReviews(date, World.Courts),
                    ResolutionPhase.WarReview => World.Wars.PlanReviews(date),
                    ResolutionPhase.Economy => [World.Economy.CloseOrder(date)],
                    _ => [],
                };
                foreach (CampaignCommand generated in generatedCommands)
                {
                    AddBounded(recentCommands, generated);
                }

                IEnumerable<PendingResolution> commandResolutions = World.DequeueCommandsFor(date, phase)
                    .Select(command => new PendingResolution(
                        command.Priority,
                        GetEventId(command),
                        command,
                        null));
                IEnumerable<PendingResolution> generatedCommandResolutions = generatedCommands
                    .Select(command => new PendingResolution(
                        command.Priority,
                        GetEventId(command),
                        command,
                        null));
                IEnumerable<PendingResolution> backgroundResolutions = phase == ResolutionPhase.BackgroundCommit
                    ? proposed.Where(campaignEvent => campaignEvent.ResolutionDate == date)
                        .Select(campaignEvent => new PendingResolution(
                            campaignEvent.Priority,
                            campaignEvent.EventId,
                            null,
                            campaignEvent))
                    : [];
                IEnumerable<PendingResolution> geographicResolutions = phase == ResolutionPhase.Systems
                    ? World.PlanGeographicEvents(date)
                        .Select(campaignEvent => new PendingResolution(
                            campaignEvent.Priority,
                            campaignEvent.EventId,
                            null,
                            campaignEvent))
                    : [];
                PendingResolution[] phaseResolutions = commandResolutions
                    .Concat(generatedCommandResolutions)
                    .Concat(backgroundResolutions)
                    .Concat(geographicResolutions)
                    .OrderBy(item => item.Priority)
                    .ThenBy(item => item.EventId)
                    .ToArray();
                foreach (PendingResolution pending in phaseResolutions)
                {
                    CampaignEvent campaignEvent = pending.Command is not null
                        ? Resolve(pending.Command, date, phase)
                        : pending.BackgroundEvent!;
                    World.Apply(campaignEvent);
                    AddBounded(recentEvents, campaignEvent);
                    resolved.Add(campaignEvent);
                }
            }
        }

        World.AdvanceCalendar();
        return resolved;
    }

    private CommandValidationResult ValidateForSubmission(CampaignCommand command)
    {
        List<ValidationIssue> issues = [];
        if (!command.CommandId.IsValid)
        {
            issues.Add(new("invalid_command_id", "Command ID is invalid."));
        }

        if (!command.IssuingActor.IsValid)
        {
            issues.Add(new("invalid_actor_id", "Issuing actor ID is invalid."));
        }

        if (command.CommandId.IsValid && command.CommandId.Value.StartsWith(DiplomaticSystem.ReviewPrefix, StringComparison.Ordinal))
        {
            issues.Add(new("reserved_command_id", "Diplomatic review command IDs are reserved."));
        }

        if (command.CommandId.IsValid && command.CommandId.Value.StartsWith(WarSystem.ReviewPrefix, StringComparison.Ordinal))
        {
            issues.Add(new("reserved_command_id", "War review command IDs are reserved."));
        }

        if (command.CommandId.IsValid && command.CommandId.Value.StartsWith(CrisisSystem.ReviewPrefix, StringComparison.Ordinal))
        {
            issues.Add(new("reserved_command_id", "Crisis review command IDs are reserved."));
        }

        if (command.CommandId.IsValid && command.CommandId.Value.StartsWith(EspionageSystem.ReviewPrefix, StringComparison.Ordinal))
        {
            issues.Add(new("reserved_command_id", "Spy review command IDs are reserved."));
        }

        if (World.ContainsCommand(command.CommandId))
        {
            issues.Add(new("duplicate_command_id", $"Command ID '{command.CommandId}' is already pending."));
        }

        if (command.ContractVersion != ContractVersions.CampaignCommand)
        {
            issues.Add(new("unsupported_contract", $"Command contract version {command.ContractVersion} is unsupported."));
        }

        if (!command.IssuedDate.IsValid)
        {
            issues.Add(new("invalid_date", "Command date is invalid."));
        }
        else if (command.IssuedDate.CompareTo(World.Calendar.Date) < 0)
        {
            issues.Add(new("date_in_past", "Command date precedes the authoritative calendar."));
        }

        if (!Enum.IsDefined(command.Phase))
        {
            issues.Add(new("unregistered_phase", $"Resolution phase '{command.Phase}' is not registered."));
        }

        if (command.Phase == ResolutionPhase.Economy
            || command.CommandId.IsValid && command.CommandId.Value.StartsWith(EconomySystem.Prefix, StringComparison.Ordinal))
        {
            issues.Add(new("reserved_economy_close", "Only the system can close an economic period."));
        }

        if (command.Phase == ResolutionPhase.WarReview)
        {
            issues.Add(new("reserved_phase", "War review is a system-only phase."));
        }

        if (command.Phase == ResolutionPhase.CrisisReview)
        {
            issues.Add(new("reserved_phase", "Crisis review is a system-only phase."));
        }

        if (command.Phase == ResolutionPhase.EspionageReview)
        {
            issues.Add(new("reserved_phase", "Espionage review is a system-only phase."));
        }

        if (command.Phase == ResolutionPhase.DiplomaticReview)
        {
            issues.Add(new("reserved_phase", "Treaty review is a system-only phase."));
        }

        if (command.Phase == ResolutionPhase.ImperialReview)
        {
            issues.Add(new("reserved_phase", "Imperial review is a system-only phase."));
        }

        if (!IsActorAvailable(command))
        {
            issues.Add(new("unknown_actor", $"Issuing actor '{command.IssuingActor}' does not exist."));
        }

        switch (command.Payload)
        {
            case AdjustResourcesCommandPayload adjustment:
                ValidateAdjustment(adjustment, issues);
                break;
            case ChangeSimulationTierCommandPayload transition:
                if (!World.TryGetEntity(transition.Target, out _))
                {
                    issues.Add(new("unknown_target", $"Tier target '{transition.Target}' does not exist."));
                }

                break;
            case MovementOrderPayload movement:
                if (movement.Departure != command.IssuedDate || command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new("movement_departure", "Movement departure must equal the command date in the Commands phase."));
                }

                AddIssues(World.Geography.ValidateMovementOrder(movement), issues);
                break;
            case RetreatOrderPayload retreat:
                if (World.Training.TracksArmy(retreat.ArmyId) && command.Phase != ResolutionPhase.Commands)
                    issues.Add(new("retreat_phase", "A tracked army must retreat in the Commands phase."));
                AddIssues(World.Geography.ValidateRetreatOrder(retreat), issues);
                break;
            case SupplyOrderPayload supply:
                AddIssues(World.Geography.ValidateSupplyOrder(supply), issues);
                if (command.IssuedDate.IsValid && World.Espionage.IsDepotDisrupted(supply.SourceStopId, command.IssuedDate))
                {
                    issues.Add(new("disrupted_depot", "This depot cannot dispatch supplies on that day."));
                }
                break;
            case ChangeControlCommandPayload control:
                AddIssues(World.Geography.ValidateControlChange(control), issues);
                break;
            case EconomyCloseCommandPayload:
                issues.Add(new("system_generated_command", "Economic periods close automatically."));
                break;
            case ArmyOrganizationCommandPayload assignment:
                try
                {
                    _ = World.Armies.Plan(command, assignment);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_army_organization", "This army assignment is unavailable."));
                }
                break;
            case TrainingCommandPayload training:
                try
                {
                    _ = World.Training.Plan(command, training);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_training", "This training order is unavailable."));
                }
                break;
            case LevyCommandPayload levy:
                try
                {
                    _ = World.Levies.Plan(command, levy);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_levy", "This levy order is unavailable."));
                }
                break;
            case StudyCommandPayload study:
                try
                {
                    _ = World.Progression.Plan(command, study);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_study", "This research session is unavailable."));
                }
                break;
            case ConstructionCommandPayload construction:
                try
                {
                    _ = World.Construction.Plan(command, construction);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_construction", "This public works order is unavailable."));
                }
                break;
            case AdministrationCommandPayload administration:
                try
                {
                    _ = World.Administration.Plan(command, administration);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_administration", "This administrative decision is unavailable."));
                }
                break;
            case EconomicPolicyCommandPayload policy:
                try
                {
                    _ = World.Economy.PlanPolicy(command, policy);
                }
                catch (SimulationValidationException)
                {
                    issues.Add(new("invalid_economic_policy", "This economic policy is unavailable."));
                }
                break;
            case PopulationCommandPayload movement:
                try
                {
                    _ = World.Population.Plan(command, movement);
                }
                catch (SimulationValidationException)
                {
                    // Reject guesses about another ruler's seats and household IDs uniformly.
                    issues.Add(new("invalid_population_action", "This household order is unavailable."));
                }
                break;
            case WarCommandPayload war:
                if (command.Phase != ResolutionPhase.Commands || war.Action == WarAction.Review)
                {
                    issues.Add(new("war_phase", "War reviews are reserved for automatic decisions."));
                }
                else if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Wars.Plan(command, war);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_war_action", exception.Message));
                    }
                }
                break;
            case CrisisCommandPayload crisis:
                if (command.Phase != ResolutionPhase.Commands || crisis.Action == CrisisAction.Review)
                {
                    issues.Add(new("crisis_phase", "Crisis reviews are reserved for automatic decisions."));
                }
                else if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Crises.Plan(command, crisis, World.Courts, World.Imperial);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_crisis_action", exception.Message));
                    }
                }
                break;
            case EspionageCommandPayload spy:
                if (command.Phase != ResolutionPhase.Commands || spy.Action == SpyAction.Review)
                {
                    issues.Add(new("espionage_phase", "Spy reviews are reserved for automatic decisions."));
                }
                else if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Espionage.Plan(command, spy);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_espionage_action", exception.Message));
                    }
                }
                break;
            case DiplomaticCommandPayload diplomatic:
                if (command.Phase != ResolutionPhase.Commands || diplomatic.Action == DiplomaticAction.Review)
                {
                    issues.Add(new("diplomatic_phase", "Treaty review is reserved for automatic decisions."));
                }
                else if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Diplomacy.Plan(command, diplomatic);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_diplomatic_action", exception.Message));
                    }
                }
                break;
            case ImperialCommandPayload imperial:
                if (command.Phase != ResolutionPhase.Commands || imperial.Action == ImperialAction.Audit)
                {
                    issues.Add(new("imperial_phase", "Imperial review is reserved for automatic system decisions."));
                }
                else if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Imperial.Plan(command.IssuingActor, imperial, command.CommandId, command.IssuedDate);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_imperial_action", exception.Message));
                    }
                }
                break;
            case CourtDecisionCommandPayload court:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new("court_phase", "Court decisions require the Commands phase."));
                }
                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Courts.Plan(command.IssuingActor, court, command.CommandId, command.IssuedDate);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_court_decision", exception.Message));
                    }
                }
                break;
            case SubfactionDecisionCommandPayload decision:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new("subfaction_phase", "Subfaction decisions require the Commands phase."));
                }

                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.SubfactionGovernance.Plan(command.IssuingActor, decision, command.CommandId, command.IssuedDate);
                        World.Courts.ValidateAllocation(decision);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_subfaction_decision", exception.Message));
                    }
                }
                break;
            case PoliticalServiceCommandPayload service:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new("political_service_phase", "Service actions require the Commands phase."));
                }

                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = World.Politics.Plan(command.IssuingActor, service, command.CommandId, command.IssuedDate);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_political_service", exception.Message));
                    }
                }
                break;
            case RelationshipActionCommandPayload relationship:
                AddIssues(
                    World.Relationships.ValidateAction(
                        command.IssuingActor,
                        relationship,
                        command.IssuedDate,
                        World.Calendar.TurnIndex),
                    issues);
                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = RelationshipWorldState.DeriveEventId(command.IssuedDate, command.CommandId);
                    }
                    catch (SimulationValidationException exception)
                    {
                        issues.Add(new("invalid_event_id", exception.Message));
                    }
                }

                break;
            case CharacterActionCommandPayload characterAction:
                CommandValidationResult careerValidation = World.Careers.ValidateAction(
                    command.IssuingActor,
                    characterAction,
                    command.IssuedDate,
                    World.Calendar.TurnIndex);
                AddIssues(careerValidation, issues);
                if (careerValidation.IsValid
                    && command.CommandId.IsValid
                    && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CareerIds.DeriveCharacterActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        CharacterActionResolvedEventPayload planned = World.Careers.PlanAction(
                            command.IssuingActor,
                            characterAction,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId,
                            characterAction.RelationshipMemoryConsequences);
                        _ = World.Relationships.PrepareCharacterActionConsequences(
                            planned,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            eventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_action", exception.Message));
                    }
                }

                break;
            case CharacterResourceActionCommandPayload resourceAction:
                CommandValidationResult resourceValidation = World.CharacterResources.ValidateAction(
                    command.IssuingActor,
                    resourceAction,
                    command.IssuedDate,
                    World.Calendar.TurnIndex);
                AddIssues(resourceValidation, issues);
                if (resourceValidation.IsValid
                    && command.CommandId.IsValid
                    && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CharacterResourceIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        _ = World.CharacterResources.PlanAction(
                            command.IssuingActor,
                            resourceAction,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_resource_action", exception.Message));
                    }
                }

                break;
            case CharacterMarriageActionCommandPayload marriageAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_marriage_phase",
                        "Character-marriage actions must resolve in the Commands phase."));
                }

                CommandValidationResult marriageValidation =
                    World.CharacterMarriages.ValidateAction(
                        command.IssuingActor,
                        marriageAction,
                        command.IssuedDate,
                        World.Calendar.TurnIndex);
                AddIssues(marriageValidation, issues);
                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        _ = CharacterMarriageIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_marriage_action", exception.Message));
                    }
                }

                break;
            case CharacterConditionActionCommandPayload conditionAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_condition_phase",
                        "Character-condition actions must resolve in the Commands phase."));
                }

                if (command.IssuingActor != CharacterConditionSystem.AuthoritativeActorId)
                {
                    issues.Add(new(
                        "character_condition_authority",
                        "Character-condition actions require the reserved authoritative simulation actor."));
                }

                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CharacterConditionIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        if (command.IssuingActor == CharacterConditionSystem.AuthoritativeActorId)
                        {
                            _ = World.PrepareCharacterConditionAction(
                                command.IssuingActor,
                                conditionAction,
                                command.IssuedDate,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                eventId);
                        }
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_condition_action", exception.Message));
                    }
                }

                break;
            case CharacterFamilyActionCommandPayload familyAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_family_phase",
                        "Character-family actions must resolve in the Commands phase."));
                }

                if (command.IssuingActor != CharacterFamilySystem.AuthoritativeActorId)
                {
                    issues.Add(new(
                        "character_family_authority",
                        "Character-family actions require the reserved authoritative simulation actor."));
                }

                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CharacterFamilyIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        if (command.IssuingActor == CharacterFamilySystem.AuthoritativeActorId)
                        {
                            _ = World.PrepareCharacterFamilyAction(
                                command.IssuingActor,
                                familyAction,
                                command.IssuedDate,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                eventId);
                        }
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_family_action", exception.Message));
                    }
                }

                break;
            case CharacterSuccessionActionCommandPayload successionAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_succession_phase",
                        "Character-succession actions must resolve in the Commands phase."));
                }

                CommandValidationResult successionValidation =
                    World.CharacterSuccessions.ValidateAction(
                        command.IssuingActor,
                        successionAction,
                        command.IssuedDate,
                        World.Calendar.TurnIndex);
                AddIssues(successionValidation, issues);
                if (successionValidation.IsValid
                    && command.CommandId.IsValid
                    && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CharacterSuccessionIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        _ = World.CharacterSuccessions.PlanAction(
                            command.IssuingActor,
                            successionAction,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_character_succession_action", exception.Message));
                    }
                }

                break;
            case CharacterSuccessionClaimActionCommandPayload successionClaimAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_succession_claim_phase",
                        "Character-succession claim actions must resolve in the Commands phase."));
                }

                CommandValidationResult successionClaimValidation =
                    World.CharacterSuccessions.ValidateClaimAction(
                        command.IssuingActor,
                        successionClaimAction,
                        command.IssuedDate,
                        World.Calendar.TurnIndex);
                AddIssues(successionClaimValidation, issues);
                if (successionClaimValidation.IsValid
                    && command.CommandId.IsValid
                    && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = CharacterSuccessionIds.DeriveClaimActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        _ = World.CharacterSuccessions.PlanClaimAction(
                            command.IssuingActor,
                            successionClaimAction,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new(
                            "invalid_character_succession_claim_action",
                            exception.Message));
                    }
                }

                break;
            case CharacterSuccessionSupportActionCommandPayload successionSupportAction:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "character_succession_support_phase",
                        "Character-succession support actions must resolve in the Commands phase."));
                }

                CommandValidationResult successionSupportValidation =
                    World.CharacterSuccessions.ValidateSupportAction(
                        command.IssuingActor,
                        successionSupportAction,
                        command.IssuedDate,
                        World.Calendar.TurnIndex);
                AddIssues(successionSupportValidation, issues);
                if (successionSupportValidation.IsValid
                    && command.CommandId.IsValid
                    && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId =
                            CharacterSuccessionIds.DeriveSupportActionEventId(
                                command.IssuedDate,
                                command.CommandId);
                        _ = World.CharacterSuccessions.PlanSupportAction(
                            command.IssuingActor,
                            successionSupportAction,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId);
                    }
                    catch (Exception exception) when (exception
                        is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new(
                            "invalid_character_succession_support_action",
                            exception.Message));
                    }
                }

                break;
            case HouseholdDecisionCommandPayload householdDecision:
                if (command.Phase != ResolutionPhase.Commands)
                {
                    issues.Add(new(
                        "household_decision_phase",
                        "Household decisions must resolve in the Commands phase."));
                }

                if (command.CommandId.IsValid && command.IssuedDate.IsValid)
                {
                    try
                    {
                        EntityId eventId = HouseholdDecisionIds.DeriveActionEventId(
                            command.IssuedDate,
                            command.CommandId);
                        _ = World.PrepareHouseholdDecision(
                            command.IssuingActor,
                            householdDecision,
                            command.IssuedDate,
                            World.Calendar.TurnIndex,
                            command.CommandId,
                            eventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        issues.Add(new("invalid_household_decision", exception.Message));
                    }
                }

                break;
            case CharacterComingOfAgeCommandPayload:
                issues.Add(new(
                    "system_generated_command",
                    "Coming-of-age commands are generated internally and cannot be submitted externally."));
                break;
            default:
                issues.Add(new("unregistered_payload", $"Command payload '{command.Payload?.GetType().Name ?? "null"}' is not registered."));
                break;
        }

        return issues.Count == 0 ? CommandValidationResult.Valid : new(false, issues);
    }

    private void ValidateAdjustment(AdjustResourcesCommandPayload adjustment, ICollection<ValidationIssue> issues)
    {
        if (!World.TryGetEntity(adjustment.Target, out SyntheticEntitySnapshot? entity))
        {
            issues.Add(new("unknown_target", $"Resource target '{adjustment.Target}' does not exist."));
            return;
        }

        try
        {
            if (checked(entity.People + adjustment.PeopleDelta) < 0
                || checked(entity.Food + adjustment.FoodDelta) < 0
                || checked(entity.Gold + adjustment.GoldDelta) < 0)
            {
                issues.Add(new("conservation_underflow", "Resource adjustment would produce a negative value."));
            }
        }
        catch (OverflowException)
        {
            issues.Add(new("numeric_overflow", "Resource adjustment exceeds the supported integer range."));
        }
    }

    private CampaignEvent Resolve(CampaignCommand command, CampaignDate date, ResolutionPhase phase)
    {
        ICampaignEventPayload payload;
        EntityId[] affected;

        if (!IsActorAvailable(command))
        {
            payload = new CommandCancelledEventPayload("actor_unavailable", $"Actor '{command.IssuingActor}' is unavailable at resolution.");
            affected = [];
        }
        else
        {
            switch (command.Payload)
            {
                case AdjustResourcesCommandPayload adjustment:
                    List<ValidationIssue> adjustmentIssues = [];
                    ValidateAdjustment(adjustment, adjustmentIssues);
                    if (adjustmentIssues.Count > 0)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            string.Join("; ", adjustmentIssues.Select(issue => issue.Message)));
                        affected = [];
                        break;
                    }

                    payload = new ResourcesAdjustedEventPayload(
                        adjustment.Target,
                        adjustment.PeopleDelta,
                        adjustment.FoodDelta,
                        adjustment.GoldDelta);
                    affected = [adjustment.Target];
                    break;
                case ChangeSimulationTierCommandPayload transition:
                    if (!World.TryGetEntity(transition.Target, out SyntheticEntitySnapshot? entity))
                    {
                        payload = new CommandCancelledEventPayload("target_unavailable", $"Target '{transition.Target}' is unavailable at resolution.");
                        affected = [];
                        break;
                    }

                    ConservationLedger ledger = ConservationLedger.From(entity);
                    payload = new SimulationTierChangedEventPayload(
                        transition.Target,
                        entity.Tier,
                        transition.Tier,
                        ledger,
                        ledger);
                    affected = [transition.Target];
                    break;
                case MovementOrderPayload movement:
                    if (!World.Geography.ValidateMovementOrder(movement).IsValid)
                    {
                        payload = new CommandCancelledEventPayload("movement_invalidated", "The route is no longer available.");
                        affected = [];
                        break;
                    }
                    payload = World.Geography.PlanMovementOrder(movement);
                    affected = [movement.ArmyId];
                    break;
                case RetreatOrderPayload retreat:
                    if (!World.Geography.ValidateRetreatOrder(retreat).IsValid)
                    {
                        payload = new CommandCancelledEventPayload("retreat_invalidated", "The retreat is no longer available.");
                        affected = [];
                        break;
                    }
                    payload = World.Geography.PlanRetreat(retreat);
                    affected = [retreat.ArmyId, retreat.PreferredStopId];
                    break;
                case SupplyOrderPayload supply:
                    // Pre-38 saves may contain an accepted loop. Do not debit and
                    // credit the same store from two copies of its opening balance.
                    if (supply.SourceStopId == supply.DestinationStopId)
                    {
                        payload = new CommandCancelledEventPayload("supply_loop", "Source and destination are the same store.");
                        affected = [];
                        break;
                    }
                    if (!World.Geography.ValidateSupplyOrder(supply).IsValid)
                    {
                        payload = new CommandCancelledEventPayload("supply_invalidated", "This shipment can no longer travel.");
                        affected = [];
                        break;
                    }
                    if (World.Espionage.IsDepotDisrupted(supply.SourceStopId, date))
                    {
                        payload = new CommandCancelledEventPayload("disrupted_depot", "The depot cannot dispatch supplies.");
                        affected = [];
                        break;
                    }
                    payload = World.Geography.PlanSupplyTransfer(supply, date);
                    affected = supply.RouteIds
                        .Append(supply.SourceStopId)
                        .Append(supply.DestinationStopId)
                        .Distinct()
                        .Order()
                        .ToArray();
                    break;
                case ChangeControlCommandPayload control:
                    payload = World.Geography.PlanControlChange(control);
                    affected = [control.StopId];
                    break;
                case EconomyCloseCommandPayload close:
                    payload = World.Economy.PlanClose(close);
                    affected = World.Economy.AffectedLocalities();
                    break;
                case ArmyOrganizationCommandPayload assignment:
                    try
                    {
                        var decision = World.Armies.Plan(command, assignment);
                        payload = decision;
                        affected = ArmyWorldState.AffectedIds(decision);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The assignment is no longer valid.");
                        affected = [];
                    }
                    break;
                case TrainingCommandPayload training:
                    try
                    {
                        var decision = World.Training.Plan(command, training);
                        payload = decision;
                        affected = TrainingWorldState.AffectedIds(decision);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The training order is no longer valid.");
                        affected = [];
                    }
                    break;
                case LevyCommandPayload levy:
                    try
                    {
                        var decision = World.Levies.Plan(command, levy);
                        payload = decision;
                        affected = LevyWorldState.AffectedIds(decision);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The levy order is no longer valid.");
                        affected = [];
                    }
                    break;
                case StudyCommandPayload study:
                    try
                    {
                        var advance = World.Progression.Plan(command, study);
                        payload = advance;
                        affected = ProgressionWorldState.AffectedIds(advance);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The study order is no longer valid.");
                        affected = [];
                    }
                    break;
                case ConstructionCommandPayload construction:
                    try
                    {
                        var decision = World.Construction.Plan(command, construction);
                        payload = decision;
                        affected = ConstructionWorldState.AffectedIds(decision);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The construction order is no longer valid.");
                        affected = [];
                    }
                    break;
                case AdministrationCommandPayload administration:
                    try
                    {
                        var decision = World.Administration.Plan(command, administration);
                        payload = decision;
                        affected = AdministrationWorldState.AffectedIds(decision);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The administrative mandate has changed.");
                        affected = [];
                    }
                    break;
                case EconomicPolicyCommandPayload policy:
                    try
                    {
                        payload = World.Economy.PlanPolicy(command, policy);
                        affected = EconomyWorldState.AffectedIds((EconomicPolicySetEventPayload)payload);
                    }
                    catch (SimulationValidationException)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", "The economic policy is no longer available.");
                        affected = [];
                    }
                    break;
                case PopulationCommandPayload movement:
                    try
                    {
                        var outcome = World.Population.Plan(command, movement);
                        payload = outcome;
                        affected = PopulationWorldState.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case WarCommandPayload war:
                    try
                    {
                        var outcome = World.Wars.Plan(command, war);
                        payload = outcome;
                        affected = WarWorldState.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception) when (war.Action != WarAction.Review)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case CrisisCommandPayload crisis:
                    try
                    {
                        var outcome = World.Crises.Plan(command, crisis, World.Courts, World.Imperial);
                        payload = outcome;
                        affected = CrisisWorldState.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception) when (crisis.Action != CrisisAction.Review)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case EspionageCommandPayload spy:
                    try
                    {
                        var outcome = World.Espionage.Plan(command, spy);
                        payload = outcome;
                        affected = EspionageWorldState.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception) when (spy.Action != SpyAction.Review)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case DiplomaticCommandPayload diplomatic:
                    try
                    {
                        var outcome = World.Diplomacy.Plan(command, diplomatic);
                        payload = outcome;
                        affected = World.Diplomacy.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception) when (diplomatic.Action != DiplomaticAction.Review)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case ImperialCommandPayload imperial:
                    try
                    {
                        var outcome = World.Imperial.Plan(command.IssuingActor, imperial, command.CommandId, date, phase);
                        payload = outcome;
                        affected = World.Imperial.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case CourtDecisionCommandPayload court:
                    try
                    {
                        var outcome = World.Courts.Plan(command.IssuingActor, court, command.CommandId, date);
                        payload = outcome;
                        affected = World.Courts.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case SubfactionDecisionCommandPayload decision:
                    try
                    {
                        var outcome = World.SubfactionGovernance.Plan(command.IssuingActor, decision, command.CommandId, date);
                        World.Courts.ValidateAllocation(decision);
                        payload = outcome;
                        affected = World.SubfactionGovernance.AffectedIds(outcome);
                    }
                    catch (SimulationValidationException exception)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case PoliticalServiceCommandPayload service:
                    try
                    {
                        payload = World.Politics.Plan(command.IssuingActor, service, command.CommandId, date);
                        affected = World.Politics.AffectedIds(service);
                    }
                    catch (SimulationValidationException exception)
                    {
                        payload = new CommandCancelledEventPayload("command_invalidated", exception.Message);
                        affected = [];
                    }
                    break;
                case RelationshipActionCommandPayload relationship:
                    CommandValidationResult relationshipValidation = World.Relationships.ValidateAction(
                        command.IssuingActor,
                        relationship,
                        date,
                        World.Calendar.TurnIndex);
                    if (!relationshipValidation.IsValid)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            string.Join("; ", relationshipValidation.Issues.Select(issue => issue.Message)));
                        affected = [];
                        break;
                    }

                    EntityId eventId = GetEventId(command);
                    RelationshipActionResolvedEventPayload resolvedRelationship = World.Relationships.PlanAction(
                        command.IssuingActor,
                        relationship,
                        date,
                        World.Calendar.TurnIndex,
                        command.CommandId,
                        eventId);
                    payload = resolvedRelationship;
                    affected =
                    [
                        resolvedRelationship.SubjectCharacterId,
                        resolvedRelationship.TargetCharacterId,
                        resolvedRelationship.RelationshipId,
                        resolvedRelationship.Memory.MemoryId,
                    ];
                    break;
                case CharacterActionCommandPayload characterAction:
                    try
                    {
                        EntityId characterEventId = GetEventId(command);
                        CharacterActionResolvedEventPayload resolvedCharacterAction =
                            World.Careers.PlanAction(
                                command.IssuingActor,
                                characterAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                characterEventId,
                                characterAction.RelationshipMemoryConsequences);
                        _ = World.Relationships.PrepareCharacterActionConsequences(
                            resolvedCharacterAction,
                            date,
                            World.Calendar.TurnIndex,
                            characterEventId);
                        payload = resolvedCharacterAction;
                        affected = WorldState.GetCharacterActionAffectedIds(
                            resolvedCharacterAction,
                            characterEventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterResourceActionCommandPayload resourceAction:
                    try
                    {
                        EntityId resourceEventId = GetEventId(command);
                        CharacterResourceActionResolvedEventPayload resolvedResourceAction =
                            World.CharacterResources.PlanAction(
                                command.IssuingActor,
                                resourceAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                resourceEventId);
                        payload = resolvedResourceAction;
                        affected = WorldState.GetCharacterResourceActionAffectedIds(
                            resolvedResourceAction);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterMarriageActionCommandPayload marriageAction:
                    try
                    {
                        EntityId marriageEventId = GetEventId(command);
                        CharacterMarriageAggregatePlan aggregate =
                            World.PrepareCharacterMarriageAction(
                                command.IssuingActor,
                                marriageAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                marriageEventId);
                        payload = aggregate.ResolvedPayload;
                        affected = WorldState.GetCharacterMarriageActionAffectedIds(
                            aggregate.ResolvedPayload,
                            marriageEventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterConditionActionCommandPayload conditionAction:
                    try
                    {
                        EntityId conditionEventId = GetEventId(command);
                        CharacterConditionAggregatePlan aggregate =
                            World.PrepareCharacterConditionAction(
                                command.IssuingActor,
                                conditionAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                conditionEventId);
                        payload = aggregate.ResolvedPayload;
                        affected = WorldState.GetCharacterConditionActionAffectedIds(
                            aggregate.ResolvedPayload,
                            conditionEventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterFamilyActionCommandPayload familyAction:
                    try
                    {
                        EntityId familyEventId = GetEventId(command);
                        CharacterFamilyAggregatePlan aggregate =
                            World.PrepareCharacterFamilyAction(
                                command.IssuingActor,
                                familyAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                familyEventId);
                        payload = aggregate.ResolvedPayload;
                        affected = WorldState.GetCharacterFamilyActionAffectedIds(
                            aggregate.ResolvedPayload);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case HouseholdDecisionCommandPayload householdDecision:
                    try
                    {
                        EntityId householdEventId = GetEventId(command);
                        HouseholdDecisionAggregatePlan aggregate =
                            World.PrepareHouseholdDecision(
                                command.IssuingActor,
                                householdDecision,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                householdEventId);
                        payload = aggregate.ResolvedPayload;
                        affected = WorldState.GetHouseholdDecisionAffectedIds(
                            aggregate.ResolvedPayload,
                            householdEventId);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterComingOfAgeCommandPayload comingOfAge:
                    try
                    {
                        EntityId comingOfAgeEventId = GetEventId(command);
                        CharacterComingOfAgeResolutionPlan plan =
                            World.PrepareCharacterComingOfAge(
                                command.IssuingActor,
                                comingOfAge,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                comingOfAgeEventId);
                        payload = plan.Payload;
                        affected = plan.AffectedIds.ToArray();
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterSuccessionActionCommandPayload successionAction:
                    try
                    {
                        EntityId successionEventId = GetEventId(command);
                        CharacterSuccessionActionResolvedEventPayload resolvedSuccessionAction =
                            World.CharacterSuccessions.PlanAction(
                                command.IssuingActor,
                                successionAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                successionEventId);
                        payload = resolvedSuccessionAction;
                        affected = WorldState.GetCharacterSuccessionActionAffectedIds(
                            resolvedSuccessionAction);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterSuccessionClaimActionCommandPayload successionClaimAction:
                    try
                    {
                        EntityId successionClaimEventId = GetEventId(command);
                        CharacterSuccessionClaimActionResolvedEventPayload resolvedClaimAction =
                            World.CharacterSuccessions.PlanClaimAction(
                                command.IssuingActor,
                                successionClaimAction,
                                date,
                                World.Calendar.TurnIndex,
                                command.CommandId,
                                successionClaimEventId);
                        payload = resolvedClaimAction;
                        affected = WorldState.GetCharacterSuccessionClaimActionAffectedIds(
                            resolvedClaimAction);
                    }
                    catch (Exception exception) when (exception is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                case CharacterSuccessionSupportActionCommandPayload successionSupportAction:
                    try
                    {
                        EntityId successionSupportEventId = GetEventId(command);
                        CharacterSuccessionSupportActionResolvedEventPayload
                            resolvedSupportAction =
                                World.CharacterSuccessions.PlanSupportAction(
                                    command.IssuingActor,
                                    successionSupportAction,
                                    date,
                                    World.Calendar.TurnIndex,
                                    command.CommandId,
                                    successionSupportEventId);
                        payload = resolvedSupportAction;
                        affected =
                            WorldState.GetCharacterSuccessionSupportActionAffectedIds(
                                resolvedSupportAction);
                    }
                    catch (Exception exception) when (exception
                        is SimulationValidationException
                        or ArgumentException
                        or OverflowException)
                    {
                        payload = new CommandCancelledEventPayload(
                            "command_invalidated",
                            exception.Message);
                        affected = [];
                    }

                    break;
                default:
                    throw new SimulationValidationException($"Unregistered command payload '{command.Payload.GetType().Name}'.");
            }
        }

        return new CampaignEvent(
            ContractVersions.CampaignEvent,
            GetEventId(command),
            command.CommandId,
            date,
            phase,
            command.Priority,
            affected.Order().ToArray(),
            payload);
    }

    private static void AddBounded<T>(Queue<T> queue, T value)
    {
        if (queue.Count == DiagnosticLimit)
        {
            queue.Dequeue();
        }

        queue.Enqueue(value);
    }

    private static void AddIssues(CommandValidationResult validation, ICollection<ValidationIssue> issues)
    {
        foreach (ValidationIssue issue in validation.Issues)
        {
            issues.Add(issue);
        }
    }

    private bool IsActorAvailable(CampaignCommand command)
    {
        if (command.Payload is CharacterConditionActionCommandPayload)
        {
            return command.IssuingActor == CharacterConditionSystem.AuthoritativeActorId;
        }

        if (command.Payload is CharacterFamilyActionCommandPayload)
        {
            return command.IssuingActor == CharacterFamilySystem.AuthoritativeActorId;
        }

        if (command.Payload is CharacterComingOfAgeCommandPayload)
        {
            return command.IssuingActor == CharacterComingOfAgeSystem.AuthoritativeActorId;
        }

        if (command.Payload is EconomyCloseCommandPayload)
        {
            return command.IssuingActor == EconomySystem.CloseActor;
        }

        if (command.Payload is WarCommandPayload { Action: WarAction.Review })
        {
            return command.IssuingActor == WarSystem.ReviewActor;
        }

        if (command.Payload is CrisisCommandPayload { Action: CrisisAction.Review })
        {
            return command.IssuingActor == CrisisSystem.ReviewActor;
        }

        if (command.Payload is EspionageCommandPayload { Action: SpyAction.Review })
        {
            return command.IssuingActor == EspionageSystem.ReviewActor;
        }

        if (command.Payload is DiplomaticCommandPayload { Action: DiplomaticAction.Review })
        {
            return command.IssuingActor == DiplomaticSystem.ReviewActor;
        }

        if (command.Payload is ImperialCommandPayload { Action: ImperialAction.Audit })
        {
            return command.IssuingActor == ImperialSystem.AuditActorId;
        }

        return command.Payload is RelationshipActionCommandPayload
            or PoliticalServiceCommandPayload
            or SubfactionDecisionCommandPayload
            or CourtDecisionCommandPayload
            or ImperialCommandPayload
            or DiplomaticCommandPayload
            or EspionageCommandPayload
            or CrisisCommandPayload
            or WarCommandPayload
            or PopulationCommandPayload
            or EconomicPolicyCommandPayload
            or AdministrationCommandPayload
            or ConstructionCommandPayload
            or StudyCommandPayload
            or LevyCommandPayload
            or TrainingCommandPayload
            or ArmyOrganizationCommandPayload
            or CharacterActionCommandPayload
            or CharacterResourceActionCommandPayload
            or CharacterMarriageActionCommandPayload
            or HouseholdDecisionCommandPayload
            or CharacterSuccessionActionCommandPayload
            or CharacterSuccessionClaimActionCommandPayload
            or CharacterSuccessionSupportActionCommandPayload
            ? World.Characters.TryGetCharacterProfile(command.IssuingActor, out _)
            : World.TryGetEntity(command.IssuingActor, out _);
    }

    private static EntityId GetEventId(CampaignCommand command)
    {
        if (command.Payload is ArmyOrganizationCommandPayload)
        {
            return ArmySystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is TrainingCommandPayload)
        {
            return TrainingSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is LevyCommandPayload)
        {
            return LevySystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is StudyCommandPayload)
        {
            return ProgressionSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is ConstructionCommandPayload)
        {
            return ConstructionSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is AdministrationCommandPayload)
        {
            return AdministrationSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is EconomicPolicyCommandPayload)
        {
            return EconomySystem.PolicyEventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is EconomyCloseCommandPayload)
        {
            return EconomySystem.CloseEventId(command.IssuedDate);
        }

        if (command.Payload is PopulationCommandPayload)
        {
            return PopulationSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is WarCommandPayload)
        {
            return WarSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is CrisisCommandPayload)
        {
            return CrisisSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is EspionageCommandPayload)
        {
            return EspionageSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is DiplomaticCommandPayload)
        {
            return DiplomaticSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is ImperialCommandPayload)
        {
            return ImperialSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is CourtDecisionCommandPayload)
        {
            return CourtSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is SubfactionDecisionCommandPayload)
        {
            return SubfactionSystem.EventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is PoliticalServiceCommandPayload)
        {
            return PoliticalSystem.ServiceEventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is RelationshipActionCommandPayload)
        {
            return RelationshipWorldState.DeriveEventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is CharacterActionCommandPayload)
        {
            return CareerIds.DeriveCharacterActionEventId(command.IssuedDate, command.CommandId);
        }

        if (command.Payload is CharacterResourceActionCommandPayload)
        {
            return CharacterResourceIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterMarriageActionCommandPayload)
        {
            return CharacterMarriageIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterConditionActionCommandPayload)
        {
            return CharacterConditionIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterFamilyActionCommandPayload)
        {
            return CharacterFamilyIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is HouseholdDecisionCommandPayload)
        {
            return HouseholdDecisionIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterComingOfAgeCommandPayload)
        {
            return CharacterComingOfAgeIds.DeriveEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterSuccessionActionCommandPayload)
        {
            return CharacterSuccessionIds.DeriveActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterSuccessionClaimActionCommandPayload)
        {
            return CharacterSuccessionIds.DeriveClaimActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        if (command.Payload is CharacterSuccessionSupportActionCommandPayload)
        {
            return CharacterSuccessionIds.DeriveSupportActionEventId(
                command.IssuedDate,
                command.CommandId);
        }

        string eventPath = command.CommandId.Value.Replace(':', '/');
        return new EntityId($"event:{eventPath}");
    }

    private sealed record PendingResolution(
        int Priority,
        EntityId EventId,
        CampaignCommand? Command,
        CampaignEvent? BackgroundEvent);
}

public sealed record BackgroundCalculation(EntityId WorkId, Func<CampaignEvent> Calculate);

public static class DeterministicCalculationScheduler
{
    public static async Task<IReadOnlyList<CampaignEvent>> CalculateAsync(
        IEnumerable<BackgroundCalculation> calculations,
        CancellationToken cancellationToken = default)
    {
        BackgroundCalculation[] ordered = calculations.OrderBy(item => item.WorkId).ToArray();
        if (ordered.Select(item => item.WorkId).Distinct().Count() != ordered.Length)
        {
            throw new SimulationValidationException("Background work IDs must be unique.");
        }

        Task<CampaignEvent>[] tasks = ordered
            .Select(item => Task.Run(item.Calculate, cancellationToken))
            .ToArray();
        CampaignEvent[] results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.OrderBy(item => item.ResolutionDate)
            .ThenBy(item => item.Phase)
            .ThenBy(item => item.Priority)
            .ThenBy(item => item.EventId)
            .ToArray();
    }
}
