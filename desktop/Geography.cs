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
        return data;
    }
    static double Coord(string value) { return int.Parse(value, CultureInfo.InvariantCulture) / 1000000.0; }
}
