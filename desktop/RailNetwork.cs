using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;

sealed class RailPath
{
    public static readonly RailPath Unmatched = new RailPath(new PointF[0]);
    readonly PointF[] points;
    readonly double[] distances;

    public RailPath(PointF[] points)
    {
        this.points = points;
        distances = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
            distances[i] = distances[i - 1] + RailNetwork.Distance(points[i - 1], points[i]);
    }

    public bool Sample(double progress, out PointF point, out PointF direction)
    {
        point = direction = PointF.Empty;
        if (points.Length < 2 || distances[distances.Length - 1] == 0) return false;
        double position = Math.Max(0, Math.Min(1, progress)) * distances[distances.Length - 1];
        int index = Array.BinarySearch(distances, position);
        int next = Math.Max(1, Math.Min(points.Length - 1, index < 0 ? ~index : index + 1));
        var begin = points[next - 1];
        var end = points[next];
        direction = new PointF(end.X - begin.X, end.Y - begin.Y);
        double length = distances[next] - distances[next - 1];
        double fraction = length > 0 ? (position - distances[next - 1]) / length : 0;
        point = new PointF((float)(begin.X + direction.X * fraction), (float)(begin.Y + direction.Y * fraction));
        return true;
    }
}

sealed class RailNetwork : IDisposable
{
    sealed class Node
    {
        public PointF Point;
        public readonly List<Edge> Edges = new List<Edge>();
    }
    sealed class Edge
    {
        public Track Track;
        public Node A, B;
        public double[] Distances;
        public double Length { get { return Distances[Distances.Length - 1]; } }
    }
    sealed class Attachment
    {
        public Edge Edge;
        public int Index;
        public PointF Point;
        public double Along;
    }
    struct Visit
    {
        public Node Node;
        public double Score;
        public int Order;
    }

    const double JunctionCell = .00020;
    readonly Dictionary<Tuple<int, int>, List<Node>> junctions = new Dictionary<Tuple<int, int>, List<Node>>();
    readonly List<Edge> edges = new List<Edge>();
    readonly Dictionary<string, Node> officialNodes = new Dictionary<string, Node>();
    readonly Dictionary<int, List<Node>> stationNodes = new Dictionary<int, List<Node>>();
    readonly Dictionary<Station, Attachment> attachments = new Dictionary<Station, Attachment>();
    readonly ConcurrentDictionary<Tuple<Station, Station>, RailPath> paths =
        new ConcurrentDictionary<Tuple<Station, Station>, RailPath>();
    readonly BlockingCollection<Tuple<Station, Station>> requests = new BlockingCollection<Tuple<Station, Station>>();
    readonly Task worker;

    public RailNetwork(List<Track> tracks)
    {
        foreach (var track in tracks)
        {
            var points = track.Points;
            var edge = new Edge { Track = track, A = StationNode(points[0], track.StartNode, track.StartNumber), B = StationNode(points[points.Length - 1], track.EndNode, track.EndNumber),
                Distances = new double[points.Length] };
            for (int i = 1; i < points.Length; i++)
                edge.Distances[i] = edge.Distances[i - 1] + Distance(points[i - 1], points[i]);
            if (edge.Length == 0) continue;
            edge.A.Edges.Add(edge);
            edge.B.Edges.Add(edge);
            edges.Add(edge);
        }
        worker = Task.Factory.StartNew(Process, TaskCreationOptions.LongRunning);
    }

    public RailPath Find(Station from, Station to)
    {
        var key = Tuple.Create(from, to);
        RailPath path;
        if (paths.TryGetValue(key, out path)) return path;
        if (requests.Count < 2500 && paths.TryAdd(key, RailPath.Unmatched)) requests.Add(key);
        return RailPath.Unmatched;
    }

    void Process()
    {
        foreach (var key in requests.GetConsumingEnumerable())
        {
            try { paths[key] = Connect(key.Item1, key.Item2); }
            catch (InvalidOperationException) { paths[key] = RailPath.Unmatched; }
        }
    }

    public void Dispose()
    {
        requests.CompleteAdding();
        worker.ContinueWith(task => requests.Dispose(), TaskScheduler.Default);
    }

    public static double Distance(PointF a, PointF b)
    {
        double x = (a.X - b.X) * .685, y = a.Y - b.Y;
        return Math.Sqrt(x * x + y * y);
    }

    Node StationNode(PointF point, string id, int number)
    {
        Node node;
        if (officialNodes.TryGetValue(id, out node)) return node;
        node = NearbyNode(point);
        officialNodes.Add(id, node);
        if (number >= 8500000 && number < 8600000)
        {
            List<Node> stops;
            if (!stationNodes.TryGetValue(number, out stops)) stationNodes.Add(number, stops = new List<Node>());
            if (!stops.Contains(node)) stops.Add(node);
        }
        return node;
    }

    Node NearbyNode(PointF point)
    {
        int x = (int)Math.Floor(point.X / JunctionCell), y = (int)Math.Floor(point.Y / JunctionCell);
        for (int ix = x - 1; ix <= x + 1; ix++)
        for (int iy = y - 1; iy <= y + 1; iy++)
        {
            List<Node> nearby;
            if (!junctions.TryGetValue(Tuple.Create(ix, iy), out nearby)) continue;
            foreach (var node in nearby)
                if (Distance(node.Point, point) <= .00013) return node;
        }
        var key = Tuple.Create(x, y);
        List<Node> cell;
        if (!junctions.TryGetValue(key, out cell)) junctions.Add(key, cell = new List<Node>());
        var created = new Node { Point = point };
        cell.Add(created);
        return created;
    }

    Attachment Attach(Station station)
    {
        Attachment nearest;
        if (attachments.TryGetValue(station, out nearest)) return nearest;
        var target = new PointF((float)station.X, (float)station.Y);
        var id = (station.Id ?? "").Split(':');
        int number;
        List<Node> named;
        if (id.Length >= 4 && id[0] == "ch" && id[2] == "sloid" && int.TryParse(id[3], out number) &&
            stationNodes.TryGetValue(8500000 + number, out named))
        {
            double bestNode = .006;
            foreach (var node in named)
            {
                double distance = Distance(node.Point, target);
                if (node.Edges.Count == 0 || distance >= bestNode) continue;
                var edge = node.Edges[0];
                bool atStart = edge.A == node;
                var points = edge.Track.Points;
                nearest = new Attachment { Edge = edge, Along = atStart ? 0 : edge.Length,
                    Point = atStart ? points[0] : points[points.Length - 1], Index = atStart ? 1 : points.Length - 1 };
                bestNode = distance;
            }
            if (nearest != null)
            {
                attachments.Add(station, nearest);
                return nearest;
            }
        }
        double best = .005; // About 550 m. Foreign or unrepresented platforms remain unmatched.
        foreach (var link in edges)
        {
            var track = link.Track;
            if (target.X < track.West - .008 || target.X > track.East + .008 ||
                target.Y < track.South - .005 || target.Y > track.North + .005) continue;
            for (int i = 1; i < track.Points.Length; i++)
            {
                var a = track.Points[i - 1];
                var b = track.Points[i];
                double x = (b.X - a.X) * .685, y = b.Y - a.Y;
                double square = x * x + y * y;
                if (square == 0) continue;
                double fraction = Math.Max(0, Math.Min(1, (((target.X - a.X) * .685) * x + (target.Y - a.Y) * y) / square));
                var projection = new PointF((float)(a.X + (b.X - a.X) * fraction), (float)(a.Y + (b.Y - a.Y) * fraction));
                double gap = Distance(target, projection);
                if (gap >= best) continue;
                best = gap;
                nearest = new Attachment { Edge = link, Index = i, Point = projection,
                    Along = link.Distances[i - 1] + Math.Sqrt(square) * fraction };
            }
        }
        attachments.Add(station, nearest);
        return nearest;
    }

    RailPath Connect(Station from, Station to)
    {
        var origin = Attach(from);
        var target = Attach(to);
        if (origin == null || target == null) return RailPath.Unmatched;
        if (origin.Edge == target.Edge)
        {
            var direct = new List<PointF> { origin.Point };
            if (origin.Index != target.Index) Append(direct, origin.Edge.Track.Points, origin.Along <= target.Along ? origin.Index : origin.Index - 1,
                origin.Along <= target.Along ? target.Index - 1 : target.Index);
            direct.Add(target.Point);
            return new RailPath(direct.ToArray());
        }

        var distances = new Dictionary<Node, double>();
        var parents = new Dictionary<Node, Tuple<Node, Edge>>();
        var queue = new SortedSet<Visit>(Comparer<Visit>.Create((left, right) => {
            int score = left.Score.CompareTo(right.Score);
            return score == 0 ? left.Order.CompareTo(right.Order) : score;
        }));
        int order = 0;
        Action<Node, double> push = (node, cost) => {
            distances[node] = cost;
            queue.Add(new Visit { Node = node, Score = cost + Distance(node.Point, target.Point), Order = order++ });
        };
        push(origin.Edge.A, origin.Along);
        if (origin.Edge.B != origin.Edge.A || origin.Edge.Length - origin.Along < origin.Along)
            push(origin.Edge.B, origin.Edge.Length - origin.Along);
        double limit = Distance(origin.Point, target.Point) * 4.0 + .035;
        Node found = null;
        double best = limit;
        while (queue.Count > 0)
        {
            var visit = queue.Min;
            queue.Remove(visit);
            if (visit.Score > best + .00025) break;
            var node = visit.Node;
            double cost = distances[node];
            if (visit.Score > cost + Distance(node.Point, target.Point) + .000001) continue;
            if (node == target.Edge.A && cost + target.Along < best) { found = node; best = cost + target.Along; }
            if (node == target.Edge.B && cost + target.Edge.Length - target.Along < best)
            {
                found = node;
                best = cost + target.Edge.Length - target.Along;
            }
            foreach (var edge in node.Edges)
            {
                var next = edge.A == node ? edge.B : edge.A;
                double current;
                double distance = cost + edge.Length;
                if (distance >= best || (distances.TryGetValue(next, out current) && current <= distance)) continue;
                parents[next] = Tuple.Create(node, edge);
                push(next, distance);
            }
        }
        if (found == null) return RailPath.Unmatched;
        var sections = new Stack<Tuple<Node, Edge>>();
        var root = found;
        Tuple<Node, Edge> step;
        while (parents.TryGetValue(root, out step)) { sections.Push(step); root = step.Item1; }
        var points = new List<PointF> { origin.Point };
        var originPoints = origin.Edge.Track.Points;
        Append(points, originPoints, root == origin.Edge.A ? origin.Index - 1 : origin.Index,
            root == origin.Edge.A ? 0 : originPoints.Length - 1);
        foreach (var section in sections)
        {
            var line = section.Item2.Track.Points;
            bool forward = section.Item1 == section.Item2.A;
            Append(points, line, forward ? 0 : line.Length - 1, forward ? line.Length - 1 : 0);
        }
        var targetPoints = target.Edge.Track.Points;
        Append(points, targetPoints, found == target.Edge.A ? 0 : targetPoints.Length - 1,
            found == target.Edge.A ? target.Index - 1 : target.Index);
        points.Add(target.Point);
        return new RailPath(points.ToArray());
    }

    static void Append(List<PointF> result, PointF[] path, int first, int last)
    {
        int step = first <= last ? 1 : -1;
        for (int i = first; i != last + step; i += step)
            if (result[result.Count - 1] != path[i]) result.Add(path[i]);
    }
}
