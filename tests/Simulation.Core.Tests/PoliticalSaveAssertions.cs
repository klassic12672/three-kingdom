using System.Text.Json;
using System.Text.Json.Nodes;

namespace Simulation.Core.Tests;

internal static class PoliticalSaveAssertions
{
    internal static void AddEmptyPolitics(JsonObject expectedSnapshot)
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
