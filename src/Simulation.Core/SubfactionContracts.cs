using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Simulation.Core;

public static class SubfactionSystem
{
    public const string SystemId = "simulation.subfaction_governance";
    public const int Version = 1;
    public const string CommandType = "subfaction_decision.v1";
    public const string EventType = "subfaction_decided.v1";

    public static EntityId EventId(CampaignDate date, EntityId command)
    {
        if (!date.IsValid || !command.IsValid)
        {
            throw new SimulationValidationException("Subfaction decisions need a valid date and command.");
        }

        string key = FormattableString.Invariant($"{CommandType}|{date.Year:D4}-{date.Month:D2}-{date.Day:D2}|{command.Value}");
        return new($"event:subfaction/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}");
    }
}

// The scenario supplies a closed budget. The unallocated balance is derived, never stored twice.
public sealed record FactionBudget(int ContractVersion, EntityId FactionId, [property: JsonRequired] long TotalFunds);

public enum SubfactionAction
{
    Allocate = 1,
    NominateSteward = 2,
    AcceptSteward = 3,
    DeclineSteward = 4,
    RemoveSteward = 5,
    ResignSteward = 6,
    ProposeAutonomy = 7,
    ProposeAid = 8,
    Endorse = 9,
    Withdraw = 10,
    Reject = 11,
    Approve = 12,
}

public enum SubfactionObjective
{
    SeekAutonomy = 1,
    AidSibling = 2,
}

public sealed record SubfactionMotion(
    SubfactionObjective Objective,
    long Amount,
    [property: JsonRequired] EntityId? BeneficiaryId,
    [property: JsonRequired] bool Endorsed);

public sealed record AutonomyGrant(
    EntityId ParentLeaderId,
    EntityId StewardId,
    long Pledge,
    long ApprovalRevision,
    EntityId ApprovalCommandId,
    CampaignDate GrantedOn);

public sealed record SubfactionMandate(
    int ContractVersion,
    EntityId SubfactionId,
    long Revision,
    [property: JsonRequired] long Treasury,
    [property: JsonRequired] EntityId? StewardId,
    [property: JsonRequired] bool StewardConfirmed,
    [property: JsonRequired] SubfactionMotion? Motion,
    [property: JsonRequired] AutonomyGrant? Recognition,
    EntityId LastCommandId,
    CampaignDate ChangedOn);

public sealed record SubfactionGovernanceSnapshot(
    int ContractVersion,
    IReadOnlyList<FactionBudget> Budgets,
    IReadOnlyList<SubfactionMandate> Mandates)
{
    public static SubfactionGovernanceSnapshot Empty { get; } = new(SubfactionSystem.Version, [], []);

    public SubfactionGovernanceSnapshot Canonicalize() => this with
    {
        Budgets = Budgets.OrderBy(item => item.FactionId).ToArray(),
        Mandates = Mandates.OrderBy(item => item.SubfactionId).ToArray(),
    };
}

public sealed record SubfactionDecisionCommandPayload(
    EntityId SubfactionId,
    SubfactionAction Action,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] long Amount = 0,
    [property: JsonRequired] EntityId? TargetId = null) : ICampaignCommandPayload;

// Include both sides of a transfer so the bounded save history can be replayed backwards.
public sealed record SubfactionDecidedEventPayload(
    EntityId IssuingCharacterId,
    SubfactionDecisionCommandPayload Request,
    [property: JsonRequired] SubfactionMandate? Before,
    SubfactionMandate Result,
    [property: JsonRequired] SubfactionMandate? RecipientBefore,
    [property: JsonRequired] SubfactionMandate? RecipientResult) : ICampaignEventPayload;

public interface IAuthoritativeSubfactionQuery
{
    IReadOnlyList<SubfactionState> GetSubfactions(EntityId factionId);
    long GetReserve(EntityId factionId);
    SubfactionMandate? GetMandate(EntityId subfactionId);
    IReadOnlyList<SubfactionMandate> GetMandates(EntityId parentFactionId);
}
