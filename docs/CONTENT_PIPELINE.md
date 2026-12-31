# Content, Localization, Modding, and Research Pipeline

SP-02 provides a data-only content pipeline in `Game.Content`. Authored packs contain UTF-8 JSON and CSV; they cannot load assemblies, execute scripts, or register runtime code.

## Pack layout

A built-in pack uses `data/content-manifest.json`. Development mods are discovered below `data/mods/**/content-manifest.json`. Each manifest records:

- a stable namespaced pack ID and semantic version;
- minimum game and content-schema versions;
- required or optional pack dependencies;
- built-in/release flags and deterministic load priority;
- every authored file's kind and SHA-256;
- authorship, license, rights holder, and source/asset registers;
- a canonical pack checksum.

Manifest file paths are portable relative paths: use ASCII segments and forward slashes, with no `.` or `..` segments. Canonical checksums always use invariant formatting, normalized forward slashes, ordinal ordering, and LF separators on every operating system.

All built-in packs load first. Mods then load in deterministic installed-dependency order, priority, and ordinal pack ID. Dependency cycles, missing required packs, incompatible versions, and changed checksums block the affected pack. An invalid mod is omitted without mutating the built-in registry.

Content files may be only `records`, `overrides`, `localization`, `glossary`, `sources`, or `provenance`. There is deliberately no script or assembly file kind.

## Records and overrides

Every `ContentRecord` has a contract version, stable `EntityId`, record type, one of the five governed content tags, classification, source IDs, localization keys, release flag, and typed JSON data. The initial semantic validators cover synthetic regions, characters, dated events, research claims, assets, cross-record references, ranges, and proleptic dates.

A mod cannot repeat a record to replace it. It must author an override document naming the target ID and each JSON-pointer field. IDs, schema versions, and record types cannot be overridden. Two packs changing the same field at the same priority are both rejected unless dependency/priority ordering makes the authority unambiguous.

Published JSON Schemas are under `data/schemas/`. The content-record schema uses discriminated, closed version-1 payload definitions for `character_world`, `character_definition`, `family_definition`, `household_definition`, `character_identity_definition`, `progression_catalog`, `recruitment_catalog` and `training_catalog`. Unrelated record types retain their existing generic data envelope. Runtime DTO normalization keeps authored schema evolution separate from consumers.

SP-04A adds a typed `CharacterContentLoader` over resolved registry records. It recognizes `character_world`, `character_definition`, `family_definition`, `household_definition`, and `character_identity_definition`, requires their closed typed data, and requires `data.references` plus envelope `localizationKeys` to canonically and exactly cover the typed references and names the loader consumes. Character-world and state authored contracts remain limited to v1/v2; both normalize to runtime character-v3 with empty education-attainment collections, while definitions remain authored/runtime v2. The character schema rejects authored runtime-v3 tags and `educationAttainments`, so acquired state cannot enter through content. Each candidate pack independently validates every typed record it authors or overrides, including unselected definitions, canonical per-kind identity lists, nested world-state collections, and non-empty Korean and English names. The complete post-override record envelope is validated before candidate-registry construction, and mistyped reference values become diagnostics rather than escaping the load boundary. Resolved-world graph validation then checks cross-record types, references, and state semantics separately. Invalid owning packs and mods receive deterministic record/world diagnostics and roll back atomically to the previously valid registry. The existing generic `character` record remains unchanged. The current fictional household fixture is test-owned and does not change the built-in manifest or registry checksum. See [the character foundation guide](CHARACTERS.md).

## Progression catalogs

The [v1 catalog payload](../data/schemas/content-record.schema.json) lives inside the existing record and manifest format. Use a `progression_catalog:` ID and the `progression_catalog` record type. Its closed `data` object contains `contractVersion` and 1 to 1,024 nodes. Each `research:` ID belongs to a single catalog. Give each `archetype:` one track, either `legacy` or `institutional`. Each node has a `loc:` name, a session cost, earliest year, explicit facility or null, prerequisite IDs and at least one typed unlock. See the fictional [catalog](../tests/Game.Content.Tests/Fixtures/Progression/catalog.json) and [Korean and English rows](../tests/Game.Content.Tests/Fixtures/Progression/localization.csv).

[ProgressionContentLoader.LoadCatalog](../src/Game.Content/ProgressionContentLoader.cs) checks canonical enum spelling, both languages, the exact declared name set, acyclic prerequisites within each archetype, unique grants per archetype and matching capability namespaces. The loader checks each fully resolved candidate registry, including overrides. Failed changes leave the previously loaded packs intact. Node edges are internal to a catalog. Owner choices and learned state belong to [campaign progression](PROGRESSION.md). The example is a test fixture outside the shipped manifest.

## Recruitment catalogs

A `recruitment_catalog:` ID and the `recruitment_catalog` discriminator select a closed v1 payload in the [content record schema](../data/schemas/content-record.schema.json). Provide 1 to 512 unique unit types and 1 to 4,096 unique general profiles. Each type carries a `unit_type:` ID, localized name, category, culture, proposed manpower, base duration, optional local facility and up to 16 scoped capability requirements. Each general supplies both command limits and at most one permission per category. Durations and positive surcharges each range from 1 to 365 days.

[RecruitmentContentLoader.LoadCatalog](../src/Game.Content/RecruitmentContentLoader.cs) validates the resolved records after each candidate override. Use canonical camelCase enum names, explicit nulls for unused alternatives and both languages for unit names, four access labels and sixteen reason keys. A type cannot be defined twice in the registry. At scenario activation, [the simulation](../src/Simulation.Core/RecruitmentWorldState.cs) checks serving generals, registered aptitudes, compatible research tracks and consistency with existing unit types. See the [fictional example](RECRUITMENT.md#river-example) and [override tests](../tests/Game.Content.Tests/RecruitmentContentTests.cs). The shipped manifest has no new historical placements.

## Training catalogs

The [training catalog loader](../src/Game.Content/TrainingContentLoader.cs) reads a closed v1 `training_catalog` record under a `training_catalog:` ID. Provide one to 1,160 sites with distinct localities and source population groups. Each site has 1 to 1,000,000 places and one to 512 distinct stock types. A type has a weapon, nullable armor and mount, zero to 1,000 rounds per kit and zero to 1,000,000 opening kits. Supply all 18 reason keys in Korean and English. The [fictional river catalog](../tests/Game.Content.Tests/Fixtures/Training/catalog.json) shows the format. [Content tests](../tests/Game.Content.Tests/TrainingContentTests.cs) cover invalid overrides and activation with resolved recruitment data. The [simulation](TRAINING.md#opening-a-site) checks actual census, ownership, culture, equipment and fiscal dependencies.

## Localization and glossary

Localization uses UTF-8 RFC 4180 CSV with this header:

```text
key,locale,text,context,variables,review_state,source_content_ids,release_marked
```

Use `|` between multiple variables or content IDs. Keys are namespaced IDs. Supported launch locales are `ko-KR` and `en-US`. Release-marked records require both locales, and release rows must be approved. Development gaps are warnings.

Validation rejects undeclared/unused variables, unbalanced message braces, plural/select messages without an `other` branch, malformed `[b]`, `[i]`, or `[color]` markup, duplicate key/locale rows, invalid UTF-8, and broken content references.

The bilingual glossary uses:

```text
term_id,ko-KR,en-US,notes,review_state
```

Both launch-language terms are mandatory.

## Research and provenance

Historical, inferred, and Romance records require source references. Disputed records require at least two sources so conflicts remain visible. `SourceReference` records preserve claim, location, confidence, notes, citation, and source tier. The rules in [Historical and Content Research Rules](content/README.md) remain authoritative.

Release assets require rights status, final SHA-256, content links, reviewer, and human approval. Offline-AI assets additionally require model/service version, date, input sources, prompt/brief, edits, and commercial-rights evidence. Live-generated, unreviewed, incomplete, or sexually explicit pre-1.0 assets are rejected from release packs.

## Commands

Run the repository-integrated validator:

```bash
./scripts/validate.sh
```

Run content operations directly:

```bash
dotnet run --project tools/Tools.ContentPipeline -- content validate
dotnet run --project tools/Tools.ContentPipeline -- content normalize --output artifacts/content
dotnet run --project tools/Tools.ContentPipeline -- content report --output artifacts/content-report.json
dotnet run --project tools/Tools.ContentPipeline -- content fixtures --output artifacts/development-fixture.json
```

Diagnostics are deterministic and include severity, code, file, JSON/row path, record ID, message, and remediation. Normalization emits ordered records, translations, glossary, enabled manifests, validation report, and aggregate registry checksum.

`ContentRegistry` uses frozen dictionaries for constant-time runtime lookup. It exports exact pack ID/version/checksum references for `SaveEnvelope`; added packs are compatible, while removed or changed required packs block load without rewriting the save. Build-manifest schema 2 stores two distinct values: `contentManifestChecksum` is the canonical checksum declared by the top-level built-in pack, while `contentRegistryChecksum` covers the aggregate validated load order. Ignored schema-1 development exports are non-evidence and must be regenerated.

## SP-04X1 development data

The base repository loader still resolves the original `core:base` and installed mods. `LoadDevelopmentRepository` also selects the versioned [core:characters_191](../data/development/characters-191/content-manifest.json) pack before mods. Built-in validation and conflict checks apply to both. The pack requires the base, keeps its own checksum and uses the existing authored v2 records. No base file or save schema changes. The development registry includes 1,324 records and 2,998 translations. Explicit `--data-root` loads an independent repository without implicitly adding the sample.

Run `dotnet run --project tools/Tools.ContentPipeline -- content campaign --output game/generated` to stage the map and character files. The character companion is schema 1 and contains normalized character state, ordered manifest references and the registry checksum. It shares the map’s localization table. Restaging removes stale build metadata. The export scripts create a fresh per-platform manifest, and the development app requires matching campaign files. Editor fallback resolves the same data from the source directory.

The export flavor determines the pack set. Production staging with `content campaign --release` writes base geography without sample translations and removes the generated character companion. Normal release rejection of development-only mods remains active. Run the repository export scripts for packaging. A direct editor export can pick up data from a previous staging operation.
