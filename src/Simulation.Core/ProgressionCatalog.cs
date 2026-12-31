namespace Simulation.Core;

public sealed partial record ProgressionCatalog
{
    public void Validate() => _ = TopologicalOrder();

    internal ResearchNode[] TopologicalOrder()
    {
        if (ContractVersion != ProgressionSystem.Version || Nodes is not { Count: >= 1 and <= 1024 })
            throw new SimulationValidationException("Unsupported or empty research catalog.");

        Dictionary<EntityId, ResearchNode> nodes = [];
        Dictionary<EntityId, ResearchTrack> tracks = [];
        HashSet<(EntityId Archetype, EntityId Capability)> grants = [];
        foreach (var node in Nodes)
        {
            if (node is not { Prerequisites: not null, Unlocks.Count: > 0, SessionsRequired: >= 1 and <= 104,
                    EarliestYear: >= 1 and <= 9999 }
                || !HasPrefix(node.NodeId, "research:") || !HasPrefix(node.NameKey, "loc:")
                || !HasPrefix(node.ArchetypeId, "archetype:") || !Enum.IsDefined(node.Track)
                || !nodes.TryAdd(node.NodeId, node)
                || (node.RequiredFacility is { } kind && (!Enum.IsDefined(kind) || node.Track == ResearchTrack.Legacy))
                || (tracks.TryGetValue(node.ArchetypeId, out var previous) && previous != node.Track))
                throw new SimulationValidationException("Invalid node, duplicate identity or mixed research tracks.");
            tracks[node.ArchetypeId] = node.Track;
            foreach (var grant in node.Unlocks)
            {
                if (grant is null || !Enum.IsDefined(grant.Kind)
                    || !HasPrefix(grant.Id, grant.Kind.ToString().ToLowerInvariant() + ":")
                    || !grants.Add((node.ArchetypeId, grant.Id)))
                    throw new SimulationValidationException("Invalid, mismatched or duplicate capability in a branch.");
            }
        }

        // Kahn's algorithm keeps even an incorrectly authored deep chain off the call stack.
        Dictionary<EntityId, List<EntityId>> children = [];
        Dictionary<EntityId, int> remaining = [];
        SortedSet<EntityId> ready = [];
        foreach (var node in Nodes)
        {
            HashSet<EntityId> seen = [];
            foreach (var id in node.Prerequisites)
            {
                if (!nodes.TryGetValue(id, out var parent) || parent.ArchetypeId != node.ArchetypeId || !seen.Add(id))
                    throw new SimulationValidationException("Missing, unrelated or repeated research prerequisite.");
                if (!children.TryGetValue(id, out var next)) children.Add(id, next = []);
                next.Add(node.NodeId);
            }
            remaining.Add(node.NodeId, seen.Count);
            if (seen.Count == 0) ready.Add(node.NodeId);
        }
        List<ResearchNode> ordered = [];
        while (ready.Count > 0)
        {
            var id = ready.Min;
            ready.Remove(id);
            ordered.Add(nodes[id]);
            if (!children.TryGetValue(id, out var next)) continue;
            foreach (var child in next)
                if (--remaining[child] == 0) ready.Add(child);
        }
        if (ordered.Count != Nodes.Count) throw new SimulationValidationException("Research prerequisite cycle.");
        return ordered.ToArray();
    }

    internal static bool HasPrefix(EntityId id, string prefix) =>
        id.IsValid && id.Value.StartsWith(prefix, StringComparison.Ordinal);

    public ProgressionCatalog Canonicalize() => this with
    {
        Nodes = Array.AsReadOnly(Nodes.OrderBy(n => n.NodeId).Select(n => n with
        {
            Prerequisites = Array.AsReadOnly(n.Prerequisites.Order().ToArray()),
            Unlocks = Array.AsReadOnly(n.Unlocks.OrderBy(c => c.Id).ToArray()),
        }).ToArray()),
    };
}
