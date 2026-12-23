using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public sealed record RecapTheme(string Key, string Title, string[] Palette);
public sealed record RecapScene(RecapStop Stop, int Chapter, string Treatment, bool Reveal, int[]? Podium);
public sealed record RecapPresentation(RecapTheme Theme, string Shape, string[] Chapters, RecapScene[] Scenes);

// Keep the saved factual plan independent of layout. Only earlier published
// editions affect the visual rotation, never the order in which the user visits.
public static class RecapEditionPlanner
{
    private sealed record Recipe(string Title, string Colors, string Order, string Labels, string Shape);
    private sealed record Chapter(string Label, List<RecapStop> Stops);
    private static readonly Dictionary<string, Recipe> Recipes = new(StringComparer.Ordinal)
    {
        ["beginning"] = new("The|beginning.", "0c3240 40867e fbb170 ffd784",
            "startPair / triple duration / daylight journal diary busy precise terrain", "First pages|One standout ride|Finding a pattern", "A chronology"),
        ["rhythm"] = new("A familiar|rhythm.", "361d37 ad5259 ff9959 ffdb93",
            "rivals duration week far / daylight milestone / diary season trace", "Two contenders|The routine|Familiar roads", "A head-to-head"),
        ["echo"] = new("Almost|identical.", "142142 5c589b dcb2da dfd1ff",
            "twins stack / season daylight / cluster trace week", "The question|Following the pair|Familiar roads", "A mystery"),
        ["worlds"] = new("Two|worlds.", "0c2836 097274 f5ad68 8cf3df",
            "far summer trace / switching daylight / room milestone finish", "Outdoors|Crossing over|Indoors", "A transformation"),
        ["heights"] = new("Into the|heights.", "0d2945 3c6996 95d9ed b9f4ff",
            "week busy weekend / daylight century duration / switching ridge", "Base camp|Further afield|The summit", "A countdown"),
        ["repeat"] = new("The art of|repetition.", "182e33 698762 e7bc75 ffe397",
            "gap climb / daylight breakaway duo / history milestone repeat", "The return|The exception|On repeat", "A pattern interrupted"),
        ["stride"] = new("Finding your|stride.", "0c3231 16735d f4a05f ffc185",
            "pairs split / debut daylight thread habit / lanes week ridge farewell", "On wheels|A second track|Side by side", "Parallel stories"),
        ["weave"] = new("Four sports,|one turn.", "171d3d 4b4c91 e29794 ffd8a3",
            "midnight balance / strokes calendarDuel duo orbit / hidden daylight lead pairsOnFoot", "The new year|A fourth sport|Four threads", "Parallel stories"),
    };

    private static string Key(string motif) => motif switch
    {
        "startPair" => "beginning",
        "matrix" => "rhythm",
        "twins" => "echo",
        "switching" => "worlds",
        "ridge" => "heights",
        "repeat" => "repeat",
        "habit" => "stride",
        "orbit" => "weave",
        _ => "open"
    };

    private static string Title(string motif) => motif switch
    {
        "contrast" => "More ways|to move.",
        "debut" => "A change|of pace.",
        "finish" => "One last|push.",
        "duo" => "Closer than|you think.",
        "far" => "A longer|road.",
        "gap" => "Back on|the trail.",
        "streak" => "Day after|day.",
        "trail" => "Along|the trail.",
        _ => "Along|the trail."
    };

    private static readonly string[] OpenPalettes = ["rhythm", "heights", "beginning", "repeat"];
    private static readonly string[] RevealOrder = ["startPair", "twins", "calendarDuel", "breakaway", "hidden", "gap", "lead"];
    private static readonly string[] Weeks = ["bars", "calendar", "ridgeWeek", "accumulated"];
    private static readonly string[] Lights = ["sunset", "dial", "skyline"];

    public static RecapTheme Cover(RecapCover cover)
    {
        ArgumentNullException.ThrowIfNull(cover);
        var key = Key(cover.Motif);
        var recipe = Recipes[key == "open" ? OpenPalettes[(cover.Year + cover.Month) % 4] : key];
        return new(key, key == "open" ? Title(cover.Motif) : recipe.Title, recipe.Colors.Split(' ').Select(c => "#" + c).ToArray());
    }

    public static RecapPresentation Build(RecapArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        var plan = archive.Plan ?? throw new ArgumentException("Select a year with activities.", nameof(archive));
        var theme = Cover(plan.Cover);
        var key = theme.Key;
        var parts = Chapters(key, plan.Stops, archive.Activities);
        var order = parts.SelectMany((p, index) => p.Stops.Select(s => (Stop: s, Chapter: index))).ToList();
        var light = order.FindIndex(p => p.Stop.Kind == "daylight");
        if (order.Count >= 3 && (light == 0 || light == order.Count - 1))
        {
            var stop = order[light].Stop;
            order.RemoveAt(light);
            var mid = order.Count / 2;
            order.Insert(mid, (stop, order[mid].Chapter));
        }
        var used = order.Select(p => p.Chapter).Distinct().ToList();
        var reveals = RevealOrder.Where(k => plan.Stops.Any(s => s.Kind == k)).Take(2).ToHashSet();
        var scenes = new List<RecapScene>();
        var rides = archive.Activities.Count(a => a.HasMeasurements && a.Sport == SportKind.Cycling);
        var mixed = archive.Activities.Where(a => a.HasMeasurements).DistinctBy(a => a.Sport).Skip(1).Any();
        var twins = plan.Stops.FirstOrDefault(s => s.Kind == "twins");
        foreach (var (stop, chapter) in order)
        {
            var rows = stop.Indexes.Select(i => archive.Activities[i]).ToArray();
            var kind = stop.Kind;
            var pair = twins != null && twins.Indexes.All(stop.Indexes.Contains);
            var cycling = rows.All(a => a.Sport == SportKind.Cycling);
            var rotating = kind is "week" or "duration" or "milestone" or "trace" ||
                kind == "far" && stop.HasRecord && cycling && archive.PriorDistance?.Sport == SportKind.Cycling;
            var treatment = rotating ? Rotate(key, kind, archive, scenes.LastOrDefault()?.Treatment) : kind switch
            {
                "daylight" when stop.GridHour.HasValue => "grid",
                "daylight" when key == "worlds" => "compare",
                "daylight" when key == "weave" => "rings",
                "daylight" when stop.SeasonStartMonth.HasValue => "seasons",
                "daylight" when mixed => "lines",
                "daylight" => key switch
                {
                    "echo" => "dial",
                    "beginning" => "sunset",
                    "repeat" => "skyline",
                    _ => Lights[archive.Year % 3]
                },
                "cluster" when pair && rides <= 60 => "echoes",
                "switching" when key == "heights" && Runs(rows) > 2 => "seasonsOfRiding",
                "ridge" when rows.Length <= 4 && cycling => "portraits",
                "duo" when key == "weave" && !stop.HasRecord && cycling &&
                    Math.Abs(rows[1].Start.DayOfYear - rows[0].Start.DayOfYear) != 7 => "twinLanes",
                "duo" => "match",
                "far" => "vista",
                "startPair" => "origin",
                "twins" => "mirror",
                "lead" => "ranking",
                "stack" => "tickets",
                "season" or "debut" or "strokes" or "thread" => "wide",
                "pairs" or "habit" or "balance" => "reverse",
                _ => kind
            };
            if (kind == "trace" && stop.Route?.Shown.Length == 2 && twins != null && twins.Indexes.All(stop.Route.Shown.Contains))
                treatment = "clue";
            int[]? podium = null;
            if (kind == "ridge" && rows.Length >= 6 && cycling)
            {
                var high = stop.Indexes.OrderByDescending(i => archive.Activities[i].Up).Take(4).ToArray();
                if (high.Select(i => Math.Round(archive.Activities[i].Up, MidpointRounding.AwayFromZero)).Distinct().Count() == 4)
                {
                    podium = [high[2], high[1], high[0]];
                    treatment = "countdown";
                }
            }
            scenes.Add(new(stop, used.IndexOf(chapter), treatment, reveals.Contains(kind), podium));
        }
        return new(theme, Recipes.GetValueOrDefault(key)?.Shape ?? "Along the trail",
            used.Select(i => parts[i].Label).ToArray(), [.. scenes]);
    }

    private static int Runs(RecapActivity[] rides) =>
        1 + rides.Zip(rides.Skip(1)).Count(pair => pair.First.IsIndoor != pair.Second.IsIndoor);

    private static List<Chapter> Chapters(string key, RecapStop[] stops, RecapActivity[] all)
    {
        RecapStop? Find(string k) => Array.Find(stops, s => s.Kind == k);
        var dated = stops.Count(s => s.Kind != "daylight");
        var recipe = Recipes.GetValueOrDefault(key);
        var slots = recipe?.Order.Split(" / ").Select(group => group.Split(' ')).ToArray() ?? [];
        var known = slots.SelectMany(slot => slot).ToHashSet();
        if (recipe == null || dated < 3 || 2 * stops.Count(s => s.Kind != "daylight" && known.Contains(s.Kind)) < dated)
        {
            var split = Array.FindIndex(stops, s => s.Kind == "daylight");
            return split > 1 && stops.Length >= 5
                ? [new("Along the trail", [.. stops[..split]]), new("Looking closer", [.. stops[split..]])]
                : [new("Along the trail", [.. stops])];
        }
        var labels = recipe.Labels.Split('|');
        var groups = slots.Select(group => group.Select(Find).OfType<RecapStop>().ToList()).ToArray();
        foreach (var stop in stops.Where(s => !known.Contains(s.Kind)))
        {
            if (stop.Kind is "midnight" or "first" or "startPair" or "pairs") groups[0].Insert(0, stop);
            else if (stop.Kind is "farewell" or "finish" or "latest") groups[^1].Add(stop);
            else groups[1].Add(stop);
        }
        var familiar = Find("trace")?.Route?.Shown.Length == 2;
        switch (key)
        {
            case "beginning" when Find("triple") == null:
                labels[1] = "Gathering pace";
                break;
            case "rhythm":
                if (Find("rivals") == null) labels[0] = "Going the distance";
                if (!familiar) labels[2] = "Familiar patterns";
                break;
            case "weave":
                var first = Find("strokes")?.Indexes[0] ?? 0;
                if (all.Take(first).Where(a => a.HasMeasurements).DistinctBy(a => a.Sport).Count() != 3)
                    labels[1] = "Four tempos";
                break;
            case "worlds":
                var rides = Find("switching")!.Indexes.Select(i => all[i]).ToArray();
                var direct = Runs(rides) == 2;
                if (!direct) labels[1] = "Changing places";
                foreach (var index in new[] { 0, 2 })
                {
                    var indoor = (index == 0 ? rides[0] : rides[^1]).IsIndoor;
                    var matches = groups[index].Where(s => s.Kind != "room").SelectMany(s => s.Indexes)
                        .All(i => all[i].Sport == SportKind.Cycling && all[i].IsIndoor == indoor);
                    labels[index] = direct && matches ? indoor ? "Inside" : "Open roads" :
                        index == 0 ? "On the move" : "Further along";
                }
                break;
            case "stride":
                var running = Find("debut") is { } debut && all[debut.Indexes[^1]].Sport == SportKind.Running;
                if (!running || groups[0].SelectMany(s => s.Indexes).Any(i => all[i].Sport != SportKind.Cycling))
                    labels[0] = "Building momentum";
                if (!running) labels[1] = "A new rhythm";
                break;
            case "repeat":
                if (Find("gap") == null) labels[0] = "In motion";
                if (Find("breakaway") == null) labels[1] = Find("duo") != null ? "Twice over" : "Taking shape";
                break;
            case "echo":
                if (!familiar) labels[2] = "The pattern";
                if (Find("cluster") == null) labels[1] = "Beyond the pair";
                break;
        }
        return groups.Select((g, i) => new Chapter(labels[i], g)).Where(p => p.Stops.Count > 0).ToList();
    }

    private static string Rotate(string key, string kind, RecapArchive archive, string? prior)
    {
        var history = new List<string>();
        string Pick(string theme, int year, string? avoid)
        {
            var first = theme switch
            {
                "rhythm" => "bars",
                "echo" => "calendar",
                "heights" => "ridgeWeek",
                "stride" => "accumulated",
                _ => Weeks[year % 4]
            };
            string[] options = kind switch
            {
                "week" => [first, .. Weeks.Where(t => t != first)],
                "duration" when theme == "beginning" => ["fareCard", "type", "summit"],
                "duration" when theme == "heights" => ["summit", "fareCard", "type"],
                "duration" => ["type", "fareCard", "summit"],
                "milestone" when theme == "repeat" => ["odometer", "ruler", "beacon"],
                "milestone" when theme == "worlds" => ["ruler", "beacon", "odometer"],
                "milestone" => ["beacon", "ruler", "odometer"],
                "trace" when theme == "worlds" => ["mapSpread", "trace"],
                "trace" => ["trace", "mapSpread"],
                _ when theme == "worlds" => ["versus", "match"],
                _ => ["match", "versus"]
            };
            return options.Where(o => o != avoid).MinBy(o => history.LastIndexOf(o))!;
        }
        foreach (var past in archive.EarlierEditions)
            if (past.Kinds.Contains(kind) && (kind != "far" || past.CyclingRecord))
                history.Add(Pick(Key(past.Motif), past.Year, null));
        return Pick(key, archive.Year, prior);
    }
}
