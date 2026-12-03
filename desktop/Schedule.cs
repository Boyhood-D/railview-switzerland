using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.VisualBasic.FileIO;

sealed class Station
{
    public string Name, Id, Platform;
    public double X, Y;
    public int Population, Didok;
}
sealed class Call
{
    public Station Station;
    public int Arrival, Departure, Order;
}
sealed class Trip
{
    public string Line, Id, Service, RouteId, AgencyId, OriginalId;
    public int Number;
    public int Direction = -1;
    public List<Call> Calls = new List<Call>();
}
sealed class Schedule
{
    public List<Trip> Trips = new List<Trip>();
    public readonly Dictionary<string, Tuple<DateTime, DateTime, bool[]>> Calendar =
        new Dictionary<string, Tuple<DateTime, DateTime, bool[]>>();
    public readonly Dictionary<string, bool> Exceptions = new Dictionary<string, bool>();
    public bool Demo;
    public DateTime First = DateTime.MaxValue, Last = DateTime.MinValue;

    static string Key(string service, DateTime date) { return service + "/" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture); }
    public bool Runs(Trip trip, DateTime date)
    {
        bool active;
        if (Exceptions.TryGetValue(Key(trip.Service, date), out active)) return active;
        Tuple<DateTime, DateTime, bool[]> range;
        return Calendar.TryGetValue(trip.Service, out range) && range.Item1 <= date &&
            date <= range.Item2 && range.Item3[((int)date.DayOfWeek + 6) % 7];
    }
    static DateTime Date(string value) { return DateTime.ParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture); }
    static int Seconds(string value)
    {
        var fields = value.Split(':');
        return int.Parse(fields[0]) * 3600 + int.Parse(fields[1]) * 60 + int.Parse(fields[2]);
    }
    static void Read(ZipArchive zip, string file, bool required, Action<Func<string, string>> visit)
    {
        var entry = zip.Entries.FirstOrDefault(item => item.Name == file);
        if (entry == null)
        {
            if (required) throw new InvalidDataException("Fichier manquant : " + file);
            return;
        }
        using (var csv = new TextFieldParser(entry.Open()))
        {
            csv.SetDelimiters(",");
            var headings = csv.ReadFields();
            if (headings == null) return;
            var columns = headings.Select((name, index) => new { name, index }).ToDictionary(x => x.name, x => x.index);
            while (!csv.EndOfData)
            {
                var row = csv.ReadFields();
                visit(name => {
                    int index;
                    return columns.TryGetValue(name, out index) && index < row.Length ? row[index] : "";
                });
            }
        }
    }
    static void ReadCalls(ZipArchive zip, Dictionary<string, Trip> trips, Dictionary<string, Station> stations)
    {
        var entry = zip.Entries.FirstOrDefault(item => item.Name == "stop_times.txt");
        if (entry == null) throw new InvalidDataException("Fichier manquant : stop_times.txt");
        using (var reader = new StreamReader(entry.Open(), System.Text.Encoding.UTF8, true, 65536))
        {
            var headings = reader.ReadLine();
            if (headings == null) return;
            var names = headings.Split(',').Select(name => name.Trim('"')).ToList();
            var tripColumn = names.IndexOf("trip_id");
            var stopColumn = names.IndexOf("stop_id");
            var arrivalColumn = names.IndexOf("arrival_time");
            var departureColumn = names.IndexOf("departure_time");
            var orderColumn = names.IndexOf("stop_sequence");
            if (new[] { tripColumn, stopColumn, arrivalColumn, departureColumn, orderColumn }.Any(column => column < 0))
                throw new InvalidDataException("Colonnes GTFS manquantes dans stop_times.txt.");
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                Trip trip;
                if (tripColumn == 0)
                {
                    int comma = line.IndexOf(',');
                    if (comma < 0 || (!trips.ContainsKey(line.Substring(0, comma).Trim('"')) && (line[0] != '"' || line[comma - 1] == '"'))) continue;
                }
                // The Swiss export puts numeric times and opaque IDs in these columns.
                // Fall back to the CSV parser if a row contains an escaped quote or quoted comma.
                var fields = line.Split(',');
                if (fields.Length != names.Count || line.IndexOf("\"\"", StringComparison.Ordinal) >= 0)
                {
                    using (var csv = new TextFieldParser(new StringReader(line)))
                    {
                        csv.SetDelimiters(",");
                        fields = csv.ReadFields();
                    }
                }
                Station station;
                if (fields == null || fields.Length < names.Count ||
                    !trips.TryGetValue(fields[tripColumn].Trim('"'), out trip) ||
                    !stations.TryGetValue(fields[stopColumn].Trim('"'), out station)) continue;
                var arrival = fields[arrivalColumn].Trim('"');
                var departure = fields[departureColumn].Trim('"');
                if (arrival.Length == 0 || departure.Length == 0) continue;
                trip.Calls.Add(new Call { Station = station, Arrival = Seconds(arrival), Departure = Seconds(departure),
                    Order = int.Parse(fields[orderColumn].Trim('"'), CultureInfo.InvariantCulture) });
            }
        }
    }

    void Include(DateTime start, DateTime end)
    {
        if (start < First) First = start;
        if (end > Last) Last = end;
    }
    public void Export(string path)
    {
        var stations = Trips.SelectMany(trip => trip.Calls).Select(call => call.Station).Distinct().ToArray();
        var index = stations.Select((station, position) => new { station, position }).ToDictionary(item => item.station, item => item.position);
        using (var writer = new BinaryWriter(new GZipStream(File.Create(path), CompressionLevel.Optimal)))
        {
            writer.Write("RailView.4");
            writer.Write(First.Ticks);
            writer.Write(Last.Ticks);
            writer.Write(Calendar.Count);
            foreach (var item in Calendar)
            {
                writer.Write(item.Key);
                writer.Write(item.Value.Item1.Ticks);
                writer.Write(item.Value.Item2.Ticks);
                foreach (bool day in item.Value.Item3) writer.Write(day);
            }
            writer.Write(Exceptions.Count);
            foreach (var item in Exceptions) { writer.Write(item.Key); writer.Write(item.Value); }
            writer.Write(stations.Length);
            foreach (var station in stations)
            {
                writer.Write(station.Id);
                writer.Write(station.Name);
                writer.Write(station.Platform ?? "");
                writer.Write(station.Didok);
                writer.Write(station.X);
                writer.Write(station.Y);
            }
            writer.Write(Trips.Count);
            foreach (var trip in Trips)
            {
                writer.Write(trip.Id);
                writer.Write(trip.Line);
                writer.Write(trip.Service);
                writer.Write(trip.RouteId ?? "");
                writer.Write(trip.AgencyId ?? "");
                writer.Write(trip.Direction);
                writer.Write(trip.OriginalId ?? "");
                writer.Write(trip.Number);
                writer.Write(trip.Calls.Count);
                foreach (var call in trip.Calls)
                {
                    writer.Write(index[call.Station]);
                    writer.Write(call.Arrival);
                    writer.Write(call.Departure);
                    writer.Write(call.Order);
                }
            }
        }
    }

    static Schedule LoadSnapshot(string path)
    {
        var data = new Schedule();
        using (var reader = new BinaryReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress)))
        {
            var format = reader.ReadString();
            if (format != "RailView.1" && format != "RailView.2" && format != "RailView.3" && format != "RailView.4") throw new InvalidDataException("Archive RailView incompatible.");
            data.First = new DateTime(reader.ReadInt64());
            data.Last = new DateTime(reader.ReadInt64());
            int calendarCount = reader.ReadInt32();
            for (int i = 0; i < calendarCount; i++)
            {
                string service = reader.ReadString();
                var start = new DateTime(reader.ReadInt64());
                var end = new DateTime(reader.ReadInt64());
                bool[] days = new bool[7];
                for (int day = 0; day < 7; day++) days[day] = reader.ReadBoolean();
                data.Calendar.Add(service, Tuple.Create(start, end, days));
            }
            int exceptionCount = reader.ReadInt32();
            for (int i = 0; i < exceptionCount; i++) data.Exceptions.Add(reader.ReadString(), reader.ReadBoolean());
            var stations = new Station[reader.ReadInt32()];
            for (int i = 0; i < stations.Length; i++)
                stations[i] = new Station { Id = reader.ReadString(), Name = reader.ReadString(),
                    Platform = format == "RailView.3" || format == "RailView.4" ? reader.ReadString() : "",
                    Didok = format == "RailView.4" ? reader.ReadInt32() : 0, X = reader.ReadDouble(), Y = reader.ReadDouble() };
            int tripCount = reader.ReadInt32();
            for (int i = 0; i < tripCount; i++)
            {
                var trip = new Trip { Id = reader.ReadString(), Line = reader.ReadString(), Service = reader.ReadString() };
                if (format != "RailView.1")
                {
                    trip.RouteId = reader.ReadString();
                    trip.AgencyId = reader.ReadString();
                    trip.Direction = reader.ReadInt32();
                    if (format == "RailView.4") { trip.OriginalId = reader.ReadString(); trip.Number = reader.ReadInt32(); }
                }
                int callCount = reader.ReadInt32();
                for (int j = 0; j < callCount; j++)
                    trip.Calls.Add(new Call { Station = stations[reader.ReadInt32()], Arrival = reader.ReadInt32(),
                        Departure = reader.ReadInt32(), Order = reader.ReadInt32() });
                data.Trips.Add(trip);
            }
        }
        return data;
    }

    public static Schedule Load(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".rail", StringComparison.OrdinalIgnoreCase)) return LoadSnapshot(path);
        var result = new Schedule();
        var stations = new Dictionary<string, Station>();
        var routes = new Dictionary<string, Tuple<string, string>>();
        var trips = new Dictionary<string, Trip>();
        using (var zip = ZipFile.OpenRead(path))
        {
            Read(zip, "routes.txt", true, row => {
                int type;
                if (!int.TryParse(row("route_type"), out type) || (type != 2 && (type < 100 || type > 117))) return;
                var line = row("route_short_name");
                routes[row("route_id")] = Tuple.Create(line.Length > 0 ? line : row("route_long_name"), row("agency_id"));
            });
            Read(zip, "trips.txt", true, row => {
                Tuple<string, string> route;
                var routeId = row("route_id");
                if (!routes.TryGetValue(routeId, out route)) return;
                var id = row("trip_id");
                int direction, number;
                int.TryParse(row("trip_short_name"), NumberStyles.None, CultureInfo.InvariantCulture, out number);
                if (!int.TryParse(row("direction_id"), out direction)) direction = -1;
                trips[id] = new Trip { Id = id, Line = route.Item1, Service = row("service_id"),
                    RouteId = routeId, AgencyId = route.Item2, Direction = direction, OriginalId = row("original_trip_id"), Number = number };
            });
            Read(zip, "stops.txt", true, row => {
                double x, y;
                int didok;
                int.TryParse(row("didok"), NumberStyles.None, CultureInfo.InvariantCulture, out didok);
                if (double.TryParse(row("stop_lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
                    double.TryParse(row("stop_lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                    stations[row("stop_id")] = new Station { Name = row("stop_name"), Id = row("stop_id"), Platform = row("platform_code"), Didok = didok, X = x, Y = y };
            });
            Read(zip, "calendar.txt", false, row => {
                var start = Date(row("start_date"));
                var end = Date(row("end_date"));
                bool[] days = "monday tuesday wednesday thursday friday saturday sunday".Split(' ').Select(day => row(day) == "1").ToArray();
                result.Calendar[row("service_id")] = Tuple.Create(start, end, days);
                result.Include(start, end);
            });
            Read(zip, "calendar_dates.txt", false, row => {
                var date = Date(row("date"));
                var active = row("exception_type") == "1";
                result.Exceptions[Key(row("service_id"), date)] = active;
                if (active) result.Include(date, date);
            });
            ReadCalls(zip, trips, stations);
        }
        foreach (var trip in trips.Values.Where(item => item.Calls.Count > 1))
        {
            trip.Calls.Sort((left, right) => left.Order.CompareTo(right.Order));
            result.Trips.Add(trip);
        }
        if (result.Trips.Count == 0 || result.First > result.Last)
            throw new InvalidDataException("Aucun horaire ferroviaire exploitable dans cette archive.");
        return result;
    }
}

sealed class ServiceWindow
{
    const int Interval = 900;
    readonly Dictionary<int, List<Trip>> buckets = new Dictionary<int, List<Trip>>();
    readonly List<Trip> adjusted = new List<Trip>();
    readonly List<Trip> active;
    readonly DateTime date, currentDay;

    public ServiceWindow(Schedule schedule, DateTime date, DateTime currentDay)
    {
        this.date = date;
        this.currentDay = currentDay;
        active = schedule.Trips.Where(trip => schedule.Runs(trip, date)).ToList();
        foreach (var trip in active)
        {
            int start = trip.Calls[0].Arrival / Interval;
            int end = trip.Calls[trip.Calls.Count - 1].Departure / Interval;
            for (int time = start; time <= end; time++)
            {
                List<Trip> bucket;
                if (!buckets.TryGetValue(time, out bucket)) buckets.Add(time, bucket = new List<Trip>());
                bucket.Add(trip);
            }
        }
    }

    public void Apply(Realtime feed)
    {
        adjusted.Clear();
        if (feed == null) return;
        foreach (var trip in active)
            if (feed.Find(trip, date, currentDay) != null) adjusted.Add(trip);
    }

    public IEnumerable<Trip> At(double seconds, bool haveUpdates)
    {
        int bucket = (int)seconds / Interval;
        List<Trip> scheduled;
        if (buckets.TryGetValue(bucket, out scheduled))
            foreach (var trip in scheduled) yield return trip;
        if (!haveUpdates) yield break;
        foreach (var trip in adjusted)
        {
            if (trip.Calls[0].Arrival / Interval <= bucket &&
                trip.Calls[trip.Calls.Count - 1].Departure / Interval >= bucket) continue;
            yield return trip;
        }
    }
}
