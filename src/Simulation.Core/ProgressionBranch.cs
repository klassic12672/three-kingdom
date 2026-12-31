namespace Simulation.Core;

public sealed partial class ProgressionWorldState
{
    // One immutable result per owner. Date changes matter only when a node
    // reaches its year. Unrelated buildings and turns never invalidate it.
    private sealed class Branch(ResearchOwner owner, ResearchNode[] nodes)
    {
        internal ResearchOwner Owner { get; } = owner;
        private readonly Dictionary<EntityId, int> sessions = [];
        private readonly int relevantFacilities = nodes.Where(n => n.RequiredFacility.HasValue)
            .Aggregate(0, (mask, n) => mask | (1 << (int)n.RequiredFacility!.Value));
        private long revision;
        private long? lastStudy;
        private OwnerProgress? cached;
        private int cachedFacilities;
        private int earliest;
        private int nextYear;

        internal void Record(ResearchAdvancedEventPayload decision)
        {
            sessions[decision.Request.NodeId] = decision.Sessions;
            revision = decision.Revision;
            lastStudy = decision.TurnIndex;
            cached = null;
        }

        internal OwnerProgress Evaluate(int year, int facilities)
        {
            int enabled = facilities & relevantFacilities;
            if (cached is not null && cachedFacilities == enabled && year >= earliest && year < nextYear) return cached;
            Dictionary<EntityId, ResearchStatus> results = [];
            earliest = 1;
            nextYear = 10000;
            foreach (var node in nodes)
            {
                var block = ResearchBlock.None;
                EntityId? cause = null;
                FacilityKind? missing = null;
                if (year < node.EarliestYear)
                {
                    nextYear = Math.Min(nextYear, node.EarliestYear);
                    block = ResearchBlock.TooEarly;
                }
                else
                {
                    earliest = Math.Max(earliest, node.EarliestYear);
                    foreach (var id in node.Prerequisites)
                    {
                        var parent = results[id];
                        if (parent.Active) continue;
                        cause = parent.Completed ? parent.BlockingNodeId ?? id : id;
                        block = parent.Completed ? parent.Block : ResearchBlock.Prerequisite;
                        missing = parent.Completed ? parent.MissingFacility : null;
                        break;
                    }
                    if (block == ResearchBlock.None && node.RequiredFacility is { } requirement
                        && (enabled & (1 << (int)requirement)) == 0)
                    {
                        block = ResearchBlock.InstitutionUnavailable;
                        missing = requirement;
                    }
                }
                int count = sessions.GetValueOrDefault(node.NodeId);
                results.Add(node.NodeId, new(node, count, count == node.SessionsRequired, block, cause, missing));
            }
            cachedFacilities = enabled;
            return cached = new(Owner, revision, lastStudy, Array.AsReadOnly(nodes.Select(n => results[n.NodeId]).ToArray()));
        }
    }
}
