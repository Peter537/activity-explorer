using System.Data.Common;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Services;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActivityExplorer.Tests;

public sealed class ProjectionFreshnessTests
{
    [Fact]
    public async Task Cancelling_a_waiter_keeps_rebuilds_serialized_and_other_profiles_independent()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = await fixture.AddOwnerAsync("Busy profile");
        var other = await fixture.AddOwnerAsync("Independent profile");
        await fixture.AddActivityAsync(first, 2000);
        var pause = new PauseActivityRead();
        using var service = new StatisticsService(fixture.CreateFactory(pause));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var held = service.RecomputeAsync(first, deadline.Token);
        Task? queued = null;
        try
        {
            await pause.Paused.Task.WaitAsync(deadline.Token);
            using var cancel = new CancellationTokenSource();
            var waiting = service.RecomputeAsync(first, cancel.Token);
            Assert.False(waiting.IsCompleted);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(5)));

            queued = service.RecomputeAsync(first, deadline.Token);
            await service.RecomputeAsync(other, deadline.Token);
            Assert.False(queued.IsCompleted);
            Assert.Equal(1, service.ActiveOwnerCount);
        }
        finally
        {
            pause.Resume.TrySetResult();
            await Task.WhenAll(held, queued ?? Task.CompletedTask);
        }
        await service.RecomputeAsync(first, deadline.Token);
        Assert.True((await fixture.ReadRecordsAsync(first)).Available);
        Assert.Equal(0, service.ActiveOwnerCount);
        await service.RecomputeAsync(Guid.NewGuid(), deadline.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.RecomputeAsync(first, new CancellationToken(canceled: true)));
        Assert.Equal(0, service.ActiveOwnerCount);
    }

    [Fact]
    public async Task Cancelling_a_queued_publication_leaves_both_profiles_retryable()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = await fixture.AddOwnerAsync("Publishing");
        var other = await fixture.AddOwnerAsync("Queued");
        await fixture.AddActivityAsync(first, 1_000);
        await fixture.AddActivityAsync(other, 2_000);
        var pause = new PausePublication();
        using var service = new StatisticsService(fixture.CreateFactory(pause));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var publishing = service.RecomputeAsync(first, deadline.Token);
        try
        {
            await pause.Paused.Task.WaitAsync(deadline.Token);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
            var queued = service.RecomputeAsync(other, cancel.Token);
            // SQLite completes its reads synchronously. Check the last input reader has
            // been disposed before cancelling, while the first writer still owns the gate.
            Assert.True(pause.SecondReadFinished);
            Assert.False(queued.IsCompleted);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            pause.Resume.TrySetResult();
            await publishing;
        }
        Assert.True((await fixture.ReadRecordsAsync(first)).Available);
        Assert.False((await fixture.ReadRecordsAsync(other)).Available);
        await service.RecomputeAsync(other, deadline.Token);
        Assert.True((await fixture.ReadRecordsAsync(other)).Available);
    }

    [Fact]
    public async Task Replacing_statistics_rolls_back_deletion_on_insert_failure_and_preserves_newer_versions()
    {
        await using var fixture = await Fixture.CreateAsync();
        var owner = await fixture.AddOwnerAsync("Replacement");
        using var statistics = new StatisticsService(fixture.Factory);
        await fixture.AddActivityAsync(owner, 1_000);
        await statistics.RecomputeAsync(owner);
        await using var db = fixture.Factory.CreateDbContext();
        var original = await db.StatisticSnapshots.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        Assert.NotEmpty(original);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectReplacement BEFORE INSERT ON StatisticSnapshots
            BEGIN SELECT RAISE(ABORT, 'replacement failed'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => statistics.RecomputeAsync(owner));
        Assert.Equal(0, statistics.ActiveOwnerCount);
        Assert.Equal(original, await db.StatisticSnapshots.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectReplacement");
        await db.StatisticSnapshots.Where(x => x.Id == original[0])
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ComputationVersion, int.MaxValue));
        await statistics.RecomputeAsync(owner).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(original, await db.StatisticSnapshots.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync());
    }

    [Fact]
    public async Task Rebuilding_many_records_preserves_joins_values_and_generation_when_a_late_insert_fails()
    {
        await using var fixture = await Fixture.CreateAsync();
        var owner = await fixture.AddOwnerAsync("Large rebuild");
        var other = await fixture.AddOwnerAsync("Other records");
        await fixture.AddActivityAsync(other, 1_000);
        using var statistics = new StatisticsService(fixture.Factory);
        await statistics.RecomputeAsync(other);
        var otherRecords = await statistics.GetRecordsAsync(other);
        Assert.NotEmpty(otherRecords);
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var points = Enumerable.Range(0, 1801).Select(i => new TrackPoint(start.AddSeconds(i),
            55 + i * .00004, 12, i * 5, 15, 5, 130, 80, 211.125, 16, 15)).ToArray();
        var payload = TrackCodec.Encode(points);
        await using var db = fixture.Factory.CreateDbContext();
        foreach (var sport in new[] { SportKind.Cycling, SportKind.Running })
        foreach (var indoor in new[] { true, false })
        {
            db.Activities.Add(new Core.Domain.Activity
            {
                OwnerId = owner, Title = "Record activity", NaturalFingerprint = $"{sport}-{indoor}",
                Sport = sport, IsIndoor = indoor, StartTimeUtc = start, DistanceMeters = 9000.123456789,
                MovingTimeSeconds = 1800, ElapsedTimeSeconds = 1800, ElevationGainMeters = 20,
                Stream = new ActivityStream { OwnerId = owner, PointCount = points.Length, CompressedPayload = payload }
            });
        }
        await db.SaveChangesAsync();
        var before = DateTimeOffset.UtcNow;
        await statistics.RecomputeAsync(owner);
        var rows = db.StatisticSnapshots.AsNoTracking().Where(x => x.OwnerId == owner);
        var original = await rows.OrderBy(x => x.Id).ToArrayAsync();
        Assert.True(original.Length > 64);
        Assert.All(original, row =>
        {
            Assert.NotEqual(Guid.Empty, row.Id);
            Assert.Equal(RecordCatalog.ComputationVersion, row.ComputationVersion);
            Assert.InRange(row.ComputedAtUtc, before, DateTimeOffset.UtcNow);
        });
        Assert.Contains(original, row => row.Kind == RecordKind.Distance && row.Value == 9000.123456789);
        foreach (var scope in Enum.GetValues<RecordScope>())
        {
            var actual = await statistics.GetRecordsAsync(owner, scope);
            Assert.Equal(original.Where(x => x.Scope == scope).OrderBy(x => x.Id)
                    .Select(x => (x.Id, x.ActivityId, x.Sport, x.Kind, x.Key, x.Value, x.CoveragePercent)),
                actual.OrderBy(x => x.Id).Select(x => (x.Id, x.ActivityId, x.Sport, x.Kind, x.Key, x.Value, x.CoveragePercent)));
        }
        var states = db.OwnerProjectionVersions.AsNoTracking().Where(x => x.OwnerId == owner);
        var previous = await states.SingleAsync();
        Assert.Equal(original.Length, previous.RecordsCount);
        Assert.Equal(previous.InputGeneration, previous.RecordsGeneration);
        await fixture.AddActivityAsync(owner, 12_345);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FailLater BEFORE INSERT ON StatisticSnapshots
            WHEN (SELECT count(*) FROM StatisticSnapshots WHERE OwnerId=NEW.OwnerId) >= 64
            BEGIN SELECT RAISE(ABORT, 'late insert'); END;
            """);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => statistics.RecomputeAsync(owner));
        Assert.Contains("late insert", failure.InnerException!.Message);
        Assert.Equal(original.Select(x => x.Id), await rows.OrderBy(x => x.Id).Select(x => x.Id).ToListAsync());
        var pending = await states.SingleAsync();
        Assert.True(pending.InputGeneration > previous.InputGeneration);
        Assert.Equal(previous.RecordsGeneration, pending.RecordsGeneration);
        Assert.Equal(previous.RecordsCount, pending.RecordsCount);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailLater");
        await statistics.RecomputeAsync(owner);
        Assert.Contains(await statistics.GetRecordsAsync(owner), record => record.Kind == RecordKind.Distance && record.Value == 12_345);
        Assert.Equal(otherRecords, await statistics.GetRecordsAsync(other));
    }

    [Fact]
    public async Task Publishing_new_records_in_an_mcp_operation_records_an_inserted_id()
    {
        await using var fixture = await Fixture.CreateAsync();
        var owner = await fixture.AddOwnerAsync("New records");
        await fixture.AddActivityAsync(owner, 1_000);
        using var operation = new McpOperationScope(Guid.NewGuid(), typeof(StatisticSnapshot));
        using var statistics = new StatisticsService(fixture.Factory);
        await statistics.RecomputeAsync(owner);
        await using var db = fixture.Factory.CreateDbContext();
        var effect = await db.McpEffects.SingleAsync(x => x.Id == operation.Id);
        Assert.True(await db.StatisticSnapshots.AnyAsync(x => x.Id == effect.EntityId && x.OwnerId == owner));
    }

    [Fact]
    public async Task Deleting_the_last_statistics_in_an_mcp_operation_still_records_an_effect()
    {
        await using var fixture = await Fixture.CreateAsync();
        var owner = await fixture.AddOwnerAsync("Last record");
        await fixture.AddActivityAsync(owner, 1_000);
        await fixture.Statistics.RecomputeAsync(owner);
        await using var db = fixture.Factory.CreateDbContext();
        var previous = await db.StatisticSnapshots.Select(x => x.Id).ToArrayAsync();
        Assert.NotEmpty(previous);
        await db.Activities.Where(x => x.OwnerId == owner).ExecuteDeleteAsync();
        using var operation = new McpOperationScope(Guid.NewGuid(), typeof(StatisticSnapshot));
        await fixture.Statistics.RecomputeAsync(owner);
        Assert.False(await db.StatisticSnapshots.AnyAsync());
        var effect = await db.McpEffects.SingleAsync(x => x.Id == operation.Id);
        Assert.Contains(effect.EntityId!.Value, previous);
    }

    [Fact]
    public async Task Upgrade_marks_legacy_projections_pending_once_and_repair_keeps_them_current_after_restart()
    {
        await using var fixture = await Fixture.CreateAsync(installProjectors: false);
        var owner = await fixture.AddOwnerAsync("Legacy profile");
        var activity = await fixture.AddActivityAsync(owner, 1_000);
        await fixture.Statistics.RecomputeAsync(owner);
        var segment = await fixture.AddSegmentAsync(owner);
        var effort = Assert.Single((await fixture.Segments.GetAsync(segment))!.Efforts);

        // Reproduce the pre-upgrade schema while retaining the source inputs and persisted results.
        await using (var db = fixture.Factory.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("DROP TABLE SegmentProjectionVersions; DROP TABLE OwnerProjectionVersions;");
        await fixture.InstallProjectorsAsync();

        var recordRead = await fixture.ReadRecordsAsync(owner);
        Assert.False(recordRead.Available);
        Assert.Empty(recordRead.Overview.Records);
        var dashboard = await new ActivityReadService(fixture.Factory).GetDashboardAsync(new(OwnerId: owner));
        Assert.True(dashboard.HighlightsPending);
        Assert.Empty(dashboard.Highlights);
        var pending = (await fixture.Segments.GetAsync(segment))!;
        Assert.True(pending.Summary.EffortsPending);
        Assert.Empty(pending.Efforts);
        await Assert.ThrowsAsync<ProjectionPendingException>(() => fixture.SegmentReader.GetEffortsAsync(owner, segment, new(), new()));
        await using (var db = fixture.Factory.CreateDbContext())
        {
            Assert.True(await db.StatisticSnapshots.AnyAsync(record => record.ActivityId == activity));
            Assert.True(await db.SegmentEfforts.AnyAsync(row => row.Id == effort.Id));
        }

        await fixture.NewWorker().RunOnceAsync();
        var current = await fixture.ReadRecordsAsync(owner);
        Assert.True(current.Available);
        Assert.Contains(current.Overview.Records, record => record.ActivityId == activity);
        Assert.Equal(effort.Id, Assert.Single((await fixture.Segments.GetAsync(segment))!.Efforts).Id);

        await fixture.InstallProjectorsAsync();
        await fixture.NewWorker().RunOnceAsync();
        Assert.Equal(current.Overview.Records, (await fixture.ReadRecordsAsync(owner)).Overview.Records);
        Assert.False((await fixture.SegmentReader.GetAsync(owner, segment))!.Summary.EffortsPending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_committed_input_fences_in_flight_projection_publication(bool records)
    {
        await using var fixture = await Fixture.CreateAsync();
        var owner = await fixture.AddOwnerAsync("Concurrent profile");
        var first = await fixture.AddActivityAsync(owner, 1_000);
        await fixture.Statistics.RecomputeAsync(owner);
        var segment = await fixture.AddSegmentAsync(owner);
        var pause = new PauseActivityRead();
        var readingFactory = fixture.CreateFactory(pause);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var computation = records
            ? new StatisticsService(readingFactory).RecomputeAsync(owner, deadline.Token)
            : new SegmentService(readingFactory, new SegmentMatcher(), fixture.MutationLock).RecomputeAsync(segment, deadline.Token);

        Guid second;
        try
        {
            await pause.Paused.Task.WaitAsync(deadline.Token);
            second = await fixture.AddActivityAsync(owner, 2_000);
        }
        finally
        {
            pause.Resume.TrySetResult();
            await computation.WaitAsync(deadline.Token);
        }

        Assert.False((await fixture.ReadRecordsAsync(owner)).Available);
        Assert.True((await fixture.SegmentReader.GetAsync(owner, segment))!.Summary.EffortsPending);
        await using (var db = fixture.Factory.CreateDbContext())
        {
            Assert.All(await db.StatisticSnapshots.ToArrayAsync(), record => Assert.Equal(first, record.ActivityId));
            Assert.DoesNotContain(await db.SegmentEfforts.ToArrayAsync(), effort => effort.ActivityId == second);
        }

        await fixture.NewWorker().RunOnceAsync();
        var recordsAfterRepair = await fixture.ReadRecordsAsync(owner);
        Assert.True(recordsAfterRepair.Available);
        Assert.Equal(second, Assert.Single(recordsAfterRepair.Overview.Records, record => record.Kind == RecordKind.Distance).ActivityId);
        var effortsAfterRepair = await fixture.SegmentReader.GetEffortsAsync(owner, segment, new(), new());
        Assert.Contains(effortsAfterRepair!.Items, effort => effort.ActivityId == second);
    }

    [Fact]
    public async Task Transfer_invalidates_both_profiles_and_repair_failures_are_isolated_and_retryable()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = await fixture.AddOwnerAsync("First profile");
        var second = await fixture.AddOwnerAsync("Second profile");
        var transfer = await fixture.AddActivityAsync(first, 1_000);
        var corrupted = await fixture.AddActivityAsync(first, 800);
        var firstSegment = await fixture.AddSegmentAsync(first);
        var secondSegment = await fixture.AddSegmentAsync(second);
        await fixture.NewWorker().RunOnceAsync();

        byte[] intact;
        await using (var db = fixture.Factory.CreateDbContext())
        {
            intact = await db.ActivityStreams.Where(stream => stream.ActivityId == corrupted)
                .Select(stream => stream.CompressedPayload).SingleAsync();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Activities.Where(activity => activity.Id == transfer)
                .ExecuteUpdateAsync(setters => setters.SetProperty(activity => activity.OwnerId, second));
            await db.ActivityStreams.Where(stream => stream.ActivityId == transfer)
                .ExecuteUpdateAsync(setters => setters.SetProperty(stream => stream.OwnerId, second));
            await db.ActivityStreams.Where(stream => stream.ActivityId == corrupted)
                .ExecuteUpdateAsync(setters => setters.SetProperty(stream => stream.CompressedPayload, new byte[] { 0, 1 }));
            Assert.Equal(2, await ProjectionVersions.PendingRecords(db).CountAsync());
            await transaction.CommitAsync();
        }

        Assert.False((await fixture.ReadRecordsAsync(first)).Available);
        Assert.False((await fixture.ReadRecordsAsync(second)).Available);
        Assert.True((await fixture.SegmentReader.GetAsync(first, firstSegment))!.Summary.EffortsPending);
        Assert.True((await fixture.SegmentReader.GetAsync(second, secondSegment))!.Summary.EffortsPending);
        using (var cancellation = new CancellationTokenSource())
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.NewWorker().RunOnceAsync(cancellation.Token));
        }

        await fixture.NewWorker().RunOnceAsync();
        Assert.False((await fixture.ReadRecordsAsync(first)).Available);
        Assert.True((await fixture.SegmentReader.GetAsync(first, firstSegment))!.Summary.EffortsPending);
        Assert.True((await fixture.ReadRecordsAsync(second)).Available);
        Assert.False((await fixture.SegmentReader.GetAsync(second, secondSegment))!.Summary.EffortsPending);

        await using (var db = fixture.Factory.CreateDbContext())
            await db.ActivityStreams.Where(stream => stream.ActivityId == corrupted)
                .ExecuteUpdateAsync(setters => setters.SetProperty(stream => stream.CompressedPayload, intact));
        await fixture.NewWorker().RunOnceAsync();
        Assert.True((await fixture.ReadRecordsAsync(first)).Available);
        var firstEfforts = (await fixture.SegmentReader.GetEffortsAsync(first, firstSegment, new(), new()))!.Items;
        Assert.Equal(corrupted, Assert.Single(firstEfforts).ActivityId);
        var secondEfforts = (await fixture.SegmentReader.GetEffortsAsync(second, secondSegment, new(), new()))!.Items;
        Assert.Equal(transfer, Assert.Single(secondEfforts).ActivityId);
    }

    private sealed class PausePublication : DbCommandInterceptor
    {
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool SecondReadFinished { get; private set; }

        public override InterceptionResult DataReaderDisposing(DbCommand command,
            DataReaderDisposingEventData eventData, InterceptionResult result)
        {
            if (Paused.Task.IsCompleted && command.CommandText.Contains("JOIN \"ActivityStreams\"", StringComparison.Ordinal))
                SecondReadFinished = true;
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("DELETE FROM \"StatisticSnapshots\"", StringComparison.Ordinal) &&
                Paused.TrySetResult())
                await Resume.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private sealed class PauseActivityRead : DbCommandInterceptor
    {
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"Activities\"", StringComparison.Ordinal) &&
                command.CommandText.Contains("JOIN \"ActivityStreams\"", StringComparison.Ordinal) &&
                Paused.TrySetResult())
                await Resume.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private static readonly IReadOnlyList<TrackPoint> Points = TestSupport.Track();
        private readonly string _directory;
        private readonly string _connectionString;
        public FactoryImpl Factory { get; }
        public OwnerMutationLock MutationLock { get; } = new();
        public StatisticsService Statistics => new(Factory);
        public SegmentService Segments => new(Factory, new SegmentMatcher(), MutationLock);
        public SegmentReadService SegmentReader => new(Factory);

        private Fixture(string directory, string connectionString)
        {
            _directory = directory;
            _connectionString = connectionString;
            Factory = new(connectionString);
        }

        public static async Task<Fixture> CreateAsync(bool installProjectors = true)
        {
            var directory = TestSupport.NewDirectory();
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, "projections.db"),
                Pooling = false,
                ForeignKeys = true,
                DefaultTimeout = 5
            }.ToString();
            var fixture = new Fixture(directory, connectionString);
            await using (var db = fixture.Factory.CreateDbContext())
            {
                await db.Database.EnsureCreatedAsync();
                await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL");
            }
            if (installProjectors) await fixture.InstallProjectorsAsync();
            return fixture;
        }

        public async Task InstallProjectorsAsync()
        {
            await using var db = Factory.CreateDbContext();
            await ProjectionVersions.EnsureAsync(db, CancellationToken.None);
        }

        public FactoryImpl CreateFactory(DbCommandInterceptor interceptor) => new(_connectionString, interceptor);

        public async Task<Guid> AddOwnerAsync(string name)
        {
            await using var db = Factory.CreateDbContext();
            var owner = new OwnerProfile { DisplayName = name, TimeZoneId = "UTC" };
            db.Owners.Add(owner);
            await db.SaveChangesAsync();
            return owner.Id;
        }

        public async Task<Guid> AddActivityAsync(Guid owner, double distance)
        {
            await using var db = Factory.CreateDbContext();
            var bounds = GeometryCodec.Bounds(Points);
            var activity = new Core.Domain.Activity
            {
                OwnerId = owner,
                Title = "Test activity",
                Sport = SportKind.Cycling,
                NaturalFingerprint = Guid.NewGuid().ToString("N"),
                StartTimeUtc = Points[0].Timestamp!.Value,
                MovingTimeSeconds = 29,
                ElapsedTimeSeconds = 29,
                DistanceMeters = distance,
                HasGps = true,
                MinLatitude = bounds.MinLat,
                MinLongitude = bounds.MinLon,
                MaxLatitude = bounds.MaxLat,
                MaxLongitude = bounds.MaxLon,
                Stream = new ActivityStream { OwnerId = owner, CompressedPayload = TrackCodec.Encode(Points), PointCount = Points.Count }
            };
            db.Activities.Add(activity);
            await db.SaveChangesAsync();
            return activity.Id;
        }

        public Task<Guid> AddSegmentAsync(Guid owner) =>
            Segments.CreateAsync(new(owner, "Test segment", SportKind.Cycling, Points.Skip(5).Take(20).ToArray()));

        public StatisticsRepairWorker NewWorker() => new(Factory, Statistics, NullLogger<StatisticsRepairWorker>.Instance, Segments);

        public Task<ReadRecordOverview> ReadRecordsAsync(Guid owner) =>
            new StatisticsReadService(Factory).ReadOverviewAsync(new(owner, SportKind.Cycling));

        public ValueTask DisposeAsync()
        {
            MutationLock.Dispose();
            Directory.Delete(_directory, recursive: true);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FactoryImpl(string connectionString, DbCommandInterceptor? interceptor = null)
        : IDbContextFactory<ExplorerDbContext>
    {
        public ExplorerDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ExplorerDbContext>().UseSqlite(connectionString);
            if (interceptor is not null) options.AddInterceptors(interceptor);
            return new ExplorerDbContext(options.Options);
        }
    }
}
