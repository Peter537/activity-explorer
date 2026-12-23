using System.Globalization;
using ActivityExplorer.Core.Domain;

namespace ActivityExplorer.Core.Models;

public enum ChartAxisKind { ElapsedTime = 1, Distance = 2 }

public sealed record ChartSample(int SourceIndex, double X, double Value, bool StartsNewSegment);

public sealed record ChartSeriesData(
    IReadOnlyList<ChartSample> Samples,
    double? Minimum,
    double? Maximum,
    double? Average,
    double CoveragePercent,
    double AxisMaximum,
    double AxisMinimum = 0);

public sealed record ChartRangeSample(double SourcePosition, double X, double Value, bool StartsNewSegment);

public static class ChartSeriesBuilder
{
    public static ChartSeriesData Build(
        IReadOnlyList<TrackPoint> points,
        Func<TrackPoint, double?> selector,
        ChartAxisKind axis,
        int maximumSamples = 600,
        double gapSeconds = 30)
    {
        if (points.Count == 0) return new ChartSeriesData([], null, null, null, 0, 0);
        var firstTime = points.FirstOrDefault(x => x.Timestamp.HasValue)?.Timestamp;
        var raw = new List<(int Index, double Value)>();
        var axisMinimum = 0d;
        var axisMaximum = double.NegativeInfinity;
        for (var index = 0; index < points.Count; index++)
        {
            var value = selector(points[index]);
            if (ActivityRangeProjection.AxisValue(points[index], firstTime, axis) is not { } x) continue;
            // Missing sensor readings still contribute to the full horizontal extent.
            axisMinimum = Math.Min(axisMinimum, x);
            axisMaximum = Math.Max(axisMaximum, x);
            if (value.HasValue && double.IsFinite(value.Value))
                raw.Add((index, value.Value));
        }

        if (raw.Count == 0)
            return new ChartSeriesData([], null, null, null, 0, double.IsNegativeInfinity(axisMaximum) ? 0 : axisMaximum, axisMinimum);

        var selected = Downsample(raw, Math.Max(20, maximumSamples));
        var samples = new List<ChartSample>(selected.Count);
        var previous = -1;
        foreach (var item in selected)
        {
            var startsNew = previous < 0 || HasGap(points, selector, previous, item.Index, gapSeconds, axis);
            var x = ActivityRangeProjection.AxisValue(points[item.Index], firstTime, axis)!.Value;
            samples.Add(new ChartSample(item.Index, x, item.Value, startsNew));
            previous = item.Index;
        }

        var values = raw.Select(x => x.Value).ToArray();
        return new ChartSeriesData(
            samples,
            values.Min(),
            values.Max(),
            values.Average(),
            raw.Count * 100d / points.Count,
            axisMaximum,
            axisMinimum);
    }

    public static IReadOnlyList<string> ToSvgSegments(
        ChartSeriesData series,
        double width = 800,
        double height = 180,
        double verticalPadding = 14,
        double? plotMinimum = null,
        double? plotMaximum = null)
    {
        if (series.Samples.Count < 2 || !series.Minimum.HasValue || !series.Maximum.HasValue) return [];
        var minimum = plotMinimum ?? series.Minimum.Value;
        var maximum = plotMaximum ?? series.Maximum.Value;
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || maximum <= minimum)
        {
            minimum = series.Minimum.Value;
            maximum = series.Maximum.Value;
        }
        var hasValueRange = maximum > minimum;
        var valueScale = hasValueRange ? Math.Max(Math.Abs(minimum), Math.Abs(maximum)) : 1;
        var scaledMinimum = minimum / valueScale;
        var scaledMaximum = maximum / valueScale;
        var scaledSpan = scaledMaximum - scaledMinimum;
        if (hasValueRange && (!double.IsFinite(scaledSpan) || scaledSpan <= 0)) return [];
        var axisSpan = Math.Max(series.AxisMaximum - series.AxisMinimum, 1e-9);
        var plotHeight = height - verticalPadding * 2;
        var result = new List<string>();
        var current = new List<string>();
        foreach (var sample in series.Samples)
        {
            if (sample.StartsNewSegment && current.Count > 1)
            {
                result.Add(string.Join(" ", current));
                current.Clear();
            }
            else if (sample.StartsNewSegment)
            {
                current.Clear();
            }

            var x = width * Math.Clamp((sample.X - series.AxisMinimum) / axisSpan, 0, 1);
            var valueFraction = hasValueRange
                ? (sample.Value / valueScale - scaledMinimum) / scaledSpan
                : 0.5;
            var y = height - verticalPadding - plotHeight * Math.Clamp(valueFraction, 0, 1);
            current.Add(string.Create(CultureInfo.InvariantCulture, $"{x:F1},{y:F1}"));
        }
        if (current.Count > 1) result.Add(string.Join(" ", current));
        return result;
    }

    private static List<(int Index, double Value)> Downsample(
        List<(int Index, double Value)> samples,
        int maximumSamples)
    {
        if (samples.Count <= maximumSamples) return samples;
        var bucketCount = Math.Max(1, maximumSamples / 2);
        var result = new List<(int Index, double Value)>(maximumSamples);
        for (var bucket = 0; bucket < bucketCount; bucket++)
        {
            var start = (int)((long)bucket * samples.Count / bucketCount);
            var end = (int)((long)(bucket + 1) * samples.Count / bucketCount);
            // Buckets are nonempty and in source order. Strict comparisons retain the first tie.
            var minimum = samples[start];
            var maximum = minimum;
            for (var index = start + 1; index < end; index++)
            {
                var sample = samples[index];
                if (sample.Value < minimum.Value) minimum = sample;
                if (sample.Value > maximum.Value) maximum = sample;
            }
            if (maximum.Index < minimum.Index) result.Add(maximum);
            result.Add(minimum);
            if (maximum.Index > minimum.Index) result.Add(maximum);
        }
        return result;
    }

    private static bool HasGap(
        IReadOnlyList<TrackPoint> points,
        Func<TrackPoint, double?> selector,
        int previous,
        int current,
        double gapSeconds,
        ChartAxisKind axis)
    {
        for (var index = previous + 1; index <= current; index++)
        {
            var value = selector(points[index]);
            if (!value.HasValue || !double.IsFinite(value.Value)) return true;
            if (axis == ChartAxisKind.Distance &&
                (points[index].DistanceMeters is not double distance || !double.IsFinite(distance))) return true;
            if (!ActivityRangeProjection.CanInterpolate(points[index - 1], points[index], gapSeconds)) return true;
        }
        return false;
    }

    public static IReadOnlyList<ChartRangeSample> BuildRangeSamples(
        IReadOnlyList<TrackPoint> points,
        Func<TrackPoint, double?> selector,
        ChartAxisKind axis,
        double gapSeconds = 30)
    {
        var values = ActivityRangeProjection.AxisValues(points, axis);
        var samples = new List<ChartRangeSample>();
        var previousIndex = -2;
        for (var index = 0; index < points.Count; index++)
        {
            var value = selector(points[index]);
            if (values[index] is not double x || value is not double y || !double.IsFinite(y)) continue;
            var startsNew = previousIndex != index - 1 ||
                            !ActivityRangeProjection.CanInterpolate(points[index - 1], points[index], gapSeconds, requireTiming: true);
            samples.Add(new(index, x, y, startsNew));
            previousIndex = index;
        }
        return samples;
    }

    public static IReadOnlyList<ChartRangeSample> ClipRangeSamples(
        IReadOnlyList<ChartRangeSample> samples,
        double startPosition,
        double endPosition)
    {
        if (!double.IsFinite(startPosition) || !double.IsFinite(endPosition) || startPosition > endPosition) return [];
        var result = new List<ChartRangeSample>();
        ChartRangeSample? previous = null;
        foreach (var sample in samples)
        {
            if (previous is not null && !sample.StartsNewSegment && previous.SourcePosition < startPosition && sample.SourcePosition > startPosition)
                result.Add(Interpolate(previous, sample, startPosition, true));
            if (sample.SourcePosition >= startPosition && sample.SourcePosition <= endPosition)
                result.Add(result.Count == 0 && !sample.StartsNewSegment ? sample with { StartsNewSegment = true } : sample);
            if (previous is not null && !sample.StartsNewSegment && previous.SourcePosition < endPosition && sample.SourcePosition > endPosition && endPosition >= startPosition)
                result.Add(Interpolate(previous, sample, endPosition, result.Count == 0));
            if (sample.SourcePosition > endPosition) break;
            previous = sample;
        }
        return result;
    }

    private static ChartRangeSample Interpolate(ChartRangeSample before, ChartRangeSample after, double position, bool startsNew)
    {
        var fraction = (position - before.SourcePosition) / (after.SourcePosition - before.SourcePosition);
        return new(position, before.X * (1 - fraction) + after.X * fraction,
            before.Value * (1 - fraction) + after.Value * fraction, startsNew);
    }
}
