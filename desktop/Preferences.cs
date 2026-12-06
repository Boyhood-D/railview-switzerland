using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

sealed class Preferences
{
    public bool Dark, ReduceMotion;
    public bool Stations = true, Places = true, Tracks = true, ClickDetails = false, Keep;
    public int MarkerSize = 1, UpdateSeconds = 35;

    static string Location { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RailView.settings"); } }

    public static Preferences Load()
    {
        var settings = new Preferences();
        if (!File.Exists(Location)) return settings;
        settings.Keep = true;
        try
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(Location))
            {
                int separator = line.IndexOf('=');
                if (separator > 0) values[line.Substring(0, separator)] = line.Substring(separator + 1);
            }
            settings.Dark = Read(values, "Dark", settings.Dark);
            settings.ReduceMotion = Read(values, "ReduceMotion", settings.ReduceMotion);
            settings.Stations = Read(values, "Stations", settings.Stations);
            settings.Places = Read(values, "Places", settings.Places);
            settings.Tracks = Read(values, "Tracks", settings.Tracks);
            settings.ClickDetails = Read(values, "ClickDetails", settings.ClickDetails);
            settings.MarkerSize = Read(values, "MarkerSize", settings.MarkerSize, 0, 2);
            settings.UpdateSeconds = Read(values, "UpdateSeconds", settings.UpdateSeconds, 35, 90);
            if (settings.UpdateSeconds != 35 && settings.UpdateSeconds != 45 && settings.UpdateSeconds != 60 && settings.UpdateSeconds != 90)
                settings.UpdateSeconds = 35;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return settings;
    }

    public void Save()
    {
        if (!Keep)
        {
            if (File.Exists(Location)) File.Delete(Location);
            return;
        }
        var temporary = Location + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temporary, new[] {
                "Dark=" + Dark, "ReduceMotion=" + ReduceMotion, "Stations=" + Stations, "Places=" + Places,
                "Tracks=" + Tracks, "ClickDetails=" + ClickDetails, "MarkerSize=" + MarkerSize.ToString(CultureInfo.InvariantCulture),
                "UpdateSeconds=" + UpdateSeconds.ToString(CultureInfo.InvariantCulture)
            });
            if (File.Exists(Location)) File.Replace(temporary, Location, null);
            else File.Move(temporary, Location);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    static bool Read(Dictionary<string, string> values, string key, bool fallback)
    {
        string stored;
        bool parsed;
        return values.TryGetValue(key, out stored) && bool.TryParse(stored, out parsed) ? parsed : fallback;
    }

    static int Read(Dictionary<string, string> values, string key, int fallback, int min, int max)
    {
        string stored;
        int parsed;
        return values.TryGetValue(key, out stored) && int.TryParse(stored, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out parsed) && parsed >= min && parsed <= max ? parsed : fallback;
    }
}
