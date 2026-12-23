using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ActivityExplorer.Core.Contracts;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActivityExplorer.Infrastructure.Services;

public sealed class RecapService(
    IDbContextFactory<ExplorerDbContext> contextFactory, TimeProvider clock, ILogger<RecapService> logger) : IRecapService
{
    private sealed record GeometryVersion(Guid ActivityId, string Version);
    private sealed record CachedPlan(int Year, string Fingerprint, string Plan, string Checksum);

    public async Task<long> GetRevisionAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await McpLibraryRevision.ReadAsync(db, cancellationToken);
    }

    public async Task<RecapArchive> OpenAsync(Guid ownerId, int? year = null, bool includeCovers = false, CancellationToken cancellationToken = default)
    {
        // An import can commit between taking the snapshot and publishing. Retry once
        // without starving playback during a long-running batch.
        var archive = await ReadAsync(ownerId, year, includeCovers, cancellationToken);
        return archive.UpdateAvailable ? await ReadAsync(ownerId, year, includeCovers, cancellationToken) : archive;
    }

    private async Task<RecapArchive> ReadAsync(Guid ownerId, int? year, bool includeCovers, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        long revision;
        DateOnly today;
        string timeZone;
        RecapActivity[] inputs;
        Dictionary<int, CachedPlan>? cache;
        Dictionary<Guid, string> versions;
        await using (var snapshot = await ReadSnapshot.BeginAsync(db, cancellationToken))
        {
            revision = await McpLibraryRevision.ReadAsync(db, cancellationToken);
            var profile = await db.Owners.AsNoTracking().Where(p => p.Id == ownerId)
                .Select(p => new { p.DisplayName, p.TimeZoneId }).SingleOrDefaultAsync(cancellationToken)
                ?? throw new ArgumentException("Choose a profile to see its recap.", nameof(ownerId));
            var zone = ReportingTimeZone.Resolve(profile.TimeZoneId);
            timeZone = zone.Id;
            var now = clock.GetUtcNow();
            today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var through = RecapArchive.IsOpen(today.Year, today) ? today : new DateOnly(today.Year - 1, 12, 31);
            var period = ReportingDates.Resolve(new(ReportingPreset.Custom, null, through), ownerId, profile.DisplayName, timeZone, now);
            // Route matching runs on a miss. A hit can redraw up to two selected paths.
            var source = db.Activities.AsNoTracking().Where(a => a.OwnerId == ownerId);
            var data = await ReportingDateQuery.Apply(source, [period]).OrderBy(a => a.StartTimeUtc).ThenBy(a => a.Id)
                .Select(a => new { a.Id, a.StartTimeUtc, a.Sport, a.DistanceMeters, a.MovingTimeSeconds, a.ElevationGainMeters, a.IsIndoor, a.HasGps })
                .ToArrayAsync(cancellationToken);
            inputs = data.Select(a => new RecapActivity(a.Id, TimeZoneInfo.ConvertTime(a.StartTimeUtc, zone),
                a.Sport, a.DistanceMeters, a.MovingTimeSeconds, a.ElevationGainMeters)
            { IsIndoor = a.IsIndoor, HasGps = a.HasGps }).ToArray();
            cache = await ReadCacheAsync(db, ownerId, cancellationToken);

            // Old activities start without a token. Geometry replacements get a new token even
            // when the replacement has the same length and every summary field is unchanged.
            versions = await db.Database.SqlQuery<GeometryVersion>($"""
                SELECT "Id" AS ActivityId, "RecapGeometryVersion" AS Version FROM "Activities"
                WHERE "OwnerId" = {ownerId} AND "RecapGeometryVersion" IS NOT NULL
                """).ToDictionaryAsync(v => v.ActivityId, v => v.Version, cancellationToken);

            await snapshot.CommitAsync(cancellationToken);
        }

        var repair = cache == null;
        cache ??= [];
        var pending = new List<CachedPlan>();
        var groups = inputs.GroupBy(a => a.Start.Year).OrderBy(g => g.Key).ToArray();
        var byYear = groups.ToDictionary(g => g.Key, g => g.ToArray());
        var years = groups.Select(g => g.Key).Reverse().ToList();
        if (RecapArchive.IsOpen(today.Year, today) && !years.Contains(today.Year)) years.Insert(0, today.Year);
        var selected = year.HasValue && years.Contains(year.Value) ? year.Value : years.FirstOrDefault(today.Year);
        var archive = new RecapArchive(ownerId, timeZone, today, [.. years], selected, revision, [], null, null, false);
        var history = new RecapHistory();
        var covers = new List<RecapCover>();
        var earlierEditions = new List<RecapEdition>();
        RecapPredecessor? previous = null;
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var activities = byYear[group.Key];
            var connections = RecapPlanner.Connections(activities, byYear.GetValueOrDefault(group.Key - 1) ?? [],
                byYear.GetValueOrDefault(group.Key + 1) ?? []);
            var geometry = activities.Where(RecapRoutes.Eligible).Select(a => versions.GetValueOrDefault(a.Id));
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { RecapPlanner.Version, ownerId, group.Key, timeZone, activities, history, previous, geometry, connections });
            var fingerprint = Convert.ToHexString(SHA256.HashData(bytes));
            var plan = Restore(cache.GetValueOrDefault(group.Key), fingerprint, activities.Length);
            if (group.Key == selected && plan?.Stops.Concat(plan.Bonus).FirstOrDefault(s => s.Route != null)?.Route is { } saved)
            {
                var route = await RecapRoutes.RestoreAsync(db, ownerId, activities, saved, revision, cancellationToken);
                plan = route == null ? null : WithRoute(plan, route);
            }
            var reused = plan != null;
            if (plan == null)
            {
                var route = await RecapRoutes.BuildAsync(db, ownerId, activities, revision, cancellationToken);
                plan = RecapPlanner.Build(activities, history, previous, route, connections);
                // The two outlines that answer the distance puzzle should be those
                // exact rides, even when the matched group has many other examples.
                if (route is { Shown.Length: 2 } && plan.Stops.Any(s => s.Kind == "trace") &&
                    plan.Stops.FirstOrDefault(s => s.Kind == "twins") is { } pair &&
                    pair.Indexes.All(route.Indexes.Contains) && !pair.Indexes.All(route.Shown.Contains))
                {
                    var linked = route with { Shown = pair.Indexes, Paths = [] };
                    route = group.Key == selected
                        ? await RecapRoutes.RestoreAsync(db, ownerId, activities, linked, revision, cancellationToken) ?? route
                        : linked;
                    plan = WithRoute(plan, route);
                }
                if (includeCovers || group.Key == selected)
                {
                    var json = JsonSerializer.Serialize(route == null ? plan : WithRoute(plan, route with { Paths = [] }));
                    pending.Add(new(group.Key, fingerprint, json, Checksum(fingerprint, json)));
                }
            }
            var published = RecapPlanner.Predecessor(plan);
            previous = plan.Shortlist ?? published;
            // Reconstruct presentation history from the same cached plans on every open.
            // No earlier activity lists or navigation state are needed for layout selection.
            if (group.Key < selected)
            {
                var cyclingRecord = history.Longest?.Sport == SportKind.Cycling &&
                    plan.Stops.Any(s => s.Kind == "far" && s.HasRecord && activities[s.Indexes[^1]].Sport == SportKind.Cycling);
                earlierEditions.Add(new(group.Key, plan.Cover.Motif, published.Kinds, cyclingRecord));
            }
            if (includeCovers || group.Key == selected) covers.Add(plan.Cover);
            if (group.Key == selected)
                archive = archive with
                {
                    Activities = activities,
                    Plan = plan,
                    Fingerprint = fingerprint,
                    Reused = reused,
                    Connections = connections,
                    EarlierRideRecords = plan.Stops.Any(s => s.Kind == "history") ? history.RideRecords : [],
                    // Plans on disk carry flags, never copies of earlier activity details.
                    PriorDistance = plan.Stops.Any(s => s.HasRecord && s.Kind is "far" or "duo") ? history.Longest : null,
                    PriorAscent = plan.Stops.Any(s => s.HasRecord && s.Kind == "ridge") ? history.Highest : null
                };
            if (!includeCovers && group.Key >= selected) break;
            history = history.Including(activities, plan);
        }
        archive = archive with { Covers = [.. covers.OrderByDescending(c => c.Year)], EarlierEditions = [.. earlierEditions] };
        var obsolete = cache.Keys.Except(groups.Select(g => g.Key)).ToArray();

        // Publishing outside the read transaction avoids holding the writer lock during
        // scoring. A concurrent import or profile change invalidates the conditional write.
        try
        {
            if (repair) await RecapStorage.RepairAsync(db, cancellationToken);
            foreach (var removed in obsolete)
                await db.Database.ExecuteSqlAsync($"""
                    DELETE FROM "YearlyRecaps" WHERE "OwnerId" = {ownerId} AND "Year" = {removed}
                    AND (SELECT "Revision" FROM "McpLibraryRevision" WHERE "Id" = 1) = {archive.Revision}
                    """, cancellationToken);
            foreach (var entry in pending)
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT OR REPLACE INTO "YearlyRecaps" ("OwnerId", "Year", "Fingerprint", "Plan", "Checksum")
                    SELECT {ownerId}, {entry.Year}, {entry.Fingerprint}, {entry.Plan}, {entry.Checksum}
                    WHERE (SELECT "Revision" FROM "McpLibraryRevision" WHERE "Id" = 1) = {archive.Revision}
                    """, cancellationToken);
            }
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(exception, "Could not persist the yearly recap. The current view is still available.");
        }
        var revisionNow = await McpLibraryRevision.ReadAsync(db, cancellationToken);
        return archive with { UpdateAvailable = revisionNow != archive.Revision };
    }

    private async Task<Dictionary<int, CachedPlan>?> ReadCacheAsync(ExplorerDbContext db, Guid ownerId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.Database.SqlQuery<CachedPlan>($"""
                SELECT y."Year", y."Fingerprint", y."Plan", y."Checksum" FROM "YearlyRecaps" y
                WHERE y."OwnerId" = {ownerId} AND y."Format" = 2
                """).ToDictionaryAsync(c => c.Year, cancellationToken);
        }
        catch (Exception exception) when (exception is SqliteException or ArgumentException or InvalidOperationException or InvalidCastException or OverflowException)
        {
            logger.LogWarning(exception, "Could not read the yearly recap cache. Rebuilding from activities.");
            return null;
        }
    }

    private static RecapPlan WithRoute(RecapPlan plan, RecapRoute route)
    {
        RecapStop[] Replace(RecapStop[] stops) =>
            stops.Select(s => s.Route == null ? s : s with { Route = route }).ToArray();
        return plan with { Stops = Replace(plan.Stops), Bonus = Replace(plan.Bonus) };
    }

    private RecapPlan? Restore(CachedPlan? cached, string fingerprint, int count)
    {
        if (cached == null || cached.Fingerprint != fingerprint || cached.Checksum != Checksum(fingerprint, cached.Plan))
            return null;
        try
        {
            var plan = JsonSerializer.Deserialize<RecapPlan>(cached.Plan);
            bool Valid(int index) => index >= 0 && index < count;
            if (plan is not
                {
                    Cover: not null, All: not null, Months.Length: 12, Sports.Length: 4, Bands: not null,
                    Stops: not null, Bonus: not null, Choices: not null, Alternatives: not null
                } ||
                plan.Cover.Year != cached.Year || plan.All.Count != count) return null;
            foreach (var stop in plan.Stops.Concat(plan.Bonus))
            {
                if (stop?.Indexes == null || string.IsNullOrEmpty(stop.Kind) ||
                    stop.Kind != "daylight" && stop.Indexes.Length == 0 || !stop.Indexes.All(Valid) ||
                    stop.AnchorIndex is int index && !Valid(index)) return null;
                if (stop.Kind == "trace" && (stop.Route is not { Shown.Length: 1 or 2, Paths.Length: 0, Indexes: not null } route ||
                    !route.Indexes.SequenceEqual(stop.Indexes) || !route.Shown.All(route.Indexes.Contains) ||
                    route.Shown.Distinct().Count() != route.Shown.Length)) return null;
                if (stop.Kind != "trace" && stop.Route != null) return null;
            }
            return plan;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Could not decode the saved recap. Rebuilding from activities.");
            return null;
        }
    }

    private static string Checksum(string fingerprint, string plan) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint + plan)));
}
