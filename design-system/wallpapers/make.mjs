// Draws wayPoint's own wallpapers: original scenes with no aircraft in them, no airline, registration or place name.
import { writeFileSync, mkdirSync } from 'node:fs';
const W = 1600, H = 1000, out = process.argv[2]; mkdirSync(out, { recursive: true });
let s = 1; const seed = n => { s = n; }, R = () => (s = (s * 16807) % 2147483647) / 2147483647, r = (a, b) => a + R() * (b - a), f = n => +n.toFixed(1);
const grad = (id, stops, x2 = 0, y2 = 1) => `<linearGradient id="${id}" x1="0" y1="0" x2="${x2}" y2="${y2}">${stops.map(([o, c, a]) => `<stop offset="${o}" stop-color="${c}"${a === undefined ? '' : ` stop-opacity="${a}"`}/>`).join('')}</linearGradient>`;
const glow = (id, c, a = 1) => `<radialGradient id="${id}"><stop offset="0" stop-color="${c}" stop-opacity="${a}"/><stop offset="1" stop-color="${c}" stop-opacity="0"/></radialGradient>`;
const rect = (fill, y = 0, h = H) => `<rect y="${y}" width="${W}" height="${h}" fill="${fill}"/>`;
// A ridge by midpoint displacement.
function ridge(y, amp, rough = .52, n = 8) { let p = [y + r(-amp, amp) / 2, y + r(-amp, amp) / 2]; for (let k = 0; k < n; k++) { const q = []; for (let i = 0; i < p.length - 1; i++) q.push(p[i], (p[i] + p[i + 1]) / 2 + r(-amp, amp)); q.push(p.at(-1)); p = q; amp *= rough; } return p.map((v, i) => [f(i * W / (p.length - 1)), f(v)]); }
const area = (p, fill, x = '') => `<path d="M0 ${H}L${p.map(q => q.join(' ')).join('L')}L${W} ${H}Z" fill="${fill}" ${x}/>`;
const dots = (n, x, y, rad, color, op) => { let d = ''; for (let i = 0; i < n; i++) d += `M${f(x())} ${f(y())}h0`; return `<path d="${d}" stroke="${color}" stroke-width="${rad}" stroke-linecap="round" opacity="${op}" fill="none"/>`; };
const puff = (x, y, w, c, o) => { let t = ''; const n = Math.round(w / 34); for (let i = 0; i < n; i++) { const u = i / (n - 1) * 2 - 1, h = (1 - u * u) * w * .13 + 8; t += `<ellipse cx="${f(x + u * w / 2)}" cy="${f(y - h * r(.3, .8))}" rx="${f(w / n * r(1.1, 1.9))}" ry="${f(h * r(.6, 1))}"/>`; } return `<g fill="${c}" opacity="${o}">${t}</g>`; };
// The scenes carry no aircraft. Each one marks where the booked aircraft goes (AC, in drawing order) and describes the place in slots.json:
// x, y and scale (pixels per metre for a 40 m aircraft), view (side or plan), heading as on a compass laid on the screen (90 = nose right),
// the flight phase with its pitch and flight-path angle in degrees, the contrail length in pixels (0 = none) and the silhouette colour.
// aircraft/compose.mjs puts an aircraft from aircraft/ into the slot.
const AC = '<!--aircraft-->', SLOTS = {}, slot = (name, o) => { SLOTS[name] = o; return AC; };
const at = (p, x) => p[Math.max(0, Math.min(p.length - 1, Math.round(x / W * (p.length - 1))))][1];
const save = (name, defs, body) => writeFileSync(`${out}/${name}.svg`, `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" preserveAspectRatio="xMidYMid slice"><defs>${defs}<filter id="b"><feGaussianBlur stdDeviation="14"/></filter><filter id="b2"><feGaussianBlur stdDeviation="5"/></filter></defs>${body}</svg>\n`);

// 1 City at dusk under a snow-capped mountain
seed(71); { const hump = x => 150 * Math.exp(-((x - 560) ** 2) / (2 * 210 ** 2)) + 70 * Math.exp(-((x - 900) ** 2) / (2 * 150 ** 2)), m = ridge(575, 24, .56).map(([x, y]) => [x, f(y - hump(x))]), near = ridge(640, 26, .5);
  const top = m.filter(p => p[1] < 478), low = top.map(([x, y], i) => [x, f(y + (478 - y) * (.28 + (i % 4) * .13 + R() * .3))]).reverse();
  save('dusk-city', grad('a', [[0, '#5f7fc4'], [.35, '#9db2ea'], [.52, '#e9d9ee'], [.6, '#f7e6d8']]) + grad('m', [[0, '#6f83a8'], [.5, '#3d4d70']]) + grad('c', [[0, '#34415f'], [1, '#131a2b']]) + glow('g', '#ffe9c9', .9),
    rect('url(#a)') + `<ellipse cx="260" cy="560" rx="620" ry="260" fill="url(#g)"/>` + `<g filter="url(#b)">${puff(1330, 470, 520, '#6d7fae', .75)}${puff(620, 440, 320, '#8593c0', .55)}${puff(1180, 190, 420, '#8a9ad0', .4)}</g>` +
    area(m, 'url(#m)') + `<path d="M${[...top, ...low].map(p => p.join(' ')).join('L')}Z" fill="#eef2ff" opacity=".72"/>` + area(near, 'url(#c)') +
    dots(900, () => r(0, W), () => 668 + (R() ** 1.7) * 332, 1.8, '#ffcf8a', .55) + dots(330, () => r(0, W), () => 690 + R() * 310, 3, '#ffe3b5', .85) + dots(90, () => r(0, W), () => 700 + R() * 300, 3, '#dbe8ff', .8) + slot('dusk-city', { x: 940, y: 300, scale: 3.2, view: 'side', heading: 90, phase: 'climb', pitch: 12, path: 8, contrail: 0, colour: '#26314d' })); }

// 2 Above the clouds at sunrise
seed(19); { let c = ''; for (let i = 0; i < 7; i++) { const y = 600 + i * 62, col = ['#f5c9b4', '#e8b4b4', '#cfa0b4', '#ab8bb0', '#8577a6', '#645f93', '#474a7a'][i]; let g = ''; for (let x = -60; x < W + 160; x += 78) g += `<ellipse cx="${f(x + r(-34, 34))}" cy="${f(y + r(-20, 20))}" rx="${f(r(70, 150))}" ry="${f(r(24, 58))}"/>`; c += `<g fill="${col}" filter="url(#b2)">${g}<rect y="${y + 8}" width="${W}" height="${H}"/></g>`; }
  save('above-the-clouds', grad('a', [[0, '#2c4a86'], [.3, '#6d86c2'], [.5, '#f0b99a'], [.6, '#ffdcae']]) + glow('g', '#fff3d6', 1), rect('url(#a)') + `<circle cx="1130" cy="560" r="330" fill="url(#g)"/><circle cx="1130" cy="560" r="44" fill="#fff8e6"/>` + slot('above-the-clouds', { x: 840, y: 205, scale: 1.7, view: 'side', heading: 90, phase: 'cruise', pitch: 2.5, path: 0, contrail: 640, colour: '#22345f' }) + c); }

// 3 Night approach: the runway ahead
seed(5); { const vx = 800, vy = 452; let l = ''; const pt = (u, z) => [f(vx + u * 560 / z), f(vy + 548 / z)];
  const lamp = (u, z, c, k = 5.2) => { const [x, y] = pt(u, z); return y < H + 20 ? `<circle cx="${x}" cy="${y}" r="${f(Math.max(1.1, k / z))}" fill="${c}"/>` : ''; };
  for (let i = 0; i < 46; i++) { const z = 2.2 * 1.075 ** i; l += lamp(-.62, z, '#ffe9bd') + lamp(.62, z, '#ffe9bd') + lamp(0, z * 1.02, '#fff', 3.4); }
  for (let i = -11; i <= 11; i++) l += lamp(i * .062, 2.1, '#58e39a', 6);
  for (let i = 0; i < 9; i++) { const z = 1.02 * 1.085 ** i; for (let j = -2; j <= 2; j++) l += lamp(j * .045, z, '#fff', 4.4); } for (let j = -9; j <= 9; j++) l += lamp(j * .055, 1.32, '#fff', 4.4);
  for (let j = 0; j < 4; j++) l += lamp(-.98 - j * .085, 2.75, j < 2 ? '#fff' : '#ff5348', 9);
  const a = pt(-.6, 2.15), b = pt(.6, 2.15);
  save('night-approach', grad('a', [[0, '#060b18'], [.3, '#0e1a33'], [.452, '#2b3c5e']]) + grad('c', [[0, '#141f35'], [1, '#060a14']]) + glow('g', '#ffd9a0', .5) + grad('rw', [[0, '#1b2438'], [1, '#0f1626']]),
    rect('url(#a)') + dots(150, () => r(0, W), () => R() ** 1.4 * 380, 1.7, '#dfe8ff', .6) + `<ellipse cx="800" cy="452" rx="760" ry="90" fill="url(#g)"/>` + rect('url(#c)', 452, H - 452) + area(ridge(440, 10, .5, 7).map(p => [p[0], Math.min(452, p[1])]), '#0c1425').replace(`L${W} ${H}Z`, `L${W} 453Z`).replace(`M0 ${H}`, 'M0 453') +
    dots(420, () => r(0, W), () => 456 + R() ** 2.6 * 260, 2, '#ffc57a', .6) + `<path d="M${vx - 3} ${vy}L${vx + 3} ${vy}L${b}L${a}Z" fill="url(#rw)"/><g filter="url(#b2)" opacity=".8">${l}</g>${l}` + slot('night-approach', { x: 330, y: 255, scale: 1.6, view: 'side', heading: 90, phase: 'approach', pitch: 3, path: -3, contrail: 0, colour: '#33456b' })); }

// 4 Cruise under the stars
seed(33); save('stars-at-cruise', grad('a', [[0, '#050814'], [.45, '#101c3d'], [.68, '#2b4a7c'], [.735, '#7fb0cf'], [.76, '#f2c18d']]) + grad('e', [[0, '#1a2746'], [1, '#05070f']]) + glow('g', '#b9c9ff', .22) + glow('mo', '#dfe8ff', .5),
  rect('url(#a)') + `<g transform="rotate(-28 800 300)"><ellipse cx="800" cy="260" rx="900" ry="120" fill="url(#g)"/>${dots(900, () => r(-200, 1800), () => 260 + (R() + R() + R() - 1.5) * 170, 1.3, '#cfdcff', .55)}</g>` + dots(520, () => r(0, W), () => R() * 650, 1.6, '#fff', .6) + dots(60, () => r(0, W), () => R() * 560, 3.2, '#fff', .9) + `<circle cx="1290" cy="190" r="150" fill="url(#mo)"/><circle cx="1290" cy="190" r="34" fill="#f1f4ff"/>` + `<ellipse cx="800" cy="2960" rx="3600" ry="2200" fill="url(#e)"/>` + dots(260, () => r(0, W), () => 830 + R() * 170, 2, '#ffc987', .5) + slot('stars-at-cruise', { x: 560, y: 430, scale: 1.3, view: 'side', heading: 90, phase: 'cruise', pitch: 2.5, path: 0, contrail: 420, colour: '#3d5080', trail: '#c9d6ff' }));

// 5 Coast at golden hour
seed(88); { const far = ridge(470, 26, .52), coast = []; for (let i = 0; i <= 60; i++) { const t = i / 60; coast.push([f(640 + Math.sin(t * 7) * 70 + t * t * 620 + Math.sin(t * 23) * 18), f(500 + t * 500)]); }
  const p = coast.map(q => q.join(' ')).join('L');
  save('golden-coast', grad('a', [[0, '#3f6fa8'], [.32, '#a9bfd0'], [.47, '#ffd79a']]) + grad('s', [[0, '#f3c48a'], [.25, '#5f93ad'], [1, '#163a56']]) + grad('l', [[0, '#8a7c62'], [.5, '#4e5a45'], [1, '#232e28']]) + glow('g', '#fff0c8', 1),
    rect('url(#a)') + `<circle cx="1240" cy="455" r="280" fill="url(#g)"/><circle cx="1240" cy="440" r="36" fill="#fff7de"/>` + rect('url(#s)', 478, 522) + `<g opacity=".5">${Array.from({ length: 70 }, () => { const y = 486 + R() ** 1.6 * 420, w = 12 + (y - 480) * .3; return `<rect x="${f(1240 + r(-1, 1) * (26 + (y - 480) * .5) - w / 2)}" y="${f(y)}" width="${f(w)}" height="${f(1.6 + (y - 480) / 130)}" rx="2" fill="#ffe9b8"/>`; }).join('')}</g>` + area(far, '#7d8794').replace(`L${W} ${H}Z`, `L${W * .0} 500Z`).replace(`M0 ${H}`, 'M0 500') +
    `<path d="M0 500L${p}L0 ${H}Z" fill="url(#l)"/><path d="M${p}" fill="none" stroke="#f7e3bb" stroke-width="13" opacity=".75"/><path d="M${coast.map(q => `${q[0] + 16} ${q[1]}`).join('L')}" fill="none" stroke="#fff" stroke-width="5" opacity=".55"/>` + `<g filter="url(#b)">${puff(330, 190, 460, '#fff1dc', .6)}${puff(820, 120, 300, '#fff1dc', .4)}</g>` + slot('golden-coast', { x: 1010, y: 240, scale: 2.6, view: 'side', heading: 90, phase: 'climb', pitch: 12, path: 8, contrail: 0, colour: '#33465e' })); }

// 6 Chart: height lines and a route
seed(42); { const peaks = Array.from({ length: 9 }, () => [r(0, W), r(0, H), r(120, 330), r(.5, 1)]), h = (x, y) => peaks.reduce((t, [a, b, c, k]) => t + k * Math.exp(-((x - a) ** 2 + (y - b) ** 2) / (2 * c * c)), 0); let d = ''; const g = 20;
  for (let lv = .12; lv < 1.8; lv += .085) for (let y = 0; y < H; y += g) for (let x = 0; x < W; x += g) { const v = [h(x, y), h(x + g, y), h(x + g, y + g), h(x, y + g)], c = [[x, y], [x + g, y], [x + g, y + g], [x, y + g]], q = []; for (let i = 0; i < 4; i++) { const j = (i + 1) % 4; if ((v[i] < lv) !== (v[j] < lv)) { const t = (lv - v[i]) / (v[j] - v[i]); q.push([Math.round(c[i][0] + (c[j][0] - c[i][0]) * t), Math.round(c[i][1] + (c[j][1] - c[i][1]) * t)]); } } for (let i = 0; i + 1 < q.length; i += 2) d += `M${q[i]}L${q[i + 1]}`; }
  const rt = [[150, 820], [430, 650], [720, 600], [1010, 400], [1260, 330], [1470, 170]];
  save('chart-lines', grad('a', [[0, '#17324a'], [1, '#0b1726']], 1, 1), rect('url(#a)') + `<path d="${d}" stroke="#6fb0c8" stroke-width="1.4" opacity=".42" fill="none"/><path d="M${rt.map(q => q.join(' ')).join('L')}" fill="none" stroke="#f0c98a" stroke-width="4" stroke-dasharray="16 10"/>${rt.map(([x, y]) => `<path d="M${x} ${y - 13}L${x + 12} ${y + 8}L${x - 12} ${y + 8}Z" fill="#17324a" stroke="#f0c98a" stroke-width="3.5"/>`).join('')}` + slot('chart-lines', { x: 870, y: 497, scale: 2, view: 'plan', heading: 55, phase: 'cruise', pitch: 2.5, path: 0, contrail: 0, colour: '#ffffff' })); }

// Dots scattered on the slope just under a ridge: trees, blossom, leaves.
const lift = (p, bumps) => p.map(([x, y]) => [x, f(y - bumps.reduce((t, [c, h, w]) => t + h * Math.exp(-((x - c) ** 2) / (2 * w * w)), 0))]);
const slope = (p, n, depth, rad, color, op, cl = 0) => { const cs = Array.from({ length: cl }, () => r(0, W)); return dots(n, () => 0, () => 0, rad, color, op).replace(/d="[^"]*"/, `d="${Array.from({ length: n }, () => { const x = cl ? Math.max(0, Math.min(W, cs[Math.floor(R() * cl)] + (R() + R() + R() - 1.5) * 130)) : r(0, W); return `M${f(x)} ${f(at(p, x) + 4 + R() ** 1.4 * depth)}h0`; }).join("")}"`); };

// 7 Winter: snowy ridges at pale dawn
seed(101); { const far = lift(ridge(575, 26, .5, 7), [[300, 130, 150], [760, 70, 120], [1180, 170, 200], [1500, 90, 110]]), mid = lift(ridge(690, 22, .5, 7), [[120, 70, 140], [600, 100, 180], [1010, 60, 120], [1400, 120, 170]]), near = lift(ridge(810, 16, .5, 7), [[500, 40, 200], [1250, 50, 180]]);
  save('winter-dawn', grad('a', [[0, '#6f7db6'], [.3, '#a3add9'], [.5, '#dccfe6'], [.6, '#f6e3e2']]) + grad('f', [[0, '#e9ebf8'], [.5, '#b9c0e0'], [1, '#97a0cb']]) + grad('m', [[0, '#e1e4f5'], [.45, '#aab2d6'], [1, '#7f89b8']]) + grad('n', [[0, '#cfd4ec'], [.4, '#8d97c4'], [1, '#5a6592']]) + glow('g', '#fff0e8', .95) + grad('sh', [[0, '#6e78b4', 0], [1, '#6e78b4', .32]], 1, .15),
    rect('url(#a)') + `<ellipse cx="430" cy="585" rx="640" ry="250" fill="url(#g)"/><circle cx="430" cy="585" r="30" fill="#fff6ee" opacity=".9"/>` + `<g filter="url(#b)">${puff(1200, 250, 520, '#c6c3e6', .5)}${puff(450, 330, 380, '#d9cde8', .4)}${puff(1330, 120, 420, '#9aa6d6', .4)}</g>` +
    slot('winter-dawn', { x: 1010, y: 255, scale: 1.5, view: 'side', heading: 90, phase: 'climb', pitch: 8, path: 5, contrail: 330, colour: '#58649a' }) +
    area(far, 'url(#f)') + area(far, 'url(#sh)') + area(mid, 'url(#m)') + area(mid, 'url(#sh)') + area(near, 'url(#n)') + slope(near, 160, 60, 4, '#4a5481', .3, 9) + dots(70, () => r(0, W), () => r(0, H), 2.2, '#fff', .4)); }

// 8 Spring: soft green hills, haze, blossom and a light shower
seed(207); { const h1 = lift(ridge(625, 16, .4, 6), [[250, 70, 260], [900, 50, 300], [1450, 80, 220]]), h2 = lift(ridge(725, 14, .4, 6), [[100, 50, 200], [700, 70, 260], [1250, 60, 240]]), h3 = lift(ridge(825, 12, .4, 6), [[400, 60, 260], [1100, 40, 200], [1550, 50, 200]]), h4 = lift(ridge(925, 10, .4, 6), [[800, 40, 320]]);
  const rain = Array.from({ length: 70 }, () => { const x = r(1020, 1400), y = r(270, 330), l = r(70, 250); return `M${f(x)} ${f(y)}l${f(-l * .12)} ${f(l)}`; }).join('');
  save('spring-hills', grad('a', [[0, '#7aa3d2'], [.32, '#b6d2e6'], [.5, '#e5eedf'], [.6, '#f6f1d9']]) + grad('g1', [[0, '#c9dcc0'], [1, '#aac9a6']]) + grad('g2', [[0, '#a9cc9f'], [1, '#86b583']]) + grad('g3', [[0, '#8dbb84'], [1, '#6aa06b']]) + grad('g4', [[0, '#6fa56c'], [1, '#4f8657']]) + glow('g', '#fff8dc', .8),
    rect('url(#a)') + `<ellipse cx="520" cy="560" rx="760" ry="230" fill="url(#g)"/>` + `<g filter="url(#b)">${puff(1220, 230, 460, '#c5d0de', .75)}${puff(1330, 290, 300, '#b2c0d3', .6)}${puff(420, 190, 380, '#fff', .55)}${puff(800, 130, 300, '#fff', .4)}</g>` +
    `<path d="${rain}" stroke="#a9bdd2" stroke-width="1.6" stroke-linecap="round" opacity=".32" filter="url(#b2)" fill="none"/>` +
    slot('spring-hills', { x: 560, y: 300, scale: 2.6, view: 'side', heading: 90, phase: 'climb', pitch: 9, path: 6, contrail: 300, colour: '#4c6584' }) +
    area(h1, 'url(#g1)') + `<ellipse cx="800" cy="640" rx="900" ry="60" fill="#f6f3dc" opacity=".45" filter="url(#b)"/>` + area(h2, 'url(#g2)') + slope(h2, 90, 60, 6, '#f6dde3', .6, 5) + area(h3, 'url(#g3)') + slope(h3, 150, 80, 6, '#fbe6ea', .65, 7) + slope(h3, 70, 80, 5, '#fff', .5, 7) + area(h4, 'url(#g4)') + slope(h4, 70, 50, 6, '#fbe6ea', .55, 4)); }

// 9 Summer: high sun over the sea and a coast
seed(311); { const hl = ridge(500, 34, .5, 7).map(([x, y]) => { const t = Math.min(1, Math.max(0, (x - 420) / 380)), e = t * t * (3 - 2 * t); return [x, f(y + (570 - y) * e)]; });
  const shore = []; for (let i = 0; i <= 60; i++) { const t = i / 60; shore.push([f(Math.sin(t * 5) * 40 + 70 + t * t * 560 + Math.sin(t * 17) * 12), f(600 + t * 400)]); }
  const sp = shore.map(q => q.join(' ')).join('L'), glit = Array.from({ length: 80 }, () => { const y = 548 + R() ** 1.5 * 380, w = 10 + (y - 540) * .22; return `<rect x="${f(1180 + r(-1, 1) * (30 + (y - 540) * .45) - w / 2)}" y="${f(y)}" width="${f(w)}" height="${f(1.5 + (y - 540) / 160)}" rx="1.5" fill="#fff7e0"/>`; }).join('');
  save('summer-coast', grad('a', [[0, '#76a6d2'], [.3, '#a8cde2'], [.5, '#e0ebe4'], [.54, '#f3efdb']]) + grad('s', [[0, '#d6e6dc'], [.12, '#a3cbc9'], [.4, '#78aebf'], [1, '#4a8aa3']]) + grad('l', [[0, '#8aa77b'], [.5, '#b3b88a'], [1, '#e2d3a6']]) + glow('g', '#fff7d6', .6),
    rect('url(#a)') + `<circle cx="1180" cy="170" r="600" fill="url(#g)"/><circle cx="1180" cy="170" r="260" fill="url(#g)"/><circle cx="1180" cy="170" r="38" fill="#fffbea"/>` + `<g filter="url(#b)">${puff(330, 250, 360, '#fff', .55)}${puff(930, 400, 300, '#fff', .45)}${puff(1450, 330, 280, '#fff', .45)}</g>` +
    slot('summer-coast', { x: 700, y: 330, scale: 3, view: 'side', heading: 90, phase: 'climb', pitch: 10, path: 6, contrail: 330, colour: '#486a8f' }) +
    area(hl, '#9ab4a0') + rect('url(#s)', 540, 460) + `<g opacity=".3">${glit}</g>` + `<path d="M0 560L${sp}L0 1000Z" fill="url(#l)"/>` + `<path d="M${sp}" fill="none" stroke="#a6ddd3" stroke-width="40" opacity=".35" filter="url(#b2)"/><path d="M${shore.map(q => `${q[0] + 14} ${q[1]}`).join('L')}" fill="none" stroke="#fff" stroke-width="4" opacity=".5"/>`); }

// 10 Autumn: amber and rust hills under a low golden sun
seed(419); { const h1 = lift(ridge(640, 22, .45, 7), [[200, 100, 170], [820, 60, 200], [1500, 110, 180]]), h2 = lift(ridge(740, 18, .45, 7), [[100, 60, 140], [560, 90, 190], [1130, 70, 150], [1520, 50, 120]]), h3 = lift(ridge(840, 16, .45, 7), [[330, 70, 200], [900, 50, 170], [1400, 70, 200]]), h4 = lift(ridge(935, 12, .45, 7), [[700, 40, 300], [1400, 30, 200]]);
  save('autumn-hills', grad('a', [[0, '#5a6a9c'], [.3, '#a99bb0'], [.5, '#efb98a'], [.6, '#f8d89e']]) + grad('g1', [[0, '#d2a47c'], [1, '#bc8a64']]) + grad('g2', [[0, '#c27a4a'], [1, '#a05a38']]) + grad('g3', [[0, '#a85a35'], [1, '#7f4229']]) + grad('g4', [[0, '#7a4228'], [1, '#4f2c20']]) + glow('g', '#ffe2a8', 1),
    rect('url(#a)') + `<circle cx="1240" cy="600" r="420" fill="url(#g)"/><circle cx="1240" cy="585" r="42" fill="#fff1cf"/>` + `<g filter="url(#b)">${puff(380, 240, 460, '#e3b9b0', .45)}${puff(900, 150, 340, '#c8a5b8', .4)}${puff(1350, 330, 360, '#f6c79a', .5)}</g>` +
    slot('autumn-hills', { x: 640, y: 300, scale: 2.5, view: 'plan', heading: 74, phase: 'cruise', pitch: 2.5, path: 0, contrail: 320, colour: '#4b3948', trail: '#fff3df' }) +
    area(h1, 'url(#g1)') + area(h2, 'url(#g2)') + slope(h2, 100, 70, 6, '#e9a64d', .42, 8) + slope(h2, 40, 70, 6, '#f1c764', .4, 8) + area(h3, 'url(#g3)') + slope(h3, 120, 90, 6, '#e0883a', .45, 8) + slope(h3, 60, 90, 6, '#c4502e', .45, 8) + slope(h3, 40, 90, 6, '#f0c25a', .38, 8) + area(h4, 'url(#g4)') + slope(h4, 60, 60, 6, '#d98a3d', .35, 5)); }

writeFileSync(`${out}/slots.json`, JSON.stringify(SLOTS, null, 1).replace(/\n\s+(?=[^{}]*\})/g, ' ') + '\n');

// The gallery in preview.html lists every scene, in this order.
{ const { readFileSync, existsSync } = await import('node:fs'), { fileURLToPath } = await import('node:url'), pv = fileURLToPath(new URL('./preview.html', import.meta.url));
  const list = [['dusk-city', 'Dusk over the city'], ['above-the-clouds', 'Above the clouds'], ['night-approach', 'Night approach'], ['stars-at-cruise', 'Stars at cruise'], ['golden-coast', 'Golden coast'], ['chart-lines', 'Chart lines'], ['winter-dawn', 'Winter dawn'], ['spring-hills', 'Spring hills'], ['summer-coast', 'Summer coast'], ['autumn-hills', 'Autumn hills']];
  if (existsSync(pv)) { const g = list.map(([n, t], i) => `<button data-i="${i}"><img src="data:image/svg+xml;base64,${Buffer.from(readFileSync(`${out}/${n}.svg`)).toString('base64')}" alt=""><span>${t}</span></button>`).join('');
    writeFileSync(pv, readFileSync(pv, 'utf8').replace(/<div id="g">[\s\S]*?<\/div>/, `<div id="g">${g}</div>`)); } }
