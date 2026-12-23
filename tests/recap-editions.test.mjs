// Run with node --test tests/recap-editions.test.mjs on Node 24. No external dependencies.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createStoryScenes } from '../src/ActivityExplorer.Web/wwwroot/js/recap/storyScenes.js';
import { trailPath } from '../src/ActivityExplorer.Web/wwwroot/js/recap/editions.js';
import { posterSVG } from '../src/ActivityExplorer.Web/wwwroot/js/recap/prints.js';
import { sunScene } from '../src/ActivityExplorer.Web/wwwroot/js/recap/daylight.js';
import { editionScene } from '../src/ActivityExplorer.Web/wwwroot/js/recap/editionScenes.js';
import { chapterPresentation, chapterScene } from '../src/ActivityExplorer.Web/wwwroot/js/recap/chapters.js';
import { unpack, totals, startShare } from '../src/ActivityExplorer.Web/wwwroot/js/recap/format.js';

const row = (day, hour = 7, sport = 1, seconds = 1200) =>
    unpack({
        id: 'private-id',
        start: `2024-01-${String(day).padStart(2, '0')}T${String(hour).padStart(2, '0')}:00:00+01:00`,
        sport,
        seconds,
        metres: 10400 + day,
        up: 10,
        hasMeasurements: true,
        isIndoor: false,
    });
// Edition decisions are covered in RecapTests. These fixtures exercise the drawing contract.
const model = (rows, stops) => ({
    year: 2024, currentYear: 2024, title: 'Along|the trail.',
    ed: { key: 'open', palette: ['#0c3240', '#40867e', '#fbb170', '#ffd784'], chapters: ['Along the trail'] },
    rows, stops: stops.map((s) => ({ treatment: s.kind, ...s })), all: totals(rows), mix: [{}], bands: [{ from: 0, to: 12, count: rows.length }],
});
const stub = () => '',
    evidence = (_, label, html) => html;
const scene = (m, stop, second = false) => editionScene(stop, m, second, stub, stub, evidence, 0);
const first = { kind: 'first', a: row(1), rows: [row(1)] };
const daylight = { kind: 'daylight' };

test('sparse years keep a finite route and a private art-only poster', () => {
    for (const entries of [[], [first]]) {
        const m = model([row(1)], entries);
        const path = trailPath(m, entries.length, { first: 'First' });
        assert.doesNotMatch(path, /undefined|NaN|Infinity/);
        if (entries.length) assert.match(path, /pathLength="1"/);
        const pngSource = posterSVG(m, false);
        assert.doesNotMatch(pngSource, /ACTIVITIES|private-id|<script|<image|NaN|undefined/);
        assert.match(posterSVG(m, true), /ACTIVITIES/);
    }
});

test('peak week shows zero moving time on the calendar', () => {
    const rows = [row(1, 7, 1, 0), row(2)];
    const week = { kind: 'week', rows, offset: 0, treatment: 'calendar' };
    assert.match(scene(model(rows, [week]), week), /0m<br class="stackLabel">0s/);
});

test('minute and hour boundaries keep the actual seconds in the paired reveal', () => {
    const rows = [row(1, 10, 1, 3599.9), row(2, 10, 1, 3600.09)];
    const twins = { kind: 'twins', rows, treatment: 'mirror', reveal: true };
    const m = model(rows, [twins]);
    assert.doesNotMatch(scene(m, twins), /0.19 seconds/);
    const answer = scene(m, twins, true);
    assert.match(answer, /59m 59.90s/);
    assert.match(answer, /1h 0m 0.09s/);
    assert.match(answer, /0.19 seconds/);
});

test('Daylight handles tied starts, missing sports and a morning-only indoor comparison', () => {
    const rows = [row(1, 7), row(2, 8)];
    const render = (m, treatment) => sunScene(m, { treatment }, stub, evidence);
    assert.match(render(model(rows, []), 'sunset'), /2 hours tied/);
    const lines = render(model([row(1, 7, 3), row(2, 7, 4)], []), 'lines');
    assert.match(lines, /Walking/);
    assert.match(lines, /Rowing/);
    assert.doesNotMatch(lines, /Cycling|Running|NaN/);
    rows[1].indoor = true;
    const comparison = render(model(rows, []), 'compare');
    assert.match(comparison, /morning/);
    assert.doesNotMatch(comparison, /NaN|afternoon/);
});

test('record road keeps all evidence links and supports more than five record years', () => {
    const a = { ...row(4), metres: 150000 };
    const earlier = Array.from({ length: 6 }, (_, i) => ({ ...a, y: 2011 + i * 2, metres: 50000 + 10000 * i }));
    const s = chapterPresentation({ kind: 'history', rows: [a], a }, [], earlier);
    const m = model([a], [s]);
    const links = [];
    const html = chapterScene(m.stops[0], m, true, stub, stub, (items, label, content, cls) => {
        links.push(...items);
        return `<button class="${cls}">${content}</button>`;
    });
    assert.deepEqual(links, [...earlier, a]);
    assert.equal(m.all.count, 1);
    assert.match(html, /longRoad many/);
    assert.doesNotMatch(html, /\sstyle=|NaN|undefined|Infinity/);
});

test('calendar comparison supports any two months and different numbers of starts on a date', () => {
    const early = [row(3), row(4)].map((a) => ({ ...a, metres: 50000 }));
    const late = [1, 2, 3, 3, 4].map((d) => ({ ...row(d), m: 1, date: '2024-02-0' + d, metres: 2000 }));
    const rows = [...early, ...late];
    const monthly = [early, late].map((list, i) => ({ ...totals(list), i, rows: list, label: i ? 'February' : 'January' }));
    const s = chapterPresentation({ kind: 'calendarDuel', rows, a: rows.at(-1), countMonth: 1, distanceMonth: 0 }, monthly, []);
    const m = model(rows, [first, daylight, s]);
    const render = (reveal) => chapterScene(m.stops[2], m, reveal, stub, stub, evidence);
    assert.match(render(false), /February had the most/);
    assert.doesNotMatch(render(false), /100\.0 km/);
    assert.match(render(true), /90\.0 km more/);
    assert.doesNotMatch(render(true), /\sstyle=|undefined|NaN|Infinity/);
});

test('seasonal Daylight keeps rare starts distinct from zero and all starts', () => {
    assert.equal(startShare(1, 101), '1.0%');
    assert.equal(startShare(100, 101), '99.0%');
    assert.equal(startShare(1, 5000), '&lt;0.1%');
    assert.equal(startShare(4999, 5000), '&gt;99.9%');
    assert.equal(startShare(0, 0), '—');
    assert.equal(startShare(0, 100), '0%');
    assert.equal(startShare(100, 100), '100%');
});

test('sparse bookends use the recorded measure without inventing time or distance', () => {
    for (const [metres, seconds, up, expected] of [[15000, 0, 0, '15.0 km'], [0, 60, 0, '1m 0s'], [0, 0, 150, '150 m']]) {
        const a = { ...row(1), metres, seconds, up };
        const { story } = createStoryScenes(model([a], []), 2024, stub, stub, evidence, stub);
        for (const kind of ['first', 'latest']) {
            const markup = story({ kind, rows: [a], a }, true);
            assert.ok(markup.includes(expected));
            assert.doesNotMatch(markup, /\b0m 0s\b|\b0 m\b|undefined|NaN/);
        }
    }
});
