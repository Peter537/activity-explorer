using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public static partial class RecapPlanner
{
    public static bool IsCyclingStory(RecapStop? stop) =>
        stop?.Kind is "twins" or "precise" or "switching" or "cluster" or "terrain" or "trace";

    private static bool Compete(Candidate first, Candidate second)
    {
        bool Pair(string a, string b) => first.Stop.Kind == a && second.Stop.Kind == b ||
                                         first.Stop.Kind == b && second.Stop.Kind == a;
        if (Pair("twins", "duo")) return !first.Historical && !second.Historical;
        if (Pair("trace", "twins")) return first.Evidence.Overlaps(second.Evidence);
        if (Pair("twins", "repeat"))
            return first.Evidence.Overlaps(second.Evidence) || Math.Abs(first.TypicalDistance!.Value - second.TypicalDistance!.Value) < 500;
        return Pair("contrast", "routine") || Pair("switching", "gap") || Pair("trace", "repeat") ||
            Pair("trace", "cluster") || Pair("terrain", "climb");
    }

    private sealed partial class Year
    {
        private Entry[] CyclingStories(RecapRoute? route)
        {
            var rides = rows.Where(a => a.Sport == SportKind.Cycling).ToArray();
            if (rides.Length < 8) return [];
            var dominant = rides.Length >= rows.Length * .8;
            var grid = dominant ? StartGrid(rides) : [];
            if (grid.Length > 0) offers.RemoveAll(c => c.Stop.Kind == "weekday");

            // Keep the full set available at the finish, even in a mixed-sport year.
            void Add(string kind, string family, double score, Entry[] evidence, int? boundary = null,
                int? km = null, Entry? anchor = null, RecapRoute? drawing = null)
            {
                var stop = new RecapStop(kind, evidence.Select(a => a.Index).ToArray())
                {
                    GroupBoundary = boundary,
                    DistanceKm = km,
                    AnchorIndex = anchor?.Index,
                    Route = drawing
                };
                offers.Add(new(family, dominant ? score : score * .64, anchor ?? evidence[^1], stop)
                {
                    TypicalDistance = kind == "twins" ? Median(evidence) : null
                });
            }

            if (ClosestPair(rides) is { } pair)
            {
                // A pair just before an interruption can be as representative of
                // the same routine as a pair within the streak itself.
                var repeated = offers.Any(c => c.Stop.Kind == "repeat" &&
                    c.End.Sport == SportKind.Cycling &&
                    (c.Evidence.Contains(pair.Left.Index) && c.Evidence.Contains(pair.Right.Index) ||
                     Math.Abs(c.TypicalDistance!.Value - (pair.Left.Metres + pair.Right.Metres) / 2) < 500));
                Add("twins", "similar", repeated ? 60 : pair.Loss <= 20 ? 112 : 87, [pair.Left, pair.Right]);
            }
            if (Clockwork(rides) is { } times)
                Add("precise", "weekday", 105, [.. times.First, .. times.Second], times.First.Length);

            var indoor = rides.Count(r => r.Activity.IsIndoor);
            var starts = Enumerable.Range(0, rides.Length)
                .Where(i => i == 0 || rides[i].Activity.IsIndoor != rides[i - 1].Activity.IsIndoor).ToArray();
            var support = Math.Min(indoor, rides.Length - indoor);
            if (starts.Length is >= 2 and <= 6 && support >= 2 &&
                starts.Zip(starts.Skip(1).Append(rides.Length), (i, end) => end - i).Max() >= .4 * rides.Length)
            {
                var direct = starts.Length == 2;
                Add("switching", "venue", direct ? support >= 8 ? 110 : 70 : 94,
                    rides, anchor: direct ? rides[starts[1]] : null);
            }

            var distances = rides.Where(r => r.Metres > 0).ToArray();
            if (FavouriteDistance(distances) is { } bin)
                Add("cluster", "distancePattern", Math.Min(101, 81 + 40d * bin.Rides.Length / distances.Length),
                    bin.Rides, km: bin.Km);

            var outdoor = distances.Where(r => !r.Activity.IsIndoor).ToArray();
            if (TerrainBoundary(outdoor) is { } split)
                Add("terrain", "terrain", 99, outdoor, split);

            if (route != null)
            {
                var indices = route.Indexes.ToHashSet();
                var tracks = rides.Where(a => indices.Contains(a.Index) && a.Activity.HasGps && !a.Activity.IsIndoor).ToArray();
                if (tracks.Length > 0 && tracks.Length == indices.Count)
                    Add("trace", "map", tracks.Length > 1 ? Math.Min(96, 83 + 1.6 * tracks.Length) : 59,
                        tracks, drawing: route);
            }
            return grid;
        }

        // Two weekdays dominate one start hour. Require five distinct dates on each.
        private static Entry[] StartGrid(Entry[] rides)
        {
            Entry[] grid = [];
            foreach (var hour in rides.GroupBy(r => r.Start.Hour))
            {
                var pair = hour.GroupBy(r => r.Start.DayOfWeek).OrderByDescending(g => g.Count()).Take(2).ToArray();
                if (pair.Length < 2 || pair.Any(g => g.DistinctBy(r => r.Day).Count() < 5)) continue;
                var hits = pair.Sum(g => g.Count());
                if (hits > grid.Length && hits >= .4 * rides.Length && hits >= .85 * hour.Count())
                    grid = pair.SelectMany(g => g).OrderBy(r => r.Index).ToArray();
            }
            return grid;
        }

        private static (Entry Left, Entry Right, double Loss)? ClosestPair(Entry[] rides)
        {
            (Entry Left, Entry Right, double Loss)? best = null;
            for (var i = 0; i < rides.Length; i++)
            {
                var a = rides[i];
                if (a.Metres < 10000 || a.Seconds < 600) continue;
                for (var j = i + 1; j < rides.Length && rides[j].Day - a.Day <= 14; j++)
                {
                    var b = rides[j];
                    if (a.Day == b.Day || a.Activity.IsIndoor != b.Activity.IsIndoor || b.Metres < 10000 || b.Seconds < 600) continue;
                    var metres = Math.Abs(a.Metres - b.Metres);
                    var seconds = Math.Abs(a.Seconds - b.Seconds);
                    if (metres > 20 || seconds > 15) continue;
                    var loss = metres + seconds + 2 * (b.Day - a.Day);
                    if (best == null || loss < best.Value.Loss) best = (a, b, loss);
                }
            }
            return best;
        }

        private readonly record struct Window(int Start, int End, int Minute, int Score);

        private static (Entry[] First, Entry[] Second)? Clockwork(Entry[] rides)
        {
            // The strongest earlier run for each start minute is enough. Consider shorter
            // windows too, since dropping one early start can put the clocks three hours apart.
            var prior = new Dictionary<int, Window>();
            var score = 0;
            Window first = default, second = default;
            for (var split = 4; split <= rides.Length - 4; split++)
            {
                foreach (var run in Windows(split - 1, -1))
                    if (!prior.TryGetValue(run.Minute, out var saved) || saved.Score < run.Score)
                        prior[run.Minute] = run;

                foreach (var b in Windows(split, 1))
                {
                    foreach (var a in prior.Values)
                    {
                        var diff = Math.Abs(a.Minute - b.Minute);
                        if (Math.Min(diff, 1440 - diff) < 180 || a.Score + b.Score <= score) continue;
                        (score, first, second) = (a.Score + b.Score, a, b);
                    }
                }
            }

            IEnumerable<Window> Windows(int start, int direction)
            {
                int low = 1440, high = 0;
                for (var i = start; i >= 0 && i < rides.Length; i += direction)
                {
                    if (i != start && (rides[i].Day - rides[i - direction].Day) * direction is <= 0 or > 10)
                        yield break;
                    var minute = rides[i].Start.Hour * 60 + rides[i].Start.Minute;
                    low = Math.Min(low, minute);
                    high = Math.Max(high, minute);
                    if (high - low > 4) yield break;
                    var count = Math.Abs(i - start) + 1;
                    if (count >= 4) yield return new(Math.Min(start, i), Math.Max(start, i), low, count * 10 - (high - low));
                }
            }

            return score > 0 ? (rides[first.Start..(first.End + 1)], rides[second.Start..(second.End + 1)]) : null;
        }

        private static (int Km, Entry[] Rides)? FavouriteDistance(Entry[] rides)
        {
            // Each ride can belong to at most two overlapping whole-km-centred bins.
            var bins = new SortedDictionary<int, List<Entry>>();
            foreach (var ride in rides)
            {
                var floor = (int)(ride.Metres / 1000);
                for (var km = Math.Max(5, floor); km <= Math.Min(400, floor + 1); km++)
                {
                    if (!bins.TryGetValue(km, out var group)) bins.Add(km, group = []);
                    group.Add(ride);
                }
            }
            (int Km, Entry[] Rides)? result = null;
            double best = 0;
            foreach (var (km, group) in bins)
            {
                // A uniform year belongs to the existing consecutive-distance story.
                if (group.Count == rides.Length || group.Count < Math.Max(7, .3 * rides.Length) ||
                    group[^1].Day - group[0].Day < 28) continue;
                var sample = group.ToArray();
                if (Days(sample) < 6) continue;
                var fit = sample.Length - .25 * Math.Abs(Median(sample) / 1000 - km);
                if (fit > best) (best, result) = (fit, (km, sample));
            }
            return result;
        }

        private static int? TerrainBoundary(Entry[] rides)
        {
            if (rides.Length < 14) return null;
            int? best = null;
            double strength = 0;
            for (var month = 2; month <= 12; month++)
            {
                var cut = Array.FindIndex(rides, a => a.Month >= month);
                if (Math.Min(cut, rides.Length - cut) < rides.Length * .35) continue;
                var a = Totals(rides[..cut]);
                var b = Totals(rides[cut..]);
                if (a.Days < 7 || b.Days < 7 || a.Up <= 0 || b.Up <= 0) continue;
                var length = (a.Metres / a.Count) / (b.Metres / b.Count);
                var climbing = (b.Up / b.Metres) / (a.Up / a.Metres);
                if (length < 1) (length, climbing) = (1 / length, 1 / climbing);
                if (length < 1 / .75 || climbing < 1.35 || length * climbing <= strength) continue;
                (strength, best) = (length * climbing, cut);
            }
            return best;
        }
    }
}
