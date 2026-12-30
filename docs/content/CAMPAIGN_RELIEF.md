# Campaign relief and map data

## Scope

This is an illustrated backdrop for the M2 Central Plains campaign. It uses measured modern relief and hydrography, with inferred administrative groupings. The year 191 identifies the campaign. River courses, sediment, coastlines and settlement locations have changed. In particular the lower Yellow River is a contemporary geographic reference. No precise 191 river course, jurisdiction, shore, or military occupation is asserted by these textures.

## Sources and rights

- **Elevation**. NOAA National Centers for Environmental Information, 2022, [ETOPO 2022 15 Arc-Second Global Relief Model](https://doi.org/10.25921/fd45-gt74), accessed 2026-12-30. The [dataset record](https://www.ncei.noaa.gov/metadata/geoportal/rest/metadata/item/gov.noaa.ngdc.mgg.dem:etopo_2022/html) identifies CC0 1.0. The eight [surface elevation GeoTIFFs](https://www.ngdc.noaa.gov/mgg/global/relief/ETOPO2022/data/15s/15s_surface_elev_gtif/) have northern edges at 30 and 45 degrees north and western edges at 75, 90, 105 and 120 degrees east. Confidence is high for large modern mountain ranges. Exaggerated shading has no tactical meaning.
- **Land, lakes and drainages**. Made with Natural Earth. [1:10m physical vectors](https://www.naturalearthdata.com/downloads/10m-physical-vectors/), accessed 2026-12-30, [public domain](https://www.naturalearthdata.com/about/terms-of-use/). Source archives are [land](https://naturalearth.s3.amazonaws.com/10m_physical/ne_10m_land.zip), [lakes](https://naturalearth.s3.amazonaws.com/10m_physical/ne_10m_lakes.zip) and [rivers and lake centerlines](https://naturalearth.s3.amazonaws.com/10m_physical/ne_10m_rivers_lake_centerlines.zip). Inland water is generalized. Unnamed dams, changes after antiquity, and small tributaries remain sources of uncertainty.
- **Administrative grouping**. The [existing anchor snapshot](../../data/research/later-han-locations.json) credits the Dharma Drum Institute of Liberal Arts (DILA), Buddhist Studies Place Authority Database, [source revision](https://github.com/DILA-edu/Authority-Databases/tree/385e3f557285d7a60346f85d698193e19b6cea2f). The derived grouping layer `han-areas.png` is made available under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). The project projected and grouped the positions using its [Later Han hierarchy](../../data/research/later-han-administrative-units.json). Group edges and letter positions are low-confidence design inferences. The earlier hierarchy and its provisional readings retain the limitations in the [campaign guide](../CAMPAIGN_GEOGRAPHY.md). No Romance or user reference map imagery is used.

## Numeric layers

The following Git LFS files are lossless, four-channel GIS data. The shader supplies the pigments, paper, lighting, coastal ripples, line work and highlights. C# draws the landmarks and controls. No generated illustration, portrait, external font file, live service, or model is needed.

| Data | Sampling | Contents |
|---|---|---|
| [han-relief.png](../../game/assets/textures/han-relief.png) | 5,400 × 3,240 over 85–135°E, 15–45°N | Elevation, hillshade, signed coastal distance, inverse river coverage |
| [han-plains.png](../../game/assets/textures/han-plains.png) | 2,400 × 1,920 over 108–118°E, 31–39°N | Native 15 arc-second spacing over the strategic area with the same channel layout |
| [han-areas.png](../../game/assets/textures/han-areas.png) | 3,000 × 1,800 over the overview extent | One-based region and district indices in canonical graph order, distance to each tier's grouping edge. Water and ungrouped space use index zero. |

Elevation is averaged into north-up cells. Red stores square-root normalized elevation up to 5,600 m. Green combines northwest light on gradients smoothed at 0.9, 3.2 and 11 cells, with local relief relative to a nine-cell neighborhood. Coast distance uses the land polygon minus lake polygons, measured from both sides of the shoreline. River coverage uses wider strokes for the Yellow and Yangtze. Overlap between the close and overview grids is blended at runtime.

The administrative grid starts with an inverse-distance vote among the nine nearest projected locality anchors, exponent 2.65. Distance-limited coverage, smoothed weights and deterministic edge displacement with seed 191 soften sparse outer areas. Each district inherits its parent region. Alpha reserves its lower range for lossless Godot import. The renderer verifies the ordered ID, parent and anchor fingerprint before using these indices. A changed hierarchy disables the grouping layer until it is rebuilt. No commands, saves, legal claims or path searches consume it.

[Input and output SHA-256 values](campaign-relief.sha256) identify this preparation. The land, lake and river source ZIP names are shortened in that inventory. The numeric layers remain independent of the gameplay content registry. Human review of the new presentation and its historical interpretation is still open.

## County-level subdivision

The 1,160 locality polygons are low-confidence design inferences from the existing DILA-derived anchors and district mask, under the same CC BY-SA 3.0 terms as the grouping layer. No surveyed county borders have been added. The source hierarchy includes 1,014 xian, 108 houguo and 38 other county-rank units. Some locality coordinates and the outer edges of the parent districts remain uncertain.

At initialization, `LocalityPartition` reserves distinct points already inside their recorded parent district. For this layout 65 points are outside the illustrated parent, including seven on water or unassigned cells. Four further points share an anchor with another member of the same district. In canonical ID order the renderer assigns each remaining marker the nearest free parent cell center with at least four atlas pixels of separation from reserved sites. These 69 adjustments affect only presentation. Outliers can move substantially, so the displayed seats are unsuitable for historical distance measurements.

The CPU picker and relief shader use the same gently warped nearest-site subdivision. Each row of the generated site table covers one parent district. Locality keys are one-based canonical indices for the current layout only. Water and unassigned cells have no sites. The visible rim uses the two closest sites within the parent and the existing district edge. Changes to the graph fingerprint disable both the parent and locality overlays. The table is rebuilt in memory and never enters saves or command validation.
