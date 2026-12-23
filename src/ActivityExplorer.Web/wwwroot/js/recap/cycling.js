import { icon, landscape } from './art.js';
import {
    range,
    best,
    months,
    num,
    metres,
    dist,
    dur,
    day,
    clock,
    maxBy,
    sum,
    weekday,
    binBy,
    one,
    smallDate,
    weekdays,
    hourLabel,
} from './format.js';

export function cyclingScene(stop, items, allRows, rides) {
    if (stop.kind === 'daylight') {
        const hour = stop.gridHour;
        const all = rides.filter((r) => r.hour === hour);
        return { rides, matrix: { hour, hits: items, all, top: binBy(items, weekday) } };
    }
    const scene = { ...stop, rides, rows: items, a: allRows[stop.anchorIndex] ?? items.at(-1) };
    if (stop.kind === 'precise' || stop.kind === 'terrain') {
        scene.parts = [items.slice(0, stop.groupBoundary), items.slice(stop.groupBoundary)].map((rows) => ({
            rows,
            mean: sum(rows, 'metres') / rows.length,
            density: (sum(rows, 'up') * 1000) / (sum(rows, 'metres') || 1),
        }));
    }
    if (stop.kind === 'switching') {
        const parts = [];
        for (const ride of items) {
            if (parts.at(-1)?.[0].indoor !== ride.indoor) parts.push([]);
            parts.at(-1).push(ride);
        }
        scene.parts = parts;
    }
    if (stop.kind === 'trace') {
        scene.shown = stop.route.shown.map((i) => allRows[i]);
        scene.familiar = scene.shown.length === 2;
    }
    return scene;
}

// Distinct visual treatments. Story facts are drawn from the rows in each offer.
export function rideScene(stop, { kicker, rowButton, evidenceButton, periodName, stops = [] }) {
    const { rows, rides, kind, matrix, a } = stop;
    const caption = (s, t = '') => `<div class="rideCap"><span>${s}</span><span>${t}</span></div>`;
    const more = (label = one(rows?.length, 'ride'), items = rows) => rowButton(label, items, 'See ' + label);
    const wrap = (
        eyebrow,
        title,
        copy,
        visual,
        tools = more(),
        hint = '',
    ) => `<article class="rideScene reveal ride-${matrix ? 'matrix' : kind}">
        ${landscape(0, 'cycling', a || matrix.hits[0])}
        <div class="story">${kicker(eyebrow)}<h2 tabindex="-1">${title.replace('<br>', ' <br>')}</h2><p>${copy}</p>${tools}</div>
        <div class="rideVisual">${visual}${hint ? `<small class="rideHint">${hint}</small>` : ''}</div>
        </article>`;
    const rider = `<svg viewBox="0 0 64 58" width="46" height="44" aria-hidden="true">
        <g fill="none" stroke="currentColor" stroke-width="2.6" stroke-linejoin="round" stroke-linecap="round">
        <circle cx="14" cy="42" r="11"/><circle cx="50" cy="42" r="11"/>
        <path d="M14 42 23 25H43L30 42H14M30 42 23 25M50 42 41 21H47"/>
        <path d="M33 13 22 24 33 31 30 42M32 13 39 20 47 21" stroke-width="4.3"/></g>
        <circle cx="38" cy="7" r="5" fill="currentColor"/></svg>`;
    if (matrix) {
        const { hour, all, hits, top } = matrix,
            peak = Math.max(...binBy(rides, (r) => r.hour * 7 + weekday(r)).map((g) => g.length));
        const active = Array.from(new Set(rides.map((r) => r.hour))).sort((a, b) => a - b);
        const label =
            top
                .map((g) => weekday(g[0]))
                .sort()
                .map((i) => weekdays[i])
                .join('s and ') + 's';
        const cells = active
            .map(
                (h) =>
                    `<small class="${h === hour ? 'hot' : ''}">${hourLabel(h)}</small>` +
                    range(7, (d) => {
                        const g = rides.filter((r) => weekday(r) === d && r.hour === h);
                        const hot = h === hour && top.some((t) => weekday(t[0]) === d);
                        if (!g.length) return '<i></i>';
                        return evidenceButton(
                            g,
                            weekdays[d] + ' · ' + hourLabel(h) + '–' + hourLabel(h + 1) + ' · ' + one(g.length, 'ride'),
                            `<b data-style="--level:${0.16 + 0.75 * Math.sqrt(g.length / peak)}">${g.length}</b>`,
                            hot ? 'hot' : '',
                        );
                    }).join(''),
            )
            .join('');
        return wrap(
            'Daylight · Week view',
            'Two days.<br><em>One hour.</em>',
            `<b>${hits.length} of ${all.length} rides</b> that started between ${hourLabel(hour)} and ${hourLabel(hour + 1)} fell on ${label}.`,
            caption('Ride starts', rides.length + ' measured rides') +
                `<div class="heat"><span></span>${weekdays.map((w) => `<small>${w.slice(0, 2)}</small>`).join('')}${cells}</div>`,
            `<button class="evidence" data-do="clock">${icon('clock', 18)} Show Daylight clock ${icon('right', 14)}</button>`,
            'Local start hours with rides · Select a count',
        );
    }
    if (kind === 'twins') {
        const time = Math.abs(rows[0].seconds - rows[1].seconds);
        const delta = Math.abs(rows[0].metres - rows[1].metres);
        const seconds = (s) => {
            const total = Math.round(s * 100);
            const clock = [Math.floor(total / 360000), Math.floor(total / 6000) % 60, Math.floor(total / 100) % 60]
                .map((n) => String(n).padStart(2, '0'))
                .join(':');
            return total % 100 ? clock + '.' + String(total % 100).padStart(2, '0') : clock;
        };
        const lanes = rows
            .map((r) =>
                evidenceButton(
                    [r],
                    smallDate(r) + ' · ' + num(r.metres, 2) + ' m · ' + seconds(r.seconds),
                    `<span class="raceLine">${rider}</span><strong>${day(r, true)}</strong><span>${num(r.metres, 2)} m</span><span>${seconds(r.seconds)}</span>`,
                    'raceLane',
                ),
            )
            .join('');
        const margin = delta > 0 && delta < 0.01 ? 'under 0.01 m' : num(delta, 2) + ' m';
        const gap = time > 0 && time < 0.01 ? 'under 0.01' : num(time, Number.isInteger(time) ? 0 : 2);
        const result =
            delta === 0 && time === 0
                ? 'The recorded distance and moving time matched exactly.'
                : `Just <b>${margin}</b> and <b>${gap} ${time === 1 ? 'second' : 'seconds'}</b> apart.`;
        return wrap(
            'Distance & moving time',
            'A photo<br><em>finish.</em>',
            `${day(rows[0])} and ${day(rows[1])}. Two rides of about ${num(rows[0].metres / 1000, 1)} km. <span class="raceResult">${result}</span>`,
            caption('Recorded distance', 'Moving time') +
                lanes +
                `<div class="photoGap raceResult"><span>Difference</span><b>${margin}</b><b>${gap} s</b></div>`,
            more('both rides'),
            'Illustrative replay · Differences use unrounded records',
        );
    }
    if (kind === 'precise') {
        const [p, q] = stop.parts;
        const sameDay = q.rows.every((r) => weekday(r) === weekday(q.rows[0]));
        const label = (g) => {
            const low = clock(maxBy(g.rows, (r) => -r.minutes)),
                high = clock(best(g.rows, 'minutes'));
            return low === high ? low : low + '–' + high;
        };
        const clocks = [p, q]
            .map((g) => {
                const r = g.rows[0];
                const ticks = range(
                    60,
                    (i) =>
                        `<path transform="rotate(${6 * i})" d="M0 -51v${i % 5 === 0 ? 8 : 3}" opacity="${i % 5 === 0 ? 1 : 0.4}"/>`,
                ).join('');
                const dial = `<svg viewBox="-58 -58 116 116" aria-hidden="true"><g fill="none" stroke="currentColor">
            <circle r="55" opacity=".3"/>${ticks}
            <path class="watchHand" stroke-linecap="round" stroke-width="5" data-style="--angle:${r.minutes / 2}deg" d="M0 0V-26"/>
            <path class="watchHand" stroke-linecap="round" stroke-width="2.6" data-style="--angle:${(r.minutes % 60) * 6}deg" d="M0 0V-39"/>
            <circle r="3" fill="currentColor"/></g></svg>`;
                return evidenceButton(
                    g.rows,
                    periodName(g.rows) + ' · ' + label(g),
                    `${dial}<span>${periodName(g.rows)}</span><b>${label(g)}</b>
              <small>${g.rows.slice(0, 6).map(clock).join(' · ')}${g.rows.length > 6 ? ' …' : ''}</small>`,
                    'watch',
                );
            })
            .join('');
        return wrap(
            'Start times',
            'Like<br><em>clockwork.</em>',
            `${p.rows.length} rides in a row started at <b>${label(p)}</b>. Later, ${q.rows.length} consecutive ${sameDay ? weekdays[weekday(q.rows[0])] + ' rides' : 'rides'} started at <b>${label(q)}</b>.`,
            caption('Local starts', 'First start on each dial') + `<div class="watches">${clocks}</div>`,
            more('all ' + rows.length + ' rides'),
        );
    }
    if (kind === 'terrain') {
        const [first, second] = stop.parts,
            shorter = first.mean > second.mean;
        const span = (g) =>
            [months[g.rows[0].m].slice(0, 3), months[g.rows.at(-1).m].slice(0, 3)]
                .filter((v, i, a) => a.indexOf(v) === i)
                .join('–');
        const panels = stop.parts
            .map((g) => {
                const h = (65 * g.density) / Math.max(first.density, second.density);
                return evidenceButton(
                    g.rows,
                    span(g) + ' · ' + one(g.rows.length, 'ride'),
                    `<span>${span(g)} · ${g.rows.length} rides</span><b>${num(g.density, 1)} <small>m/km</small></b>
             <svg viewBox="0 0 140 86" aria-hidden="true">
             <path fill="currentColor" opacity=".19" d="M4 78 132 ${78 - h}V78Z"/>
             <path stroke="currentColor" stroke-width="3" fill="none" d="M4 78 132 ${78 - h}"/>
             <circle cx="132" cy="${78 - h}" r="4" fill="currentColor"/>
             <path stroke="currentColor" fill="none" stroke-dasharray="2 4" d="M132 ${78 - h}V78H4"/></svg>
             <small>Average ride</small><strong>${dist(g.mean)}</strong>`,
                    'gradeDiagram',
                );
            })
            .join('');
        return wrap(
            'Outdoor rides',
            shorter
                ? 'Shorter rides.<br><em>More climb per&nbsp;km.</em>'
                : 'Longer rides.<br><em>Less climb per&nbsp;km.</em>',
            `From ${span(first)} to ${span(second)}, your average ride ${shorter ? 'fell' : 'rose'} from <b>${dist(first.mean)}</b> to <b>${dist(second.mean)}</b>. Ascent per kilometre ${shorter ? 'rose' : 'fell'} by <b>${num(100 * Math.abs(second.density / first.density - 1))}%</b>.`,
            caption('Metres climbed per kilometre') + `<div class="gradePair">${panels}</div>`,
            more('all ' + rows.length + ' rides'),
            'Total ascent ÷ distance · Illustrative slopes',
        );
    }
    if (kind === 'trace') {
        const { route, shown, familiar } = stop;
        const featured = shown[0];
        const tracks = route.paths.map((path) => path.join(' '));
        const description = route.paths
            .map((path, i) => {
                const x = path.filter((_, n) => n % 2 === 0),
                    y = path.filter((_, n) => n % 2 === 1);
                const w = Math.max(...x) - Math.min(...x),
                    h = Math.max(...y) - Math.min(...y);
                const span =
                    w > 1.5 * h
                        ? 'mostly east to west'
                        : h > 1.5 * w
                          ? 'mostly north to south'
                          : 'similar width and height';
                return day(shown[i]) + ', ' + dist(shown[i].metres) + ', ' + span;
            })
            .join('. ');
        const grid = `<defs><pattern id="grid" width="32" height="32" patternUnits="userSpaceOnUse"><path d="M32 0H0V32" fill="none" stroke="#abd8c7" stroke-opacity=".16"/></pattern></defs>
          <rect x="-32" y="-16" width="384" height="352" fill="url(#grid)"/><path fill="#fff" d="M322 34 328 13 334 34 328 29Z"/><text x="328" y="9" fill="#fff" font-size="12" text-anchor="middle">N</text>`;
        const lines = tracks
            .map(
                (points, i) =>
                    `<polyline class="roadLine road${i}" pathLength="1" points="${points}" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`,
            )
            .join('');
        const legs = familiar
            ? `<div class="roadControls" role="group" aria-label="Visible GPS traces">
            <button data-trace="both" aria-pressed="true">Both</button>
            ${shown.map((r, i) => `<button data-trace="${i}" aria-pressed="false"><i></i>${day(r, true)} · ${dist(r.metres)}</button>`).join('')}</div>`
            : evidenceButton(
                  [a],
                  smallDate(a) + ' · ' + dist(a.metres),
                  `<i></i>${day(a, true)} · ${dist(a.metres)}${icon('right', 13)}`,
              );
        return wrap(
            'Outdoor GPS',
            familiar
                ? rows.length >= 6
                    ? 'Back on<br><em>familiar roads.</em>'
                    : 'Familiar<br><em>roads.</em>'
                : 'One long<br><em>line.</em>',
            familiar
                ? `Your <b>${dist(featured.metres)} ride on ${day(featured)}</b> covered much the same ground as ${rows.length - 1} other rides. Compare two of their GPS traces.`
                : `<b>${dist(a.metres)}</b> on ${day(a)}. Your longest ride with a usable outdoor trace took ${dur(a.seconds)} of moving time.`,
            caption(familiar ? 'GPS outlines · same scale' : 'Recorded route', route.gpsCount + ' usable tracks') +
                `<svg class="gpsArt" viewBox="-32 -16 384 352" role="img" aria-label="GPS outlines. ${description}">${grid}${lines}</svg><div class="roadKey">${legs}</div>`,
            more(familiar ? 'all ' + rows.length + ' rides' : 'this ride'),
            familiar ? 'Each ride matched against ' + day(featured, true) : 'Simplified GPS outline',
        );
    }
    if (kind === 'cluster') {
        const km = stop.distanceKm,
            distances = rides.filter((r) => r.metres > 0),
            low = km - 1,
            high = km + 1;
        const bins = [];
        // Preserve the two-kilometre intervals near the feature. Group long tails explicitly.
        const first = Math.max(low % 2, low - 8),
            last = high + 8;
        function group(from, to, label) {
            const set = distances.filter((r) => r.metres >= from * 1000 && r.metres < to * 1000);
            bins.push({ set, from, to, label: label || from + ' to under ' + to + ' km' });
        }
        if (first > 0) group(0, first, 'Under ' + first + ' km');
        for (let l = first; l < last; l += 2) group(l, l + 2);
        if (distances.some((r) => r.metres >= last * 1000)) group(last, Infinity, last + ' km or more');
        const peak = Math.max(...bins.map((b) => b.set.length));
        const bars = bins
            .map(({ set, from, label }) =>
                set.length
                    ? evidenceButton(
                          set,
                          label + ' · ' + one(set.length, 'ride'),
                          `<span data-style="--h:${(set.length * 100) / peak}%"><b>${set.length}</b></span>`,
                          from === low ? 'bin featureBin' : 'bin',
                      )
                    : '<i></i>',
            )
            .join('');
        const twin = stops.find((o) => o.kind === 'twins' && o.rows.every((r) => rows.includes(r)));
        const link = twin ? `The two near-identical rides were part of a pattern. ` : '';
        return wrap(
            'Distance distribution',
            `Around<br><em>${km} km.</em>`,
            `${link}<b>${rows.length} of ${distances.length} rides</b> fell between ${low} km and just under ${high} km, from ${day(rows[0])} to ${day(a)}.`,
            caption('Ride count', low + ' to under ' + high + ' km') +
                `<div class="rideBins">${bars}</div><div class="binAxis"><span>${first ? '&lt;' + first : 0} km</span><strong>${km} km</strong><span>${last}${bins.at(-1).to === Infinity ? '+' : ''} km</span></div>`,
            more('the ' + rows.length + ' rides'),
            '2 km intervals with grouped tails · Select a bar',
        );
    }
    if (kind === 'switching') {
        const parts = stop.parts,
            inside = rows.filter((r) => r.indoor),
            first = parts[0],
            next = parts[1],
            direct = parts.length === 2;
        const place = (g) => (g[0].indoor ? 'indoors' : 'outdoors');
        const gap = next[0].ordinal - first.at(-1).ordinal - 1;
        const lead = direct
            ? `Your first <b>${first.length} rides</b> were ${place(first)}. ${gap > 14 ? `After ${gap} days without a measured ride, ` : 'Then '}you logged <b>${next.length} ${place(next)}</b> from ${day(next[0])} onwards.`
            : `<b>${inside.length} of ${rows.length} rides</b> were indoors. You started with ${first.length} ${place(first)} in a row. Your longest run ${place(next)} was <b>${Math.max(...parts.filter((g) => g[0].indoor === next[0].indoor).map((g) => g.length))} rides</b>.`;
        const roadArt = `<svg viewBox="0 0 196 104" aria-hidden="true">
            <circle fill="#ffda8b" cx="118" cy="33" r="20"/>
            <path fill="#497975" d="M0 74 42 21 84 54 108 42 138 68 168 39 196 64V104H0Z"/>
            <path fill="#285052" d="M0 38 60 71 125 48 196 80V104H0Z"/>
            <path fill="#133b3e" d="M0 71 Q56 50 132 75L196 55V104H0Z"/>
            <path fill="#d5ddbc" d="M112 70Q25 88 93 104H49Q20 88 112 70"/>
            <path fill="#09272c" d="M16 88 31 44 47 88ZM140 93 157 43 174 93Z"/></svg>`;
        const studio = `<svg viewBox="0 0 196 104" aria-hidden="true">
            <path fill="#22364a" d="M0 0H196V104H0Z"/><rect x="76" y="11" width="98" height="52" rx="4" fill="#4a6a7c"/>
            <path d="M81 43 108 19 126 36 142 30 170 55H81Z" fill="#8fafad"/>
            <path d="M16 93H181" stroke="#648c95" stroke-width="2"/>
            <g stroke="currentColor" stroke-width="3" stroke-linejoin="round" fill="none"><circle cx="123" cy="74" r="18"/><circle cx="54" cy="74" r="12"/><path d="M30 92 54 70 69 92M54 74 77 43H109L85 74ZM85 74 74 38H64H82M123 74 107 34H119"/></g>
            <circle cx="85" cy="74" r="5" fill="#ffda8b"/></svg>`;
        const panels = [first[0].indoor, !first[0].indoor]
            .map((indoor) => {
                const list = rows.filter((r) => r.indoor === indoor);
                return evidenceButton(
                    list,
                    one(list.length, indoor ? 'indoor ride' : 'outdoor ride'),
                    `${indoor ? studio : roadArt}<span>${list.length} ${indoor ? 'indoor' : 'outdoor'}</span>`,
                    indoor ? 'in' : 'out',
                );
            })
            .join('');
        const segments = parts
            .map((g) => `<i class="${g[0].indoor ? 'in' : 'out'}" data-style="flex:${g.length}"></i>`)
            .join('');
        const links = parts
            .map((g) =>
                evidenceButton(
                    g,
                    periodName(g) + ' · ' + one(g.length, 'ride') + ' ' + place(g),
                    `<i></i><span>${periodName(g)}</span><b>${g.length} ${place(g)}</b>${icon('right', 14)}`,
                    g[0].indoor ? 'in' : 'out',
                ),
            )
            .join('');
        return wrap(
            'Indoor & outdoor · Measured rides',
            direct
                ? first[0].indoor
                    ? 'Back on<br><em>the road.</em>'
                    : 'The move<br><em>indoors.</em>'
                : 'Between<br><em>two worlds.</em>',
            lead,
            `<div class="switchArt">${panels}</div>${caption('Ride order', 'One strip · ' + rows.length + ' rides')}<div class="modeStrip" aria-hidden="true">${segments}</div><div class="modeRows">${links}</div>`,
            more('all ' + rows.length + ' rides'),
        );
    }
}
