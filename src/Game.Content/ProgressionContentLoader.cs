using System.Text.Json;
using Simulation.Core;

namespace Game.Content;

public static class ProgressionContentLoader
{
    internal const string RecordType = "progression_catalog";
    private static readonly JsonSerializerOptions Options = new(ContentJson.CreateOptions())
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static ProgressionCatalog LoadCatalog(ContentRegistry registry, EntityId catalogId)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!registry.TryGet(catalogId, out var record) || record.RecordType != RecordType
            || !catalogId.Value.StartsWith("progression_catalog:", StringComparison.Ordinal))
            throw new InvalidDataException($"Expected a progression catalog at '{catalogId}'.");

        var catalog = record.Data.Deserialize<ProgressionCatalog>(Options)
            ?? throw new InvalidDataException("Missing research catalog.");
        catalog.Validate();

        // The general enum reader also accepts integer, case-insensitive and comma-separated
        // tokens. Require the authored names exactly while allowing arbitrary object key order.
        if (!JsonElement.DeepEquals(record.Data, JsonSerializer.SerializeToElement(catalog, Options)))
            throw new InvalidDataException("Use canonical camelCase enum names throughout the research catalog.");

        var names = catalog.Nodes.Select(node => node.NameKey).ToHashSet();
        if (!names.SetEquals(record.LocalizationKeys))
            throw new InvalidDataException("Declare exactly the research node names in localizationKeys.");
        foreach (var key in names.Order())
        {
            if (!registry.TryGetText(key, "ko-KR", out var korean) || string.IsNullOrWhiteSpace(korean)
                || !registry.TryGetText(key, "en-US", out var english) || string.IsNullOrWhiteSpace(english))
                throw new InvalidDataException($"Research name '{key}' requires Korean and English text.");
        }
        return catalog.Canonicalize();
    }

    internal static void ValidateCatalogs(ContentRegistry registry, string file, ContentValidationReport report)
    {
        Dictionary<EntityId, EntityId> definitions = [];
        foreach (var record in registry.Records.Where(r => r.RecordType == RecordType))
        {
            try
            {
                foreach (var node in LoadCatalog(registry, record.Id).Nodes)
                {
                    if (!definitions.TryAdd(node.NodeId, record.Id))
                        throw new InvalidDataException(
                            $"Research '{node.NodeId}' is defined by both '{definitions[node.NodeId]}' and '{record.Id}'.");
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or SimulationValidationException or JsonException)
            {
                report.Error("progression.catalog", file, "$.records[].data", record.Id, exception.Message,
                    "Check the version, graph, typed unlocks and bilingual names of this research catalog.");
            }
        }
    }
}
