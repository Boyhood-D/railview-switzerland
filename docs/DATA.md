# Data and coverage

- Rail geometries come from the Federal Office of Transport (FOT), [Swiss railway network](https://www.bav.admin.ch/de/schienennetz-id-981). The release map includes all 3,486 features in the downloaded Segment layer, including standard, narrow-gauge and rack infrastructure represented by that dataset. Source snapshot reports 25 October 2026.
- The national outline and location labels come from [swissBOUNDARIES3D](https://www.swisstopo.admin.ch/en/landscape-model-swissboundaries3d) and [swissNAMES3D](https://opendata.swiss/en/dataset/swissnames3d), © swisstopo. RailView displays populated-place labels progressively and hides collisions. The geometry is converted from LV95 using the Swiss approximation formula and simplified at screen scale when drawn.
- [Swiss timetable 2026](https://data.opentransportdata.swiss/en/dataset/timetable-2026-gtfs2020) and [Swiss timetable 2027](https://data.opentransportdata.swiss/en/dataset/timetable-2027-gtfs2020) are published by Business office SKI for the Federal Office of Transport. The optional packaged snapshots contain only timetable rail rows from the exports dated 2 December 2026. Import a newer GTFS ZIP when available.
- [Swiss GTFS Realtime](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/gtfs-rt/) is polled with the user’s personal key. Identifiers must match the relevant static export. Updates older than three minutes are ignored. Predictions are used where available and are not measured vehicle coordinates. A missing update leaves the train on its timetable estimate.
- Train marker motion uses the times and coordinates of successive stops. Segment geometries on the map come independently from the FOT. Interpolation does not identify the train’s exact track. Services absent from the public timetable, including most freight and unscheduled movements, are not modelled.

## Regenerate the map

Download the [French FOT GeoPackage](https://data.geo.admin.ch/ch.bav.schienennetz/schienennetz/schienennetz_2056_fr.gpkg), the LV95 swissNAMES3D point CSV and the LV95 swissBOUNDARIES3D GeoPackage from the federal catalogue. On Node.js 24 or later, run:

```text
node desktop/import-map.mjs railway.gpkg names.csv boundaries.gpkg desktop/map.gz
```
