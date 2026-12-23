import { dist, dur } from './format.js';
import { souvenir } from './editions.js';

// Vector prints are generated locally. No map tiles, track points or external fonts.
export function printArt(m, id, stage = 0, mode = 'cover') {
    const {
        key,
        palette: [ink, mid, sky, lit],
    } = m.ed;
    const loop = (n, f) => Array.from({ length: n }, (_, i) => f(i)).join('');
    let seed = m.year * 441;
    const rand = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
    const grad = (k, a, b, vertical = false) =>
        `<linearGradient id="${id + k}" x2="${vertical ? 0 : 1}" y2="${vertical ? 1 : 0}"><stop stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient>`;
    const url = (k) => 'url(#' + id + k + ')';
    const shape = (d, fill, o = 1) => `<path d="${d}" fill="${fill}" opacity="${o}"/>`;
    const line = (d, stroke, w, o = 1, attr = '') =>
        `<path d="${d}" fill="none" stroke="${stroke}" stroke-width="${w}" opacity="${o}" stroke-linecap="round" ${attr}/>`;
    const dot = (x, y, r, c, o = 1) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${c}" opacity="${o}"/>`;
    const alpine = key === 'heights',
        twin = key === 'echo',
        dual = key === 'worlds',
        repeat = key === 'repeat',
        multi = key === 'weave',
        dawn = key === 'beginning',
        stride = key === 'stride';
    const x = alpine ? 850 : dual ? 653 : twin ? 759 : repeat ? 815 : 743;
    const y = (dawn ? 207 : alpine ? 94 : twin ? 167 : multi ? 130 : 156) - stage * 26;
    const r = alpine ? 49 : repeat ? 70 : dual ? 63 : twin ? 61 : 84;
    const skyArt =
        loop(5, (i) => dot(x, y, r + 13 + i * 19, lit, 0.054)) +
        dot(x, y, r, lit) +
        dot(x, y - 5, r * 0.86, '#fffada', 0.4) +
        loop(15, (i) => {
            let xx = rand() * 1000,
                yy = 30 + rand() * 152;
            return shape(`M${xx} ${yy} l42 -3 25 -4 13 3 19 1 43 3Z`, lit, 0.17);
        }) +
        loop(45, (i) => dot(rand() * 1000, rand() * 130, rand() * 1.25, lit, 0.55));
    // Distant ridges, closer pine stands and a river in the valley.
    const peaks = loop(3, (i) => {
        let d = 'M-10 340';
        for (let j = 0; j <= 32; j++)
            d +=
                ' L' +
                j * 33 +
                ' ' +
                Math.round(
                    222 +
                        i * 25 +
                        Math.cos(j * 0.8 + i * 14) * 21 +
                        rand() * 30 -
                        (alpine ? 64 : 19) * Math.abs(Math.sin(j * 0.55 + i)),
                );
        return shape(d + ' V460 H-10Z', i === 0 ? mid : ink, i === 0 ? 0.45 : i === 1 ? 0.4 : 0.55);
    });
    const high = alpine
        ? shape('M250 314L481 190 533 207 610 129 634 132 742 38 781 98 812 92 1005 275V360Z', ink) +
          shape(
              'M481 190L533 207 610 129 634 132 742 38 781 98 812 92 949 231 827 155 815 166 746 83 768 161 724 130 651 190 678 143 601 219 612 147 535 228Z',
              '#bbebf8',
          ) +
          shape('M742 38L728 97 633 175 685 126 643 137Z M781 98L812 92 876 157 822 130 843 157Z', lit)
        : '';
    const water =
        shape('M0 278H1000V429H0Z', url('bay')) +
        loop(47, (i) => {
            let dy = rand() * 88;
            return line(`M${x - 28 + rand() * 91 - dy} ${279 + dy} h${rand() * 75}`, lit, rand() * 2, 0.45);
        });
    const slope = (p, q, z, h, c) => shape(`M0 ${p} C360 ${q} 735 ${z} 1000 ${h}V460H0Z`, c);
    const foothills = repeat
        ? loop(5, (i) => shape(`M${325 + i * 148} 388 q100 -${360 - i * 8} 240 0Z`, i % 2 ? ink : mid, 0.83))
        : '';
    const trees = loop(63, (i) => {
        const side = i < 40,
            xx = side ? 110 + rand() * 450 : 903 + rand() * 103;
        const yy = side ? 255 + 0.23 * xx : 365 - (xx - 903) * 0.92;
        const h = 14 + rand() * (side ? 63 : 120);
        return shape(`M${xx} ${yy - h}l${h * 0.19} ${h}h${-h * 0.38}Z`, ink);
    });
    const ground =
        slope(232, 226, 434, 280, ink) +
        slope(390, 392, 337, 328, mid) +
        trees +
        slope(270, 333, 510, 290, ink) +
        slope(387, 296, 440, 374, ink);
    const rails = dual
        ? shape('M771 0H1000V460H771Z', '#071c36', 0.82) +
          loop(16, (i) => line(`M771 ${84 + i * 14}L1000 ${i * 27 - 44}`, '#90ffd7', 1, 0.29)) +
          loop(9, (i) => line(`M${792 + 26 * i} 0v460`, '#8bdada', 1, 0.32)) +
          line('M771 0V460', lit, 3) +
          line('M772 281L834 247 851 276 899 189 923 239 957 140 1000 185', lit, 3)
        : '';
    const path1 = 'M458 480C829 396 1005 428 776 372S669 320 742 296';
    const roads = {
        beginning: 'M326 484C541 376 960 452 837 375S562 364 747 282',
        rhythm: 'M370 486C700 352 976 450 933 384S657 421 626 366S826 320 770 292',
        echo: 'M531 471C537 400 761 399 736 357S606 305 743 270',
        worlds: 'M519 482C704 391 971 416 848 364S710 390 677 343L771 281',
        heights: 'M652 490L849 392 661 353 828 311 743 287',
        repeat: 'M332 477Q399 364 467 432T604 408T741 381T878 356T1015 332',
        stride: path1,
        weave: path1,
    };
    const threads = ['#56dfae', '#ff985b', '#94c4ff', '#dda0f8'];
    const inkRoad = roads[key] ?? roads.beginning;
    let road = line(inkRoad, lit, 17, 0.15) + line(inkRoad, lit, 5) + line(inkRoad, '#fff4d5', 1.8);
    if (twin) road += `<g transform="translate(1518 0)scale(-1 1)">${line(inkRoad, lit, 5)}</g>`;
    if (key === 'rhythm')
        road += loop(3, (i) => line(inkRoad, lit, 1.3, 0.7, `transform="translate(0 ${(i + 1) * 9})"`));
    if (stride || multi)
        road = loop(multi ? 4 : 2, (i) => {
            let d = multi
                ? [
                      'M300 468C595 302 643 476 1014 235',
                      'M419 475C708 465 654 208 1010 332',
                      'M434 490C574 239 819 483 1029 171',
                      'M608 491C820 323 621 289 1014 391',
                  ][i]
                : [path1, 'M721 483C989 409 869 403 776 372S612 359 671 308'][i];
            return line(d, threads[i], 17, 0.13) + line(d, threads[i], 5);
        });
    const birds = loop(3, (i) =>
        line(`M${555 + 27 * i} ${105 - 16 * i + (i === 2 ? 38 : 0)}q9 0 11 6 3-9 13-9`, lit, 2.4),
    );
    const veil = `<rect width="1000" height="460" fill="${url('fade')}"/>`;
    const image = `<defs>${grad('sky', mid, sky, true)}${grad('bay', sky, mid, true)}<linearGradient id="${id}fade"><stop stop-color="${ink}" stop-opacity=".96"/><stop offset=".35" stop-color="${ink}" stop-opacity=".8"/><stop offset=".71" stop-color="${ink}" stop-opacity="0"/></linearGradient></defs>
 <rect width="1000" height="460" fill="${url('sky')}"/>${skyArt}${peaks}${high}${water}${foothills}${ground}${rails}${road}${birds}${veil}`;
    if (mode === 'inside') return image;
    return `<svg class="scenery editionPrint" aria-hidden="true" viewBox="0 0 1000 460" preserveAspectRatio="xMidYMid slice">${image}</svg>`;
}
export function posterSVG(m, details) {
    const [a, b] = m.title.split('|'),
        [ink, , , lit] = m.ed.palette;
    const escape = (t) => String(t).replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
    const label = (x, y, size, t, c = '#fff', weight = 700) =>
        `<text x="${x}" y="${y}" fill="${c}" font-weight="${weight}" font-size="${Math.min(size, 1400 / String(t).length)}">${escape(t)}</text>`;
    const stats = [
        [m.all.count, 'ACTIVITIES'],
        [dist(m.all.metres), 'DISTANCE'],
        [dur(m.all.seconds), 'MOVING TIME'],
    ];
    return `<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="1120" viewBox="0 0 1000 700" font-family="Arial,sans-serif"><rect width="1000" height="700" fill="${ink}"/><svg y="0" width="1000" height="460" overflow="hidden">${printArt(m, 'p', 1, 'inside')}</svg>
 ${label(55, 81, 24, 'T R A I L     /     ' + m.year + (m.year === m.currentYear ? '   SO FAR' : ''), lit)}
 ${label(51, 197, 72, a)}${label(51, 272, 72, b, lit)}
 ${label(55, 507, 32, details ? souvenir(m) : 'Trail   /   ' + m.year + (m.year === m.currentYear ? ' so far' : ''))}
 ${details ? lineStats() : label(55, 610, 22, 'A C T I V I T Y    E X P L O R E R', lit)}
 </svg>`;
    function lineStats() {
        return (
            `<path d="M55 540H945" stroke="white" opacity=".34"/>` +
            stats.map(([v, k], i) => label(55 + 300 * i, 593, 18, k, lit) + label(55 + 300 * i, 646, 40, v)).join('')
        );
    }
}
export async function posterPNG(m, details) {
    const url = URL.createObjectURL(new Blob([posterSVG(m, details)], { type: 'image/svg+xml;charset=utf-8' }));
    try {
        const im = new Image();
        im.src = url;
        await im.decode();
        const canvas = document.createElement('canvas');
        canvas.width = 1600;
        canvas.height = 1120;
        canvas.getContext('2d').drawImage(im, 0, 0);
        return canvas.toDataURL('image/png');
    } finally {
        URL.revokeObjectURL(url);
    }
}
