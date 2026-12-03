using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class VehicleRow
{
    public string Name, Details, Sector;
    public int Position;
}

sealed class FormationResult
{
    public readonly List<VehicleRow> Vehicles = new List<VehicleRow>();
    public bool StopMatched;
}

static class FormationService
{
    // Swiss GTFS agency codes checked against agency.txt and the formation API operator list.
    static readonly Dictionary<string, string> Operators = new Dictionary<string, string> {
        {"11","SBBP"}, {"33","BLSP"}, {"29","MBC"}, {"68","OeBB"}, {"72","RhB"}, {"82","SOB"},
        {"65","THURBO"}, {"53","TPF"}, {"44","TRN"}, {"73","TRN"}, {"97","VDBB"}, {"86","ZB"}, {"78","SZU"}
    };

    public static bool Supports(Trip trip)
    {
        return trip.Number > 0 && !string.IsNullOrWhiteSpace(trip.AgencyId) && Operators.ContainsKey(trip.AgencyId);
    }

    public static async Task<FormationResult> Fetch(Train train, string token)
    {
        string operatorCode;
        if (!Supports(train.Trip) || !Operators.TryGetValue(train.Trip.AgencyId, out operatorCode)) return new FormationResult();
        var uri = "https://api.opentransportdata.swiss/formation/v2/formations_full?evu=" + Uri.EscapeDataString(operatorCode) +
            "&operationDate=" + train.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
            "&trainNumber=" + train.Trip.Number.ToString(CultureInfo.InvariantCulture);
        using (var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate })
        using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(18), MaxResponseContentBufferSize = 2097152 })
        using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
        {
            request.Headers.UserAgent.ParseAdd("RailView-Switzerland/0.2.3");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using (var response = await client.SendAsync(request).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return new FormationResult();
                response.EnsureSuccessStatusCode();
                return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false), train);
            }
        }
    }

    public static FormationResult Parse(string json, Train train)
    {
        var result = new FormationResult();
        var root = new JavaScriptSerializer { MaxJsonLength = 2097152, RecursionLimit = 28 }.Deserialize<Dictionary<string, object>>(json);
        var journey = AsMap(Read(root, "journeyMetaInformation"));
        var meta = AsMap(Read(root, "trainMetaInformation"));
        if (Text(journey, "operationDate") != train.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ||
            Integer(meta, "trainNumber") != train.Trip.Number) return result;

        string journeyId = Text(journey, "SJYID");
        if (!string.IsNullOrWhiteSpace(journeyId))
        {
            if (journeyId != train.Trip.OriginalId && journeyId != train.Trip.Id) return result;
        }
        else
        {
            var locations = Items(root, "formationsAtScheduledStops").Select(stop =>
                Integer(AsMap(Read(AsMap(Read(stop, "scheduledStop")), "stopPoint")), "uic")).Where(code => code > 0).ToArray();
            int first = train.Trip.Calls[0].Station.Didok, last = train.Trip.Calls.Last().Station.Didok;
            if (first == 0 || last == 0 || Array.IndexOf(locations, first) < 0 ||
                Array.LastIndexOf(locations, last) <= Array.IndexOf(locations, first)) return result;
        }

        var formations = Items(root, "formations").ToArray();
        int selectedStop = train.Next.Station.Didok;
        var vehicles = new List<VehicleRow>();
        foreach (var group in formations)
        foreach (var vehicle in Items(group, "formationVehicles"))
        {
            var stops = Items(vehicle, "formationVehicleAtScheduledStops");
            var match = selectedStop == 0 ? null : stops.FirstOrDefault(stop => Integer(AsMap(Read(stop, "stopPoint")), "uic") == selectedStop);
            if (formations.Length > 1 && match == null) continue;
            if (match != null) result.StopMatched = true;
            var id = AsMap(Read(vehicle, "vehicleIdentifier"));
            var props = AsMap(Read(vehicle, "vehicleProperties"));
            var access = AsMap(Read(props, "accessibilityProperties"));
            int number = Integer(vehicle, "number"), position = Integer(vehicle, "position");
            string designation = Text(id, "typeCodeName");
            var features = new List<string>();
            if (Integer(props, "number1class") > 0) features.Add("1re classe");
            if (Integer(props, "number2class") > 0) features.Add("2e classe");
            if (Integer(props, "numberBikeHooks") > 0 || Equals(Read(props, "bikePlatform"), true)) features.Add("Vélos");
            if (Integer(access, "numberWheelchairSpaces") > 0) features.Add("Accessible en fauteuil");
            if (Integer(props, "numberRestaurantSpace") > 0) features.Add("Restauration");
            if (Integer(props, "numberBeds") > 0) features.Add("Couchage");
            if (Equals(Read(props, "closed"), true)) features.Add("Fermé au public");
            if (features.Count == 0 && designation.Length > 0) features.Add(designation);
            string sector = Text(match, "sectors");
            vehicles.Add(new VehicleRow { Position = position, Name = number > 0 ? "Voiture " + number : "Élément " + position,
                Details = string.Join(" · ", features), Sector = sector == "N/A" ? "" : sector });
        }
        result.Vehicles.AddRange(vehicles.OrderBy(item => item.Position)
            .GroupBy(item => item.Position).Select(group => group.First()));
        return result;
    }

    static Dictionary<string, object> AsMap(object value) { return value as Dictionary<string, object>; }
    static object Read(Dictionary<string, object> record, string name)
    {
        object value;
        return record != null && record.TryGetValue(name, out value) ? value : null;
    }
    static string Text(Dictionary<string, object> record, string name) { return Read(record, name) as string ?? ""; }
    static int Integer(Dictionary<string, object> record, string name)
    {
        var value = Read(record, name);
        return value is int ? (int)value : 0;
    }
    static IEnumerable<Dictionary<string, object>> Items(Dictionary<string, object> record, string name)
    {
        var array = Read(record, name) as IEnumerable;
        return array == null ? Enumerable.Empty<Dictionary<string, object>>() : array.Cast<object>().OfType<Dictionary<string, object>>();
    }
}
