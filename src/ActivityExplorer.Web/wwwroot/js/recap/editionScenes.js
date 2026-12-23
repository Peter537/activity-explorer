import { icon } from './art.js';
import { printArt } from './prints.js';
import { edTints } from './daylight.js';
import {
    num,
    range,
    best,
    day,
    dur,
    dist,
    clock,
    sum,
    maxBy,
    one,
    uniqueDays,
    metres,
    months,
    nouns,
    sports,
} from './format.js';

const margin = (n, d = 2) => (n > 0 && n < 0.01 ? 'under 0.01' : num(n, d));
const elapsed = (s) => {
    const ticks = Math.round(s * 100),
        minutes = Math.floor(ticks / 6000);
    return (
        (minutes >= 60 ? Math.floor(minutes / 60) + 'h ' : '') +
        (minutes % 60) +
        'm ' +
        num((ticks % 6000) / 100, ticks % 100 ? 2 : 0) +
        's'
    );
};

// Return null for the existing renderer when the special treatment would hide important context.
export function editionScene(s, m, second, kicker, more, ev, step) {
    const { kind: k, a, rows: r, treatment: t } = s;
    const art = () => printArt(m, 'plate', (step + 1) / m.stops.length);
    const page = (tag, title, copy, visual = '', link = '', type = '') =>
        `<article class="plate reveal ${t} ${type}">${art()}<div class="plateCopy">${kicker(tag)}<h2 tabindex="-1">${title}</h2><p>${copy}</p></div>${visual}${link}</article>`;
    const see = (name, rows = r) => more(name, rows);
    const tile = (b, label, v, caption, cls = '') =>
        ev(
            [b],
            label + ' · ' + v + ' · ' + caption,
            `<small>${label}</small><strong>${v}</strong><span>${caption}</span>`,
            'edTile ' + cls,
        );
    const pair = (items) => `<div class="duet">${items.join('')}</div>`;
    if (t === 'origin' && r.every((b) => b.s === 0)) {
        const b = r[+second];
        return page(
            second ? 'The next day' : 'The first entry',
            second ? `Then <em>${dist(b.metres)}.</em>` : `Just <em>${dist(b.metres)}.</em>`,
            second
                ? `${day(b)}. You covered about ${Math.round(b.metres / r[0].metres)} times the distance of your first ride.`
                : `Your first measured ride began at ${clock(b)} on ${day(b)}.${b.seconds ? ' It lasted ' + dur(b.seconds) + '.' : ''}`,
            `<div class="originTape">${r
                .slice(0, second ? 2 : 1)
                .map(
                    (v) =>
                        `<span>${day(v, true)}<i data-style="width:${(100 * v.metres) / r[1].metres}%"></i>${dist(v.metres)}</span>`,
                )
                .join('')}</div>`,
            see(second ? 'See both rides' : 'View first ride', second ? r : [b]),
            'sidePrint',
        );
    }
    if (t === 'mirror' && s.reveal) {
        const [left, right] = r;
        const delta = Math.abs(left.metres - right.metres),
            time = Math.abs(left.seconds - right.seconds);
        const timing =
            time === 0
                ? 'Moving times matched exactly.'
                : 'The moving times differed by ' +
                  margin(time, Number.isInteger(time) ? 0 : 2) +
                  (time === 1 ? ' second.' : ' seconds.');
        const matching = dist(left.metres) === dist(right.metres);
        const faces = r.map((b, i) =>
            second
                ? tile(b, day(b), num(b.metres, 2) + ' m', elapsed(b.seconds))
                : `<div class="edTile"><small>${day(b)}</small><strong>${dist(b.metres)}</strong><span>Ride ${i + 1}</span></div>`,
        );
        return page(
            left.m === right.m ? 'Two days in ' + months[left.m] : 'Two rides',
            second
                ? delta === 0
                    ? 'An <em>exact match.</em>'
                    : `Only <em>${margin(delta)} m.</em>`
                : 'How close is <em>close?</em>',
            second
                ? `That’s the gap between the recorded distances. ${timing}`
                : (right.ordinal - left.ordinal === 1
                      ? 'Two rides on consecutive days. '
                      : 'Two rides within a fortnight. ') +
                      (matching
                          ? 'Rounded to a tenth of a kilometre, their distances match.'
                          : 'How many metres separate their recorded distances?'),
            pair(faces),
            second ? see('Compare both rides') : '',
            'centerPrint',
        );
    }
    if (t === 'ranking' && s.reveal && !second) {
        return page(
            months[s.start] + ' to ' + months[s.start + 2],
            `${sports[s.most.s]} led with <em>${s.most.count} starts.</em>`,
            'But which sport took up the most moving time?',
            `<div class="counts">${s.ranks.map((b) => `<div><span>${sports[b.s]}</span><i data-style="width:${(b.count * 100) / s.most.count}%;background:${edTints[b.s]}"></i><b>${b.count}</b></div>`).join('')}</div>`,
            '',
            'centerPrint',
        );
    }
    if (t === 'echoes') {
        const twins = m.stops.find((v) => v.kind === 'twins');
        const distances = s.rides.filter((b) => b.metres > 0);
        return page(
            'Remember those two rides?',
            `<em>${r.length - 2} more rides</em> around ${s.distanceKm} km.`,
            `${r.length} of ${distances.length} rides measured ${s.distanceKm - 1} to under ${s.distanceKm + 1} km. The pair is ringed below.`,
            `<div class="echoDots">${distances.map((b) => ev([b], day(b) + ' · ' + dist(b.metres), '<i></i>', twins.rows.includes(b) ? 'hit ring' : r.includes(b) ? 'hit' : '')).join('')}</div><small>One dot per ride · in date order</small>`,
            see('See the ' + r.length + ' rides'),
            'centerPrint',
        );
    }
    if (
        (t === 'tickets' && r.length === 2 && r.every((b) => b.s === 0)) ||
        t === 'twinLanes' ||
        (t === 'versus' && s.record)
    ) {
        const same = t === 'tickets',
            record = t === 'versus',
            arr = record ? [s.record, a] : r;
        const delta = Math.abs(arr[1].metres - arr[0].metres);
        if (!same && delta < 1) return null;
        return page(
            same ? 'Most starts in a day' : record ? 'Longest ride on record so far' : 'Your two longest rides',
            same
                ? `Two rides, <em>one day.</em>`
                : record
                  ? `Another <em>${dist(delta)}.</em>`
                  : `Just <em>${dist(delta)}</em> apart.`,
            same
                ? `On ${day(a)}, you spent ${dur(sum(r, 'seconds'))} moving across both rides.${s.ties > 1 ? ' ' + s.ties + ' dates tied for the most starts.' : ''}`
                : record
                  ? `In ${months[a.m]} you passed the previous high in your recorded years.`
                  : `${arr[1].ordinal - arr[0].ordinal} days separated them. The longer ride was on ${day(best(arr, 'metres'))}.`,
            pair(
                arr.map((b) =>
                    tile(
                        b,
                        same ? clock(b) : day(b) + (record ? ' ' + b.y : ''),
                        dist(b.metres),
                        dur(b.seconds) + ' moving',
                    ),
                ),
            ),
            see('Compare both rides', arr),
            'centerPrint',
        );
    }
    if (t === 'seasonsOfRiding') {
        const outside = maxBy(
            s.parts.filter((g) => !g[0].indoor),
            (g) => g.length,
        );
        return page(
            'Indoor & outdoor',
            `<em>${one(outside.length, 'ride')}</em> in the open.`,
            `Your longest stretch outdoors began on ${day(outside[0])}. Across the year, ${r.filter((b) => b.indoor).length} of ${r.length} measured rides were indoors.`,
            `<div class="rideTape">${s.parts.map((g) => ev(g, day(g[0]) + ' · ' + g.length + (g[0].indoor ? ' indoor' : ' outdoor'), ' <b>' + g.length + '</b><small>' + (g[0].indoor ? 'Indoor' : 'Outdoor') + '</small>', g[0].indoor ? 'in' : 'out')).join('')}</div><small>Consecutive rides · in date order</small>`,
            see('See the outdoor stretch', outside),
            'centerPrint',
        );
    }
    if (t === 'portraits') {
        const ceiling = Math.max(2000, best(r, 'up').up);
        const prior = s.record
            ? ev(
                  [s.record],
                  'Earlier high · ' + s.record.y,
                  'Earlier high · ' + metres(s.record.up) + ' in ' + s.record.y + ' ' + icon('right', 16),
                  'evidence',
              )
            : '';
        return page(
            'High points',
            `The ${r.length} <em>big climbs.</em>`,
            `Rides with at least 1,000 m of recorded ascent, in date order. ${r.filter((b) => !b.indoor).length} outdoors and ${r.filter((b) => b.indoor).length} indoors.`,
            `<div class="highCards">${r.map((b) => ev([b], day(b) + ' · ' + metres(b.up), `<b>${metres(b.up)}</b><svg viewBox="0 0 100 100" aria-hidden="true"><g transform="translate(0 100) scale(1 ${b.up / ceiling})"><path fill="#8bbbbb" d="M0 0L50 -100 100 0Z"/><path fill="#498093" d="M50 -100L100 0H63Z"/><path fill="#fff" d="M30 -60L50 -100 70 -60 48 -79 46 -66 43 -71Z"/></g></svg><small>${day(b, true)}</small>`)).join('')}</div>`,
            see('See all ' + r.length + ' rides') + prior,
            'centerPrint',
        );
    }
    if (k === 'duration') {
        const figure = dur(a.seconds);
        return page(
            'Most moving time in one ' + nouns[a.s],
            a.s === 0 && a.metres > 100000 ? 'Beyond a <em>century.</em>' : `<em>${figure}</em>${t === 'type' && a.s === 0 ? ' on wheels.' : '.'}`,
            `On ${day(a)} ${a.metres ? 'you covered ' + dist(a.metres) : 'your ' + nouns[a.s] + ' began at ' + clock(a)}${a.s === 0 && a.metres > 100000 ? ' in ' + figure + ' of moving time' : ''}${a.up ? ' and logged ' + metres(a.up) + ' of ascent' : ''}.`,
            t === 'fareCard' && a.metres > 0
                ? `<div class="fare">${icon(sports[a.s], 28)}<b>${day(a)} · ${clock(a)}</b>${icon('right')}<strong>${dist(a.metres)}</strong></div>`
                : '',
            see('View ' + nouns[a.s]),
            t === 'type' ? 'centerPrint' : 'sidePrint',
        );
    }
    if (k === 'milestone') {
        const target = num(s.milestone / 1000);
        const dial =
            t === 'odometer'
                ? `<div class="odo" aria-hidden="true">${[...String(s.milestone / 1000)].map((d) => '<i>' + d + '</i>').join('')} km</div>`
                : '';
        const ruler =
            t === 'ruler'
                ? `<div class="ruler"><i data-style="left:${(100 * (s.milestone - s.distance + a.metres)) / a.metres}%">${icon('flag', 24)}</i><span>${dist(s.distance - a.metres)}</span><span>${dist(s.distance)}</span></div>`
                : '';
        return page(
            'Distance milestone',
            t === 'odometer'
                ? '<span class="sr">' + target + ' km.</span>The dial rolled over.'
                : `Reached <em>${target} km.</em>`,
            `Your ${dist(a.metres)} ${nouns[a.s]} on ${day(a)} brought you to ${dist(s.distance)} since 1 January.`,
            dial + ruler,
            see('See the ' + nouns[a.s]),
            t === 'beacon' ? 'sidePrint' : 'centerPrint',
        );
    }
    if (k === 'week' && t !== 'bars') {
        let running = 0;
        const days = range(7, (i) => {
            const list = r.filter((b) => b.ordinal === s.offset + i),
                value = sum(list, 'seconds');
            const d = new Date(Date.UTC(m.year, 0, s.offset + i + 1));
            running += value;
            return { list, value, running, name: day({ d: d.getUTCDate(), m: d.getUTCMonth() }, true) };
        });
        const total = running,
            high = best(days, 'value').value,
            acc = t === 'accumulated',
            cal = t === 'calendar';
        const heights = days.map((b) => (acc ? b.running / (total || 1) : b.value / (high || 1)));
        const points = heights.map((h, i) => [50 + 100 * i, 120 - 104 * h]);
        const line = acc
            ? `<svg viewBox="0 0 700 120" preserveAspectRatio="none" aria-hidden="true"><polyline points="${points.map((v) => v.join(',')).join(' ')}" fill="none" stroke="currentColor" stroke-width="3"/>${points.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="6" fill="currentColor"/>`).join('')}</svg>`
            : '';
        const chart = days
            .map((b, i) => {
                const h = heights[i];
                const val = acc ? b.running : b.value;
                const item = `<small>${b.name.replace(' ', '<br class="stackLabel">')}</small><span data-style="--v:${h}">${cal ? (b.list.length <= 2 ? '●'.repeat(b.list.length) : b.list.length + '×') : ''}</span><b>${val || b.list.length ? dur(val).replace(' ', '<br class="stackLabel">') : '—'}</b>`;
                return b.list.length
                    ? ev(
                          b.list,
                          b.name +
                              ' · ' +
                              dur(b.value) +
                              ' moving that day' +
                              (acc
                                  ? ', running total ' + dur(b.running)
                                  : cal
                                    ? ', ' + one(b.list.length, 'start')
                                    : ''),
                          item,
                      )
                    : `<div>${item}</div>`;
            })
            .join('');
        return page(
            'Peak week · ' + days[0].name + ' – ' + days[6].name,
            `<em>${dur(total)}</em> in seven days.`,
            `Your busiest stretch by moving time. ${one(r.length, 'activity')} on ${one(uniqueDays(r), 'day')}.`,
            `<div class="weekStrip">${line}${chart}</div><small>${acc ? 'Running total · select an active date to see that day' : cal ? 'Daily starts · moving time by day' : 'Peak height shows daily moving time'}</small>`,
            see('Explore these seven days'),
            'centerPrint',
        );
    }
    return null;
}
