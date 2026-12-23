using System.Data.Common;
using System.Text;
using ActivityExplorer.Core.Contracts;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace ActivityExplorer.Infrastructure.Services;

public sealed partial class StatisticsService(IDbContextFactory<ExplorerDbContext> contextFactory, TimeProvider? timeProvider = null) : IStatisticsService, IDisposable
{
    private static readonly RecordScope[] AllAndIndoorScopes = [RecordScope.All, RecordScope.Indoor];
    private static readonly RecordScope[] AllAndOutdoorScopes = [RecordScope.All, RecordScope.Outdoor];
    private readonly Dictionary<Guid, OwnerGate> _ownerGates = [];
    private readonly SemaphoreSlim _publication = new(1, 1);

    internal int ActiveOwnerCount
    {
        get { lock (_ownerGates) return _ownerGates.Count; }
    }

    private sealed class OwnerGate : IDisposable
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int Users;
        public void Dispose() => Semaphore.Dispose();
    }

    public async Task RecomputeAsync(Guid ownerId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OwnerGate gate;
        lock (_ownerGates)
        {
            if (!_ownerGates.TryGetValue(ownerId, out gate!))
                _ownerGates.Add(ownerId, gate = new OwnerGate());
            // Count queued callers too. They must never race a replacement semaphore.
            gate.Users++;
        }
        var acquired = false;
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken);
            acquired = true;
            await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
            long generation;
            List<Activity> activities;
            await using (var snapshot = await ReadSnapshot.BeginAsync(db, cancellationToken))
            {
                generation = await ProjectionVersions.ReadActivityGenerationAsync(db, ownerId, cancellationToken);
                activities = await db.Activities.AsNoTracking().Include(x => x.Stream)
                    .Where(x => x.OwnerId == ownerId).ToListAsync(cancellationToken);
            }
            var snapshots = new Dictionary<(RecordScope Scope, SportKind Sport, RecordKind Kind, string Key), StatisticSnapshot>();

            // Reuse only scratch capacity within this rebuild. The two traversals
            // still apply their own GPS requirements and distance-reset rules.
            var distanceBuffer = new List<BestEffortCalculator.DistanceSample>();
            foreach (var activity in activities)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var scopes = activity.IsIndoor ? AllAndIndoorScopes : AllAndOutdoorScopes;
                foreach (var scope in scopes)
                {
                    KeepHigher(snapshots, activity, scope, RecordKind.Distance, "Longest distance", activity.DistanceMeters, 100);
                    KeepHigher(snapshots, activity, scope, RecordKind.Duration, "Longest moving time", activity.MovingTimeSeconds, 100);
                    if (activity.Sport != SportKind.Rowing)
                        KeepHigher(snapshots, activity, scope, RecordKind.Elevation, "Most elevation gain", activity.ElevationGainMeters, 100);
                    if (activity.DistanceMeters >= 1_000 && activity.MovingTimeSeconds > 0)
                        KeepHigher(snapshots, activity, scope, RecordKind.AverageSpeed,
                            activity.Sport == SportKind.Rowing ? "Best average split (activities >= 1 km)" : "Best average speed (activities >= 1 km)",
                            activity.DistanceMeters / activity.MovingTimeSeconds, 100);
                }

                if (activity.Stream is null) continue;
                var points = TrackCodec.Decode(activity.Stream.CompressedPayload);
                // The effort depends on the stream, not the leaderboard it contributes to.
                var distances = RecordCatalog.DistanceTargets(activity.Sport);
                var seconds = BestEffortCalculator.BestDistances(points, activity.Sport,
                    distances.Select(x => x.Target).ToArray(), timed: false, distanceBuffer, cancellationToken);
                for (var i = 0; i < distances.Count; i++)
                {
                    if (seconds[i] is not { } value) continue;
                    foreach (var scope in scopes)
                        KeepLower(snapshots, activity, scope, RecordKind.DistanceEffort, distances[i].Key, value, 100);
                }

                var times = RecordCatalog.TimedDistanceTargets(activity.Sport);
                var meters = BestEffortCalculator.BestDistances(points, activity.Sport,
                    times.Select(x => x.Target).ToArray(), timed: true, distanceBuffer, cancellationToken);
                for (var i = 0; i < times.Count; i++)
                {
                    if (meters[i] is not { } value) continue;
                    foreach (var scope in scopes)
                        KeepHigher(snapshots, activity, scope, RecordKind.TimedDistanceEffort, times[i].Key, value, 100);
                }

                var powers = RecordCatalog.PowerTargets;
                var curves = BestEffortCalculator.BestPowers(points, powers.Select(x => x.Target).ToArray(),
                    cancellationToken: cancellationToken);
                for (var i = 0; i < powers.Count; i++)
                {
                    if (curves[i] is not { } curve) continue;
                    foreach (var scope in scopes)
                        KeepHigher(snapshots, activity, scope, RecordKind.PowerCurve, powers[i].Key,
                            curve.Value, curve.CoveragePercent);
                }
            }

            // SQLite can publish only one set of records at a time. Queue here instead of
            // making concurrent rebuilds wait in the provider's busy retry loop.
            await _publication.WaitAsync(cancellationToken);
            try
            {
                await PublishAsync(db, ownerId, generation, snapshots.Values, cancellationToken);
            }
            finally
            {
                _publication.Release();
            }
        }
        finally
        {
            if (acquired) gate.Semaphore.Release();
            lock (_ownerGates)
            {
                if (--gate.Users == 0)
                {
                    _ownerGates.Remove(ownerId);
                    gate.Dispose();
                }
            }
        }
    }

    private static async Task PublishAsync(ExplorerDbContext db, Guid ownerId, long generation,
        ICollection<StatisticSnapshot> snapshots, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (generation != await ProjectionVersions.ReadActivityGenerationAsync(db, ownerId, cancellationToken) ||
            !await db.Owners.AnyAsync(owner => owner.Id == ownerId, cancellationToken)) return;

        var previous = db.StatisticSnapshots.Where(x => x.OwnerId == ownerId);
        if (await previous.AnyAsync(x => x.ComputationVersion > RecordCatalog.ComputationVersion, cancellationToken)) return;
        // MCP receipts rely on tracked changes, including when a rebuild removes the last record.
        if (McpOperationScope.Current is null)
        {
            await previous.ExecuteDeleteAsync(cancellationToken);
            await InsertSnapshotsAsync(db, snapshots, cancellationToken);
        }
        else
        {
            db.StatisticSnapshots.RemoveRange(await previous.ToListAsync(cancellationToken));
            db.StatisticSnapshots.AddRange(snapshots);
        }
        var state = await db.OwnerProjectionVersions.FindAsync([ownerId], cancellationToken);
        if (state is null)
        {
            state = new OwnerProjectionVersion { OwnerId = ownerId, InputGeneration = generation };
            db.OwnerProjectionVersions.Add(state);
        }
        state.RecordsGeneration = generation;
        state.RecordsCount = snapshots.Count;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    // Keep binding costs low and stay below 999 SQLite parameters (16 rows x 11 fields).
    // Only the positional placeholders are generated. EF binds all values and
    // enlists the command in the same transaction as the delete and version update.
    private static async Task InsertSnapshotsAsync(ExplorerDbContext db, ICollection<StatisticSnapshot> snapshots,
        CancellationToken cancellationToken)
    {
        const int batchSize = 16;
        const string insert = """
            INSERT INTO "StatisticSnapshots"
                ("Id", "OwnerId", "Sport", "Kind", "Scope", "Key", "Value", "ActivityId",
                 "CoveragePercent", "ComputationVersion", "ComputedAtUtc")
            VALUES
            """;
        foreach (var batch in snapshots.Chunk(batchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = new StringBuilder(insert);
            var values = new List<object>(batch.Length * 11);
            foreach (var row in batch)
            {
                var start = values.Count;
                values.AddRange([row.Id, row.OwnerId, (int)row.Sport, (int)row.Kind, (int)row.Scope, row.Key,
                    row.Value, row.ActivityId, row.CoveragePercent, row.ComputationVersion, row.ComputedAtUtc.UtcTicks]);
                sql.Append(start == 0 ? " (" : ",(");
                for (var index = start; index < values.Count; index++)
                {
                    if (index != start) sql.Append(',');
                    sql.Append('{').Append(index).Append('}');
                }
                sql.Append(')');
            }
            try
            {
                var count = await db.Database.ExecuteSqlRawAsync(sql.ToString(), values, cancellationToken);
                if (count != batch.Length) throw new DbUpdateException("Incomplete statistics publication.");
            }
            catch (DbException error)
            {
                throw new DbUpdateException("Could not publish statistics.", error);
            }
        }
    }

    public void Dispose() => _publication.Dispose();

    private readonly StatisticsReadService _reader = new(contextFactory, timeProvider);
    public Task<IReadOnlyList<PersonalRecord>> GetRecordsAsync(Guid? ownerId, RecordScope scope = RecordScope.All, CancellationToken cancellationToken = default) => _reader.GetRecordsAsync(ownerId, scope, cancellationToken);
    public Task<RecordOverviewResult> GetOverviewAsync(RecordOverviewQuery query, CancellationToken cancellationToken = default) => _reader.GetOverviewAsync(query, cancellationToken);
    public Task<RecordAttemptPage?> GetAttemptsAsync(RecordAttemptQuery query, CancellationToken cancellationToken = default) => _reader.GetAttemptsAsync(query, cancellationToken);
    public Task<RecordHistory?> GetHistoryAsync(RecordHistoryQuery query, CancellationToken cancellationToken = default) => _reader.GetHistoryAsync(query, cancellationToken);

    private static void KeepHigher(
        IDictionary<(RecordScope, SportKind, RecordKind, string), StatisticSnapshot> records,
        Activity activity, RecordScope scope, RecordKind kind, string key, double value, double coverage)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return;
        var mapKey = (scope, activity.Sport, kind, key);
        if (!records.TryGetValue(mapKey, out var current) || value > current.Value)
            records[mapKey] = Snapshot(activity, scope, kind, key, value, coverage);
    }

    private static void KeepLower(
        IDictionary<(RecordScope, SportKind, RecordKind, string), StatisticSnapshot> records,
        Activity activity, RecordScope scope, RecordKind kind, string key, double value, double coverage)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return;
        var mapKey = (scope, activity.Sport, kind, key);
        if (!records.TryGetValue(mapKey, out var current) || value < current.Value)
            records[mapKey] = Snapshot(activity, scope, kind, key, value, coverage);
    }

    private static StatisticSnapshot Snapshot(Activity activity, RecordScope scope, RecordKind kind, string key, double value, double coverage) => new()
    {
        OwnerId = activity.OwnerId,
        Sport = activity.Sport,
        Kind = kind,
        Scope = scope,
        Key = key,
        Value = value,
        ActivityId = activity.Id,
        CoveragePercent = Math.Clamp(coverage, 0, 100),
        ComputationVersion = RecordCatalog.ComputationVersion
    };
}
