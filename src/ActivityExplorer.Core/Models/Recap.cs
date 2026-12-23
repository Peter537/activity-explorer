using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public sealed record RecapArchive(
    Guid OwnerId, string TimeZoneId, DateOnly Today, int[] Years, int Year,
    long Revision, RecapActivity[] Activities, RecapPlan? Plan, string? Fingerprint, bool Reused)
{
    public RecapCover[] Covers { get; init; } = [];
    public RecapEdition[] EarlierEditions { get; init; } = [];
    public RecapActivity? PriorDistance { get; init; }
    public RecapActivity? PriorAscent { get; init; }
    public RecapActivity[] EarlierRideRecords { get; init; } = [];
    public RecapConnections Connections { get; init; } = new(null, null, []);
    public bool CurrentYearOpen => IsOpen(Today.Year, Today);
    public bool UpdateAvailable { get; init; }
    // Older layouts affect how we present an unchanged plan, without invalidating the plan on disk.
    public bool SamePresentationAs(RecapArchive other) =>
        // A concurrent import may have interrupted a route read even with unchanged inputs.
        !UpdateAvailable && !other.UpdateAvailable && Fingerprint == other.Fingerprint && EarlierEditions.Length == other.EarlierEditions.Length &&
        EarlierEditions.Zip(other.EarlierEditions).All(pair =>
            pair.First.Year == pair.Second.Year && pair.First.Motif == pair.Second.Motif &&
            pair.First.CyclingRecord == pair.Second.CyclingRecord && pair.First.Kinds.SequenceEqual(pair.Second.Kinds));

    public static bool IsOpen(int year, DateOnly today) =>
        year < today.Year || year == today.Year && today.Month == 12 && today.Day >= 15;
}

// Start carries both the absolute instant and the reporting timezone's offset at that instant.
public sealed record RecapActivity(Guid Id, DateTimeOffset Start, SportKind Sport, double Metres, double Seconds, double Up)
{
    public bool IsIndoor { get; init; }
    public bool HasGps { get; init; }
    public bool HasMeasurements => Metres > 0 || Seconds > 0 || Up > 0;
}
public sealed record RecapTotals(int Count, int Days, double Metres, double Seconds, double Up);
public sealed record RecapBand(int From, int To, int[] HourCounts, SportKind? Leader, int LeadCount);

// Carry only the facts that later years can use. Ties keep the earliest activity.
public sealed record RecapHistory(RecapActivity? Longest = null, RecapActivity? Highest = null,
    SportKind[]? Sports = null, bool Century = false)
{
    public RecapActivity[] RideRecords { get; init; } = [];
    public Dictionary<string, int> TopicCounts { get; init; } = new();

    public RecapHistory Including(RecapActivity[] activities, RecapPlan? plan = null)
    {
        var measured = activities.Where(a => a.HasMeasurements).ToArray();
        if (measured.Length == 0) return this;
        var far = measured.MaxBy(a => a.Metres)!;
        var high = measured.MaxBy(a => a.Up)!;
        var records = RideRecords;
        var ride = measured.Where(a => a.Sport == SportKind.Cycling && a.Metres > 0).MaxBy(a => a.Metres);
        if (ride != null && (records.Length == 0 || ride.Metres > records[^1].Metres)) records = [.. records, ride];
        var counts = new Dictionary<string, int>(TopicCounts);
        if (plan != null)
            foreach (var topic in plan.Stops.Select(s => RecapPlanner.Topic(s.Kind)).OfType<string>().Distinct())
                counts[topic] = counts.GetValueOrDefault(topic) + 1;
        return new(Longest == null || far.Metres > Longest.Metres ? far : Longest,
            Highest == null || high.Up > Highest.Up ? high : Highest,
            (Sports ?? []).Union(measured.Select(a => a.Sport)).Order().ToArray(),
            Century || measured.Any(a => a.Sport == SportKind.Cycling && a.Metres >= 100000))
        { RideRecords = records, TopicCounts = counts };
    }
}

public sealed record RecapCover(int Year, string Motif, int Month, int Hour);
public sealed record RecapEdition(int Year, string Motif, string[] Kinds, bool CyclingRecord);

// Indexes refer to the fingerprinted, UTC/ID-ordered activities. The cache never needs a
// second copy of the user's activity list, titles, raw tracks or device data.
public sealed record RecapStop(string Kind, int[] Indexes, int? FeaturedHour = null, int? Minute = null,
    double? LeftMedian = null, double? RightMedian = null, int? SeasonStartMonth = null, double? SplitAtMetres = null,
    bool ArchiveFirst = false, bool HasRecord = false, int? Offset = null, int? Milestone = null,
    bool WholeStreak = false)
{
    public int? GroupBoundary { get; init; }
    public int? DistanceKm { get; init; }
    public int? GridHour { get; init; }
    public int? AnchorIndex { get; init; }
    public RecapRoute? Route { get; init; }
}

// Paths are interleaved integer x/y display coordinates, in one shared local frame.
public sealed record RecapRoute(int GpsCount, int[] Indexes, int[] Shown, int[][] Paths);
public sealed record RecapPredecessor(int Year, string[] Kinds, string[] Layouts)
{
    public string[]? PublishedKinds { get; init; }
}
public sealed record RecapChoice(string Kind, int Base, int EarlierYears, int Penalty, int Overlap)
{
    public int Score => Base - Penalty - Overlap;
}

// Only evidence from adjacent, already-open years. Never included in the annual totals or saved plan.
public sealed record RecapConnections(RecapActivity? PreviousWalk, RecapActivity? NextWalk, RecapActivity[] NextRuns);

public sealed record RecapPlan(
    RecapTotals All, RecapTotals[] Months, RecapTotals[] Sports, RecapBand[] Bands,
    int Doubles, int Multi, RecapStop[] Stops, RecapBand[]? HighlightBands, RecapCover Cover,
    int CandidateCount, string[] Alternatives)
{
    public RecapStop[] Bonus { get; init; } = [];
    public RecapChoice[][] Choices { get; init; } = [];
    public RecapPredecessor? Shortlist { get; init; }
    public int? PreviousYear { get; init; }
    public string[] Replaced { get; init; } = [];
    public string[] Introduced { get; init; } = [];
}
