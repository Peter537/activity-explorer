using System.Text;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;

namespace ActivityExplorer.Tests;

public sealed partial class BrowserRegressionTests
{
    [Fact]
    public async Task Recap_plays_resumes_and_refreshes_the_selected_profile()
    {
        TestSupport.RequireBrowser();
        var dataRoot = TestSupport.NewDirectory();
        var origin = $"http://127.0.0.1:{ReservePort()}";
        var output = new StringBuilder();
        using var process = StartApplication(FindWebAssembly(FindRepositoryRoot()), dataRoot, origin, output);
        try
        {
            await WaitUntilReadyAsync(origin, process, output);
            var options = new DbContextOptionsBuilder<ExplorerDbContext>()
                .UseSqlite($"Data Source={Path.Combine(dataRoot, "activity-explorer.db")};Pooling=False").Options;
            await using var db = new ExplorerDbContext(options);
            var owner = new OwnerProfile { DisplayName = "Trail runner", TimeZoneId = "UTC" };
            var other = new OwnerProfile { DisplayName = "Other", TimeZoneId = "UTC" };
            db.AddRange(owner, other);
            Activity Outing(int year, int day, bool ride = false) => new()
            {
                OwnerId = owner.Id,
                Title = "Outing",
                NaturalFingerprint = Guid.NewGuid().ToString("N"),
                Sport = ride ? SportKind.Cycling : SportKind.Running,
                StartTimeUtc = new DateTimeOffset(year, 1, 1, 8, 0, 0, TimeSpan.Zero).AddDays(day),
                DistanceMeters = ride ? 80000 : 1000,
                MovingTimeSeconds = ride ? 10000 : 360,
                IsIndoor = ride
            };
            db.Add(Outing(2022, 1));
            for (var day = 0; day < 104; day++) db.Add(Outing(2023, day, day is 20 or 80));
            await db.SaveChangesAsync();

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
            var page = await browser.NewPageAsync();
            var errors = new List<string>();
            page.PageError += (_, error) => errors.Add(error);
            await page.GotoAsync(origin + "/recap", new() { WaitUntil = WaitUntilState.NetworkIdle });
            var profiles = page.GetByLabel("Profile selector");
            await profiles.SelectOptionAsync(owner.Id.ToString());
            async Task SelectYear(string year)
            {
                await page.GetByLabel("Choose year").SelectOptionAsync(year);
                await Assertions.Expect(page.Locator("#cover:visible .trailmark")).ToContainTextAsync(year);
            }
            await SelectYear("2023");
            await page.GetByRole(AriaRole.Button, new() { Name = "How this works" }).ClickAsync();
            await page.Locator("#help [data-do=close]").ClickAsync();
            await page.Locator("#cover .begin").ClickAsync();
            await page.Locator("#controls .forward").ClickAsync();
            var progress = await page.Locator("#controls .progress").InnerTextAsync();
            await SelectYear("2022");
            await SelectYear("2023");
            await page.Locator("#cover .resume").ClickAsync();
            await Assertions.Expect(page.Locator("#controls .progress")).ToHaveTextAsync(progress);

            await page.SetViewportSizeAsync(360, 800);
            var summary = page.Locator("#summary");
            for (var n = 0; n < 16 && !await summary.IsVisibleAsync(); n++)
            {
                Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
                await page.Locator("#controls .forward").ClickAsync();
            }
            await Assertions.Expect(summary).ToBeVisibleAsync();
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            var topSport = page.Locator(".sportLine").First;
            await Assertions.Expect(topSport).ToContainTextAsync("Running");
            // The filtered selection is streamed and then paged by Razor.
            await topSport.ClickAsync();
            await Assertions.Expect(page.Locator("#activitiesDialog:visible p")).ToContainTextAsync("102 activities");
            await page.Locator("#activitiesDialog [data-do=close]").ClickAsync();
            await page.Locator("[data-sort=metres]").ClickAsync();
            await Assertions.Expect(topSport).ToContainTextAsync("Cycling");
            await topSport.ClickAsync();
            var entries = page.Locator("#activitiesDialog .entry");
            await Assertions.Expect(entries).ToHaveCountAsync(2);
            await page.Locator("#activitiesDialog [data-do=close]").ClickAsync();
            await page.Locator("[data-do=all]").ClickAsync();
            await Assertions.Expect(entries).ToHaveCountAsync(100);
            await page.GetByText("Show more activities").ClickAsync();
            await Assertions.Expect(entries).ToHaveCountAsync(104);
            await page.Keyboard.PressAsync("Escape");
            await page.Locator("[data-do=choices]").ClickAsync();
            await page.Locator("#choices [data-do=close]").ClickAsync();

            await page.SetViewportSizeAsync(1280, 900);
            await page.Locator("[data-do=poster]").ClickAsync();
            var download = page.Locator("#printOut a");
            await Assertions.Expect(download).ToHaveAttributeAsync("download", "Trail-2023.png");
            await page.Locator("#showStats").UncheckAsync();
            await Assertions.Expect(download).ToHaveAttributeAsync("download", "Trail-2023-art.png");
            await page.Keyboard.PressAsync("Escape");
            db.Add(Outing(2023, 364));
            await db.SaveChangesAsync();
            var refresh = page.GetByText("Refresh recap");
            await Assertions.Expect(refresh).ToBeVisibleAsync(new() { Timeout = 45000 });
            await Assertions.Expect(summary).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator("[data-do=all]")).ToContainTextAsync("104");
            await refresh.ClickAsync();
            await Assertions.Expect(page.Locator("#cover")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator("[data-do=all]")).ToContainTextAsync("105");
            await profiles.SelectOptionAsync(other.Id.ToString());
            await Assertions.Expect(page.Locator(".empty-state")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator("#summary")).ToHaveCountAsync(0);
            Assert.Empty(errors);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }
    }
}
