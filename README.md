<p align="center"><img src="public/railview.svg" width="80" height="80" alt="RailView Switzerland logo"></p>

<h1 align="center">RailView Switzerland</h1>

A portable Windows map for exploring Switzerland’s rail network and following scheduled passenger trains. The desktop interface is in French.

**[Download Windows preview 0.3.0 — train tracking](https://github.com/Boyhood-D/railview-switzerland/releases/download/v0.3.0-preview.1/RailView-Switzerland-v0.3.0-preview.1-Windows.zip)**

[Preview notes and screenshot](https://github.com/Boyhood-D/railview-switzerland/releases/tag/v0.3.0-preview.1) · [Download stable Windows release](https://github.com/Boyhood-D/railview-switzerland/releases/latest)

![RailView Switzerland in dark mode, displaying the national rail network and the demonstration train list](docs/preview-dark.png)

[Light theme](docs/preview.png) · [Train sheet](docs/train-details.png) · [Settings](docs/settings.png)

## Run

1. Download the Windows ZIP and extract the entire folder.
2. Open `RailView.exe`. Keep the supplied `.rail` schedules alongside the executable so the current timetable loads automatically.
3. Move around the map by dragging or using the arrow keys. Zoom with the mouse wheel or the plus and minus keys. **Recentrer** restores the national view.
4. Search by line or stop, then select a train for its next stop. The train sheet opens on click and shows the next stop, expected time, planned platform and journey timeline. Ctrl+F focuses search.

Use **Horaire → Ouvrir un horaire** to load an updated Swiss timetable ZIP. Without a timetable, the app opens a clearly labelled simulation.

## Preferences

The settings toolbar lets you choose the theme, marker size, visible map layers, reduced motion, click behaviour and prediction refresh frequency. Saving preferences is optional and writes `RailView.settings` next to the executable. API keys remain in memory for the session.

## Data and coverage

The map contains the federal railway network, official Swiss place names and all railway stops present in the loaded timetable. Smaller stations and villages appear progressively as you zoom in. Directional arrows move along matched routes through the rail network. Train estimates are recalculated every three seconds. Only positions inside the Swiss border are included, including the Swiss portions of international trips. Hollow arrows identify estimates whose route could not be matched to a track.

To use live predictions, open **Settings** from the gear button and supply a personal [GTFS-RT key](https://api-manager.opentransportdata.swiss/). RailView polls predictions every 35 seconds by default and applies matched delays and cancellations. A Service Alerts subscription supplies available incident details in the train sheet. The keys stay in memory for the session.

Planned platforms use the official GTFS platform code when supplied. The train sheet shows the scheduled time alongside a matching arrival prediction. The optional [Train Formation Service](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/formationsdaten/) supplies coaches, equipment and sectors for supported operators and verified journeys. Request formation on demand from the train sheet after entering a dedicated key.

Green indicates a confirmed prediction with under one minute of delay, yellow 1–4 minutes, orange 5–14 minutes, and red 15 minutes or more. Grey means that a realtime prediction is unavailable. The demonstration uses simulated delays to illustrate all five colours. The public feed supplies trip updates but publishes no measured vehicle coordinates. Freight and unscheduled movements are generally outside the passenger timetable.

See [data provenance and attribution](docs/DATA.md) and the [changelog](CHANGELOG.md).

## Build

On Windows with .NET Framework 4.8, run `powershell -ExecutionPolicy Bypass -File desktop/build.ps1`. The executable is written to `dist/RailView.exe`. Run `node --test` from the repository root to check the original web starter. See the [release checklist](docs/RELEASING.md) for packaging and verification.
