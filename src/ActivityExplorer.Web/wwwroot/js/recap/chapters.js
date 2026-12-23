import { icon } from './art.js';
import { printArt } from './prints.js';
import { best, binBy, day, dist, dur, metres, months, num, one, range, sports, sum, weekday, weekdays } from './format.js';

export function chapterPresentation(scene, monthly, earlierRecords) {
    const { rows, a, kind } = scene;
    switch (kind) {
        case 'rivals':
            return { ...scene, far: rows.find((r) => r.index === scene.farIndex), long: rows.find((r) => r.index === scene.longIndex) };
        case 'journal':
        case 'calendarDuel': {
            const pair = [...new Set(rows.map((r) => monthly[r.m]))];
            return { ...scene, topDays: pair, maxCount: monthly[scene.countMonth], maxDistance: monthly[scene.distanceMonth] };
        }
        case 'diary':
        case 'summer':
            return { ...scene, month: monthly[a.m] };
        case 'room':
            return { ...scene, indoors: rows.filter((b) => b.indoor), outdoors: rows.filter((b) => !b.indoor) };
        case 'breakaway':
            return { ...scene, before: rows.slice(0, -1), odd: a };
        case 'history':
            return { ...scene, rows: [...earlierRecords, a] };
        case 'lanes':
            return { ...scene, run: rows[0] };
        default:
            return scene;
    }
}

function journalMonth(mm, year, ev, summary, sharedMax) {
    const days = new Date(Date.UTC(year, mm.i + 1, 0)).getUTCDate();
    const offset = (new Date(Date.UTC(year, mm.i, 1)).getUTCDay() + 6) % 7;
    const group = range(days, (j) => mm.rows.filter((r) => r.d === j + 1));
    const top = sharedMax || Math.max(...group.map((g) => g.length));
    return ev(
        mm.rows,
        mm.label + ' · ' + summary,
        `<span class="pageDate">${mm.label}<small>${year}</small></span>
    <span class="journalGrid" aria-hidden="true">${'MTWTFSS'
        .split('')
        .map((v) => '<small>' + v + '</small>')
        .join(
            '',
        )}${'<i></i>'.repeat(offset)}${group.map((g, i) => `<i class="${g.length ? 'written' : ''}" data-style="--wait:${i * 11}ms;--density:${0.38 + (g.length / top) * 0.62}">${sharedMax ? g.length || '' : i + 1}</i>`).join('')}</span>
    <span class="pageFoot">${summary}</span>`,
        'journalPage',
    );
}
export function chapterScene(s, m, second, kick, more, ev, rank = 3) {
    const { rows: r, a, kind: k } = s;
    const link = (title, rows = r) => more(title, rows);
    const copy = (label, h, p, detail = '') =>
        `<div class="chapText">${kick(label)}<h2 tabindex="-1">${h}</h2><p>${p}</p>${detail}</div>`;
    const stage = (body, type = '') => `<article class="chScene reveal ${s.treatment} ${type}">${body}</article>`;
    if (k === 'triple') {
        const keys = [
            ['route', 'Distance', dist(a.metres)],
            ['clock', 'Moving time', dur(a.seconds)],
            ['mountain', 'Ascent', metres(a.up)],
        ];
        return stage(
            copy(
                day(a),
                'One ride <em>took all three.</em>',
                'Your longest ride also took the most moving time and logged the most ascent.',
                link('See the ride'),
            ) +
                `<div class="converge"><div class="gauges">${keys.map(([i, l, v], idx) => `<div data-style="--wait:${idx * 180}ms">${icon(i, 23)}<small>${l}</small><strong>${v}</strong></div>`).join('')}</div>
        <svg viewBox="0 0 450 90" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.4">${[75, 225, 375].map((x) => `<path pathLength="1" d="M${x} 3 C${x} 48 225 33 225 84"/>`).join('')}</g><circle cx="225" cy="84" r="5" fill="currentColor"/></svg>
        <div class="seal">${icon('Cycling', 23)}${day(a)}<span>${a.y}</span></div></div>`,
            'chSplit',
        );
    }
    if (k === 'rivals') {
        const winner = (v, win) =>
            `<strong class="${win ? 'lcdWin' : ''}">${v}${win ? '<small>BEST</small>' : ''}</strong>`;
        const rivals = r
            .map((b) =>
                ev(
                    [b],
                    day(b) + ' · ' + dist(b.metres) + ' · ' + dur(b.seconds),
                    `<span>${day(b, true)}</span>${winner(dist(b.metres), b === s.far)}${winner(dur(b.seconds), b === s.long)}`,
                    'lcdRow',
                ),
            )
            .join('');
        return stage(
            copy(
                'Ride comparison',
                'Further, <em>in less time.</em>',
                `The ride on ${day(s.far)} went <b>${dist(s.far.metres - s.long.metres).replace(' ', '&nbsp;')} further</b>. The ride on ${day(s.long)} led the year for moving time and ascent (${metres(s.long.up)}).`,
                link('Compare both rides'),
            ) +
                `<div class="handle"><div class="computer"><div class="computerHead">${icon('Cycling', 17)} TRAIL <span>${m.year} &nbsp; ▰▰▰</span></div><div class="lcd"><div class="lcdLabels"><small>RIDE</small><small>DISTANCE</small><small>MOVING</small></div>${rivals}</div><div class="deviceButtons"><i></i><b></b><i></i></div></div></div>`,
            'chSplit',
        );
    }
    if (k === 'journal') {
        const [left, right] = s.topDays;
        return stage(
            copy(
                'Two months tied',
                '<em>' + left.days + '</em> days each.',
                `${left.label} and ${right.label} tied for the most days with measured rides.` +
                    (Math.abs(left.metres - right.metres) >= 1 ? ` You covered <b>${dist(Math.abs(left.metres - right.metres))} more</b> in ${best(s.topDays, 'metres').label}.` : ''),
            ) +
                `<div class="tieMonths">${s.topDays.map((mm) => ev(mm.rows, mm.label + ' · ' + dist(mm.metres), `<small>${mm.label}</small><i aria-hidden="true">${'● '.repeat(mm.days)}</i><b>${dist(mm.metres)}</b>`, 'tieMonth')).join('')}</div>`,
            'chWide',
        );
    }
    if (k === 'diary') {
        const mm = s.month;
        return stage(
            copy(
                'From the training journal',
                `A busy <em>${mm.label}.</em>`,
                `You logged more measured rides in ${mm.label} than in any other month. <b>${one(mm.count, 'ride')}</b> across ${one(mm.days, 'day')} added up to ${dist(mm.metres)}.`,
                '<small class="pageHint">Circled dates show measured rides. Select the page to see them.</small>',
            ) +
                `<div class="paperBook">${journalMonth(mm, m.year, ev, one(mm.days, 'day') + ' · ' + dist(mm.metres))}</div>`,
            'chSplit',
        );
    }
    if (s.treatment === 'clue') {
        const shown = s.shown;
        const trails = s.route.paths
            .map(
                (points, i) =>
                    `<polyline class="roadLine road${i}" pathLength="1" points="${points.join(' ')}" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`,
            )
            .join('');
        return stage(
            `<div class="mapField rideVisual"><svg class="routeSheet" viewBox="-35 -26 390 374" aria-hidden="true"><defs><pattern id="localGrid" width="30" height="30" patternUnits="userSpaceOnUse"><path d="M0 30V0H30" fill="none" stroke="#90d5db" opacity=".21"/></pattern></defs><rect x="-35" y="-26" width="390" height="374" fill="url(#localGrid)"/>${trails}<path d="M324 22l7 -20 7 20-7 -4Z" fill="#c6dedb"/><text x="331" y="-3" text-anchor="middle" fill="#e1edee" font-size="12">N</text></svg>
        <div class="mapCtrl" role="group" aria-label="Visible GPS traces"><button data-trace="both" aria-pressed="true">Both</button>${shown.map((q, i) => `<button data-trace="${i}" aria-pressed="false"><i></i>${day(q, true)}</button>`).join('')}</div></div>` +
                copy(
                    'The answer · Outdoor GPS',
                    'You knew <em>the way.</em>',
                    `Both rides from the distance puzzle were among <b>${r.length} rides on similar roads</b>. Compare the outlines from ${day(shown[0])} and ${day(shown[1])}.`,
                    link('See the ' + r.length + ' rides') +
                        '<small class="pageHint">Simplified GPS traces · same scale</small>',
                ),
            'chSplit',
        );
    }
    if (k === 'summer') {
        const start = Math.max(0, Math.min(9, s.month.i - 1));
        const cards = m.monthly.slice(start, start + 3).map((mm, i) => {
            const body = seasonPrint(i) + `<span>${mm.label}</span><b>${dist(mm.metres)}</b><small>${one(mm.count, 'ride')}</small>`;
            return mm.count
                ? ev(mm.rows, mm.label + ' · ' + dist(mm.metres), body, 'seasonCard')
                : `<div class="seasonCard">${body}</div>`;
        });
        return stage(
            `<div class="seasonPanels">${cards.join('')}</div>` +
                copy(
                    'On the open road',
                    `On the road <em>in ${s.month.label}.</em>`,
                    `Your biggest month by distance came entirely outdoors. ${s.month.count} measured rides accounted for <b>${num((s.month.metres / m.all.metres) * 100)}%</b> of your year’s kilometres.`,
                ),
            'chWide',
        );
    }
    if (k === 'room') {
        const { indoors: inside, outdoors: outside } = s;
        const sums = [outside, inside]
            .map((rows, i) =>
                ev(
                    rows,
                    i ? 'Indoor rides' : 'Outdoor rides',
                    `<small>${i ? 'Indoors' : 'Outdoors'}</small><b>${one(rows.length, 'ride')}</b><span>${dist(sum(rows, 'metres'))}</span>`,
                    'venue',
                ),
            )
            .join('');
        return stage(
            copy(
                'The training room',
                'More rides <em>indoors.</em>',
                `The indoor rides outnumbered the outdoor ones. But outdoors still led by <b>${dist(sum(outside, 'metres') - sum(inside, 'metres'))}</b>.`,
                `<div class="venueRow">${sums}</div>`,
            ) + trainerArt(),
            'chSplit',
        );
    }
    if (s.treatment === 'countdown') {
        const pane = (b, i) =>
            `<div data-rank="${3 - i}" ${3 - i === rank ? '' : 'hidden'}><small>${day(b)} · ${b.indoor ? 'Indoor' : 'Outdoor'} ride</small><strong>${metres(b.up)}</strong>${more('Ride ' + (3 - i), [b], 'View this ride')}</div>`;
        return stage(
            `<div class="snowArt">${printArt(m, 'snow', 1)}</div>` +
                copy(
                    'The summit',
                    'Count down <em>the top three.</em>',
                    `<b>${r.length}${r.every((b) => b.indoor) ? ' indoor' : ''} rides</b> reached 1,000 m of recorded ascent. Count down the three biggest totals or select a rank.`,
                    '<button class="evidence" data-do="range">Show all ' +
                        r.length +
                        ' peaks ' +
                        icon('mountain', 18) +
                        '</button>',
                ) +
                `<div class="summitBoard"><div class="rankPick" role="group" aria-label="Rank by recorded ascent">${s.podium.map((b, i) => `<button data-place="${3 - i}" aria-label="Rank ${3 - i}" aria-pressed="${3 - i === rank}">${3 - i}</button>`).join('')}</div>${s.podium.map(pane).join('')}</div>`,
            'chSplit',
        );
    }
    if (k === 'breakaway') {
        const { before, odd } = s;
        const name = weekdays[weekday(odd)];
        const combined = sum(before, 'metres');
        const list = second ? r : before;
        const bars = list
            .map((b) =>
                ev(
                    [b],
                    day(b) + ' · ' + dist(b.metres),
                    `<span>${dist(b.metres)}</span><i data-style="--v:${b.metres / odd.metres}"></i><small>${day(b, true)}</small>`,
                    'oddBar' + (b === odd ? ' tall' : ''),
                ),
            )
            .join('');
        return stage(
            copy(
                'The exception',
                second ? `One ${name} <em>broke the pattern.</em>` : `How far <em>on ${name}?</em>`,
                second
                    ? `On ${day(odd)} you rode <b>${dist(odd.metres).replace(' ', '&nbsp;')}</b>. The previous ${before.length} measured rides added up to ${dist(combined)}.`
                    : `${before.length} measured rides, each close to ${s.km} km. Then came the ride on ${day(odd)}.`,
            ) +
                `<div class="oddBars" data-style="--n:${r.length}">${bars}${second ? '' : `<div class="oddMystery"><b>?</b><small>${day(odd, true)}</small></div>`}</div>`,
            'chWide',
        );
    }
    if (k === 'history') {
        const path = r.map((b, i) => [
            70 + (i * 860) / (r.length - 1),
            240 - (185 * (b.metres - r[0].metres)) / (a.metres - r[0].metres),
        ]);
        const line = path
            .map(([x, y], i) => {
                if (!i) return 'M' + x + ' ' + y;
                let [prev, py] = path[i - 1];
                const half = (x + prev) / 2;
                return `C${half} ${py},${half} ${y},${x} ${y}`;
            })
            .join(' ');
        return stage(
            `<div class="roadArt">${printArt(m, 'past', 1)}</div>` +
                copy(
                    'Across the archive',
                    `The road <em>to ${day(a, true)}.</em>`,
                    `Your longest ride in each record-setting year. ${dist(r[0].metres)} in ${r[0].y} became <b>${dist(a.metres)}</b> in ${m.year}.`,
                ) +
                `<div class="longRoad${r.length > 5 ? ' many' : ''}"><svg viewBox="0 0 1000 300" preserveAspectRatio="none" aria-hidden="true"><path d="${line}" fill="none" stroke="#051e32" stroke-width="24" opacity=".8"/><path d="${line}" pathLength="1" class="recordTrail" fill="none" stroke="currentColor" stroke-width="5"/></svg>
        ${r.map((b, i) => ev([b], 'Longest ride in ' + b.y + ' · ' + dist(b.metres), `<span>${b.y}</span><b>${dist(b.metres)}</b>`, 'roadPin' + (b === a ? ' latestRecord' : '')).replace('class="roadPin', `data-style="--px:${path[i][0] / 10}%;--py:${path[i][1] / 3}%;--wait:${i * 150}ms" class="roadPin`)).join('')}</div>
        <small class="roadNote">Annual bests that set a new record · illustrative road · select a year</small>`,
            'chWide',
        );
    }
    if (k === 'lanes') {
        const sportRows = [0, 1].map((n) => r.filter((b) => b.s === n));
        const grouped = range(r.at(-1).m + 1 - s.run.m, (i) => s.run.m + i);
        const bins = sportRows.map((group) => grouped.map((mi) => group.filter((b) => b.m === mi)));
        const max = Math.max(...bins.flat().map((group) => group.length));
        const paths = bins.map((g) => g.map((t, j) => [50 + 100 * j, 165 - (140 * t.length) / max]));
        return stage(
            copy(
                'Cycling and running',
                'You kept <em>riding.</em>',
                `From your first measured run on ${day(s.run)} through ${day(r.at(-1))}, you logged <b>${one(sportRows[0].length, 'ride')}</b> alongside <b>${one(sportRows[1].length, 'run')}</b>.`,
                `<div class="laneKey">${sportRows.map((rows, i) => ev(rows, sports[i] + ' since ' + day(s.run), `<i></i>${sports[i]}`, 'laneKey' + i)).join('')}</div>`,
            ) +
                `<div class="laneChart${grouped.length > 5 ? ' extended' : ''}" data-style="--n:${grouped.length}"><svg viewBox="0 0 ${100 * grouped.length} 190" preserveAspectRatio="none" aria-hidden="true">${paths.map((points, i) => `<polyline class="track${i}" points="${points.map((v) => v.join(',')).join(' ')}" pathLength="1"/>`).join('')}</svg>
         ${grouped
             .map((mi, j) =>
                 ev(
                     r.filter((b) => b.m === mi),
                     months[mi] + ' · ' + one(bins[0][j].length, 'ride') + ' and ' + one(bins[1][j].length, 'run'),
                     `<span data-style="--t:${paths[0][j][1] / 1.9}%">${bins[0][j].length}</span><span data-style="--t:${paths[1][j][1] / 1.9}%">${bins[1][j].length}</span><small>${months[mi].slice(0, 3)}</small>`,
                     'lanePoint',
                 ),
             )
             .join('')}
         <p>Starts by month · ${months[s.run.m]} from the first run</p></div>`,
            'chSplit',
        );
    }
    if (k === 'calendarDuel') {
        const pages = [s.maxDistance, s.maxCount];
        const high = Math.max(...binBy(s.rows, (b) => b.date).map((g) => g.length));
        return stage(
            copy(
                second ? 'The distance' : 'The starts',
                second ? 'Fewer starts. <em>Over twice as far.</em>' : 'Which month <em>went further?</em>',
                second
                    ? `${s.maxDistance.label} led the year by distance. You covered <b>${dist(s.maxDistance.metres - s.maxCount.metres)} more</b> than in ${s.maxCount.label}, your busiest month by count.`
                    : `${s.maxCount.label} had the most activities of any month. Compare it with ${s.maxDistance.label}, when you recorded just ${s.maxDistance.count}.`,
                '<small class="pageHint">Each filled date shows its number of starts.</small>',
            ) +
                `<div class="paperBook">${pages.map((mm) => journalMonth(mm, m.year, ev, one(mm.count, 'start') + (second ? ' · ' + dist(mm.metres) : ''), high)).join('')}
           ${second ? `<div class="compareKm">${pages.map((mm) => `<i data-style="--v:${mm.metres / s.maxDistance.metres}"></i>`).join('')}</div>` : ''}</div>`,
            'chSplit spread',
        );
    }
    return null;
}

function seasonPrint(i) {
    const [sky, sun, far, near] = [
        ['#406e84', '#fff8c6', '#609488', '#1d544f'],
        ['#e98854', '#ffe5a0', '#b06455', '#623e52'],
        ['#4e5590', '#fae3c9', '#665282', '#35324a'],
    ][i];
    return `<svg viewBox="0 0 300 230" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
    <defs><linearGradient id="warm${i}" x2="0" y2="1"><stop stop-color="${sky}"/><stop offset="1" stop-color="${sun}"/></linearGradient></defs>
    <path d="M0 0H300V230H0Z" fill="url(#warm${i})"/>
    <circle cx="${86 + i * 50}" cy="${89 + i * 17}" r="${35 + i * 4}" fill="${sun}"/>
    <path d="M0 134Q62 ${65 + i * 58} 134 132T300 110V230H0" fill="${far}"/>
    <path d="M0 124Q120 ${220 - i * 63} 300 142V230H0" fill="${near}"/>
    <path d="M${50 + i * 40} 230Q255 186 146 174T160 136Q31 163 144 179T${100 + i * 40} 230" fill="${sun}" opacity=".79"/>
    ${range(12, (j) => `<path d="M-9 0L0 -${26 + ((j * 19) % 45)} 9 0" fill="${near}" transform="translate(${j < 6 ? j * 14 : 150 + j * 13} ${157 + Math.sin(j) * 13})"/>`).join('')}
    <g fill="none" stroke="${near}" stroke-width="2"><path d="M44 68q6 -5 12 0q6 -7 12 -3m4 -18q4 -4 9 0q4 -5 8 -2"/></g></svg>`;
}
function trainerArt() {
    return `<svg class="trainer" viewBox="0 0 540 430" aria-hidden="true">
    <defs><linearGradient id="rain" x2="0" y2="1"><stop stop-color="#1b5166"/><stop offset="1" stop-color="#91c5be"/></linearGradient>
    <linearGradient id="pine" x2=".8" y2="1"><stop stop-color="#f8b96c"/><stop offset="1" stop-color="#633a29"/></linearGradient>
    <radialGradient id="deskLamp"><stop stop-color="#ffd689" stop-opacity=".55"/><stop offset="1" stop-color="#f98e33" stop-opacity="0"/></radialGradient></defs>
    <circle cx="404" cy="158" r="151" fill="url(#deskLamp)"/>
    <rect x="61" y="12" width="247" height="230" rx="8" fill="#081e2b"/><rect x="74" y="23" width="222" height="204" fill="url(#rain)"/>
    <circle cx="132" cy="82" r="21" fill="#e1fff4"/><path fill="#336273" d="M74 165L109 135 158 165 235 123 296 162V227H74Z"/>
    ${range(15, (i) => `<path d="M-16 0L0 -${46 + ((i * 31) % 63)} 16 0Z" fill="#123545" transform="translate(${90 + i * 13} 227)"/>`).join('')}
    ${range(36, (i) => `<path d="M${83 + ((i * 67) % 209)} ${28 + ((i * 29) % 172)}l-5 12" stroke="#ebfffc" opacity=".48"/>`).join('')}
    <path d="M185 21V230M71 107H296M43 235H325" stroke="#081e2b" stroke-width="10"/>
    <path fill="url(#pine)" d="M40 265H480L540 413H0Z"/><path fill="#101c29" d="M65 327H431L465 394H22Z"/>
    <g stroke="#142329" stroke-width="13" fill="none"><path d="M426 268l13 89M476 268l17 89"/></g>
    <path d="M391 264H510" stroke="#e0ac71" stroke-width="13"/>
    <rect x="329" y="114" width="161" height="102" rx="7" fill="#0b1c28"/>
    <path d="M411 215v43m-33 0h66" stroke="#132431" stroke-width="11"/><path d="M339 204V127H480V204Z" fill="#396678"/>
    <path d="M339 178L384 151 422 184 450 140 480 172V204H339Z" fill="#699b99"/>
    <path d="M339 180L376 170 480 195V204H339Z" fill="#36525e"/><path d="M376 204Q437 193 412 172Q451 192 430 204Z" fill="#daedd9"/>
    <g fill="none"><circle cx="345" cy="294" r="69" stroke="#080f18" stroke-width="13"/><circle cx="345" cy="294" r="59" stroke="#77989c" stroke-width="3"/>
    ${range(10, (i) => `<path d="M345 294v-59" stroke="#baddd988" transform="rotate(${36 * i} 345 294)"/>`).join('')}
    <g stroke-linejoin="round" stroke-linecap="round"><path d="M67 356H179M94 356l41 -70 30 70" stroke="#25434d" stroke-width="15"/>
    <path d="M126 294L191 206 306 194 228 303 126 294M171 158L228 303M345 294L292 164" stroke="#6de0c4" stroke-width="11"/>
    <path d="M146 151h49m96 12l31 -7q36 -5 25 21l-19 10" stroke="#101c29" stroke-width="12"/>
    <g stroke="#0f2430" stroke-width="5" fill="#203742"><circle cx="125" cy="295" r="27"/><circle cx="228" cy="303" r="25"/></g>
    <path d="M119 284L229 279A24 24 0 0 1 229 327L119 307Z" stroke="#aacec3" stroke-width="2"/>
    <path d="M228 303l23 32h19" stroke="#fcce85" stroke-width="6"/></g></g>
    <path d="M413 0v53" stroke="#28222b" stroke-width="4"/><path fill="#ffc16b" d="M374 84L398 47H426L453 84Z"/><ellipse cx="413" cy="84" rx="39" ry="6" fill="#ffe4a0"/></svg>`;
}
