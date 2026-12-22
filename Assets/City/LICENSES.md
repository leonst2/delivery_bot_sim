# City Asset Licenses

The city's geometry is built from Unity's built-in primitives (Plane, Cube, Cylinder) and, for the Augsburg section, from
OpenStreetMap data (see below).
The concrete-slab and asphalt textures and materials in `Surfaces/` are generated in the project by
**Tools > City > Build Surfaces** (no third-party textures). The other materials were created by the project team.

## Third-party assets

| Asset | Source | Author | License | Files | Date added |
|---|---|---|---|---|---|
| OSM snapshot of the Augsburg city centre section (bbox 48.35765, 10.89730, 48.36025, 10.90568), fetched with `scripts/fetch_osm.py` | OpenStreetMap via the Overpass API (https://overpass-api.de) | © OpenStreetMap contributors | ODbL 1.0 (https://opendatacommons.org/licenses/odbl/1-0/) | `Osm/augsburg/snapshot.osm.json` | 2026-12-15 |
| OSM snapshot of the same section for the map `augsburg_koe` (bbox 48.35765, 10.89730, 48.36025, 10.90568), fetched with Tools > City > New Map from GeoJSON | OpenStreetMap via the Overpass API (https://overpass-api.de) | © OpenStreetMap contributors | ODbL 1.0 (https://opendatacommons.org/licenses/odbl/1-0/) | `Osm/augsburg_koe/snapshot.osm.json` | 2026-12-21 |
| OSM snapshot of the larger Augsburg area for the map `augsburg_large` (bbox 48.35772, 10.88751, 48.36769, 10.90751, about 1482 × 1108 m), fetched with Tools > City > New Map from GeoJSON | OpenStreetMap via the Overpass API (https://overpass-api.de) | © OpenStreetMap contributors | ODbL 1.0 (https://opendatacommons.org/licenses/odbl/1-0/) | `Osm/augsburg_large/snapshot.osm.json` | 2026-12-21 |
| OSM snapshot of the Augsburg old town for the map `augsburg_oldtown` (polygon area, bbox 48.3539515, 10.884438, 48.3700167, 10.9108421, about 1957 × 1786 m, OSM base 2026-12-22T12:04:35Z), fetched with Tools > City > New Map from GeoJSON | OpenStreetMap via the Overpass API (https://overpass-api.de) | © OpenStreetMap contributors | ODbL 1.0 (https://opendatacommons.org/licenses/odbl/1-0/) | `Osm/augsburg_oldtown/snapshot.osm.json` | 2026-12-22 |

Maps derived from the OSM snapshot (occupancy, coarse and zone rasters exported from the generated city) are derived
databases under the ODbL. They must carry the attribution "© OpenStreetMap contributors" and stay under the same licence
when shared.
