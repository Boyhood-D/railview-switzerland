<p align="center"><img src="public/railview.svg" width="80" height="80" alt="RailView Switzerland logo"></p>

<h1 align="center">RailView Switzerland</h1>

A portable Windows map for exploring Switzerland’s rail network and following scheduled passenger trains. The desktop interface is in French.

[Download the Windows portable release](https://github.com/Boyhood-D/railview-switzerland/releases/latest)

![RailView Switzerland in dark mode, displaying the national rail network and the demonstration train list](docs/preview-dark.png)

[View the light theme](docs/preview.png)

## Run

1. Download the Windows ZIP and extract the entire folder.
2. Open `RailView.exe`. Keep the supplied `.rail` schedules alongside the executable so the current timetable loads automatically.
3. Move around the map by dragging or using the arrow keys. Zoom with the mouse wheel or the plus and minus keys. **Recentrer** restores the national view.
4. Search by line or stop, then select a train for its next stop. **Voir la fiche du train** opens the full stop list and available predictions.

Use **Ouvrir un horaire GTFS** to load an updated Swiss timetable ZIP. Without a timetable, the app opens a clearly labelled simulation.

## Data and coverage

The map contains the federal railway network and official Swiss place names. Names appear progressively as you zoom in. Train positions are estimates interpolated between timetable stops. The network lines show official infrastructure geometry, while estimated markers can fall away from a line between stops.

To use live predictions, choose **Configurer les retards en direct** and supply a personal [GTFS-RT key](https://api-manager.opentransportdata.swiss/). The app requests updates every 45 seconds, applies matched delay predictions and skips matched cancellations. The key stays in memory for the session. Coverage depends on train services and dates in the loaded timetable and the operators contributing realtime updates. The public feed supplies trip updates and publishes no measured vehicle coordinates. Freight and unscheduled movements are generally outside the passenger timetable.

See [data provenance and attribution](docs/DATA.md) and the [changelog](CHANGELOG.md).

## Build

On Windows with .NET Framework 4.8, run `powershell -ExecutionPolicy Bypass -File desktop/build.ps1`. The executable is written to `dist/RailView.exe`. Run `node --test` from the repository root to check the original web starter. See the [release checklist](docs/RELEASING.md) for packaging and verification.
