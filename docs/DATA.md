# Data and position estimates

1. Import Swiss GTFS Static schedules and select a passenger rail corridor for the first integration.
2. Match GTFS Realtime Trip Updates to scheduled journeys. Apply stop-level predictions and honour cancellations.
3. Estimate progress along a verified rail path between the two latest relevant stops. Keep the marker at a stop during its scheduled or predicted dwell time.
4. Label markers as **Estimated · real-time updates**, **Estimated · timetable only**, or **Estimated · updates stale**. Keep the timestamp of the latest successful update visible.

Keep the feed key on the server, share one cached feed across clients, and respect the provider limits. Check route geometry coverage and attribution requirements before adding a map layer. Keep development fixtures fictional or properly attributed.

The initial scope is scheduled passenger trains. The Swiss open feed does not provide measured vehicle coordinates.

[Swiss mobility open data platform](https://opentransportdata.swiss/en/cookbook/realtime-prediction-cookbook/gtfs-rt/)
