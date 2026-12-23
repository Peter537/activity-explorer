import { maxBy, months, sports, totals, unpack, weekday } from './format.js';
import { cyclingScene } from './cycling.js';
import { mixedPresentation } from './multisport.js';
import { chapterPresentation } from './chapters.js';

// Resolve all indexes into the same row objects so linked scenes highlight the same rides.
export function presentation(plan) {
    const evidence = plan.rows.map(unpack);
    const allRows = evidence.slice(0, plan.all.count);
    const earlier = plan.earlierRideRecords.map((i) => evidence[i]);
    const links = plan.connections;
    const connections = {
        previousWalk: evidence[links.previousWalk],
        nextWalk: evidence[links.nextWalk],
        nextRuns: links.nextRuns.map((i) => evidence[i]),
    };
    const rows = plan.highlightBands ? allRows.filter((a) => a.hasMeasurements) : allRows;
    const allMonthly = plan.months.map((t, i) => ({
        ...t,
        label: months[i],
        i,
        rows: allRows.filter((r) => r.m === i),
    }));
    const monthly =
        rows === allRows
            ? allMonthly
            : allMonthly.map((month) => {
                  const measured = month.rows.filter((a) => a.hasMeasurements);
                  return { ...month, ...totals(measured), rows: measured };
              });
    const mix = plan.sports.map((t, i) => ({ ...t, name: sports[i], i })).filter((s) => s.count);
    const makeBands = (data, source) =>
        data.map(({ from, to, hourCounts, leader, leadCount }) => {
            const hours = hourCounts.map((n, j) => ({ h: from + j, n }));
            const items = source.filter((r) => r.hour >= from && r.hour < to);
            const i = [0, 12, 17].indexOf(from);
            const lead = leader ? { i: leader - 1, n: leadCount, name: sports[leader - 1] } : null;
            return {
                i,
                from,
                to,
                hours,
                lead,
                rows: items,
                count: items.length,
                peak: maxBy(hours, (h) => h.n),
                label: ['Morning', 'Afternoon', 'Evening'][i],
            };
        });
    const allBands = makeBands(plan.bands, allRows);
    const bands = plan.highlightBands ? makeBands(plan.highlightBands, rows) : allBands;
    const rides = rows.filter((r) => r.s === 0);
    const present = ({ stop: data, facts, podium, ...layout }) => {
        const stop = { ...data, ...layout, ...facts, podium: podium?.map((i) => allRows[i]) };
        const items = stop.indexes.map((index) => allRows[index]);
        if (stop.kind === 'daylight') {
            const grid = stop.gridHour == null ? {} : cyclingScene(stop, items, allRows, rides);
            return { ...stop, ...grid, featured: bands.find((b) => b.from === stop.featuredHour) };
        }
        if (stop.renderer === 'cycling') return cyclingScene(stop, items, allRows, rides);
        if (stop.renderer === 'multisport') return mixedPresentation(stop, items, allRows, rows, connections);
        const scene = { ...stop, rows: items, a: items.at(-1) };
        if (stop.hasRecord) scene.record = evidence[stop.kind === 'ridge' ? plan.priorAscent : plan.priorDistance];
        switch (stop.kind) {
            case 'debut':
                scene.earlier = rows.slice(0, rows.indexOf(items[0]));
                break;
            case 'contrast': {
                const work = items.filter((a) => weekday(a) < 5);
                const rest = items.filter((a) => weekday(a) >= 5);
                scene.work = { rows: work, hits: work.filter((r) => Math.floor(r.minutes / 10) * 10 === stop.minute) };
                scene.rest = { rows: rest, a: rest.at(-1) };
                break;
            }
            case 'streak':
                // All active dates are consecutive when only a final-week sample was saved.
                if (stop.wholeStreak) scene.rows = rows;
                break;
        }
        return chapterPresentation(scene, monthly, earlier);
    };
    return {
        ...plan,
        bonus: plan.bonus.map(present),
        rows,
        monthly,
        mix,
        bands,
        stops: plan.stops.map(present),
        allRows,
        allMonthly,
        allBands,
        hourMax: Math.max(1, ...bands.map((b) => b.peak.n)),
    };
}
