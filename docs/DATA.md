# Data and coverage

- Rail geometries come from the Federal Office of Transport (FOT), [Swiss railway network](https://www.bav.admin.ch/de/schienennetz-id-981). The release map includes all 3,486 features in the downloaded Segment layer, including standard, narrow-gauge and rack infrastructure represented by that dataset. Source snapshot reports 25 October 2026.
- The national outline and location labels come from [swissBOUNDARIES3D](https://www.swisstopo.admin.ch/en/landscape-model-swissboundaries3d) and [swissNAMES3D](https://opendata.swiss/en/dataset/swissnames3d), © swisstopo. RailView includes 55,013 populated places, progressively reveals labels and hides collisions. The geometry is converted from LV95 using the Swiss approximation formula and simplified at screen scale when drawn.
- [Swiss timetable 2026](https://data.opentransportdata.swiss/en/dataset/timetable-2026-gtfs2020) and [Swiss timetable 2027](https://data.opentransportdata.swiss/en/dataset/timetable-2027-gtfs2020) are published by Business office SKI for the Federal Office of Transport. The optional packaged snapshots contain only timetable rail rows from the exports dated 2 December 2026. Import a newer GTFS ZIP when available.
- [Swiss GTFS Realtime](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/gtfs-rt/) is polled with the user’s personal key. Identifiers must match the relevant static export. Updates older than three minutes are ignored. Predictions are used where available and are not measured vehicle coordinates. A missing update leaves the train on its timetable estimate.
- Train position is estimated from successive stops and their scheduled or predicted times. RailView follows a plausible connected path through the FOT network when it can associate both stops. A hollow arrow marks an unmatched interpolation. This does not establish the exact path or track taken by a train.
- [Swiss GTFS-RT Service Alerts](https://opentransportdata.swiss/en/cookbook/event-cookbook/gtfs-sa/) provide operational notices when available. The app distinguishes alerts matched to a specific train from broader line alerts. With no compatible alert, the delay reason remains unavailable.
- Train coverage includes rail journeys present in the loaded passenger timetable. Freight, special or unscheduled movements may be absent. Station dots and labels are derived from all railway stops in that timetable, including stops without a current train.
- Planned platforms come from the Swiss GTFS `platform_code` field. Blank platform values are left unspecified. The app does not infer real-time platform changes from the static timetable. See [Swiss GTFS platform information](https://opentransportdata.swiss/en/cookbook/timetable-cookbook/gtfs/).
- [Formation Service v2](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/formationsdaten/) uses the train number, operating date and supported operator. A response must match the original journey ID or the scheduled endpoint sequence before formation details appear.

## Regenerate the map

Download the [French FOT GeoPackage](https://data.geo.admin.ch/ch.bav.schienennetz/schienennetz/schienennetz_2056_fr.gpkg), the LV95 swissNAMES3D point CSV and the LV95 swissBOUNDARIES3D GeoPackage from the federal catalogue. On Node.js 24 or later, run:

```text
node desktop/import-map.mjs railway.gpkg names.csv boundaries.gpkg desktop/map.gz
```

- The Swiss boundary dataset filters each estimated position. An international service is displayed only while its estimated position is inside Switzerland.
- The map recalculates positions every three seconds using the latest timetable and prediction data. The official forecast feed is polled every 35 seconds by default to stay below its limit of two requests per minute.
