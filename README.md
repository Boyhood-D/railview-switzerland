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

Use **Horaire → Ouvrir un horaire** to load an updated Swiss timetable ZIP. Without a timetable, the app opens a clearly labelled simulation.

## Data and coverage

The map contains the federal railway network, official Swiss place names and all railway stops present in the loaded timetable. Smaller stations and villages appear progressively as you zoom in. Directional arrows move along matched routes through the rail network. Hollow arrows identify estimates whose route could not be matched to a track.

To use live predictions, open **Settings** from the gear button and supply a personal [GTFS-RT key](https://api-manager.opentransportdata.swiss/). RailView refreshes predictions every 45 seconds and applies matched delays and cancellations. A Service Alerts subscription supplies available incident details in the train sheet. The keys stay in memory for the session.

Green indicates a confirmed prediction with under one minute of delay, yellow 1–4 minutes, orange 5–14 minutes, and red 15 minutes or more. Grey means that a realtime prediction is unavailable. The public feed supplies trip updates but publishes no measured vehicle coordinates. Freight and unscheduled movements are generally outside the passenger timetable.

See [data provenance and attribution](docs/DATA.md) and the [changelog](CHANGELOG.md).

## Build

On Windows with .NET Framework 4.8, run `powershell -ExecutionPolicy Bypass -File desktop/build.ps1`. The executable is written to `dist/RailView.exe`. Run `node --test` from the repository root to check the original web starter. See the [release checklist](docs/RELEASING.md) for packaging and verification.
