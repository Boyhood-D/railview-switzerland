using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Text;
using System.Threading.Tasks;

sealed class Prediction
{
    public int? Delay;
    public long? Time;
}

sealed class TripUpdate
{
    public bool Cancelled;
    public int? Delay;
    public readonly Dictionary<int, Prediction> BySequence = new Dictionary<int, Prediction>();
    public readonly Dictionary<string, Prediction> ByStation = new Dictionary<string, Prediction>();

    public int? DelayAt(Call call, DateTime date, TimeZoneInfo zone)
    {
        return DelayAtStop(call, date, zone) ?? Delay;
    }

    public int? DelayThrough(List<Call> calls, int index, DateTime date, TimeZoneInfo zone)
    {
        for (int i = index; i >= 0; i--)
        {
            int? value = DelayAtStop(calls[i], date, zone);
            if (value.HasValue) return value;
        }
        return Delay;
    }

    int? DelayAtStop(Call call, DateTime date, TimeZoneInfo zone)
    {
        Prediction value;
        if (BySequence.TryGetValue(call.Order, out value) ||
            (call.Station != null && !string.IsNullOrEmpty(call.Station.Id) && ByStation.TryGetValue(call.Station.Id, out value)))
        {
            if (value.Delay.HasValue) return value.Delay;
            if (value.Time.HasValue)
            {
                var predicted = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeSeconds(value.Time.Value).UtcDateTime, zone);
                return (int)(predicted - date.AddSeconds(call.Arrival)).TotalSeconds;
            }
        }
        return null;
    }
}

sealed class Realtime
{
    public DateTime Timestamp;
    readonly Dictionary<string, TripUpdate> updates = new Dictionary<string, TripUpdate>();

    public TripUpdate Find(Trip trip, DateTime date, DateTime currentDate)
    {
        TripUpdate update;
        string suffix = "/" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        if (updates.TryGetValue(trip.Id + suffix, out update) ||
            (!string.IsNullOrEmpty(trip.OriginalId) && updates.TryGetValue(trip.OriginalId + suffix, out update))) return update;
        if (date != currentDate) return null;
        return updates.TryGetValue(trip.Id + "/", out update) ||
            (!string.IsNullOrEmpty(trip.OriginalId) && updates.TryGetValue(trip.OriginalId + "/", out update)) ? update : null;
    }

    public static async Task<Realtime> Fetch(string token)
    {
        return Parse(await Download(token, "gtfs-rt").ConfigureAwait(false));
    }

    public static async Task<ServiceAlerts> FetchAlerts(string token)
    {
        return ParseAlerts(await Download(token, "gtfs-sa").ConfigureAwait(false));
    }

    static async Task<byte[]> Download(string token, string endpoint)
    {
        using (var handler = new HttpClientHandler { AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
        using (var client = new HttpClient(handler))
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
        using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.opentransportdata.swiss/la/" + endpoint))
        {
            request.Headers.UserAgent.ParseAdd("RailView-Switzerland/0.2");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                using (var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var content = new MemoryStream())
                {
                    var buffer = new byte[32768];
                    int read;
                    while ((read = await body.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        if (content.Length + read > 64 * 1024 * 1024) throw new InvalidDataException("Flux GTFS-RT trop volumineux.");
                        content.Write(buffer, 0, read);
                    }
                    return content.ToArray();
                }
            }
        }
    }

    public static Realtime Parse(byte[] data)
    {
        var feed = new Realtime();
        foreach (var field in new Wire(data).Fields())
        {
            if (field.Number == 1 && field.Child != null)
            {
                foreach (var header in field.Child.Fields())
                    if (header.Number == 3 && header.Child == null)
                        feed.Timestamp = DateTimeOffset.FromUnixTimeSeconds((long)header.Value).UtcDateTime;
            }
            else if (field.Number == 2 && field.Child != null)
            {
                foreach (var entity in field.Child.Fields())
                    if (entity.Number == 3 && entity.Child != null) feed.ReadTrip(entity.Child);
            }
        }
        if (feed.Timestamp == DateTime.MinValue) throw new InvalidDataException("Horodatage GTFS-RT manquant.");
        return feed;
    }

    public static ServiceAlerts ParseAlerts(byte[] data)
    {
        var catalog = new ServiceAlerts();
        foreach (var field in new Wire(data).Fields())
        {
            if (field.Child == null) continue;
            if (field.Number == 1)
            {
                foreach (var header in field.Child.Fields())
                    if (header.Number == 3) catalog.Timestamp = DateTimeOffset.FromUnixTimeSeconds((long)header.Value).UtcDateTime;
            }
            if (field.Number != 2) continue;
            foreach (var entity in field.Child.Fields())
            {
                if (entity.Number != 5 || entity.Child == null) continue;
                var alert = new ServiceAlert();
                foreach (var value in entity.Child.Fields())
                {
                    if (value.Number == 1 && value.Child != null)
                    {
                        long start = 0, end = long.MaxValue;
                        foreach (var period in value.Child.Fields())
                        {
                            if (period.Number == 1) start = (long)period.Value;
                            if (period.Number == 2) end = (long)period.Value;
                        }
                        alert.Periods.Add(Tuple.Create(start, end));
                    }
                    if (value.Number == 5 && value.Child != null) alert.Targets.Add(ReadTarget(value.Child));
                    if (value.Number == 6) alert.Cause = (int)value.Value;
                    if (value.Number == 10 && value.Child != null) alert.Title = Translate(value.Child);
                    if (value.Number == 11 && value.Child != null) alert.Description = Translate(value.Child);
                }
                if (alert.Targets.Count > 0 && (alert.Cause > 2 || !string.IsNullOrWhiteSpace(alert.Title) ||
                    !string.IsNullOrWhiteSpace(alert.Description))) catalog.Items.Add(alert);
            }
        }
        return catalog;
    }

    static AlertTarget ReadTarget(Wire message)
    {
        var target = new AlertTarget();
        foreach (var field in message.Fields())
        {
            if (field.Number == 1) target.Agency = field.Text;
            if (field.Number == 2) target.Route = field.Text;
            if (field.Number == 5) target.Stop = field.Text;
            if (field.Number == 6) target.Direction = (int)field.Value;
            if (field.Number != 4 || field.Child == null) continue;
            foreach (var trip in field.Child.Fields())
            {
                if (trip.Number == 1) target.Trip = trip.Text;
                if (trip.Number == 3) target.Date = trip.Text;
                if (trip.Number == 5 && string.IsNullOrEmpty(target.Route)) target.Route = trip.Text;
                if (trip.Number == 8) target.OriginalTrip = trip.Text;
            }
        }
        return target;
    }

    static string Translate(Wire message)
    {
        string fallback = "";
        foreach (var field in message.Fields())
        {
            if (field.Number != 1 || field.Child == null) continue;
            string text = "", language = "";
            foreach (var value in field.Child.Fields())
            {
                if (value.Number == 1) text = value.Text;
                if (value.Number == 2) language = value.Text;
            }
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (language.StartsWith("fr", StringComparison.OrdinalIgnoreCase)) return text.Trim();
            if (fallback.Length == 0) fallback = text.Trim();
        }
        return fallback;
    }

    void ReadTrip(Wire message)
    {
        var update = new TripUpdate();
        string id = "", original = "", date = "";
        bool applicable = true;
        foreach (var field in message.Fields())
        {
            if (field.Number == 1 && field.Child != null)
            {
                foreach (var trip in field.Child.Fields())
                {
                    if (trip.Number == 1) id = trip.Text;
                    if (trip.Number == 3) date = trip.Text;
                    if (trip.Number == 4)
                    {
                        update.Cancelled = trip.Value == 3 || trip.Value == 7;
                        applicable = trip.Value == 0 || update.Cancelled;
                    }
                    if (trip.Number == 8) original = trip.Text;
                }
            }
            if (field.Number == 2 && field.Child != null) ReadStop(update, field.Child);
            if (field.Number == 5 && field.Child == null) update.Delay = unchecked((int)field.Value);
        }
        if (!applicable) return;
        if (id.Length > 0) updates[id + "/" + date] = update;
        if (original.Length > 0) updates[original + "/" + date] = update;
    }

    static void ReadStop(TripUpdate update, Wire message)
    {
        int? sequence = null;
        string station = "";
        Prediction arrival = null, departure = null;
        bool scheduled = true;
        foreach (var field in message.Fields())
        {
            if (field.Number == 1) sequence = (int)field.Value;
            if (field.Number == 4) station = field.Text;
            if (field.Number == 5) scheduled = field.Value == 0;
            if ((field.Number == 2 || field.Number == 3) && field.Child != null)
            {
                var prediction = new Prediction();
                foreach (var value in field.Child.Fields())
                {
                    if (value.Number == 1) prediction.Delay = unchecked((int)value.Value);
                    if (value.Number == 2) prediction.Time = (long)value.Value;
                }
                if (!prediction.Delay.HasValue && !prediction.Time.HasValue) continue;
                if (field.Number == 2) arrival = prediction;
                else departure = prediction;
            }
        }
        var chosen = arrival ?? departure;
        if (!scheduled || chosen == null) return;
        if (sequence.HasValue) update.BySequence[sequence.Value] = chosen;
        if (station.Length > 0) update.ByStation[station] = chosen;
    }

    sealed class Field
    {
        public int Number;
        public ulong Value;
        public Wire Child;
        public string Text { get { return Child == null ? "" : Encoding.UTF8.GetString(Child.buffer, Child.position, Child.end - Child.position); } }
    }

    sealed class Wire
    {
        public readonly byte[] buffer;
        public readonly int end;
        public int position;
        public Wire(byte[] data) : this(data, 0, data.Length) { }
        Wire(byte[] data, int start, int limit) { buffer = data; position = start; end = limit; }
        ulong ReadInteger()
        {
            ulong result = 0;
            for (int shift = 0; position < end && shift < 64; shift += 7)
            {
                byte b = buffer[position++];
                result |= (ulong)(b & 127) << shift;
                if ((b & 128) == 0) return result;
            }
            throw new InvalidDataException("Entier GTFS-RT invalide.");
        }
        public IEnumerable<Field> Fields()
        {
            while (position < end)
            {
                ulong tag = ReadInteger();
                var field = new Field { Number = (int)(tag >> 3) };
                int type = (int)(tag & 7);
                if (type == 0)
                {
                    field.Value = ReadInteger();
                    yield return field;
                }
                else if (type == 2)
                {
                    ulong length = ReadInteger();
                    if (length > (ulong)(end - position)) throw new InvalidDataException("Message GTFS-RT tronqué.");
                    int next = position + (int)length;
                    field.Child = new Wire(buffer, position, next);
                    position = next;
                    yield return field;
                }
                else if (type == 1 || type == 5)
                {
                    int length = type == 1 ? 8 : 4;
                    if (position + length > end) throw new InvalidDataException("Message GTFS-RT tronqué.");
                    position += length;
                }
                else throw new InvalidDataException("Type GTFS-RT invalide.");
            }
        }
    }
}

sealed class AlertTarget
{
    public string Agency, Route, Stop, Trip, Date, OriginalTrip;
    public int? Direction;

    public bool IsTripSpecific { get { return !string.IsNullOrEmpty(Trip) || !string.IsNullOrEmpty(OriginalTrip); } }

    public bool Matches(Trip trip, DateTime date)
    {
        if (!IsTripSpecific && string.IsNullOrEmpty(Route)) return false;
        if (IsTripSpecific && Trip != trip.Id && OriginalTrip != trip.Id && (string.IsNullOrEmpty(trip.OriginalId) || (Trip != trip.OriginalId && OriginalTrip != trip.OriginalId))) return false;
        if (!string.IsNullOrEmpty(Route) && Route != trip.RouteId) return false;
        if (!string.IsNullOrEmpty(Agency) && Agency != trip.AgencyId) return false;
        if (Direction.HasValue && Direction.Value != trip.Direction) return false;
        if (!string.IsNullOrEmpty(Date) && Date != date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)) return false;
        if (!string.IsNullOrEmpty(Stop) && !trip.Calls.Any(call => {
            var id = call.Station.Id;
            return id == Stop || (id != null && id.StartsWith(Stop + ":", StringComparison.Ordinal));
        })) return false;
        return true;
    }
}

sealed class ServiceAlert
{
    static readonly string[] Causes = { "", "", "", "Incident technique", "Grève", "Manifestation",
        "Accident", "Jour férié", "Météo", "Maintenance", "Travaux", "Décision de police", "Urgence médicale" };
    public readonly List<AlertTarget> Targets = new List<AlertTarget>();
    public readonly List<Tuple<long, long>> Periods = new List<Tuple<long, long>>();
    public string Title, Description;
    public int Cause;
    public string Reason { get { return Cause >= 0 && Cause < Causes.Length ? Causes[Cause] : ""; } }
}

sealed class ServiceAlerts
{
    public DateTime Timestamp;
    public readonly List<ServiceAlert> Items = new List<ServiceAlert>();

    public IEnumerable<string> For(Trip trip, DateTime date, DateTime utc)
    {
        if (Timestamp != DateTime.MinValue && Math.Abs((utc - Timestamp).TotalMinutes) > 10) yield break;
        long now = new DateTimeOffset(utc).ToUnixTimeSeconds();
        foreach (var alert in Items)
        {
            if (alert.Periods.Count > 0 && !alert.Periods.Any(period => period.Item1 <= now && now <= period.Item2)) continue;
            var targets = alert.Targets.Where(target => target.Matches(trip, date)).ToArray();
            if (targets.Length == 0) continue;
            string type = targets.Any(target => target.IsTripSpecific) ? "Alerte liée à ce train" : "Alerte liée à la ligne";
            var pieces = new[] { type, alert.Reason, alert.Title, alert.Description }
                .Where(text => !string.IsNullOrWhiteSpace(text)).Distinct();
            yield return string.Join(Environment.NewLine, pieces);
        }
    }
}
