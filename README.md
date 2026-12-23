# Activity Explorer

[![Version](https://img.shields.io/badge/version-0.1.0-176B87)](https://github.com/Peter537/activity-explorer)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Blazor Web App](https://img.shields.io/badge/Blazor-Web%20App-512BD4?logo=blazor&logoColor=white)](https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

Activity Explorer is a local, open-source Blazor application for exploring your cycling, running, walking, and rowing history. It works from files you own - Garmin account exports, Strava bulk exports, and individual FIT, GPX, TCX, GZ, or ZIP files - without API credentials, web scraping, or automated access to Garmin or Strava.

Version **0.1.0** is deliberately local-first and has no login system. It binds to localhost by default and stores the database, imported originals, and logs outside the repository.

## What it does

- Imports official Garmin and Strava account exports and individual activity files.
- Provides official-history ZIP, bounded multi-file, and local-inbox workflows without accepting provider credentials.
- Keeps immutable copies of every distinct imported original.
- Deduplicates exact files and equivalent activities across formats while retaining provenance.
- Shows dashboards, searchable activities, axis-labelled and synchronized gap-aware sensor/respiration charts with pointer and keyboard inspection, rich FIT summaries, laps, records, routes, segments, and a combined world map.
- Searches activities by words or quoted phrases, recorded metrics, equipment, indoor/GPS/power status, and included or excluded tags, with complete result totals.
- Maps distinct activity frequency and exploration across recorded GPS history, with visited/new cells, first discoveries, and a cumulative timeline. See [Maps](docs/maps.md#frequency-and-exploration).
- Organizes activities with profile-owned tags and named saved searches, and reviews exact batches of tag or gear changes before applying them atomically.
- Reuses saved activity searches on map Lines, the dashboard, and the training calendar, with exact sport, equipment, and tag drilldowns.
- Compares training periods, charts weekly or monthly progress across five summary metrics, and opens daily activity lists from a monthly training calendar.
- Tracks personal distance, moving-time, ascent, activity-count, and active-day goals with recurring editions, pace guides, history, and contributing activities.
- Charts each activity’s best benchmark attempt and the best result so far within a selected period, separately for each profile.
- Deletes one activity, selected activities, or an exact snapshot of the current filtered results with an inline permanent-deletion confirmation.
- Supports separate local owner profiles and an "All profiles" aggregate view.
- Calculates ordered cycling, running, walking, and rowing distance bests, timed distance bests from 1 minute through sport-specific multi-hour targets, 5-second through 2-hour power bests, and directional local segment efforts.
- Finds benchmark winners within a selected reporting period, independently of lifetime records.
- Awards retrospective metric badges, related calendar editions, points, and progressive levels per profile, with monthly snapshots and activity evidence. See [Badges and levels](docs/badges.md).
- Creates local segments from reviewed GPX, FIT segment/course, TCX, KML, and GeoJSON paths, with optional trimming and direction reversal.
- Organizes nested, shared sub-segments with map highlights and per-pass results inside the selected parent effort, including closed loops and repeated laps.
- Compares two segment efforts with a distance-aligned time gap, paired sensor charts, synchronized map inspection, and corresponding child-pass results. See [Comparing two efforts](docs/segments.md#comparing-two-efforts).
- Uses locally vendored MapLibre with a blank basemap by default; OpenFreeMap is a persistent, explicit global opt-in.
- Watches optional local folders without moving or deleting the files in them.

Activity Explorer does not use the Strava API, Garmin Connect API, OAuth credentials, provider passwords, automated Connect access, or a proprietary segment catalog. Generic user-supplied path files create independent local definitions; they do not establish provider identity or synchronization. Automatic phone-to-app synchronization is not available in 0.1.0.

## Quick start

Local desktop and IDE clients can query the existing database through the separate [MCP server](docs/mcp.md), which defaults to read-only. Optional write capabilities use the running Web app, dry-run previews and human confirmation; destructive actions and global administration require additional opt-ins. After publishing, use the [Codex setup script](scripts/register-mcp-codex.ps1) or adapt the [client configuration examples](examples/mcp/). See [Register with Codex](docs/mcp.md#register-with-codex) for setup and verification.

Prerequisites:

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) **10.0.405** for building from source. The SDK includes ASP.NET Core runtime 10.0.16. [Troubleshooting](docs/troubleshooting.md#the-sdk-version-is-not-available) explains how to check the exact SDK version required by `global.json`.
- An official account export or one or more FIT/GPX/TCX files.

Run:

~~~powershell
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
dotnet restore ActivityExplorer.slnx --locked-mode
dotnet run --project src/ActivityExplorer.Web
~~~

Open [http://localhost:8342](http://localhost:8342), create a profile, and open **Imports**. Choose **Complete Garmin history**, **Recent files**, or **Local inbox**. Work continues in a durable background queue, and reports remain available after completion.

On Bash shells, the same dotnet commands work unchanged.

## Organizing activities

On **Activities**, choose **More filters** for device, gear, GPS, text matching and numeric limits. Select one profile to use **Manage tags** or **Saved searches**. Include tags with **Any** or **All** matching, exclude unwanted tags, or choose Tagged/Untagged. **All profiles** still shows activity tags and supports Tagged/Untagged; filtering by particular tags requires their profile. Names are unique within a profile, ignoring surrounding whitespace and letter case. Tags can also be edited separately on activity detail. Tag pickers, tag management, and saved-search selection have name search; narrowing a list keeps selected items available.

Saved searches retain filters, sorting, and the chosen date period. Opening a relative period resolves it again; custom dates stay fixed. Existing version-1 searches retain their literal text behavior and are not rewritten when opened. New searches and **Replace with applied filters** use version 2, including the extended filters and explicit text mode. A deleted included or excluded tag blocks that search until you choose a replacement or explicitly save its removal. Tag bookmarks opened under another profile offer a profile-switch action. Assigned tag names on activity detail open that profile's matching activities.

Select activities across pages, then choose **Edit selected**, or use **Edit all matching** for the applied filter. Review tag additions/removals and unchanged, set, or cleared gear before applying. The review fixes the exact activity list; later imports are excluded. Any intervening activity edit invalidates the whole review and requires a refresh. Gear changes protect local metadata from import enrichment; tag-only changes do not. Deletion remains a separate action.

## Personal goals

Open **Goals**, then **New goal**, and choose the owner explicitly. Set a name, one sport or all sports, and a positive target in kilometres, hours, metres, activities, or days. Activities and active days require whole numbers. Choose an inclusive one-off range or weekly, monthly, or yearly recurrence. Dates use the owner's current reporting timezone; weeks start Monday. Past and future starts are supported. A partial first edition runs from the effective date to the period's end and keeps the full target.

Each edition shows its target, actual amount, percentage, remaining amount, and contributing activities. Active days count distinct local activity-start dates, without a minimum-duration rule. All matching stored summaries count, including future-dated activities inside the edition's dates. Progress can exceed 100%; only the bar stops at 100%. Upcoming, Active, or Ended describes the period separately from whether the target is reached.

Active editions show two guides: the target multiplied by completed local days divided by edition days, and the remaining amount divided by remaining days. Today is unfinished and included in remaining days. These are guides, not predictions; upcoming and ended editions omit them.

Name, target, and sport are editable; metric, recurrence, and dates remain fixed. **Edit this edition** preserves any scheduled future definition. **Edit next editions** changes the next and following editions. Before the first start, **Edit initial definition** changes the initial definition. One-off goals remain editable until their range ends; ended definitions stay fixed. The editor shows the effective dates before saving. If another edit or a calendar boundary makes the form stale, reload the goal before retrying.

**Archive goal** retains history and the complete current edition while stopping later editions. Archiving before the first start prevents all editions from beginning. There is no delete or reactivate action. Imports, corrections, deletions, transfers, and timezone changes can revise progress even for historical editions; saved targets remain unchanged.

The Goals list has Current and upcoming, All, and Archived views, with name, sport, metric, and target-reached filters. Its URL retains `q`, `sport`, `metric`, `progress=reached`/`unreached`, and `view=all`/`archived`, omitting defaults. Filters describe the definition displayed on each card; unavailable progress is not treated as an unreached target. **All profiles** shows separate owner-labelled goals. On detail, **Find edition** jumps directly to the edition containing a date, while **Current / latest edition** returns to the present or last available edition. Detail links retain the selected edition and history/contributor pages through refresh and Back/Forward. The dashboard's **Current goals** shows up to six active editions ordered by ending date, including an archived goal until its current edition ends. It follows the profile selector and each goal's own dates and sport, independently of dashboard filters.

## Docker Compose

Docker is optional. Use Docker Engine 28.0.0 or newer with default bridge NAT networking. Activity Explorer relies on host loopback isolation. Affected older engines can expose loopback-published ports to nearby network peers. See the [Docker port publishing guidance](https://docs.docker.com/engine/network/port-publishing/#publishing-ports).

~~~powershell
docker compose up --build
~~~

The compose configuration publishes only 127.0.0.1:8342 and stores application data in the activity-explorer-data volume. Stop it with docker compose down. Do not add -v unless you intentionally want Docker to delete the volume and all imported data.

## Data location

By default the application uses the operating system's local application-data folder:

- Windows: %LOCALAPPDATA%\Activity Explorer
- Linux: normally ~/.local/share/Activity Explorer
- macOS: the platform local application-data location returned by .NET

Set ACTIVITY_EXPLORER_DATA to use a different absolute location:

~~~powershell
$env:ACTIVITY_EXPLORER_DATA = "D:\ActivityExplorerData"
dotnet run --project src/ActivityExplorer.Web
~~~

The directory contains:

- activity-explorer.db: SQLite metadata and summaries.
- originals/: immutable, content-addressed activity files grouped by profile.
- staging/: temporary imports; interrupted work is retained for restart recovery.
- logs/: bounded rolling diagnostics.
- quarantine/: profile directories or unreferenced activity originals awaiting durable cleanup after database deletion.
- keys/: persistent ASP.NET Core data-protection keys; include them in a complete backup.

Back up the whole application-data directory while Activity Explorer is stopped. See [Data storage and privacy](docs/data-storage-and-privacy.md).

## Supported imports

| Input | Support |
| --- | --- |
| Garmin account-export ZIP | Documented uploaded-files layouts, nested archives, and irrelevant-wellness filtering |
| Strava bulk-export ZIP | Original files enriched from activities.csv |
| FIT | Official SDK parsing for timing, laps, track, sensors, respiration, temperature, calories, and training fields when recorded |
| GPX / TCX | Hardened streaming XML readers |
| GZ / ZIP | Safely expanded with traversal, symlink, nesting, count, and size limits |
| Local segment path | One GPX, FIT segment/course, TCX, KML, or GeoJSON path; reviewed sport, trim, direction, and tolerance |

Only cycling, running, walking, and rowing activities are imported. Indoor and virtual variants map to their base sport. Other sport files are reported and skipped. Segment path uploads are parsed into local geometry and then discarded; only the safe file name and normalized format remain as provenance.

See [Importing data](docs/imports.md) and [Legal and export guides](docs/legal-and-exports.md).

## Activity filters

New text searches use **All words / quoted phrases**: every term must occur in the title or description, ignoring letter case, and quoted phrases stay together within one field. For example, `morning "river path"` matches an activity with `Morning` in its title and `river path` in its description. **Literal text** preserves the original case-sensitive substring behavior; older `q` URLs without `textMode` keep that behavior.

Distance, moving-time, and ascent bounds are inclusive and can have either endpoint blank. The controls use kilometres, minutes, and metres. Gear matches an exact name or Unassigned; recorded indoor, GPS, and power flags can each be required or excluded. Device search retains partial matching unless an exact equipment drilldown selects it. Contradictory, negative, nonfinite, or reversed bounds show validation errors instead of loading broader results.

Choose a **Period** on Activities or World Map, then **Apply filters**. Shortcuts include Today, This week, Last week, This month, Last month, Year to date, Last year, and All time. **Custom range** includes both endpoint dates and allows either endpoint to be blank. Weeks run Monday–Sunday; This week and This month include the full calendar period, while Year to date ends today.

Dates use the activity owner's **Reporting timezone** in Profiles, which defaults to **Europe/Copenhagen**. In **All profiles**, each owner's local start date and local today determine membership. Activities shows owner-local dates and totals across every matching page, including moving durations longer than 24 hours. World Map applies the period to activity lines, Frequency, and Exploration Range; Cumulative uses its separate inclusive date. Routes and segments retain their owner/sport filters.

Relative date URLs resolve again on refresh; sorting and pagination retain the displayed period. Invalid dates and reversed ranges remain visible for correction. Editing filters clears activity selection and deletion confirmation, and requires applying the filters before selection or deletion becomes available again. An all-filtered deletion confirms exact IDs, excluding activities imported after confirmation. See [Maps](docs/maps.md#reporting-dates-and-urls) for date URL parameters.

Activity criteria use the following URL parameters on `/activities`, map Lines, Dashboard, and Calendar. Defaults are omitted; tag IDs require `tagOwner` so a bookmark cannot silently change profile scope.

| Parameters | Values or units |
| --- | --- |
| `q`, `textMode` | Search text; `words` for all words/phrases, `literal` for legacy text matching |
| `sport`, `power`, `device`, `deviceExact` | Sport name; `yes`/`no` power; device text; `yes` for exact device matching |
| `gear`, `gearUnassigned`, `indoor`, `gps` | Exact gear; `yes` for unassigned gear; `yes`/`no` recorded flags |
| `minDistance`, `maxDistance` | Metres, despite the kilometre input controls |
| `minMoving`, `maxMoving` | Seconds, despite the minute input controls |
| `minAscent`, `maxAscent` | Metres |
| `tags`, `excludeTags`, `tagOwner` | Comma-separated tag IDs and their profile ID |
| `tagMode`, `tagPresence` | `any`/`all`; `any`/`tagged`/`untagged` |

**Routes** supports name and sport filters plus ascending or descending name, distance, and ascent sorting. Its URL uses `q`, `sport`, and `sort` (`name-asc`, `name-desc`, `distance-asc`, `distance-desc`, `elevation-asc`, `elevation-desc`), omitting the default name sort. **Segments** supports name and sport filters, retaining parent context for matching nested sections. Creation controls stay separate from these library filters. See [Segment methodology](docs/segments.md#finding-segments-and-efforts) for effort-history filters and [Importing data](docs/imports.md#import-history) for import-history finding.

## Progress dashboard and calendar

The **Overview** dashboard opens at **Year to date**, compared with the same dates last year. Select a sport and reporting period, then **Apply filters**. The five totals are activities, distance, moving time, ascent, and active days. Any matching activity makes its owner-local start date active. Multiple profiles sharing a date count as one active day. Badge duration requirements do not apply.

**Previous period** compares the same number of calendar days immediately before the selected range. **Prior-year dates** shifts each endpoint back one year, clamping February 29 to February 28. Both ranges are shown. Differences are signed, and percentage change is unavailable when the comparison total is zero. All time and open-ended custom ranges remain available but need both endpoints before totals can be compared.

Choose weekly or monthly trends and any of the five metrics. Daily bars are also available for ranges up to 366 days. Empty periods show zero. Partial weeks or months include only the selected dates. Hover over a bar for its exact value. Click to open its activities, or tap and choose **View activities**. With the chart focused, use the arrows to change periods and Enter to open one.

Open a saved activity search or follow **View progress** from Activities to apply its criteria to both comparison periods, trends, recent activities, and breakdowns. Sport, device, gear, and Unassigned counts open the complete matching activity list with the applied dates and criteria. Equipment links use exact names. Record highlights remain labelled **Lifetime records**. Their progress links open the selected period’s benchmark history. Use **Refresh dashboard** to include later committed imports or edits.

In **Activities**, choose **Preview** beside an activity to inspect it without leaving the results. On smaller screens the preview opens over the list. Press Escape to return to the preview button. Open the activity title for the full map, recorded streams and details.

**Year view** plots each active day by distance or moving time, grouped by the profile’s local dates. Filtering by sport keeps the same outer scale for that year and metric. Choose a month for its daily totals, then open a day from the chart or the list to see the activities behind it. **Monthly calendar** opens the selected month.

**Yearly recap** opens the selected profile’s Trail at `/recap`. Choose an illustrated cover or use the year picker. The current year opens on 15 December in the profile’s timezone. Trail chooses up to nine stops, from a debut or a return after a break to a rolling seven-day high, a climbing panorama or a comparison with an earlier year. Daylight explores local start times and seasonal shifts. Select a peak, day, marker or hour to see the activities behind it.

The cover and chapters reflect the patterns Trail found. A returning story can use another chart, such as a calendar, a ridge or a cumulative line for the busiest week. The illustrated path tracks story progress. Select a filled marker to revisit a stop, or switch years and return to resume an unchanged Trail in the same tab. **Show Daylight clock** opens the detailed start times from any Daylight story.

The finish includes all activities, even recordings without measurements. Select a month or sport for its activities, or sort sports by count or distance to compare shares. **Story selection** shows the stories considered and lets you revisit individual stops. **Get your poster** prepares a PNG locally in your browser. You can omit totals and the highlight. Both versions keep the year, title and illustration and exclude your name and GPS traces.

Highlights use activities with recorded distance, moving time or ascent. Empty recordings stay in the summary. Trail can pick consecutive weekend routines, show two separate distance ranges within a month, or compare the share of morning starts over three months with the rest of the year. Select a date, range or hour to see the activities behind it.

Cycling Trails can compare two nearly identical rides, recurring start times, a favourite distance, changing ascent per kilometre and indoor or outdoor stretches. A concentrated Daylight pattern opens a weekday grid with a switch back to the clock. Outdoor GPS stories draw a long ride or compare two similar recordings. The local recap cache stores references to the selected rides. Trail draws their outlines from the original tracks when you open that year. The displayed route shapes can still be recognizable.

In close calls, Trail favours a fresh subject or layout. It counts a topic once per earlier Trail, even when the chart changed. At the finish, **Story selection** explains the shortlist, shows scores for competing stories and lets you explore more cycling stories when available.

The chapters can follow two nearly identical rides to a GPS map, track a move indoors, or count down the three biggest climbs. Select a rank or **Show all peaks** to open the full panorama. When a long ride interrupts a repeated distance, Trail can follow the exception back to the routine. The record road links the longest rides from years that set a new cycling distance record. Those earlier rides stay out of the selected year’s totals.

Look for a cycling computer comparing the winners for distance and moving time, a training journal, or two calendars that compare the busiest month with the one that covered the most distance. When running joins an established cycling routine, the two sports can appear side by side from the first measured run.

Multisport Trails can layer sports on a streak calendar, follow changes in running distance, compare activity counts with moving time, and find the shortest stretch of starts covering all four sports in under 24 hours. Look for rowing milestones, walks followed by rowing on the same day and running milestones hidden inside a busy day. Select **Look closer** for the second part of a story. At the finish, **Story selection** also offers qualifying alternatives.

After an adjacent year opens, a running sequence or two similar New Year walks can link the Trails. Each summary still counts only its own year. Opening the archive checks activities, route revisions, the preceding selection, earlier records and matching cross-year evidence against a fingerprint in the local SQLite library. Saved stories, chart totals and covers are reused when the inputs match. Imports through 31 December, historical backfills, replacements, edits and timezone changes are included on reopening. During playback, choose **Refresh recap** when new data becomes available.

**Calendar** shows a separately selected month, grouped by sport, with day and week totals. Opening a saved activity search keeps its criteria and selects the month containing its resolved start date, or the current owner-local month when no start is available. The displayed month supplies the calendar's date range. Weeks start Monday, and partial week totals include only days in that month. Day links retain all criteria, and the dashboard link retains the displayed month. The responsive view becomes a compact list when space is limited; an explicit Calendar or List choice stays in the URL. Month navigation, filters, dashboard trend controls, and benchmark view/period survive refresh and browser Back/Forward. The selected profile remains session-wide.

Activity searches also apply to **Lines** on World Map. Frequency and Exploration keep their full-history discovery rules and use their own profile, sport, and date controls. Dashboard lifetime records and current personal goals remain independent of activity search criteria.

## Maps and privacy

MapLibre renders local activity, route, and segment geometry on a blank basemap by default. In this mode every map makes zero requests to external map hosts. You can explicitly enable OpenFreeMap for all maps under **Settings**; the choice persists locally. Online style and tile requests reveal the viewed area to the configured provider, but do not upload stored activity files or tracks.

OpenStreetMap attribution remains visible whenever the online basemap is active. Route and other map queries are viewport-bounded, including viewports that cross the antimeridian. See [Maps](docs/maps.md).

## Security boundary

This is a no-login personal application. Localhost binding is intentional.

Do not expose it to a LAN, reverse proxy, tunnel, or the public internet. Anyone who can reach the application can view location and health data, download imported originals, edit activities, and permanently delete activities or profiles.

Activity deletion uses an inline confirmation that names the affected activity or exact selected/filtered count. Profile deletion requires entering DELETE followed by the profile name. Both are destructive. A profile JSON export describes the local records, but it is not a full backup of original files.

## Repository layout

~~~text
src/
  ActivityExplorer.Core/            Domain models, DTOs, and contracts
  ActivityExplorer.Infrastructure/  SQLite, imports, calculations, background work
  ActivityExplorer.Mcp/             Local stdio MCP host; read-only by default
  ActivityExplorer.Web/             Blazor Interactive Server host and UI
tests/
  ActivityExplorer.Tests/           Unit and SQLite integration tests
docs/                               User, architecture, privacy, and legal guides
~~~

The design keeps EF entities out of Razor components and exposes testable services such as IActivityImporter, IActivityQueryService, ISegmentMatcher, IRouteService, and IStatisticsService.

## Development

~~~powershell
dotnet restore ActivityExplorer.slnx --locked-mode
dotnet format ActivityExplorer.slnx --verify-no-changes --no-restore
node --test tests/recap-editions.test.mjs
dotnet build ActivityExplorer.slnx --configuration Release --no-restore -m:1 -p:BuildInParallel=false
dotnet test tests/ActivityExplorer.Tests/ActivityExplorer.Tests.csproj --configuration Release --no-build --no-restore
~~~

For a release candidate, also run the coverage gates, package advisory/deprecation check, isolated Playwright regressions, and loopback-only Docker smoke test documented in [Testing](docs/testing.md).

No default test performs a live Garmin or Strava request. Test data is synthetic and fictional.

- [Architecture](docs/architecture.md)
- [Local MCP server](docs/mcp.md)
- [Understanding charts](docs/charts.md)
- [Records methodology](docs/records.md)
- [Badges and levels](docs/badges.md)
- [Segment methodology](docs/segments.md)
- [Testing](docs/testing.md)
- [Troubleshooting](docs/troubleshooting.md)
- [Dependency and license inventory](docs/dependencies.md)

## Legal

The Activity Explorer source code is MIT licensed. Dependencies retain their own licenses. In particular, Garmin's official FIT SDK uses Garmin's separate FIT Protocol License and is restored from NuGet rather than redistributed in this repository; review that license before building or distributing the application. See [Dependency and license inventory](docs/dependencies.md).

Activity Explorer is an unofficial product and is not affiliated with, endorsed by, or sponsored by Garmin, Strava, OpenFreeMap, or OpenStreetMap. Product names are used only to identify compatible user-supplied export formats. No third-party logos, credentials, or tokens belong in this repository.
