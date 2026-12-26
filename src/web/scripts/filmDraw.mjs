// Writes the program's pages of the film as three drawings, for a wide page, a tablet and a phone, from what scripts/filmRead.mjs read in them.
//
// What the player in docs/index.html reads:
//   data-on="2-4"          this stands from page 2 to page 4; what stands on the last page is what is seen without playing
//   data-cut="i", "o"      it comes, or goes, in one moment: the ring of a stop that stays, a line that goes on
//   data-p="2:10,20 3:..." where it stands on each of them, when it moves
//   data-grow="0.4"        the flown line: how much of it was flown on the page before
//   data-fly               the aircraft of the last page: it comes along the line to its place
//   data-line              part of the line of the first page: it is there only once the thread is pulled straight
//   data-go                the button Dispatch; data-turn: the ring of a step at work
//   on the drawing: data-stops, the stops of the first page as "sign:x"; data-rail, its line as "from,to,height"
import { createContext, runInContext } from 'node:vm';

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
  const all = new Map(), groups = [];
  for (const p of parts.filter((o) => o.kind === 'text').sort((a, b) => a.y - b.y || a.x - b.x)) {
    const g = groups.find((o) => { const e = o.at(-1); return e.size === p.size && Math.abs(e.y - p.y) < 1 && p.x - e.x - e.w > -2 && p.x - e.x - e.w < p.size * 0.35; });
    if (g) g.push(p); else groups.push([p]);
  }
  for (const g of groups) if (g.length > 1) for (const p of g) all.set(p, `${g.map((o) => o.text).join('')}@${Math.round(p.x - g[0].x)}`);
  return all;
}

export function drawFilm(pages, icons, cuts) {
  const sprite = signsOf(icons), used = new Set(), long = new Map();
  const shapeOf = (d) => { if (d.length < 400) return null; if (!long.has(d)) long.set(d, `film-d${long.size}`); return long.get(d); };
  const drawings = Object.entries(pages).map(([cut, moments]) => drawCut(cut, Object.values(moments), cuts[cut], used, shapeOf));
  const symbols = [...used].map((name) => { const s = sprite.get(name); if (!s) throw new Error(`no sign ${name}`); return `<symbol id="film-${name}" viewBox="${s.box}">${s.inner}</symbol>`; });
  return `
<svg width="0" height="0" class="film__defs" aria-hidden="true" focusable="false"><defs>
<linearGradient id="film-fade"><stop offset="0" stop-color="#fff" stop-opacity="0"/><stop offset=".05" stop-color="#fff"/><stop offset=".95" stop-color="#fff"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
<linearGradient id="film-city-left"><stop offset=".7" stop-color="#fff"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
<linearGradient id="film-city-right"><stop offset="0" stop-color="#fff" stop-opacity="0"/><stop offset=".3" stop-color="#fff"/></linearGradient>
${['left', 'right'].map((side) => `<mask id="film-at-${side}" maskUnits="userSpaceOnUse" x="0" y="0" width="400" height="120"><rect width="400" height="120" fill="url(#film-city-${side})"/></mask>`).join('\n')}
${symbols.join('\n')}
${[...long].map(([d, id]) => `<path id="${id}" d="${d}"/>`).join('\n')}
</defs></svg>
${drawings.join('\n')}
`;
}

/** How this part looks, without its place: two parts that look the same are the same part, on another page. */
function look(p, used, shapeOf) {
  const at = (more) => `${more}${p.opacity < 1 && p.opacity > 0 ? ` opacity="${p.opacity}"` : ''}`;
  const turn = () => (p.turn || (p.scale && Math.abs(p.scale - 1) > 0.001) ? ` transform="${p.turn ? `rotate(${p.turn})` : ''}${p.scale && Math.abs(p.scale - 1) > 0.001 ? `scale(${Math.round(p.scale * 1000) / 1000})` : ''}"` : '');
  const paint = () => ` fill="${p.fill ?? 'none'}"${p.stroke ? ` stroke="${p.stroke}" stroke-width="${n(p.width)}"${p.cap ? ' stroke-linecap="round"' : ''}${p.dash ? ` stroke-dasharray="${p.dash}"` : ''}` : ''}`;
  if (p.kind === 'text') return at(`<text font-size="${p.size}"${p.bold ? ' font-weight="700"' : ''} fill="${p.color}"`) + `>${safe(p.text)}</text>`;
  if (p.kind === 'sign') { used.add(p.name); return at(`<use href="#film-${p.name}" width="${p.size}" height="${p.size}" fill="${p.filled ? p.color : 'none'}" stroke="${p.filled ? 'none' : p.color}" stroke-width="${n(p.width)}" stroke-linecap="round" stroke-linejoin="round"`) + '/>'; }
  if (p.kind === 'circle') return at(`<circle r="${p.r}"${p.per ? ` pathLength="${p.per}"` : ''}${paint()}${turn()}`) + '/>';
  if (p.kind === 'mark') return `<use href="#wp-mark" width="${p.size}" height="${p.size}"/>`;
  if (p.kind === 'tick') return `<path d="M-3.4 .3L-1 2.8L3.6 -2.6" fill="none" stroke="${p.color}" stroke-width="2"/>`;
  // A city behind its airport, as pale as the program has it.
  if (p.kind === 'city') return `<g opacity="${p.opacity}" transform="scale(${Math.round(p.scale * 1000) / 1000})" mask="url(#film-at-${p.side})">${p.paths.map((o) => `<path d="${o.d}" ${o.line ? `fill="none" stroke="${o.color}" stroke-width="${o.line}" stroke-linecap="round"` : `fill="${o.color}"`}${o.o < 1 ? ` opacity="${o.o}"` : ''}/>`).join('')}</g>`;
  if (p.kind === 'box') {
    const half = p.line / 2, w = p.w - p.line, h = p.h - p.line;
    const rect = at(`<rect x="${n(half)}" y="${n(half)}" width="${n(w)}" height="${n(h)}"${p.r ? ` rx="${n(Math.max(0, p.r - half))}"` : ''} fill="${p.fill ?? 'none'}"${p.edge ? ` stroke="${p.edge}" stroke-width="${n(p.line)}"` : ''}`) + '/>';
    // A ring at work: its upper quarter has the accent.
    if (p.arc) { const r = w / 2, c = p.w / 2, q = r * Math.SQRT1_2; return `<g>${rect}<path data-turn="${n(c)}" d="M${n(c - q)} ${n(c - q)}A${n(r)} ${n(r)} 0 0 1 ${n(c + q)} ${n(c - q)}" fill="none" stroke="${p.arc}" stroke-width="${n(p.line)}"/></g>`; }
    return rect;
  }
  const id = shapeOf(p.d);
  return at(id ? `<use href="#${id}"${paint()}${turn()}` : `<path d="${p.d}"${paint()}${turn()}`) + '/>';
}


function drawCut(cut, moments, { from = 0, to, low }, used, shapeOf) {
  const ready = moments[0].parts, last = moments.length - 1, GOES_ON = (page) => page > 0 && page < last, rail = cut === 'phone' ? from : 88;
  // GOES_ON: the pages on which Dispatch is at work. There the line can go on, every other page is a page of its own.
  /** The line goes on from one page to the next: only then its stops move. */
  const flownOf = (page) => moments[page]?.lines.find((o) => o.kind === 'flown'), heightOf = (page) => { const l = moments[page]?.lines[0]; return l && pointsOf(l)[0][1]; };
  const goesOn = (page) => GOES_ON(page) && Math.abs(heightOf(page) - heightOf(page - 1)) < 1;
  /** Each thing that moves, with what it consists of: { id, at: {page: [x, y]}, parts: [{ look, x, y, from, to }] }. */
  const things = [];
  const level = pointsOf(moments[0].lines[0])[0][1];
  // The foot of a part; the short line between two steps of a list goes with the lower one.
  const foot = (p) => p.y + (p.kind === 'text' ? 4 : (p.h ?? 0) + (p.w === 2 ? 16 : 0));
  moments.forEach(({ parts: all }, page) => {
    // In a small window what stands lowest would be cut through by the edge: it is left out.
    const parts = ['small', 'phone'].includes(cut) ? all.filter((p) => (page < last ? foot(p) <= low - 6 : p.of || p.y < low - 40)) : all;
    const count = new Map(), go = parts.find((p) => p.press && p.kind === 'box'), whole = figures(parts);
    for (const p of parts) {
      const of = page === 0 && go && p.press ? { id: 'go', x: go.x + go.w / 2, y: go.y + go.h / 2 } : p.kind === 'aircraft' ? { ...p.of, id: page === last ? 'flying' : 'standing' } : p.of, drawn = look(p, used, shapeOf);
      const dx = of ? n(p.x - of.x) : 0, dy = of ? n(p.y - of.y) : 0, key = `${drawn}|${Math.round(dx)},${Math.round(dy)}|${whole.get(p) ?? ''}`, nth = count.get(`${of?.id}${key}`) ?? 0;
      count.set(`${of?.id}${key}`, nth + 1);
      const id = of ? of.id : key, x = of ? of.x : p.x, y = of ? of.y : p.y, there = (t) => Math.hypot(t.at[page - 1][0] - x, t.at[page - 1][1] - y) < 0.6;
      let thing = things.find((t) => t.id === id && (of ? t.at[page] || (t.at[page - 1] && (GOES_ON(page) || there(t))) : !t.at[page] && t.at[page - 1] && there(t)));
      if (!thing) things.push(thing = { id, own: !of, at: {}, parts: [], back: p.kind === 'city', onLine: page === 0 && Math.abs(p.y - level) < 10 && ['circle', 'box'].includes(p.kind) && !(p.w > 20) });
      thing.at[page] = [x, y];
      const same = thing.parts.find((o) => o.key === `${key}#${nth}` && o.to === page - 1);
      // The ring and the sign of a stop: they change in one moment where the stop stays.
      if (same) same.to = page; else thing.parts.push({ key: `${key}#${nth}`, drawn, dx, dy, from: page, to: page, mark: !!of && p.kind !== 'text' && Math.abs(dx) < 27 && Math.abs(dy) < 27 });
    }
  });
  // The ring the program draws around what is about to be pressed.
  const go = things.find((t) => t.id === 'go'), button = ready.find((p) => p.press && p.kind === 'box');
  go.ring = `<rect data-ring x="${n(-button.w / 2 - 4)}" y="${n(-button.h / 2 - 4)}" width="${n(button.w + 8)}" height="${n(button.h + 8)}" rx="8" fill="none" stroke="${button.fill}" stroke-width="2" visibility="hidden"/>`;
  const on = (from, to, cutAt = '') => ` data-on="${from}-${to}"${cutAt && ` data-cut="${cutAt}"`}${to === last ? '' : ' visibility="hidden"'}`;
  const place = (t) => {
    const all = Object.entries(t.at), still = all.every(([, [x, y]]) => n(x) === n(all[0][1][0]) && n(y) === n(all[0][1][1])), [x, y] = all.at(-1)[1];
    return ` transform="translate(${n(x)} ${n(y)})"${still ? '' : ` data-p="${all.map(([page, [px, py]]) => `${page}:${n(px)},${n(py)}`).join(' ')}"`}`;
  };
  const drawThing = (t) => `<g${place(t)}${t.id === 'go' ? ' data-go' : ''}${t.id === 'flying' ? ' data-fly' : ''}${t.onLine || (t.id.startsWith('stop ') && t.at[0]) ? ' data-line' : ''}${t.own ? on(t.parts[0].from, t.parts[0].to) : ''}>${t.parts.map((p) => {
    const inner = +p.dx || +p.dy ? `<g transform="translate(${p.dx} ${p.dy})">${p.drawn}</g>` : p.drawn;
    return t.own ? inner : `<g${on(p.from, p.to, p.mark ? `${t.at[p.from - 1] ? 'i' : ''}${t.at[p.to + 1] ? 'o' : ''}` : '')}>${inner}</g>`;
  }).join('')}${t.ring ?? ''}</g>`;

  const lines = moments.flatMap(({ lines: all }, page) => [...all].sort((a, b) => (a.kind === 'flown') - (b.kind === 'flown')).map((l) => {
    // On the last page the way ahead is there before the aircraft has gone it.
    const whole = page === last && l.kind !== 'flown' && l === all.find((o) => o.kind !== 'flown') ? [...pointsOf(all.find((o) => o.kind === 'flown')).slice(0, -1), ...pointsOf(l)] : pointsOf(l);
    const points = thin(whole), flown = l.kind === 'flown';
    let grow = '';
    if (flown && page && (goesOn(page) || page === last)) {
      const before = goesOn(page) && flownOf(page - 1), end = before ? pointsOf(before).at(-1)[0] : points[0][0], length = points.at(-1)[0] - points[0][0];
      grow = ` data-grow="${page === last ? 0 : Math.max(0, Math.min(1, Math.round((end - points[0][0]) / length * 1000) / 1000))}" pathLength="1"`;
    }
    return `<g${on(page, page, `${goesOn(page) ? 'i' : ''}${goesOn(page + 1) ? 'o' : ''}`)}${page ? '' : ' data-line'}><path d="M${points.map(([x, y]) => `${n(x)} ${n(y)}`).join('L')}" fill="none" stroke="${l.stroke}" stroke-width="${n(l.width)}" stroke-linecap="round"${l.dash ? ` stroke-dasharray="${l.dash}"` : ''}${l.opacity < 1 ? ` opacity="${l.opacity}"` : ''}${grow}/></g>`;
  }));
  const first = pointsOf(moments[0].lines[0]), stops = moments[0].nodes.map((o) => `${o.id}:${n(o.x - from)}`).join(' ');
  return `<svg class="film__cut film__cut--${cut}" data-goes="${moments.map((_, page) => page).filter(goesOn).join(' ')}" data-stops="${stops}" data-rail="${n(first[0][0] - from)},${n(first.at(-1)[0] - from)},${n(first[0][1])}" viewBox="${from} 0 ${to - from} ${low}" aria-hidden="true" focusable="false">
<clipPath id="film-${cut}-room"><rect x="${from - 16}" width="${to - from + 32}" height="${low}"/></clipPath>
<mask id="film-${cut}-end" maskUnits="userSpaceOnUse" x="${from}" y="0" width="${to - from}" height="${low}"><rect x="${rail}" width="${to - rail}" height="${low}" fill="url(#film-fade)"/></mask>
<g clip-path="url(#film-${cut}-room)">
${things.filter((t) => t.back).map(drawThing).join('\n')}
<g mask="url(#film-${cut}-end)">
${lines.join('\n')}
</g>
${things.filter((t) => !t.back).map(drawThing).join('\n')}
</g>
</svg>`;
}
