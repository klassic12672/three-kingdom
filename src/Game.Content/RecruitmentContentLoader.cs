using System.Text.Json;
using Simulation.Core;

namespace Game.Content;

public static class RecruitmentContentLoader
{
    internal const string RecordType = "recruitment_catalog";
    private static readonly JsonSerializerOptions Options = new(ContentJson.CreateOptions())
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static RecruitmentCatalog LoadCatalog(ContentRegistry registry, EntityId catalogId)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!registry.TryGet(catalogId, out var record) || record.RecordType != RecordType
            || !catalogId.Value.StartsWith("recruitment_catalog:", StringComparison.Ordinal))
            throw new InvalidDataException($"Expected a recruitment catalog at '{catalogId}'.");

        var catalog = record.Data.Deserialize<RecruitmentCatalog>(Options)
            ?? throw new InvalidDataException("Missing recruitment catalog.");
        catalog.Validate();
        // A DTO round trip rejects numeric, case-folded and combined enum aliases.
        if (!JsonElement.DeepEquals(record.Data, JsonSerializer.SerializeToElement(catalog, Options)))
            throw new InvalidDataException("Use canonical camelCase names for recruitment enums.");

        var labels = Enum.GetValues<RecruitmentAccess>().Select(RecruitmentSystem.AccessKey)
            .Concat(Enum.GetValues<RecruitmentIssue>().Select(RecruitmentSystem.IssueKey))
            .Concat(catalog.Types.Select(t => t.NameKey)).ToHashSet();
        if (!labels.SetEquals(record.LocalizationKeys))
            throw new InvalidDataException("Declare exactly the unit names, access labels and restriction reasons.");
        foreach (var key in labels.Order())
        {
            if (!registry.TryGetText(key, "ko-KR", out var korean) || string.IsNullOrWhiteSpace(korean)
                || !registry.TryGetText(key, "en-US", out var english) || string.IsNullOrWhiteSpace(english))
                throw new InvalidDataException($"Recruitment label '{key}' requires Korean and English text.");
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
                foreach (var type in LoadCatalog(registry, record.Id).Types)
                {
                    if (!definitions.TryAdd(type.TypeId, record.Id))
                        throw new InvalidDataException(
                            $"Unit type '{type.TypeId}' is defined by both '{definitions[type.TypeId]}' and '{record.Id}'.");
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or SimulationValidationException or JsonException)
            {
                report.Error("recruitment.catalog", file, "$.records[].data", record.Id, exception.Message,
                    "Check the version, unit types, command limits, permissions, scoped grants and bilingual labels.");
            }
        }
    }
}
