using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

/// <summary>Builds a deterministic Trail from one reporting year, ordered by instant then activity ID.</summary>
public static partial class RecapPlanner
{
    // Bump when changing scoring, thresholds or the persisted model.
    public const int Version = 15;
    private static readonly int[] Milestones = [5000000, 3000000, 2000000, 1000000];

    public static RecapPlan Build(IReadOnlyList<RecapActivity> activities, RecapHistory? history = null,
        RecapPredecessor? previous = null, RecapRoute? route = null, RecapConnections? connections = null)
    {
        ArgumentNullException.ThrowIfNull(activities);
        if (activities.Count == 0) throw new ArgumentException("A trail needs at least one activity.", nameof(activities));
        // Keep indexes into the full library. Empty recordings belong in the summary,
        // but should not create a streak, a second ride, or a record of their own.
        var all = activities.Select((activity, index) => new Entry(index, activity)).ToArray();
        var rows = all.All(a => a.Activity.HasMeasurements) ? all : all.Where(a => a.Activity.HasMeasurements).ToArray();
        var bands = Bands(all);
        var days = ByDay(all);
        var months = Months(all);
        var highlights = rows == all ? null : Bands(rows);
        var year = new Year(rows, rows == all ? days : ByDay(rows), rows == all ? months : Months(rows), history ?? new());
        var stops = rows.Length == 0 ? [] : year.Build(highlights ?? bands, previous, route, connections, rows != all);
        var sports = Enum.GetValues<SportKind>().Select(s => Totals(all.Where(a => a.Sport == s).ToArray())).ToArray();
        return new(Totals(all), months.Select(Totals).ToArray(), sports, bands,
            days.Count(d => d.Length > 1), days.Count(d => Variety(d) > 1), stops, highlights,
            Cover(stops, all, rows.FirstOrDefault() ?? all[0]), year.Count, year.Alternatives(stops))
        {
            Bonus = year.Bonus(stops),
            Choices = [.. year.Choices],
            Shortlist = year.Shortlist,
            PreviousYear = previous?.Year,
            Introduced = year.Introduced,
            Replaced = year.Replaced
        };
    }

    private static RecapCover Cover(RecapStop[] stops, Entry[] all, Entry first)
    {
        var mixed = stops.FirstOrDefault(s => s.Kind == "orbit") ?? stops.FirstOrDefault(s => s.Kind == "habit");
        if (mixed != null)
        {
            var start = all[mixed.Indexes[mixed.GroupBoundary ?? 0]].Start;
            return new(start.Year, mixed.Kind, start.Month, start.Hour);
        }
        var feature = stops.FirstOrDefault(s => s.Kind == "twins" || s.GridHour.HasValue);
        if (feature != null)
        {
            var a = feature.GridHour.HasValue ? all[feature.Indexes[0]] : all[feature.Indexes[^1]];
            return new(first.Start.Year, feature.GridHour.HasValue ? "matrix" : "twins", a.Month, a.Start.Hour);
        }
        foreach (var kind in new[] { "startPair", "contrast", "repeat", "ridge", "switching", "debut", "finish", "duo", "far", "gap", "streak" })
        {
            var match = stops.FirstOrDefault(s => s.Kind == kind);
            if (match == null || kind == "ridge" && match.Indexes.Length < 7 || kind == "far" && !match.HasRecord)
                continue;
            var scene = kind is "contrast" or "startPair" ? first : all[match.Indexes[^1]];
            return new(first.Start.Year, kind, scene.Month, scene.Start.Hour);
        }
        return new(first.Start.Year, "trail", first.Month, first.Start.Hour);
    }

    private sealed record Entry(int Index, RecapActivity Activity)
    {
        public DateTimeOffset Start => Activity.Start;
        public int Day => Start.DayOfYear;
        public int Month => Start.Month;
        public SportKind Sport => Activity.Sport;
        public double Metres => Activity.Metres;
        public double Seconds => Activity.Seconds;
        public double Up => Activity.Up;
    }

    private sealed record Candidate(string Family, double Score, Entry End, RecapStop Stop)
    {
        public double? TypicalDistance { get; init; }
        public bool Historical => Stop.ArchiveFirst || Stop.HasRecord;
        public string Layout => LayoutOf(Stop);
        public HashSet<int> Evidence { get; } = [.. Stop.Indexes];
    }

    private static string LayoutOf(RecapStop stop) => stop.Kind switch
    {
        "gap" or "startPair" or "hidden" or "calendarDuel" or "breakaway" => "reveal",
        "midnight" or "farewell" => "bridge",
        _ when IsMixedStory(stop) => stop.Kind,
        "week" or "finish" => "bars",
        "far" when stop.HasRecord => "comparison",
        "duo" or "change" => "comparison",
        "streak" or "balance" or "pairs" => "grid",
        "routine" or "weekend" or "stack" or "weekday" or "busy" or "season" => "paper",
        "split" or "contrast" => "split",
        "ridge" or "repeat" or "debut" => stop.Kind,
        _ when IsCyclingStory(stop) => stop.Kind,
        "triple" or "rivals" or "journal" or "diary" or "summer" or "room" or "history" or "lanes" => stop.Kind,
        _ => "vista"
    };

    public static RecapPredecessor Predecessor(RecapPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return Describe(plan.Cover.Year, plan.Stops.Where(s => s.Kind != "daylight").ToArray());
    }

    private static RecapPredecessor Describe(int year, IReadOnlyList<RecapStop> stops) =>
        new(year, stops.Select(s => s.Kind).ToArray(), stops.Select(LayoutOf).Distinct().ToArray());

    private static int Days(Entry[] rows) => rows.Select(a => a.Day).Distinct().Count();
    private static int Variety(Entry[] rows) => rows.Select(a => a.Sport).Distinct().Count();
    private static Entry[][] ByDay(Entry[] rows) => rows.GroupBy(a => a.Day).Select(group => group.ToArray()).ToArray();
    private static Entry[][] Months(Entry[] rows) =>
        Enumerable.Range(1, 12).Select(m => rows.Where(a => a.Month == m).ToArray()).ToArray();
    private static RecapBand[] Bands(Entry[] rows) =>
        new[] { Band(rows, 0, 12), Band(rows, 12, 17), Band(rows, 17, 24) }.Where(b => b.HourCounts.Sum() > 0).ToArray();
    private static RecapTotals Totals(Entry[] rows) => new(rows.Length, Days(rows),
        rows.Sum(a => a.Metres), rows.Sum(a => a.Seconds), rows.Sum(a => a.Up));

    private static RecapBand Band(Entry[] rows, int from, int to)
    {
        var entries = rows.Where(a => a.Start.Hour >= from && a.Start.Hour < to).ToArray();
        var counts = new int[to - from];
        foreach (var a in entries) counts[a.Start.Hour - from]++;
        var sports = entries.CountBy(a => a.Sport).OrderByDescending(pair => pair.Value).ToArray();
        var leader = sports.Length == 1 || sports.Length > 1 && sports[0].Value > sports[1].Value;
        return new(from, to, counts, leader ? sports[0].Key : null, leader ? sports[0].Value : 0);
    }

    private sealed partial class Year(Entry[] rows, Entry[][] days, Entry[][] months, RecapHistory history)
    {
        private readonly List<Candidate> offers = [];

        public int Count => offers.Count;
        public string[] Alternatives(RecapStop[] selected) =>
            offers.Select(c => c.Stop.Kind).Except(selected.Select(s => s.Kind)).ToArray();

        public string[] Introduced { get; private set; } = [];
        public string[] Replaced { get; private set; } = [];
        public RecapStop[] Bonus(RecapStop[] stops) =>
            offers.Select(c => c.Stop).Where(s => (IsCyclingStory(s) || IsMixedStory(s)) && !stops.Contains(s)).ToArray();

        public RecapStop[] Build(RecapBand[] bands, RecapPredecessor? previous, RecapRoute? route,
            RecapConnections? connections, bool highlightsOnly)
        {
            Bookends();
            if (rows.Length > 1)
            {
                Records();
                // In a tie, prefer a supported distance shift to describing just one side of it.
                DistanceChanges();
                Calendar(Totals(rows), months.Select(Totals).ToArray());
                LateDebut();
                WeekdayRoutine();
                WeekendRoutine();
                ContrastingRoutines();
                RepeatedDistance();
            }
            var grid = CyclingStories(route);
            MixedStories(connections);
            var stops = SelectStories(offers, previous, history);
            if (previous != null)
            {
                var independent = SelectStories(offers, null, history);
                stops = VaryStreak(stops, previous);
                // Don't let a close call crowd out the evidence needed for a full Trail.
                if (stops.Count < Math.Min(5, independent.Count)) stops = independent;
                var chosenKinds = stops.Select(s => s.Kind).ToArray();
                var independentKinds = independent.Select(s => s.Kind).ToArray();
                Introduced = chosenKinds.Except(independentKinds).ToArray();
                Replaced = independentKinds.Except(chosenKinds).ToArray();
            }
            // Compare like with like. A chapter that combines two highlights must not
            // cause a cascade of unrelated shortlist changes in the following years.
            var seed = Describe(rows[0].Start.Year, stops);
            RefineChapters(stops, previous, highlightsOnly);
            if (Choices.Count != 0 || stops.Count != seed.Kinds.Length) Shortlist = seed with { PublishedKinds = stops.Select(s => s.Kind).ToArray() };
            if (stops.Count > 1) AddDaylight(stops, bands, rows.Length, MorningShift(), grid);
            return [.. stops];
        }

        private void Offer(string kind, string family, double score, Entry[] evidence,
            int? minute = null, double? left = null, double? right = null, double? splitAt = null,
            RecapActivity? record = null, bool archiveFirst = false, int? offset = null, int? milestone = null,
            bool wholeStreak = false)
        {
            if (evidence.Length == 0) return;
            offers.Add(new(family, score, evidence[^1],
                new(kind, evidence.Select(a => a.Index).ToArray(), Minute: minute, LeftMedian: left, RightMedian: right,
                    SplitAtMetres: splitAt, HasRecord: record != null, ArchiveFirst: archiveFirst, Offset: offset, Milestone: milestone,
                    WholeStreak: wholeStreak))
            { TypicalDistance = kind == "repeat" ? Median(evidence) : null });
        }

        private void Bookends()
        {
            var first = rows[0];
            Offer("first", "opening", first.Start.Hour < 5 ? 97 : first.Day == 1 && days[0].Length == 1 ? 78 : 39, [first]);
            if (rows.Length == 1) return;
            if (history.Longest == null && first.Metres > 0 && rows[1].Day == first.Day + 1 &&
                rows[1].Sport == first.Sport && rows[1].Metres > 5 * first.Metres)
                Offer("startPair", "opening", 111, [first, rows[1]]);
            var pairs = days.TakeWhile(d => d.Length == 2 && d.All(a => a.Sport == first.Sport)).ToArray();
            if (pairs.Length >= 4 && pairs.Length < days.Length)
                Offer("pairs", "opening", 90 + Math.Min(10, pairs.Length), pairs.SelectMany(d => d).ToArray());
            if (days.Length >= 2)
            {
                var gap = days.Zip(days.Skip(1), (a, b) => (Before: a[^1], After: b[0], Span: b[0].Day - a[0].Day))
                    .MaxBy(g => g.Span);
                if (gap.Span > 30) Offer("gap", "pause", Math.Min(96, 65 + gap.Span / 2.8), [gap.Before, gap.After]);
            }
            var end = rows.Where(a => a.Start is { Month: 12, Day: >= 26 }).ToArray();
            var finalDay = rows[^1].Start is { Month: 12, Day: 31 };
            if (finalDay && end.Length >= 5 && Days(end) >= 4 && end.Sum(a => a.Metres) > rows.Sum(a => a.Metres) * .08)
                Offer("finish", "ending", 113, end);
            else Offer("latest", "ending", finalDay ? 94 : 36, [rows[^1]]);
        }

        private void Records()
        {
            var ordered = rows.OrderByDescending(a => a.Metres).Take(3).ToArray();
            var far = ordered[0];
            var second = ordered[1];
            var previous = history.Longest is { Metres: > 0 } past && far.Metres > past.Metres && far.Metres >= 10000 ? past : null;
            if (far.Metres > second.Metres)
                Offer("far", "distance", previous != null ? 90 : 61 + Math.Min(16, (1 - second.Metres / far.Metres) * 70),
                    [far], record: previous);
            var apart = Math.Abs(far.Day - second.Day);
            if (ordered.Length == 3 && far.Sport == second.Sport && apart is > 0 and <= 21 &&
                second.Metres >= 1000 && second.Metres > ordered[2].Metres && (apart == 7 || second.Metres >= .975 * far.Metres))
                Offer("duo", "distance", 101, far.Index < second.Index ? [far, second] : [second, far], record: previous);
            if (rows.FirstOrDefault(a => a.Sport == SportKind.Cycling && a.Metres >= 100000) is { } hundred)
                Offer("century", "landmark", history.Century ? 90 : 100, [hundred], archiveFirst: !history.Century);

            var longest = rows.MaxBy(a => a.Seconds)!;
            if (longest.Seconds > 0) Offer("duration", "endurance", Math.Min(88, 56 + longest.Seconds / 500), [longest]);
            var climb = rows.MaxBy(a => a.Up)!;
            var highest = rows.Where(a => a.Up >= 1000).ToArray();
            if (highest.Length >= 2)
                Offer("ridge", "ascent", 95 + Math.Min(18, highest.Length * 1.35), highest,
                    record: history.Highest is { Up: > 0 } high && climb.Up > high.Up ? high : null);
            if (climb.Up > 0) Offer("climb", "ascent", climb.Up >= 1000 ? 86 : 54, [climb]);
        }

        private void RepeatedDistance()
        {
            // Consecutive outings within 1% of the same whole km. No inference about GPS routes.
            int start = 0, best = 0, length = 0, dates = 0;
            double km = 0;
            for (var i = 0; i < rows.Length; i++)
            {
                var rounded = Math.Round(rows[i].Metres / 1000, MidpointRounding.AwayFromZero);
                if (rounded <= 0 || Math.Abs(rows[i].Metres - rounded * 1000) > rounded * 10)
                {
                    start = i + 1;
                    km = 0;
                    continue;
                }
                if (km != rounded || rows[start].Sport != rows[i].Sport)
                {
                    start = i;
                    dates = 1;
                }
                else if (rows[i - 1].Day != rows[i].Day) dates++;
                km = rounded;
                if (dates >= 4 && i - start + 1 > length) (best, length) = (start, i - start + 1);
            }
            if (length < 6) return;
            // A uniform distance across the entire year is less distinctive than a run within it.
            var score = length == rows.Length ? 70 : Math.Min(113, 75 + length);
            Offer("repeat", "distancePattern", score, rows[best..(best + length)]);
        }

        private static double Median(Entry[] items)
        {
            var values = items.Select(a => a.Metres).Order().ToArray();
            return (values[(items.Length - 1) / 2] + values[items.Length / 2]) / 2;
        }

        private void LateDebut()
        {
            foreach (var sport in rows.GroupBy(a => a.Sport))
            {
                var debut = sport.First();
                if (debut.Month < 7 || debut.Day == rows[0].Day || sport.All(a => a.Day == debut.Day)) continue;
                Offer("debut", "newSport", Math.Min(104, 75 + Array.IndexOf(rows, debut) / 3d),
                    sport.TakeWhile(a => a.Day == debut.Day).ToArray(),
                    archiveFirst: history.Sports?.Contains(debut.Sport) != true);
            }
        }

        private void DistanceChanges()
        {
            foreach (var sport in rows.Select(a => a.Sport).Distinct().Order())
            {
                Entry[] previous = [];
                foreach (var month in months)
                {
                    // A timed indoor session with no distance is still a valid start,
                    // but doesn't tell us how far the person travelled.
                    var current = month.Where(a => a.Sport == sport && a.Metres > 0).ToArray();
                    if (current.Length < 7 || Days(current) < 4)
                    {
                        previous = [];
                        continue;
                    }
                    // A midpoint inside the gap isn't representative of either group.
                    // Exclude that month on both sides of any median comparison.
                    if (OfferSplitAndCheckMedian(current))
                    {
                        previous = [];
                        continue;
                    }
                    if (previous.Length > 0)
                    {
                        var left = Median(previous);
                        var right = Median(current);
                        var ratio = Math.Max(left, right) / Math.Min(left, right);
                        if (double.IsFinite(ratio) && ratio >= 2.5 && Math.Abs(left - right) >= 1000)
                            Offer("change", "distancePattern", Math.Min(93, 73 + ratio * 5), [.. previous, .. current], left: left, right: right);
                    }
                    previous = current;
                }
            }
        }

        private bool OfferSplitAndCheckMedian(Entry[] month)
        {
            // Require a large empty interval, with repeated outings on both sides.
            // Prefer a balanced split with broad support over a few outliers.
            if (month.Length < 8) return false;
            var ordered = month.OrderBy(a => a.Metres).ToArray();
            var minimum = Math.Max(4, (int)Math.Ceiling(month.Length * .35));
            var splitMedian = false;
            for (var i = minimum; i <= month.Length - minimum; i++)
            {
                var low = ordered[i - 1].Metres;
                var high = ordered[i].Metres;
                if (high < low * 3 || high - low < 2000 || Days(ordered[..i]) < 3 || Days(ordered[i..]) < 3) continue;
                var support = Math.Min(i, month.Length - i);
                var score = 69 + 2 * Math.Min(11, support) + 16d * support / month.Length;
                Offer("split", "distancePattern", score, month, splitAt: low);
                if (i * 2 == month.Length) splitMedian = true;
            }
            return splitMedian;
        }

        private void WeekendRoutine()
        {
            var weekends = rows.Where(a => a.Start.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                .GroupBy(a => (a.Sport, a.Start.DayOfWeek, Period: a.Start.Hour < 12 ? 0 : a.Start.Hour < 17 ? 1 : 2));
            foreach (var group in weekends)
            {
                // One representative start per local date. A skipped weekend breaks the sequence.
                var runs = group.DistinctBy(a => a.Day).Select((a, i) => (Row: a, Key: a.Day - 7 * i))
                    .GroupBy(item => item.Key);
                if (runs.MaxBy(g => g.Count()) is { } run && run.Count() >= 5)
                {
                    var length = run.Count();
                    var score = Math.Min(100, 58 + length * 5);
                    Offer("weekend", "weekday", score, run.Select(x => x.Row).ToArray());
                }
            }
        }

        private int? MorningShift()
        {
            // Compare a contiguous three-month window to the rest of the same year.
            // Use month names in the UI so this works in either hemisphere.
            int? best = null;
            double largest = .35;
            if (rows.Length < 24 || months.Count(m => m.Length > 0) < 6) return null;
            var mornings = rows.Count(a => a.Start.Hour < 12);
            for (var start = 1; start <= 10; start++)
            {
                var window = months.Skip(start - 1).Take(3).ToArray();
                if (window.Any(m => m.Length == 0)) continue;
                var sample = window.SelectMany(m => m).ToArray();
                var rest = rows.Length - sample.Length;
                var sampleDays = Days(sample);
                if (sample.Length < 12 || rest < 12 || sampleDays < 6 || days.Length - sampleDays < 6) continue;
                var early = sample.Count(a => a.Start.Hour < 12);
                var difference = Math.Abs((double)early / sample.Length - (double)(mornings - early) / rest);
                if (difference > largest) (best, largest) = (start, difference);
            }
            return best;
        }

        private void WeekdayRoutine()
        {
            foreach (var sport in rows.GroupBy(a => a.Sport))
            {
                var weekdays = sport.DistinctBy(a => a.Day)
                    .Where(a => a.Start.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
                foreach (var month in weekdays.GroupBy(a => a.Month))
                {
                    var firsts = month.ToArray();
                    if (firsts.Length < 10) continue;
                    var window = firsts.CountBy(a => a.Start.Hour * 60 + a.Start.Minute / 10 * 10).MaxBy(p => p.Value);
                    if (window.Value < 10 || window.Value < .75 * firsts.Length) continue;
                    Offer("routine", "timing", 86 + window.Value * .55, firsts, window.Key);
                }
            }
        }

        private void ContrastingRoutines()
        {
            // Weekdays and weekends are disjoint, so the two groups can be recovered
            // from the single ordered evidence list without persisting duplicate rows.
            var weekdays = offers.Where(o => o.Stop.Kind == "routine").ToArray();
            var weekends = offers.Where(o => o.Stop.Kind == "weekend").ToArray();
            if (weekdays.Length == 0 || weekends.Length == 0) return;
            var byIndex = rows.ToDictionary(a => a.Index);
            foreach (var work in weekdays)
            {
                foreach (var rest in weekends)
                {
                    if (work.End.Sport == rest.End.Sport || rest.Evidence.Count(i => byIndex[i].Month == work.End.Month) < 3)
                        continue;
                    var combined = work.Stop.Indexes.Concat(rest.Stop.Indexes).Order().Select(i => byIndex[i]).ToArray();
                    Offer("contrast", "weekday", 115, combined, work.Stop.Minute);
                }
            }
        }

        private void PeakWeek()
        {
            if (days.Length <= 10) return;
            // Windows start on a local calendar day. Clamp the final week to Dec 31.
            var length = DateTime.IsLeapYear(rows[0].Start.Year) ? 366 : 365;
            var daily = new double[length];
            foreach (var a in rows) daily[a.Day - 1] += a.Seconds;
            var offsets = days.Select(d => Math.Min(length - 7, d[0].Day - 1)).Distinct();
            double Window(int offset)
            {
                double value = 0;
                for (var i = offset; i < offset + 7; i++) value += daily[i];
                return value;
            }
            var start = offsets.MaxBy(Window);
            var week = rows.Where(a => a.Day > start && a.Day <= start + 7).ToArray();
            var seconds = week.Sum(a => a.Seconds);
            if (Days(week) >= 3 && seconds > 0) Offer("week", "week", Math.Min(99, 55 + seconds / 1100), week, offset: start);
        }

        private void Calendar(RecapTotals all, RecapTotals[] monthly)
        {
            PeakWeek();
            var streak = days.Select((d, i) => (Day: d, Key: d[0].Day - i)).GroupBy(x => x.Key).MaxBy(g => g.Count())!;
            if (streak.Count() >= 14)
            {
                // A year-long continuous run only needs its final week as a sample.
                var span = streak.Count() == days.Length ? streak.TakeLast(7) : streak;
                Offer("streak", "calendar", Math.Min(110, 75 + streak.Count()), span.SelectMany(x => x.Day).ToArray(),
                    wholeStreak: streak.Count() == days.Length);
            }
            var busy = Enumerable.Range(0, 12).MaxBy(i => monthly[i].Days);
            var active = monthly[busy].Days;
            if (active >= 4) Offer("busy", "calendar", 53 + Math.Min(24, active), months[busy]);
            var peak = Enumerable.Range(0, 11).MaxBy(i => monthly[i].Metres + monthly[i + 1].Metres);
            var share = (monthly[peak].Metres + monthly[peak + 1].Metres) / all.Metres;
            if (monthly[peak].Days >= 5 && monthly[peak + 1].Days >= 5 && share is > .30 and < .90 &&
                (share > .70 || monthly.Count(m => m.Days > 0) >= 6))
                Offer("season", "season", Math.Min(87, 45 + share * 90), [.. months[peak], .. months[peak + 1]]);

            var biggest = days.OrderByDescending(d => d.Length).ThenByDescending(d => d.Sum(a => a.Seconds)).First();
            if (biggest.Length >= 2 && biggest.Length < rows.Length)
                Offer("stack", "oneDay", Math.Min(98, 45 + biggest.Length * 9), biggest);

            var milestone = Milestones.FirstOrDefault(n => all.Metres >= n);
            if (milestone > 0)
            {
                double distance = 0;
                foreach (var a in rows)
                {
                    distance += a.Metres;
                    if (distance < milestone) continue;
                    Offer("milestone", "landmark", 74, [a], milestone: milestone);
                    break;
                }
            }
            var weekday = days.GroupBy(d => d[0].Start.DayOfWeek).MaxBy(g => g.Count())!;
            if (weekday.Count() >= 5)
                Offer("weekday", "weekday", Math.Min(74, 38 + weekday.Count() * 115d / days.Length), weekday.SelectMany(d => d).ToArray());
            foreach (var month in months)
            {
                var counts = month.CountBy(a => a.Sport).Select(p => p.Value).ToArray();
                if (counts.Length >= 2 && counts[0] >= 5 && counts.All(c => c == counts[0]))
                    Offer("balance", "mix", counts.Length >= 3 ? 103 : 76, month);
            }
        }
    }

    private static double Overlap(Candidate first, Candidate second)
    {
        if (Compete(first, second)) return 1;
        var a = first.Evidence;
        var b = second.Evidence;
        var shared = a.Count(b.Contains);
        var small = Math.Min(a.Count, b.Count);
        var large = Math.Max(a.Count, b.Count);
        if (shared > 0 && large <= 2) return 1;
        if (shared > 0 && small <= 2 && large == 3 && (IsCyclingStory(first.Stop) || IsCyclingStory(second.Stop))) return 1;
        if (shared >= 2 && shared == small && large <= 8 && Math.Abs(first.End.Day - second.End.Day) <= 7) return 1;
        return (double)shared / (a.Count + b.Count - shared);
    }

    private static List<RecapStop> SelectStories(List<Candidate> offers, RecapPredecessor? previous, RecapHistory history)
    {
        var chosen = new List<Candidate>();
        // Five distinct dated stories plus Daylight when possible. Only strong evidence
        // earns an extra stop. Fixed offer order breaks ties, so a replay stays stable.
        while (chosen.Count < 8)
        {
            var threshold = chosen.Count >= 5 ? 76 : 28;
            Candidate? winner = null, varied = null;
            var variedScore = double.NegativeInfinity;
            var best = double.NegativeInfinity;
            foreach (var offer in offers)
            {
                if (chosen.Any(c => c.Family == offer.Family || c.End.Day == offer.End.Day)) continue;
                if (offer.Historical && chosen.Count(c => c.Historical) >= 2) continue;
                var overlap = chosen.Count == 0 ? 0 : chosen.Max(c => Overlap(offer, c));
                if (overlap >= .68) continue;
                var score = offer.Score - overlap * 32;
                if (chosen.Any(c => Math.Abs(c.End.Day - offer.End.Day) < 10)) score -= 10;
                if (chosen.Any(c => c.End.Month == offer.End.Month)) score -= 4;
                if (chosen.LastOrDefault(c => c.End.Index < offer.End.Index)?.Layout == offer.Layout) score -= 9;
                if (chosen.FirstOrDefault(c => c.End.Index > offer.End.Index)?.Layout == offer.Layout) score -= 9;
                if (score < threshold) continue;
                if (score > best) (best, winner) = (score, offer);
                if (previous == null) continue;
                var penalty = previous.Kinds.Contains(offer.Stop.Kind) ? 11 : previous.Layouts.Contains(offer.Layout) ? 3 : 0;
                // In the broad shortlist, archive frequency only breaks close calls.
                // Direct comparisons within a chapter have more room for variety.
                if (Topic(offer.Stop.Kind) is { } topic)
                    penalty += Math.Clamp(history.TopicCounts.GetValueOrDefault(topic) - 1, 0, 5);
                if (score - penalty > variedScore) (variedScore, varied) = (score - penalty, offer);
            }
            if (winner == null) break;
            // Keep outstanding stories and never lower the eligibility threshold to force variety.
            if (winner.Score < 99 && varied != null) winner = varied;
            chosen.Add(winner);
            chosen.Sort((a, b) => a.End.Index.CompareTo(b.End.Index));
        }
        return chosen.Select(c => c.Stop).ToList();
    }

    private static void AddDaylight(List<RecapStop> stops, RecapBand[] bands, int count, int? seasonStart, Entry[] grid)
    {
        // A handful of starts in one band shouldn't displace a well-supported seasonal shift.
        var minimumStarts = seasonStart.HasValue ? 12 : 2;
        var shift = bands.Zip(bands.Skip(1)).FirstOrDefault(pair =>
            pair.First.Leader.HasValue && pair.Second.Leader.HasValue && pair.First.Leader != pair.Second.Leader &&
            pair.First.HourCounts.Sum() >= minimumStarts && pair.Second.HourCounts.Sum() >= minimumStarts).Second;
        var strong = bands.FirstOrDefault(b => b.HourCounts.Sum() >= Math.Max(10, count * .75));
        var openSeason = seasonStart.HasValue;
        var featured = shift ?? strong ?? bands.MaxBy(b => b.HourCounts.Max())!;
        var position = seasonStart is { } start ? (start + .5) / 12 : shift?.From == 17 ? .70 : strong != null ? .34 : .50;
        var slot = Math.Clamp((int)Math.Round(position * stops.Count, MidpointRounding.AwayFromZero), 1, stops.Count - 1);
        stops.Insert(slot, new("daylight", grid.Select(a => a.Index).ToArray(), openSeason ? 0 : featured.From,
            SeasonStartMonth: seasonStart)
        { GridHour = grid.FirstOrDefault()?.Start.Hour });
    }
}
