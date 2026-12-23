import { icon, landscape } from './art.js';
import {
    range,
    sports,
    months,
    day,
    clock,
    metres,
    dist,
    dur,
    num,
    one,
    weekday,
    weekdays,
    smallDate,
    binBy,
    totals,
    sum,
    nouns,
} from './format.js';

const sameSet = (g) => [...new Set(g.map((r) => r.s))];
const elapsed = (a, b) => (Date.parse(b.start) - Date.parse(a.start)) / 1000;
const hm = (seconds) => {
    if (seconds < 60) return dur(seconds);
    if (seconds < 3600) return Math.floor(seconds / 60) + ' min';
    if (seconds >= 86370 && seconds < 86400) return 'just under 24h';
    const minutes = Math.round(seconds / 60);
    return Math.floor(minutes / 60) + 'h ' + (minutes % 60) + 'm';
};

// The cached plan holds only indexes into this year. Cross-year evidence is supplied
// separately by the profile-scoped archive and never added to the annual rows.
export function mixedPresentation(stop, rows, allRows, measured, links) {
    const scene = { ...stop, rows, a: rows.at(-1), measuredOnly: allRows.length !== measured.length };
    switch (stop.kind) {
        case 'habit': {
            const first = stop.groupBoundary;
            const band = (r) => r.runBand;
            const longer = band(rows[first]);
            const tail = rows.slice(rows.findLastIndex((r) => band(r) !== longer) + 1);
            return { ...scene, first, shorter: band(rows[0]), longer, tail, extended: links.nextRuns };
        }
        case 'thread':
            return { ...scene, groups: binBy(rows, (r) => r.date), layers: sameSet(rows).sort() };
        case 'lead': {
            const ranks = binBy(rows, (r) => r.s)
                .map((rs) => ({ s: rs[0].s, rows: rs, ...totals(rs) }))
                .sort((a, b) => b.count - a.count);
            return { ...scene, ranks, most: ranks[0], walker: ranks.find((v) => v.s === 2), start: rows[0].m };
        }
        case 'orbit':
            return { ...scene, seconds: elapsed(rows[0], scene.a) };
        case 'pairsOnFoot': {
            const pairs = binBy(rows, (r) => r.date);
            return { ...scene, pairs, links: pairs.map((g) => [g.find((r) => r.s === 2), g.find((r) => r.s === 3)]) };
        }
        case 'strokes': {
            const cross = stop.groupBoundary,
                rest = rows.slice(cross);
            return { ...scene, a: rest[0], cross, rest, hits: rest.filter((r) => r.metres >= 1000) };
        }
        case 'hidden': {
            const run = allRows[stop.anchorIndex];
            const history = allRows.slice(0, stop.anchorIndex + 1).filter((r) => r.s === 1 && r.hasMeasurements);
            const before = stop.before;
            return {
                ...scene,
                run,
                history,
                before,
                after: before + run.metres,
                target: stop.milestone,
            };
        }
        case 'farewell':
            return { ...scene, walks: [scene.a, links.nextWalk] };
        case 'midnight':
            return { ...scene, walks: [links.previousWalk, scene.a] };
    }
}

export function changeLayer(button) {
    const scene = button.closest('.mx');
    const view = button.dataset.mx;
    if (scene.dataset.view === view) return;
    const chart = scene.querySelector('.mxRanks');
    if (chart) {
        const bars = [...chart.children];
        const position = (b) => Number(b.firstElementChild.style.getPropertyValue(view === 'time' ? '--pos' : '--idx'));
        const before = bars.map((b) => b.getBoundingClientRect().top);
        for (const bar of [...bars].sort((a, b) => position(a) - position(b))) chart.append(bar);
        // Move only the decorative bars. Labels, focus and hit targets immediately
        // share the new order, even during two rapid direction changes.
        if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
            bars.forEach((bar, i) =>
                bar.querySelector('i').animate(
                    [
                        { transform: 'translateY(' + (before[i] - bar.getBoundingClientRect().top) + 'px)' },
                        { transform: 'none' },
                    ],
                    { duration: 570, easing: 'ease-in-out' },
                ),
            );
    }
    scene.dataset.view = view;
    for (const b of scene.querySelectorAll('[data-mx]')) b.setAttribute('aria-pressed', String(b === button));
    return scene.querySelector('[data-message="' + view + '"]')?.innerText.replaceAll('\n', ' ') || button.textContent;
}
const tint = ['#71e6bf', '#ffac75', '#96c6ff', '#deaeff'];
export function mixedScene(stop, { kicker, rowButton, evidenceButton: ev, secondBeat, extra }) {
    const { a, rows, kind } = stop;
    const tag = (text, other = '') => `<div class="rideCap"><span>${text}</span><span>${other}</span></div>`;
    const more = (list, label) => rowButton(label, list, 'See ' + label);
    const choice = (group, state, items) =>
        `<div class="mxToggle" role="group" aria-label="${group}">${items.map(([v, label]) => `<button data-mx="${v}" aria-pressed="${v === state}">${label}</button>`).join('')}</div>`;
    const card = (
        eyebrow,
        title,
        copy,
        visual,
        tools,
        hint = '',
        view = '',
    ) => `<article class="rideScene mx reveal mx-${kind}" data-view="${view}">
        ${landscape(0, 'mix' + kind, a)}
        <div class="story">${kicker(stop.measuredOnly ? eyebrow + ' · Measured activities' : eyebrow)}<h2 tabindex="-1">${title.replaceAll('<br>', ' <br>')}</h2><p>${copy}</p>${tools}</div>
        <div class="rideVisual">${visual}${hint ? `<small class="rideHint">${hint}</small>` : ''}</div></article>`;
    const badge = (s, size = 18) =>
        `<span class="mxSymbol" data-style="color:${tint[s]}">${icon(sports[s], size)}</span>`;
    const timed = (r, css = '') =>
        ev(
            [r],
            smallDate(r) + ' · ' + sports[r.s] + ' · ' + dist(r.metres),
            `${badge(r.s)}<b>${clock(r)}</b><span>${sports[r.s]}</span><strong>${dist(r.metres)}</strong>${icon('right', 13)}`,
            'mxTime ' + css,
        );
    const yearDay = (r) => day(r, true) + ' ' + r.y;
    if (kind === 'habit') {
        const { first, shorter, longer, tail, extended } = stop,
            next = [...tail, ...extended];
        const distances = (d) => (d < 10 ? 100 * d + ' m' : num(d / 10, 1) + ' km');
        function dots(items, follow) {
            const low = distances(shorter),
                high = distances(longer);
            const x = (i) => 13 + (292 * i) / (items.length - 1);
            const dots = items
                .map((r, i) => {
                    const up = r.runBand === longer;
                    return `<circle class="mxDot" data-style="--wait:${i * Math.min(17, 1300 / items.length)}ms" cx="${x(i)}" cy="${up ? 43 : 125}" r="${i === first && !follow ? 5 : 2.35}" fill="${r.y !== a.y ? tint[2] : up ? tint[1] : '#fff1d2'}"/>`;
                })
                .join('');
            const line = follow ? tail.length : first;
            return `<svg class="mxDots" viewBox="0 0 320 157" aria-hidden="true">
                <path d="M7 43H313 M7 125H313" stroke="#afcfce66" stroke-dasharray="2 4"/>
                <text x="8" y="23">${high}</text><text x="8" y="105">${low}</text>
                <path d="M${x(line) - 2.5} 31v113" stroke="#fdd892" opacity=".8" stroke-dasharray="3 4"/>
                ${dots}<text text-anchor="end" x="310" y="23">${follow ? extended[0].y + ' begins at run ' + (line + 1) : day(rows[first], true) + ' · run ' + (first + 1)}</text></svg>`;
        }
        const period = (g, t) =>
            ev(
                g,
                t,
                `<span><i class="mxYearDot" data-style="--ink:${g[0].y !== a.y ? tint[2] : Math.round(g[0].metres / 100) === longer ? tint[1] : '#fff1d2'}"></i>${t}</span><strong>${one(g.length, 'run')} ${icon('right', 14)}</strong>`,
                'mxLink',
            );
        return card(
            'Running · ' + a.y,
            `${distances(shorter)}.<br><em>Then ${distances(longer)}.</em>`,
            `Your first <b>${first} runs</b> were around ${distances(shorter)}. On ${day(rows[first])} you ran ${distances(longer)} for the first time that year. By ${day(tail[0])}, it had become your usual distance.`,
            (extended.length
                ? choice('Running distance', 'year', [
                      ['year', String(a.y)],
                      ['follow', 'Follow into ' + extended[0].y],
                  ])
                : '') +
                `<div data-message="year">${tag('One dot per run', 'In order of start')}${dots(rows, false)}
            ${period(
                rows.filter((r) => r.runBand === shorter),
                'Around ' + distances(shorter),
            )}
            ${period(
                rows.filter((r) => r.runBand === longer),
                'Around ' + distances(longer),
            )}</div>` +
                (extended.length
                    ? `<div data-message="follow">${tag(one(next.length, 'run') + ' in a row', distances(longer) + ' each, rounded')}${dots(next, true)}
            ${period(tail, yearDay(tail[0]) + ' onwards')}${period(extended, 'Through ' + yearDay(extended.at(-1)))}</div>`
                    : ''),
            more(rows, 'all ' + one(rows.length, 'run') + ' in ' + a.y),
            'Distances rounded to the nearest 100 m',
            'year',
        );
    }
    if (kind === 'thread') {
        const { layers, groups } = stop;
        const each = layers
            .map((s) => ({ s, list: groups.filter((g) => g.every((r) => r.s === s)) }))
            .filter((x) => x.list.length);
        const shared = groups.filter((g) => sameSet(g).length > 1);
        const count = groups.filter((g) => g.some((r) => r.s === layers[0])).length;
        const blocks = groups
            .map((g, i) => {
                const types = sameSet(g).sort(),
                    label = day(g[0]) + ' · ' + types.map((s) => sports[s]).join(' and ');
                return ev(
                    g,
                    label,
                    `${types.map((s) => `<i class="piece p${layers.indexOf(s)}" data-style="--tone:${tint[s]};--wait:${layers.indexOf(s) * 530 + i * Math.min(8, 450 / groups.length)}ms"></i>`).join('')}<b>${g[0].d}</b>`,
                    'mxDay',
                );
            })
            .join('');
        const key = each
            .map(({ s, list }) =>
                ev(
                    list.flat(),
                    sports[s] + ' only · ' + one(list.length, 'day'),
                    `${badge(s)}${sports[s]} only <b>${list.length}</b>`,
                    'mxKey',
                ),
            )
            .join('');
        return card(
            'An unbroken streak',
            `A streak <em>shared by ${layers.length} sports.</em>`,
            `From <b>${day(rows[0])} to ${day(a)}</b> you logged something on each of the ${groups.length} days. ${sports[layers[0]]} covered ${count} days. ${layers.length === 2 ? sports[layers[1]] : 'The other sports'} filled all ${groups.length - count} gaps.`,
            choice('Show streak layers', 'full', [
                ['solo', sports[layers[0]] + ' layer'],
                ['full', 'All sports'],
            ]) +
                `<div class="mxGrid" data-style="--start:${weekday(rows[0]) + 1}">${weekdays.map((s) => `<small>${s.slice(0, 2)}</small>`).join('')}${blocks}</div>
            <div data-message="solo">${count} of ${groups.length} days included ${sports[layers[0]].toLowerCase()}.</div>
            <div data-message="full">${groups.length} of ${groups.length} active days</div>
            <div class="mxKeys">${key}${shared.length ? ev(shared.flat(), 'Days with multiple sports', `${icon('layers', 16)} Multiple <b>${shared.length}</b>`, 'mxKey') : ''}</div>`,
            more(rows, 'all ' + one(rows.length, 'activity')),
            'Select a day · totals cover the full streak',
            'full',
        );
    }
    if (kind === 'lead') {
        const { ranks, walker, most, start } = stop;
        const times = [...ranks].sort((a, b) => b.seconds - a.seconds);
        const list = times
            .map((v) =>
                ev(
                    v.rows,
                    sports[v.s] + ' · ' + one(v.count, 'activity') + ' · ' + dur(v.seconds),
                    `<span class="mxRankInner" data-style="--idx:${ranks.indexOf(v)};--pos:${times.indexOf(v)};--count:${(100 * v.count) / most.count}%;--span:${(100 * v.seconds) / walker.seconds}%;--tone:${tint[v.s]}">
              ${badge(v.s)} ${sports[v.s]}<b class="mxByCount">${v.count}</b><b class="mxByTime">${dur(v.seconds)}</b><i></i></span>`,
                    'mxRank',
                ),
            )
            .join('');
        return card(
            months[start] + ' – ' + months[start + 2],
            'Walking took <em>the lead.</em>',
            `You logged <b>${most.count} rides</b> and ${walker.count} walks. Walking took the most time, with <b>${dur(walker.seconds)}</b> on foot.`,
            choice('Rank sports by', 'time', [
                ['count', 'Activities'],
                ['time', 'Moving time'],
            ]) +
                `<div class="mxRanks" data-style="--n:${ranks.length}">${list}</div>
            <div data-message="count">Cycling led by ${most.count - ranks[1].count} activities.</div>
            <div data-message="time">Walking led by ${dur(walker.seconds - times[1].seconds)}.</div>`,
            more(rows, 'all ' + one(rows.length, 'activity')),
            'Select a sport to explore its activities.',
            'time',
        );
    }
    if (kind === 'orbit') {
        const { seconds } = stop,
            first = rows[0],
            turn = first.minutes / 4,
            localSpan = (a.ordinal - first.ordinal) * 1440 + a.minutes - first.minutes;
        // A single sweep cannot represent a repeated or missing local hour.
        const clockChanged = Math.abs(localSpan * 60 - seconds) > 2;
        const dial = `<svg class="mxDial" viewBox="-125 -124 250 248" aria-hidden="true">
          <circle r="92" fill="#081e2f" stroke="#3b5567" stroke-width="8"/>
          <circle class="mxSweep" display="${clockChanged ? 'none' : 'inline'}" r="92" transform="rotate(${turn - 90})" pathLength="1" stroke-dasharray="${Math.min(1, Math.max(0, localSpan / 1440))} 1" stroke="#bae0d4" fill="none" stroke-width="3"/>
          ${range(24, (i) => `<path stroke="#bcead9" opacity=".6" transform="rotate(${i * 15})" d="M0 -77v${i % 6 ? 3 : 8}"/>`).join('')}
          <g class="mxHand" display="${clockChanged ? 'none' : 'inline'}" data-style="--from:${turn}deg;--to:${turn + localSpan / 4}deg"><path stroke="#fff1b6" stroke-width="1.5" d="M0 -56V-86"/></g>
          ${rows.map((r, i) => `<g transform="rotate(${r.minutes / 4})"><circle cy="-92" r="${i === rows.length - 1 ? 6.6 : 5.5}" stroke="#0a222f" stroke-width="2" fill="${tint[r.s]}"/></g>`).join('')}
          <g text-anchor="middle" fill="#d4eade" font-size="12"><text y="-108">00</text><text y="4" x="112">06</text><text y="116">12</text><text x="-112" y="4">18</text>
          <text y="2" fill="#fff" font-size="22" font-weight="750">${hm(seconds)}</text><text y="21">between starts</text></g></svg>`;
        return card(
            'Around the clock',
            'Before the clock <em>came round.</em>',
            `From a ${nouns[first.s]} at <b>${clock(first)} on ${day(first)}</b> to a ${nouns[a.s]} at <b>${clock(a)} on ${day(a)}</b>. Your ${rows.length} starts covered all four sports in ${hm(seconds)}.`,
            dial +
                `<div class="mxWindow">${binBy(rows, (r) => r.date)
                    .map(
                        (g) =>
                            `<div><b>${day(g[0], true)}</b>${g.map((r) => ev([r], sports[r.s] + ' · ' + smallDate(r), `${badge(r.s)}${clock(r)} <span>${nouns[r.s]}</span>`, 'mxSlot')).join('')}</div>`,
                    )
                    .join('')}</div>`,
            more(rows, 'all ' + one(rows.length, 'activity')),
            clockChanged
                ? 'Local starts · elapsed time accounts for the clock change'
                : 'Local starts · midnight at the top',
        );
    }
    if (kind === 'pairsOnFoot') {
        const { pairs, links } = stop;
        const axisStart = Math.min(22, Math.floor(Math.min(...rows.map((r) => r.minutes)) / 120) * 2);
        const xHour = (h) => 10 + (300 * (h - axisStart)) / (24 - axisStart);
        const spacing = Math.max(2, Math.ceil((24 - axisStart) / 8) * 2);
        const ticks = range(Math.ceil((24 - axisStart) / spacing), (i) => axisStart + i * spacing).concat(24);

        const line = links
            .map(([p, q], i) => {
                const x = xHour(p.minutes / 60),
                    xx = xHour(q.minutes / 60);
                const y = 13 + i * 11;
                return `<g class="mxCord" data-style="--wait:${i * Math.min(44, 1500 / links.length)}ms">
             <path d="M${x} ${y} C${x + 12} ${y - 13} ${xx - 16} ${y + 13} ${xx} ${y}" stroke="url(#mxCordPaint)" fill="none" stroke-width="2.6"/>
             <circle fill="${tint[2]}" cx="${x}" cy="${y}" r="3.5"/><circle fill="${tint[3]}" cx="${xx}" cy="${y}" r="3.5"/></g>`;
            })
            .join('');
        const yarn = `<svg class="mxArcs" viewBox="0 0 320 ${links.length * 11 + 34}" aria-hidden="true">
            <defs><linearGradient id="mxCordPaint"><stop stop-color="${tint[2]}"/><stop offset="1" stop-color="${tint[3]}"/></linearGradient></defs>
            ${ticks.map((h) => `<path stroke="#bcead933" stroke-dasharray="3 3" d="M${xHour(h)} 4v${links.length * 11 + 4}"/><text x="${xHour(h)}" y="${links.length * 11 + 24}" text-anchor="middle" fill="#c5e1e8" font-size="13">${h === 24 ? '00' : h}</text>`).join('')}
            ${line}</svg>`;
        const sample = links.map(([p, q], i) => ({ p, q, i, gap: elapsed(p, q) })).sort((a, b) => a.gap - b.gap);
        const example = (item, which) =>
            ev(
                pairs[item.i],
                day(item.p) + ' · ' + which,
                `<span>${which} · ${day(item.p, true)}</span><strong>${hm(item.gap)} ${icon('right', 13)}</strong>`,
                'mxLink',
            );
        return card(
            'Walking & rowing',
            'The walk <em>came first.</em>',
            `On <b>${pairs.length} days</b> you logged both. Every time, the walk started first. The gap between starts ranged from ${hm(sample[0].gap)} to ${hm(sample.at(-1).gap)}.`,
            tag(day(rows[0], true) + ' – ' + day(a, true), 'Local start hour') +
                `<div class="mxEnds"><span>${badge(2)}Walk</span><span>Row${badge(3)}</span></div>` +
                yarn +
                example(sample[0], 'Closest') +
                example(sample.at(-1), 'Furthest apart'),
            more(rows, one(rows.length, 'activity') + ' across ' + one(pairs.length, 'day')),
            'First walk to first row per date' + (rows.length > 2 * pairs.length ? ' · all sessions in the list' : ''),
        );
    }
    if (kind === 'strokes') {
        const { cross, rest, hits } = stop;
        const initial = rows.slice(0, cross + 3),
            top = Math.max(...initial.map((r) => r.metres), 1050);
        const x = (m) => 9 + (296 * m) / top;
        const lines = initial
            .map((r, i) => {
                const y = 18 + i * 24;
                return `<g><path fill="none" stroke="#abd7ed44" d="M9 ${y}h298"/>
            <path class="mxWaterLine" data-style="--wait:${i * 195}ms" d="M9 ${y}H${x(r.metres)}" stroke="${i < cross ? '#90bce7' : tint[3]}" stroke-width="5.5" stroke-linecap="round" pathLength="1"/>
            <circle class="mxDot" data-style="--wait:${i * 195 + 450}ms" cx="${x(r.metres)}" cy="${y}" r="3.4" fill="white"/></g>`;
            })
            .join('');
        const lake = `<svg class="mxLake" viewBox="0 0 320 87" aria-hidden="true">
         <defs><linearGradient id="reflections" x2="0" y2="1"><stop stop-color="#aa79b3" stop-opacity=".45"/><stop offset="1" stop-color="#123644" stop-opacity=".2"/></linearGradient></defs>
         <circle cx="238" cy="29" r="20" fill="#ffe1a3"/><path fill="#385a72" d="M0 49 47 26 78 39 130 23 207 47 290 27 320 35V60H0Z"/>
         <path fill="#22425d" d="M0 34 47 50 91 45 147 51 203 48 294 36 320 35V58H0Z"/>
         <path fill="url(#reflections)" d="M0 52H320V87H0Z"/>
         ${range(12, (i) => `<path stroke="${i % 3 ? '#8eb1ce66' : '#f3d09acc'}" d="M${(i * 67 + 233) % 302} ${56 + i * 2.6}h${12 + i}"/>`).join('')}
         <g class="mxBoat" fill="#edd4ff"><circle r="4.3" cx="133" cy="32"/><path d="M84 55Q139 58 193 54L183 60H95Z"/>
         <path fill="none" stroke="#edd4ff" stroke-width="3.5" stroke-linecap="round" d="M133 39l8 13h-11l-9-5-7 7M132 39l-15 6M117 45l42 19M155 63l7 2"/></g></svg>`;
        return card(
            'Your rowing debut',
            'Finding <em>your stroke.</em>',
            `Your first ${cross} sessions were ${rows
                .slice(0, cross)
                .map((r) => metres(r.metres))
                .join(', ')
                .replace(
                    /, ([^,]+)$/,
                    ' and $1',
                )}. Starting on ${day(a)}, <b>${hits.length} of the next ${rest.length}</b> reached a kilometre.`,
            lake +
                tag('First ' + initial.length + ' sessions', 'Recorded distance') +
                `<div class="mxWater" data-style="--bars:${initial.length}"><svg viewBox="0 0 320 ${initial.length * 24 + 16}" aria-hidden="true">${lines}<path d="M${x(1000)} 5v${24 * initial.length - 6}" stroke="#ffdf92" stroke-dasharray="4 3"/><text x="${Math.max(20, x(1000))}" y="${24 * initial.length + 13}" text-anchor="middle" fill="#ffdf92" font-size="14">1 km</text></svg>
        <div>${initial.map((r) => `<span>${metres(r.metres)}</span>`).join('')}</div></div>` +
                ev(
                    hits,
                    'At least 1 km',
                    `<span>At least 1 km</span><strong>${one(hits.length, 'row')} ${icon('right', 13)}</strong>`,
                    'mxLink',
                ),
            more(rows, 'all ' + one(rows.length, 'row')),
            'Illustrated water · bars show recorded metres',
        );
    }
    if (kind === 'hidden') {
        const { before, after, target, run, history } = stop;
        const detail = secondBeat
            ? `<div class="mxMeter">${tag('Running this year', day(run, true))}
           <strong class="mxTotals"><span><small>Before</small>${num(before / 1000, 2)} km</span><span><small>After</small>${num(after / 1000, 2)} km</span></strong>
           <div class="mxGauge" data-style="--marker:${(100 * (target - before)) / run.metres}%"><i></i><b>${target / 1000} km</b></div></div>`
            : '';
        return card(
            day(a) + ' · ' + (secondBeat ? 'Inside the run' : stop.ties > 1 ? 'A busy day' : 'Your busiest day'),
            secondBeat
                ? `The run that <em>made it ${target / 1000} km.</em>`
                : 'Can you spot <em>the milestone?</em>',
            secondBeat
                ? `You were <b>${metres(target - before)}</b> short. Your ${dist(run.metres)} run at ${clock(run)} took your running total ${after === target ? 'to' : 'past'} ${target / 1000} km for the year.`
                : `${rows.length} starts across ${one(sameSet(rows).length, 'sport')}. Your first start was at ${clock(rows[0])} and your last at ${clock(a)}. ${stop.ties > 1 ? 'This was one of your busiest days.' : 'No other day had as many starts.'} One deserves a closer look.`,
            tag(day(a) + ' ' + a.y, 'Local starts') +
                `<div class="mxList ${secondBeat ? 'focusRun' : ''}">${rows.map((r) => timed(r, r === run ? 'featured' : '')).join('')}</div>` +
                detail,
            (secondBeat
                ? more(history, one(history.length, 'run') + ' up to this point')
                : more(rows, 'all ' + one(rows.length, 'activity'))) +
                (extra
                    ? `<button class="evidence" data-do="inspect">${secondBeat ? 'See the day' : 'Look closer'}</button>`
                    : ''),
            '',
        );
    }
    if (kind === 'farewell' || kind === 'midnight') {
        const [p, q] = stop.walks,
            start = kind === 'midnight';
        const night = `<svg class="mxBridge" viewBox="0 0 320 132" aria-hidden="true">
          ${range(23, (i) => `<circle cx="${(i * 113 + 27) % 320}" cy="${(i * 31 + 2) % 58}" r="${0.6 + (i % 3) * 0.55}" fill="#f3e5b6" opacity=".8"/>`).join('')}
          <path fill="#ffe598" d="M81 11a18 18 0 1 0 21 22A19 19 0 0 1 81 11"/>
          <path fill="#426585" d="M0 73 58 34 94 63 139 44 179 78 265 38 320 77V128H0Z"/>
          <path fill="#1e4557" d="M0 57Q59 98 125 73T320 59V132H0Z"/>
          <path fill="#0b2936" d="M0 86Q88 62 162 95T320 84V132H0Z"/>
          <path d="M160 4V120" stroke="#e1edfa77" stroke-dasharray="3 4"/>
          <text x="160" y="23" text-anchor="middle" font-size="13" fill="#fff">00:00</text>
          <path class="mxWalk" pathLength="1" stroke-width="3" stroke="#bad7ff" fill="none" d="M28 103 Q84 68 160 99${start ? 'T292 95' : ''}"/>
          <circle r="5" cx="28" cy="103" fill="#ffda8b"/>${start ? '<circle class="mxDot" data-style="--wait:900ms" r="5" cx="292" cy="95" fill="#ffda8b"/>' : ''}</svg>`;
        const rec = (r) =>
            ev(
                [r],
                yearDay(r) + ' · ' + clock(r),
                `${badge(r.s, 22)}<span>${yearDay(r)}<strong>${clock(r)}</strong></span><span><b>${num(r.metres, 1)} m</b>${dur(r.seconds)}</span>${icon('right', 14)}`,
                'mxWalkRow',
            );
        return card(
            start ? 'The first outing' : 'The last outing',
            start ? `You walked<br><em>into ${q.y}.</em>` : `You walked<br><em>out of ${p.y}.</em>`,
            start
                ? `Two walks, <b>${hm(elapsed(p, q))} between starts.</b> Their recorded distances differed by just <b>${num(Math.abs(q.metres - p.metres), 1)}&nbsp;m.</b>`
                : `At <b>${clock(p)} on ${day(p)}</b> you set out for your last walk of the year. Your next one started ${hm(elapsed(p, q))} later.`,
            night + rec(p) + (start ? rec(q) : ''),
            more(start ? [p, q] : [p], start ? 'both walks' : 'this walk'),
            start
                ? 'Only the January walk counts towards ' + q.y + '.'
                : 'Open ' + q.y + ' to see where the path leads.',
        );
    }
}
