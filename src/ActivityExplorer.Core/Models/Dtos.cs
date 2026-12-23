using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public sealed record ImportRequest(Guid OwnerId, string StagedPath, string DisplayName, SourceKind SourceKind);
public sealed record ImportProgress(Guid ImportId, ImportStatus Status, int FilesDiscovered, int Created, int Updated, int Skipped, string? Message);
public sealed record ImporterDiagnostics(int Unsupported, int Warnings, string? Summary);
public sealed record ImportReport(Guid ImportId, ImportStatus Status, int Created, int Updated, int Duplicates, int Unsupported, int Warnings, string? Summary);

public sealed record ActivityFilter(
    Guid? OwnerId = null, SportKind? Sport = null, DateOnly? From = null, DateOnly? To = null,
    string? Search = null, bool? HasPower = null, string? Device = null,
    int Page = 1, int PageSize = 25, string Sort = "start-desc",
    ReportingPreset? Period = null, DateTimeOffset? AsOfUtc = null,
    IReadOnlyList<ResolvedOwnerPeriod>? ResolvedPeriods = null,
    IReadOnlyList<Guid>? TagIds = null, ActivityCriteria? Criteria = null, Guid? ImportBatchId = null)
{
    public ActivityCriteria GetCriteria() => Criteria ?? new(Sport, Search, HasPower, Device, TagIds);
}

public sealed record ActivityTotals(int ActivityCount, double DistanceMeters, double MovingSeconds, double ElevationMeters);
public sealed record ActivityFilterOptions(IReadOnlyList<string> Devices, IReadOnlyList<string> Gear);

public sealed record ActivitySearchResult(
    IReadOnlyList<ActivitySummary> Items, int Total, int Page, int PageSize,
    ActivityTotals Totals, ActivityFilter EffectiveFilter)
{
    public int TotalPages => Total == 0 ? 1 : (int)Math.Ceiling(Total / (double)PageSize);
}

public sealed record ActivityMutationTarget(Guid Id, Guid OwnerId, long MutationVersion)
{
    public static ActivityMutationTarget FromSummary(ActivitySummary activity) =>
        new(activity.Id, activity.OwnerId, activity.MutationVersion);
}

public sealed class ActivityDeletionReview(IEnumerable<ActivityMutationTarget> members)
{
    public IReadOnlyList<ActivityMutationTarget> Members { get; } = Array.AsReadOnly(members.ToArray());
}

public sealed record ActivityDeletionResult(
    int DeletedCount, bool FileCleanupPending, bool StatisticsRefreshPending);
public sealed record ProfileDeletionResult(Guid OwnerId, bool FileCleanupPending);
public sealed record ActivityUpdateResult(
    Guid ActivityId, Guid OwnerId, bool FileCleanupPending, bool StatisticsRefreshPending, bool SegmentRefreshPending);
public sealed record RouteImportResult(Guid RouteId, bool FileCleanupPending);

public sealed record ActivitySummary(
    Guid Id, Guid OwnerId, string OwnerName, string Title, SportKind Sport, DateTimeOffset StartTime,
    double DistanceMeters, double MovingSeconds, double ElevationMeters, double? AveragePowerWatts,
    string? DeviceName, bool HasGps, bool HasPower)
{
    public IReadOnlyList<TagSummary> Tags { get; init; } = [];
    public long MutationVersion { get; init; }
}

public sealed record ActivityPreviewData(
    Guid OwnerId, string? GearName, double? AverageSpeed, double? AverageHeartRate, IReadOnlyList<TrackPoint> Points);

public sealed record ActivityDetail(
    ActivitySummary Summary, string? Description, string? GearName, double ElapsedSeconds, double? Calories,
    double? AverageSpeed, double? MaxSpeed, double? AverageHeartRate, double? MaxHeartRate,
    double? AverageCadence, double? MaxPower, double? Kilojoules,
    IReadOnlyList<TrackPoint> Points, IReadOnlyList<LapCandidate> Laps,
    IReadOnlyList<SourceFileSummary> Sources, IReadOnlyList<SegmentEffortSummary> SegmentEfforts,
    ActivityRichSummary Rich, IReadOnlyList<ActivityMetricSummary> Metrics, string? StreamFingerprint = null,
    double? NormalizedPower = null)
{
    public bool SegmentEffortsPending { get; init; }
}

public sealed record ActivityRichSummary(
    double? TimerSeconds, MovingTimeSource MovingTimeSource,
    double? ElevationLoss, double? MinElevation, double? MaxElevation,
    double? RestingCalories, double? ActiveCalories,
    double? MaxCadence, double? PedalRevolutions,
    double? AverageTemperature, double? MinTemperature, double? MaxTemperature,
    double? AverageRespiration, double? MinRespiration, double? MaxRespiration,
    double? AerobicTrainingEffect, double? AnaerobicTrainingEffect, double? TrainingLoad);

public sealed record ActivityMetricSummary(
    Guid Id, string Key, string Label, double? NumericValue, string? TextValue,
    string? Unit, ActivityMetricOrigin Origin, DateTimeOffset UpdatedAt);
public sealed record ActivityMetricRequest(string Key, string Label, double? NumericValue, string? TextValue, string? Unit);
public sealed record SourceFileSummary(
    Guid Id, string Name, SourceKind SourceKind, long Length, DateTimeOffset ImportedAt,
    SourceProvider Provider, AcquisitionMethod AcquisitionMethod, string? ExternalActivityId, int ParserVersion);
public sealed record SegmentEffortSummary(
    Guid Id, Guid ActivityId, Guid SegmentId, string SegmentName, double ElapsedSeconds, int Rank, DateTimeOffset StartTime, int StartPointIndex, int EndPointIndex,
    double MovingSeconds, double? AverageSpeed, double? MaxSpeed,
    double? AverageHeartRate, double? MaxHeartRate, double? AverageCadence, double? MaxCadence,
    double? AveragePower, double? MaxPower, double? AverageTemperature, double? AverageRespiration,
    double? RecordedDistance, double? ElevationGain, double? ElevationLoss, double? AverageGrade,
    double CoveragePercent, bool MetricsCurrent);
public sealed record UpdateActivityRequest(string Title, string? Description, string? GearName, Guid OwnerId);

public sealed record SportTotal(SportKind Sport, int Count, double DistanceMeters, double MovingSeconds, double ElevationMeters);
public sealed record NamedTotal(string Name, int Count, bool IsUnassigned = false);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => Total == 0 ? 1 : (int)Math.Ceiling(Total / (double)PageSize);
}

public sealed record MapQuery(
    Guid? OwnerId = null, SportKind? Sport = null, DateOnly? From = null, DateOnly? To = null,
    double? West = null, double? South = null, double? East = null, double? North = null, int Zoom = 8,
    ReportingPreset? Period = null, DateTimeOffset? AsOfUtc = null, ActivityCriteria? Criteria = null);

public sealed record MapLayerCoverage(int ReturnedCount, int MatchingCount, int Limit)
{
    public bool Truncated => ReturnedCount < MatchingCount;
}

public sealed record MapLineLayerStatus(string Layer, bool Loading, bool Failed, int ReturnedCount,
    int MatchingCount, int Limit, bool Truncated);

public sealed record MapFeatureCollection(string Type, IReadOnlyList<MapFeature> Features, MapLayerCoverage? Coverage = null)
{
    public static MapFeatureCollection Empty { get; } = new("FeatureCollection", []);
}

public sealed record MapFeature(string Type, MapGeometry Geometry, IReadOnlyDictionary<string, object?> Properties);
public sealed record MapGeometry(string Type, IReadOnlyList<double[]> Coordinates);
public sealed record SegmentMatch(int StartIndex, int EndIndex, double CoveragePercent, double MeanDistanceMeters);
public sealed record CreateSegmentRequest(
    Guid OwnerId, Guid ActivityId, string Name, int StartPointIndex, int EndPointIndex,
    double ToleranceMeters = 30, bool ReverseDirection = false);
public sealed record CreateSegmentPathRequest(
    Guid OwnerId, string Name, SportKind Sport, IReadOnlyList<TrackPoint> Points, double ToleranceMeters = 30,
    Guid? SourceActivityId = null, SegmentSourceKind SourceKind = SegmentSourceKind.Drawn,
    string? SourceName = null, string? SourceFormat = null);

public sealed record SegmentSummary(
    Guid Id, Guid OwnerId, string OwnerName, string Name, SportKind Sport,
    double DistanceMeters, double ToleranceMeters, int EffortCount, double? BestElapsedSeconds,
    double? AverageGrade, double? ElevationGain, double? ElevationLoss,
    SegmentSourceKind SourceKind = SegmentSourceKind.Unknown, string? SourceName = null, string? SourceFormat = null)
{
    public bool EffortsPending { get; init; }
}

public sealed record SegmentDetail(
    SegmentSummary Summary, IReadOnlyList<TrackPoint> Points, IReadOnlyList<SegmentEffortSummary> Efforts,
    Guid? SelectedEffortId, IReadOnlyList<TrackPoint> SelectedEffortPoints,
    IReadOnlyList<SegmentSummary> Parents, IReadOnlyList<SubsegmentDetail> Children,
    string? OwnerTimeZoneId = null);
public sealed record SegmentRelationship(Guid ParentSegmentId, Guid ChildSegmentId);
public sealed record SegmentPlacement(int StartIndex, int EndIndex, double StartDistanceMeters, double EndDistanceMeters);
public sealed record SubsegmentDetail(
    SegmentSummary Summary, IReadOnlyList<SegmentPlacement> Placements, IReadOnlyList<SegmentEffortSummary> Efforts);
public sealed record SegmentAttachmentPreview(SegmentSummary Child, IReadOnlyList<SegmentPlacement> Placements);
public sealed record CreateSubsegmentRequest(
    Guid ParentSegmentId, string Name, int StartPointIndex, int EndPointIndex, double ToleranceMeters = 30)
{
    public string? ReviewedGeometrySha256 { get; init; }
}
public sealed record CreateRouteRequest(Guid OwnerId, Guid ActivityId, string Name, string? Description);
public sealed record CreateRoutePathRequest(
    Guid OwnerId, string Name, string? Description, SportKind Sport,
    IReadOnlyList<TrackPoint> Points, Guid? SourceActivityId = null);
public sealed record RouteSummary(Guid Id, Guid OwnerId, string OwnerName, string Name, SportKind Sport, double DistanceMeters, double ElevationMeters);
public sealed record RouteDetail(RouteSummary Summary, string? Description, IReadOnlyList<TrackPoint> Points);

public sealed record PersonalRecord(
    Guid Id, Guid OwnerId, string OwnerName, SportKind Sport, RecordKind Kind, string Key,
    double Value, Guid ActivityId, string ActivityTitle, double CoveragePercent, DateTimeOffset ActivityDate);

public sealed record RecordAttemptQuery(
    SportKind Sport, RecordKind Kind, string Key, Guid? OwnerId = null,
    RecordScope Scope = RecordScope.All, bool MultiplePerActivity = false, int Page = 1,
    ReportingDateSelection? Period = null, DateTimeOffset? AsOfUtc = null);

public sealed record RecordBenchmark(SportKind Sport, RecordKind Kind, string Key, string Category, double? Target)
{
    public bool IsWholeActivity => Target is null;
    public bool LowerIsBetter => Kind == RecordKind.DistanceEffort;
}

public sealed record RecordAttempt(
    Guid ActivityId, string ActivityTitle, Guid OwnerId, string OwnerName, DateTimeOffset ActivityDate,
    double Value, double CoveragePercent, double? StartSeconds, double? FinishSeconds,
    double? StartPosition, double? FinishPosition, string? StreamFingerprint = null, ActivityRange? Range = null);

public sealed record RecordAttemptPage(RecordBenchmark Benchmark, PagedResult<RecordAttempt> Attempts,
    IReadOnlyList<ResolvedOwnerPeriod>? Periods = null);
