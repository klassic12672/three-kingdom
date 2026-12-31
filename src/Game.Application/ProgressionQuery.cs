using Simulation.Core;

namespace Game.Application;

public sealed record ResearchNodeView(
    EntityId NodeId, EntityId NameKey, int SessionsRequired, int Sessions, int EarliestYear,
    FacilityKind? RequiredFacility, IReadOnlyList<EntityId> Prerequisites, IReadOnlyList<Capability> Unlocks,
    bool Completed, bool Active, bool CanStudy, ResearchBlock Block, EntityId? BlockingNodeId,
    FacilityKind? MissingFacility);

public sealed record ProgressionView(
    int ContractVersion, EntityId ControlledCharacterId, EntityId OwnerId, EntityId ArchetypeId,
    ResearchTrack Track, EntityId? LocalityId, long Revision, long? LastStudyTurn, bool SessionSpent,
    IReadOnlyList<ResearchNodeView> Nodes);

/// <summary>A single owner's branch, visible only to the controlled character directing its studies.</summary>
public sealed class ProgressionQuery(IWorldQuery world, EntityId? initialControlledCharacterId = null)
{
    public const int Version = 1;
    private readonly ControlledCharacterObserverFacade observer = new(world, initialControlledCharacterId);
    private readonly Dictionary<EntityId, (OwnerProgress Source, ProgressionView View)> cache = [];

    public ProgressionView? Read(EntityId ownerId)
    {
        // The same person can direct several branches. Recheck each mandate before using its cached report.
        if (!ownerId.IsValid || !observer.TryGetControlledCharacterId(out var actor)
            || !world.Progression.CanDirect(ownerId, actor)
            || world.Progression.GetOwner(ownerId) is not { Nodes.Count: > 0 } source)
        {
            cache.Remove(ownerId);
            return null;
        }

        // Facility availability can change without a new study. The immutable source tracks those changes.
        bool spent = source.LastStudyTurn == world.Calendar.TurnIndex;
        if (cache.TryGetValue(ownerId, out var prior) && ReferenceEquals(prior.Source, source)
            && prior.View.ControlledCharacterId == actor && prior.View.SessionSpent == spent)
            return prior.View;

        var view = new ProgressionView(Version, actor, ownerId, source.Owner.ArchetypeId, source.Nodes[0].Node.Track,
            source.Owner.LocalityId, source.Revision, source.LastStudyTurn, spent,
            Array.AsReadOnly(source.Nodes.Select(s => Project(s, spent)).ToArray()));
        cache[ownerId] = (source, view);
        return view;
    }

    private static ResearchNodeView Project(ResearchStatus status, bool spent)
    {
        var node = status.Node;
        return new(node.NodeId, node.NameKey, node.SessionsRequired, status.Sessions, node.EarliestYear,
            node.RequiredFacility, Array.AsReadOnly(node.Prerequisites.ToArray()), Array.AsReadOnly(node.Unlocks.ToArray()),
            status.Completed, status.Active, !spent && !status.Completed && status.Block == ResearchBlock.None,
            status.Block, status.BlockingNodeId, status.MissingFacility);
    }
}
