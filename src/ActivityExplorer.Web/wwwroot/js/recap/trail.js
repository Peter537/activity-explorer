import { createStoryScenes } from './storyScenes.js';
import { icon, landscape } from './art.js';
import { trailPath, souvenir } from './editions.js';
import { printArt, posterPNG } from './prints.js';
import { editionScene } from './editionScenes.js';
import { chapterScene } from './chapters.js';
import { presentation } from './presentation.js';
import { sunScene } from './daylight.js';
import {
    range,
    sports,
    colours,
    months,
    num,
    metres,
    dist,
    dur,
    day,
    clock,
    weekday,
    one,
    smallDate,
    nouns,
    weekdays,
    hourLabel,
    startShare,
} from './format.js';
import { rideScene } from './cycling.js';
import { changeLayer, mixedScene } from './multisport.js';

// Keep only small navigation values, never activity references, between year changes.
const completed = new Map();
const bookmarks = new Map();
const onward = new WeakMap();
// The app's CSP allows local stylesheets and individual DOM style properties.
// Only calculated dimensions and palette colours are inserted by these templates.
function paint(element, markup) {
    element.innerHTML = markup;
    dimensions(element);
}
function dimensions(element) {
    for (const node of element.querySelectorAll('[data-style]')) {
        for (const rule of node.dataset.style.split(';')) {
            const [property, value] = rule.split(':');
            node.style.setProperty(property, value);
        }
    }
}

export function mountShelf(host, covers) {
    for (const cover of covers) {
        const art = host.querySelector('[data-year="' + cover.year + '"] .coverArt');
        if (art) art.innerHTML = printArt(cover, 'cover' + cover.year);
    }
}

export function openDialog(dialog) {
    if (dialog.isConnected && !dialog.open) dialog.showModal();
}

export function showHelp(host) {
    openDialog(host.querySelector('#help'));
}

export function mount(host, payload, shelf, picker, activityDialog) {
    const root = host;
    const $ = (id) => root.querySelector('#' + id);
    const model = presentation(payload);
    const { ownerId: owner, year, currentYear } = payload;
    // The same inputs can have a different sequence after a concurrent import or a
    // change in earlier editions. Resume only the exact presentation we bookmarked.
    const fingerprint = payload.fingerprint + '/' + model.stops.map((s) => s.kind + ':' + s.treatment).join('/');
    const [ink, mid, sky, gold] = model.ed.palette;
    for (const [name, value] of Object.entries({ ink, mid, sky, gold })) host.style.setProperty('--' + name, value);
    const key = owner + '/' + year;
    // The page header survives the loading state. Blazor replaces the select and player.
    const header = picker.closest('header');
    const continuing = onward.get(header) === key && model.stops[0]?.kind === 'midnight';
    onward.delete(header);
    const limit = () => model.stops.length;
    const nowYear = () => currentYear;
    let posterJob = 0,
        summitRank = 3,
        showRange = false,
        lookup = [],
        step = limit() && !continuing ? -1 : 0,
        secondBeat = false,
        clockView = false,
        extra = null,
        trailBand = null,
        season = 0;
    if (bookmarks.get(key)?.fingerprint !== fingerprint) bookmarks.delete(key);
    $('cover').querySelector('.coverArt').innerHTML = printArt(model, 'start');
    dimensions($('summary'));
    const seq = () => String(step + 1).padStart(2, '0');
    const kickerLine = (label) => `<div class="kicker"><span>${seq()}</span>${label}</div>`;
    function showCover() {
        const saved = bookmarks.get(key);
        const resume = $('cover').querySelector('.resume');
        resume.hidden = !saved;
        resume.nextElementSibling.hidden = !!saved;
        if (saved) resume.textContent = 'Resume stop ' + (saved.step + 1) + ' of ' + limit();
    }
    function rowButton(label, list, caption = '') {
        const index = lookup.push({ label, rows: list }) - 1;
        return `<button type="button" class="evidence" data-list="${index}">${caption || label} ${icon('right', 16)}</button>`;
    }
    function footer(i, n, action) {
        const controls = $('controls');
        controls.querySelector('.back span').textContent = showRange ? 'Back to countdown' : 'Back';
        controls.querySelector('.progress span').textContent = (i + 1) + ' of ' + n;
        controls.querySelector('.forward span').textContent = action;
        return trailPath(model, i, { lead: 'Sport standings' });
    }
    const periodName = (items) =>
        items[0].date === items.at(-1).date ? day(items[0]) : day(items[0], true) + ' – ' + day(items.at(-1), true);
    function evidenceButton(items, label, html, css = '') {
        const index = lookup.push({ label, rows: items }) - 1;
        return `<button type="button" class="${css}" data-list="${index}" aria-label="${label}">${html}</button>`;
    }
    const { mountainScene, sevenDays, twoWorlds, story } =
        createStoryScenes(model, currentYear, kickerLine, rowButton, evidenceButton, periodName);
    function storyChoices() {
        openDialog($('choices'));
    }
    function specialScene(stop) {
        const scene = stop.renderer === 'multisport' ? mixedScene : rideScene;
        return scene(stop, {
            stops: model.stops,
            secondBeat: secondBeat || (!extra && stop.kind === 'hidden' && !stop.reveal),
            extra,
            kicker: extra ? (label) => `<div class="kicker">Bonus · ${label}</div>` : kickerLine,
            rowButton,
            evidenceButton,
            periodName,
        });
    }
    function play() {
        if (extra) return specialScene(extra);
        const stop = model.stops[step];
        if (stop.matrix && !clockView)
            return `${specialScene(stop)}${footer(step, limit(), 'Next stop')}`;
        if (stop.kind === 'daylight' && !clockView)
            return `${sunScene(model, stop, kickerLine, evidenceButton)}${footer(step, limit(), 'Next stop')}`;
        if (stop.kind === 'daylight') return daylight(trailBand ?? stop.featured);
        const final = step === limit() - 1;
        if (stop.podium && showRange) {
            return `${mountainScene(stop)}${footer(step, limit(), final ? 'See your year' : 'Next stop')}`;
        }
        const firstHalf = stop.reveal && !secondBeat;
        const revealed = secondBeat || !stop.reveal;
        const scene =
            chapterScene(stop, model, revealed, kickerLine, rowButton, evidenceButton, summitRank) ??
            editionScene(stop, model, revealed, kickerLine, rowButton, evidenceButton, step) ??
            (stop.renderer
                ? specialScene(stop)
                : stop.kind === 'ridge'
                  ? mountainScene(stop)
                  : stop.kind === 'contrast'
                    ? twoWorlds(stop)
                    : stop.kind === 'week' || stop.kind === 'finish'
                      ? sevenDays(stop)
                      : story(stop, secondBeat || !stop.reveal));
        let action = forwardLabel(stop);
        if (firstHalf) action = ({
            twins: 'Reveal the gap',
            lead: 'Compare time',
            hidden: 'Look closer',
            gap: 'Return to the trail',
            calendarDuel: 'Compare kilometres',
            breakaway: 'Reveal ' + weekdays[weekday(stop.a)],
        })[stop.kind] ?? 'The next day';
        return `${scene}
        ${footer(step, limit(), action)}`;
    }
    function forwardLabel(stop) {
        if (stop.podium && summitRank > 1) return 'Next peak';
        return step === limit() - 1 ? 'See your year' : 'Next stop';
    }
    function dial(bands, active = false) {
        const list = bands.flatMap((b) => b.rows);
        const point = (m, r) =>
            [205 + r * Math.sin((m * Math.PI) / 720), 205 - r * Math.cos((m * Math.PI) / 720)]
                .map((v) => v.toFixed(2))
                .join(' ');
        const ring = (r) => `<circle cx="205" cy="205" r="${r}" fill="none" stroke="#a9c8df" stroke-opacity=".16"/>`;
        let markings = Array.from(
            { length: 96 },
            (_, i) =>
                `<path d="M${point(i * 15, 166)}L${point(i * 15, i % 4 ? 169 : 173)}" stroke="#9eb1ce" opacity="${i % 4 ? 0.4 : 1}"/>`,
        ).join('');
        for (let h = 0; h < 24; h += 3) {
            const [x, y] = point(h * 60, 188).split(' ');
            markings += `<text x="${x}" y="${y}" dy=".35em" text-anchor="middle" fill="#d2ddeb" font-size="13">${String(h).padStart(2, '0')}</text>`;
        }
        const b = bands.at(-1),
            shade = active
                ? `<path d="M205 205L${point(b.from * 60, 163)}A163 163 0 0 1 ${point(b.to * 60, 163)}Z" fill="#a2c6fc" opacity=".10"/>`
                : '';
        const bins = new Map();
        const lastDay = new Date(Date.UTC(year, 1, 29)).getUTCMonth() === 1 ? 365 : 364;
        for (const r of list) {
            const pos = point(r.minutes, 57 + (103 * r.ordinal) / lastDay);
            if (!bins.has(pos)) bins.set(pos, []);
            bins.get(pos).push(r);
        }
        const dots = [...bins]
            .map(([pos, items]) => {
                const [x, y] = pos.split(' '),
                    r = items[0],
                    multiple = items.length > 1;
                const title = items.map((v) => smallDate(v) + ' · ' + sports[v.s] + ' · ' + dur(v.seconds)).join(' / ');
                return `<circle cx="${x}" cy="${y}" r="${multiple ? 4.7 : 3.15}" fill="${['#69e0bd', '#ff9965', '#8db2ff', '#dc9eff'][r.s]}" stroke="${multiple ? '#fff' : '#161c33'}" stroke-width="${multiple ? 1.8 : 0.7}"><title>${title}</title></circle>`;
            })
            .join('');
        return `<svg class="dial" viewBox="0 0 410 410" role="img" aria-label="24-hour start clock, ${list.length} activities. January inside, December outside. Profile local time.">${shade}${[55, 82, 109, 136, 163].map(ring).join('')}${markings}${dots}<circle cx="205" cy="205" r="52" fill="#171c34"/><text x="205" y="207" text-anchor="middle" font-size="31" font-weight="650" fill="white">${list.length}</text><text x="205" y="227" text-anchor="middle" fill="#c4cce1" font-size="12">${active ? b.label.toLowerCase() : 'starts'}</text></svg>`;
    }
    function daylightStory(band) {
        const { label, count, lead, hours, peak, rows } = band;
        const previous = model.bands[model.bands.indexOf(band) - 1];
        const period = label.toLowerCase(),
            range = hourLabel(peak.h) + '–' + hourLabel(peak.h + 1);
        const ties = hours.filter((slot) => slot.n === peak.n).length;
        if (lead && previous?.lead && previous.lead.i !== lead.i && count > 1 && previous.count > 1) {
            const wheels = previous.lead.name === 'Cycling' && lead.name === 'Walking';
            const title = wheels
                ? `${previous.label}s on wheels.<br><em>${label}s on foot.</em>`
                : `From ${previous.lead.name.toLowerCase()}<br><em>to ${lead.name.toLowerCase()}.</em>`;
            const result = (b) => `<b>${b.lead.n} of ${b.count}</b> ${b.label.toLowerCase()} starts`;
            return {
                title,
                copy: `${previous.lead.name} led with ${result(previous)}. ${lead.name} led with ${result(band)}.`,
            };
        }
        if (count === 1) {
            const a = rows[0];
            return {
                title: `One ${period}<br><em>${nouns[a.s]}.</em>`,
                copy: `On ${day(a)} you set off at <b>${clock(a)}</b> and covered <b>${dist(a.metres)}</b>.`,
            };
        }
        const single = lead?.n === count,
            what = single ? nouns[lead.i] + 's' : 'activities';
        const detail = lead && !single ? ` ${lead.name} led with ${one(lead.n, 'start')}.` : '';
        if (ties === 1 && count >= 10 && count >= model.rows.length * 0.75 && model.bands.length > 1) {
            return {
                title: `${count} ${single ? what : 'starts'}<br><em>${['before noon', 'in the afternoon', 'in the evening'][band.i]}.</em>`,
                copy: `Most of your activities began in this window. <b>${peak.n} starts</b> fell between ${hourLabel(peak.h)} and ${hourLabel(peak.h + 1)}.`,
            };
        }
        if (ties > 1) {
            const copy =
                peak.n === 1
                    ? `Each of your ${period} ${what} started in a different hour.`
                    : `${ties} hours shared the lead with <b>${one(peak.n, 'start')} each</b>.`;
            return {
                title: `${count} ${period}<br><em>${single ? what : 'starts'}.</em>`,
                copy: copy + detail,
            };
        }
        return {
            title: `Your ${period} peak<br><em>${range}</em>`,
            copy: `<b>${peak.n} of your ${count}</b> ${period} ${what} started in this hour.${detail}`,
        };
    }
    function clockKey() {
        return '<figcaption>Dots show local start times clockwise.<br>January inside, December outside. Dots can overlap.</figcaption>';
    }
    function seasonalMorning(band, start) {
        const range = months[start].slice(0, 3) + '–' + months[start + 2].slice(0, 3);
        const labels = [range, 'Other months', 'Full year'];
        const controls = `<div class="bandChoice seasons" role="group" aria-label="Morning date range">${labels
            .map((name, i) => `<button data-season="${i}" aria-pressed="${season === i}">${name}</button>`)
            .join('')}</div>`;
        if (season === 2) return { ...daylightStory(band), controls, view: band };

        const inside = (a) => a.m >= start && a.m <= start + 2;
        const inRange = (a) => inside(a) === (season === 0);
        const rows = band.rows.filter(inRange);
        const total = model.rows.filter(inRange).length;
        const others = band.count - rows.length;
        const rest = model.rows.length - total;
        const what = model.rows.every((r) => r.s === model.rows[0].s) ? nouns[model.rows[0].s] + 's' : 'activities';
        const hours = band.hours.map(({ h }) => ({ h, n: rows.filter((a) => a.hour === h).length }));
        return {
            controls,
            view: { ...band, rows, hours, count: rows.length, range: labels[season] },
            title: `${labels[season]}.<br><em>${startShare(rows.length, total)} before noon.</em>`,
            copy: `<b>${rows.length} of ${total}</b> ${what} started before noon. ${season === 0 ? 'In the other months' : 'In ' + range}, it was <b>${others} of ${rest}</b> (${startShare(others, rest)}).`,
        };
    }
    function daylight(band) {
        const startMonth = model.stops[step].seasonStartMonth;
        const {
            title,
            copy,
            controls = '',
            view = band,
        } = band.from === 0 && startMonth ? seasonalMorning(band, startMonth - 1) : daylightStory(band);
        const { i, label, from, to, rows, hours, range } = view;
        const scale = controls ? band.peak.n : model.hourMax;
        const hourButton = ({ h, n }) => {
            const time = hourLabel(h) + ' – ' + hourLabel(h + 1);
            const index =
                lookup.push({
                    label: range ? range + ' · ' + time : time,
                    rows: rows.filter((a) => a.hour === h),
                }) - 1;
            return `<button data-list="${index}" ${n ? '' : 'disabled'} aria-label="${time}, ${one(n, 'start')}" title="${hourLabel(h)} · ${one(n, 'start')}"><b>${n || ''}</b><i data-style="height:${(n * 46) / scale}px"></i><span>${String(h).padStart(2, '0')}</span></button>`;
        };
        const tabs =
            model.bands.length > 1
                ? `<div class="bandChoice" role="group" aria-label="Time of day">${model.bands.map((b) => `<button data-band="${b.i}" aria-pressed="${b === band}">${b.label}</button>`).join('')}</div>`
                : '';
        const kicker = `<span>${String(step + 1).padStart(2, '0')}</span> Daylight`;
        return `<article class="night trailClock">
 ${landscape([2, 1, 4][i], 'daylight')}
 <div class="story"><div class="kicker">${kicker} · ${hourLabel(from)}–${hourLabel(to)}</div>
 <button class="evidence" data-do="clock">${model.stops[step].matrix ? 'Show weekday grid' : 'Back to Daylight story'}</button>
 ${tabs}
 <h2 tabindex="-1">${title}</h2>
 <p>${copy}</p>
 ${controls}
 <div class="slotHint"><span>Starts per hour · ${range ?? year + (year === nowYear() ? ' so far' : '')}</span><span>Scale 0–${scale}</span></div>
 <div class="slots ${from === 0 ? 'twelve' : ''}">${hours.map(hourButton).join('')}</div>
 <div class="slotHelp">${rows.length ? 'Select an hour to see its activities.' : 'No morning starts in these months.'}${model.all.count > model.rows.length ? `<br>Only measured starts here. The summary includes ${one(model.all.count - model.rows.length, 'activity')} with no measurements.` : ''}</div>
 ${rows.length ? rowButton(range ? 'Morning starts · ' + range : label + ' starts', rows, range ? 'See ' + one(rows.length, 'morning start') : 'See ' + label.toLowerCase() + ' activities') : ''}</div>
 <figure>${dial([view], true)}${clockKey()}${legend(rows)}</figure>
 </article>${footer(step, limit(), step === limit() - 1 ? 'See your year' : 'Next stop', true)}`;
    }
    function legend(list) {
        return `<div class="legend">${sports.map((s, i) => (list.some((r) => r.s === i) ? `<span><i data-style="background:${['#69e0bd', '#ff9965', '#8db2ff', '#dc9eff'][i]}"></i>${s}</span>` : '')).join('')}</div>`;
    }
    function fullClock(title) {
        return `<div class="endDial"><div><div class="kicker">All 24 hours</div>${title}${model.allBands.map((b) => rowButton(b.label, b.rows, b.label + ' · ' + b.count)).join('')}${legend(model.allRows)}</div><figure>${dial(model.allBands)}${clockKey()}</figure></div>`;
    }
    function showSummary() {
        const summary = $('summary');
        if (!$('highlight').textContent) {
            summary.querySelector('.coverArt').innerHTML = printArt(model, 'end', 1);
            $('highlight').textContent = souvenir(model);
            paint($('endPath'), trailPath(model, limit()));
        }
        if ($('endClock')) paint($('endClock'), fullClock('<h3>Daylight</h3>'));
    }

    function render(focus = false) {
        $('content').className = 'ed-' + model.ed.key + ' view-' + (model.stops[step]?.treatment || 'cover');
        if (step >= 0 && step < limit())
            bookmarks.set(key, { fingerprint, step, secondBeat, clockView, band: trailBand?.i, season, summitRank, showRange });
        if (step === limit()) bookmarks.delete(key);
        lookup = [];
        $('status').textContent = '';
        const cover = step < 0, summary = step === limit() && !extra;
        const visible = cover ? $('cover') : summary ? $('summary') : $('playback');
        $('content').querySelector('.summaryLink').hidden = !(step < limit() && completed.get(key) === fingerprint);
        $('cover').hidden = !cover;
        $('summary').hidden = !summary;
        $('playback').hidden = cover || summary;
        $('controls').hidden = !!extra;
        $('bonusControls').hidden = !extra;
        if (cover || summary) $('stage').replaceChildren();
        if (!summary) $('endClock')?.replaceChildren();
        if (cover) showCover();
        else if (summary) showSummary();
        else paint($('stage'), play());
        shelf.hidden = !(cover || summary);
        if (focus) {
            visible.querySelector('h2')?.focus({ preventScroll: true });
            const rect = visible.getBoundingClientRect();
            const top = window.scrollY + rect.top;
            const onTrail = step >= 0 && step < limit();
            const barHeight = document.querySelector('.topbar')?.offsetHeight ?? 0;
            window.scrollTo(
                0,
                onTrail ? Math.max(0, Math.min(top - barHeight - 8, top + rect.height - window.innerHeight + 12)) : 0,
            );
        }
    }
    function list(title, rows) {
        // Send only indexes from the mounted snapshot. Large lists are paged in
        // Razor, and the complete annual list needs no interop payload.
        const indexes = rows === model.allRows ? null : rows.map((r) => r.index);
        // Stream large selections so a single SignalR message never holds thousands of indexes.
        const stream = indexes?.length > 100
            ? DotNet.createJSStreamReference(new TextEncoder().encode(JSON.stringify(indexes)))
            : null;
        activityDialog.invokeMethodAsync('OpenAsync', title, stream ? null : indexes, stream).catch(() => {
            if (root.isConnected) $('status').textContent = 'Could not open activities. Try again.';
        });
    }

    $('modal').addEventListener('close', () => {
        posterJob++;
        $('printOut').replaceChildren();
    });
    root.addEventListener('click', (e) => {
        const button = e.target.closest('button');
        if (!button || button.disabled || !Object.keys(button.dataset).length) return;
        const d = button.dataset,
            act = d.do;
        if (act === 'poster') {
            $('showStats').checked = true;
            openDialog($('modal'));
            const update = async () => {
                const el = $('printOut'),
                    stats = $('showStats').checked;
                const job = ++posterJob;
                el.textContent = 'Preparing image…';
                try {
                    const png = await posterPNG(model, stats);
                    if (job !== posterJob || !el.isConnected) return;
                    el.innerHTML = `<img alt="${year} · ${model.title.replace('|', ' ')}${stats ? ' ' + souvenir(model) + ' · ' + model.all.count + ' activities, ' + dist(model.all.metres) + ', ' + dur(model.all.seconds) : ''}" src="${png}"><a class="primary" download="Trail-${year}${stats ? '' : '-art'}.png" href="${png}">Download PNG · 1600 × 1120</a>`;
                } catch {
                    if (job === posterJob)
                        el.textContent = 'The poster could not be rendered. Close and reopen to try again.';
                }
            };
            $('showStats').onchange = update;
            update();
            return;
        }
        if (act === 'close') return button.closest('dialog').close();
        if (act === 'onward' && !picker.disabled) {
            picker.value = String(year + 1);
            if (picker.value) {
                onward.set(header, owner + '/' + (year + 1));
                picker.dispatchEvent(new Event('change', { bubbles: true }));
                window.scrollTo(0, 0);
            }
            return;
        }
        if (d.mx !== undefined) {
            const message = changeLayer(button);
            if (message) $('status').textContent = message;
            return;
        }
        if (act === 'inspect') {
            secondBeat = !secondBeat;
            render(true);
            return;
        }
        if (d.list !== undefined) {
            const { label, rows } = lookup[+d.list];
            return list(label, rows);
        }
        if (act === 'range') {
            showRange = true;
            render(true);
            return;
        }
        if (d.place !== undefined) {
            summitRank = Number(d.place);
            const board = button.closest('.summitBoard');
            for (const b of board.querySelectorAll('[data-place]')) b.setAttribute('aria-pressed', String(b === button));
            for (const pane of board.querySelectorAll('[data-rank]')) pane.hidden = pane.dataset.rank !== d.place;
            bookmarks.get(key).summitRank = summitRank;
            $('content').querySelector('.forward span').textContent = forwardLabel(model.stops[step]);
            $('status').textContent = board.querySelector('[data-rank]:not([hidden])').innerText;
            return;
        }
        if (d.trace !== undefined) {
            const panel = button.closest('.rideVisual');
            for (const b of panel.querySelectorAll('[data-trace]'))
                b.setAttribute('aria-pressed', String(b === button));
            for (const [i, line] of panel.querySelectorAll('.roadLine').entries()) {
                line.style.animation = 'none';
                line.style.opacity = d.trace === 'both' || i === Number(d.trace) ? '1' : '0';
            }
            $('status').textContent = button.textContent + ' selected';
            return;
        }
        if (act === 'clock') {
            clockView = !clockView;
            render();
            $('content').querySelector('[data-do="clock"]').focus();
            $('status').textContent = clockView ? 'Showing the Daylight clock' : 'Showing the Daylight story';
            return;
        }
        if (d.extra !== undefined) {
            $('choices').close();
            extra = model.bonus[Number(d.extra)];
            secondBeat = false;
            render(true);
            return;
        }
        if (act === 'return' || act === 'summary') {
            extra = null;
            render(true);
            if (act === 'return') {
                $('content').querySelector('[data-do="choices"]').focus({ preventScroll: true });
                storyChoices();
            }
            return;
        }
        if (act === 'choices') return storyChoices();
        if (d.go !== undefined || d.way !== undefined) {
            if (d.way !== undefined && +d.way >= step) return;
            if ($('choices').open) $('choices').close();
            step = Number(d.go ?? d.way);
            summitRank = 3;
            showRange = false;
            clockView = false;
            secondBeat = false;
            trailBand = null;
            season = 0;
            render(true);
            return;
        }
        if (d.sort) return;
        if (act === 'all') return list('All activities · ' + year, model.allRows);
        if (d.sport !== undefined)
            return list(
                sports[d.sport] + ' · ' + year,
                model.allRows.filter((a) => a.s === +d.sport),
            );
        if (d.band !== undefined || d.season !== undefined) {
            if (button.getAttribute('aria-pressed') === 'true') return;
            if (d.season !== undefined) season = +d.season;
            else trailBand = model.bands.find((b) => b.i === +d.band);
            render();
            const selector = d.season !== undefined ? '[data-season]' : '[data-band]';
            $('content')
                .querySelector(selector + '[aria-pressed="true"]')
                .focus({ preventScroll: true });
            $('status').textContent = $('content').querySelector('.story p').textContent;
            return;
        }
        if (d.month !== undefined) return list(months[d.month] + ' ' + year, model.allMonthly[d.month].rows);

        if (act === 'resume') {
            const saved = bookmarks.get(key);
            if (!saved || saved.fingerprint !== fingerprint || saved.step < 0 || saved.step >= limit()) return;
            ({ step, secondBeat, season, clockView, summitRank, showRange } = saved);
            trailBand = model.bands.find((b) => b.i === saved.band) ?? null;
            render(true);
            return;
        }
        if (act === 'next' || act === 'back') return move(act === 'next' ? 1 : -1);
        if (act === 'replay') {
            clockView = false;
            step = -1;
            secondBeat = false;
            trailBand = null;
            season = 0;
        }
        if (act === 'finish' && completed.get(key) === fingerprint) step = limit();
        summitRank = 3;
        showRange = false;
        render(true);
    });
    function move(delta) {
        if (root.querySelector('dialog[open]')) return;
        if (extra) {
            extra = null;
            render(true);
            if (delta < 0) storyChoices();
            return;
        }
        if (!limit() || step + delta > limit() || step + delta < -1) return;
        const goingBack = delta < 0;
        if (showRange && goingBack) {
            showRange = false;
            render(true);
            return;
        }
        if (!showRange && model.stops[step]?.podium && summitRank - delta >= 1 && summitRank - delta <= 3) {
            summitRank -= delta;
            render(true);
            return;
        }
        showRange = false;
        summitRank = goingBack ? 1 : 3;
        if (model.stops[step]?.reveal && secondBeat === goingBack) secondBeat = !secondBeat;
        else {
            step += delta;
            secondBeat = goingBack && !!model.stops[step]?.reveal;
        }
        if (model.stops[step]?.kind !== 'daylight') clockView = false;
        if (step === -1) {
            clockView = false;
            trailBand = null;
            season = 0;
            secondBeat = false;
        }
        if (step === limit()) completed.set(key, fingerprint);
        render(true);
    }
    root.addEventListener('keydown', (e) => {
        if (e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || e.defaultPrevented) return;
        if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
        // Ordinary evidence buttons regain focus after a dialog. Keep the arrow
        // shortcuts available there, leaving horizontal scrolling to the panorama.
        if (e.target.closest('dialog,.scrollMount,[aria-pressed]')) return;
        e.preventDefault();
        move(e.key === 'ArrowRight' ? 1 : -1);
    });
    render(continuing);
}
