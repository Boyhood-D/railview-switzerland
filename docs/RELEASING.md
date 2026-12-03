# Release checklist

1. Run `node --test` and build the desktop executable with `desktop/build.ps1` on Windows.
2. Launch the desktop build and check light and dark themes, the full-country view, zoom, train movement, search and train details. Import current official GTFS data and check the published date coverage.
3. To generate a compact timetable for the ZIP, run the executable with `--export-schedule input.zip "Swiss timetable 2027.rail"` and wait for it to exit. Verify the resulting file with `--check-gtfs`.
4. Package the tested Windows executable and applicable timetable snapshots in one portable ZIP, with the EXE and schedules in the same folder. Generate a SHA-256 checksum for the ZIP.
5. Update the changelog and version, push to the default branch and tag the reviewed commit. Publish a GitHub Release with the tested ZIP, checksum and notes describing coverage.

The tagged workflow compiles a clean Windows artifact for comparison. The Microsoft Store requires a separate submission.
