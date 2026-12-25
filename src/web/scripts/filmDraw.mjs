// Writes the film as two drawings, one for a wide window and one for a phone, from what scripts/filmRead.mjs read in the program's pages.
//
// What the player in docs/index.html reads:
//   data-on="2-4"          this stands from page 2 to page 4; what stands on the last page is what is seen without playing
//   data-cut="i", "o"      it comes, or goes, in one moment: the ring of a stop that stays, a line that goes on
//   data-p="2:10,20 3:..." where it stands on each of them, when it moves
//   data-grow="0.4"        the flown line: how much of it was flown on the page before
//   data-fly               the aircraft: it goes along the flown line of its page to its place
//   data-type="0,3"        a word given by hand: the place's number and the word's, with its large place in data-big
//   data-clock             the clock by hand, with its first and last time; data-line, data-spent and data-stop are the line of that time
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
const TOP = { wide: 194, phone: 172 };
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
  const ready = moments[0].parts, last = moments.length - 1, wide = cut === 'wide', top = TOP[cut], height = top + low;
  /** The line goes on from one page to the next, as high as before: only then its stops move. */
  const flownOf = (page) => moments[page]?.lines.find((o) => o.kind === 'flown'), heightOf = (page) => { const l = moments[page]?.lines[0]; return l && pointsOf(l)[0][1]; };
  const goesOn = (page) => GOES_ON(page) && Math.abs(heightOf(page) - heightOf(page - 1)) < 1;
  /** Each thing that moves, with what it consists of: { id, at: {page: [x, y]}, parts: [{ look, x, y, from, to }] }. */
  const things = [];
  moments.forEach(({ parts }, page) => {
    const count = new Map(), go = parts.find((p) => p.press && p.kind === 'box'), whole = figures(parts);
    for (const p of parts) {
      const of = go && p.press ? { id: 'go', x: go.x + go.w / 2, y: go.y + go.h / 2 } : p.kind === 'aircraft' && page === last ? { ...p.of, id: 'flying' } : p.of, drawn = look(p, used, shapeOf);
      const dx = of ? n(p.x - of.x) : 0, dy = of ? n(p.y - of.y) : 0, key = `${drawn}|${Math.round(dx)},${Math.round(dy)}|${whole.get(p) ?? ''}`, nth = count.get(`${of?.id}${key}`) ?? 0;
      count.set(`${of?.id}${key}`, nth + 1);
      const id = of ? of.id : key, x = of ? of.x : p.x, y = of ? of.y : p.y, there = (t) => Math.hypot(t.at[page - 1][0] - x, t.at[page - 1][1] - y) < 0.6;
      let thing = things.find((t) => t.id === id && (of ? t.at[page] || (t.at[page - 1] && (goesOn(page) || there(t))) : !t.at[page] && t.at[page - 1] && there(t)));
      if (!thing) things.push(thing = { id, own: !of, at: {}, parts: [] });
      thing.at[page] = [x, y];
      const same = thing.parts.find((o) => o.key === `${key}#${nth}` && o.to === page - 1);
      // The ring and the sign of a stop: they change in one moment where the stop stays.
      if (same) same.to = page; else thing.parts.push({ key: `${key}#${nth}`, drawn, dx, dy, from: page, to: page, mark: !!of && p.kind !== 'text' && Math.abs(dx) < 27 && Math.abs(dy) < 27 });
    }
  });
  // The ring the program draws around what is about to be pressed.
  const go = things.find((t) => t.id === 'go'), button = ready.find((p) => p.press && p.kind === 'box');
  go.ring = `<rect data-ring x="${n(-button.w / 2 - 3)}" y="${n(-button.h / 2 - 3)}" width="${n(button.w + 6)}" height="${n(button.h + 6)}" rx="4" fill="none" stroke="${button.fill}" stroke-width="2" visibility="hidden"/>`;
  const on = (from, to, cut = '') => ` data-on="${from}-${to}"${cut && ` data-cut="${cut}"`}${to === last ? '' : ' visibility="hidden"'}`;
  const place = (t) => {
    const all = Object.entries(t.at), still = all.every(([, [x, y]]) => n(x) === n(all[0][1][0]) && n(y) === n(all[0][1][1])), [x, y] = all.at(-1)[1];
    return ` transform="translate(${n(x)} ${n(y)})"${still ? '' : ` data-p="${all.map(([page, [px, py]]) => `${page}:${n(px)},${n(py)}`).join(' ')}"`}`;
  };
  const drawnThings = things.map((t) => `<g${place(t)}${t.id === 'go' ? ' data-go' : ''}${t.id === 'flying' ? ' data-fly' : ''}${t.own ? on(t.parts[0].from, t.parts[0].to) : ''}>${t.parts.map((p) => {
    const inner = +p.dx || +p.dy ? `<g transform="translate(${p.dx} ${p.dy})">${p.drawn}</g>` : p.drawn;
    return t.own ? inner : `<g${on(p.from, p.to, p.mark ? `${t.at[p.from - 1] ? 'i' : ''}${t.at[p.to + 1] ? 'o' : ''}` : '')}>${inner}</g>`;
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
    return `<path d="M${points.map(([x, y]) => `${n(x)} ${n(y)}`).join('L')}" fill="none" stroke="${l.stroke}" stroke-width="${n(l.width)}" stroke-linecap="round"${l.dash ? ` stroke-dasharray="${l.dash}"` : ''}${l.opacity < 1 ? ` opacity="${l.opacity}"` : ''}${grow}/>`.replace(/^/, `<g${on(page, page, `${goesOn(page) ? 'i' : ''}${goesOn(page + 1) ? 'o' : ''}`)}>`) + '</g>';
  }));

  // The table given by hand: a column for each place in a wide window, a row on a phone. Large while it is typed, then above the program.
  const clock = ready.filter((p) => /^\d\d:\d\dZ$/.test(p.text)).sort((a, b) => b.x - a.x)[0], end = clock.x + clock.w, [hour, minute] = clock.text.split(':').map((v) => parseInt(v, 10));
  const start = new Date(Date.UTC(2000, 0, 1, hour, minute - MINUTES)).toISOString().slice(11, 16) + 'Z';
  const left = wide ? 0 : 18, size = wide ? 17 : 15, large = wide ? 28 : 15, row = [wide ? 24 : 20, wide ? 196 : 176];
  const across = wide ? [212, 388, 564, 740] : [92, 172, 222, 274];
  const spot = wide ? (p, d) => [across[p], d < 0 ? 52 : 75 + d * 21] : (p, d) => [d < 0 ? left : across[d], p < 0 ? 44 : 65 + p * 21];
  const big = wide ? (p, d) => [across[p], d < 0 ? 250 : 332 + d * 82] : (p, d) => [d < 0 ? left : across[d], p < 0 ? 232 : 290 + p * 74];
  const written = (words, small, first, color, more = '', px = size, bigPx = large) => `<text font-size="${px}" fill="${color}" transform="translate(${n(small[0])} ${n(small[1])})" data-big="${n(first[0])},${n(first[1])},${Math.round(bigPx / px * 1000) / 1000}"${more}>${words}</text>`;
  const table = [
    ...PLACES.map(([name], p) => written(name, spot(p, -1), big(p, -1), TEXT, '', wide ? size : 14, wide ? 20 : 14)),
    ...DETAILS.map(([name], d) => written(name, wide ? [0, spot(0, d)[1]] : spot(-1, d), wide ? [0, big(0, d)[1]] : big(-1, d), MUTED, '', wide ? 16 : 13, wide ? 20 : 13)),
    ...PLACES.flatMap(([, ...asks], p) => asks.flatMap((yes, d) => (yes ? [written([...(yes === 1 ? DETAILS[d][1] : yes)].map((c) => `<tspan>${c}</tspan>`).join(''), spot(p, d), big(p, d), MUTED, ` data-type="${p},${d}"`)] : []))),
  ];
  // The line of the time by hand, as the program draws its own: a stop for each place, and the clock at its end.
  const from = wide ? 194 : 146, to = wide ? 900 : 288, stops = PLACES.map((_, p) => (wide ? across[p] + 8 : from + 18 + p * (to - from - 36) / 3));
  const time = [
    written(start, [wide ? 128 : 92, row[0]], [wide ? 128 : 92, row[1]], MUTED, '', wide ? 17 : 14, wide ? 17 : 14),
    `<g transform="translate(0 ${row[0] - 6})" data-big="0,${row[1] - 6},1"><path d="M${from} 0H${to}" fill="none" stroke="${EDGE}" stroke-width="2" stroke-linecap="round" stroke-dasharray="0 6"/><path data-spent="${stops.map((x) => Math.round((x - from) / (to - from) * 1000) / 1000).join(' ')} 1" pathLength="1" d="M${from} 0H${to}" fill="none" stroke="${MUTED}" stroke-width="3" stroke-linecap="round"/>${stops.map((x, p) => `<g transform="translate(${n(x)} 0)"><circle r="7" fill="#101c28" stroke="${EDGE}" stroke-width="2"/><g data-stop="${p}"><circle r="8" fill="${MUTED}"/><path d="M-3.4 .3L-1 2.8L3.6 -2.6" fill="none" stroke="#101c28" stroke-width="2"/></g></g>`).join('')}</g>`,
    written(clock.text, [end, row[0]], [end, 136], TEXT, ` data-clock="${start} ${clock.text}" font-weight="700" text-anchor="end"`, wide ? 17 : 14, wide ? 36 : 20),
    `<text data-fast x="${n(end)}" y="${wide ? 90 : 104}" font-size="${wide ? 17 : 14}" fill="${MUTED}" text-anchor="end" visibility="hidden">Fast forward</text>`,
  ];
  return `<svg class="film__cut film__cut--${cut}" data-goes="${moments.map((_, page) => page).filter(goesOn).join(' ')}" viewBox="0 0 ${width} ${height}" aria-hidden="true" focusable="false">
<g data-hand>${written(BY_HAND, [left, row[0]], [left, 136], TEXT, ' font-weight="700"', wide ? 24 : 17, wide ? 36 : 20)}
${[...time, ...table].join('\n')}</g>
<text data-press x="${left}" y="${top - (wide ? 18 : 14)}" font-size="${wide ? 24 : 17}" font-weight="700" fill="${TEXT}">${ONE_PRESS}</text>
<svg data-app y="${top}" width="${width}" height="${low}" viewBox="0 0 ${width} ${low}">
<mask id="film-${cut}-end" maskUnits="userSpaceOnUse" x="0" y="0" width="${width}" height="${low}"><rect x="${wide ? 88 : 0}" width="${width - (wide ? 88 : 0)}" height="${low}" fill="url(#film-fade)"/></mask>
<rect width="${width}" height="${wide ? low + 8 : low}"${wide ? ' rx="8"' : ''} fill="url(#film-sky)"/>
<g mask="url(#film-${cut}-end)">
${lines.join('\n')}
</g>
${drawnThings.join('\n')}
</svg>
</svg>`;
}
