using System.Text.Json;
using ActivityExplorer.Core.Contracts;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure;
using ActivityExplorer.Infrastructure.Processing;
using ActivityExplorer.Infrastructure.Storage;
using ActivityExplorer.Web.Components.Recap;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActivityExplorer.Tests;

public sealed class RecapTests
{
    [Fact]
    public async Task Gate_and_year_boundaries_use_the_profile_calendar_including_December_31()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 14, 22, 59, 59, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var owner = new OwnerProfile { DisplayName = "Local", TimeZoneId = "Europe/Copenhagen" };
        db.Add(owner);
        db.AddRange(Ride(owner.Id, new(2025, 12, 31, 22, 59, 59, TimeSpan.Zero)),
            Ride(owner.Id, new(2025, 12, 31, 23, 0, 0, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        var service = services.GetRequiredService<IRecapService>();
        var before = await service.OpenAsync(owner.Id, 2026);
        Assert.False(before.CurrentYearOpen);
        Assert.Equal([2025], before.Years);
        Assert.Equal(2025, before.Year);
        Assert.Single(before.Activities);

        clock.Now = clock.Now.AddSeconds(1);
        var opened = await service.OpenAsync(owner.Id);
        Assert.True(opened.CurrentYearOpen);
        Assert.Equal([2026, 2025], opened.Years);
        Assert.Equal(2026, opened.Year);
        Assert.Equal(1, Assert.Single(opened.Activities).Start.DayOfYear);
        Assert.Equal("first", Assert.Single(opened.Plan!.Stops).Kind);

        db.AddRange(Ride(owner.Id, new(2026, 12, 31, 22, 59, 59, TimeSpan.Zero)),
            Ride(owner.Id, new(2026, 12, 31, 23, 0, 0, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        Assert.True((await service.OpenAsync(owner.Id)).Reused); // Future dates are not part of today.
        clock.Now = new(2026, 12, 31, 22, 59, 59, TimeSpan.Zero);
        var updated = await service.OpenAsync(owner.Id);
        Assert.False(updated.Reused);
        Assert.Equal(2, updated.Plan!.All.Count);
        Assert.Equal(31, updated.Activities[^1].Start.Day);
        clock.Now = clock.Now.AddSeconds(1);
        var january = await service.OpenAsync(owner.Id);
        Assert.False(january.CurrentYearOpen);
        Assert.Equal(2026, january.Year);
        Assert.True(january.Reused);
        Assert.Equal([2026, 2025], january.Years);
    }

    [Fact]
    public async Task Cache_survives_restart_and_rechecks_ids_metrics_sports_times_zone_and_ownership()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero) };
        var first = new OwnerProfile { DisplayName = "One", TimeZoneId = "UTC" };
        var second = new OwnerProfile { DisplayName = "Two", TimeZoneId = "UTC" };
        var activity = Ride(first.Id, clock.Now.AddDays(-4));
        string? original;
        await using (var setup = await CreateAsync(clock))
        {
            await using var db = await setup.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
            db.AddRange(first, second, activity, Ride(first.Id, clock.Now.AddYears(-1)));
            await db.SaveChangesAsync();
            var service = setup.GetRequiredService<IRecapService>();
            var revision = await service.GetRevisionAsync();
            var fresh = await service.OpenAsync(first.Id);
            Assert.False(fresh.Reused);
            original = fresh.Fingerprint;
            Assert.Equal(revision, await service.GetRevisionAsync());
            Assert.Null((await service.OpenAsync(second.Id)).Plan);
            Assert.False((await service.OpenAsync(first.Id, 2025)).Reused);
        }
        SqliteConnection.ClearAllPools();
        await using var services = await CreateAsync(clock);
        var recaps = services.GetRequiredService<IRecapService>();
        await using var context = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var cached = await recaps.OpenAsync(first.Id);
        Assert.True(cached.Reused);
        Assert.Equal(original, cached.Fingerprint);
        await context.Database.ExecuteSqlRawAsync("UPDATE YearlyRecaps SET Plan = 'broken' WHERE Year = 2026");
        Assert.False((await recaps.OpenAsync(first.Id)).Reused);
        context.Remove(activity);
        var replacement = Ride(first.Id, activity.StartTimeUtc);
        context.Add(replacement);
        await context.SaveChangesAsync();
        var changed = await recaps.OpenAsync(first.Id);
        Assert.False(changed.Reused);
        Assert.NotEqual(original, changed.Fingerprint);
        Assert.Equal(cached.Plan!.All, changed.Plan!.All);
        Assert.Equal(replacement.Id, Assert.Single(changed.Activities).Id);
        Assert.True((await recaps.OpenAsync(first.Id, 2025)).Reused);

        async Task ExpectRebuildAsync()
        {
            await context.SaveChangesAsync();
            Assert.False((await recaps.OpenAsync(first.Id)).Reused);
            Assert.True((await recaps.OpenAsync(first.Id)).Reused);
        }

        replacement.DistanceMeters += .0001;
        await ExpectRebuildAsync();
        replacement.ElevationGainMeters++;
        await ExpectRebuildAsync();
        replacement.MovingTimeSeconds++;
        await ExpectRebuildAsync();
        replacement.Sport = SportKind.Rowing;
        await ExpectRebuildAsync();
        replacement.StartTimeUtc = replacement.StartTimeUtc.AddTicks(1);
        await ExpectRebuildAsync();
        var owner = await context.Owners.SingleAsync(x => x.Id == first.Id);
        owner.TimeZoneId = "Europe/Copenhagen";
        await ExpectRebuildAsync();
        replacement.OwnerId = second.Id;
        await context.SaveChangesAsync();
        Assert.False((await recaps.OpenAsync(first.Id, 2025)).Reused); // Timezone changed.
        Assert.Equal(0, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM YearlyRecaps WHERE Year=2026").SingleAsync());
        Assert.Null((await recaps.OpenAsync(first.Id)).Plan);
        Assert.Equal(replacement.Id, Assert.Single((await recaps.OpenAsync(second.Id)).Activities).Id);
        Assert.Equal(1, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM YearlyRecaps WHERE Year=2026").SingleAsync());
        context.Remove(replacement);
        context.Remove(second);
        await context.SaveChangesAsync();
        Assert.Equal(0, await context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM YearlyRecaps WHERE Year=2026").SingleAsync());
    }

    [Fact]
    public async Task Earlier_years_rebuild_after_backfills_even_if_the_cache_is_unavailable()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var owner = new OwnerProfile { DisplayName = "Archive", TimeZoneId = "UTC" };
        var service = services.GetRequiredService<IRecapService>();
        db.Add(owner);
        db.Add(Ride(owner.Id, clock.Now));
        await db.SaveChangesAsync();
        var locked = await service.OpenAsync(owner.Id);
        Assert.Empty(locked.Years);
        Assert.Null(locked.Plan);
        db.Add(Ride(owner.Id, clock.Now.AddYears(-2)));
        await db.SaveChangesAsync();
        Assert.Equal(2024, (await service.OpenAsync(owner.Id)).Year);
        Assert.True((await service.OpenAsync(owner.Id)).Reused);
        db.Add(Ride(owner.Id, new(2024, 12, 31, 23, 59, 59, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        var updated = await service.OpenAsync(owner.Id, 2024);
        Assert.False(updated.Reused);
        Assert.Equal(2, updated.Plan!.All.Count);
        await db.Database.ExecuteSqlRawAsync("DROP TABLE YearlyRecaps");
        var uncached = await service.OpenAsync(owner.Id, 2024);
        Assert.False(uncached.Reused);
        Assert.Equal(updated.Plan.All, uncached.Plan!.All);
        Assert.True((await service.OpenAsync(owner.Id, 2024)).Reused);
        await db.Database.ExecuteSqlRawAsync("DROP TABLE YearlyRecaps; CREATE TABLE YearlyRecaps (Dummy TEXT)");
        Assert.False((await service.OpenAsync(owner.Id, 2024)).Reused);
        Assert.True((await service.OpenAsync(owner.Id, 2024)).Reused);
    }

    [Fact]
    public void Leap_year_uses_all_days_bounded_evidence_and_an_hourly_partition()
    {
        var rows = Enumerable.Range(0, 366).Select(i => new RecapActivity(Guid.NewGuid(),
            new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(i).AddHours(i % 24),
            SportKind.Walking, 5000, 1200, 0)).ToArray();
        var plan = RecapPlanner.Build(rows);
        Assert.Equal(366, plan.All.Days);
        Assert.Equal(29, plan.Months[1].Days);
        Assert.Equal(366 * 1200, plan.All.Seconds);
        Assert.Equal(366, plan.Bands.Sum(b => b.HourCounts.Sum()));
        Assert.Equal(24, plan.Bands.Sum(b => b.HourCounts.Length));
        Assert.Single(plan.Stops, stop => stop.Kind == "daylight");
        Assert.Equal(7, Assert.Single(plan.Stops, stop => stop.Kind == "streak").Indexes.Length);
        Assert.All(plan.Stops, stop => Assert.True(stop.Indexes.Length < 366));
    }

    [Fact]
    public void Repeated_distances_use_the_displayed_kilometre_and_ties_prefer_a_monthly_shift()
    {
        static RecapActivity RideOn(int month, int day, double metres) =>
            new(Guid.NewGuid(), new(2025, month, day, 9, 0, 0, TimeSpan.Zero), SportKind.Cycling, metres, 60, 0);

        var shortRun = Enumerable.Range(1, 6).Select(i => RideOn(1, i, i == 1 ? 50500 : 50000))
            .Append(RideOn(5, 1, 900)).ToArray();
        Assert.DoesNotContain(RecapPlanner.Build(shortRun).Stops, s => s.Kind == "repeat");
        var shift = Enumerable.Range(1, 7).Select(i => RideOn(1, i, 1000))
            .Concat(Enumerable.Range(1, 18).Select(i => RideOn(2, i, 4000)))
            .Append(RideOn(3, 5, 250)).ToArray();
        var plan = RecapPlanner.Build(shift);
        Assert.Contains(plan.Stops, s => s.Kind == "change" && s.LeftMedian == 1000 && s.RightMedian == 4000);
        Assert.DoesNotContain(plan.Stops, s => s.Kind == "repeat");
    }

    private static RecapActivity Start(int month, int day, int hour = 9, double metres = 5000) =>
        new(Guid.NewGuid(), new(2023, month, day, hour, 0, 0, TimeSpan.FromHours(1)), SportKind.Cycling, metres, 900, 0);

    [Fact]
    public void Empty_recordings_are_summary_only_and_do_not_shift_story_indexes()
    {
        var empty = Start(1, 1, 0, 0) with { Seconds = 0 };
        var ride = Start(1, 1, 12);
        var plan = RecapPlanner.Build([empty, ride, Start(2, 1, 16), Start(3, 5, 14)]);
        Assert.Equal(4, plan.All.Count);
        Assert.Equal(2, plan.Months[0].Count);
        Assert.Equal(1, plan.Doubles);
        Assert.Equal(4, plan.Bands.Sum(b => b.HourCounts.Sum()));
        Assert.Equal(3, plan.HighlightBands!.Sum(b => b.HourCounts.Sum()));
        Assert.DoesNotContain(plan.Stops, stop => stop.Kind == "stack" || stop.Indexes.Contains(0));
        Assert.Empty(RecapPlanner.Build([empty]).Stops);
        Assert.Equal([1], Assert.Single(RecapPlanner.Build([empty, ride]).Stops).Indexes);

        var shortRide = Start(1, 1, 13, 0) with { Seconds = 1 };
        var climb = Start(1, 1, 14, 0) with { Seconds = 0, Up = 1 };
        var valid = RecapPlanner.Build([empty, ride, shortRide, climb, Start(3, 5, 14)]);
        Assert.Equal([1, 2, 3], Assert.Single(valid.Stops, s => s.Kind == "stack").Indexes);
    }

    [Fact]
    public void Weekend_starts_use_one_per_date_and_require_consecutive_weeks_in_the_same_period()
    {
        var rows = Enumerable.Range(0, 8).SelectMany(i =>
            new[] { Start(11, 4), Start(11, 4, 10) }.Select(a => a with { Start = a.Start.AddDays(7 * i) })).ToArray();
        var plan = RecapPlanner.Build(rows);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => i * 2),
            Assert.Single(plan.Stops, s => s.Kind == "weekend").Indexes);
        Assert.DoesNotContain(plan.Stops, s => s.Kind == "weekday");
        var onlySaturdays = rows.Where(r => r.Start.Hour == 9).ToArray();
        Assert.Equal(8, Assert.Single(RecapPlanner.Build(onlySaturdays).Stops, s => s.Kind == "weekend").Indexes.Length);
        rows[6] = rows[6] with { Start = rows[6].Start.AddHours(5) };
        rows[7] = rows[7] with { Start = rows[7].Start.AddHours(5) };
        Assert.DoesNotContain(RecapPlanner.Build(rows).Stops, s => s.Kind == "weekend");
    }

    [Fact]
    public void Daylight_requires_a_supported_local_morning_shift_and_retains_all_hours()
    {
        var rows = Enumerable.Range(1, 12).SelectMany(m => Enumerable.Range(1, 6)
            .Select(d => Start(m, d, m is >= 6 and <= 8 ? 11 : 12))).ToArray();
        var plan = RecapPlanner.Build(rows);
        var daylight = Assert.Single(plan.Stops, s => s.Kind == "daylight");
        Assert.Equal(6, daylight.SeasonStartMonth);
        Assert.Equal(0, daylight.FeaturedHour);
        Assert.Equal(18, plan.Bands[0].HourCounts[11]);
        Assert.Equal(54, plan.Bands[1].HourCounts[0]);
        var evenings = new[] { Start(12, 12, 19), Start(12, 13, 19) }.Select(r => r with { Sport = SportKind.Walking });
        var mixed = RecapPlanner.Build([.. rows, .. evenings]);
        Assert.Equal(6, Assert.Single(mixed.Stops, s => s.Kind == "daylight").SeasonStartMonth);
        var sparse = rows.Where(a => a.Start.Day == 1 || a.Start.Hour == 12).ToArray();
        Assert.Null(Assert.Single(RecapPlanner.Build(sparse).Stops, s => s.Kind == "daylight").SeasonStartMonth);
    }

    [Fact]
    public void A_split_shows_both_groups_instead_of_a_median_inside_the_gap()
    {
        var rows = Enumerable.Range(1, 8).Select(i => Start(4, i, metres: 1000))
            .Concat(Enumerable.Range(1, 18).Select(i => Start(5, i, 8 + i % 6, i % 2 == 0 ? 1900 : 9500)))
            .Append(Start(8, 24)).ToArray();
        var plan = RecapPlanner.Build(rows);
        var split = Assert.Single(plan.Stops, s => s.Kind == "split");
        Assert.Equal(1900, split.SplitAtMetres);
        Assert.Equal(Enumerable.Range(8, 18), split.Indexes);
        Assert.DoesNotContain(plan.Stops, s => s.Kind == "change");
        var timed = rows.Append(Start(5, 23, metres: 0)).OrderBy(r => r.Start).ToArray();
        var withTimed = RecapPlanner.Build(timed);
        Assert.Equal(timed.Length, withTimed.All.Count);
        Assert.Equal(split.Indexes, Assert.Single(withTimed.Stops, s => s.Kind == "split").Indexes);
        Assert.Contains(RecapPlanner.Build(rows[8..^1]).Stops, s => s.Kind == "split");
        var outlier = rows.Select((r, i) => r with { Metres = i == 9 ? 9500 : 1900 }).ToArray();
        Assert.DoesNotContain(RecapPlanner.Build(outlier).Stops, s => s.Kind == "split");
    }

    [Fact]
    public void Varied_years_pick_different_stories_with_stable_order_and_no_duplicate_end_days()
    {
        var random = new Random(19707);
        var stories = new HashSet<string>();
        for (var n = 1; n <= 90; n++)
        {
            var rows = Enumerable.Range(0, n * 2).Select(_ => new RecapActivity(Guid.NewGuid(),
                new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(random.Next(366 * 1440)),
                (SportKind)random.Next(1, 5), random.Next(150000), random.Next(7200), random.Next(1100)))
                .OrderBy(a => a.Start).ToArray();
            var plan = RecapPlanner.Build(rows);
            Assert.InRange(plan.Stops.Length, n >= 40 ? 6 : 1, 9);
            var dates = plan.Stops.Where(s => s.Kind != "daylight").Select(s => rows[s.Indexes[^1]].Start.Date).ToArray();
            Assert.Equal(dates.Distinct().Order(), dates);
            Assert.Equal(plan.Stops.Select(s => s.Kind), RecapPlanner.Build(rows).Stops.Select(s => s.Kind));
            Assert.Equal(rows.Length, plan.Sports.Sum(s => s.Count));
            Assert.Equal(rows.Length, plan.Months.Sum(s => s.Count));
            stories.UnionWith(plan.Stops.Select(s => s.Kind));
        }
        Assert.True(stories.Count > 10);
    }

    [Fact]
    public async Task Shelf_reuses_plans_and_rechecks_prior_records_only_for_the_selected_profile()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var owner = new OwnerProfile { DisplayName = "History", TimeZoneId = "Europe/Copenhagen" };
        var other = new OwnerProfile { DisplayName = "Separate", TimeZoneId = "UTC" };
        var previous = Ride(owner.Id, new(2023, 12, 31, 23, 0, 0, TimeSpan.Zero));
        var best = Ride(owner.Id, new(2025, 6, 1, 13, 0, 0, TimeSpan.Zero));
        best.DistanceMeters = 45000;
        var unrelated = Ride(other.Id, previous.StartTimeUtc);
        unrelated.DistanceMeters = 90000;
        var locked = Ride(owner.Id, clock.Now);
        locked.DistanceMeters = 100000;
        db.AddRange(owner, other, previous, unrelated, locked, best, Ride(owner.Id, best.StartTimeUtc.AddDays(-4)));
        await db.SaveChangesAsync();
        var service = services.GetRequiredService<IRecapService>();
        var archive = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.Equal([2025, 2024], archive.Covers.Select(c => c.Year));
        Assert.Equal("far", archive.Covers[0].Motif);
        Assert.True(Assert.Single(archive.Plan!.Stops, s => s.Kind == "far").HasRecord);
        var record = archive.PriorDistance;
        Assert.Equal(previous.Id, record!.Id);
        Assert.Equal(2024, record.Start.Year);
        var saved = await db.Database.SqlQueryRaw<string>("SELECT Plan AS Value FROM YearlyRecaps WHERE Year=2025").SingleAsync();
        Assert.DoesNotContain(previous.Id.ToString(), saved, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(previous.Id, (await service.OpenAsync(owner.Id)).PriorDistance!.Id);
        var prior = await service.OpenAsync(owner.Id, 2024);
        Assert.True(prior.Reused);
        Assert.True((await service.OpenAsync(owner.Id, includeCovers: true)).Reused);

        var backfill = Ride(owner.Id, previous.StartTimeUtc.AddMonths(-1));
        backfill.DistanceMeters = 60000;
        db.Add(backfill);
        await db.SaveChangesAsync();
        var updated = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.False(updated.Reused);
        Assert.Equal(archive.Plan.All, updated.Plan!.All);
        Assert.DoesNotContain(updated.Plan.Stops, s => s.HasRecord);
        Assert.Null(updated.PriorDistance);
        Assert.NotEqual("far", updated.Covers[0].Motif);
        db.Remove(backfill);
        await db.SaveChangesAsync();
        var restored = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.False(restored.Reused);
        Assert.Equal(archive.Fingerprint, restored.Fingerprint);
        best.MovingTimeSeconds++;
        await db.SaveChangesAsync();
        var earlier = await service.OpenAsync(owner.Id, 2024, includeCovers: true);
        Assert.True(earlier.Reused);
        Assert.Empty(earlier.EarlierEditions);
        var edition = Assert.Single(restored.EarlierEditions);
        Assert.Equal(earlier.Year, edition.Year);
        Assert.Equal(earlier.Plan!.Cover.Motif, edition.Motif);
        Assert.Equal(RecapPlanner.Predecessor(earlier.Plan).Kinds, edition.Kinds);
        Assert.True(restored.SamePresentationAs(archive));
        Assert.False((restored with { UpdateAvailable = true }).SamePresentationAs(archive));
        Assert.False(restored.SamePresentationAs(restored with { EarlierEditions = [edition with { Kinds = ["week"] }] }));
        Assert.False(restored.SamePresentationAs(restored with { EarlierEditions = [edition with { CyclingRecord = true }] }));
        Assert.Equal(prior.Fingerprint, earlier.Fingerprint);
        clock.Now = clock.Now.AddDays(1);
        var opened = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.Equal([2026, 2025, 2024], opened.Covers.Select(c => c.Year));
        Assert.True(Assert.Single(opened.EarlierEditions, e => e.Year == 2025).CyclingRecord);
    }

    [Fact]
    public void Rolling_week_can_cross_fixed_blocks_and_december_finish_includes_the_last_day()
    {
        var rows = Enumerable.Range(1, 12).Select(i => Start(1, i) with
        {
            Seconds = i is >= 5 and <= 11 ? 3600 : 10,
            Metres = 1000 + i * 230
        }).Concat(Enumerable.Range(26, 6).Select(i => Start(12, i, metres: 10000))).ToArray();
        var plan = RecapPlanner.Build(rows);
        var week = Assert.Single(plan.Stops, s => s.Kind == "week");
        Assert.Equal(4, week.Offset);
        Assert.Equal(Enumerable.Range(4, 7), week.Indexes);
        var end = Assert.Single(plan.Stops, s => s.Kind == "finish");
        Assert.Equal(Enumerable.Range(12, 6), end.Indexes);
        Assert.Equal("finish", plan.Cover.Motif);
        Assert.DoesNotContain(RecapPlanner.Build(rows[..^1]).Stops, s => s.Kind == "finish");
    }

    [Fact]
    public void Story_selection_retains_the_first_pair_and_one_peak_per_qualifying_start()
    {
        var rows = new[] { Start(1, 1, metres: 405), Start(1, 2, metres: 45000) }
            .Concat(Enumerable.Range(1, 16).Select(i => Start(5, i, metres: 20000 + i * 800) with { Up = 999 + i }))
            .Append(Start(6, 5) with { Up = 999 }).ToArray();
        var plan = RecapPlanner.Build(rows);
        Assert.Equal("startPair", plan.Cover.Motif);
        Assert.Equal([0, 1], Assert.Single(plan.Stops, s => s.Kind == "startPair").Indexes);
        Assert.Equal(Enumerable.Range(2, 16), Assert.Single(plan.Stops, s => s.Kind == "ridge").Indexes);
        var prior = Start(1, 4) with { Start = Start(1, 4).Start.AddYears(-1), Up = 450 };
        var later = RecapPlanner.Build(rows, new RecapHistory().Including([prior]));
        Assert.Equal("ridge", later.Cover.Motif);
        Assert.DoesNotContain(later.Stops, s => s.Kind == "startPair");
        Assert.True(Assert.Single(later.Stops, s => s.Kind == "ridge").HasRecord);
        Assert.DoesNotContain(later.Alternatives, kind => later.Stops.Any(s => s.Kind == kind));
    }

    [Fact]
    public void Weekday_and_weekend_stories_combine_without_repeating_the_same_routine()
    {
        var weekdays = Enumerable.Range(1, 30).Select(i => Start(11, i, 7))
            .Where(a => a.Start.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(a => a with { Start = a.Start.AddMinutes(53) });
        var weekends = Enumerable.Range(0, 6).Select(i => Start(11, 4, 15) with
        {
            Start = Start(11, 4, 15).Start.AddDays(7 * i),
            Sport = SportKind.Walking
        });
        var rows = weekdays.Concat(weekends).OrderBy(a => a.Start).ToArray();
        var plan = RecapPlanner.Build(rows);
        var combined = Assert.Single(plan.Stops, s => s.Kind == "contrast");
        Assert.Equal("contrast", plan.Cover.Motif);
        Assert.Equal(470, combined.Minute);
        Assert.Equal(Enumerable.Range(0, rows.Length), combined.Indexes);
        Assert.DoesNotContain(plan.Stops, s => s.Kind is "routine" or "weekend");
        Assert.DoesNotContain(RecapPlanner.Build(rows.Select(a => a with { Sport = SportKind.Cycling }).ToArray()).Stops,
            s => s.Kind == "contrast");
    }

    [Fact]
    public void A_cycling_century_uses_earlier_rides_and_history_is_limited_to_two_stories()
    {
        var century = Start(1, 4, metres: 100000);
        var activities = new[] { century, Start(1, 8), Start(2, 1, metres: 135000) };
        var prior = Start(1, 5, metres: 125000) with { Start = Start(1, 5).Start.AddYears(-1), Sport = SportKind.Walking };
        var walkers = new RecapHistory().Including([prior]);
        var before = RecapPlanner.Build(activities, walkers);
        Assert.True(Assert.Single(before.Stops, s => s.Kind == "century").ArchiveFirst);
        var after = RecapPlanner.Build(activities, walkers.Including([prior with { Sport = SportKind.Cycling }]));
        Assert.False(Assert.Single(after.Stops, s => s.Kind == "century").ArchiveFirst);
        var rows = activities.Concat(new[] { Start(3, 10) with { Up = 1600 }, Start(4, 12) with { Up = 1300 },
            Start(8, 24) with { Sport = SportKind.Running }, Start(9, 10) with { Sport = SportKind.Running } }).ToArray();
        var crowded = RecapPlanner.Build(rows, walkers.Including([prior with { Up = 500 }]));
        Assert.Equal(2, crowded.Stops.Count(s => s.ArchiveFirst || s.HasRecord));
    }

    [Fact]
    public void A_shorter_supported_distance_run_beats_many_same_day_starts()
    {
        var rows = Enumerable.Range(1, 8).Select(i => Start(1, 1, i, 3000))
            .Concat(Enumerable.Range(1, 7).Select(i => Start(4, i, metres: 15000)))
            .Append(Start(5, 1)).ToArray();
        Assert.Equal(Enumerable.Range(8, 7), Assert.Single(RecapPlanner.Build(rows).Stops, s => s.Kind == "repeat").Indexes);
    }

    [Fact]
    public void Cycling_pairs_and_favourite_ranges_keep_original_indexes_and_use_unrounded_measurements()
    {
        var empty = Start(1, 1, metres: 0) with { Seconds = 0 };
        var first = Start(1, 2, metres: 24566.81) with { Seconds = 3941 };
        var second = Start(1, 3, metres: 24568.56) with { Seconds = 3934 };
        int[] distances = [23000, 23100, 23800, 24200, 24975, 25000, 32500, 8100];
        var others = distances.Select((d, i) => Start(2, i + 1, metres: d));
        var rides = new[] { empty, first, second }.Concat(others).ToArray();
        var plan = RecapPlanner.Build(rides);
        Assert.Equal("twins", plan.Cover.Motif);
        Assert.Equal([1, 2], Assert.Single(plan.Stops, s => s.Kind == "twins").Indexes);
        var cluster = Assert.Single(plan.Stops.Concat(plan.Bonus), s => s.Kind == "cluster");
        Assert.Equal(24, cluster.DistanceKm);
        Assert.Equal(Enumerable.Range(1, 7), cluster.Indexes);
        rides[2] = second with { Metres = first.Metres, Seconds = first.Seconds };
        Assert.Equal([1, 2], Assert.Single(RecapPlanner.Build(rides).Stops, s => s.Kind == "twins").Indexes);
        rides[2] = second with { IsIndoor = true };
        var changed = RecapPlanner.Build(rides);
        Assert.DoesNotContain(changed.Stops.Concat(changed.Bonus), s => s.Kind == "twins");
    }

    [Fact]
    public void Clockwork_and_terrain_compare_supported_separate_periods()
    {
        var early = Enumerable.Range(1, 8).Select(i => Start(8, i, 17, 35000 + 100 * i) with { Up = 170 });
        var late = Enumerable.Range(1, 8).Select(i => Start(11, i, 8, 20500 + 100 * i) with { Up = 185 });
        var rides = early.Concat(late).ToArray();
        var plan = RecapPlanner.Build(rides);
        var stories = plan.Stops.Concat(plan.Bonus).ToArray();
        Assert.Equal(8, Assert.Single(stories, s => s.Kind == "precise").GroupBoundary);
        Assert.Equal(8, Assert.Single(stories, s => s.Kind == "terrain").GroupBoundary);
        var midnight = rides.Select(r => r with
        {
            Start = r.Start.AddHours(-r.Start.Hour).AddMinutes(r.Start.Month == 8 ? 1439 : 1),
            IsIndoor = r.Start.Month == 11
        }).ToArray();
        var changed = RecapPlanner.Build(midnight);
        Assert.DoesNotContain(changed.Stops.Concat(changed.Bonus), s => s.Kind is "terrain" or "precise");
        var transition = Assert.Single(changed.Stops, s => s.Kind == "switching");
        Assert.Equal("switching", changed.Cover.Motif);
        Assert.Equal(8, transition.AnchorIndex);
        Assert.Equal(16, transition.Indexes.Length);
        var close = Enumerable.Range(1, 9).Select(i => Start(2, i, i <= 4 ? 8 : 11)).ToArray();
        close[4] = close[4] with { Start = close[4].Start.AddMinutes(-1) };
        var shortWindow = RecapPlanner.Build(close);
        Assert.Equal([0, 1, 2, 3, 5, 6, 7, 8], Assert.Single(shortWindow.Stops.Concat(shortWindow.Bonus),
            s => s.Kind == "precise").Indexes);
        Assert.DoesNotContain(changed.Stops, s => s.Kind == "gap");
    }

    [Fact]
    public void Daylight_grid_keeps_the_clock_and_requires_both_days_to_repeat()
    {
        var first = Start(1, 3, 16);
        int[] weekdays = [0, 2];
        var rides = Enumerable.Range(0, 6).SelectMany(i => weekdays.Select(d =>
            first with { Id = Guid.NewGuid(), Start = first.Start.AddDays(i * 7 + d), Metres = 16000 + i * 100 + d * 1000 }))
            .Append(Start(3, 5, 16)).Append(Start(4, 15, 9)).ToArray();
        var plan = RecapPlanner.Build(rides);
        var grid = Assert.Single(plan.Stops, s => s.Kind == "daylight");
        Assert.Equal(16, grid.GridHour);
        Assert.Equal(Enumerable.Range(0, 12), grid.Indexes);
        Assert.Equal(12, grid.FeaturedHour);
        Assert.Equal(13, plan.Bands.Single(b => b.From == 12).HourCounts[4]);
        Assert.Equal("matrix", plan.Cover.Motif);
        var sparse = rides.Take(8).Concat(rides.TakeLast(2)).ToArray();
        Assert.Null(Assert.Single(RecapPlanner.Build(sparse).Stops, s => s.Kind == "daylight").GridHour);
    }

    [Fact]
    public async Task Geometry_only_edits_rebuild_the_right_archive_and_preserve_local_route_alignment()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var recap = services.GetRequiredService<IRecapService>();
        var owner = new OwnerProfile { DisplayName = "GPS", TimeZoneId = "UTC" };
        var other = new OwnerProfile { DisplayName = "Other", TimeZoneId = "UTC" };
        var path = TestSupport.Track(201);
        var rides = Enumerable.Range(0, 8).Select(i =>
        {
            var a = Ride(owner.Id, clock.Now.AddDays(i - 20));
            a.IsIndoor = i >= 3;
            a.HasGps = true;
            a.DistanceMeters = 3150;
            a.GeometryWkb = GeometryCodec.ToWkb(i == 2 ? path.Reverse().ToArray() : path);
            return a;
        }).ToArray();
        var earlier = Ride(owner.Id, clock.Now.AddYears(-3));
        var unrelated = Ride(other.Id, clock.Now);
        db.AddRange(owner, other, earlier, unrelated);
        db.AddRange(rides);
        await db.SaveChangesAsync();

        static RecapRoute Drawing(RecapArchive archive)
        {
            var plan = archive.Plan!;
            return Assert.IsType<RecapRoute>(Assert.Single(plan.Stops.Concat(plan.Bonus), s => s.Kind == "trace").Route);
        }
        // A legacy activity key must resolve on both a cold match and a warm redraw.
        await db.Database.ExecuteSqlAsync($"UPDATE Activities SET Id=lower(Id) WHERE Id={rides[0].Id}");
        var original = await recap.OpenAsync(owner.Id, includeCovers: true);
        Assert.Equal(2023, original.Plan!.PreviousYear);
        var drawing = Drawing(original);
        Assert.Equal(3, drawing.GpsCount);
        Assert.Equal([0, 1, 2], drawing.Indexes);
        Assert.Equal([0, 2], drawing.Shown);
        Assert.Equal(2, drawing.Paths.Length);
        Assert.All(drawing.Paths, path => Assert.All(path, x => Assert.InRange(x, 10, 310)));
        Assert.Equal(drawing.Paths[0].Take(2), drawing.Paths[1].TakeLast(2));
        var warm = await recap.OpenAsync(owner.Id);
        Assert.True(warm.Reused);
        Assert.Equal(drawing.Paths[0], Drawing(warm).Paths[0]);
        Assert.Equal(drawing.Paths[1], Drawing(warm).Paths[1]);
        await db.Database.ExecuteSqlAsync($"UPDATE Activities SET Id=upper(Id) WHERE Id=lower({rides[0].Id})");
        var cached = await db.Database.SqlQueryRaw<string>("SELECT Plan AS Value FROM YearlyRecaps WHERE Year=2026").SingleAsync();
        Assert.Contains("\"Paths\":[]", cached, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Paths\":[[", cached, StringComparison.Ordinal);
        unrelated.GeometryWkb = GeometryCodec.ToWkb(path);
        await db.SaveChangesAsync();
        Assert.True((await recap.OpenAsync(owner.Id)).Reused);

        rides[2].GeometryWkb = GeometryCodec.ToWkb(path.Select(p => p with { Latitude = p.Latitude + 1 }).ToArray());
        await db.SaveChangesAsync();
        var changed = await recap.OpenAsync(owner.Id);
        Assert.False(changed.Reused);
        Assert.Single(Drawing(changed).Paths);
        Assert.True((await recap.OpenAsync(owner.Id, 2023)).Reused);
        rides[0].IsIndoor = true;
        await db.SaveChangesAsync();
        var indoor = await recap.OpenAsync(owner.Id);
        Assert.False(indoor.Reused);
        Assert.Equal(2, Drawing(indoor).GpsCount);
        rides[1].GeometryWkb = [0, 1, 2, 3];
        await db.SaveChangesAsync();
        Assert.Equal(1, Drawing(await recap.OpenAsync(owner.Id)).GpsCount);

        // These meridians are 97 m apart at the north end, but 103 m apart in the south.
        // Reversing the reference must not turn them into a shared route.
        for (var i = 0; i < 3; i++)
        {
            rides[i].IsIndoor = false;
            rides[i].DistanceMeters = 222390;
            rides[i].GeometryWkb = GeometryCodec.ToWkb(Enumerable.Range(0, 501)
                .Select(j => path[0] with { Latitude = 60 - j * .004, Longitude = i == 0 ? 1 : 1.00175 }).ToArray());
        }
        await db.SaveChangesAsync();
        var north = Drawing(await recap.OpenAsync(owner.Id));
        Assert.Equal(3, north.GpsCount);
        Assert.Single(north.Paths);
        rides[0].GeometryWkb = GeometryCodec.ToWkb(GeometryCodec.FromWkb(rides[0].GeometryWkb).Reverse().ToArray());
        await db.SaveChangesAsync();
        Assert.Single(Drawing(await recap.OpenAsync(owner.Id)).Paths);

        // Activity writes must not depend on the presence of the disposable cache.
        await db.Database.ExecuteSqlRawAsync("DROP TABLE YearlyRecaps");
        rides[0].OwnerId = other.Id;
        rides[2].GeometryWkb = GeometryCodec.ToWkb(path);
        db.Remove(rides[1]);
        await db.SaveChangesAsync();
        var repaired = await recap.OpenAsync(owner.Id, includeCovers: true);
        Assert.False(repaired.Reused);
        Assert.Equal(6, repaired.Activities.Length);
        Assert.True((await recap.OpenAsync(owner.Id, 2023)).Reused);
        Assert.True((await recap.OpenAsync(owner.Id)).Reused);
    }

    [Fact]
    public async Task Earlier_selection_changes_refresh_later_years_even_when_records_are_unchanged()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var owner = new OwnerProfile { DisplayName = "History", TimeZoneId = "UTC" };
        var service = services.GetRequiredService<IRecapService>();
        var first = Ride(owner.Id, clock.Now.AddYears(-3).AddDays(-10));
        var last = Ride(owner.Id, first.StartTimeUtc.AddDays(1));
        first.DistanceMeters = 20000;
        first.ElevationGainMeters = 200;
        db.AddRange(owner, first, last, Ride(owner.Id, clock.Now));
        await db.SaveChangesAsync();
        var before = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.Equal(2023, before.Plan!.PreviousYear);
        last.StartTimeUtc = last.StartTimeUtc.AddDays(-70);
        await db.SaveChangesAsync();
        var after = await service.OpenAsync(owner.Id);
        Assert.False(after.Reused);
        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
        Assert.Equal(before.Plan.All, after.Plan!.All);
        Assert.True((await service.OpenAsync(owner.Id, includeCovers: true)).Reused);
        last.MovingTimeSeconds++;
        await db.SaveChangesAsync();
        Assert.True((await service.OpenAsync(owner.Id, includeCovers: true)).Reused);

        var empty = Ride(owner.Id, clock.Now.AddYears(-1));
        empty.DistanceMeters = empty.MovingTimeSeconds = 0;
        db.Add(empty);
        await db.SaveChangesAsync();
        var adjacent = await service.OpenAsync(owner.Id, includeCovers: true);
        Assert.Equal(2025, adjacent.Plan!.PreviousYear);
        Assert.Empty(adjacent.Plan.Introduced);
        Assert.False(adjacent.Reused);
    }

    [Fact]
    public void Adjacent_year_variety_preserves_a_full_trail_and_avoids_two_stories_about_the_same_distance()
    {
        var rides = new[] { Start(1, 1, 4, 32000), Start(4, 1, metres: 70000), Start(4, 18, metres: 45000),
            Start(5, 1, metres: 60000), Start(6, 10, metres: 35000), Start(8, 5, metres: 30000),
            Start(10, 18, metres: 20000), Start(12, 31, metres: 40000) }
            .Select((r, i) => r with { Seconds = i == 2 ? 10800 : 3600, Up = i == 3 ? 800 : 0 }).ToArray();
        var prior = Start(1, 1, metres: 80000) with { Start = Start(1, 1).Start.AddYears(-1) };
        var history = new RecapHistory().Including([prior]);
        var previous = RecapPlanner.Predecessor(RecapPlanner.Build([prior]));
        Assert.Equal(6, RecapPlanner.Build(rides, history).Stops.Length);
        Assert.Equal(6, RecapPlanner.Build(rides, history, previous).Stops.Length);

        var repeated = new[] { Start(1, 1, metres: 39620), Start(1, 2, metres: 39630), Start(1, 8, metres: 15000) }
            .Concat(Enumerable.Range(14, 6).Select(i => Start(1, i, metres: i == 19 ? 40310 : 40000))).ToArray();
        var plan = RecapPlanner.Build(repeated);
        Assert.Single(plan.Stops, s => s.Kind is "twins" or "repeat");
    }

    private static RecapStop[] Stories(RecapPlan plan) => [.. plan.Stops, .. plan.Bonus];

    [Fact]
    public async Task Adjacent_walks_and_running_prefix_obey_the_local_gate_and_invalidate_only_relevant_plans()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 14, 22, 59, 59, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var service = services.GetRequiredService<IRecapService>();
        var owner = new OwnerProfile { DisplayName = "Runner", TimeZoneId = "Europe/Copenhagen" };
        var other = new OwnerProfile { DisplayName = "Other", TimeZoneId = owner.TimeZoneId };
        db.AddRange(owner, other);
        Activity Outing(int day, SportKind sport, double metres)
        {
            var a = Ride(owner.Id, new DateTimeOffset(2025, 12, 31, 16, 0, 0, TimeSpan.Zero).AddDays(day));
            a.Sport = sport;
            a.DistanceMeters = metres;
            return a;
        }
        for (var i = 1; i <= 15; i++)
            db.Add(Outing(-i, SportKind.Running, i is > 7 or 6 ? 900 : 2200));
        var last = Outing(0, SportKind.Walking, 860);
        var first = Outing(1, SportKind.Walking, 885);
        first.StartTimeUtc = last.StartTimeUtc.AddHours(8);
        var otherWalk = Outing(1, SportKind.Walking, 860);
        otherWalk.StartTimeUtc = first.StartTimeUtc.AddMinutes(-20);
        otherWalk.OwnerId = other.Id;
        var continued = Outing(2, SportKind.Running, 2180);
        var unrelated = Outing(3, SportKind.Cycling, 1000);
        var breakRun = Outing(4, SportKind.Running, 900);
        db.AddRange(last, first, continued, unrelated, breakRun, Outing(5, SportKind.Running, 2200), otherWalk);
        await db.SaveChangesAsync();
        var closed = await service.OpenAsync(owner.Id, 2025, true);
        Assert.Null(closed.Connections.NextWalk);
        Assert.Empty(closed.Connections.NextRuns);
        Assert.DoesNotContain(Stories(closed.Plan!), s => s.Kind == "farewell");
        Assert.Equal(8, Assert.Single(Stories(closed.Plan!), s => s.Kind == "habit").GroupBoundary);

        clock.Now = clock.Now.AddSeconds(1);
        var opened = await service.OpenAsync(owner.Id, 2025, true);
        Assert.False(opened.Reused);
        Assert.Equal(first.Id, opened.Connections.NextWalk!.Id);
        Assert.Equal(continued.Id, Assert.Single(opened.Connections.NextRuns).Id);
        Assert.Contains(Stories(opened.Plan!), s => s.Kind == "farewell");
        Assert.Equal(16, opened.Plan!.All.Count);
        var next = await service.OpenAsync(owner.Id, 2026);
        Assert.True(next.Reused);
        Assert.Equal(last.Id, next.Connections.PreviousWalk!.Id);
        Assert.Contains(Stories(next.Plan!), s => s.Kind == "midnight");
        Assert.Equal(5, next.Plan!.All.Count);
        Assert.Null((await service.OpenAsync(other.Id)).Connections.PreviousWalk);
        unrelated.DistanceMeters++;
        await db.SaveChangesAsync();
        Assert.True((await service.OpenAsync(owner.Id, 2025)).Reused);
        continued.DistanceMeters = 2240;
        await db.SaveChangesAsync();
        Assert.False((await service.OpenAsync(owner.Id, 2025)).Reused);
        breakRun.DistanceMeters = 2200;
        await db.SaveChangesAsync();
        var extended = await service.OpenAsync(owner.Id, 2025);
        Assert.False(extended.Reused);
        Assert.Equal(3, extended.Connections.NextRuns.Length);
        first.DistanceMeters = 1300;
        await db.SaveChangesAsync();
        var separated = await service.OpenAsync(owner.Id, 2025);
        Assert.False(separated.Reused);
        Assert.Null(separated.Connections.NextWalk);
        Assert.DoesNotContain(Stories(separated.Plan!), s => s.Kind == "farewell");
    }

    [Fact]
    public void Orbit_uses_elapsed_time_ignores_zero_spans_and_requires_less_than_a_day()
    {
        var spring = new DateTimeOffset(2023, 3, 25, 16, 0, 0, TimeSpan.FromHours(1));
        RecapActivity[] Window(DateTimeOffset t, int elapsed) => Enum.GetValues<SportKind>().Select((s, i) =>
            Start(1, 1) with { Sport = s, Start = t.AddMinutes(i == 3 ? elapsed : i * 60) }).ToArray();
        var near = Window(spring, 1410);
        near[^1] = near[^1] with { Start = near[^1].Start.ToOffset(TimeSpan.FromHours(2)) };
        var together = Window(spring.AddDays(-12), 0).Select(r => r with { Start = spring.AddDays(-12) }).ToArray();
        Assert.DoesNotContain(Stories(RecapPlanner.Build(together)), s => s.Kind == "orbit");
        var plan = RecapPlanner.Build([.. together, .. near]);
        Assert.Equal([4, 5, 6, 7], Assert.Single(Stories(plan), s => s.Kind == "orbit").Indexes);
        Assert.DoesNotContain(Stories(RecapPlanner.Build(Window(spring, 1440))), s => s.Kind == "orbit");
    }

    [Fact]
    public void Walk_row_pairing_checks_every_start_and_counts_dates_once_even_across_a_clock_change()
    {
        var pairs = Enumerable.Range(22, 8).SelectMany(d => new[]
        {
            Start(10,d,0) with { Sport = SportKind.Walking, Start = new(2023,10,d,0,10,0,TimeSpan.FromHours(2)) },
            Start(10,d,23) with { Sport = SportKind.Rowing, Start = new(2023,10,d,23,40,0,TimeSpan.FromHours(d==29?1:2)) }
        }).Append(Start(10, 29, 23) with { Sport = SportKind.Rowing, Start = new(2023, 10, 29, 23, 55, 0, TimeSpan.FromHours(1)) }).ToArray();
        Assert.Equal(17, Assert.Single(Stories(RecapPlanner.Build(pairs)), s => s.Kind == "pairsOnFoot").Indexes.Length);
        pairs[^1] = pairs[^1] with { Sport = SportKind.Walking };
        Assert.DoesNotContain(Stories(RecapPlanner.Build(pairs)), s => s.Kind == "pairsOnFoot");
    }

    [Fact]
    public void Rowing_debut_and_the_hidden_milestone_keep_the_actual_crossing_indexes()
    {
        var rows = Enumerable.Range(1, 14).Select(d => Start(9, d, metres: d < 4 ? 150 : 1050)
            with
        { Sport = SportKind.Rowing }).ToArray();
        var first = RecapPlanner.Build(rows);
        var strokes = Assert.Single(Stories(first), s => s.Kind == "strokes");
        Assert.Equal(3, strokes.GroupBoundary);
        Assert.Equal(3, strokes.AnchorIndex);
        Assert.DoesNotContain(Stories(first), s => s.Kind == "debut");
        Assert.DoesNotContain(Stories(RecapPlanner.Build(rows, new(Sports: [SportKind.Rowing]))), s => s.Kind == "strokes");

        var runs = Enumerable.Range(1, 9).Select(d => Start(10, d, metres: 10000) with { Sport = SportKind.Running });
        var day = RecapPlanner.Build([.. runs, Start(10,10,7), Start(10,10,9,10000) with { Sport = SportKind.Running },
            Start(10,10,11) with { Sport = SportKind.Rowing }]);
        var hidden = Assert.Single(Stories(day), s => s.Kind == "hidden");
        Assert.Equal(100000, hidden.Milestone);
        Assert.Equal(10, hidden.AnchorIndex);
        Assert.Equal([9, 10, 11], hidden.Indexes);
        Assert.DoesNotContain(day.Stops, s => s.Kind == "stack");
    }

    [Fact]
    public void Repeating_a_layered_streak_can_yield_to_an_autumn_lead_without_losing_other_stops()
    {
        var season = Enumerable.Range(0, 33).Select(i => Start(9, 30) with
        {
            Start = Start(9, 30).Start.AddDays(i),
            Sport = i % 3 == 0 ? SportKind.Walking : SportKind.Cycling,
            Seconds = i % 3 == 0 ? 2400 : 600
        });
        RecapActivity[] rows = [Start(1, 1, 4), Start(2, 5, metres: 80000), .. season, Start(12, 31)];
        var plain = RecapPlanner.Build(rows);
        var varied = RecapPlanner.Build(rows, previous: new(2022, ["thread"], ["thread"]));
        Assert.Contains(plain.Stops, s => s.Kind == "thread");
        Assert.Equal(["lead"], varied.Introduced);
        Assert.Equal(["thread"], varied.Replaced);
        Assert.Contains(varied.Bonus, s => s.Kind == "thread");
        Assert.Equal(plain.Stops.Length, varied.Stops.Length);
    }

    [Fact]
    public void Multisport_streak_keeps_all_dates_and_walking_lead_requires_a_real_order_change()
    {
        var stretch = Enumerable.Range(1, 16).Select(d => Start(9, d) with
        { Sport = d % 2 == 0 ? SportKind.Running : SportKind.Walking }).ToArray();
        Assert.Equal(16, Assert.Single(Stories(RecapPlanner.Build(stretch)), s => s.Kind == "thread").Indexes.Length);
        var season = Enumerable.Range(9, 3).SelectMany(m => Enumerable.Range(1, 12)
            .Select(d => Start(m, d) with
            {
                Sport = d % 3 == 0 ? SportKind.Walking : SportKind.Cycling,
                Seconds = d % 3 == 0 ? 2400 : 600
            })).ToArray();
        var lead = Assert.Single(Stories(RecapPlanner.Build(season)), s => s.Kind == "lead");
        Assert.Equal(36, lead.Indexes.Length);
        var even = season.Select(r => r with { Seconds = r.Sport == SportKind.Cycling ? 600 : 1200 }).ToArray();
        Assert.DoesNotContain(Stories(RecapPlanner.Build(even)), s => s.Kind == "lead");
    }

    [Fact]
    public void Contrasting_months_work_without_cycling_and_keep_the_dated_stops_in_order()
    {
        RecapActivity Run(int month, int day, double km, int seconds, int climb = 0) =>
            Start(month, day, metres: km * 1000) with { Sport = SportKind.Running, Seconds = seconds, Up = climb };
        RecapActivity[] runs = [Run(1, 1, 5, 600), Run(1, 3, 20, 4800), Run(1, 10, 19, 4700),
            Run(1, 20, 6, 800, 1200), .. Enumerable.Range(0, 7).Select(i => Run(6, i / 3 + 1, 1.5, 600)),
            Run(12, 31, 2, 300)];
        var plan = RecapPlanner.Build(runs);
        var calendar = Assert.Single(plan.Stops, s => s.Kind == "calendarDuel");
        Assert.Equal(Enumerable.Range(0, 11), calendar.Indexes);
        var shifted = runs.ToArray();
        shifted[2] = Run(1, 11, 19, 4700);
        var other = RecapPlanner.Build(shifted);
        Assert.DoesNotContain("duo", other.Alternatives);
        Assert.Equal(calendar.Indexes, Assert.Single(other.Stops, s => s.Kind == "calendarDuel").Indexes);
        var indexes = plan.Stops.Where(s => s.Kind != "daylight").Select(s => s.Indexes[^1]).ToArray();
        Assert.Equal(indexes.Order(), indexes);
        Assert.DoesNotContain(RecapPlanner.Build([.. runs, Run(12, 31, 0, 0)]).Stops, s => s.Kind == "calendarDuel");
    }

    [Fact]
    public void Archive_frequency_counts_topics_once_and_preserves_strict_cycling_records()
    {
        var first = Start(2, 1, metres: 60000);
        var tie = first with { Id = Guid.NewGuid(), Start = first.Start.AddYears(1) };
        var next = tie with { Id = Guid.NewGuid(), Metres = 73000, Start = tie.Start.AddYears(1) };
        var plan = RecapPlanner.Build([first]) with
        {
            Stops = [new("ridge", [0]), new("climb", [0]), new("daylight", [])]
        };
        var past = new RecapHistory().Including([first], plan).Including([tie], plan);
        var history = past.Including([next, next with { Sport = SportKind.Walking, Metres = 80000 }]);
        Assert.Equal([first, next], history.RideRecords);
        Assert.Equal([first], past.RideRecords);
        Assert.Equal(2, Assert.Single(history.TopicCounts).Value);
        Assert.Equal(80000, history.Longest!.Metres);
    }

    [Fact]
    public void A_distance_duo_cannot_also_supply_a_second_head_to_head_comparison()
    {
        RecapActivity[] rides = [Start(1, 1), Start(1, 11, metres: 6100), Start(1, 21, metres: 7200),
            Start(2, 7, metres: 70000), Start(2, 14, metres: 68000),
            Start(3, 5, metres: 50000) with { Seconds = 8000, Up = 600 },
            Start(3, 10, metres: 8500), Start(3, 20, metres: 9300)];
        var plan = RecapPlanner.Build(rides);
        Assert.Contains(plan.Stops, s => s.Kind == "duo");
        Assert.DoesNotContain(plan.Stops, s => s.Kind == "rivals");
    }

    [Fact]
    public void Chapter_scores_use_earlier_topics_even_after_an_unrelated_year_and_keep_empty_indexes_out()
    {
        RecapActivity[] rides = [Start(1, 1, 4), Start(1, 2, metres: 41000), Start(2, 15, metres: 13000),
            Start(3, 10, metres: 0) with { Seconds = 0 }, Start(3, 17, metres: 70000) with { Seconds = 16000, Up = 820 },
            Start(5, 18, metres: 35000), Start(6, 25, metres: 16000), Start(10, 1, metres: 19000), Start(12, 31)];
        var prior = RecapPlanner.Build([rides[0]]) with { Stops = [new("duration", [0])] };
        var history = new RecapHistory().Including([rides[0] with { Metres = 80000 }], prior);
        var plan = RecapPlanner.Build(rides, history, new(2022, ["week"], ["bars"]));
        var scores = Assert.Single(plan.Choices, c => c[0].Kind == "triple");
        Assert.Equal(7, scores[1].Penalty);
        Assert.Equal(4, Assert.Single(Assert.Single(plan.Stops, s => s.Kind == "triple").Indexes));
        Assert.Equal(rides.Length, plan.All.Count);
        var tied = rides.ToArray();
        tied[1] = tied[1] with { Up = 820 };
        Assert.DoesNotContain(RecapPlanner.Build(tied, history).Stops, s => s.Kind == "triple");
    }

    [Fact]
    public async Task Earlier_record_steps_refresh_after_backfill_even_when_the_latest_best_does_not_change()
    {
        using var root = TestSupport.UseDataRoot(TestSupport.NewDirectory());
        var clock = new Clock { Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero) };
        await using var services = await CreateAsync(clock);
        await using var db = await services.GetRequiredService<IDbContextFactory<ExplorerDbContext>>().CreateDbContextAsync();
        var owner = new OwnerProfile { DisplayName = "Records", TimeZoneId = "UTC" };
        db.Add(owner);
        Activity Add(int year, int day, double km)
        {
            var ride = Ride(owner.Id, new DateTimeOffset(year, 1, 1, 9, 0, 0, TimeSpan.Zero).AddDays(day));
            ride.DistanceMeters = km * 1000;
            db.Add(ride);
            return ride;
        }
        Add(2017, 0, 20);
        var middle = Add(2019, 0, 30);
        Add(2021, 0, 60);
        Add(2024, 0, 11);
        Add(2024, 90, 12);
        Add(2024, 130, 15).ElevationGainMeters = 920;
        for (var i = 0; i < 4; i++) Add(2024, 140 + i, 30);
        Add(2024, 145, 98);
        for (var i = 0; i < 30; i++) Add(2024, 148 + i * 4, 30);
        await db.SaveChangesAsync();
        var service = services.GetRequiredService<IRecapService>();
        var original = await service.OpenAsync(owner.Id, 2024, includeCovers: true);
        var kinds = original.Plan!.Stops.Select(s => s.Kind).ToArray();
        Assert.Contains("breakaway", kinds);
        Assert.Contains("history", kinds);
        Assert.Equal([2017, 2019, 2021], original.EarlierRideRecords.Select(r => r.Start.Year));
        Assert.True((await service.OpenAsync(owner.Id, 2024)).Reused);
        var saved = await db.Database.SqlQueryRaw<string>("SELECT Plan AS Value FROM YearlyRecaps WHERE Year=2024").SingleAsync();
        Assert.DoesNotContain(middle.Id.ToString(), saved, StringComparison.OrdinalIgnoreCase);
        middle.DistanceMeters = 40000;
        await db.SaveChangesAsync();
        var changed = await service.OpenAsync(owner.Id, 2024);
        Assert.False(changed.Reused);
        Assert.Equal(original.Plan.All, changed.Plan!.All);
        Assert.Equal([20000d, 40000d, 60000d], changed.EarlierRideRecords.Select(r => r.Metres));
        Assert.True((await service.OpenAsync(owner.Id, 2024)).Reused);
    }

    [Fact]
    public void Editions_rotate_with_archive_history_and_keep_the_original_stops_immutable()
    {
        RecapActivity[] rows = [Start(1, 1), Start(1, 2)];
        RecapStop week = new("week", [0, 1], Offset: 0);
        RecapStop far = new("far", [1], HasRecord: true);
        var archive = Edition(rows, [new("first", [0]), new("daylight", []), week, far], "far") with
        {
            PriorDistance = rows[0],
            EarlierEditions = [new(2020, "matrix", ["week", "far"], false)]
        };
        var first = RecapEditionPlanner.Build(archive);
        Assert.Equal("calendar", first.Scenes[2].Treatment);
        Assert.Equal("match", first.Scenes[3].Treatment);
        Assert.Equal(archive.Plan!.Stops, first.Scenes.Select(s => s.Stop));
        var rotated = RecapEditionPlanner.Build(archive with { EarlierEditions = [new(2020, "matrix", ["week", "far"], true)] });
        Assert.Equal("versus", rotated.Scenes[3].Treatment);
        Assert.Same(far, archive.Plan.Stops[3]);
    }

    [Fact]
    public void Editions_use_displayed_ascent_for_ties_and_only_reveal_linked_routes()
    {
        var rows = new[] { 1100d, 1700, 1520, 1130, 1680, 1290 }
            .Select((up, i) => Start(1, i + 1) with { Up = up }).ToArray();
        RecapScene Mountain() => Assert.Single(RecapEditionPlanner.Build(
            Edition(rows, [new("ridge", [0, 1, 2, 3, 4, 5])], "ridge")).Scenes);
        Assert.Equal([2, 4, 1], Assert.IsType<int[]>(Mountain().Podium));
        rows[0] = rows[0] with { Up = 1680.2 };
        Assert.Null(Mountain().Podium);
        RecapScene[] Match(int[] indexes, int[] shown) => RecapEditionPlanner.Build(Edition(rows,
            [new("twins", [0, 1]), new("daylight", []), new("gap", [0, 3]), new("hidden", [3]),
            new RecapStop("trace", indexes) { Route = new(6, indexes, shown, []) }], "twins")).Scenes;
        Assert.Equal(2, Match([0, 1, 2], [1, 0]).Count(s => s.Reveal));
        Assert.Contains(Match([0, 1, 2], [1, 0]), s => s.Treatment == "clue");
        Assert.DoesNotContain(Match([0, 1, 2], [1, 2]), s => s.Treatment == "clue");
    }

    [Fact]
    public void Player_uses_local_indexes_and_sends_only_one_copy_of_annual_evidence()
    {
        var rows = Enumerable.Range(0, 1000).Select(i => Start(1, 1) with
        {
            Start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddHours(i * 8)
        }).ToArray();
        var previous = Start(12, 31) with { Metres = 4000 };
        var archive = Edition(rows, [new("far", [0], HasRecord: true), new("twins", [1, 2]), new("latest", [999])], "far")
            with
        { PriorDistance = previous, Today = new(2024, 12, 31) };
        var view = new RecapView(archive);
        var payload = JsonSerializer.SerializeToUtf8Bytes(view.Payload, JsonSerializerOptions.Web);
        using var json = JsonDocument.Parse(payload);
        var root = json.RootElement;
        Assert.Equal(1000, root.GetProperty("all").GetProperty("count").GetInt32());
        Assert.Equal(1001, root.GetProperty("rows").GetArrayLength());
        Assert.Equal(previous, view.Evidence[root.GetProperty("priorDistance").GetInt32()]);
        Assert.False(root.GetProperty("rows")[0].TryGetProperty("id", out _));
        Assert.Equal("cycling", root.GetProperty("stops")[1].GetProperty("renderer").GetString());
        Assert.Equal("Latest outing", root.GetProperty("stops")[2].GetProperty("label").GetString());
        Assert.True(payload.Length < JsonSerializer.SerializeToUtf8Bytes(archive, JsonSerializerOptions.Web).Length,
            $"Player unexpectedly exceeds a full archive at {payload.Length} bytes.");
    }

    private static RecapArchive Edition(RecapActivity[] rows, RecapStop[] stops, string motif)
    {
        var plan = RecapPlanner.Build(rows) with { Cover = new(2024, motif, 1, 9), Stops = stops };
        return new(Guid.NewGuid(), "UTC", new(2026, 12, 21), [2024], 2024, 1, rows, plan, "test", false);
    }

    private static Activity Ride(Guid owner, DateTimeOffset start) => new()
    {
        OwnerId = owner,
        Title = "Ride",
        NaturalFingerprint = Guid.NewGuid().ToString("N"),
        Sport = SportKind.Cycling,
        StartTimeUtc = start,
        DistanceMeters = 5000,
        MovingTimeSeconds = 600,
        IsIndoor = true
    };

    private static async Task<ServiceProvider> CreateAsync(TimeProvider clock)
    {
        var services = new ServiceCollection().AddLogging().AddActivityExplorer().AddSingleton(clock).BuildServiceProvider();
        await services.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        return services;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
