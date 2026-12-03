using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;

sealed class Track
{
    public PointF[] Points;
    public string StartNode, EndNode;
    public int StartNumber, EndNumber;
    public float West, East, South, North;
}
sealed class Geography
{
    public readonly List<PointF[]> Boundaries = new List<PointF[]>();
    public readonly List<Track> Tracks = new List<Track>();
    public readonly List<Station> Places = new List<Station>();
    const int BoundaryPrecision = 200;
    const int PlacePrecision = 10;
    readonly Dictionary<int, List<Tuple<PointF, PointF>>> borderBands = new Dictionary<int, List<Tuple<PointF, PointF>>>();
    readonly Dictionary<int, List<Station>> placesByCell = new Dictionary<int, List<Station>>();

    public bool Contains(double longitude, double latitude)
    {
        if (longitude < 5.9 || longitude > 10.6 || latitude < 45.7 || latitude > 48) return false;
        List<Tuple<PointF, PointF>> candidates;
        if (!borderBands.TryGetValue((int)Math.Floor(latitude * BoundaryPrecision), out candidates)) return false;
        bool inside = false;
        foreach (var segment in candidates)
        {
            var a = segment.Item1;
            var b = segment.Item2;
            if ((a.Y > latitude) == (b.Y > latitude)) continue;
            if (longitude < a.X + (b.X - a.X) * (latitude - a.Y) / (b.Y - a.Y)) inside = !inside;
        }
        return inside;
    }

    public IEnumerable<Station> VisiblePlaces(double west, double south, double east, double north, int minimumPopulation)
    {
        int minX = Math.Max(45, (int)Math.Floor(west * PlacePrecision));
        int maxX = Math.Min(125, (int)Math.Floor(east * PlacePrecision));
        int minY = Math.Max(440, (int)Math.Floor(south * PlacePrecision));
        int maxY = Math.Min(495, (int)Math.Floor(north * PlacePrecision));
        for (int x = minX; x <= maxX; x++)
        for (int y = minY; y <= maxY; y++)
        {
            List<Station> cell;
            if (!placesByCell.TryGetValue(x * 1000 + y, out cell)) continue;
            foreach (var place in cell)
            {
                if (place.Population < minimumPopulation) break;
                if (place.X >= west && place.X <= east && place.Y >= south && place.Y <= north) yield return place;
            }
        }
    }

    void Index()
    {
        foreach (var ring in Boundaries)
        for (int i = 0; i < ring.Length; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Length];
            if (a.Y == b.Y) continue;
            var segment = Tuple.Create(a, b);
            int first = (int)Math.Floor((double)Math.Min(a.Y, b.Y) * BoundaryPrecision);
            int last = (int)Math.Floor((double)Math.Max(a.Y, b.Y) * BoundaryPrecision);
            for (int band = first; band <= last; band++)
            {
                List<Tuple<PointF, PointF>> edges;
                if (!borderBands.TryGetValue(band, out edges))
                    borderBands.Add(band, edges = new List<Tuple<PointF, PointF>>());
                edges.Add(segment);
            }
        }
        foreach (var place in Places)
        {
            int cell = (int)Math.Floor(place.X * PlacePrecision) * 1000 + (int)Math.Floor(place.Y * PlacePrecision);
            List<Station> names;
            if (!placesByCell.TryGetValue(cell, out names)) placesByCell.Add(cell, names = new List<Station>());
            names.Add(place);
        }
    }

    public static Geography Load()
    {
        var data = new Geography();
        using (var compressed = Assembly.GetExecutingAssembly().GetManifestResourceStream("RailView.Map"))
        using (var reader = new StreamReader(new GZipStream(compressed, CompressionMode.Decompress)))
        {
            string row;
            while ((row = reader.ReadLine()) != null)
            {
                var fields = row.Split('\t');
                if (fields[0] == "P")
                    data.Places.Add(new Station { Name = fields[4], X = Coord(fields[1]), Y = Coord(fields[2]), Population = int.Parse(fields[3]) });
                else
                {
                    var values = fields[1].Split(' ');
                    var track = new Track { Points = new PointF[values.Length / 2], West = 180, East = -180, South = 90, North = -90 };
                    for (int i = 0; i < track.Points.Length; i++)
                    {
                        var p = new PointF((float)Coord(values[i * 2]), (float)Coord(values[i * 2 + 1]));
                        track.Points[i] = p;
                        track.West = Math.Min(track.West, p.X);
                        track.East = Math.Max(track.East, p.X);
                        track.South = Math.Min(track.South, p.Y);
                        track.North = Math.Max(track.North, p.Y);
                    }
                    if (fields[0] == "B") data.Boundaries.Add(track.Points);
                    else
                    {
                        track.StartNode = fields[2];
                        track.EndNode = fields[3];
                        track.StartNumber = int.Parse(fields[4]);
                        track.EndNumber = int.Parse(fields[5]);
                        data.Tracks.Add(track);
                    }
                }
            }
        }
        data.Index();
        return data;
    }
    static double Coord(string value) { return int.Parse(value, CultureInfo.InvariantCulture) / 1000000.0; }
}
