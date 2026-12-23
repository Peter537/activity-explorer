import { icon } from './art.js';
import { day, dist, num, one, nouns, sports } from './format.js';

export function souvenir(m) {
    const pick = (k) => m.stops.find((s) => s.kind === k);
    const days = one(m.all.days, 'active day');
    switch (m.ed.key) {
        case 'beginning':
            return (
                pick('startPair')
                    .rows.map((a) => dist(a.metres))
                    .join('  →  ') + ' in two days'
            );
        case 'rhythm': {
            const trace = pick('trace');
            const grid = pick('daylight').matrix;
            return trace?.familiar
                ? trace.rows.length + ' rides on familiar roads'
                : grid.hits.length + ' rides in the same weekday pattern';
        }
        case 'echo': {
            const [a, b] = pick('twins').rows,
                delta = Math.abs(a.metres - b.metres);
            return (delta > 0 && delta < 0.01 ? 'Under 0.01' : num(delta, 2)) + ' m between two recorded distances';
        }
        case 'worlds': {
            const rows = pick('switching').rows;
            return (
                rows.filter((a) => !a.indoor).length +
                ' outdoor rides  ·  ' +
                rows.filter((a) => a.indoor).length +
                ' indoor rides'
            );
        }
        case 'heights': {
            const list = pick('ridge').rows;
            return (
                list.length +
                (list.every((a) => a.indoor) ? ' indoor' : '') +
                (list.every((a) => a.s === 0) ? ' rides' : ' outings') +
                ' with 1,000 m+ of ascent'
            );
        }
        case 'repeat': {
            const { rows, km } = pick('repeat');
            return (
                rows.length +
                ' successive ' +
                (rows.every((a) => a.s === rows[0].s) ? nouns[rows[0].s] + 's' : 'outings') +
                ' around ' +
                km +
                ' km'
            );
        }
        case 'stride': {
            const runs = m.rows.filter((a) => a.s === 1);
            return one(runs.length, 'run') + ' since ' + day(runs[0]);
        }
        case 'weave':
            return pick('orbit').rows.length + ' starts across four sports in 24 hours';
        default:
            return days + '  ·  ' + one(m.mix.length, 'sport');
    }
}
// The trail is a table of contents, not a GPS trace. Keep the same route at every stop.
export function trailPath(m, i, labels) {
    const n = m.stops.length,
        done = i === n;
    if (!n) return '';
    const offsets = {
        heights: [39, 33, 27, 29, 18, 21, 8],
        echo: [30, 13, 28, 28, 13, 30],
        worlds: [26, 13, 32, 28, 18, 11],
        repeat: [32, 12, 32, 12, 32, 12],
    }[m.ed.key] || [32, 20, 28, 11, 26, 19, 32, 14, 9];
    const points = m.stops.map((s, j) => [n === 1 ? 300 : 24 + (552 * j) / (n - 1), offsets[j] ?? 24]);
    const road = points
        .map(([x, y], j) => {
            const [u, v] = points[j - 1] || [0, 32],
                c = (u + x) / 2;
            return `<path pathLength="1" d="M${u} ${v} C${c} ${v} ${c} ${y} ${x} ${y}" class="${j === i ? 'lit current' : j < i ? 'lit' : ''}"/>`;
        })
        .join('');
    const current = m.stops[i],
        chapter = current?.chapter;
    const markFor = (s) =>
        ({
            journal: 'calendar',
            diary: 'calendar',
            calendarDuel: 'calendar',
            history: 'flag',
            lanes: 'layers',
            daylight: 'clock',
            week: 'calendar',
            stack: 'calendar',
            busy: 'calendar',
            milestone: 'flag',
            duration: 'clock',
            ridge: 'mountain',
            climb: 'mountain',
            twins: 'layers',
            switching: 'layers',
            trace: 'map',
            strokes: 'Rowing',
            lead: 'bars',
            thread: 'calendar',
            balance: 'bars',
            habit: 'Running',
            orbit: 'clock',
            pairsOnFoot: 'Rowing',
            finish: 'flag',
            precise: 'clock',
            terrain: 'mountain',
        })[s.kind] ||
        sports[s.a?.s] ||
        'route';
    const marks = m.stops
        .map(
            (s, j) =>
                `<button data-way="${j}" ${j > i ? 'disabled' : ''} data-style="left:${points[j][0] / 6}%;top:${points[j][1]}px" ${j === i ? 'aria-current="step"' : ''} aria-label="Stop ${j + 1}${j <= i ? ' · ' + (labels?.[s.kind] ?? s.label) : ''}" title="${j <= i ? (labels?.[s.kind] ?? s.label) : 'Stop ' + (j + 1)}"><i>${j <= i ? icon(markFor(s), 15) : ''}</i></button>`,
        )
        .join('');
    return `<nav class="routeNav" aria-label="Trail stops"><div class="act"><small>${m.year} · ${done ? 'Trail complete' : 'Chapter ' + (chapter + 1)}</small><b>${done ? m.title.replace('|', ' ') : m.ed.chapters[chapter]}</b></div>
 <div class="curve"><svg viewBox="0 0 600 46" preserveAspectRatio="none" aria-hidden="true">${road}</svg>${marks}</div></nav>`;
}
