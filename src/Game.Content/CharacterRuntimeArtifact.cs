using Simulation.Core;

namespace Game.Content;

/// <summary>Development content for the 191 household inspector. Never bind this to UI controls.</summary>
public sealed record CharacterRuntimeArtifact(
    int SchemaVersion,
    string ContentChecksum,
    IReadOnlyList<ContentManifestReference> Manifests,
    CharacterWorldSnapshot Characters)
{
    public const int CurrentVersion = 1;
    public static readonly EntityId WorldId = new("character_world:year191/households");
    public static readonly EntityId PackId = new("core:characters_191");

    public static CharacterRuntimeArtifact Create(ContentRegistry registry)
    {
        if (!registry.TryGet(WorldId, out var world) || world.OwningPackId != PackId ||
            !registry.Packs.Any(p => p.Manifest.PackId == PackId && p.Manifest.IsBuiltIn && !p.Manifest.ReleaseEligible))
        {
            throw new InvalidDataException("Missing or invalid development character pack.");
        }
        return new(CurrentVersion, registry.Checksum, registry.ToSaveManifestReferences(),
            CharacterContentLoader.LoadWorld(registry, WorldId));
    }

    public void ValidateAgainst(string geographyChecksum)
    {
        if (SchemaVersion != CurrentVersion || Characters is null ||
            Characters.ContractVersion != CharacterContractVersions.Snapshot ||
            string.IsNullOrEmpty(ContentChecksum) || ContentChecksum != geographyChecksum ||
            Manifests is null || Manifests.Any(m => m is null || !m.RequiredForSimulation) ||
            !Manifests.Any(m => m.PackId == PackId) ||
            Game.Content.ContentChecksum.ComputeOrderedPacks(
                Manifests.Select(m => (m.PackId.Value, m.Version, m.Checksum))) != ContentChecksum)
        {
            throw new InvalidDataException("Incompatible character and map data. Rebuild the development artifacts.");
        }
    }
}
