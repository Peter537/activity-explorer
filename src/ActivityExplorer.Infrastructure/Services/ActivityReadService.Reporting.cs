using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace ActivityExplorer.Infrastructure.Services;

public sealed partial class ActivityReadService
{
    private sealed record ReportingActivityRow(
        Guid Id, Guid OwnerId, string Title, SportKind Sport, DateTimeOffset StartTime,
        double DistanceMeters, double MovingSeconds, double ElevationMeters,
        double? AveragePowerWatts, string? Device, string? Gear, bool HasGps, bool HasPower);

    private sealed record LocalReportingActivity(ReportingActivityRow Activity, DateOnly Date);

    public Task<DashboardSummary> GetDashboardAsync(DashboardQuery query, CancellationToken cancellationToken = default) =>
        ReadDashboardAsync(query, null, cancellationToken);

    public Task<DashboardSummary> GetBoundedDashboardAsync(DashboardQuery query, int maximumBuckets, CancellationToken cancellationToken = default) =>
        ReadDashboardAsync(query, maximumBuckets, cancellationToken);

    private async Task<DashboardSummary> ReadDashboardAsync(DashboardQuery query, int? maximumBuckets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!Enum.IsDefined(query.Comparison)) throw new ArgumentException("Choose a valid comparison period.");
        if (!Enum.IsDefined(query.Granularity)) throw new ArgumentException("Choose a valid trend interval.");
        var selection = query.Period ?? new ReportingDateSelection(ReportingPreset.YearToDate);
        var asOf = query.AsOfUtc ?? (timeProvider ?? TimeProvider.System).GetUtcNow();
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await ReadSnapshot.BeginAsync(db, cancellationToken);
        var criteria = await ActivityCriteriaQuery.ResolveAsync(db, query.OwnerId,
            query.Criteria ?? new(Sport: query.Sport), cancellationToken);
        var periods = await ReportingDateQuery.ResolveAsync(db, query.OwnerId, selection, asOf, cancellationToken);
        var source = ReportingSource(db, query.OwnerId, criteria);
        if (maximumBuckets.HasValue)
        {
            if (maximumBuckets.Value < 1) throw new ArgumentException("Choose a positive bucket limit.");
            foreach (var period in periods)
            {
                var scoped = ReportingDateQuery.Apply(source, [period]);
                var first = period.From;
                var last = period.To;
                var zone = ReportingTimeZone.Resolve(period.TimeZoneId);
                if (!first.HasValue)
                {
                    var instant = await scoped.OrderBy(activity => activity.StartTimeUtc).Select(activity => (DateTimeOffset?)activity.StartTimeUtc).FirstOrDefaultAsync(cancellationToken);
                    if (instant.HasValue) first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant.Value, zone).DateTime);
                }
                if (!last.HasValue)
                {
                    var instant = await scoped.OrderByDescending(activity => activity.StartTimeUtc).Select(activity => (DateTimeOffset?)activity.StartTimeUtc).FirstOrDefaultAsync(cancellationToken);
                    if (instant.HasValue) last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant.Value, zone).DateTime);
                }
                if (first.HasValue && last.HasValue)
                {
                    var start = ReportingProgress.BucketStart(first.Value, query.Granularity);
                    var end = ReportingProgress.BucketStart(last.Value, query.Granularity);
                    var count = query.Granularity == TrendGranularity.Weekly ? (end.DayNumber - start.DayNumber) / 7 + 1
                        : (end.Year - start.Year) * 12 + end.Month - start.Month + 1;
                    if (count > maximumBuckets.Value) throw new ArgumentException("This period exceeds the trend bucket limit. Narrow the dates or use monthly grouping. Use search_activities for complete all-time totals.");
                }
            }
        }
        var selected = await ReadReportingActivitiesAsync(source, periods, cancellationToken);
        var comparisonPeriods = new List<ResolvedOwnerPeriod>();
        string? comparisonUnavailable = null;
        if (selection.Preset == ReportingPreset.AllTime || selection.Preset == ReportingPreset.Custom &&
            (!selection.From.HasValue || !selection.To.HasValue))
        {
            comparisonUnavailable = "Choose a period with both a start and end date to compare totals.";
        }
        else
        {
            try
            {
                foreach (var period in periods)
                {
                    var dates = ReportingProgress.ComparisonDates(period.From!.Value, period.To!.Value, query.Comparison);
                    comparisonPeriods.Add(ReportingDates.Resolve(new(ReportingPreset.Custom, dates.From, dates.To),
                        period.OwnerId, period.OwnerName, period.TimeZoneId, asOf));
                }
            }
            catch (ArgumentException)
            {
                comparisonPeriods.Clear();
                comparisonUnavailable = "The comparison dates are outside the supported timezone or calendar range.";
            }
        }
        var comparison = comparisonUnavailable is null
            ? Totals(await ReadReportingActivitiesAsync(source, comparisonPeriods, cancellationToken))
            : null;
        var hasAny = await db.Activities.AsNoTracking().AnyAsync(
            activity => !query.OwnerId.HasValue || activity.OwnerId == query.OwnerId, cancellationToken);
        var records = await StatisticsReadService.ReadRecordsAsync(db, query.OwnerId, RecordScope.All, cancellationToken, query.Sport);
        var highlightsPending = await ProjectionVersions.PendingRecords(db)
            .AnyAsync(state => !query.OwnerId.HasValue || state.OwnerId == query.OwnerId, cancellationToken);
        var names = periods.ToDictionary(period => period.OwnerId, period => period.OwnerName);
        var recent = selected.OrderByDescending(item => item.Activity.StartTime).ThenBy(item => item.Activity.Id).Take(8)
            .Select(item => new ActivitySummary(item.Activity.Id, item.Activity.OwnerId, names[item.Activity.OwnerId],
                item.Activity.Title, item.Activity.Sport, item.Activity.StartTime, item.Activity.DistanceMeters,
                item.Activity.MovingSeconds, item.Activity.ElevationMeters, item.Activity.AveragePowerWatts,
                item.Activity.Device, item.Activity.HasGps, item.Activity.HasPower)).ToArray();
        var tracks = new Dictionary<Guid, IReadOnlyList<TrackPoint>>();
        var visuals = query.IncludeVisuals && !maximumBuckets.HasValue;
        if (visuals && recent.Any(item => item.HasGps))
        {
            var ids = recent.Where(item => item.HasGps).Select(item => item.Id).ToArray();
            var shapes = await db.Activities.AsNoTracking().Where(activity => ids.Contains(activity.Id))
                .Select(activity => new { activity.Id, activity.SimplifiedGeometryWkb }).ToArrayAsync(cancellationToken);
            foreach (var shape in shapes)
                tracks[shape.Id] = GeometryCodec.FromWkb(shape.SimplifiedGeometryWkb);
        }
        await transaction.CommitAsync(cancellationToken);
        var trend = Buckets(selected, periods, query.Granularity, cancellationToken, visuals);
        return new(Totals(selected), comparison, comparisonUnavailable, periods, comparisonPeriods,
            trend, Sports(selected), recent,
            records.OrderBy(record => record.Sport).ThenBy(record => RecordCatalog.CategoryOrder(record.Kind))
                .ThenBy(record => RecordCatalog.TargetOrder(record.Sport, record.Kind, record.Key))
                .ThenBy(record => record.Key, StringComparer.Ordinal).ThenBy(record => record.OwnerId).Take(5).ToArray(),
            Names(selected.Select(item => item.Activity.Device)), Names(selected.Select(item => item.Activity.Gear), includeUnassigned: true), hasAny)
        {
            HighlightsPending = highlightsPending,
            RecentTracks = tracks,
            DailyTrend = visuals && trend.Length > 0 && trend[^1].End.DayNumber - trend[0].Start.DayNumber < 366
                ? Days(selected, trend[0].Start, trend[^1].End).Select(day =>
                    new ReportingBucket(day.Date, day.Date, day.Totals) { Sports = day.Sports }).ToArray()
                : []
        };
    }

    public async Task<TrainingCalendarSummary> GetTrainingCalendarAsync(
        TrainingCalendarQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var asOf = query.AsOfUtc ?? (timeProvider ?? TimeProvider.System).GetUtcNow();
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await ReadSnapshot.BeginAsync(db, cancellationToken);
        var criteria = await ActivityCriteriaQuery.ResolveAsync(db, query.OwnerId,
            query.Criteria ?? new(Sport: query.Sport), cancellationToken);
        var owners = await ReportingDateQuery.ResolveAsync(db, query.OwnerId, new(ReportingPreset.AllTime), asOf, cancellationToken);
        var zone = ReportingTimeZone.Resolve(query.OwnerId.HasValue && owners.Count > 0 ? owners[0].TimeZoneId : null);
        var selected = query.Month ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(asOf, zone).DateTime);
        var month = new DateOnly(selected.Year, query.FullYear ? 1 : selected.Month, 1);
        if (query.FullYear && month.Year == 9999) throw new ArgumentException("Choose a year before 9999.");
        if (month == new DateOnly(9999, 12, 1)) throw new ArgumentException("Choose a month before December 9999.");
        var end = month.AddMonths(query.FullYear ? 12 : 1).AddDays(-1);
        var periods = owners.Select(owner => ReportingDates.Resolve(new(ReportingPreset.Custom, month, end),
            owner.OwnerId, owner.OwnerName, owner.TimeZoneId, asOf)).ToArray();
        var scope = query.FullYear ? criteria with { Sport = null } : criteria;
        var rows = await ReadReportingActivitiesAsync(ReportingSource(db, query.OwnerId, scope), periods, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var activities = query.FullYear && criteria.Sport is { } sport ? rows.Where(row => row.Activity.Sport == sport).ToArray() : rows;
        var days = Days(activities, month, end);
        var scaleDays = ReferenceEquals(activities, rows) ? days : Days(rows, month, end);
        // Even an empty profile collection has a complete, navigable month.
        var calendarRange = periods.Length == 0
            ? [new ResolvedOwnerPeriod(Guid.Empty, "", zone.Id, month, end, null, null)]
            : periods;
        return new(month, Totals(activities), periods, days, Buckets(activities, calendarRange, TrendGranularity.Weekly, cancellationToken))
        {
            PeakDailyDistance = scaleDays.Max(day => day.Totals.DistanceMeters),
            PeakDailyMovingTime = scaleDays.Max(day => day.Totals.MovingSeconds)
        };
    }

    private static TrainingCalendarDay[] Days(LocalReportingActivity[] activities, DateOnly start, DateOnly end)
    {
        var groups = activities.ToLookup(activity => activity.Date);
        return Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(offset =>
        {
            var date = start.AddDays(offset);
            var rows = groups[date].ToArray();
            return new TrainingCalendarDay(date, Totals(rows), Sports(rows));
        }).ToArray();
    }

    private static IQueryable<Activity> ReportingSource(ExplorerDbContext db, Guid? owner, ActivityCriteria criteria) =>
        ActivityCriteriaQuery.Apply(db, db.Activities.AsNoTracking().Where(activity => !owner.HasValue || activity.OwnerId == owner), criteria);

    private static async Task<LocalReportingActivity[]> ReadReportingActivitiesAsync(
        IQueryable<Activity> source, IReadOnlyList<ResolvedOwnerPeriod> periods, CancellationToken cancellationToken)
    {
        var rows = await ReportingDateQuery.Apply(source, periods).Select(activity => new ReportingActivityRow(
            activity.Id, activity.OwnerId, activity.Title, activity.Sport, activity.StartTimeUtc,
            activity.DistanceMeters, activity.MovingTimeSeconds, activity.ElevationGainMeters,
            activity.AveragePowerWatts, activity.DeviceName, activity.GearName, activity.HasGps, activity.HasPower))
            .ToArrayAsync(cancellationToken);
        var zones = periods.ToDictionary(period => period.OwnerId, period => ReportingTimeZone.Resolve(period.TimeZoneId));
        var result = new LocalReportingActivity[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[index];
            result[index] = new(row, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.StartTime, zones[row.OwnerId]).DateTime));
        }
        return result;
    }

    private static ReportingTotals Totals(IReadOnlyCollection<LocalReportingActivity> activities) => new(
        activities.Count, activities.Sum(item => item.Activity.DistanceMeters), activities.Sum(item => item.Activity.MovingSeconds),
        activities.Sum(item => item.Activity.ElevationMeters), activities.Select(item => item.Date).Distinct().Count());

    private static SportTotal[] Sports(IEnumerable<LocalReportingActivity> activities) => activities.GroupBy(item => item.Activity.Sport)
        .OrderBy(group => group.Key).Select(group => new SportTotal(group.Key, group.Count(),
            group.Sum(item => item.Activity.DistanceMeters), group.Sum(item => item.Activity.MovingSeconds),
            group.Sum(item => item.Activity.ElevationMeters))).ToArray();

    private static NamedTotal[] Names(IEnumerable<string?> values, bool includeUnassigned = false) => values
        .Select(value => string.IsNullOrWhiteSpace(value) ? null : value.Trim())
        .Where(value => includeUnassigned || value is not null)
        .GroupBy(value => value, StringComparer.OrdinalIgnoreCase)
        .Select(group => new NamedTotal(group.Key is null ? "Unassigned" : group.Order(StringComparer.Ordinal).First()!,
            group.Count(), IsUnassigned: group.Key is null))
        .OrderByDescending(item => item.Count).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
        .ThenBy(item => item.Name, StringComparer.Ordinal).ThenBy(item => item.IsUnassigned).Take(5).ToArray();

    private static ReportingBucket[] Buckets(LocalReportingActivity[] activities, IReadOnlyList<ResolvedOwnerPeriod> periods,
        TrendGranularity granularity, CancellationToken cancellationToken, bool includeSports = false)
    {
        var from = periods.Count > 0 && periods.All(period => period.From.HasValue)
            ? periods.Min(period => period.From) : activities.Select(activity => (DateOnly?)activity.Date).Min();
        var to = periods.Count > 0 && periods.All(period => period.To.HasValue)
            ? periods.Max(period => period.To) : activities.Select(activity => (DateOnly?)activity.Date).Max();
        if (!from.HasValue || !to.HasValue || from > to) return [];
        var groups = activities.ToLookup(activity => ReportingProgress.BucketStart(activity.Date, granularity));
        var result = new List<ReportingBucket>();
        var start = ReportingProgress.BucketStart(from.Value, granularity);
        while (start <= to.Value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = ReportingProgress.BucketEnd(start, granularity);
            var items = groups[start].ToArray();
            result.Add(new(start < from ? from.Value : start, end > to ? to.Value : end, Totals(items))
                { Sports = includeSports ? Sports(items) : [] });
            if (end >= to) break;
            start = end.AddDays(1);
        }
        return result.ToArray();
    }
}
