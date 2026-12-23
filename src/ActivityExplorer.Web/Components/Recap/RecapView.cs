using System.Globalization;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;

namespace ActivityExplorer.Web.Components.Recap;

// The browser receives a single indexed table. Evidence links resolve against
// this exact snapshot, including the limited records shared by adjacent years.
public sealed class RecapView
{
    internal RecapView(RecapArchive archive)
    {
        Archive = archive;
        Presentation = RecapEditionPlanner.Build(archive);
        var links = archive.Connections;
        Evidence = [.. archive.Activities, .. new[] { archive.PriorDistance, archive.PriorAscent,
            links.PreviousWalk, links.NextWalk }.OfType<RecapActivity>(), .. links.NextRuns, .. archive.EarlierRideRecords];
        var index = Evidence.Select((r, i) => (r.Id, i)).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.i);
        int? Reference(RecapActivity? r) => r == null ? null : index[r.Id];
        var measured = archive.Activities.Where(a => a.HasMeasurements).ToArray();
        var byDay = measured.GroupBy(a => a.Start.DayOfYear).Select(g => g.Count()).ToArray();
        static string? Renderer(RecapStop stop) => RecapPlanner.IsCyclingStory(stop) ? "cycling" :
            RecapPlanner.IsMixedStory(stop) ? "multisport" : null;
        object Facts(RecapStop stop)
        {
            var anchor = stop.AnchorIndex ?? stop.Indexes.LastOrDefault();
            var items = stop.Indexes.Select(i => archive.Activities[i]).ToArray();
            return stop.Kind switch
            {
                "milestone" => new { Distance = archive.Activities.Take(anchor + 1).Sum(a => a.Metres) },
                "repeat" or "breakaway" => new { Km = Math.Round(items[0].Metres / 1000, MidpointRounding.AwayFromZero) },
                "season" => new { Share = items.Sum(a => a.Metres) / Plan.All.Metres },
                "stack" => new { Ties = byDay.Count(n => n == items.Length) },
                "hidden" => new
                {
                    Ties = byDay.Count(n => n == items.Length),
                    Before = archive.Activities.Take(anchor).Where(a => a.Sport == SportKind.Running && a.HasMeasurements).Sum(a => a.Metres)
                },
                "rivals" => new
                {
                    FarIndex = stop.Indexes.MaxBy(i => archive.Activities[i].Metres),
                    LongIndex = stop.Indexes.MaxBy(i => archive.Activities[i].Seconds)
                },
                "calendarDuel" => new
                {
                    CountMonth = Enumerable.Range(0, 12).MaxBy(i => Plan.Months[i].Count),
                    DistanceMonth = Enumerable.Range(0, 12).MaxBy(i => Plan.Months[i].Metres)
                },
                _ => new { }
            };
        }
        Payload = new
        {
            archive.Year,
            CurrentYear = archive.Today.Year,
            archive.OwnerId,
            archive.Fingerprint,
            Presentation.Theme.Title,
            Ed = new { Presentation.Theme.Key, Presentation.Theme.Palette, Presentation.Chapters },
            Rows = Evidence.Select((a, i) => new
            {
                Index = i,
                a.Start,
                a.Sport,
                a.Metres,
                a.Seconds,
                a.Up,
                a.IsIndoor,
                a.HasMeasurements,
                RunBand = a.Sport == SportKind.Running ? RecapPlanner.RunBand(a) : (double?)null
            }),
            PriorDistance = Reference(archive.PriorDistance),
            PriorAscent = Reference(archive.PriorAscent),
            Connections = new { PreviousWalk = Reference(links.PreviousWalk), NextWalk = Reference(links.NextWalk), NextRuns = links.NextRuns.Select(Reference) },
            EarlierRideRecords = archive.EarlierRideRecords.Select(Reference),
            Plan.All,
            Plan.Months,
            Plan.Sports,
            Plan.Bands,
            Plan.HighlightBands,
            Stops = Presentation.Scenes.Select(s => new
            {
                s.Stop,
                s.Chapter,
                s.Treatment,
                s.Reveal,
                s.Podium,
                Renderer = Renderer(s.Stop),
                Facts = Facts(s.Stop),
                Label = Name(s.Stop.Kind)
            }),
            Bonus = Plan.Bonus.Select(stop => new { Stop = stop, Renderer = Renderer(stop), Facts = Facts(stop) })
        };
    }

    public RecapArchive Archive { get; }
    public RecapPlan Plan => Archive.Plan!;
    public RecapPresentation Presentation { get; }
    public RecapActivity[] Evidence { get; }
    public object Payload { get; }

    internal string Name(string kind) => kind switch
    {
        "first" => "The first outing",
        "latest" => Archive.Year == Archive.Today.Year ? "Latest outing" : "The closing outing",
        "startPair" => "The next day",
        "gap" => "The return",
        "pairs" => "An opening pattern",
        "finish" => "The last six days",
        "far" => "Longest distance",
        "duo" => "The two longest outings",
        "century" => "A hundred kilometres",
        "duration" => "Most moving time",
        "ridge" => "A year of climbing",
        "climb" => "Most ascent",
        "week" => "Seven days",
        "streak" => "Active streak",
        "busy" => "Most active month",
        "season" => "Two months together",
        "stack" => "A busy day",
        "weekday" => "A favourite day",
        "balance" => "An even split",
        "debut" => "A new sport",
        "split" => "Two distances",
        "change" => "Distance shift",
        "routine" => "On the clock",
        "weekend" => "Weekend routine",
        "contrast" => "Two routines",
        "repeat" => "On repeat",
        "daylight" => "Daylight",
        "milestone" => "Distance milestone",
        "twins" => "Almost identical rides",
        "precise" => "Like clockwork",
        "trace" => "Familiar roads",
        "switching" => "Indoors and out",
        "terrain" => "Changing terrain",
        "cluster" => "A favourite distance",
        "habit" => "A new running distance",
        "thread" => "Inside the streak",
        "lead" => "When walking took the lead",
        "orbit" => "Four sports in under a day",
        "pairsOnFoot" => "Walk, then row",
        "strokes" => "The first few strokes",
        "hidden" => "A milestone inside a day",
        "midnight" => "Two New Year walks",
        "farewell" => "The last walk",
        "triple" => "Three measures",
        "rivals" => "Time or distance?",
        "journal" => "Equal active days",
        "diary" => "Training journal",
        "summer" => "On the open road",
        "room" => "Inside the training room",
        "breakaway" => "A break in the rhythm",
        "history" => "A longer road",
        "lanes" => "Side by side",
        "calendarDuel" => "Two calendars",
        _ => kind
    };

    internal string Label(RecapStop stop, string? treatment = null) => treatment switch
    {
        "clue" => "The route clue",
        "countdown" => "The final three",
        _ when stop.GridHour.HasValue => "Daylight · Week view",
        _ when stop.Kind == "trace" && stop.Route?.Shown.Length != 2 => "One long line",
        _ => Name(stop.Kind)
    };

    internal static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");
    internal static string Number(double n, int digits = 0) =>
        Math.Round(n, digits, MidpointRounding.AwayFromZero).ToString("N" + digits, English);
    internal static string Metres(double n) => n is > 0 and < 1 ? "under 1 m" : Number(n) + " m";
    internal static string Distance(double n) => n < 1000 ? Metres(n) : Number(n / 1000, 1) + " km";
    internal static string Duration(double seconds)
    {
        if (seconds is > 0 and < 1) return "under 1 s";
        var s = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
        return s >= 3600 ? $"{s / 3600}h {s / 60 % 60}m" : $"{s / 60}m {s % 60}s";
    }

    internal static string Share(double value, double total)
    {
        if (total == 0) return "—";
        if (value == 0) return "0%";
        if (value == total) return "100%";
        var pct = value / total * 100;
        return pct switch { < .1 => "<0.1%", > 99.9 => ">99.9%", _ => Number(pct, 1) + "%" };
    }

    internal static string Count(int n, string unit) =>
        $"{n} {(n == 1 ? unit : unit == "activity" ? "activities" : unit + "s")}";
    internal static string Date(RecapActivity a) => a.Start.ToString("d MMM", English);
}
