/**
 * In a page of the program: what it shows down to `low`, as plain parts. Each has its place, and `of` names what it moves with: a stop of the line
 * with its sign and words, or itself. What is only said to a screen reader is left out, and the drawings in the sky. `foot`: with the airports and
 * their cities. `clock`: with the times of day and the seconds a step has taken; the pages of Dispatch go without them, because the film says
 * nothing of how long wayPoint takes.
 */
export function readPage({ low, foot, clock }) {
  // What stands beside the clock takes its place, as it does in the program where it has none.
  if (!clock) for (const e of document.querySelectorAll('.wl-header__clock, .wl-page-around__count, .wl-nav-rail__count')) e.style.display = 'none';
  const NOT = [foot ? '.wl-route-arc' : '.wl-app-shell__foot, .wl-app-shell__pictures, .wl-app-shell__between', '.wl-sky-ground, .wl-said, .wl-line-activity, .wl-line-activity__room, .wl-wind-arrow--sky, .wl-digits__cell::before', clock ? '' : '.wl-header__clock, .wl-page-around__count, .wl-nav-rail__count'].filter(Boolean).join(', ');
  const parts = [], lines = [], round = (n) => Math.round(n * 10) / 10, shell = document.querySelector('.wl-app-shell');
  const hex = (css) => { const [r, g, b, a = 1] = css.match(/[\d.]+/g)?.map(Number) ?? [0, 0, 0, 0]; return css === 'none' || a === 0 ? null : { color: '#' + [r, g, b].map((v) => Math.round(v).toString(16).padStart(2, '0')).join(''), a: round(a) }; };
  const hexOf = (value) => { const probe = document.createElement('i'); probe.style.color = value; if (!probe.style.color || value.trim() === 'transparent') return null; shell.append(probe); const found = hex(getComputedStyle(probe).color)?.color ?? null; probe.remove(); return found; };
  const seen = (e) => { for (let o = 1; e; e = e.parentElement) { const c = getComputedStyle(e); o *= +c.opacity; if (c.visibility === 'hidden' && e === arguments[0]) return 0; if (!e.parentElement) return o; } };
  /** Whether what lies in this box is not cut away by something that holds it. */
  const cut = (e, b) => { for (let p = e; p && p !== shell; p = p.parentElement) { const c = getComputedStyle(p); if (c.overflowX === 'hidden' || c.overflowY === 'hidden') { const h = p.getBoundingClientRect(); const y = (b.top + b.bottom) / 2; if (y < h.top || y > h.bottom || b.left > h.right || b.right < h.left) return true; } } return false; };
  const pen = document.createElement('canvas').getContext('2d');
  /** The stop this belongs to: its sign is its name. */
  const nodes = [...document.querySelectorAll('.wl-line-node')].map((n) => { const m = (n.querySelector('.wl-line-node__mark') ?? n).getBoundingClientRect(); return { n, id: n.querySelector('use')?.getAttribute('href').slice(6) ?? n.textContent, x: m.left + m.width / 2, y: m.top + m.height / 2, state: n.dataset.state }; });
  const steps = document.querySelector('.wl-line__steps'), under = steps && nodes.filter((n) => ['working', 'at', 'turn'].includes(n.state)).sort((a, b) => Math.abs(a.x - steps.getBoundingClientRect().left) - Math.abs(b.x - steps.getBoundingClientRect().left))[0];
  const holder = (e) => { const n = nodes.find((o) => o.n.contains(e)) ?? (steps?.contains(e) ? under : null); return n && { id: `stop ${n.id}`, x: round(n.x), y: round(n.y) }; };
  const add = (e, kind, x, y, more) => { if (y < low) parts.push({ kind, x: round(x), y: round(y), of: holder(e), opacity: round(seen(e)), press: !!e.closest?.('[data-press="fly.dispatch"], .wl-button:not(.wl-button--quiet, .wl-button--link)'), ...more }); };
  const box = (e, c, b, more = {}) => {
    const fill = hex(c.backgroundColor), w = parseFloat(c.borderTopWidth), edge = w && c.borderTopStyle !== 'none' ? hex(c.borderLeftColor) : null, top = w ? hex(c.borderTopColor) : null;
    if ((!fill && !edge) || !b.width || !b.height || cut(e, b)) return;
    const r = c.borderTopLeftRadius.includes('%') ? b.width / 2 : parseFloat(c.borderTopLeftRadius);
    add(e, 'box', b.left, b.top, { w: round(b.width), h: round(b.height), r: Math.min(r, b.height / 2), fill: fill && fill.a > 0 ? fill.color : null, edge: edge?.color ?? null, line: edge ? w : 0, arc: edge && top && top.color !== edge.color ? top.color : null, ...more });
  };
  const signs = new Set();
  const shape = (e) => {
    if (e.closest('.wl-line-node__ring') && getComputedStyle(e).display === 'none') return;
    const c = getComputedStyle(e), m = e.getScreenCTM(), fill = hex(c.fill), stroke = hex(c.stroke);
    if (!m || c.display === 'none' || (!fill && !stroke)) return;
    const b = e.getBoundingClientRect();
    if ((!b.width && !b.height) || cut(e.parentElement, b)) return;
    const look = { fill: fill?.color ?? null, stroke: stroke?.color ?? null, width: stroke ? parseFloat(c.strokeWidth) : 0, dash: stroke && c.strokeDasharray !== 'none' ? c.strokeDasharray.replaceAll('px', '').replaceAll(',', '') : null, cap: c.strokeLinecap === 'round' && stroke ? 1 : 0 };
    if (e.tagName === 'circle') return void add(e, 'circle', m.a * e.cx.baseVal.value + m.c * e.cy.baseVal.value + m.e, m.b * e.cx.baseVal.value + m.d * e.cy.baseVal.value + m.f, { r: round(e.r.baseVal.value * Math.hypot(m.a, m.b)), turn: Math.round(Math.atan2(m.b, m.a) * 180 / Math.PI), per: e.pathLength?.baseVal || null, ...look, width: round(look.width * Math.hypot(m.a, m.b)) });
    if (e.matches('.wl-line__path')) return void lines.push({ kind: [...e.classList].find((n) => n.startsWith('wl-line__path--'))?.slice(15), d: e.getAttribute('d'), dx: m.e, dy: m.f, opacity: round(seen(e)), ...look });
    if (e.closest('.wl-aircraft')) return void add(e, 'aircraft', m.e, m.f, { d: e.getAttribute('d'), turn: round(Math.atan2(m.b, m.a) * 180 / Math.PI), scale: Math.hypot(m.a, m.b), ...look, of: { id: 'aircraft', x: round(m.e), y: round(m.f) } });
    const d = e.getAttribute('d'); if (d) add(e, 'path', m.e, m.f, { d, turn: Math.round(Math.atan2(m.b, m.a) * 180 / Math.PI), scale: Math.round(Math.hypot(m.a, m.b) * 1000) / 1000, ...look });
  };
  /** Where it is when it does not turn: a ring that turns takes more room. */
  const upright = (e) => { const b = e.getBoundingClientRect(), w = e.offsetWidth, h = e.offsetHeight; if (getComputedStyle(e).transform === 'none') return b; const left = b.left + (b.width - w) / 2, top = b.top + (b.height - h) / 2; return { left, top, width: w, height: h, right: left + w, bottom: top + h }; };
  const walk = (e) => {
    if (e.nodeType === 3) return words(e);
    if (e.nodeType !== 1 || e.matches(NOT)) return;
    const c = getComputedStyle(e); if (c.display === 'none') return;
    // A small step stands whole, or not at all.
    if (e.tagName === 'LI' && steps?.contains(e) && e.getBoundingClientRect().top + 18 > low) return;
    if (e.matches('.wl-nav-rail__mark')) { const b = e.getBoundingClientRect(); return void (b.width && add(e, 'mark', b.left, b.top, { size: b.width })); }
    if (e.matches('.wl-city-backdrop')) {
      const b = e.getBoundingClientRect(), id = e.querySelector('use')?.getAttribute('href').slice(1), drawing = id && document.getElementById(id);
      // Not its lights: they are none in this look.
      if (drawing && b.width) add(e, 'city', b.left, b.top, { id, scale: b.width / 400, side: e.dataset.side, paths: [...drawing.querySelectorAll('path')].flatMap((p) => { const layer = /--color-skyline-(\w+)/.exec(p.getAttribute('style'))?.[1], color = hexOf(c.getPropertyValue(`--color-skyline-${layer}`)); return color ? [{ d: p.getAttribute('d'), color, line: p.style.fill === 'none' ? parseFloat(p.style.strokeWidth) : 0, o: +p.style.opacity || 1 }] : []; }) });
      return;
    }
    if (e.matches('.wl-between__way')) for (const side of ['::before', '::after']) {
      const p = getComputedStyle(e, side), b = e.getBoundingClientRect(), w = parseFloat(p.width);
      if (p.display !== 'none' && w > 0) add(e, 'path', side === '::before' ? b.left : b.right - w, b.top + b.height / 2, { d: `M0 0H${w}`, turn: 0, scale: 1, fill: null, stroke: hex(p.borderTopColor).color, width: 2, dash: '0 4', cap: 1 });
    }
    if (e.tagName === 'use') {
      // A drawing inside another has the box of its lines, not of its place: the sign's own corner says where it stands.
      const svg = e.ownerSVGElement, b = svg.getBoundingClientRect(), m = e.getScreenCTM(), name = e.getAttribute('href').slice(1);
      if (!b.width || c.visibility === 'hidden' || cut(svg.parentElement, b)) return;
      signs.add(name); return void add(e, 'sign', m.e, m.f, { name, size: round(m.a * 24), color: hex(c.color).color, width: parseFloat(c.strokeWidth), filled: c.fill !== 'none' });
    }
    if (e instanceof SVGGeometryElement) return shape(e);
    if (!(e instanceof SVGElement) && c.visibility !== 'hidden') {
      box(e, c, upright(e));
      if (e.matches('.wl-nav-rail__place[aria-current="page"]')) { const b = e.getBoundingClientRect(), p = getComputedStyle(e, '::before'); box(e, p, { left: b.left + parseFloat(p.left), top: b.top + parseFloat(p.top), width: parseFloat(p.width), height: parseFloat(p.height), bottom: b.bottom, right: b.right }); }
      if (e.matches('.wl-steps-under__step')) { const b = e.getBoundingClientRect(), p = getComputedStyle(e, '::after'); if (p.content !== 'none' && p.content !== 'normal') box(e, p, { left: b.left + parseFloat(p.left), top: b.top + parseFloat(p.top), width: parseFloat(p.width), height: parseFloat(p.height), bottom: b.bottom, right: b.right }); }
      if (e.matches('.wl-steps-under__step[data-state="done"] .wl-steps-under__tick')) { const b = e.getBoundingClientRect(); add(e, 'tick', b.left + b.width / 2, b.top + b.height / 2, { color: hex(getComputedStyle(e, '::after').borderRightColor).color, size: b.width }); }
    }
    for (const child of e.childNodes) walk(child);
  };
  /** One part for each line of the words, with where the writing begins. */
  const words = (node) => {
    if (!node.data.trim() || (!clock && /^\d+:\d\d$/.test(node.data.trim()) && !node.parentElement.closest('.wl-value, .wl-line-node'))) return;
    const e = node.parentElement, c = getComputedStyle(e); if (c.visibility === 'hidden') return;
    const range = document.createRange(), rows = [];
    for (const m of node.data.matchAll(/\S+/g)) {
      range.setStart(node, m.index); range.setEnd(node, m.index + m[0].length);
      const b = range.getBoundingClientRect(), row = rows.at(-1);
      if (row && Math.abs(row.top - b.top) < 3) { row.text += ` ${m[0]}`; row.right = b.right; row.at.push(b.left - row.left); } else rows.push({ text: m[0], top: b.top, bottom: b.bottom, left: b.left, right: b.right, at: [0] });
    }
    pen.font = `${c.fontWeight} ${c.fontSize} ${c.fontFamily}`;
    const { fontBoundingBoxAscent: up, fontBoundingBoxDescent: down } = pen.measureText('X');
    // Words that do not fit end in dots, as the program shows them.
    const holds = !(e instanceof SVGElement) && c.textOverflow === 'ellipsis' && e.clientWidth > 0 && e.scrollWidth > e.clientWidth + 1 && e.getBoundingClientRect().right;
    for (const r of rows) if (holds && r.right > holds + 1) { while (r.text && r.left + pen.measureText(`${r.text}…`).width > holds) r.text = r.text.slice(0, -1).trimEnd(); r.text += '…'; r.right = holds; }
    const color = hex(e instanceof SVGElement ? c.fill : c.color);
    for (const r of rows) if (!cut(e, r) && r.right > r.left) add(e, 'text', r.left, r.top + (r.bottom - r.top - up - down) / 2 + up, { text: r.text, at: r.at.map(round), w: round(r.right - r.left), size: parseFloat(c.fontSize), bold: +c.fontWeight > 500, color: color.color });
  };
  walk(shell);
  return { parts, lines, nodes: nodes.map(({ id, x, y, state }) => ({ id, x: round(x), y: round(y), state })) };
}
