function themeFor(a) {
    if (a.hour >= 21 || a.hour < 5) return a.m >= 5 && a.m < 11 ? 4 : 0;
    return a.m >= 8 && a.m < 11 ? 3 : a.m === 11 || a.m < 2 ? 2 : a.m < 5 ? 1 : 5;
}
export function atmosphere(a) {
    const time = a.hour < 5 || a.hour >= 21 ? 'Night' : a.hour < 12 ? 'Morning' : a.hour < 17 ? 'Afternoon' : 'Evening';
    return ['Winter', 'Spring', 'Summer', 'Autumn'][Math.floor(((a.m + 1) % 12) / 3)] + ' · ' + time;
}
// Original vector scenery. The path is illustrative. Only the labelled charts encode activity data.
const palettes = [
    [
        '#071d30',
        '#15425a',
        '#699ea8',
        '#a2d4d7',
        '#467d91',
        '#20536a',
        '#174458',
        '#0d3446',
        '#082938',
        '#061e2b',
        '#ffcf7e',
    ],
    [
        '#102e2a',
        '#266450',
        '#ffdf96',
        '#faf0cb',
        '#82b297',
        '#508e73',
        '#2f7459',
        '#145642',
        '#103f34',
        '#0a332b',
        '#ffcc6a',
    ],
    [
        '#112940',
        '#2e5467',
        '#ffcf91',
        '#fff0d3',
        '#87a9ac',
        '#42758a',
        '#356176',
        '#23495f',
        '#19394e',
        '#102e3e',
        '#ffba64',
    ],
    [
        '#342239',
        '#804251',
        '#ffba6f',
        '#fff0c7',
        '#c67b68',
        '#a04f48',
        '#843e40',
        '#602f39',
        '#442837',
        '#2c2230',
        '#ffe089',
    ],
    [
        '#131635',
        '#33437b',
        '#e19b8e',
        '#e7e1fb',
        '#787da9',
        '#4f5c90',
        '#3f4977',
        '#283761',
        '#222948',
        '#131933',
        '#ffdc9b',
    ],
    [
        '#132e38',
        '#376c77',
        '#f7ccb4',
        '#fff4d9',
        '#9bc4bc',
        '#437e80',
        '#386a6c',
        '#1a535b',
        '#103944',
        '#0c2e38',
        '#ffd18a',
    ],
];
export function landscape(p, tag, when = null, motif = '') {
    // Illustrative lighting follows the local start hour, never estimates sunrise.
    const hour = when?.hour ?? 13,
        m = when?.m ?? 6;
    if (when) p = themeFor(when);
    const winter = [0, 1, 11].includes(m);
    const autumn = m >= 8 && m <= 10;
    const colors = palettes[p].slice();
    if (when && hour >= 5 && hour < 10) {
        colors[1] = '#536a80';
        colors[2] = '#ffc5a0';
        colors[10] = '#ffe3a2';
    } else if (when && hour >= 17 && hour < 21) {
        colors[1] = '#a55258';
        colors[2] = '#ffb373';
        colors[10] = '#ffdc87';
    }
    const high = motif === 'ridge',
        twins = motif === 'duo',
        loops = motif === 'repeat';
    if (high && hour >= 5 && hour < 21) {
        colors.splice(
            0,
            10,
            '#192339',
            '#645584',
            '#ff9d71',
            '#fff6cf',
            '#ae98b2',
            '#585080',
            '#594569',
            '#3b3e62',
            '#272b4d',
            '#171f37',
        );
    }
    if (twins && hour >= 5 && hour < 21) {
        colors.splice(
            0,
            10,
            '#113039',
            '#36707d',
            '#dff2c5',
            '#f6f7ce',
            '#79af9f',
            '#337975',
            '#398384',
            '#1c5f65',
            '#10454b',
            '#0a2836',
        );
    }
    const [ink, sky, horizon, snow, peak, ridge, distant, mid, near, base, gold] = colors;
    let seed = 217 + p * 337 + m * 57 + hour * 27;
    function rand() {
        seed = (seed * 16807) % 2147483647;
        return seed / 2147483647;
    }
    const night = when ? hour < 5 || hour >= 21 : p === 0 || p === 4;
    const path = (d, c, opts = '') => `<path d="${d}" fill="${c}" ${opts}/>`;
    const circle = (x, y, r, c, o = 1) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${c}" opacity="${o}"/>`;
    const url = (id) => `url(#${tag}${id})`;
    const fill = (id, colours, h = false) =>
        `<linearGradient id="${tag}${id}" x2="${h ? 1 : 0}" y2="${h ? 0 : 1}">${colours.map(([t, c, o = 1]) => `<stop offset="${t}%" stop-color="${c}" stop-opacity="${o}"/>`).join('')}</linearGradient>`;
    const grad =
        fill('sky', [
            [0, ink],
            [26, sky],
            [64, horizon],
            [100, horizon],
        ]) +
        fill(
            'veil',
            [
                [0, ink, 0.98],
                [29, ink, 0.93],
                [44, ink, 0.72],
                [61, ink, 0],
            ],
            true,
        ) +
        fill('water', [
            [0, horizon],
            [100, ridge],
        ]) +
        fill('light', [
            [0, gold, 0.04],
            [100, gold, 0.55],
        ]);
    let stars = '',
        clouds = '',
        forest = '',
        lake = '',
        texture = '';
    for (let i = 0; i < 118; i++) {
        const x = 385 + rand() * 635,
            y = rand() * 199;
        stars += circle(x, y, rand() * 1.25 + 0.3, snow, 0.24 + rand() * 0.65);
        if (i % 12 === 0) stars += path(`M${x - 4} ${y}l3.3-.8.7-4 .7 4 3.3.8-3.3.7-.7 4-.7-4Z`, snow);
    }
    for (let i = 0; i < 18; i++) {
        const x = 476 + rand() * 570,
            y = 72 + rand() * 145;
        clouds += path(`M${x} ${y}q19 0 25-4t27-2q3-7 24-3t51 9Z`, snow, `opacity="${0.05 + rand() * 0.12}"`);
    }
    function trees(start, end, step, curve, h, c) {
        let d = '';
        for (let x = start; x < end; x += step * (0.55 + rand() * 0.85)) {
            let y = curve(x),
                k = h * (0.25 + rand() * 0.8),
                w = k * 0.18;
            d += `M${x.toFixed(1)} ${y.toFixed(1)}l${-w} 0 ${w * 0.6} ${-k * 0.36}h${-w * 0.33}l${w * 0.43} ${-k * 0.31}h${-w * 0.22}l${w * 0.52} ${-k * 0.33} ${w * 0.52} ${k * 0.33}h${-w * 0.22}l${w * 0.43} ${k * 0.31}h${-w * 0.33}l${w * 0.6} ${k * 0.36}Z`;
        }
        return path(
            d.replace(/\.\d{2,}/g, (s) => s.slice(0, 2)),
            c,
        );
    }
    function mountain(x, y, k) {
        return `<g transform="translate(${x} ${y}) scale(${k})">
  ${path('M-235 153 -142 85 -132 86 -112 70 -87 62 -66 43 -46 37 -30 20 -19 21 0 0 24 24 47 39 61 39 85 61 106 69 168 120 237 159V180H-235Z', peak)}
  ${path('M0 0 24 24 47 39 61 39 85 61 106 69 168 120 237 159 84 126 36 83 11 80 -19 51 9 58 -8 29Z', ridge)}
  ${path('M-112 70 -87 62 -66 43 -46 37 -30 20 -19 21 0 0 24 24 47 39 61 39 85 61 106 69 70 56 48 46 63 68 24 36 17 42 1 11 -7 33 -21 29 -35 53 -39 44 -75 68 -64 55Z', snow)}
  ${path('M-76 86 -26 45 -44 73 -48 66ZM-145 103l47-31 31-4 -37 12ZM-22 64l15-25 16 24 -14-9ZM73 72l18 11 20 24Z', snow, 'opacity=".45"')}</g>`;
    }
    const sx = high ? 889 : twins ? 778 : [814, 743, 670, 780, 807, 717][p],
        sy = high ? 111 : twins ? 83 : [98, 126, 122, 126, 97, 96][p];
    const sun = `${circle(sx, sy, 84, gold, 0.045)}${circle(sx, sy, 66, gold, 0.08)}${circle(sx, sy, night ? 33 : 51, night ? '#fff0c3' : gold)}
 ${night ? circle(sx + 13, sy - 11, 28, sky) : ''}`;
    const hills = high
        ? mountain(542, 137, 1) +
          mountain(997, 136, 1.02) +
          mountain(743, 77, 1.74) +
          path('M742 78V31H745V78Z', base) +
          path('M745 32q14-5 24 1t19 0v17q-9 5-20-1t-23 0Z', gold)
        : twins
          ? mountain(491, 162, 0.95) + mountain(677, 109, 1.25) + mountain(875, 110, 1.24)
          : mountain(569, 155, 0.92) +
            mountain(972, 122, 1.04) +
            mountain([695, 868, 821, 638, 704, 856][p], [126, 119, 97, 128, 141, 137][p], 1.13);
    forest += path('M0 199Q214 167 490 207T752 285L1000 223V350H0Z', distant);
    forest += trees(425, 720, 3, (x) => 215 + (x - 425) * 0.24 + 10 * Math.sin(x / 47), 20, distant);
    forest += path('M0 223Q337 169 518 249T861 289Q916 252 1000 239V460H0Z', mid);
    forest += trees(397, 673, 4, (x) => 219 + Math.pow((x - 397) / 276, 1.35) * 94, 34, mid);
    forest += trees(846, 1007, 3, (x) => 305 - (x - 846) * 0.4, 29, mid);
    lake += path('M474 292Q704 287 890 295L1000 330V380H450Z', url('water'));
    for (let i = 0; i < 68; i++)
        lake += path(
            `M${515 + rand() * 460} ${294 + rand() * 52}h${4 + rand() * 42}l-9 1.2h-31Z`,
            snow,
            `opacity="${0.15 + rand() * 0.42}"`,
        );
    const shore =
        path('M0 257Q408 244 586 303L674 321 644 323 808 355H0Z', near) +
        trees(413, 631, 6, (x) => 271 + (x - 413) * 0.23, 49, near) +
        path('M1000 267Q934 276 867 307L825 311 896 314 775 353H1000Z', near) +
        trees(848, 1010, 6, (x) => 320 - (x - 848) * 0.28, 59, near);
    const field =
        path('M0 335Q236 274 527 364C649 388 669 326 758 326Q879 323 1000 364V470H0Z', mid) +
        path('M351 423Q601 378 681 363T1000 348V470H351Z', near);
    const road = loops
        ? path(
              'M734 331 C735 345 909 332 882 357 S557 382 610 355 S797 361 802 397 S642 400 654 427 Q658 439 760 478',
              'none',
              `stroke="${peak}" stroke-width="15"`,
          ) +
          path(
              'M734 331 C735 345 909 332 882 357 S557 382 610 355 S797 361 802 397 S642 400 654 427 Q658 439 760 478',
              'none',
              `stroke="${gold}" stroke-width="3.3" stroke-linecap="round" stroke-dasharray="3 8"`,
          )
        : path(
              'M739 331C730 349 861 344 847 363C832 381 660 390 677 418Q685 433 804 461H638C593 434 603 409 653 396C734 377 818 378 830 362C836 350 721 350 735 331Z',
              p === 0 ? '#84bfc1' : peak,
          ) +
          path(
              'M738 331C720 351 859 348 839 363S667 384 652 414Q644 433 724 469',
              'none',
              `stroke="${gold}" stroke-width="3.3" stroke-linecap="round" stroke-dasharray="3 8"`,
          );
    const house = `<g transform="translate(702 284)">
 ${path('M4 23 24 5 61 10 69 27V49H4Z', base)}
 ${path('M4 23 24 5 40 23V49H4Z', ridge)}
 ${path('M36 8V-1H43V11ZM-3 25 22 0 57 5 75 28 40 26 22 8 3 27Z', ink)}
 ${path('M-3 25 22 0 57 5 59 8 22 5 0 28Z', snow)}
 ${path('M11 30h8v9h-8zm15 0h8v18h-8zm20 2h7v7h-7zm12 0h6v7h-6z', gold)}
 ${path('M41 -4q-7-8 1-13t1-15q16 9 5 17t-7 11', snow, 'opacity=".41"')}
 ${circle(29, 38, 19, gold, 0.12)}${circle(29, 38, 13, gold, 0.12)}</g>`;
    const tower = `<g transform="translate(735 330)">
 ${path('M-16 0 -12-52H13L17 0H11L8-45H-8L-11 0Z', base)}
 ${path('M-10-44 13-21H-12L15-1H9L-13-19V-24H8L-12-41Z', base)}
 ${path('M-14 0 12-22 13-17 -11 0ZM-12-26 8-47H12L-11-21Z', base)}
 ${path('M-25-47H25V-52H16V-71H-16V-52H-25Z', near)}
 ${path('M-13-66H13V-57H-13ZM-22-70 0-82 22-70Z', gold)}
 ${path('M-2-82V-107H0V-82ZM-5-67V-56H-3V-67ZM4-67V-56H6V-67Z', base)}
 ${path('M0-107Q8-111 16-106T31-105V-94Q22-92 14-96T0-97Z', '#ff8452')}</g>`;
    const beacon = `<g transform="translate(737 332)">
 ${path('M-16 0 -9-69H9L16 0Z', snow)}
 ${path('M-12-44H12L13-30H-13ZM-15-16H15L16 0H-16ZM-18-80 0-93 18-80Z', '#ce5a36')}
 ${path('M-16-65H16V-70H10V-81H-10V-70H-16ZM-4 0V-13H4V0Z', base)}
 ${path('M-7-78H7V-70H-7Z', gold)}${circle(0, -75, 18, gold, 0.19)}
 ${path('M4-75 180-98 182-53Z', gold, 'opacity=".19"')}</g>`;
    const camp = `<g transform="translate(732 334)">
 ${path('M-45 0 -14-43 26-40 54 0Z', gold)}
 ${path('M-14-43 16 0H54L26-40Z', '#eb8947')}
 ${path('M-30 0 -14-38 2 0Z', ink)}
 ${path('M-21-51 19 1M-9-52 -48 1M26-40 68 0', 'none', `stroke="${snow}" stroke-width="1.5"`)}
 ${circle(37, 3, 11, gold, 0.32)}${path('M29 5Q24 1 36-14Q33-6 39-4L42-10Q50 2 43 6Z', gold)}</g>`;
    function sail(x, y, k) {
        return `<g transform="translate(${x} ${y}) scale(${k})">
  ${path('M-28 0H26L16 9H-17ZM-2 0V-66H0V0Z', base)}
  ${path('M-5-61 -24-5H-5Z', snow)}
  ${path('M3-51 26-5H3Z', gold)}
  ${path('M-16 12H24L-7 14 -27 13Z', snow)}</g>`;
    }
    const dock = path('M723 329 748 329 761 310 747 310Z', base) + sail(699, 301, 0.72) + sail(789, 306, 1.08);
    const landmark = high ? house : twins ? dock : [house, camp, tower, beacon, house, dock][p];
    const foreground =
        trees(638, 705, 10, (x) => 363 - (x - 638) * 0.34, 61, near) +
        trees(785, 828, 8, (x) => 339 + (x - 785) * 0.17, 46, near) +
        path('M0 377Q318 365 651 460H0ZM750 466Q900 390 1000 367V466Z', base) +
        trees(352, 608, 11, (x) => 374 + (x - 352) * 0.36, 88, base) +
        trees(851, 1010, 13, (x) => 452 - (x - 851) * 0.46, 121, base) +
        trees(968, 1006, 25, (x) => 423, 218, base);
    for (let i = 0; i < 36; i++) texture += circle(rand() * 1000, 350 + rand() * 105, rand() * 1.8, gold, rand() * 0.4);
    const birds = [0, 1, 2]
        .map((v) =>
            path(
                `M${583 + v * 27} ${86 - v * 16 + (v === 2 ? 32 : 0)}q9 0 11 6 3-9 13-9`,
                'none',
                `stroke="${snow}" stroke-width="2.3" stroke-linecap="round"`,
            ),
        )
        .join('');
    return `<svg class="scenery" aria-hidden="true" viewBox="0 0 1000 460" preserveAspectRatio="none">
 <defs>${grad}</defs><rect width="1000" height="460" fill="${url('sky')}"/>
 ${night ? `<g class="stars">${stars}</g>` : `<g class="vapour">${clouds}</g>`}<g class="orb">${sun}</g>${night ? clouds : birds}${hills}${forest}${lake}${shore}${field}${road}${landmark}${foreground}${texture}
 ${winter || autumn ? '<g class="drift">' + Array.from({ length: winter ? 110 : 52 }, () => circle(380 + rand() * 620, rand() * 465, rand() * 1.7 + 0.6, winter ? '#fff' : gold, rand() * 0.65 + 0.1)).join('') + '</g>' : ''}
 <rect width="1000" height="460" fill="${url('veil')}"/>
 </svg>`;
}

const paths = {
    bars: '<path d="M4 20V10m5 10V4m6 16v-8m5 8V7"/>',
    map: '<path d="m3 5 6-2 6 2 6-2v16l-6 2-6-2-6 2zm6-2v16m6-14v16"/>',
    layers: '<path d="m2 8 10-5 10 5-10 5zM2 12l10 5 10-5M2 16l10 5 10-5"/>',
    calendar:
        '<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M7 3v4m10-4v4M3 10h18M7 14h1m4 0h1m4 0h1M7 17h1m4 0h1"/>',
    clock: '<circle cx="12" cy="12" r="9"/><path d="M12 6v6l4 2"/>',
    close: '<path d="M5 5l14 14m0-14L5 19"/>',
    Cycling:
        '<circle cx="5.5" cy="16.5" r="4.3"/><circle cx="18.5" cy="16.5" r="4.3"/><path d="M5.5 16.5 10 8l4 8.5H5.5L9.4 9H16L14 4h-3M16 9l2.5 7.5M7 6h4"/>',
    left: '<path d="m15 6-6 6 6 6"/>',
    mountain: '<path d="m1 19 9-15 9 15zM15 12l3-4 5 11h-4M7 10l3 2 3-2"/>',
    next: '<path d="M3 12h18m-7-7 7 7-7 7"/>',
    refresh: '<path d="M21 4v6h-6M3 20v-6h6M4 9a9 9 0 0 1 17 1M3 14a9 9 0 0 0 17 1"/>',
    right: '<path d="m9 6 6 6-6 6"/>',
    route: '<circle cx="5" cy="18" r="2.5"/><circle cx="19" cy="6" r="2.5"/><path d="M7.5 18H18a3 3 0 0 0 0-6H6a3 3 0 0 1 0-6h10"/>',
    Rowing: '<path d="M2 12h20l-4 5H6zM2 21q2-2 5 0t5 0 5 0 5 0M6 4l12 14M18 4 6 18"/>',
    Running: '<circle cx="15" cy="4" r="1.8"/><path d="m4 11 3-4 5 1 4 5h4M12 8l-3 6 6 2 2 6M2 19h5l3-5"/>',
    Walking: '<circle cx="13" cy="4" r="1.8"/><path d="m5 13 2-4 5-1 4 5 4 1M12 8l-2 7 5 2 1 5M10 15l-4 7"/>',
    pulse: '<path d="M2 12h5l3-9 4 18 3-9h5"/>',
    down: '<path d="m6 9 6 6 6-6"/>',
    flag: '<path d="M5 22V4c4-4 10 4 15 0v10c-5 4-11-4-15 0"/>',
};
export function icon(name, size = 18) {
    return (
        '<svg class="icon" width="' +
        size +
        '" height="' +
        size +
        '" aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">' +
        paths[name] +
        '</svg>'
    );
}
