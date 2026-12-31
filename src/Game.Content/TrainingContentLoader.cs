using System.Text.Json;
using Simulation.Core;

namespace Game.Content;

public sealed record TrainingCatalog(int ContractVersion, IReadOnlyList<TrainingSite> Sites);

public static class TrainingContentLoader
{
    internal const string RecordType = "training_catalog";
    private static readonly JsonSerializerOptions Options = new(ContentJson.CreateOptions())
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static TrainingCatalog LoadCatalog(ContentRegistry registry, EntityId catalogId)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!registry.TryGet(catalogId, out var record) || record.RecordType != RecordType
            || !catalogId.Value.StartsWith("training_catalog:", StringComparison.Ordinal))
            throw new InvalidDataException($"Expected a training catalog at '{catalogId}'.");

        var catalog = record.Data.Deserialize<TrainingCatalog>(Options)
            ?? throw new InvalidDataException("Missing training catalog.");
        if (catalog.ContractVersion != TrainingSystem.Version)
            throw new InvalidDataException("Unsupported training catalog version.");
        TrainingSystem.ValidateSites(catalog.Sites);

        var labels = Enum.GetValues<TrainingIssue>().Select(TrainingSystem.IssueKey).ToHashSet();
        if (!labels.SetEquals(record.LocalizationKeys))
            throw new InvalidDataException("Declare exactly the training decision labels.");
        foreach (var key in labels.Order())
        {
            if (!registry.TryGetText(key, "ko-KR", out var korean) || string.IsNullOrWhiteSpace(korean)
                || !registry.TryGetText(key, "en-US", out var english) || string.IsNullOrWhiteSpace(english))
                throw new InvalidDataException($"Training label '{key}' requires Korean and English text.");
        }

        return catalog with
        {
            Sites = Array.AsReadOnly(catalog.Sites.OrderBy(site => site.LocalityId).Select(site => site with
            {
                Stock = Array.AsReadOnly(site.Stock.OrderBy(item => item.TypeId).ToArray()),
            }).ToArray()),
        };
    }

    internal static void ValidateCatalogs(ContentRegistry registry, string file, ContentValidationReport report)
    {
        HashSet<EntityId> localities = [], groups = [];
        foreach (var record in registry.Records.Where(r => r.RecordType == RecordType))
        {
            try
            {
                foreach (var site in LoadCatalog(registry, record.Id).Sites)
                {
                    if (!localities.Add(site.LocalityId))
                        throw new InvalidDataException($"Multiple training sites claim locality '{site.LocalityId}'.");
                    if (!groups.Add(site.GroupId))
                        throw new InvalidDataException($"Multiple training sites claim census group '{site.GroupId}'.");
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or SimulationValidationException or JsonException)
            {
                report.Error("training.catalog", file, "$.records[].data", record.Id, exception.Message,
                    "Check the version, training sites, equipment stock and bilingual decision labels.");
            }
        }
    }
}
