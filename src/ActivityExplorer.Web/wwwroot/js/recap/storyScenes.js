import { atmosphere, icon, landscape } from './art.js';
import {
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
    weekday,
    binBy,
    one,
    smallDate,
    nouns,
    weekdays,
} from './format.js';

export function createStoryScenes(model, currentYear, kickerLine, rowButton, evidenceButton, periodName) {
    const { year } = model;
    const qualifier = model.rows.length === model.all.count ? '' : 'measured ';

    function comparison(label, parts) {
        const max = Math.max(...parts.map((p) => p.value), 1);
        return `<div class="comparison"><div class="exhibitLabel">${label}</div>${parts
            .map((p) => {
                const summary = `${p.name} · ${label.startsWith('Median') ? 'Median ' : ''}${p.measure}`;
                return evidenceButton(
                    p.rows,
                    summary,
                    `<span>${p.name}</span><b>${p.measure}</b>${icon('right', 15)}<span class="meter"><i data-style="width:${(100 * p.value) / max}%"></i></span>`,
                );
            })
            .join('')}</div>`;
    }
    function timeTable(rows) {
        return `<div class="ticket timetable"><div class="exhibitLabel">${day(rows[0])}<span>${one(rows.length, 'start')}</span></div>
 ${rows
     .slice(0, 6)
     .map((a) =>
         evidenceButton(
             [a],
             `${day(a)} · ${clock(a)} · ${sports[a.s]}`,
             `<time>${clock(a)}</time><span data-style="color:${colours[a.s]}">${icon(sports[a.s], 19)}</span><b>${sports[a.s]}</b><span>${dist(a.metres)}</span>${icon('right', 14)}`,
         ),
     )
     .join('')}
 ${rows.length > 6 ? `<small>Showing the first six of ${rows.length} starts</small>` : ''}</div>`;
    }
    function pairedDays(rows, pairs) {
        const days = binBy(rows, (r) => r.date),
            limit = 18;
        return `<div class="ticket pairGrid"><div class="exhibitLabel">Opening days <span>${pairs * 2} ${nouns[rows[0].s]}s</span></div>
 <div>${days
     .slice(0, limit)
     .map((g) =>
         evidenceButton(
             g,
             periodName(g) + ' · Two ' + nouns[g[0].s] + 's',
             `<span><i></i><i></i></span><b>${day(g[0], true)}</b>`,
         ),
     )
     .join('')}</div>
 <small>${days.length > limit ? 'First 18 active days · ' : ''}Select a date to see both activities.</small></div>`;
    }
    function calendarPanel(month, rows, hits = null) {
        const weekdayOnly = !!hits,
            cols = weekdayOnly ? 5 : 7;
        const start = weekday({ date: year + '-' + String(month + 1).padStart(2, '0') + '-01' });
        const days = new Date(Date.UTC(year, month + 1, 0)).getUTCDate();
        let grid = weekdays
            .slice(0, cols)
            .map((w) => `<b>${w.slice(0, 2)}</b>`)
            .join('');
        if (start < cols) grid += '<span></span>'.repeat(start);
        for (let d = 1; d <= days; d++) {
            if ((d - 1 + start) % 7 >= cols) continue;
            const items = rows.filter((a) => a.m === month && a.d === d);
            if (!items.length) {
                grid += `<span>${d}</span>`;
                continue;
            }
            const lit = !hits || hits.includes(items[0]);
            grid += evidenceButton(
                items,
                day(items[0]) + ' · ' + (hits ? clock(items[0]) : one(items.length, 'activity')),
                String(d),
                lit ? 'marked' : 'offSlot',
            );
        }
        return `<div class="ticket dateGrid"><div class="exhibitLabel">${months[month]} <span>${year}</span></div><div data-style="--cols:${cols}">${grid}</div><small>${hits ? 'Green marks starts in the time window.' : 'Select a day to see its activities.'}</small></div>`;
    }

    function closePair(rows) {
        return `<div class="closePair">${rows
            .map((r) => {
                const precise = num(r.metres / 1000, 2) + ' km';
                return evidenceButton(
                    [r],
                    day(r) + ' · ' + sports[r.s] + ' · ' + precise,
                    `<span>${icon(sports[r.s], 22)}${day(r, true)}</span><b>${precise}</b>
   <small>${dur(r.seconds)} moving</small><span>${clock(r)}${icon('right', 16)}</span>`,
                );
            })
            .join('')}</div>`;
    }
    function weekendDates(rows) {
        const shown = rows.slice(-12);
        return `<div class="ticket weekendDates"><div class="exhibitLabel">Start times <span>${sports[rows[0].s]}</span></div>
 <div>${shown
     .map((r) =>
         evidenceButton([r], smallDate(r) + ' · ' + sports[r.s], `<span>${day(r, true)}</span><b>${clock(r)}</b>`),
     )
     .join('')}</div>
 <small>${rows.length > shown.length ? 'Last 12 weeks · ' : ''}Select a date to see the activity.</small></div>`;
    }
    function distanceGroups(groups) {
        const noun = nouns[groups[0][0].s];
        const lines = groups.map((group) => {
            const distances = group.map((r) => r.metres);
            const range = dist(Math.min(...distances)) + ' – ' + dist(Math.max(...distances));
            const label = one(group.length, noun);
            return evidenceButton(
                group,
                label + ' · ' + range,
                `<span>${label}</span><b>${range}</b>${icon('right', 15)}
                <span class="distanceDots" aria-hidden="true">${group.map(() => '<i></i>').join('')}</span>`,
            );
        });
        return `<div class="comparison distanceGroups"><div class="exhibitLabel">Distance ranges</div>${lines.join('')}</div>`;
    }

    function mountainScene(stop) {
        const { rows, record, a } = stop,
            peak = best(rows, 'up'),
            at = rows.indexOf(peak);
        const caps = Math.ceil(peak.up / 500) * 500,
            stepWidth = 1000 / rows.length;
        const sport = rows.every((r) => r.s === rows[0].s) ? nouns[rows[0].s] + 's' : 'outings';
        const paintPeak = (r, i) => {
            const x = stepWidth * (i + 0.5),
                h = (r.up / caps) * 202,
                y = 228 - h;
            const warm = i === at,
                w = stepWidth * 0.72;
            const color = warm ? '#f8bc6d' : ['#8ec2be', '#73abae', '#a6d2cf'][i % 3];
            const shade = warm ? '#b85c34' : '#387486';
            return `<g class="peak" data-style="--delay:${Math.min(i, 30) * 0.038}s">
              <g transform="translate(${x} 228) scale(${w / 100} ${h / 100})">
              <path d="M-100 0L-69 -20 -60 -34 -44 -46 -31 -66 -22 -69 0 -100 23 -75 30 -62 49 -52 63 -29 100 0Z" fill="${color}"/>
              <path d="M0 -100L23 -75 30 -62 49 -52 63 -29 100 0H-13L14 -23 -2 -57 6 -68Z" fill="${shade}"/>
              <path d="M-37 -57L-31 -66 -22 -69 0 -100 23 -75 30 -62 43 -55 20 -65 20 -55 1 -82 -7 -70 -12 -74 -33 -52Z" fill="#fff5da"/>
              <path d="M-66 -13L-33 -49 -39 -30 -19 -42 -43 -8Z" fill="#effffb" opacity=".23"/>
              </g>
              <path d="M${x} ${y}v-18" stroke="#fff9d6" stroke-width="1.6"/>
              <path d="M${x} ${y - 18}l13 3-13 5Z" fill="${warm ? '#ffc169' : '#cfede7'}"/>
              </g>`;
        };
        const historical = record
            ? evidenceButton(
                  [record],
                  'Previous high · ' + record.y,
                  `${icon('flag', 15)} Earlier high · ${num(record.up)} m in ${record.y}${icon('right', 13)}`,
                  'prior',
              )
            : '';
        return `<article class="ridgeScene reveal">
        ${landscape(0, 'alcove', a)}
        <div class="summitHead"><div>${kickerLine('Ascent per outing')}
        <h2 tabindex="-1">${rows.length} ${sport}. <em>1,000 m+ each.</em></h2>
        <p>${rows.every((r) => r.indoor) ? `All ${rows.length} recorded indoors. ` : rows.some((r) => r.indoor) ? `${rows.filter((r) => r.indoor).length} recorded indoors. ` : ''}Highest on ${day(peak)} · <b>${metres(peak.up)}</b> in one ${nouns[peak.s]}.</p>
        ${historical}</div>${rowButton('Outings with 1,000 m or more of ascent', rows, 'See all ' + rows.length)}</div>
        <div class="mountBox">
         <div class="scrollMount"><div class="mountains" data-style="--n:${rows.length}">
         <svg viewBox="0 0 1000 228" preserveAspectRatio="none" aria-hidden="true">
         <path d="M0 228H1000M0 ${228 - (1000 / caps) * 202}H1000" stroke="#fff9" stroke-dasharray="3 7"/>
         ${rows.map(paintPeak).join('')}</svg>
         <div class="peakBtns">${rows
             .map((r, i) =>
                 evidenceButton(
                     [r],
                     smallDate(r) + ' · ' + metres(r.up),
                     `<strong>${num(r.up)}</strong><small>${day(r, true)}</small>`,
                     i === at ? 'highest' : '',
                 ),
             )
             .join('')}</div>
        </div></div></div>
        <div class="mountKey">${icon('mountain', 16)} Peak height shows ascent in metres · Select a peak${rows.length > 6 ? '<small>Scroll sideways to explore the range</small>' : ''}</div></article>`;
    }
    function sevenDays(stop) {
        const { rows, a, kind } = stop,
            finish = kind === 'finish',
            start = finish ? a.ordinal - 5 : stop.offset;
        const span = range(finish ? 6 : 7, (i) => {
            const date = new Date(Date.UTC(year, 0, start + i + 1)),
                list = rows.filter((r) => r.ordinal === start + i);
            return {
                m: date.getUTCMonth(),
                d: date.getUTCDate(),
                rows: list,
                value: sum(list, finish ? 'metres' : 'seconds'),
            };
        });
        const maximum = best(span, 'value').value;
        const measure = (n) => (finish ? dist(n) : dur(n));
        const title = finish
            ? `<em>${dist(sum(rows, 'metres'))}</em> to close the year.`
            : `<em>${dur(sum(rows, 'seconds'))}</em> in seven days.`;
        const copy = finish
            ? `${one(rows.length, 'activity')} over the last six days of December.`
            : `Your busiest seven-day stretch by moving time, from ${day(span[0], true)} to ${day(span.at(-1), true)}. ${one(rows.length, 'activity')} on ${uniqueDays(rows)} days.`;
        return `<article class="seven reveal">${landscape(0, 'week', a)}
        <div class="weekHead">${kickerLine(finish ? 'The final push' : 'Peak week')}<h2 tabindex="-1">${title}</h2><p>${copy}</p></div>
        <div class="pillars">${span
            .map((b, i) => {
                const contents = `<strong>${b.value ? measure(b.value) : '—'}</strong><i data-style="--h:${(100 * b.value) / maximum}%;--delay:${Math.min(i, 30) * 0.065}s"></i><b>${day(b, true)}</b>`;
                return b.rows.length
                    ? evidenceButton(
                          b.rows,
                          day(b) + ' · ' + measure(b.value),
                          contents,
                          b.value === maximum ? 'tallest' : '',
                      )
                    : `<div>${contents}</div>`;
            })
            .join('')}</div>
        <div class="weekBottom">${rowButton(day(span[0], true) + ' – ' + day(span.at(-1), true), rows, 'Explore these ' + (finish ? 'six' : 'seven') + ' days')}<span>${finish ? 'Distance' : 'Moving time'} by day</span></div></article>`;
    }
    function twoWorlds(stop) {
        const { work, rest } = stop,
            first = work.hits[0],
            other = rest.a,
            t = clock(first).slice(0, 4);
        const playPart = (a, heading, title, detail, rows, link, id) => `<section class="half">
          ${landscape(0, id, a)}<div><div class="horizon">${icon(sports[a.s], 24)}${heading}</div>
          <h3>${title}</h3><p>${detail}</p>
          ${rowButton(heading, rows, link)}</div></section>`;
        const period = other.hour < 12 ? 'morning' : other.hour < 17 ? 'afternoon' : 'evening';
        const dow = weekdays[weekday(other)];
        return `<article class="contrast reveal">
         <div class="pairTitle">${kickerLine('Two routines')}<h2 tabindex="-1">Weekdays and weekends.</h2></div>
         <div class="twoSides">
         ${playPart(
             first,
             'Weekdays · ' + months[first.m],
             t + '0–' + t + '9',
             `On <b>${work.hits.length} of ${work.rows.length}</b> weekdays with ${qualifier}${nouns[first.s]}s, your first ${qualifier}${nouns[first.s]} began in these ten minutes.`,
             work.rows,
             'First ' + nouns[first.s] + 's',
             'work',
         )}
         ${playPart(
             other,
             dow + 's · ' + periodName(rest.rows),
             rest.rows.length + ' in a row',
             `A ${nounFor(other)} every ${dow} ${period}, from <b>${day(rest.rows[0], true)}</b> to <b>${day(other, true)}</b>.`,
             rest.rows,
             dow + ' ' + nounFor(other) + 's',
             'rest',
         )}
         </div></article>`;
    }
    function nounFor(r) {
        return nouns[r.s];
    }

    function collection(rows) {
        return `<div class="ticket pins"><div class="exhibitLabel">${sports[rows[0].s]} <span>${rows.length} markers</span></div>
        <div class="markers">${rows
            .map((r, i) =>
                evidenceButton(
                    [r],
                    smallDate(r) + ' · ' + num(r.metres / 1000, 2) + ' km',
                    `<span data-style="--delay:${Math.min(i, 30) * 0.035}s">${icon(sports[r.s], 18)}</span><small>${String(i + 1).padStart(2, '0')}</small>`,
                ),
            )
            .join('')}</div>
        <small>Each marker opens one ${nouns[rows[0].s]}, in date order.</small></div>`;
    }
    function continuousDays(rows) {
        const groups = binBy(rows, (a) => a.date);
        return `<div class="ticket spanDays"><div class="exhibitLabel">Active days <span>${periodName(rows)}</span></div>
          <div class="calendarRun">${groups.map((g, i) => evidenceButton(g, day(g[0]) + ' · ' + one(g.length, 'activity'), `<span data-style="--delay:${Math.min(i, 30) * 0.022}s">${g[0].d}</span>`, g[0].m !== rows[0].m ? 'later' : '')).join('')}</div>
          <small>Select a date to see its activities.</small></div>`;
    }
    function debutTimeline(prior, rows) {
        const debut = rows[0];
        const legs = range(debut.m + 1, (i) => prior.filter((a) => a.m === i));
        const scale = Math.max(...legs.map((g) => g.length));
        return `<div class="runline">
        <div class="exhibitLabel">Before the first ${nouns[debut.s]} <span>${year}</span></div>
        <div class="tracks">${legs
            .map((g, i) =>
                !g.length
                    ? `<span class="quiet">0<br>${months[i].slice(0, 3)}</span>`
                    : evidenceButton(
                          g,
                          months[g[0].m] + ' · ' + one(g.length, 'activity') + ' before debut',
                          `<span>${g.length}</span><i data-style="--h:${(g.length / scale) * 86}px;--delay:${Math.min(i, 30) * 0.05}s"></i><b>${months[g[0].m].slice(0, 3)}</b>`,
                      ),
            )
            .join('')}</div>
        <div class="newSport">${icon(sports[debut.s], 34)}<div><b>${sports[debut.s]}</b><span>${day(debut)} · ${clock(debut)}</span></div></div></div>`;
    }

    function recorded(a) {
        if (a.metres > 0) return `covered <b>${dist(a.metres)}</b>${a.seconds > 0 ? ' in ' + dur(a.seconds) : ''}`;
        if (a.seconds > 0) return `recorded <b>${dur(a.seconds)}</b> of moving time`;
        return `recorded <b>${metres(a.up)} of ascent</b>`;
    }

    function story(stop, showResult) {
        const { a, kind, rows } = stop,
            noun = nouns[a.s],
            start = rows[0];
        const live = year === currentYear,
            when = periodName(rows);
        let title = '',
            desc = '',
            panel = '',
            link = rows.length === 1 ? 'View ' + noun : 'Explore activities',
            kicker = '';
        let label = rows.length === 1 ? day(a) + ' · ' + sports[a.s] : when;
        switch (kind) {
            case 'first': {
                const jan = a.ordinal === 0;

                kicker = jan ? 'New Year’s Day' : 'The first ' + qualifier + 'outing';
                title = jan ? `<em>${clock(a)}.</em><br>Happy New Year.` : `A ${noun} to<br><em>start ${year}.</em>`;
                desc = `Your first ${qualifier}${noun} of the year ${recorded(a)}${jan ? '' : ' on ' + day(a) + ' at ' + clock(a)}.`;
                break;
            }
            case 'startPair':
            case 'gap': {
                const gap = kind === 'gap',
                    item = showResult ? a : start;
                kicker = gap
                    ? showResult
                        ? 'The return'
                        : 'A pause'
                    : showResult
                      ? 'The following day'
                      : 'The first entry';
                const interval = model.rows.length !== model.all.count ? 'measured outings' : 'outings';
                title = gap
                    ? showResult
                        ? `Back on <em>${day(a)}.</em>`
                        : 'A little <em>while away.</em>'
                    : showResult
                      ? `Then <em>${dist(a.metres)}.</em>`
                      : `Just <em>${dist(start.metres)}.</em>`;
                desc = gap
                    ? showResult
                        ? `Your ${noun} ${recorded(a)}. Your previous ${qualifier}outing was on ${day(start)}.`
                        : `After your ${nouns[start.s]} on ${day(start)}, <b>${a.ordinal - start.ordinal - 1} full days</b> passed without any ${interval}.`
                    : showResult
                      ? `On ${day(a)}, you covered <b>${num(a.metres / start.metres)} times</b> the previous day's distance.`
                      : `Your first measured ${nouns[start.s]} was on ${day(start)}${start.seconds ? ' and lasted ' + dur(start.seconds) : ''}.`;
                return `<article class="scene reveal twoBeat ${gap && !showResult ? 'mist' : ''}">
                ${landscape(0, 'pass', item)}<div class="story">${kickerLine(kicker)}
                <h2 tabindex="-1">${title}</h2><p>${desc}</p>
                ${showResult ? rowButton(when, rows, 'See both outings') : rowButton(day(start), [start], 'View ' + nouns[start.s])}
                </div><div class="stamp">${atmosphere(item)} · ${clock(item)}</div></article>`;
            }
            case 'pairs':
                kicker = 'An opening pattern';
                title = 'Out <em>and out again.</em>';
                desc = `On each of your first <b>${rows.length / 2} active days</b> in ${year}, you logged two ${qualifier}${noun}s.`;
                panel = pairedDays(rows, rows.length / 2);
                link = `See all ${rows.length} ${noun}s`;
                break;
            case 'debut': {
                const prior = stop.earlier,
                    homogeneous = prior.every((r) => r.s === prior[0].s);
                const labelBefore = homogeneous ? one(prior.length, nouns[prior[0].s]) : one(prior.length, 'activity');
                kicker = stop.archiveFirst ? 'First measured ' + noun : 'First measured ' + noun + ' of ' + year;
                title = homogeneous
                    ? `${labelBefore}.<br><em>Then a ${noun}.</em>`
                    : `<em>${sports[a.s]}.</em><br>A new chapter.`;
                desc = `Your first measured ${noun}${stop.archiveFirst ? ' in the archive' : ' of the year'} began at <b>${clock(start)}</b> on ${day(start)}.`;
                if (homogeneous) desc += ` All ${prior.length} ${nouns[prior[0].s]}s came earlier in ${year}.`;
                if (rows.length === 2) {
                    const minutes = Math.round((Date.parse(a.start) - Date.parse(start.start)) / 60000);
                    desc +=
                        minutes > 0
                            ? ` Another followed ${one(minutes, 'minute')} later.`
                            : ' Both starts were in the same minute.';
                }
                panel = debutTimeline(prior, rows);
                label = day(start) + ' · ' + sports[a.s];
                link = rows.length > 1 ? 'See ' + one(rows.length, noun) : 'View ' + noun;
                break;
            }
            case 'streak': {
                kicker = 'Active streak';
                const span = uniqueDays(rows);
                const full = model.monthly.find(
                    (m) =>
                        m.days > 0 &&
                        uniqueDays(rows.filter((r) => r.m === m.i)) ===
                            new Date(Date.UTC(year, m.i + 1, 0)).getUTCDate(),
                );
                title = `<em>${span} days</em><br>in a row.`;
                desc = `${one(rows.length, 'activity')} from ${day(start)} through ${day(a)}${full ? ', including <b>every day in ' + full.label + '</b>' : ''}.`;
                panel = full ? calendarPanel(full.i, rows) : continuousDays(rows);
                link = 'Explore the streak';
                break;
            }
            case 'balance': {
                const month = model.monthly[a.m],
                    slices = binBy(rows, (r) => r.s),
                    n = slices[0].length;

                kicker = 'An even split';
                title = 'Perfectly <em>balanced.</em>';
                desc = `In <b>${month.label}</b>, your ${month.count} ${qualifier}activities split evenly across ${slices.length} sports, <b>${n} of each</b>. You were active on <b>${month.days} ${month.days === 1 ? 'day' : 'days'}</b>.`;
                panel = `<div class="mixPanel">${slices.map((g) => evidenceButton(g, month.label + ' · ' + sports[g[0].s], `<span>${icon(sports[g[0].s], 29)}</span><b>${g.length}</b><small>${sports[g[0].s]}</small>`)).join('')}</div>`;
                link = 'Explore ' + month.label;
                label = month.label + ' ' + year;
                break;
            }
            case 'split': {
                const short = rows.filter((r) => r.metres <= stop.splitAtMetres);
                const long = rows.filter((r) => r.metres > stop.splitAtMetres);
                const high = Math.min(...long.map((r) => r.metres));
                const lowKm = Math.floor(Math.round(stop.splitAtMetres / 100) / 10) + 1;
                const highKm = Math.ceil(Math.round(high / 100) / 10) - 1;

                kicker = months[a.m] + ' · ' + sports[a.s];
                title = 'A clear <em>divide.</em>';
                desc =
                    lowKm < highKm
                        ? `Your recorded ${noun} distances in ${months[a.m]} were either <b>under ${lowKm} km</b> or <b>over ${highKm} km</b>. Nothing in between.`
                        : `In ${months[a.m]}, there was a <b>${dist(high - stop.splitAtMetres)} gap</b> between the two groups.`;
                desc += ` ${short.length} short ${noun}s and ${long.length} longer ones.`;
                panel = distanceGroups([short, long]);
                link = `See these ${rows.length} ${noun}s`;
                label = months[a.m] + ' · ' + sports[a.s];
                break;
            }
            case 'change': {
                const [left, right] = binBy(rows, (r) => r.m).map((group, i) => ({
                    label: months[group[0].m],
                    rows: group,
                    median: i ? stop.rightMedian : stop.leftMedian,
                }));
                const more = right.rows.length > left.rows.length,
                    longer = right.median > left.median;

                kicker = 'A shift in distance';
                title =
                    more && longer
                        ? `More ${noun}s in<br><em>${right.label}.</em>`
                        : left.rows.length === right.rows.length
                          ? `Same count.<br><em>${longer ? 'Longer' : 'Shorter'} ${noun}s.</em>`
                          : `${more ? 'More' : 'Fewer'} ${noun}s.<br><em>${longer ? 'Longer' : 'Shorter'} distances.</em>`;
                desc = `Your median ${noun} went from <b>${dist(left.median)}</b> in ${left.label} to <b>${dist(right.median)}</b> in ${right.label}.`;
                panel = comparison(
                    'Median ' + noun + ' distance',
                    [left, right].map((p) => ({
                        name: p.label + ' · ' + one(p.rows.length, noun),
                        value: p.median,
                        measure: dist(p.median),
                        rows: p.rows,
                    })),
                );
                label = left.label + ' and ' + right.label + ' · ' + sports[a.s];
                link = 'Compare both months';
                break;
            }
            case 'duo': {
                const top = maxBy(rows, (r) => r.metres),
                    apart = a.ordinal - start.ordinal;

                kicker = 'The two longest outings';
                title =
                    apart === 7
                        ? `Back-to-back<br><em>${weekdays[weekday(a)]}s.</em>`
                        : `Just <em>${dist(Math.abs(a.metres - start.metres))}</em><br>between them.`;
                if (Math.abs(a.metres - start.metres) < 1 && apart !== 7) title = 'Less than <em>a metre</em> apart.';
                desc =
                    apart === 7
                        ? `Your two longest outings were ${noun}s, <b>one week apart</b>. The longest ${recorded(top)}.`
                        : `Your two longest ${noun}s were <b>${one(apart, 'day')} apart</b>. The longer one was on <b>${day(top)}</b>.`;
                if (start.metres === a.metres)
                    desc = `Both ${noun}s covered the same distance, <b>${one(apart, 'day')} apart</b>.`;
                panel =
                    apart === 7
                        ? comparison(
                              'Distance',
                              rows.map((r) => ({
                                  name: day(r),
                                  value: r.metres,
                                  measure: dist(r.metres),
                                  rows: [r],
                              })),
                          )
                        : closePair(rows);
                link = 'See both ' + noun + 's';
                break;
            }
            case 'repeat': {
                kicker = 'On repeat';
                title = `<em>${rows.length} ${noun}s.</em><br>About ${stop.km} km each.`;
                desc = `From ${day(start)} to ${day(a)}, every ${qualifier}outing landed within <b>1% of ${stop.km} km</b>.`;
                if (model.stops.some((s) => s.kind === 'breakaway')) {
                    title = 'Back to <em>your distance.</em>';
                    desc = `Then came ${rows.length} ${qualifier}rides in a row. ${desc}`;
                }
                panel = collection(rows);
                link = `See all ${rows.length} ${noun}s`;
                break;
            }
            case 'weekend': {
                const weekdayName = weekdays[weekday(a)];
                const period = a.hour < 12 ? 'morning' : a.hour < 17 ? 'afternoon' : 'evening';

                kicker = 'Weekend routine';
                title = `${rows.length} ${weekdayName}s<br><em>in a row.</em>`;
                desc = `From <b>${day(start)}</b> through <b>${day(a)}</b>, you went for a ${noun} every ${weekdayName} ${period}.`;
                if (noun === 'walk') {
                    title = `${rows.length} ${weekdayName}s<br><em>on foot.</em>`;
                } else if (period !== 'morning') {
                    title = `${weekdayName}<br><em>${period}s.</em>`;
                    desc = `You logged a ${noun} on <b>${rows.length} consecutive ${weekdayName}s</b> from ${day(start)} to ${day(a)}.`;
                }
                panel = weekendDates(rows);
                label = weekdayName + ' ' + period + 's · ' + sports[a.s];
                link = `See the first ${noun} each ${period}`;
                break;
            }
            case 'routine': {
                const { minute } = stop,
                    month = model.monthly[a.m],
                    hits = rows.filter((r) => Math.floor(r.minutes / 10) * 10 === minute);
                const hh = String(Math.floor(minute / 60)).padStart(2, '0'),
                    mm = String(minute % 60).padStart(2, '0');

                kicker = 'Weekday starts';
                title = `<em>${hh}:${mm}–${hh}:${String((minute % 60) + 9).padStart(2, '0')}</em><br>like clockwork.`;
                desc = `You logged ${qualifier}${noun}s on <b>${rows.length} weekdays</b> in ${month.label}. On <b>${hits.length} of them</b>, your first ${qualifier}${noun} started in those ten minutes.`;
                panel = calendarPanel(month.i, rows, hits);
                link = 'See the first ' + noun + ' of each day';
                label = month.label + ' · First weekday ' + noun + 's';
                break;
            }
            case 'stack': {
                const count = new Set(rows.map((r) => r.s)).size;
                kicker = 'Most starts in a day';
                title =
                    count > 1
                        ? `${rows.length} starts.<br><em>${count} sports.</em>`
                        : `<em>${rows.length} ${noun}s</em><br>in a day.`;
                const span =
                    rows.length === 2
                        ? 'both ' + (count === 1 ? noun + 's' : 'activities')
                        : `all ${rows.length} activities`;
                desc = `On <b>${day(a)}</b> your first start was at ${clock(start)} and your last at ${clock(a)}. You spent <b>${dur(sum(rows, 'seconds'))}</b> moving across ${span}.`;
                panel = timeTable(rows);
                link = 'Explore ' + day(a);
                break;
            }
            case 'milestone': {
                kicker = 'Distance milestone';
                title = `Past <em>${num(stop.milestone / 1000)} km.</em>`;
                desc = `The ${dist(a.metres)} ${noun} on ${day(a)} brought you to <b>${dist(stop.distance)}</b> since 1 January.`;
                break;
            }
            case 'climb':
                kicker = 'Most ascent in one outing';
                title = `<em>${num(a.up)} m</em><br>of climbing.`;
                desc = `Your ${a.metres ? dist(a.metres) + ' ' : ''}${noun} on ${day(a)} recorded the most ascent in a single activity.${a.seconds ? ' You spent <b>' + dur(a.seconds) + '</b> moving.' : ''}`;
                break;
            case 'century':
                kicker = stop.archiveFirst ? 'A first in your archive' : 'Three digits';
                title = stop.archiveFirst
                    ? 'Your first recorded<br><em>100 km ride.</em>'
                    : `Back to<br><em>100 km.</em>`;
                desc = `On ${day(a)} you ${recorded(a)}, your first ride of at least 100 km ${stop.archiveFirst ? 'on record' : 'this year'}.`;
                break;
            case 'far':
            case 'duration':
                kicker = kind === 'far' ? 'Longest distance' : 'Most moving time';
                title = `<em>${kind === 'far' ? dist(a.metres) : dur(a.seconds)}</em><br>in one ${noun}.`;
                desc = `On ${day(a)} your ${noun} ${recorded(a)}${a.up > 0 && (a.metres || a.seconds) ? ' with ' + metres(a.up) + ' of ascent' : ''}.`;
                break;
            case 'busy': {
                const busy = model.monthly[a.m],
                    ties = model.monthly.filter((m) => m.days === busy.days).length;

                kicker = 'Most active month';
                title = `<em>${busy.days} active days</em> in<br>${busy.label}.`;
                desc = `${ties > 1 ? `${ties} months tied for the most active days. ${busy.label} came first, with` : 'Your most active month included'} <b>${busy.count} activities</b>.`;
                panel = calendarPanel(busy.i, rows);
                link = 'Explore ' + busy.label;
                label = busy.label + ' ' + year;
                break;
            }
            case 'season': {
                const dense = [model.monthly[start.m], model.monthly[a.m]];
                kicker = 'Two months together';
                title = `${dense[0].label} <em>+<br>${dense[1].label}.</em>`;
                desc = `<b>${num(100 * stop.share)}%</b> of ${year}’s distance came from these two months. You covered <b>${dist(sum(rows, 'metres'))}</b> across ${one(rows.length, 'measured outing')}.`;
                if (stop.share > 0.7) {
                    kicker = 'Share of annual distance';
                    title = 'Two months <em>in fast forward.</em>';
                    desc = `${dense[0].label} and ${dense[1].label} accounted for <b>${num(100 * stop.share)}%</b> of your recorded distance. You covered ${dist(sum(rows, 'metres'))} across ${one(rows.length, 'measured outing')}.`;
                    panel = `<div class="sharePlate"><div class="pie" data-style="--pct:${100 * stop.share}%" aria-hidden="true"><b>${num(100 * stop.share)}%</b></div>
                    ${dense.map((m) => evidenceButton(m.rows, m.label + ' · ' + dist(m.metres), `<span>${m.label}</span><b>${dist(m.metres)}</b>`)).join('')}</div>`;
                } else
                    panel = comparison(
                        'Distance',
                        dense.map((m) => ({ name: m.label, value: m.metres, measure: dist(m.metres), rows: m.rows })),
                    );
                break;
            }
            case 'weekday':
                kicker = 'Most active day of the week';
                title = `<em>${totals(rows).days}</em><br>${weekdays[weekday(a)]}s.`;
                desc = `You logged <b>${one(rows.length, 'activity')}</b> on those ${weekdays[weekday(a)]}s, with <b>${dur(sum(rows, 'seconds'))}</b> of moving time.`;
                label = weekdays[weekday(a)] + 's · ' + year;
                link = 'See those ' + weekdays[weekday(a)] + 's';
                break;
            case 'latest':
                kicker = live ? 'Latest measured activity' : 'The closing outing';
                title = live
                    ? `Your latest <em>${noun}.</em>`
                    : a.m === 11 && a.d === 31
                      ? `New Year’s Eve.<br><em>One last ${noun}.</em>`
                      : `A ${noun} to<br><em>close ${year}.</em>`;
                desc = `On ${day(a)} at ${clock(a)}, you ${recorded(a)}. ${live ? 'New activities will still count.' : model.rows.length !== model.all.count ? 'This was your last measured outing.' : a.s === model.rows[0].s ? 'You closed the year with the same sport that opened it.' : 'You began the year with a ' + nouns[model.rows[0].s] + '.'}`;
                break;
        }
        if (kind === 'stack' && stop.ties > 1) desc += ` ${stop.ties} dates tied for the most starts.`;
        if (kind === 'far' && stop.record) {
            const r = stop.record;
            kicker = 'A new distance record';
            desc = `On ${day(a)}, your ${noun} went <b>${dist(a.metres - r.metres)}</b> beyond the best outing in previous years.`;
            panel = comparison(
                'Longest distance',
                [r, a].map((item) => ({
                    name: day(item, true) + ' ' + item.y,
                    value: item.metres,
                    measure: dist(item.metres),
                    rows: [item],
                })),
            );
        }
        const history =
            kind === 'duo' && stop.record
                ? evidenceButton(
                      [stop.record],
                      'Earlier high · ' + stop.record.y,
                      `${icon('flag', 15)} Best in prior years · ${dist(stop.record.metres)} in ${stop.record.y}${icon('right', 14)}`,
                      'prior',
                  )
                : '';
        return `<article class="scene reveal scene-${kind} ${panel ? 'exhibit' : ''}">
        ${landscape(0, 'main', a)}
        <div class="story">${kickerLine(kicker)}
            <h2 tabindex="-1">${title}</h2><p>${desc}</p>
            ${rowButton(label, rows, link)}${history}
        </div>
        ${panel ? `<div class="side">${panel}</div>` : `<div class="stamp">${icon(sports[a.s])}${day(a, true)} · ${clock(a)}</div>`}
        </article>`;
    }


    return { mountainScene, sevenDays, twoWorlds, story };
}
