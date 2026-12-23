using ActivityExplorer.Core.Contracts;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActivityExplorer.Infrastructure.Services;

public sealed partial class ActivityQueryService(
    IDbContextFactory<ExplorerDbContext> contextFactory,
    IStatisticsService statistics,
    ISegmentService segments,
    IOriginalStore originals,
    IFileOperationCoordinator fileOperations,
    IOwnerMutationLock ownerMutationLock,
    ILogger<ActivityQueryService> logger,
    TimeProvider? timeProvider = null) : IActivityQueryService
{
    private readonly ActivityReadService _reader = new(contextFactory, timeProvider);

    public Task<ActivityFilterOptions> GetFilterOptionsAsync(Guid? ownerId, CancellationToken cancellationToken = default) => _reader.GetFilterOptionsAsync(ownerId, cancellationToken);
    public Task<ActivitySearchResult> SearchAsync(ActivityFilter filter, CancellationToken cancellationToken = default) => _reader.SearchAsync(filter, cancellationToken);
    public Task<IReadOnlyList<Guid>> GetMatchingActivityIdsAsync(ActivityFilter filter, CancellationToken cancellationToken = default) => _reader.GetMatchingActivityIdsAsync(filter, cancellationToken);
    public Task<ActivityDeletionReview> PrepareDeletionAsync(ActivityFilter filter, CancellationToken cancellationToken = default) => _reader.PrepareDeletionAsync(filter, cancellationToken);
    public Task<DashboardSummary> GetDashboardAsync(DashboardQuery query, CancellationToken cancellationToken = default) => _reader.GetDashboardAsync(query, cancellationToken);
    public Task<TrainingCalendarSummary> GetTrainingCalendarAsync(TrainingCalendarQuery query, CancellationToken cancellationToken = default) => _reader.GetTrainingCalendarAsync(query, cancellationToken);

    public async Task<ActivityPreviewData?> GetPreviewAsync(Guid ownerId, Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var item = await db.Activities.AsNoTracking()
            .Where(x => x.Id == id && x.OwnerId == ownerId)
            .Select(x => new
            {
                x.OwnerId, x.GearName, x.AverageSpeedMetersPerSecond, x.AverageHeartRate,
                Payload = x.Stream == null ? null : x.Stream.CompressedPayload
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (item is null) return null;
        return new(item.OwnerId, item.GearName, item.AverageSpeedMetersPerSecond, item.AverageHeartRate,
            item.Payload is null ? [] : await TrackCodec.DecodeAsync(item.Payload, cancellationToken));
    }

    public async Task<ActivityDetail?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var snapshot = await ReadSnapshot.BeginAsync(db, cancellationToken);
        var activity = await db.Activities.AsNoTracking()
            .Include(x => x.Owner)
            .Include(x => x.Stream)
            .Include(x => x.Laps)
            .Include(x => x.SourceFiles)
            .Include(x => x.Metrics)
            .Include(x => x.Tags).ThenInclude(x => x.Tag)
            .AsSplitQuery()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (activity is null) return null;

        var effortsPending = await ProjectionVersions.PendingSegments(db)
            .AnyAsync(segment => segment.OwnerId == activity.OwnerId && segment.Sport == activity.Sport, cancellationToken);
        var efforts = await ProjectionVersions.CurrentEfforts(db)
            .Where(x => x.ActivityId == id)
            .OrderBy(x => x.StartTimeUtc)
            .Select(x => new SegmentEffortSummary(
                x.Id, x.ActivityId, x.SegmentId, x.Segment!.Name, x.ElapsedSeconds, x.Rank, x.StartTimeUtc, x.StartPointIndex, x.EndPointIndex,
                x.MovingSeconds, x.AverageSpeedMetersPerSecond, x.MaxSpeedMetersPerSecond,
                x.AverageHeartRate, x.MaxHeartRate, x.AverageCadence, x.MaxCadence, x.AveragePowerWatts, x.MaxPowerWatts,
                x.AverageTemperatureCelsius, x.AverageRespirationRate, x.RecordedDistanceMeters,
                x.ElevationGainMeters, x.ElevationLossMeters, x.AverageGradePercent, x.CoveragePercent,
                x.MetricComputationVersion >= SegmentEffortMetricVersions.Current))
            .ToListAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return new ActivityDetail(
            ToSummary(activity),
            activity.Description,
            activity.GearName,
            activity.ElapsedTimeSeconds,
            activity.Calories,
            activity.AverageSpeedMetersPerSecond,
            activity.MaxSpeedMetersPerSecond,
            activity.AverageHeartRate,
            activity.MaxHeartRate,
            activity.AverageCadence,
            activity.MaxPowerWatts,
            activity.Kilojoules,
            activity.Stream is null ? [] : await TrackCodec.DecodeAsync(activity.Stream.CompressedPayload, cancellationToken),
            activity.Laps.OrderBy(x => x.Sequence)
                .Select(x => new LapCandidate(x.Sequence, x.DistanceMeters, x.ElapsedSeconds, x.MovingSeconds, x.AverageHeartRate, x.AveragePowerWatts))
                .ToArray(),
            activity.SourceFiles.OrderByDescending(x => x.ImportedAtUtc)
                .Select(x => new SourceFileSummary(x.Id, x.OriginalName, x.SourceKind, x.Length, x.ImportedAtUtc,
                    x.Provider, x.AcquisitionMethod, x.ExternalId, x.ParserVersion))
                .ToArray(),
            efforts,
            new ActivityRichSummary(
                activity.TimerTimeSeconds, activity.MovingTimeSource,
                activity.ElevationLossMeters, activity.MinElevationMeters, activity.MaxElevationMeters,
                activity.RestingCalories, activity.ActiveCalories,
                activity.MaxCadence, activity.PedalRevolutions,
                activity.AverageTemperatureCelsius, activity.MinTemperatureCelsius, activity.MaxTemperatureCelsius,
                activity.AverageRespirationRate, activity.MinRespirationRate, activity.MaxRespirationRate,
                activity.AerobicTrainingEffect, activity.AnaerobicTrainingEffect, activity.TrainingLoad),
            activity.Metrics.OrderBy(x => x.Label)
                .Select(x => new ActivityMetricSummary(x.Id, x.Key, x.Label, x.NumericValue, x.TextValue, x.Unit, x.Origin, x.UpdatedAtUtc))
                .ToArray(),
            activity.Stream is null ? null : TrackCodec.Fingerprint(activity.Stream), activity.NormalizedPowerWatts)
        { SegmentEffortsPending = effortsPending };
    }

    public Task<IReadOnlyDictionary<SportKind, int>> GetSportActivityCountsAsync(Guid? ownerId, CancellationToken cancellationToken = default) => _reader.GetSportActivityCountsAsync(ownerId, cancellationToken);

    public Task<ActivityDeletionResult> DeleteReviewedAsync(ActivityDeletionReview review, CancellationToken cancellationToken = default) =>
        ownerMutationLock.RunAsync(() => DeleteCoreAsync(review, cancellationToken), cancellationToken);

    // Callers that authorize changes within the mutation lock can operate on current IDs.
    public Task<ActivityDeletionResult> DeleteAsync(IReadOnlyCollection<Guid> activityIds, CancellationToken cancellationToken = default) =>
        ownerMutationLock.RunAsync(() => DeleteCurrentAsync(activityIds, cancellationToken), cancellationToken);

    private async Task<ActivityDeletionResult> DeleteCurrentAsync(IReadOnlyCollection<Guid> activityIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(activityIds);
        var ids = activityIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) throw new ArgumentException("Select at least one activity to delete.", nameof(activityIds));

        await using var probe = await contextFactory.CreateDbContextAsync(cancellationToken);
        var members = await probe.Activities.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new ActivityMutationTarget(x.Id, x.OwnerId, x.MutationVersion))
            .ToArrayAsync(cancellationToken);
        if (members.Length != ids.Length)
            throw new InvalidOperationException("One or more selected activities no longer exist. Refresh the selection and try again.");
        return await DeleteCoreAsync(new(members), cancellationToken);
    }

    private async Task<ActivityDeletionResult> DeleteCoreAsync(ActivityDeletionReview review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (review.Members.Count == 0) throw new ArgumentException("Select at least one activity to delete.", nameof(review));
        if (review.Members.Any(member => member is null || member.Id == Guid.Empty || member.OwnerId == Guid.Empty || member.MutationVersion < 0) ||
            review.Members.Select(member => member.Id).Distinct().Count() != review.Members.Count)
            throw new ArgumentException("The deletion review contains invalid or repeated activities.", nameof(review));

        var reviewed = review.Members.ToDictionary(member => member.Id);
        var ids = reviewed.Keys.ToArray();
        var lockedOwnerIds = review.Members.Select(member => member.OwnerId).Distinct().Order().ToArray();

        await using var ownerLock = await ownerMutationLock.AcquireAsync(lockedOwnerIds, cancellationToken);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var activities = await db.Activities
            .Include(x => x.SourceFiles)
            .AsSplitQuery()
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (activities.Count != ids.Length)
            throw new InvalidOperationException("One or more reviewed activities no longer exist. Refresh the selection and try again.");
        if (activities.Any(activity => !Matches(activity, reviewed[activity.Id])))
            throw new InvalidOperationException("One or more reviewed activities changed. Refresh the selection and try again.");

        var ownerIds = activities.Select(x => x.OwnerId).Distinct().Order().ToArray();
        var sourceRows = activities.SelectMany(x => x.SourceFiles).ToArray();
        var sourcePaths = sourceRows
            .GroupBy(x => x.StoredPath, StringComparer.Ordinal)
            .Select(group => new
            {
                StoredPath = group.Key,
                OwnerId = group.First().OwnerId,
                EntityId = group.Select(x => (Guid?)x.ActivityId).FirstOrDefault()
            })
            .ToArray();
        var storedPaths = sourcePaths.Select(x => x.StoredPath).ToArray();
        var retainedPaths = storedPaths.Length == 0
            ? []
            : await db.SourceFiles.AsNoTracking()
                .Where(x => storedPaths.Contains(x.StoredPath) &&
                            (!x.ActivityId.HasValue || !ids.Contains(x.ActivityId.Value)))
                .Select(x => x.StoredPath)
                .Distinct()
                .ToArrayAsync(cancellationToken);
        var retainedPathSet = retainedPaths.ToHashSet(StringComparer.Ordinal);
        var affectedSegmentIds = await db.SegmentEfforts.AsNoTracking()
            .Where(x => ids.Contains(x.ActivityId))
            .Select(x => x.SegmentId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var preparedOperations = new List<Guid>();

        try
        {
            foreach (var source in sourcePaths.Where(x => !retainedPathSet.Contains(x.StoredPath)))
            {
                var operationId = await fileOperations.QuarantineFileAsync(
                    source.OwnerId, source.EntityId, source.StoredPath, cancellationToken);
                if (operationId.HasValue) preparedOperations.Add(operationId.Value);
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.SourceFiles.RemoveRange(sourceRows);
            db.StatisticSnapshots.RemoveRange(db.StatisticSnapshots.Where(x => ownerIds.Contains(x.OwnerId)));
            db.Activities.RemoveRange(activities);
            await db.SaveChangesAsync(cancellationToken);

            foreach (var segmentId in affectedSegmentIds)
            {
                var remainingEfforts = await db.SegmentEfforts
                    .Where(x => x.SegmentId == segmentId)
                    .OrderBy(x => x.ElapsedSeconds)
                    .ThenBy(x => x.StartTimeUtc)
                    .ThenBy(x => x.Id)
                    .ToListAsync(cancellationToken);
                for (var index = 0; index < remainingEfforts.Count; index++)
                    remainingEfforts[index].Rank = index + 1;
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            foreach (var operationId in preparedOperations.AsEnumerable().Reverse())
            {
                try { await fileOperations.RollbackAsync(operationId, CancellationToken.None); }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Could not roll back activity deletion file operation {OperationId}.", operationId);
                }
            }
            throw;
        }

        var fileCleanupPending = false;
        foreach (var operationId in preparedOperations)
        {
            try { await fileOperations.CommitAsync(operationId, CancellationToken.None); }
            catch (Exception exception)
            {
                fileCleanupPending = true;
                logger.LogError(exception, "Activity deletion file cleanup {OperationId} is pending recovery.", operationId);
            }
        }

        var statisticsRefreshPending = false;
        foreach (var ownerId in ownerIds)
        {
            try { await statistics.RecomputeAsync(ownerId, CancellationToken.None); }
            catch (Exception exception)
            {
                statisticsRefreshPending = true;
                logger.LogError(exception, "Activity deletion statistics refresh for owner {OwnerId} is pending.", ownerId);
            }
        }

        return new ActivityDeletionResult(ids.Length, fileCleanupPending, statisticsRefreshPending);
    }

    public async Task<Guid> AddMetricAsync(Guid activityId, ActivityMetricRequest request, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var oldOwner = await db.Activities.AsNoTracking().Where(x => x.Id == activityId)
            .Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Activity was not found.");
        await using var ownerLock = await ownerMutationLock.AcquireAsync([oldOwner], cancellationToken);
        var activity = await db.Activities.SingleOrDefaultAsync(x => x.Id == activityId, cancellationToken);
        if (activity is null || activity.OwnerId != oldOwner)
            throw new InvalidOperationException("The activity changed. Refresh it and try again.");
        var key = await ValidateManualMetricAsync(db, activityId, null, request, cancellationToken);
        var metric = new ActivityMetric
        {
            OwnerId = activity.OwnerId,
            ActivityId = activityId,
            Key = key,
            Label = request.Label.Trim(),
            NumericValue = request.NumericValue,
            TextValue = Clean(request.TextValue),
            Unit = Clean(request.Unit),
            Origin = ActivityMetricOrigin.Manual
        };
        db.ActivityMetrics.Add(metric);
        activity.MutationVersion++;
        activity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return metric.Id;
    }

    public async Task UpdateMetricAsync(Guid activityId, Guid metricId, ActivityMetricRequest request, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var oldOwner = await db.Activities.AsNoTracking().Where(x => x.Id == activityId)
            .Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Activity was not found.");
        await using var ownerLock = await ownerMutationLock.AcquireAsync([oldOwner], cancellationToken);
        var activity = await db.Activities.SingleOrDefaultAsync(x => x.Id == activityId, cancellationToken);
        if (activity is null || activity.OwnerId != oldOwner)
            throw new InvalidOperationException("The activity changed. Refresh it and try again.");
        var metric = await db.ActivityMetrics
            .SingleOrDefaultAsync(x => x.Id == metricId && x.ActivityId == activityId && x.Origin == ActivityMetricOrigin.Manual, cancellationToken)
            ?? throw new InvalidOperationException("The editable custom metric was not found.");
        var key = await ValidateManualMetricAsync(db, activityId, metricId, request, cancellationToken);
        metric.Key = key;
        metric.Label = request.Label.Trim();
        metric.NumericValue = request.NumericValue;
        metric.TextValue = Clean(request.TextValue);
        metric.Unit = Clean(request.Unit);
        metric.UpdatedAtUtc = DateTimeOffset.UtcNow;
        activity.MutationVersion++;
        activity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteMetricAsync(Guid activityId, Guid metricId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var oldOwner = await db.Activities.AsNoTracking().Where(x => x.Id == activityId)
            .Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Activity was not found.");
        await using var ownerLock = await ownerMutationLock.AcquireAsync([oldOwner], cancellationToken);
        var activity = await db.Activities.SingleOrDefaultAsync(x => x.Id == activityId, cancellationToken);
        if (activity is null || activity.OwnerId != oldOwner)
            throw new InvalidOperationException("The activity changed. Refresh it and try again.");
        var metric = await db.ActivityMetrics
            .SingleOrDefaultAsync(x => x.Id == metricId && x.ActivityId == activityId && x.Origin == ActivityMetricOrigin.Manual, cancellationToken)
            ?? throw new InvalidOperationException("The editable custom metric was not found.");
        db.ActivityMetrics.Remove(metric);
        activity.MutationVersion++;
        activity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<ActivityUpdateResult> UpdateAsync(Guid id, UpdateActivityRequest request, CancellationToken cancellationToken = default) =>
        ownerMutationLock.RunAsync(() => UpdateCoreAsync(id, request, null, cancellationToken), cancellationToken);

    public Task<ActivityUpdateResult> UpdateReviewedAsync(ActivityMutationTarget target, UpdateActivityRequest request, CancellationToken cancellationToken = default) =>
        ownerMutationLock.RunAsync(() => UpdateCoreAsync(target.Id, request, target, cancellationToken), cancellationToken);

    private static bool Matches(Activity activity, ActivityMutationTarget target) =>
        activity.OwnerId == target.OwnerId && activity.MutationVersion == target.MutationVersion;

    private async Task<ActivityUpdateResult> UpdateCoreAsync(Guid id, UpdateActivityRequest request, ActivityMutationTarget? target, CancellationToken cancellationToken)
    {
        var title = request.Title.Trim();
        if (title.Length is < 1 or > 240)
            throw new ArgumentException("Title must contain 1 to 240 characters.", nameof(request));
        if (request.Description?.Trim().Length > 4000)
            throw new ArgumentException("Description cannot exceed 4000 characters.", nameof(request));
        if (request.GearName?.Trim().Length > 160)
            throw new ArgumentException("Gear name cannot exceed 160 characters.", nameof(request));

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var oldOwner = target?.OwnerId ?? await db.Activities.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => (Guid?)x.OwnerId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Activity was not found.");
        await using var ownerLock = await ownerMutationLock.AcquireAsync([oldOwner, request.OwnerId], cancellationToken);

        var activity = await db.Activities
            .Include(x => x.Stream).Include(x => x.Laps).Include(x => x.SourceFiles).Include(x => x.Metrics)
            .Include(x => x.Tags).ThenInclude(x => x.Tag)
            .AsSplitQuery()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (activity is null || activity.OwnerId != oldOwner || target is not null && !Matches(activity, target))
            throw new InvalidOperationException("The activity changed. Refresh it and try again.");
        if (!await db.Owners.AnyAsync(x => x.Id == request.OwnerId, cancellationToken))
            throw new InvalidOperationException("The selected profile was not found.");

        activity.Title = title;
        activity.Description = Clean(request.Description);
        activity.GearName = Clean(request.GearName);
        activity.UserEdited = true;
        activity.UpdatedAtUtc = DateTimeOffset.UtcNow;
        activity.MutationVersion++;
        if (oldOwner == request.OwnerId)
        {
            await db.SaveChangesAsync(cancellationToken);
            return new ActivityUpdateResult(id, request.OwnerId, false, false, false);
        }

        if (await db.Activities.AnyAsync(x =>
                x.OwnerId == request.OwnerId && x.Id != id &&
                (x.NaturalFingerprint == activity.NaturalFingerprint ||
                 activity.GarminId != null && x.GarminId == activity.GarminId ||
                 activity.StravaId != null && x.StravaId == activity.StravaId), cancellationToken))
            throw new InvalidOperationException("The target profile already contains this activity or one of its provider identifiers.");

        var hashes = activity.SourceFiles.Select(x => x.Sha256).Distinct().ToArray();
        var externalIds = activity.SourceFiles
            .Where(x => !string.IsNullOrWhiteSpace(x.ExternalId))
            .Select(x => x.ExternalId!)
            .Distinct().ToArray();
        var targetSources = await db.SourceFiles.AsNoTracking()
            .Where(x => x.OwnerId == request.OwnerId && (x.ActivityId != null || x.RouteId == null) &&
                (hashes.Contains(x.Sha256) || x.ExternalId != null && externalIds.Contains(x.ExternalId)))
            .Select(x => new { x.Provider, x.Sha256, x.ExternalId })
            .ToListAsync(cancellationToken);
        if (activity.SourceFiles.Any(source => targetSources.Any(target =>
                target.Provider == source.Provider &&
                (target.Sha256 == source.Sha256 ||
                 source.ExternalId != null && target.ExternalId == source.ExternalId))))
            throw new InvalidOperationException("The target profile already contains conflicting source-file provenance.");

        var prepared = new List<PreparedFileOperation>();
        var pathMap = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var source in activity.SourceFiles.GroupBy(x => x.StoredPath).Select(x => x.First()))
            {
                var sourcePath = originals.ResolveStoredPath(source.StoredPath);
                var targetPath = originals.GetOriginalTarget(
                    request.OwnerId, source.Sha256, Path.GetExtension(source.OriginalName));
                var operation = await fileOperations.PrepareCopyAsync(
                    request.OwnerId, id, sourcePath, targetPath, source.Sha256,
                    deleteSourceOnCommit: true, cancellationToken: cancellationToken);
                prepared.Add(operation);
                pathMap[source.StoredPath] = operation.TargetRelativePath;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var transferBatch = new ImportBatch
            {
                OwnerId = request.OwnerId,
                SourceKind = activity.SourceFiles.FirstOrDefault()?.SourceKind ?? SourceKind.Fit,
                Kind = ImportBatchKind.ActivityTransfer,
                Status = ImportStatus.Completed,
                DisplayName = $"Transferred {activity.Title}",
                StagedPath = string.Empty,
                FilesDiscovered = activity.SourceFiles.Count,
                ActivitiesUpdated = 1,
                Summary = "Activity and source provenance transferred from another local profile.",
                StartedAtUtc = DateTimeOffset.UtcNow,
                CompletedAtUtc = DateTimeOffset.UtcNow
            };
            db.ImportBatches.Add(transferBatch);

            await db.Routes.Where(x => x.OwnerId == oldOwner && x.SourceActivityId == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SourceActivityId, (Guid?)null), cancellationToken);
            await db.Segments.Where(x => x.OwnerId == oldOwner && x.SourceActivityId == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SourceActivityId, (Guid?)null), cancellationToken);

            activity.OwnerId = request.OwnerId;
            if (activity.Stream is not null) activity.Stream.OwnerId = request.OwnerId;
            foreach (var lap in activity.Laps) lap.OwnerId = request.OwnerId;
            foreach (var source in activity.SourceFiles)
            {
                source.OwnerId = request.OwnerId;
                source.ImportBatchId = transferBatch.Id;
                source.StoredPath = pathMap[source.StoredPath];
            }
            foreach (var metric in activity.Metrics) metric.OwnerId = request.OwnerId;
            var sourceTags = activity.Tags.Select(x => x.Tag!).ToArray();
            var normalizedNames = sourceTags.Select(x => x.Name.Trim().ToUpperInvariant()).Distinct().ToArray();
            var destinationTags = await db.Tags.Where(x => x.OwnerId == request.OwnerId && normalizedNames.Contains(x.NormalizedName))
                .ToDictionaryAsync(x => x.NormalizedName, cancellationToken);
            db.ActivityTags.RemoveRange(activity.Tags);
            activity.Tags.Clear();
            foreach (var sourceTag in sourceTags)
            {
                var normalizedName = sourceTag.Name.Trim().ToUpperInvariant();
                if (!destinationTags.TryGetValue(normalizedName, out var destinationTag))
                {
                    destinationTag = new Tag { OwnerId = request.OwnerId, Name = sourceTag.Name.Trim(), NormalizedName = normalizedName };
                    db.Tags.Add(destinationTag);
                    destinationTags.Add(normalizedName, destinationTag);
                }
                activity.Tags.Add(new ActivityTag { ActivityId = id, TagId = destinationTag.Id, Tag = destinationTag });
            }
            db.SegmentEfforts.RemoveRange(await db.SegmentEfforts
                .Where(x => x.ActivityId == id).ToListAsync(cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            foreach (var operation in prepared)
                await fileOperations.RollbackAsync(operation.OperationId, CancellationToken.None);
            throw;
        }

        var fileCleanupPending = false;
        foreach (var operation in prepared)
        {
            try { await fileOperations.CommitAsync(operation.OperationId, cancellationToken); }
            catch (Exception exception)
            {
                fileCleanupPending = true;
                logger.LogError(exception, "Activity transfer file cleanup {OperationId} is pending recovery.", operation.OperationId);
            }
        }

        var statisticsRefreshPending = false;
        foreach (var ownerId in new[] { oldOwner, request.OwnerId })
        {
            try { await statistics.RecomputeAsync(ownerId, cancellationToken); }
            catch (Exception exception)
            {
                statisticsRefreshPending = true;
                logger.LogError(exception, "Activity transfer statistics refresh for owner {OwnerId} is pending.", ownerId);
            }
        }

        var segmentRefreshPending = false;
        try
        {
            var affectedSegments = await db.Segments.AsNoTracking()
                .Where(x => x.OwnerId == oldOwner || x.OwnerId == request.OwnerId)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            foreach (var segmentId in affectedSegments)
            {
                try { await segments.RecomputeAsync(segmentId, cancellationToken); }
                catch (Exception exception)
                {
                    segmentRefreshPending = true;
                    logger.LogError(exception, "Activity transfer segment refresh for {SegmentId} is pending.", segmentId);
                }
            }
        }
        catch (Exception exception)
        {
            segmentRefreshPending = true;
            logger.LogError(exception, "Activity transfer segment refresh is pending.");
        }
        return new ActivityUpdateResult(id, request.OwnerId, fileCleanupPending, statisticsRefreshPending, segmentRefreshPending);
    }

    public static async Task<string> ValidateManualMetricAsync(ExplorerDbContext db, Guid activityId, Guid? editedMetricId,
        ActivityMetricRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Label))
            throw new ArgumentException("Metric label is required.", nameof(request));
        if (!request.NumericValue.HasValue && string.IsNullOrWhiteSpace(request.TextValue))
            throw new ArgumentException("Enter either a numeric or text value.", nameof(request));
        var key = NormalizeMetricKey(request.Key, request.Label);
        if (await db.ActivityMetrics.AnyAsync(x => x.ActivityId == activityId && x.Key == key &&
                x.Origin == ActivityMetricOrigin.Manual && x.Id != editedMetricId, cancellationToken))
            throw new InvalidOperationException("A custom metric with this key already exists.");
        return key;
    }

    private static string NormalizeMetricKey(string key, string label)
    {
        var source = string.IsNullOrWhiteSpace(key) ? label : key;
        var slug = string.Concat(source.ToLowerInvariant().Select(character => char.IsLetterOrDigit(character) ? character : '-'))
            .Trim('-');
        if (string.IsNullOrWhiteSpace(slug)) slug = Guid.NewGuid().ToString("N");
        return "custom." + slug[..Math.Min(slug.Length, 90)];
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();


    private static ActivitySummary ToSummary(Activity activity) => ActivityReadService.ToSummary(activity);
}
