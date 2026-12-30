using System.Text.Json;
using System.Text.Json.Nodes;

namespace Simulation.Core.Tests;

internal static class PoliticalSaveAssertions
{
    internal static void AddEmptyPolitics(JsonObject expectedSnapshot)
    {
        AddSchema30Politics(expectedSnapshot);
        AddGovernance(expectedSnapshot);
    }

    internal static void AddGovernance(JsonObject expectedSnapshot)
    {
        expectedSnapshot["subfactionGovernance"] = JsonSerializer.SerializeToNode(
            SubfactionGovernanceSnapshot.Empty, SimulationJson.CreateOptions());
        expectedSnapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = SubfactionSystem.SystemId,
            ["version"] = SubfactionSystem.Version,
        });
    }

    internal static void AddSchema30Politics(JsonObject expectedSnapshot)
    {
        expectedSnapshot["politics"] = JsonSerializer.SerializeToNode(
            PoliticalWorldSnapshot.Empty, SimulationJson.CreateOptions());
        expectedSnapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = PoliticalSystem.SystemId,
            ["version"] = PoliticalSystem.Version,
        });
    }

    internal static void ProjectBeforePolitics(JsonObject snapshot)
    {
        Assert.True(JsonNode.DeepEquals(
            JsonSerializer.SerializeToNode(SubfactionGovernanceSnapshot.Empty, SimulationJson.CreateOptions()),
            snapshot["subfactionGovernance"]));
        snapshot.Remove("subfactionGovernance");
        var registrations = snapshot["systemVersions"]!.AsArray();
        var governance = registrations.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == SubfactionSystem.SystemId);
        if (governance is not null)
        {
            Assert.Equal(SubfactionSystem.Version, governance["version"]!.GetValue<int>());
            registrations.Remove(governance);
        }

        // Project only the empty additive subsystem. A migration must never invent political ties.
        Assert.True(JsonNode.DeepEquals(
            JsonSerializer.SerializeToNode(PoliticalWorldSnapshot.Empty, SimulationJson.CreateOptions()),
            snapshot["politics"]));
        snapshot.Remove("politics");
        var versions = snapshot["systemVersions"]!.AsArray();
        var registration = versions.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == PoliticalSystem.SystemId);
        if (registration is not null)
        {
            Assert.Equal(PoliticalSystem.Version, registration["version"]!.GetValue<int>());
            versions.Remove(registration);
        }
    }
}
