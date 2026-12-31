using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class WarSystem
{
    public const int Version = 1;
    public const string SystemId = "simulation.campaign_wars";
    public const string CommandType = "campaign_war.v1";
    public const string EventType = "campaign_war_resolved.v1";
    public const int MaxParties = 6;
    public const int MaximumApproachCost = 10_000;
    public const int OrderDays = 14;
    public const int TruceDays = 28;
    public const int CampaignDays = 84;
    internal const string ReviewPrefix = "command:war_review/";
    public static readonly EntityId ReviewActor = new("system:war_review");

    public static EntityId WarId(EntityId attacker, EntityId source) =>
        StableId.Hash("war", "campaign_declaration.v1", StableId.RequireId(attacker, nameof(attacker)).Value,
            StableId.RequireId(source, nameof(source)).Value);
    public static EntityId EventId(CampaignDate date, EntityId source) =>
        StableId.Hash("event", EventType, StableId.FormatDate(date), source.Value);
    internal static EntityId ReviewId(CampaignDate date, EntityId war)
    {
        var key = StableId.Hash("command", "war_review.v1", StableId.FormatDate(date), war.Value);
        return new(ReviewPrefix + key.Value["command:".Length..]);
    }
}

public enum WarAction
{
    Declare = 1, CallAlly, Join, Decline, Commit, StandDown, BeginBattle, Fight, Withdraw, Resolve,
    ProposePeace, AcceptPeace, RejectPeace, Review,
}

public enum WarGround { Conquest = 1, TerritorialClaim, ImperialMandate, Retaliation }
public enum WarSide { Attack = 1, Defense }
public enum WarAim { SecureSeat = 1, HoldSeat, Assist, ClaimSeat }
public enum WarStatus { Mobilizing = 1, Engaged, Aftermath, Settled, Lapsed, Armistice }
public enum WarExit { Peace = 1, SeatChanged, Expired, TreatyPeace }
public enum WarRole { Principal = 1, Invited, Committed, Declined, Released }
public enum FieldOrder { Undecided = 0, Fight, Withdraw }
public enum FieldDisposition { Fought = 1, Withdrew, Defected, Unavailable, TreatyExit }
public enum PeaceTerms { KeepControl = 1, RestoreDefender }

public sealed record WarDeclaration(
    int ContractVersion, EntityId DefenderId, EntityId ObjectiveStopId, WarGround Ground);

public sealed record WarCommandPayload(
    WarAction Action, EntityId WarId, EntityId FactionId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] WarDeclaration? Declaration = null,
    [property: JsonRequired] EntityId? ArmyId = null,
    [property: JsonRequired] EntityId? AllyId = null,
    [property: JsonRequired] EntityId? TreatyId = null,
    [property: JsonRequired] WarAim? Aim = null,
    [property: JsonRequired] EntityId? BattleId = null,
    [property: JsonRequired] PeaceTerms? Terms = null) : ICampaignCommandPayload;

public sealed record WarParty(
    EntityId FactionId, WarSide Side, WarRole Role, WarAim Aim,
    [property: JsonRequired] EntityId? TreatyId, [property: JsonRequired] EntityId? ArmyId,
    [property: JsonRequired] EntityId? CommanderId, [property: JsonRequired] FieldOrder Order,
    [property: JsonRequired] EntityId? PeaceSignerId);

// Political contributions at the campaign boundary. ArmyId identifies an existing SP-03 force.
public sealed record PoliticalBattleContingent(
    EntityId FactionId, EntityId ArmyId, EntityId CommanderId, WarSide Side, WarAim Aim,
    [property: JsonRequired] EntityId? TreatyId, [property: JsonRequired] EntityId? CoalitionId,
    EntityId FromStopId, int Strength, long Supply, [property: JsonRequired] int ApproachCost,
    IReadOnlyList<EntityId> ApproachRoutes);

public sealed record PoliticalBattleSetup(
    int ContractVersion, EntityId BattleId, EntityId WarId, CampaignDate BeganOn, CampaignDate OrdersDue,
    BattleLocationDescriptor Location, IReadOnlyList<PoliticalBattleContingent> Contingents);

public sealed record PoliticalBattlePerformance(
    EntityId FactionId, EntityId CommanderId, EntityId ArmyId, WarSide OriginalSide,
    [property: JsonRequired] WarSide? FightingSide, FieldDisposition Disposition,
    [property: JsonRequired] int StrengthCommitted, [property: JsonRequired] int PrestigeChange,
    EntityId MemoryId);

public sealed record OfficerCapture(EntityId PrisonerId, EntityId CaptorId, EntityId SourceCommandId, EntityId SourceEventId);

public sealed record PoliticalBattleResult(
    int ContractVersion, EntityId ResultId, EntityId BattleId, CampaignDate ResolvedOn, WarSide Winner,
    [property: JsonRequired] long AttackStrength, [property: JsonRequired] long DefenseStrength,
    IReadOnlyList<PoliticalBattlePerformance> Performance,
    [property: JsonRequired] OfficerCapture? Capture, EntityId ControllerId);

public sealed record WarPeaceProposal(
    EntityId ProposalId, EntityId ProposerFactionId, PeaceTerms Terms, CampaignDate ProposedOn);

public sealed record CampaignWar(
    int ContractVersion, EntityId WarId, long Revision, WarStatus Status, EntityId AttackerId,
    WarDeclaration Declaration, CampaignDate DeclaredOn, CampaignDate ExpiresOn, IReadOnlyList<WarParty> Parties,
    [property: JsonRequired] PoliticalBattleSetup? Setup, [property: JsonRequired] PoliticalBattleResult? Result,
    [property: JsonRequired] WarPeaceProposal? Proposal, [property: JsonRequired] WarExit? Exit,
    [property: JsonRequired] CampaignDate? TruceUntil)
{
    [JsonIgnore]
    public bool Active => Status is WarStatus.Mobilizing or WarStatus.Engaged or WarStatus.Aftermath or WarStatus.Armistice;
}

public sealed record WarSeatTransfer(EntityId StopId, EntityId PreviousControllerId, EntityId ControllerId,
    [property: JsonRequired] bool Occupied);

public sealed record WarPresence(EntityId ArmyId, EntityId FactionId, EntityId StopId, int Strength,
    [property: JsonRequired] long Supply, [property: JsonRequired] bool Available,
    [property: JsonRequired] int? ApproachCost, IReadOnlyList<EntityId> Routes,
    CharacterConditionState CommanderCondition, [property: JsonRequired] bool Marching, [property: JsonRequired] TransportMode Mode)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LevySupport? Levy { get; init; }

    [JsonIgnore]
    internal int CombinedStrength => checked(Strength + (Levy?.Strength ?? 0));
}

public sealed record WarEvidence(
    [property: JsonRequired] EntityId? ControllerId, [property: JsonRequired] int Acceptance,
    [property: JsonRequired] ClaimStrength? Claim, [property: JsonRequired] EntityId? AppointmentId,
    [property: JsonRequired] int Grievances, [property: JsonRequired] CampaignWeather Weather,
    IReadOnlyList<WarPresence> Forces,
    [property: JsonRequired] ImperialEdict? Appointment = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EntityId? InvalidSignerId = null);

public sealed record WarDecision(
    int ContractVersion, EntityId CommandId, EntityId ActorId, CampaignDate Date, [property: JsonRequired] int Priority,
    WarCommandPayload Request, WarEvidence Evidence);

public sealed record WarResolvedEventPayload(
    WarDecision Decision, CampaignWar Result, [property: JsonRequired] WarSeatTransfer? Transfer) : ICampaignEventPayload;

public sealed record WarSeatChange(CrisisSeatChange Change, [property: JsonRequired] int PreviousAcceptance,
    [property: JsonRequired] bool PreviousOccupation, IReadOnlyList<ClaimState> PreviousClaims);

public sealed record WarRelease(EntityId CaptureEventId, EntityId EventId, [property: JsonRequired] int Priority,
    CharacterConditionChange Change);

public sealed record WarWorldSnapshot(int ContractVersion, IReadOnlyList<WarResolvedEventPayload> Decisions)
{
    [JsonRequired]
    public IReadOnlyList<WarSeatChange> SeatChanges { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WarRelease>? Releases { get; init; }
    public static WarWorldSnapshot Empty { get; } = new(WarSystem.Version, []);
    public WarWorldSnapshot Canonicalize() => this with
    {
        Decisions = Decisions.ToArray(),
        SeatChanges = SeatChanges.ToArray(),
    };
}

public interface IAuthoritativeWarQuery
{
    CampaignWar? GetWar(EntityId warId);
    EntityId? GetExecutive(EntityId factionId);
    IReadOnlyList<EntityId> GetWarIds();
    bool AtWar(EntityId a, EntityId b);
    bool HasValidProposal(EntityId warId);
    bool CanParticipate(EntityId warId, EntityId factionId);
    int GetPrestige(EntityId commanderId);
    int GetLegitimacy(EntityId factionId);
    int GetRefusals(EntityId factionId, EntityId allyId);
}
