using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public static partial class RecapPlanner
{
    // Count appearances once per edition. Different views of the same subject share a history.
    internal static string? Topic(string kind) => kind switch
    {
        "triple" or "rivals" => "ride bests",
        "busy" or "journal" or "diary" or "season" => "active months",
        "summer" or "calendarDuel" => "monthly distance",
        "room" or "switching" => "venues",
        "far" or "history" => "distance records",
        "lanes" or "balance" or "orbit" => "sport mix",
        "climb" or "ridge" => "ascent",
        "cluster" or "repeat" => "repeated distances",
        "daylight" => null,
        _ => kind
    };

    private sealed partial class Year
    {
        public List<RecapChoice[]> Choices { get; } = [];
        public RecapPredecessor? Shortlist { get; private set; }

        // The first pass establishes the length and main themes of the Trail. A richer
        // comparison can take the place of a single statistic without adding another stop.
        private void RefineChapters(List<RecapStop> stops, RecapPredecessor? previous, bool highlightsOnly)
        {
            if (stops.Count < 2) return;
            RecapStop? Find(string kind) => stops.Find(s => s.Kind == kind);
            var prior = (previous?.PublishedKinds ?? previous?.Kinds ?? []).Select(Topic).OfType<string>().ToHashSet();
            var byIndex = rows.ToDictionary(a => a.Index);

            bool Compare(string slot, string kind, int score, Entry[] evidence, RecapStop? existing = null)
            {
                if (Find(kind) != null || evidence.Length == 0) return false;
                var old = Find(slot);
                // Upgrade the closest related statistic first. A strong comparison can
                // still qualify when the original shortlist had no such statistic.
                if (old == null && existing == null)
                {
                    string[] substitutes = kind switch
                    {
                        "calendarDuel" => ["busy", "season", "far", "weekday", "stack", "week"],
                        "lanes" => ["balance", "weekday", "busy", "stack"],
                        "room" => ["duration", "weekday", "busy", "week"],
                        "summer" => ["season", "busy", "weekday"],
                        "triple" => ["far", "climb"],
                        "journal" or "diary" => ["weekday"],
                        "history" => ["duration", "climb"],
                        "breakaway" => ["duration", "climb"],
                        _ => []
                    };
                    old = substitutes.Select(Find).FirstOrDefault(s => s is { ArchiveFirst: false, HasRecord: false } &&
                        (kind is not ("triple" or "breakaway") || s.Indexes.Contains(evidence[^1].Index)));
                    if (old == null && kind is "calendarDuel" or "lanes" or "room" or "triple" or "journal" &&
                        stops.Count < 5 && !stops.Any(s => byIndex[s.AnchorIndex ?? s.Indexes[^1]].Day == evidence[^1].Day))
                    {
                        var extra = new RecapStop(kind, evidence.Select(r => r.Index).ToArray());
                        offers.Add(new(kind, score, evidence[^1], extra));
                        stops.Add(extra);
                        return true;
                    }
                }
                if (old == null) return false;
                slot = old.Kind;
                var original = offers.First(o => o.Stop == old);
                var other = stops.Where(s => s != old).ToArray();
                // Multi-year and multi-month comparisons intentionally revisit the same
                // ride or period. For standalone highlights keep distinct dates.
                if (kind is "triple" or "rivals" or "journal" or "diary" or "summer" or "calendarDuel" &&
                    other.Any(s => !(kind == "rivals" && s.Kind == "far") &&
                        byIndex[s.AnchorIndex ?? s.Indexes[^1]].Day == evidence[^1].Day)) return false;
                var candidate = existing ?? new RecapStop(kind, evidence.Select(r => r.Index).ToArray());
                if (existing == null) offers.Add(new(original.Family, score, evidence[^1], candidate));

                RecapChoice Rank(string name, int basis)
                {
                    var topic = Topic(name)!;
                    var uses = history.TopicCounts.GetValueOrDefault(topic);
                    var penalty = Math.Min(24, uses * 7 + (prior.Contains(topic) ? 5 : 0));
                    var overlap = other.Any(s => Topic(s.Kind) == topic) ? 7 : 0;
                    return new(name, basis, uses, penalty, overlap);
                }
                var current = Rank(slot, (int)Math.Round(original.Score));
                var alternative = Rank(kind, score);
                var replace = alternative.Score > current.Score;
                Choices.Add(replace ? [alternative, current] : [current, alternative]);
                if (replace) stops[stops.IndexOf(old)] = candidate;
                return replace;
            }

            var rides = rows.Where(a => a.Sport == SportKind.Cycling).ToArray();
            var active = months.Where(m => m.Length > 0).ToArray();
            var most = active.MaxBy(m => m.Length)!;
            var furthest = active.MaxBy(m => m.Sum(a => a.Metres))!;
            var distance = furthest.Sum(a => a.Metres);
            var uniqueDistance = active.Count(m => m.Sum(a => a.Metres) == distance) == 1;
            var uniqueCount = active.Count(m => m.Length == most.Length) == 1;

            if (!highlightsOnly && most != furthest && uniqueDistance && uniqueCount &&
                furthest.Length >= 4 && most.Length > 1.5 * furthest.Length && most.Sum(a => a.Metres) * 2 < distance)
                Compare("duo", "calendarDuel", 112, [.. most.Concat(furthest).OrderBy(a => a.Index)]);

            var firstRun = Array.FindIndex(rows, a => a.Sport == SportKind.Running);
            if (firstRun > 0 && Find("debut") is { ArchiveFirst: true } debut && debut.Indexes[0] == rows[firstRun].Index &&
                rows.Take(firstRun).Count(a => a.Sport == SportKind.Cycling) >= 5)
            {
                var both = rows[firstRun..].Where(a => a.Sport is SportKind.Running or SportKind.Cycling).ToArray();
                if (both[^1].Month > both[0].Month &&
                    both.Count(a => a.Sport == SportKind.Cycling) >= 5 && both.Count(a => a.Sport == SportKind.Running) >= 5 &&
                    Array.FindIndex(both, a => a.Sport == SportKind.Cycling) < Array.FindLastIndex(both, a => a.Sport == SportKind.Running))
                    Compare("week", "lanes", 84, both);
            }

            if (rides.Length < 8)
            {
                SortStops(stops);
                return;
            }
            if (Find("twins") is { } pair && offers.FirstOrDefault(o => o.Stop.Kind == "trace")?.Stop is
                { Route.Shown.Length: 2 } trace && pair.Indexes.All(trace.Indexes.Contains))
                Compare("week", "trace", 103, trace.Indexes.Select(i => byIndex[i]).ToArray(), trace);
            if (Find("ridge") is { Indexes.Length: >= 7 } &&
                offers.Find(o => o.Stop.Kind == "busy") is { } busy && Find("thread") == null && Find("streak") == null)
                Compare("week", "busy", (int)busy.Score, busy.Stop.Indexes.Select(i => byIndex[i]).ToArray(), busy.Stop);

            var far = rides.MaxBy(a => a.Metres)!;
            var longest = rides.MaxBy(a => a.Seconds)!;
            bool Leads(Entry winner, Func<Entry, double> metric) =>
                metric(winner) > 0 && rides.All(a => a == winner || metric(a) < metric(winner));
            var allRides = rides.Length == rows.Length;
            if (allRides && Leads(far, a => a.Metres) && Leads(longest, a => a.Seconds) && Leads(longest, a => a.Up))
            {
                if (far == longest)
                    Compare("duration", "triple", 99, [far]);
                else if (Find("duo") == null && far.Day != longest.Day && far.Metres - longest.Metres >= 100 &&
                    longest.Seconds - far.Seconds >= 60 && (Find("far") == null || uniqueCount && most.Length >= 5))
                {
                    // When both winners already have stops, replace the redundant
                    // distance card with the training journal only if both swaps work.
                    var separate = Find("far") != null;
                    var original = Find("duration");
                    var offerCount = offers.Count;
                    var choiceCount = Choices.Count;
                    if (Compare("duration", "rivals", 102, far.Index < longest.Index ? [far, longest] : [longest, far]) &&
                        separate && !Compare("far", "diary", 104, most))
                    {
                        stops[stops.IndexOf(Find("rivals")!)] = original!;
                        Choices.RemoveRange(choiceCount, Choices.Count - choiceCount);
                        offers.RemoveRange(offerCount, offers.Count - offerCount);
                    }
                }
            }

            var maximumDays = active.Max(Days);
            var topDays = active.Where(m => Days(m) == maximumDays).ToArray();
            if (allRides && topDays.Length == 2 && maximumDays >= 4 && Find("diary") == null)
                Compare("busy", "journal", 90, [.. topDays.SelectMany(m => m)]);
            else if (allRides && uniqueCount && most.Length >= 5 && Find("diary") == null)
                Compare("busy", "diary", 88, most);

            if (Find("switching") != null || rides.Any(r => r.Activity.IsIndoor))
            {
                var inside = rides.Where(r => r.Activity.IsIndoor).ToArray();
                var outside = rides.Where(r => !r.Activity.IsIndoor).ToArray();
                if (inside.Length > outside.Length && outside.Length >= 3 &&
                    outside.Sum(r => r.Metres) - inside.Sum(r => r.Metres) >= 100)
                    Compare("milestone", "room", 99, rides);
                if (allRides && Find("switching") != null && uniqueDistance && distance > 0 && furthest.Length >= 4 &&
                    furthest.All(a => !a.Activity.IsIndoor) && Find("twins") == null)
                    Compare("trace", "summer", 88, furthest);
            }

            if (Find("repeat") is { } run && byIndex[run.Indexes[0]].Sport == SportKind.Cycling)
            {
                var pos = Array.FindIndex(rows, r => r.Index == run.Indexes[0]);
                var km = Math.Round(rows[pos].Metres / 1000, MidpointRounding.AwayFromZero);
                var before = rows.Take(pos - 1).Reverse().TakeWhile(a =>
                    a.Sport == SportKind.Cycling && Math.Abs(a.Metres - km * 1000) <= km * 10).Take(4).Reverse().ToArray();
                if (pos > 0 && rows[pos - 1] == far && before.Length >= 3 && far.Metres >= km * 3000 &&
                    Leads(far, a => a.Metres))
                    Compare(Find("duo") != null ? "duo" : "far", "breakaway", 117, [.. before, far]);
            }
            // An archive-first century already tells the story of a new distance high.
            if (Find("century") is not { ArchiveFirst: true } && history.RideRecords.Length >= 3 && far.Metres > history.RideRecords[^1].Metres &&
                Find("far") == null && Find("duo") == null)
                Compare(Find("century") is { ArchiveFirst: false } ? "century" : "milestone", "history", 113, [far]);

            SortStops(stops);
        }

        private static void SortStops(List<RecapStop> stops)
        {
            var ordered = stops.OrderBy(s => s.AnchorIndex ?? s.Indexes[^1]).ToArray();
            stops.Clear();
            stops.AddRange(ordered);
        }
    }
}
