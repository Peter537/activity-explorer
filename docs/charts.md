# Understanding charts

Activity Explorer charts show recorded or calculated values without inventing samples between them. Axes and gridlines show the scale. Hover, tap or focus the plot with Tab to read a retained value.

~~~mermaid
flowchart LR
    Stream["Recorded stream positions"] --> Stats["Summary average, range, and coverage"]
    Stream --> Series["Gap-aware representative series"]
    Series --> Plot["Labelled axes, gridlines, and line"]
    Plot --> Pointer["Pointer: nearest retained sample"]
    Plot --> Keyboard["Tab and arrow keys"]
    Plot --> Touch["Tap to keep a reading visible"]
    Stream --> Missing["Missing metric or recording gap"]
    Missing --> State["Visible break or unavailable chart"]
~~~

Range, coverage, and the ordinary sample average are calculated from the complete usable source series. The plotted line and inspection controls use a smaller representative series when dense recordings need to be downsampled. Selected segment efforts override the heading average with the persisted comparison metric so it agrees with the effort table.

## Reading the chart frame

The horizontal axis identifies where a value occurs: day, week or month on the dashboard, activity dates in benchmark progress, elapsed time or distance on detailed streams, and distance on a segment definition. The vertical axis uses the metric and unit shown in the chart heading, such as metres, beats per minute, watts, or minutes per kilometre. Gridlines make changes in height comparable to labelled values rather than only to the chart card.

Detailed stream headings summarize the full usable series:

- **Sample average** is the arithmetic mean of usable metric samples and is displayed with the metric unit on ordinary activity charts.
- **Range** is the lowest through highest usable value. Both endpoints are displayed with the same unit.
- **Coverage** is the percentage of stream positions that have both a usable horizontal-axis position and a finite metric value.

These figures do not change when the display selects representative points for a dense line.

## Dashboard training trends

Dashboard trends cover the selected reporting period and sport, grouped by Monday-start weeks or calendar months. Ranges of up to 366 days also support daily bars. Choose activities, distance, moving time, ascent, or active days. Distance uses kilometres on the axis, moving time uses hours, and exact inspection retains duration formatting. Up to five horizontal labels span the selected buckets. Click a bar to open that period’s activities. On touch, tap the plot and choose **View activities**. With keyboard focus on the plot, the arrow keys step through periods including zero totals and partial weeks. Home and End go to the first and last periods. Enter opens the selected period. When profiles have different local date ranges, periods that extend outside any profile’s range are inspection-only. Select a single profile to open activities for those dates.

## Benchmark progress

Choose **Progress over time** in a benchmark’s attempt view. Each point represents one activity’s best qualifying attempt. Horizontal spacing follows actual activity start times, with owner-local date labels. The step line shows the best result so far within the selected period, resetting when the period changes. Each profile has a separate chart and chronological table. No ranked-page limit or lifetime winning snapshot supplies this history.

Pointer or touch inspection shows the activity result and running best. Use the arrow keys to select an attempt, then Enter to open its recording. The **Chart** and **Table** buttons switch between the plot and the complete chronological list. Qualification and better-result direction stay benchmark-specific, including lower elapsed times and higher power or distance. Rowing average speed is displayed as time per 500 m. Cancelled or failed calculations do not show partial history as complete.

## Activity and effort streams

Rowing pace uses minutes per 500 m in charts and time per 500 m in summary cards and lap splits. Stroke rate uses strokes per minute (spm). Recorded stroke totals appear as Total strokes in activity details. Indoor rowing needs no GPS for its distance axis when per-point distance was recorded; empty rowing elevation panels are omitted.

Activity details and a selected segment effort use the same chart system for elevation, speed or pace, heart rate, cadence, power, temperature, and respiration when those fields were recorded. On a current selected effort, the speed or pace heading is labelled **Segment elapsed average** and uses saved segment distance divided by elapsed time. Sensor headings are labelled **Time-weighted average** and use the persisted timestamp-weighted value. A legacy effort is explicitly labelled **Legacy sample average** until recomputed. The plotted samples and displayed range remain the original recorded values in every case.

Choose **Elapsed time** or **Distance** to change the shared horizontal axis. A selected effort's distance begins at `0 m`; whole-activity distance values are not carried into the effort chart. Moving the pointer across any populated chart places every other populated chart in that group at the same axis position. Each chart reports its own nearest retained representative sample, so values remain truthful when sensors were recorded at different intervals or have gaps.

Tab to a populated chart and use the arrow keys to move through its retained samples. Home and End move to the first and last sample. The other charts follow the same position. Press Escape to dismiss the reading. With touch, tap to keep the value visible.

## Selecting an activity range

On an activity, choose **Select range** to start with the complete recording. Drag across a chart with a mouse or pen, or tap the start and end on touch. The two endpoint sliders and Back/Forward buttons provide keyboard control; the buttons move to adjacent recorded samples. **Finish selecting** restores ordinary point inspection while keeping the selected range. **Clear selection** removes it. Full-activity charts, summary cards, and map context remain visible.

The selected interval follows original source positions, including fractional boundaries, rather than the smaller displayed sample set. Switching between elapsed time and distance preserves it. The URL retains the range, stream identity, axis, and recording section, so refresh and Back/Forward restore the same selection. Section-jump links preserve these parameters. Invalid or replaced-stream links show an explanation and leave the whole activity available.

When a clock or distance counter restarts and chart positions overlap, **Recording section** chooses the source section targeted by chart gestures. The endpoint controls can span sections. Elapsed values are relative to the first timestamped sample; negative values are retained when a clock resets to before that origin. Missing positions and discontinuities break the line instead of connecting unrelated samples. Changing sections does not move an existing selection.

**Range summary** uses the complete source stream. Known duration sums positive adjacent timestamp differences, including long gaps; missing or non-increasing timestamps make it partial. Other contributions require adjacent timestamps more than zero and at most 30 seconds apart. Boundaries interpolate only on supported source edges. Sensor averages use trapezoidal time weighting, include recorded zeros, and never fall back to a sample mean. Coverage shows supported seconds and, when total elapsed duration is known, their percentage of that duration.

Distance uses the recorded counter when present; GPS is a labelled fallback for streams without recorded distance. Missing counter values and resets are excluded instead of being repaired from GPS. Ascent and descent sum valid adjacent elevation changes. Speed or pace divides supported distance by the duration of those same edges; incomplete coverage is labelled **Covered-time average**. Unavailable readings remain distinct from zero.

Some power benchmarks interpolate between filtered source samples. Exact source brackets and timestamps are retained. A bracket is resolved to adjacent raw samples only when every timestamp inside it is present and strictly increasing; otherwise ambiguous boundary contributions and map portions remain unavailable. These range rules deliberately differ from benchmark qualification and averaging. The exact benchmark result remains unchanged in attempt history.

The map highlights only valid selected GPS runs and endpoints. It never connects missing coordinates or timing gaps, and selection changes preserve the viewport. Indoor activities retain range inspection without a map.

## Segment definition elevation profile

The segment definition profile keeps its more detailed presentation: distance on the horizontal axis, elevation on the vertical axis, labelled gridlines, and a grade-colored area. Pointer or keyboard inspection reports exact distance, elevation, and local grade and marks the corresponding definition point on the map. The legend explains the grade bands. Use the arrow keys on the plot to read values without relying on color.

This definition profile describes the saved path. The charts for a selected effort describe the recorded activity-stream slice and follow the synchronized stream behavior above. See [Local segment methodology](segments.md) for grade calculation, rendering limits, and matching details.

## Two-effort segment comparison

The segment's **Compare two efforts** mode uses one saved-segment distance axis for the time gap and both sensor traces. The baseline is a solid green line and the comparison is a dashed blue line, with explicit labels and a shared value table. Positive time gap means the comparison is slower. Use the pointer, tap a graph or focus the time gap chart and press an arrow key. Both efforts, the readings and map positions update together.

Pauses count in elapsed time, including a vertical gap change at stationary progress. Inspection uses departure values at repeated distances. Missing sensors split their traces without hiding the time comparison, and a recorded zero is distinct from an unavailable reading. Rendered traces use bounded representative points; synchronized inspection uses the complete aligned series, retaining original source provenance. See [Comparing two efforts](segments.md#comparing-two-efforts) for alignment rules, unavailable states, and child-pass pairing.

## Missing data, gaps, and dense recordings

**Not recorded in the source** means the selected stream contains no usable samples for that metric. Activity Explorer does not infer a missing sensor value, and an unavailable chart does not show meaningless axes or gridlines. A single usable sample still renders as one point with its chart frame.

A missing metric sample or a recording gap splits the plotted line; the chart does not draw a connection across unavailable data. Coverage falls when only part of the stream contains the metric.

Dense streams are reduced to a bounded representative series for rendering and inspection. Bucket extrema preserve important lows and highs, and gaps remain separate. Average, range, and coverage continue to use the complete usable series, while the readings on the plot identify retained representative samples.
