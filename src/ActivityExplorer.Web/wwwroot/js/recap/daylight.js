import { icon } from './art.js';
import { hourLabel as fmt, range, sports, maxBy, months, one } from './format.js';
import { printArt } from './prints.js';

export const edTints = ['#6cdeb4', '#ffad75', '#9ac5ff', '#e1b5ff'];

export function sunScene(m, s, kicker, ev) {
    const style = s.treatment;
    const rows = style === 'compare' ? m.rows.filter((a) => a.s === 0) : m.rows;
    const which = [...new Set(rows.map((a) => a.s))].sort();
    const unit = rows.every((r) => r.s === 0) ? 'rides' : 'activities';
    const measured = m.rows.length < m.all.count ? 'measured ' : '';
    const summary = measured + unit;
    const hours = (g) => range(24, (h) => g.filter((a) => a.hour === h));
    const group = (i) => rows.filter((a) => a.s === i);
    function peaks(g) {
        const bins = hours(g),
            max = Math.max(...bins.map((b) => b.length));
        return bins.filter((b) => b.length === max);
    }
    const busiest = (i) => fmt(peaks(group(i))[0][0].hour);
    const all = hours(rows),
        peak = maxBy(all, (g) => g.length),
        hour = peak[0].hour;
    const head = fmt(hour) + '–' + fmt(hour + 1);
    const wrap = (
        headline,
        desc,
        graph,
        caption,
    ) => `<article class="plate sunStory ${style === 'dial' ? 'hourDial' : style} reveal">${printArt(m, 'sun', 0.6)}
 <div class="plateCopy">${kicker(measured ? 'Daylight · Measured starts' : 'Daylight · Local starts')}<h2 tabindex="-1">${headline}</h2><p>${desc}</p></div>
 <figure>${graph}<figcaption>${caption}</figcaption></figure>
 <button class="evidence" data-do="clock">${icon('clock', 18)} Show Daylight clock ${icon('right', 16)}</button></article>`;
    const band = `<div class="hourAxis"><span>00</span><span>06</span><span>12</span><span>18</span><span>24</span></div>`;
    const dots = (g, tint) =>
        hours(g)
            .map(
                (b, j) =>
                    `<i data-style="--v:${b.length / peak.length};--tone:${tint}" title="${fmt(j)} · ${b.length}"></i>`,
            )
            .join('');
    if (style === 'compare' || style === 'seasons') {
        const compare = style === 'compare',
            start = (s.seasonStartMonth ?? 1) - 1;
        // Align all four strips with the planner's three-month comparison, including wraps within this year.
        const origins = range(4, (i) => (start + 3 * i) % 12).sort((a, b) => a - b);
        const labels = compare
            ? ['Outdoor', 'Indoor']
            : origins.map((i) => months[i].slice(0, 3) + '–' + months[(i + 2) % 12].slice(0, 3));
        const lists = labels.map((_, i) =>
            rows.filter((a) => (compare ? Number(a.indoor) === i : (a.m - origins[i] + 12) % 12 < 3)),
        );
        const focus = lists[origins.indexOf(start)];
        const window = compare
            ? [
                  [12, 17, 'afternoon'],
                  [0, 12, 'morning'],
                  [17, 24, 'evening'],
              ].reduce((best, v) => {
                  const n = ([from, to]) => rows.filter((r) => r.hour >= from && r.hour < to).length;
                  return n(v) > n(best) ? v : best;
              })
            : [0, 12, 'morning'];
        const [from, to, period] = window;
        const count = (g) => g.filter((a) => a.hour >= from && a.hour < to).length;
        const pctText = (p) => (p > 0 && p < 1 ? '&lt;1%' : p < 100 && p > 99 ? '&gt;99%' : Math.round(p) + '%');
        const strip = lists
            .map((g, i) => {
                if (!g.length) return '';
                const n = count(g),
                    pct = (100 * n) / g.length;
                return ev(
                    g,
                    labels[i] + ' · ' + n + ' of ' + g.length + ' ' + period + ' starts',
                    `<b>${labels[i]}</b><span><i data-style="width:${pct}%"></i></span><strong>${n} / ${g.length}</strong><small>${pctText(pct)}</small>`,
                );
            })
            .join('');
        if (compare)
            return wrap(
                'Start times <em>inside and out.</em>',
                `${count(lists[0])} of ${lists[0].length} outdoor rides began in the ${period}. Indoors, ${count(lists[1])} of ${lists[1].length} did.`,
                strip,
                `${fmt(from)}–${fmt(to)} starts / all ride starts · choose a setting`,
            );
        return wrap(
            `${labels[origins.indexOf(start)]}. <em>${pctText((count(focus) * 100) / focus.length)} before noon.</em>`,
            `${count(focus)} of ${focus.length} ${summary} began before noon. Across the other nine months it was ${count(rows) - count(focus)} of ${rows.length - focus.length}.`,
            strip,
            'Morning starts / all starts · months grouped within ' + m.year,
        );
    }
    if (style === 'lines') {
        const lines = which
            .map((i) => {
                const g = group(i),
                    bins = hours(g),
                    max = Math.max(...bins.map((b) => b.length));
                const path = bins
                    .map((b, j) => (j ? 'L' : 'M') + (j * 20 + 10) + ' ' + (51 - (44 * b.length) / max))
                    .join(' ');
                const tied = peaks(g);
                const pk = tied.length > 2 ? tied.length + ' tied hours' : tied.map((b) => fmt(b[0].hour)).join(' & ');
                return ev(
                    g,
                    sports[i] + ' · ' + g.length + ' starts, peak ' + pk,
                    `<b>${sports[i]}</b><svg viewBox="0 0 480 54" preserveAspectRatio="none" aria-hidden="true"><path d="${path} V54 H10Z" fill="${edTints[i]}" opacity=".15"/><path d="${path}" fill="none" stroke="${edTints[i]}" stroke-width="2.5" vector-effect="non-scaling-stroke"/></svg><span>${pk}<small>${one(max, 'start')}${tied.length > 1 ? ' each' : ''}</small></span>`,
                );
            })
            .join('');
        const onFoot =
            which.includes(1) &&
            which.includes(0) &&
            peaks(group(0)).length === 1 &&
            peaks(group(1)).length === 1 &&
            busiest(0) !== busiest(1);
        return wrap(
            onFoot ? 'A different hour <em>on foot.</em>' : 'One day, <em>different sports.</em>',
            onFoot
                ? `Your busiest hour for running started at ${busiest(1)}. On the bike, the most starts came at ${busiest(0)}.`
                : 'Each line shows when you started throughout the day. Select a sport to see its activities.',
            lines + band,
            'Starts by hour · each line scaled to its own peak',
        );
    }
    if (style === 'dial' || style === 'rings') {
        const rings = style === 'rings',
            sets = rings ? [0, 1, 2, 3].map((i) => group(i)) : [rows];
        const dial = sets
            .map((g, i) => {
                const bins = hours(g),
                    r = 117 - i * 22,
                    max = Math.max(...bins.map((b) => b.length));
                return bins
                    .map(
                        (b, j) =>
                            `<g transform="rotate(${(j + 0.5) * 15} 160 160)"><path d="M160 ${160 - r} v-${rings ? 17 : 44}" stroke="#fff" opacity=".11" stroke-width="${rings ? 6 : 11}"/><path d="M160 ${160 - r} v-${(b.length / max) * (rings ? 17 : 44)}" stroke="${rings ? edTints[i] : 'var(--gold)'}" stroke-width="${rings ? 6 : 11}"/></g>`,
                    )
                    .join('');
            })
            .join('');
        const chart = `<svg viewBox="0 0 320 320" aria-hidden="true"><g transform="${rings ? '' : 'translate(24 24)scale(.85)'}">${dial}</g>${['00', '06', '12', '18'].map((h, i) => `<text x="${[160, 308, 160, 12][i]}" y="${[18, 165, 314, 165][i]}" text-anchor="middle" fill="white" font-size="15">${h}</text>`).join('')}<text x="160" y="168" text-anchor="middle" fill="white" font-weight="700" font-size="${rings ? 24 : 42}">${rings ? '24h' : fmt(hour)}</text></svg>`;
        const key = sets
            .map((g, i) => {
                const tied = peaks(g),
                    b = tied[0];
                return ev(
                    b,
                    (rings ? sports[i] + ' · ' : '') +
                        fmt(b[0].hour) +
                        ' · ' +
                        one(b.length, 'start') +
                        (tied.length > 1 ? ' · joint peak' : ''),
                    `<i data-style="background:${rings ? edTints[i] : 'var(--gold)'}"></i>${rings ? sports[i] : 'Peak hour'} <b>${fmt(b[0].hour)}</b><span>${b.length}${tied.length > 1 ? '*' : ''}</span>`,
                );
            })
            .join('');
        const tied = sets.some((g) => peaks(g).length > 1);
        return wrap(
            rings ? 'One clock, <em>four rhythms.</em>' : `The <em>${fmt(hour)}</em> hour.`,
            rings
                ? `Cycling peaked at ${busiest(0)}. Running and walking ${busiest(1) === busiest(2) ? 'shared ' + busiest(1) : 'peaked at ' + busiest(1) + ' and ' + busiest(2)}. Rowing peaked at ${busiest(3)}.`
                : `${peak.length} of your ${rows.length} ${summary} started between ${head.replace('–', ' and ')}.`,
            `<div class="orbitKey">${chart}<div>${key}</div></div>`,
            (rings
                ? 'Outer ring to inner · each scaled to its peak hour · select a peak'
                : 'Starts by hour · midnight at the top') + (tied ? ' · * earliest of tied hours' : ''),
        );
    }
    const dawn = style === 'sunset',
        second = Math.max(...all.filter((g) => g !== peak).map((g) => g.length));
    const ties = all.flatMap((g, i) => (g.length === second ? [fmt(i)] : []));
    const bandName = hour < 12 ? 'Morning' : hour < 17 ? 'Afternoon' : 'Evening';
    const count = m.bands.find((b) => hour >= b.from && hour < b.to).count;
    const context =
        peaks(rows).length > 1
            ? one(peaks(rows).length, 'hour') + ' tied for the most starts.'
            : dawn && ties.length === 2 && second > 0 && second < peak.length
              ? `${ties.join(' and ')} tied for second with ${one(second, 'start')} each.`
              : `Across the year, ${count} began in the ${bandName.toLowerCase()}.`;
    return wrap(
        dawn || peak.length < 2 ? `The <em>${fmt(hour)}</em> hour.` : `${bandName}s on <em>repeat.</em>`,
        `${peak.length} of ${rows.length} ${summary} started between ${head.replace('–', ' and ')}. ${context}`,
        `<div class="hourHorizon" aria-hidden="true">${dots(rows, 'var(--gold)')}</div>${band}` +
            ev(
                peak,
                head + ' · ' + peak.length + ' starts',
                'Explore ' + one(peak.length, 'start') + ' · ' + head,
                'peakLink',
            ),
        'Local starts by hour · highest point ' + peak.length,
    );
}
