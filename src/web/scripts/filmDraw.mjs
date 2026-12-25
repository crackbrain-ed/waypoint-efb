// Writes the film as three drawings, for a wide window, one between and a phone, from what scripts/filmRead.mjs read in the program's pages.
//
// What the player in docs/index.html reads:
//   data-on="2-4"          this stands from page 2 to page 4; what stands on the last page is what is seen without playing
//   data-cut="i", "o"      it comes, or goes, in one moment: the ring of a stop that stays, a line that goes on
//   data-p="2:10,20 3:..." where it stands on each of them, when it moves
//   data-grow="0.4"        the flown line: how much of it was flown on the page before
//   data-fly               the aircraft: it goes along the flown line of its page to its place
//   data-type="0,3"        a word given by hand: the place's number and the word's, with its large place in data-big
//   data-w="0.6"           how far down the page it stands: from one page to the next the change runs down it
//   data-late              it comes when the stops have moved
//   data-clock             the clock by hand, with its first and last time; it goes along the line of the time (data-spent, data-stop), over what is typed
import { createContext, runInContext } from 'node:vm';

/**
 * What wayPoint hands over to each place: flight, from, to, aircraft. Read in the code:
 * vAMSYS: Core/Booking/AirlineLists.cs (RowKey: the flight's row by callsign and airports), Plugins/Vamsys/booking.js ("search": the registration).
 * SimBrief: Plugins/SimBrief/Planning.cs (orig, dest, type, callsign). VATSIM: Core/Network/FilingText.cs. vPilot: Plugins/VPilot/VPilotProtocol.cs (Connect).
 */
const PLACES = [['vAMSYS', 1, 1, 1, 'XX-AAA'], ['SimBrief', 1, 1, 1, 1], ['VATSIM', 1, 1, 1, 1], ['vPilot', 1, 0, 0, 1]];
const DETAILS = [['Flight', 'XAMPLE1'], ['From', 'XEXA'], ['To', 'XEXB'], ['Aircraft', 'XTWN']];
const BY_HAND = 'By hand', ONE_PRESS = 'One press on Dispatch';
/** The program's picture begins this far down: above it stand the table and its two headings. */
const TOP = { wide: 130, mid: 130, phone: 138 };
/** What of the drawing is as wide as the page's column: a phone's page has a margin of its own, which lies outside of it. */
const ASIDE = { wide: 0, mid: 0, phone: 18 };
/** Where the table stands: its columns, the time at its head and how far the line of the time goes. */
const TABLE = {
  wide: { across: [212, 388, 564, 740], line: [194, 900], start: [128, 18], small: [18, 12, 37, 54, 16], size: 14, by: 22, name: 15, big: [62, 34, 116, 162, 186, 224, 290, 74], large: 30, clock: 48 },
  mid: { across: [146, 284, 422, 560], line: [138, 608], start: [82, 18], small: [18, 12, 37, 54, 16], size: 14, by: 20, name: 15, big: [62, 32, 120, 166, 190, 228, 300, 88], large: 24, clock: 46 },
  phone: { across: [18, 96, 174, 252], line: [18, 338], start: [88, 16], small: [16, 30, 48, 65, 15], size: 13, by: 16, name: 13, big: [40, 22, 104, 140, 160, 192, 244, 88], large: 14, clock: 36 },
};

/** The minutes by hand: the owner's own figure for an example flight, ending where the program's clock stands. */
const MINUTES = 10;
/** The pages on which Dispatch is at work: there the line can go on, every other page is a page of its own. */
const GOES_ON = (page) => page > 1 && page < 6;
const TEXT = '#f1f4f8', MUTED = '#a3acb8', EDGE = '#7b8693';

const n = (v) => String(Math.round(v * 10) / 10);
const safe = (s) => s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('"', '&quot;');

/** The signs of the program, by name. */
function signsOf(source) {
  let html = '';
  const document = { body: { insertAdjacentHTML: (_, all) => { html = all; } }, querySelector: () => null };
  runInContext(source, createContext({ window: {}, document }));
  return new Map([...html.matchAll(/<symbol id="([^"]+)" viewBox="([^"]+)"[^>]*>([\s\S]*?)<\/symbol>/g)].map((m) => [m[1], { box: m[2], inner: m[3] }]));
}

/** Fewer points on the line, none of them more than a tenth of a pixel away from the program's. */
function thin(points) {
  if (points.length < 3) return points;
  const [a, b] = [points[0], points.at(-1)], long = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
  let far = 0, at = 0;
  points.forEach(([x, y], i) => { const d = Math.abs((b[0] - a[0]) * (a[1] - y) - (a[0] - x) * (b[1] - a[1])) / long; if (d > far) { far = d; at = i; } });
  return far < 0.1 ? [a, b] : [...thin(points.slice(0, at + 1)).slice(0, -1), ...thin(points.slice(at))];
}
const pointsOf = ({ d, dx, dy }) => [...d.matchAll(/([\d.-]+) ([\d.-]+)/g)].map((m) => [+m[1] + dx, +m[2] + dy]);

/** A figure is one thing, however many pieces the program draws it in: each piece belongs to all of it. */
function figures(parts) {
  const all = new Map(), rows = parts.filter((p) => p.kind === 'text').sort((a, b) => a.y - b.y || a.x - b.x);
  const groups = [];
  for (const p of rows) { const g = groups.find((o) => { const e = o.at(-1); return e.size === p.size && Math.abs(e.y - p.y) < 1 && p.x - e.x - e.w > -2 && p.x - e.x - e.w < p.size * 0.35; }); if (g) g.push(p); else groups.push([p]); }
  for (const g of groups) if (g.length > 1) for (const p of g) all.set(p, `${g.map((o) => o.text).join('')}@${Math.round(p.x - g[0].x)}`);
  return all;
}

export function drawFilm(pages, icons, cuts) {
  const sprite = signsOf(icons), used = new Set(), long = new Map();
  const shapeOf = (d) => { if (d.length < 400) return null; if (!long.has(d)) long.set(d, `film-d${long.size}`); return long.get(d); };
  const drawings = Object.entries(pages).map(([cut, moments]) => drawCut(cut, Object.values(moments), cuts[cut], used, shapeOf));
  const symbols = [...used].map((name) => { const s = sprite.get(name); if (!s) throw new Error(`no sign ${name}`); return `<symbol id="film-${name}" viewBox="${s.box}">${s.inner}</symbol>`; });
  return `
<svg width="0" height="0" style="position:absolute" aria-hidden="true" focusable="false"><defs>
<linearGradient id="film-sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#101c28"/><stop offset=".28" stop-color="#13202d"/><stop offset=".62" stop-color="#192a3b"/><stop offset="1" stop-color="#1f3345"/></linearGradient>
<linearGradient id="film-fade"><stop offset="0" stop-color="#fff" stop-opacity="0"/><stop offset=".05" stop-color="#fff"/><stop offset=".95" stop-color="#fff"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
${symbols.join('\n')}
${[...long].map(([d, id]) => `<path id="${id}" d="${d}"/>`).join('\n')}
</defs></svg>
${drawings.join('\n')}
`;
}

/** How this part looks, without its place: two parts that look the same are the same part, on another page. */
function look(p, used, shapeOf) {
  const at = (more) => `${more}${p.opacity < 1 && p.opacity > 0 ? ` opacity="${p.opacity}"` : ''}`;
  const turn = (more = '') => (p.turn || (p.scale && Math.abs(p.scale - 1) > 0.001) ? ` transform="${p.turn ? `rotate(${p.turn})` : ''}${p.scale && Math.abs(p.scale - 1) > 0.001 ? `scale(${Math.round(p.scale * 1000) / 1000})` : ''}${more}"` : '');
  const paint = () => ` fill="${p.fill ?? 'none'}"${p.stroke ? ` stroke="${p.stroke}" stroke-width="${n(p.width)}"${p.cap ? ' stroke-linecap="round"' : ''}${p.dash ? ` stroke-dasharray="${p.dash}"` : ''}` : ''}`;
  if (p.kind === 'text') return at(`<text font-size="${p.size}"${p.bold ? ' font-weight="700"' : ''} fill="${p.color}"`) + `>${safe(p.text)}</text>`;
  if (p.kind === 'sign') { used.add(p.name); return at(`<use href="#film-${p.name}" width="${p.size}" height="${p.size}" fill="${p.filled ? p.color : 'none'}" stroke="${p.filled ? 'none' : p.color}" stroke-width="${n(p.width)}" stroke-linecap="round" stroke-linejoin="round"`) + '/>'; }
  if (p.kind === 'circle') return at(`<circle r="${p.r}"${p.per ? ` pathLength="${p.per}"` : ''}${paint()}${turn()}`) + '/>';
  if (p.kind === 'mark') return `<use href="#wp-mark" width="${p.size}" height="${p.size}"/>`;
  if (p.kind === 'tick') return `<path d="M-3.4 .3L-1 2.8L3.6 -2.6" fill="none" stroke="${p.color}" stroke-width="2"/>`;
  if (p.kind === 'box') {
    const half = p.line / 2, w = p.w - p.line, h = p.h - p.line;
    const rect = at(`<rect x="${n(half)}" y="${n(half)}" width="${n(w)}" height="${n(h)}"${p.r ? ` rx="${n(Math.max(0, p.r - half))}"` : ''} fill="${p.fill ?? 'none'}"${p.edge ? ` stroke="${p.edge}" stroke-width="${n(p.line)}"` : ''}`) + '/>';
    // A ring at work: its upper quarter has the accent.
    if (p.arc) { const r = w / 2, c = p.w / 2, q = r * Math.SQRT1_2; return `<g>${rect}<path d="M${n(c - q)} ${n(c - q)}A${n(r)} ${n(r)} 0 0 1 ${n(c + q)} ${n(c - q)}" fill="none" stroke="${p.arc}" stroke-width="${n(p.line)}"/></g>`; }
    return rect;
  }
  const id = shapeOf(p.d);
  return at(id ? `<use href="#${id}"${paint()}${turn()}` : `<path d="${p.d}"${paint()}${turn()}`) + '/>';
}

function drawCut(cut, moments, { size: [width], low }, used, shapeOf) {
  const ready = moments[0].parts, last = moments.length - 1, wide = cut !== 'phone', rail = cut === 'wide' ? 88 : 0, { across, line: [from, to], start: [startX, startY], small, size, by, name: namePx, big: tall, large, clock: clockPx } = TABLE[cut], top = TOP[cut], height = top + low;
  /** The line goes on from one page to the next, as high as before: only then its stops move. */
  const flownOf = (page) => moments[page]?.lines.find((o) => o.kind === 'flown'), heightOf = (page) => { const l = moments[page]?.lines[0]; return l && pointsOf(l)[0][1]; };
  const goesOn = (page) => GOES_ON(page) && Math.abs(heightOf(page) - heightOf(page - 1)) < 1;
  /** Each thing that moves, with what it consists of: { id, at: {page: [x, y]}, parts: [{ look, x, y, from, to }] }. */
  const things = [];
  moments.forEach(({ parts }, page) => {
    const count = new Map(), go = parts.find((p) => p.press && p.kind === 'box'), whole = figures(parts);
    for (const p of parts) {
      const of = go && p.press ? { id: 'go', x: go.x + go.w / 2, y: go.y + go.h / 2 } : p.kind === 'aircraft' && page === last ? { ...p.of, id: 'flying' } : p.of, drawn = look(p, used, shapeOf);
      // The ring at work belongs to its sentence, and changes with it.
      const ring = !of && (p.arc || (p.kind === 'circle' && p.r > 10));
      const dx = of ? n(p.x - of.x) : 0, dy = of ? n(p.y - of.y) : 0, key = `${drawn}|${Math.round(dx)},${Math.round(dy)}|${whole.get(p) ?? ''}${ring ? `ring of ${page}` : ''}`, nth = count.get(`${of?.id}${key}`) ?? 0;
      count.set(`${of?.id}${key}`, nth + 1);
      const id = of ? of.id : key, x = of ? of.x : p.x, y = of ? of.y : p.y, there = (t) => Math.hypot(t.at[page - 1][0] - x, t.at[page - 1][1] - y) < 0.6;
      let thing = things.find((t) => t.id === id && (of ? t.at[page] || (t.at[page - 1] && (goesOn(page) || there(t))) : !t.at[page] && t.at[page - 1] && there(t)));
      if (!thing) things.push(thing = { id, own: !of, at: {}, parts: [] });
      thing.at[page] = [x, y];
      const same = thing.parts.find((o) => o.key === `${key}#${nth}` && o.to === page - 1);
      // The ring and the sign of a stop: they change in one moment where the stop stays.
      if (same) same.to = page; else thing.parts.push({ key: `${key}#${nth}`, drawn, dx, dy, from: page, to: page, w: (ring ? p.y + (p.h ?? 0) * 0.65 : p.y) / low, late: !!of && page > 0 && goesOn(page), mark: !!of && p.kind !== 'text' && Math.abs(dx) < 27 && Math.abs(dy) < 27 });
    }
  });
  // The ring the program draws around what is about to be pressed.
  const go = things.find((t) => t.id === 'go'), button = ready.find((p) => p.press && p.kind === 'box');
  go.ring = `<rect data-ring x="${n(-button.w / 2 - 3)}" y="${n(-button.h / 2 - 3)}" width="${n(button.w + 6)}" height="${n(button.h + 6)}" rx="4" fill="none" stroke="${button.fill}" stroke-width="2" visibility="hidden"/>`;
  const on = (from, to, w, cut = '', late = false) => ` data-on="${from}-${to}" data-w="${Math.max(0, Math.min(1, Math.round(w * 100) / 100))}"${cut && ` data-cut="${cut}"`}${late ? ' data-late' : ''}${to === last ? '' : ' visibility="hidden"'}`;
  const place = (t) => {
    const all = Object.entries(t.at), still = all.every(([, [x, y]]) => n(x) === n(all[0][1][0]) && n(y) === n(all[0][1][1])), [x, y] = all.at(-1)[1];
    return ` transform="translate(${n(x)} ${n(y)})"${still ? '' : ` data-p="${all.map(([page, [px, py]]) => `${page}:${n(px)},${n(py)}`).join(' ')}"`}`;
  };
  const drawnThings = things.map((t) => `<g${place(t)}${t.id === 'go' ? ' data-go' : ''}${t.id === 'flying' ? ' data-fly' : ''}${t.own ? on(t.parts[0].from, t.parts[0].to, t.parts[0].w) : ''}>${t.parts.map((p) => {
    const inner = +p.dx || +p.dy ? `<g transform="translate(${p.dx} ${p.dy})">${p.drawn}</g>` : p.drawn;
    return t.own ? inner : `<g${on(p.from, p.to, p.mark ? t.at[p.from][1] / low : p.w, p.mark ? `${t.at[p.from - 1] ? 'i' : ''}${t.at[p.to + 1] ? 'o' : ''}` : '', p.late)}>${inner}</g>`;
  }).join('')}${t.ring ?? ''}</g>`);

  /** The last page begins where the aircraft, as long as it is, stands clear of its last stop and that stop's words. */
  const taken = (points, page) => { const at = Math.max(...moments[page].nodes.filter((o) => o.state === 'done').map((o) => o.x)); return Math.round((at + (wide ? 84 : 58) - points[0][0]) / (points.at(-1)[0] - points[0][0]) * 1000) / 1000; };
  const lines = moments.flatMap(({ lines: all }, page) => [...all].sort((a, b) => (a.kind === 'flown') - (b.kind === 'flown')).map((l) => {
    // On the last page the way ahead is there before the aircraft has gone it.
    const whole = page === last && l.kind !== 'flown' && l === all.find((o) => o.kind !== 'flown') ? [...pointsOf(all.find((o) => o.kind === 'flown')).slice(0, -1), ...pointsOf(l)] : pointsOf(l);
    const points = thin(whole), flown = l.kind === 'flown';
    let grow = '';
    if (flown && page && (goesOn(page) || page === last)) {
      const before = goesOn(page) ? flownOf(page - 1) : null, end = before ? pointsOf(before).at(-1)[0] : points[0][0], long = points.at(-1)[0] - points[0][0];
      grow = ` data-grow="${page === last ? taken(points, page) : Math.max(0, Math.min(1, Math.round((end - points[0][0]) / long * 1000) / 1000))}" pathLength="1"`;
    }
    return `<path d="M${points.map(([x, y]) => `${n(x)} ${n(y)}`).join('L')}" fill="none" stroke="${l.stroke}" stroke-width="${n(l.width)}" stroke-linecap="round"${l.dash ? ` stroke-dasharray="${l.dash}"` : ''}${l.opacity < 1 ? ` opacity="${l.opacity}"` : ''}${grow}/>`.replace(/^/, `<g${on(page, page, points[0][1] / low, `${goesOn(page) ? 'i' : ''}${goesOn(page + 1) ? 'o' : ''}`)}>`) + '</g>';
  }));

  // The table given by hand: a column for each place. Large while it is typed, then above the program.
  const clock = ready.filter((p) => /^\d\d:\d\dZ$/.test(p.text)).sort((a, b) => b.x - a.x)[0], end = clock.x + clock.w, [hour, minute] = clock.text.split(':').map((v) => parseInt(v, 10));
  const start = new Date(Date.UTC(2000, 0, 1, hour, minute - MINUTES)).toISOString().slice(11, 16) + 'Z';
  const left = ASIDE[cut], right = width - left, ofClock = clock.w / clock.size;
  const written = (words, at, first, color, more, px, bigPx) => `<text font-size="${px}" fill="${color}" transform="translate(${n(at[0])} ${n(at[1])})" data-big="${n(first[0])},${n(first[1])},${Math.round(bigPx / px * 1000) / 1000}"${more}>${words}</text>`;
  const table = [
    ...PLACES.map(([name], p) => written(name, [across[p], small[2]], [across[p], tall[5]], TEXT, '', namePx, wide ? 20 : 14)),
    // On a phone the details have their names over them, and only while they are typed.
    ...DETAILS.map(([name], d) => (wide ? written(name, [0, small[3] + d * small[4]], [0, tall[6] + d * tall[7]], MUTED, '', size, 20) : `<text data-label x="${left}" y="${tall[6] + d * tall[7] - 22}" font-size="13" fill="${MUTED}" visibility="hidden">${name}</text>`)),
    ...PLACES.flatMap(([, ...asks], p) => asks.flatMap((yes, d) => (yes ? [written([...(yes === 1 ? DETAILS[d][1] : yes)].map((c) => `<tspan>${c}</tspan>`).join(''), [across[p], small[3] + d * small[4]], [across[p], tall[6] + d * tall[7]], MUTED, ` data-type="${p},${d}"`, size, large)] : []))),
  ];
  // The line of the time by hand, as the program draws its own: a stop for each place. The clock goes along it, and ends where the program's clock stands.
  const stops = across.map((x) => x + 8), clockSize = wide ? 17 : 14;
  const time = [
    written(start, [startX, startY], wide ? [startX, tall[4] + 6] : [startX + 28, tall[0]], MUTED, '', wide ? 15 : 13, wide ? 15 : 13),
    `<g transform="translate(0 ${small[1]})" data-big="0,${tall[4]},1"><path d="M${from} 0H${to}" fill="none" stroke="${EDGE}" stroke-width="2" stroke-linecap="round" stroke-dasharray="0 6"/><path data-spent="${stops.map((x) => Math.round((x - from) / (to - from) * 1000) / 1000).join(' ')} 1" pathLength="1" d="M${from} 0H${to}" fill="none" stroke="${MUTED}" stroke-width="3" stroke-linecap="round"/>${stops.map((x, p) => `<g transform="translate(${n(x)} 0)"><circle r="7" fill="#101c28" stroke="${EDGE}" stroke-width="2"/><g data-stop="${p}"><circle r="8" fill="${MUTED}"/><path d="M-3.4 .3L-1 2.8L3.6 -2.6" fill="none" stroke="#101c28" stroke-width="2"/></g></g>`).join('')}</g>`,
    `<g data-clock="${start} ${clock.text}" data-way="${across[0]},${n(right - ofClock * clockPx)},${tall[3]},${Math.round(clockPx / clockSize * 1000) / 1000}" transform="translate(${n(end - ofClock * clockSize)} ${small[0]})"><text font-size="${clockSize}" font-weight="700" fill="${TEXT}">${clock.text}</text></g>`,
    `<text data-fast data-way="${across[0]},${n(right - ofClock * clockPx)},${tall[2]},1" transform="translate(${across[0]} ${tall[2]})" font-size="${wide ? 20 : 16}" fill="${TEXT}" visibility="hidden">Fast forward</text>`,
  ];
  return `<svg class="film__cut film__cut--${cut}" data-goes="${moments.map((_, page) => page).filter(goesOn).join(' ')}" viewBox="${left} 0 ${width - 2 * left} ${height}" preserveAspectRatio="xMinYMin meet" aria-hidden="true" focusable="false">
<linearGradient id="film-${cut}-sky" href="#film-sky" gradientUnits="userSpaceOnUse" x1="0" y1="${top}" x2="0" y2="${height}"/>
<g data-hand>${written(BY_HAND, [left, small[0]], [left, tall[0]], TEXT, ' font-weight="700"', by, tall[1])}
${[...time, ...table].join('\n')}</g>
<text data-press x="${left}" y="${top - (wide ? 9 : 11)}" font-size="${wide ? 20 : 16}" font-weight="700" fill="${TEXT}">${ONE_PRESS}</text>
<rect data-ground x="-200" y="${top}" width="4000" height="${low + 400}" fill="url(#film-${cut}-sky)"/>
<svg data-app y="${top}" width="${width}" height="${low}" viewBox="0 0 ${width} ${low}">
<mask id="film-${cut}-end" maskUnits="userSpaceOnUse" x="0" y="0" width="${width}" height="${low}"><rect x="${rail}" width="${width - rail}" height="${low}" fill="url(#film-fade)"/></mask>
<g mask="url(#film-${cut}-end)">
${lines.join('\n')}
</g>
${drawnThings.join('\n')}
</svg>
</svg>`;
}
