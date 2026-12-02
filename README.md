<p align="center"><img src="https://raw.githubusercontent.com/Boyhood-D/railview-switzerland/952e1ea7caee9fe470cf751870460c1cbf235c66/public/railview.svg" width="80" height="80" alt="Logo RailView Switzerland"></p>

<h1 align="center">RailView Switzerland</h1>

A map for following passenger trains across Switzerland, from SBB CFF FFS services to regional networks.

RailView will estimate train positions along the railway network using published timetables and available real-time updates. It is an independent Boyhood project, alongside [Airview](https://github.com/Boyhood-D/Airview).

## Run locally

Use Node.js 22 or newer.

```sh
npm test
npm start
```

Open [http://127.0.0.1:4173](http://127.0.0.1:4173). The starter page is ready for map integration. The first implementation will focus on one corridor before expanding to the rest of Switzerland.

## Data and coverage

- [Swiss GTFS Static](https://opentransportdata.swiss/en/cookbook/timetable-cookbook/gtfs/) supplies scheduled passenger journeys and stops.
- [Swiss GTFS Realtime](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/gtfs-rt/) supplies updates where operators provide them. The published feed does not include measured vehicle positions.
- See [the data notes](docs/DATA.md) for how estimated positions and stale updates should appear.

## Releases

See the [release checklist](docs/RELEASING.md) and [changelog](CHANGELOG.md).
