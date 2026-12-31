using System.Text.Json;
using System.Text.Json.Nodes;

namespace Simulation.Core.Tests;

internal static class PoliticalSaveAssertions
{
    internal static void AddEmptyPolitics(JsonObject expectedSnapshot)
    {
        AddSchema30Politics(expectedSnapshot);
        AddGovernance(expectedSnapshot);
        AddCourt(expectedSnapshot);
        AddImperial(expectedSnapshot);
        AddDiplomacy(expectedSnapshot);
        AddEspionage(expectedSnapshot);
        AddCrisis(expectedSnapshot);
        AddWar(expectedSnapshot);
        AddPopulation(expectedSnapshot);
        AddEconomy(expectedSnapshot);
        AddAdministration(expectedSnapshot);
        AddConstruction(expectedSnapshot);
        AddProgression(expectedSnapshot);
        AddLevies(expectedSnapshot);
        AddArmies(expectedSnapshot);
        AddRecruitment(expectedSnapshot);
        AddTraining(expectedSnapshot);
    }

    internal static void AddTraining(JsonObject snapshot)
    {
        snapshot["training"] = JsonSerializer.SerializeToNode(TrainingWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = TrainingSystem.SystemId,
            ["version"] = TrainingSystem.Version,
        });
    }

    internal static void AddRecruitment(JsonObject snapshot)
    {
        snapshot["recruitment"] = JsonSerializer.SerializeToNode(RecruitmentWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = RecruitmentSystem.SystemId,
            ["version"] = RecruitmentSystem.Version,
        });
    }

    internal static void AddArmies(JsonObject snapshot)
    {
        snapshot["armies"] = JsonSerializer.SerializeToNode(ArmyWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = ArmySystem.SystemId,
            ["version"] = ArmySystem.Version,
        });
    }

    internal static void AddLevies(JsonObject snapshot)
    {
        snapshot["levies"] = JsonSerializer.SerializeToNode(LevyWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = LevySystem.SystemId,
            ["version"] = LevySystem.Version,
        });
    }

    internal static void AddProgression(JsonObject snapshot)
    {
        snapshot["progression"] = JsonSerializer.SerializeToNode(ProgressionWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = ProgressionSystem.SystemId,
            ["version"] = ProgressionSystem.Version,
        });
    }

    internal static void AddConstruction(JsonObject snapshot)
    {
        snapshot["construction"] = JsonSerializer.SerializeToNode(ConstructionWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = ConstructionSystem.SystemId,
            ["version"] = ConstructionSystem.Version,
        });
    }

    internal static void AddAdministration(JsonObject snapshot)
    {
        snapshot["administration"] = JsonSerializer.SerializeToNode(AdministrationWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = AdministrationSystem.SystemId,
            ["version"] = AdministrationSystem.Version,
        });
    }

    internal static void AddEconomy(JsonObject snapshot)
    {
        snapshot["economy"] = JsonSerializer.SerializeToNode(EconomyWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = EconomySystem.SystemId,
            ["version"] = EconomySystem.Version,
        });
    }

    internal static void AddPopulation(JsonObject snapshot)
    {
        snapshot["population"] = JsonSerializer.SerializeToNode(PopulationWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = PopulationSystem.SystemId,
            ["version"] = PopulationSystem.Version,
        });
    }

    internal static void AddWar(JsonObject snapshot)
    {
        snapshot["wars"] = JsonSerializer.SerializeToNode(WarWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = WarSystem.SystemId,
            ["version"] = WarSystem.Version,
        });
    }

    internal static void AddCrisis(JsonObject snapshot)
    {
        snapshot["crises"] = JsonSerializer.SerializeToNode(CrisisWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = CrisisSystem.SystemId,
            ["version"] = CrisisSystem.Version,
        });
    }

    internal static void AddEspionage(JsonObject snapshot)
    {
        snapshot["espionage"] = JsonSerializer.SerializeToNode(EspionageWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = EspionageSystem.SystemId,
            ["version"] = EspionageSystem.Version,
        });
    }

    internal static void AddDiplomacy(JsonObject snapshot)
    {
        snapshot["diplomacy"] = JsonSerializer.SerializeToNode(DiplomaticWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = DiplomaticSystem.SystemId,
            ["version"] = DiplomaticSystem.Version,
        });
    }

    internal static void AddImperial(JsonObject snapshot)
    {
        snapshot["imperial"] = JsonSerializer.SerializeToNode(ImperialWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = ImperialSystem.SystemId,
            ["version"] = ImperialSystem.Version,
        });
    }

    internal static void AddCourt(JsonObject snapshot)
    {
        snapshot["courts"] = JsonSerializer.SerializeToNode(CourtWorldSnapshot.Empty, SimulationJson.CreateOptions());
        snapshot["systemVersions"]!.AsArray().Add(new JsonObject
        {
            ["systemId"] = CourtSystem.SystemId,
            ["version"] = CourtSystem.Version,
        });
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
        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(TrainingWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["training"]));
        snapshot.Remove("training");
        var versionsBeforeTraining = snapshot["systemVersions"]!.AsArray();
        var training = versionsBeforeTraining.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == TrainingSystem.SystemId);
        if (training is not null)
        {
            Assert.Equal(TrainingSystem.Version, training["version"]!.GetValue<int>());
            versionsBeforeTraining.Remove(training);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(RecruitmentWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["recruitment"]));
        snapshot.Remove("recruitment");
        var versionsBeforeRecruitment = snapshot["systemVersions"]!.AsArray();
        var recruitment = versionsBeforeRecruitment.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == RecruitmentSystem.SystemId);
        if (recruitment is not null)
        {
            Assert.Equal(RecruitmentSystem.Version, recruitment["version"]!.GetValue<int>());
            versionsBeforeRecruitment.Remove(recruitment);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ArmyWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["armies"]));
        snapshot.Remove("armies");
        var versionsBeforeArmy = snapshot["systemVersions"]!.AsArray();
        var armies = versionsBeforeArmy.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == ArmySystem.SystemId);
        if (armies is not null)
        {
            Assert.Equal(ArmySystem.Version, armies["version"]!.GetValue<int>());
            versionsBeforeArmy.Remove(armies);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(LevyWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["levies"]));
        snapshot.Remove("levies");
        var versionsBeforeLevy = snapshot["systemVersions"]!.AsArray();
        var levies = versionsBeforeLevy.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == LevySystem.SystemId);
        if (levies is not null)
        {
            Assert.Equal(LevySystem.Version, levies["version"]!.GetValue<int>());
            versionsBeforeLevy.Remove(levies);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ProgressionWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["progression"]));
        snapshot.Remove("progression");
        var versionsBeforeProgression = snapshot["systemVersions"]!.AsArray();
        var progression = versionsBeforeProgression.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == ProgressionSystem.SystemId);
        if (progression is not null)
        {
            Assert.Equal(ProgressionSystem.Version, progression["version"]!.GetValue<int>());
            versionsBeforeProgression.Remove(progression);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ConstructionWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["construction"]));
        snapshot.Remove("construction");
        var versionsBeforeConstruction = snapshot["systemVersions"]!.AsArray();
        var construction = versionsBeforeConstruction.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == ConstructionSystem.SystemId);
        if (construction is not null)
        {
            Assert.Equal(ConstructionSystem.Version, construction["version"]!.GetValue<int>());
            versionsBeforeConstruction.Remove(construction);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(AdministrationWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["administration"]));
        snapshot.Remove("administration");
        var versionsBeforeAdministration = snapshot["systemVersions"]!.AsArray();
        var administration = versionsBeforeAdministration.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == AdministrationSystem.SystemId);
        if (administration is not null)
        {
            Assert.Equal(AdministrationSystem.Version, administration["version"]!.GetValue<int>());
            versionsBeforeAdministration.Remove(administration);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(EconomyWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["economy"]));
        snapshot.Remove("economy");
        var versionsBeforeEconomy = snapshot["systemVersions"]!.AsArray();
        var economy = versionsBeforeEconomy.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == EconomySystem.SystemId);
        if (economy is not null)
        {
            Assert.Equal(EconomySystem.Version, economy["version"]!.GetValue<int>());
            versionsBeforeEconomy.Remove(economy);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(PopulationWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["population"]));
        snapshot.Remove("population");
        var versionsBeforePopulation = snapshot["systemVersions"]!.AsArray();
        var population = versionsBeforePopulation.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == PopulationSystem.SystemId);
        if (population is not null)
        {
            Assert.Equal(PopulationSystem.Version, population["version"]!.GetValue<int>());
            versionsBeforePopulation.Remove(population);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(WarWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["wars"]));
        snapshot.Remove("wars");
        var versionsBeforeWar = snapshot["systemVersions"]!.AsArray();
        var wars = versionsBeforeWar.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == WarSystem.SystemId);
        if (wars is not null)
        {
            Assert.Equal(WarSystem.Version, wars["version"]!.GetValue<int>());
            versionsBeforeWar.Remove(wars);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(CrisisWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["crises"]));
        snapshot.Remove("crises");
        var versionsBeforeCrisis = snapshot["systemVersions"]!.AsArray();
        var crises = versionsBeforeCrisis.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == CrisisSystem.SystemId);
        if (crises is not null)
        {
            Assert.Equal(CrisisSystem.Version, crises["version"]!.GetValue<int>());
            versionsBeforeCrisis.Remove(crises);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(EspionageWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["espionage"]));
        snapshot.Remove("espionage");
        var versionsBeforeEspionage = snapshot["systemVersions"]!.AsArray();
        var espionage = versionsBeforeEspionage.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == EspionageSystem.SystemId);
        if (espionage is not null)
        {
            Assert.Equal(EspionageSystem.Version, espionage["version"]!.GetValue<int>());
            versionsBeforeEspionage.Remove(espionage);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(DiplomaticWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["diplomacy"]));
        snapshot.Remove("diplomacy");
        var versionsBeforeDiplomacy = snapshot["systemVersions"]!.AsArray();
        var diplomacy = versionsBeforeDiplomacy.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == DiplomaticSystem.SystemId);
        if (diplomacy is not null)
        {
            Assert.Equal(DiplomaticSystem.Version, diplomacy["version"]!.GetValue<int>());
            versionsBeforeDiplomacy.Remove(diplomacy);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ImperialWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["imperial"]));
        snapshot.Remove("imperial");
        var versionsBeforeImperial = snapshot["systemVersions"]!.AsArray();
        var imperial = versionsBeforeImperial.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == ImperialSystem.SystemId);
        if (imperial is not null)
        {
            Assert.Equal(ImperialSystem.Version, imperial["version"]!.GetValue<int>());
            versionsBeforeImperial.Remove(imperial);
        }

        Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(CourtWorldSnapshot.Empty,
            SimulationJson.CreateOptions()), snapshot["courts"]));
        snapshot.Remove("courts");
        var versionsBeforeCourts = snapshot["systemVersions"]!.AsArray();
        var court = versionsBeforeCourts.SingleOrDefault(v => v?["systemId"]?.GetValue<string>() == CourtSystem.SystemId);
        if (court is not null)
        {
            Assert.Equal(CourtSystem.Version, court["version"]!.GetValue<int>());
            versionsBeforeCourts.Remove(court);
        }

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
