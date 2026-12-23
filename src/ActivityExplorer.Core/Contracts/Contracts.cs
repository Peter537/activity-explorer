using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;

namespace ActivityExplorer.Core.Contracts;

public interface IAppDataPaths
{
    string Root { get; }
    string DatabasePath { get; }
    string OriginalsPath { get; }
    string StagingPath { get; }
    string LogsPath { get; }
    string QuarantinePath { get; }
    void EnsureCreated();
    string GetOwnerOriginalsPath(Guid ownerId);
}

public interface IMapSettingsService
{
    Task<MapPrivacyMode> GetModeAsync(CancellationToken cancellationToken = default);
    Task SetModeAsync(MapPrivacyMode mode, CancellationToken cancellationToken = default);
}

public interface IOwnerMutationLock
{
    ValueTask<IAsyncDisposable> AcquireAsync(IEnumerable<Guid> ownerIds, CancellationToken cancellationToken = default);
    Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default);
}

public sealed record PreparedFileOperation(Guid OperationId, string TargetRelativePath);

public interface IFileOperationCoordinator
{
    Task<PreparedFileOperation> PrepareCopyAsync(
        Guid ownerId, Guid? entityId, string sourcePath, string targetPath, string expectedSha256,
        bool deleteSourceOnCommit = false, CancellationToken cancellationToken = default);
    Task<Guid?> QuarantineOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);
    Task<Guid?> QuarantineFileAsync(
        Guid ownerId, Guid? entityId, string storedPath, CancellationToken cancellationToken = default);
    Task CommitAsync(Guid operationId, CancellationToken cancellationToken = default);
    Task RollbackAsync(Guid operationId, CancellationToken cancellationToken = default);
    Task RecoverAsync(CancellationToken cancellationToken = default);
}

public interface IOriginalStore
{
    string ResolveStoredPath(string storedPath);
    string ToStoredPath(string fullPath);
    string GetOriginalTarget(Guid ownerId, string sha256, string extension);
}

public interface IActivityImporter
{
    string Name { get; }
    bool CanImport(string path);
    Task<IReadOnlyList<ImportCandidate>> ReadAsync(string path, SourceKind sourceKind, CancellationToken cancellationToken = default);
}
public interface IImportQueue
{
    ValueTask<Guid> EnqueueAsync(ImportRequest request, CancellationToken cancellationToken = default);
    ValueTask<bool> EnqueueWatchedAsync(Guid ownerId, string stagedPath, string displayName, CancellationToken cancellationToken = default);
    IAsyncEnumerable<ImportProgress> WatchAsync(Guid importId, CancellationToken cancellationToken = default);
}

public interface IImportProcessor
{
    Task ProcessAsync(Guid importBatchId, CancellationToken cancellationToken = default);
}

public interface IActivityQueryService
{
    Task<ActivityFilterOptions> GetFilterOptionsAsync(Guid? ownerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<SportKind, int>> GetSportActivityCountsAsync(Guid? ownerId, CancellationToken cancellationToken = default);
    Task<ActivitySearchResult> SearchAsync(ActivityFilter filter, CancellationToken cancellationToken = default);
    Task<ActivityDetail?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ActivityPreviewData?> GetPreviewAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default);
    Task<DashboardSummary> GetDashboardAsync(DashboardQuery query, CancellationToken cancellationToken = default);
    Task<TrainingCalendarSummary> GetTrainingCalendarAsync(TrainingCalendarQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetMatchingActivityIdsAsync(ActivityFilter filter, CancellationToken cancellationToken = default);
    Task<ActivityDeletionReview> PrepareDeletionAsync(ActivityFilter filter, CancellationToken cancellationToken = default);
    Task<ActivityDeletionResult> DeleteReviewedAsync(ActivityDeletionReview review, CancellationToken cancellationToken = default);
    Task<ActivityDeletionResult> DeleteAsync(
        IReadOnlyCollection<Guid> activityIds, CancellationToken cancellationToken = default);
    Task<ActivityUpdateResult> UpdateReviewedAsync(ActivityMutationTarget target, UpdateActivityRequest request, CancellationToken cancellationToken = default);
    Task<ActivityUpdateResult> UpdateAsync(Guid id, UpdateActivityRequest request, CancellationToken cancellationToken = default);
    Task<Guid> AddMetricAsync(Guid activityId, ActivityMetricRequest request, CancellationToken cancellationToken = default);
    Task UpdateMetricAsync(Guid activityId, Guid metricId, ActivityMetricRequest request, CancellationToken cancellationToken = default);
    Task DeleteMetricAsync(Guid activityId, Guid metricId, CancellationToken cancellationToken = default);
}

public interface ISegmentMatcher
{
    Task<IReadOnlyList<SegmentMatch>> MatchAsync(
        IReadOnlyList<TrackPoint> activity,
        IReadOnlyList<TrackPoint> segment,
        double toleranceMeters,
        CancellationToken cancellationToken = default);
}

public interface ISegmentService
{
    Task<IReadOnlyList<SegmentSummary>> ListAsync(Guid? ownerId, CancellationToken cancellationToken = default);
    Task<SegmentDetail?> GetAsync(Guid id, Guid? effortId = null, CancellationToken cancellationToken = default);
    Task<SegmentComparisonResult?> GetComparisonAsync(Guid segmentId, Guid baselineEffortId, Guid comparisonEffortId, CancellationToken cancellationToken = default);
    Task<Guid> CreateFromActivityAsync(CreateSegmentRequest request, CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(CreateSegmentPathRequest request, CancellationToken cancellationToken = default);
    Task RecomputeAsync(Guid segmentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SegmentRelationship>> ListRelationshipsAsync(Guid? ownerId, CancellationToken cancellationToken = default);
    Task<Guid> CreateSubsegmentAsync(CreateSubsegmentRequest request, CancellationToken cancellationToken = default);
    Task<SegmentAttachmentPreview> PreviewAttachmentAsync(Guid parentId, Guid childId, CancellationToken cancellationToken = default);
    Task AttachAsync(Guid parentId, Guid childId, CancellationToken cancellationToken = default);
    Task DetachAsync(Guid parentId, Guid childId, CancellationToken cancellationToken = default);
}

public interface IRouteService
{
    Task<IReadOnlyList<RouteSummary>> ListAsync(Guid? ownerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RouteSummary>> SearchAsync(RouteFilter filter, CancellationToken cancellationToken = default);
    Task<RouteDetail?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid> CreateFromActivityAsync(CreateRouteRequest request, CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(CreateRoutePathRequest request, CancellationToken cancellationToken = default);
    Task<RouteImportResult> ImportGpxAsync(CreateRoutePathRequest request, string stagedPath, string originalName, string sha256, long length, CancellationToken cancellationToken = default);
    Task<string?> ExportGpxAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface IStatisticsService
{
    Task RecomputeAsync(Guid ownerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PersonalRecord>> GetRecordsAsync(
        Guid? ownerId, RecordScope scope = RecordScope.All, CancellationToken cancellationToken = default);
    Task<RecordOverviewResult> GetOverviewAsync(RecordOverviewQuery query, CancellationToken cancellationToken = default);
    Task<RecordAttemptPage?> GetAttemptsAsync(RecordAttemptQuery query, CancellationToken cancellationToken = default);
    Task<RecordHistory?> GetHistoryAsync(RecordHistoryQuery query, CancellationToken cancellationToken = default);
}

public interface IMapFeatureService
{
    Task<MapFeatureCollection> GetActivitiesAsync(MapQuery query, CancellationToken cancellationToken = default);
    Task<MapFeatureCollection> GetRoutesAsync(MapQuery query, CancellationToken cancellationToken = default);
    Task<MapFeatureCollection> GetSegmentsAsync(MapQuery query, CancellationToken cancellationToken = default);
}
