using System.Text.Json;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.IO;

namespace ActivityExplorer.Infrastructure.Services;

// Raw locations live only while rebuilding a single year. Match before translating the
// selected outlines into the shared 320px drawing frame, preserving scale and north.
internal static class RecapRoutes
{
    private const int Samples = 240;
    private const double MetresPerDegree = 111195;
    private readonly record struct Point(double X, double Y);
    private const int BlockSize = 12;
    private readonly record struct Bounds(double West, double East, double South, double North);

    private sealed class Track(int index, RecapActivity ride, Point[] points)
    {
        public int Index => index;
        public RecapActivity Ride => ride;
        public Point[] Points => points;
        public Bounds[] Blocks { get; } = Partition(points);
        public double[] Scales { get; } = points.Where((_, i) => i % 3 == 0)
            .Select(p => Math.Cos(p.Y * Math.PI / 180)).ToArray();
        public int Matches { get; private set; }
        private int firstDate;
        public bool MultipleDates { get; private set; }

        public void Match(Track other)
        {
            if (Matches++ == 0) firstDate = other.Ride.Start.DayOfYear;
            else if (firstDate != other.Ride.Start.DayOfYear) MultipleDates = true;
        }
    }

    private static Bounds[] Partition(Point[] line)
    {
        // Bounding boxes skip whole stretches of road without changing the distance test.
        var blocks = new Bounds[Samples / BlockSize];
        for (var k = 0; k < blocks.Length; k++)
        {
            var start = k * BlockSize;
            var end = Math.Min(start + BlockSize, line.Length - 1);
            var west = line[start].X;
            var east = west;
            var south = line[start].Y;
            var north = south;
            for (var i = start + 1; i <= end; i++)
            {
                west = Math.Min(west, line[i].X);
                east = Math.Max(east, line[i].X);
                south = Math.Min(south, line[i].Y);
                north = Math.Max(north, line[i].Y);
            }
            blocks[k] = new(west, east, south, north);
        }
        return blocks;
    }

    internal static bool Eligible(RecapActivity ride) =>
        ride is { Sport: SportKind.Cycling, IsIndoor: false, HasGps: true, Metres: >= 2000 };

    internal static async Task<RecapRoute?> BuildAsync(ExplorerDbContext db, Guid ownerId,
        RecapActivity[] activities, long revision, CancellationToken token)
    {
        if (activities.Count(a => a.Sport == SportKind.Cycling && a.HasMeasurements) < 8) return null;
        var index = activities.Select((a, i) => (a, i)).Where(p => Eligible(p.a)).ToDictionary(p => p.a.Id, p => p.i);
        if (index.Count == 0) return null;

        var tracks = await ReadTracksAsync(db, ownerId, activities, index, revision, token);
        if (tracks.Count == 0) return null;
        tracks.Sort((a, b) => a.Index.CompareTo(b.Index));
        return Compare(tracks, token);
    }

    internal static async Task<RecapRoute?> RestoreAsync(ExplorerDbContext db, Guid ownerId,
        RecapActivity[] activities, RecapRoute route, long revision, CancellationToken token)
    {
        var index = route.Shown.ToDictionary(i => activities[i].Id);
        var tracks = await ReadTracksAsync(db, ownerId, activities, index, revision, token);
        if (tracks.Count != index.Count) return null;
        return route with { Paths = Draw(route.Shown.Select(i => tracks.Single(t => t.Index == i)).ToArray()) };
    }

    private static async Task<List<Track>> ReadTracksAsync(ExplorerDbContext db, Guid ownerId,
        RecapActivity[] activities, Dictionary<Guid, int> index, long revision, CancellationToken token)
    {
        var tracks = new List<Track>();
        foreach (var ids in index.Keys.Chunk(64))
        {
            // Read only a small batch under the original revision. A concurrent change
            // also invalidates publication and causes the archive to be retried.
            await using var snapshot = await ReadSnapshot.BeginOnOpenConnectionAsync(db, token);
            if (await McpLibraryRevision.ReadAsync(db, token) != revision) return [];
            // Older imports stored lowercase GUIDs. Probe both spellings via the primary key
            // instead of applying a case conversion to every row in the library.
            var keys = JsonSerializer.Serialize(ids.SelectMany(id => new[] { id.ToString(), id.ToString().ToUpperInvariant() }));
            var shapes = db.Activities.FromSql($"SELECT * FROM Activities WHERE Id IN (SELECT value FROM json_each({keys}))")
                .AsNoTracking().Where(a => a.OwnerId == ownerId && a.GeometryWkb != null)
                .Select(a => new { a.Id, a.GeometryWkb });
            var batch = await shapes.ToArrayAsync(token);
            await snapshot.CommitAsync(token);
            foreach (var shape in batch)
            {
                token.ThrowIfCancellationRequested();
                var i = index[shape.Id];
                try
                {
                    if (Sample(GeometryCodec.FromWkb(shape.GeometryWkb), activities[i].Metres) is { } path)
                        tracks.Add(new(i, activities[i], path));
                }
                catch (Exception e) when (e is ParseException or ArgumentException or IOException or OverflowException)
                {
                    // A malformed optional track must not take down the rest of the archive.
                }
            }
        }
        return tracks;
    }

    private static Point[]? Sample(IReadOnlyList<TrackPoint> points, double metres)
    {
        if (points.Count < 70) return null;
        var path = new List<(Point Point, double Distance)>();
        double length = 0;
        foreach (var point in points)
        {
            if (point.Latitude is not (>= -90 and <= 90) || point.Longitude is not (>= -180 and <= 180)) return null;
            var current = new Point(point.Longitude.Value, point.Latitude.Value);
            if (path.Count != 0)
            {
                var previous = path[^1].Point;
                var dx = LongitudeDelta(current.X, previous.X) * Math.Cos(current.Y * Math.PI / 180);
                var dy = current.Y - previous.Y;
                var segment = Math.Sqrt(dx * dx + dy * dy) * MetresPerDegree;
                if (segment > 600) return null;
                if (segment < 3) continue;
                current = current with { X = previous.X + LongitudeDelta(current.X, previous.X) };
                length += segment;
            }
            path.Add((current, length));
        }
        if (path.Count < 70 || length < 1500 || Math.Abs(length - metres) > .2 * metres) return null;
        var result = new Point[Samples];
        var j = 0;
        for (var i = 0; i < Samples; i++)
        {
            var position = length * i / (Samples - 1);
            while (j < path.Count - 2 && path[j + 1].Distance < position) j++;
            var (a, start) = path[j];
            var (b, end) = path[j + 1];
            var fraction = (position - start) / (end - start);
            result[i] = new(a.X + fraction * (b.X - a.X), a.Y + fraction * (b.Y - a.Y));
        }
        return result;
    }

    private static double LongitudeDelta(double x, double origin) => Math.IEEERemainder(x - origin, 360);

    private static RecapRoute Compare(List<Track> tracks, CancellationToken token)
    {
        // Only compare rides on different local dates with recorded lengths within 6%.
        var byLength = tracks.OrderBy(t => t.Ride.Metres).ToArray();
        for (var i = 0; i < byLength.Length; i++)
        {
            var a = byLength[i];
            for (var j = i + 1; j < byLength.Length; j++)
            {
                token.ThrowIfCancellationRequested();
                var b = byLength[j];
                if (a.Ride.Metres < .94 * b.Ride.Metres) break;
                if (a.Ride.Start.Date == b.Ride.Start.Date || !Similar(a, b)) continue;
                a.Match(b);
                b.Match(a);
            }
        }
        var reference = tracks.Where(t => t.MultipleDates)
            .OrderByDescending(t => t.Matches).ThenByDescending(t => t.Ride.Metres).FirstOrDefault();
        if (reference == null)
        {
            var longest = tracks.MaxBy(t => t.Ride.Metres)!;
            return new(tracks.Count, [longest.Index], [longest.Index], Draw([longest]));
        }
        // A second pass for the winner keeps memory linear even if every ride matches.
        var group = new List<Track>();
        foreach (var track in tracks)
        {
            token.ThrowIfCancellationRequested();
            var shortRide = Math.Min(reference.Ride.Metres, track.Ride.Metres);
            var longRide = Math.Max(reference.Ride.Metres, track.Ride.Metres);
            if (track.Ride.Start.Date != reference.Ride.Start.Date && shortRide >= .94 * longRide &&
                Similar(reference, track)) group.Add(track);
        }
        var other = group[^1];
        var evidence = group.Select(t => t.Index).Append(reference.Index).Order().ToArray();
        return new(tracks.Count, evidence, [reference.Index, other.Index], Draw([reference, other]));
    }

    private static bool Similar(Track a, Track b) => Near(a, b) && Near(b, a);

    private static bool Near(Track a, Track b)
    {
        // At least 74 of 80 regularly spaced samples must lie within 100 m of the other line.
        var misses = 0;
        var shift = a.Points[0].X + LongitudeDelta(b.Points[0].X, a.Points[0].X) - b.Points[0].X;
        for (var i = 0; i < Samples; i += 3)
        {
            var point = a.Points[i];
            if (!NearLine(point.X - shift, point.Y, a.Scales[i / 3], b) && ++misses > 6) return false;
        }
        return true;
    }

    private static bool NearLine(double lon, double lat, double scale, Track track)
    {
        const double tolerance = 100 / MetresPerDegree;
        for (var k = 0; k < track.Blocks.Length; k++)
        {
            var bounds = track.Blocks[k];
            if (lat < bounds.South - tolerance || lat > bounds.North + tolerance ||
                (bounds.West - lon) * scale > tolerance || (lon - bounds.East) * scale > tolerance) continue;
            var end = Math.Min((k + 1) * BlockSize, Samples - 1);
            for (var j = k * BlockSize + 1; j <= end; j++)
            {
                var left = track.Points[j - 1];
                var right = track.Points[j];
                var x = (lon - left.X) * scale;
                var y = lat - left.Y;
                var dx = (right.X - left.X) * scale;
                var dy = right.Y - left.Y;
                var squared = dx * dx + dy * dy;
                var t = squared > 0 ? Math.Clamp((x * dx + y * dy) / squared, 0, 1) : 0;
                x -= dx * t;
                y -= dy * t;
                if (x * x + y * y <= tolerance * tolerance) return true;
            }
        }
        return false;
    }

    private static int[][] Draw(Track[] tracks)
    {
        var origin = tracks[0].Points[0];
        var samples = tracks.SelectMany(t => t.Points).ToArray();
        var latitude = (samples.Min(p => p.Y) + samples.Max(p => p.Y)) / 2;
        var scale = Math.Cos(latitude * Math.PI / 180);
        var points = samples
            .Select(p => new Point(LongitudeDelta(p.X, origin.X) * scale, origin.Y - p.Y)).ToArray();
        var minX = points.Min(p => p.X);
        var minY = points.Min(p => p.Y);
        var width = points.Max(p => p.X) - minX;
        var height = points.Max(p => p.Y) - minY;
        var factor = 300 / Math.Max(1e-10, Math.Max(width, height));
        return points.Chunk(Samples).Select(line =>
        {
            var xy = new int[Samples * 2];
            for (var i = 0; i < line.Length; i++)
            {
                xy[2 * i] = (int)Math.Round(160 + (line[i].X - minX - width / 2) * factor);
                xy[2 * i + 1] = (int)Math.Round(160 + (line[i].Y - minY - height / 2) * factor);
            }
            return xy;
        }).ToArray();
    }
}
