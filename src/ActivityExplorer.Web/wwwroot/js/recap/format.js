const range = (n, fn) => Array.from({ length: n }, (_, i) => fn(i));
const uniqueDays = (rows) => new Set(rows.map((a) => a.date)).size;
const best = (rows, key) => maxBy(rows, (r) => r[key]);
const sports = ['Cycling', 'Running', 'Walking', 'Rowing'],
    nouns = ['ride', 'run', 'walk', 'row'];
const colours = ['#147b60', '#d96a24', '#537ac7', '#9060b3'];
const months = 'January February March April May June July August September October November December'.split(' ');
const num = (n, d = 0) => n.toLocaleString('en-GB', { minimumFractionDigits: d, maximumFractionDigits: d });
// Avoid rounding rare starts to 0% or nearly universal starts to 100%.
export function startShare(n, total) {
    if (!total) return '—';
    const value = (100 * n) / total;
    if (value > 0 && value < 0.1) return '&lt;0.1%';
    if (value > 99.9 && value < 100) return '&gt;99.9%';
    return num(value, (value > 0 && value < 1) || (value > 99 && value < 100) ? 1 : 0) + '%';
}
const metres = (m) => (m > 0 && m < 1 ? 'under 1 m' : num(m) + ' m');
const dist = (m) => (m < 1000 ? metres(m) : num(m / 1000, 1) + ' km');
const dur = (s) => {
    if (s > 0 && s < 1) return 'under 1 s';
    let v = Math.round(s),
        h = Math.floor(v / 3600),
        m = Math.floor(v / 60) % 60;
    return h ? h + 'h ' + m + 'm' : m + 'm ' + (v % 60) + 's';
};
const day = (a, short = false) => a.d + ' ' + months[a.m].slice(0, short ? 3 : undefined);
const clock = (a) => a.start.slice(11, 16);
const maxBy = (rows, f) => rows.reduce((best, a) => (!best || f(a) > f(best) ? a : best), null);
const sum = (list, k) => list.reduce((v, r) => v + r[k], 0);
function totals(rows) {
    return {
        count: rows.length,
        days: new Set(rows.map((a) => a.date)).size,
        metres: sum(rows, 'metres'),
        seconds: sum(rows, 'seconds'),
        up: sum(rows, 'up'),
    };
}
function unpack({ index, runBand, start, sport, metres, seconds, up, isIndoor, hasMeasurements }) {
    const s = sport - 1;
    const date = start.slice(0, 10),
        y = +date.slice(0, 4),
        m = +date.slice(5, 7) - 1,
        d = +date.slice(8, 10);
    const hour = +start.slice(11, 13),
        minutes = hour * 60 + +start.slice(14, 16) + +start.slice(17, 19) / 60;
    return {
        index,
        runBand,
        start,
        s,
        metres,
        seconds,
        up,
        hasMeasurements,
        indoor: isIndoor,
        date,
        y,
        m,
        d,
        hour,
        minutes,
        ordinal: (Date.UTC(y, m, d) - Date.UTC(y, 0, 1)) / 86400000,
    };
}
function weekday(a) {
    return (new Date(a.date + 'T00:00:00Z').getUTCDay() + 6) % 7;
}
function binBy(items, key) {
    const bins = new Map();
    for (const a of items) {
        const k = key(a);
        if (!bins.has(k)) bins.set(k, []);
        bins.get(k).push(a);
    }
    return [...bins.values()];
}
const one = (n, unit) => n + ' ' + (n === 1 ? unit : unit === 'activity' ? 'activities' : unit + 's');
const smallDate = (a) => day(a, true) + ' · ' + clock(a);

const weekdays = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const hourLabel = (h) => String(h).padStart(2, '0') + ':00';

export {
    range,
    uniqueDays,
    best,
    sports,
    colours,
    months,
    num,
    metres,
    dist,
    dur,
    day,
    clock,
    maxBy,
    sum,
    totals,
    unpack,
    weekday,
    binBy,
    one,
    smallDate,
    nouns,
    weekdays,
    hourLabel,
};
