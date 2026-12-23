using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public static partial class RecapPlanner
{
    public static bool IsMixedStory(RecapStop stop) => stop.Kind is
        "habit" or "thread" or "lead" or "orbit" or "pairsOnFoot" or "strokes" or "hidden" or "midnight" or "farewell";

    public static double RunBand(RecapActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        return Math.Floor(activity.Metres / 100 + .5);
    }

    // All inputs come from the same owner snapshot, sorted by instant. Only read an adjacent
    // year's matching prefix. A new ride in July shouldn't invalidate last year's running story.
    public static RecapConnections Connections(RecapActivity[] current, RecapActivity[] previous, RecapActivity[] next)
    {
        static bool Match(RecapActivity? a, RecapActivity? b) =>
            a is { Sport: SportKind.Walking, Start.Month: 12, Start.Day: 31, Metres: > 0, Seconds: > 0 } &&
            b is { Sport: SportKind.Walking, Start.DayOfYear: 1 } && b.Start.Year == a.Start.Year + 1 &&
            (b.Start - a.Start).TotalHours is > 0 and < 12 &&
            Math.Abs(b.Metres - a.Metres) <= .1 * a.Metres && Math.Abs(b.Seconds - a.Seconds) <= .1 * a.Seconds;

        var first = current.FirstOrDefault(r => r.HasMeasurements);
        var last = current.LastOrDefault(r => r.HasMeasurements);
        var before = previous.LastOrDefault(r => r.HasMeasurements);
        var after = next.FirstOrDefault(r => r.HasMeasurements);
        RecapActivity[] continuation = [];
        if (after != null && last != null && after.Start.Year == last.Start.Year + 1)
        {
            var runs = current.Where(r => r.Sport == SportKind.Running && r.HasMeasurements).ToArray();
            if (RunShift(runs) != null)
                continuation = next.Where(r => r.Sport == SportKind.Running && r.HasMeasurements)
                    .TakeWhile(r => RunBand(r) == RunBand(runs[^1])).ToArray();
        }
        return new(Match(before, first) ? before : null, Match(last, after) ? after : null, continuation);
    }

    // Allow the two distances to interleave before the new band becomes consistent.
    private static int? RunShift(RecapActivity[] runs)
    {
        if (runs.Length < 13) return null;
        var low = RunBand(runs[0]);
        var split = Array.FindIndex(runs, a => RunBand(a) != low);
        if (low <= 0 || split < 8) return null;
        var high = RunBand(runs[split]);
        if (high < 1.5 * low || runs.Any(r => RunBand(r) != low && RunBand(r) != high) ||
            runs.TakeLast(5).Any(r => RunBand(r) != high)) return null;
        return split;
    }

    private sealed partial class Year
    {
        private void MixedStories(RecapConnections? connections)
        {
            if (connections?.PreviousWalk != null)
            {
                offers.RemoveAll(o => o.Stop.Kind == "first");
                Offer("midnight", "opening", 116, [rows[0]]);
            }
            if (connections?.NextWalk != null)
            {
                offers.RemoveAll(o => o.Stop.Kind == "latest");
                Offer("farewell", "ending", 112, [rows[^1]]);
            }

            var runs = rows.Where(r => r.Sport == SportKind.Running).ToArray();
            if (RunShift(runs.Select(r => r.Activity).ToArray()) is { } split)
                offers.Add(new("runShift", 116, runs[^1], new RecapStop("habit", runs.Select(r => r.Index).ToArray())
                { GroupBoundary = split }));

            var rowing = rows.Where(r => r.Sport == SportKind.Rowing).ToArray();
            var crossing = Array.FindIndex(rowing, r => r.Metres >= 1000);
            if (crossing is >= 2 and <= 6 && history.Sports?.Contains(SportKind.Rowing) != true &&
                rowing.Take(crossing).All(a => a.Metres > 0))
            {
                var rest = rowing[crossing..];
                if (rest.Length >= 10 && Days(rest) >= 6 && rest.Count(a => a.Metres >= 1000) >= .85 * rest.Length)
                {
                    offers.RemoveAll(o => o.Stop.Kind == "debut" && o.End.Sport == SportKind.Rowing);
                    offers.Add(new("newSport", 113, rest[0],
                        new RecapStop("strokes", rowing.Select(r => r.Index).ToArray(), ArchiveFirst: true)
                        { GroupBoundary = crossing, AnchorIndex = rest[0].Index }));
                }
            }

            if (Variety(rows) < 2) return;
            if (offers.Find(c => c.Stop.Kind == "streak") is { } streak)
            {
                var span = streak.Stop.WholeStreak ? rows : rows.Where(r => streak.Evidence.Contains(r.Index)).ToArray();
                var solo = ByDay(span).Where(d => Variety(d) == 1).CountBy(d => d[0].Sport);
                if (solo.Count(p => p.Value >= 2) >= 2)
                {
                    offers.Remove(streak);
                    Offer("thread", "calendar", 114, span);
                }
            }
            WalkingLead();
            FourSports();
            PairedDays();
            HiddenMilestone(runs);
        }

        // Eligible reporting years open after all three in-year seasons have finished.
        private void WalkingLead()
        {
            double advantage = 0;
            Entry[] sample = [];
            foreach (var start in new[] { 2, 5, 8 })
            {
                var season = months[start..(start + 3)];
                if (season.Any(m => m.Length == 0)) continue;
                var list = season.SelectMany(m => m).ToArray();
                var totals = list.GroupBy(a => a.Sport).ToDictionary(g => g.Key, g => Totals(g.ToArray()));
                if (!totals.TryGetValue(SportKind.Walking, out var walk) ||
                    !totals.TryGetValue(SportKind.Cycling, out var ride) ||
                    walk.Days < 10 || ride.Count < 2 * walk.Count || ride.Seconds <= 0 ||
                    walk.Seconds <= 1.2 * ride.Seconds || walk.Seconds - ride.Seconds <= advantage) continue;
                if (totals.Any(t => t.Key != SportKind.Cycling && t.Value.Count >= ride.Count ||
                                    t.Key != SportKind.Walking && t.Value.Seconds >= walk.Seconds)) continue;
                (advantage, sample) = (walk.Seconds - ride.Seconds, list);
            }
            if (sample.Length > 0) Offer("lead", "leader", 109, sample);
        }

        private void FourSports()
        {
            // Compare instants even on a clock-change weekend. The dial shows local wall time.
            var counts = new Dictionary<SportKind, int>();
            var shortest = TimeSpan.FromDays(1);
            int start = 0, length = 0, left = 0;
            for (var right = 0; right < rows.Length; right++)
            {
                var sport = rows[right].Sport;
                counts[sport] = counts.GetValueOrDefault(sport) + 1;
                while (counts.Count == 4)
                {
                    var span = rows[right].Start - rows[left].Start;
                    if (span > TimeSpan.Zero && span < shortest)
                        (shortest, start, length) = (span, left, right - left + 1);
                    var outgoing = rows[left++].Sport;
                    if (--counts[outgoing] == 0) counts.Remove(outgoing);
                }
            }
            if (length > 0)
                Offer("orbit", "orbit", 121, rows[start..(start + length)]);
        }

        private void PairedDays()
        {
            var paired = days.Select(d => d.Where(r => r.Sport is SportKind.Walking or SportKind.Rowing).ToArray())
                .Where(d => Variety(d) == 2).ToArray();
            // Count dates once. Keep all contributing activities available in the evidence list.
            if (paired.Length >= 8 && paired.All(d => d.Last(r => r.Sport == SportKind.Walking).Start <
                                                      d.First(r => r.Sport == SportKind.Rowing).Start))
                Offer("pairsOnFoot", "pairing", 117, paired.SelectMany(d => d).ToArray());
        }

        private void HiddenMilestone(Entry[] runs)
        {
            var stack = offers.Find(c => c.Stop.Kind == "stack");
            if (stack == null || Variety(rows.Where(r => stack.Evidence.Contains(r.Index)).ToArray()) < 3) return;
            double distance = 0;
            int[] targets = [1000000, 500000, 250000, 100000, 50000];
            foreach (var run in runs)
            {
                var before = distance;
                distance += run.Metres;
                if (!stack.Evidence.Contains(run.Index)) continue;
                var target = targets.FirstOrDefault(t => before < t && distance >= t);
                if (target == 0) continue;
                offers.Remove(stack);
                offers.Add(new(stack.Family, 122, stack.End,
                    new RecapStop("hidden", stack.Stop.Indexes, Milestone: target) { AnchorIndex = run.Index }));
                break;
            }
        }

        // For close multisport stories, give a new season comparison a chance before
        // repeating a streak. Keep the change only if every other selection still fits.
        private List<RecapStop> VaryStreak(List<RecapStop> chosen, RecapPredecessor previous)
        {
            if (!previous.Kinds.Contains("thread") || previous.Kinds.Contains("lead")) return chosen;
            var streak = offers.Find(c => c.Stop.Kind == "thread");
            var lead = offers.Find(c => c.Stop.Kind == "lead");
            if (lead == null || streak == null || !chosen.Contains(streak.Stop) || chosen.Contains(lead.Stop) ||
                streak.Score - lead.Score > 6) return chosen;
            var alternative = SelectStories(offers.Where(o => o != streak).ToList(), previous, history);
            return alternative.Count == chosen.Count && alternative.Contains(lead.Stop) &&
                chosen.All(s => s == streak.Stop || alternative.Contains(s)) ? alternative : chosen;
        }
    }
}
