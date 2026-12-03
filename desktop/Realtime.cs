using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        return Delay;
    }
}

sealed class Realtime
{
    public DateTime Timestamp;
    readonly Dictionary<string, TripUpdate> updates = new Dictionary<string, TripUpdate>();

    public TripUpdate Find(Trip trip, DateTime date, DateTime currentDate)
    {
        TripUpdate update;
        if (updates.TryGetValue(trip.Id + "/" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), out update))
            return update;
        return date == currentDate && updates.TryGetValue(trip.Id + "/", out update) ? update : null;
    }

    public static async Task<Realtime> Fetch(string token)
    {
        using (var handler = new HttpClientHandler { AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
        using (var client = new HttpClient(handler))
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
        using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.opentransportdata.swiss/la/gtfs-rt"))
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
                    return Parse(content.ToArray());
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
