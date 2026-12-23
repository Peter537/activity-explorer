using System.Linq.Expressions;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace ActivityExplorer.Infrastructure.Services;

internal static class ReportingDateQuery
{
    public static ReportingDateSelection Selection(ReportingPreset? preset, DateOnly? from, DateOnly? to) =>
        new(preset ?? (from.HasValue || to.HasValue ? ReportingPreset.Custom : ReportingPreset.AllTime), from, to);

    public static async Task<IReadOnlyList<ResolvedOwnerPeriod>> ResolveAsync(
        ExplorerDbContext db, Guid? ownerId, ReportingDateSelection selection, DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        ReportingDates.Validate(selection);
        var owners = await db.Owners.AsNoTracking().Where(x => !ownerId.HasValue || x.Id == ownerId)
            .OrderBy(x => x.DisplayName).Select(x => new { x.Id, x.DisplayName, x.TimeZoneId })
            .ToArrayAsync(cancellationToken);
        return owners.Select(owner =>
        {
            try { return ReportingDates.Resolve(selection, owner.Id, owner.DisplayName, owner.TimeZoneId, asOfUtc); }
            catch (InvalidOperationException exception)
            {
                throw new ArgumentException($"The reporting timezone for {owner.DisplayName} is unavailable. Choose a valid timezone in Profiles.", exception);
            }
        }).ToArray();
    }

    public static IQueryable<Activity> Apply(IQueryable<Activity> query, IReadOnlyList<ResolvedOwnerPeriod> periods) =>
        ApplyPeriods(query, periods, nameof(Activity.OwnerId), nameof(Activity.StartTimeUtc));

    public static IQueryable<ImportBatch> ApplyImports(IQueryable<ImportBatch> query, IReadOnlyList<ResolvedOwnerPeriod> periods) =>
        ApplyPeriods(query, periods, nameof(ImportBatch.OwnerId), nameof(ImportBatch.CreatedAtUtc));

    private static IQueryable<T> ApplyPeriods<T>(IQueryable<T> query, IReadOnlyList<ResolvedOwnerPeriod> periods,
        string ownerProperty, string dateProperty)
    {
        var activity = Expression.Parameter(typeof(T), "row");
        Expression predicate = Expression.Constant(false);
        foreach (var group in periods.GroupBy(x => (x.FromUtc, x.ToUtc)))
        {
            var owners = group.Select(x => x.OwnerId).ToArray();
            Expression member = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)],
                Parameter(owners), Expression.Property(activity, ownerProperty));
            if (group.Key.FromUtc is { } from)
                member = Expression.AndAlso(member, Expression.GreaterThanOrEqual(
                    Expression.Property(activity, dateProperty), Parameter(from)));
            if (group.Key.ToUtc is { } to)
                member = Expression.AndAlso(member, Expression.LessThan(
                    Expression.Property(activity, dateProperty), Parameter(to)));
            predicate = Expression.OrElse(predicate, member);
        }
        return query.Where(Expression.Lambda<Func<T, bool>>(predicate, activity));
    }

    // Let EF bind each group's values as query parameters, just like captured locals
    // in a Where lambda. Changing the date or profile then reuses the query shape.
    private static Expression Parameter<T>(T value)
    {
        Expression<Func<T>> captured = () => value;
        return captured.Body;
    }
}
