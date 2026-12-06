<p align="center"><img src="public/railview.svg" width="72" height="72" alt="RailView Switzerland logo"></p>

<h1 align="center">RailView Switzerland</h1>

A browser-based map for exploring the Swiss passenger railway network and following scheduled trains. The interface is in French.

- **[Open RailView in your browser](https://boyhood-d.github.io/railview-switzerland/)**
- **[Download the standalone HTML](https://github.com/Boyhood-D/railview-switzerland/releases/download/v0.4.0/RailView-Switzerland-v0.4.0.html)** and open it in a modern browser. All map and timetable files are embedded.
- **[Download the website ZIP](https://github.com/Boyhood-D/railview-switzerland/releases/download/v0.4.0/RailView-Switzerland-v0.4.0-Web.zip)** for static hosting. The ZIP contains the same site as the `web/` directory.

## Map and schedules

The national view labels railway stations. Selecting a train restricts the map labels to its stops within Switzerland. Select **Suivre le train** to zoom in and keep the train centred.

RailView recalculates positions every three seconds from the bundled Swiss timetable using interpolation between consecutive stops. This web version uses scheduled data. The published train coordinates are estimates and may be offset from the track. The map uses federal railway geometries and swissBOUNDARIES3D. See [data sources](docs/DATA.md) for attribution.

[Changelog](CHANGELOG.md) · [Previous releases](https://github.com/Boyhood-D/railview-switzerland/releases)
