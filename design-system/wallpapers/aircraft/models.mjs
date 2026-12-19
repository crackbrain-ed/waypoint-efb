// Aircraft for the wallpapers: small 3D models of real types, projected to flat one-colour silhouettes.
// Every outline is a true projection, so the side view is what a photo taken from abeam would show.
// Model frame, metres: x back from the nose, y out along the wing, z up from the fuselage centreline.
const D = Math.PI / 180, tan = a => Math.tan(a * D), f = n => +n.toFixed(1);

// A smooth curve through [x, v] pairs that never overshoots.
function curve(pts) {
  const n = pts.length, s = [], m = [];
  for (let i = 0; i < n - 1; i++) s.push((pts[i + 1][1] - pts[i][1]) / (pts[i + 1][0] - pts[i][0]));
  for (let i = 0; i < n; i++) { const a = s[i - 1], b = s[i]; m.push(a === undefined ? b : b === undefined ? a : a * b <= 0 ? 0 : Math.sign(a) * Math.min((Math.abs(a) + Math.abs(b)) / 2, 3 * Math.abs(a), 3 * Math.abs(b))); }
  return x => { let i = 0; while (i < n - 2 && x > pts[i + 1][0]) i++; const [x0, v0] = pts[i], [x1, v1] = pts[i + 1], h = x1 - x0, t = Math.min(1, Math.max(0, (x - x0) / h)), t2 = t * t, t3 = t2 * t;
    return (2 * t3 - 3 * t2 + 1) * v0 + (t3 - 2 * t2 + t) * h * m[i] + (-2 * t3 + 3 * t2) * v1 + (t3 - t2) * h * m[i + 1]; };
}

// Nose profiles in fuselage radii: [x back from the tip, top, bottom].
const NOSE = {
  airbus: [[0, -.27, -.27], [.1, -.02, -.48], [.29, .17, -.64], [.58, .35, -.77], [.97, .54, -.88], [1.35, .72, -.94], [1.74, .86, -.98], [2.17, .94, -1], [2.66, .99, -1], [3.14, 1, -1]],
  b737: [[0, -.33, -.33], [.05, -.2, -.45], [.2, -.06, -.56], [.45, .1, -.67], [.75, .27, -.77], [1, .44, -.83], [1.3, .66, -.89], [1.6, .8, -.93], [2, .92, -.97], [2.5, .98, -1], [3, 1, -1]],
  b757: [[0, -.5, -.5], [.06, -.4, -.6], [.3, -.2, -.72], [.7, .02, -.84], [1.1, .22, -.92], [1.5, .5, -.97], [1.9, .72, -1], [2.4, .87, -1], [3, .96, -1], [3.6, 1, -1]],
  boeing: [[0, -.3, -.3], [.06, -.14, -.46], [.2, .02, -.6], [.45, .2, -.74], [.8, .4, -.86], [1.15, .62, -.93], [1.5, .8, -.97], [1.9, .92, -1], [2.4, .98, -1], [2.9, 1, -1]],
  b787: [[0, -.22, -.22], [.05, -.08, -.36], [.2, .1, -.52], [.45, .3, -.67], [.8, .5, -.8], [1.2, .68, -.9], [1.6, .82, -.96], [2.1, .93, -.99], [2.6, .98, -1], [3.1, 1, -1]],
  a350: [[0, -.3, -.3], [.05, -.15, -.45], [.2, .03, -.6], [.45, .22, -.74], [.8, .42, -.85], [1.2, .62, -.93], [1.6, .78, -.97], [2.1, .9, -1], [2.7, .97, -1], [3.3, 1, -1]],
  ejet: [[0, -.3, -.3], [.08, -.17, -.43], [.35, 0, -.6], [.75, .2, -.75], [1.2, .42, -.87], [1.6, .68, -.94], [2, .85, -.98], [2.5, .95, -1], [3.1, 1, -1]],
  crj: [[0, -.35, -.35], [.1, -.22, -.48], [.4, -.05, -.65], [.9, .15, -.8], [1.4, .35, -.9], [1.8, .6, -.96], [2.2, .8, -1], [2.8, .93, -1], [3.5, 1, -1]],
  atr: [[0, -.3, -.3], [.08, -.14, -.46], [.3, .03, -.62], [.65, .22, -.78], [1, .4, -.88], [1.35, .66, -.94], [1.7, .84, -.98], [2.1, .95, -1], [2.6, 1, -1]],
  dash8: [[0, -.3, -.3], [.1, -.17, -.43], [.45, 0, -.62], [.95, .2, -.8], [1.4, .4, -.9], [1.8, .7, -.96], [2.2, .88, -1], [2.8, .97, -1], [3.3, 1, -1]] };

// Fuselage stations [x, top, bottom, half width]. nose: a NOSE name, or a table in metres for the 747 and A380.
function fuselage({ L, r, w = r, nose, tail: { b, t, eT, eB } }) {
  const st = typeof nose === 'string' ? NOSE[nose].map(([x, tp, bt]) => [x * r, tp * r, bt * r]) : nose.map(q => [...q]);
  for (const q of st) if (q[3] === undefined) q[3] = w * Math.min(1, (Math.min(q[1], r) - q[2]) / (2 * r)) ** .8;
  const xs = new Set(); for (let i = 0; i <= 7; i++) xs.add(+(b + (L - b) * i / 7).toFixed(2)); for (let i = 0; i <= 4; i++) xs.add(+(t + (L - t) * i / 4).toFixed(2));
  for (const x of [...xs].sort((p, q) => p - q)) { if (x <= st.at(-1)[0] + .05) continue; const u = Math.max(0, (x - b) / (L - b)), v = Math.max(0, (x - t) / (L - t)); st.push([x, r - (r - eT) * v ** 1.6, -r + (eB + r) * u ** 1.25, w * (1 - .88 * Math.max(0, (x - (b + t) / 2) / (L - (b + t) / 2)) ** 1.6)]); }
  return st;
}

// A wing: chord sections from the fuselage side to the tip. Returns the panel and le(y), chord(y), z(y) for what hangs on it.
function wing({ x, cr, sweep, yk, ck, b2, ct, z, dih, flex = 0, y0 = 1.6, tc = .13 }) {
  const le = y => x + (y - y0) * tan(sweep), chord = y => y < yk ? cr + (ck - cr) * (y - y0) / (yk - y0) : ck + (ct - ck) * (y - yk) / (b2 - yk), zz = y => z + (y - y0) * tan(dih) + flex * ((y - y0) / (b2 - y0)) ** 2;
  const ys = [y0, yk, yk + (b2 - yk) * .35, yk + (b2 - yk) * .7, b2];
  return { le, chord, z: zz, b2, secs: ys.map(y => ({ le: [le(y), y, zz(y)], te: [le(y) + chord(y), y, zz(y)], t: chord(y) * (tc - .04 * (y - y0) / (b2 - y0)), n: [0, 0, 1] })) };
}
// A winglet from the tip: h up (negative: down), cant outward from vertical, sweep of its leading edge, c0 root chord (ends at the wing's trailing edge), ct tip chord.
function winglet(W, { h, cant = 10, sweep = 50, ct = .5, c0, back = 0 }) {
  const y = W.b2, xt = W.le(y) + W.chord(y) + back, a = Math.abs(h); c0 ??= W.chord(y);
  return [0, .3, .65, 1].map(k => { const c = c0 + (ct - c0) * k, xl = xt - c0 + a * k * tan(sweep), p = [y + a * (tan(cant) * k + .2 * Math.sin(k * Math.PI / 2)), W.z(y) + h * k ** 1.3]; return { le: [xl, ...p], te: [xl + c, ...p], t: .12, n: [0, .7, .7] }; });
}
// A raked tip: the wing carried on outward with more sweep.
function raked(W, { dy, sweep = 57, ct = .5 }) {
  const y = W.b2, zs = (W.z(y) - W.z(y - .5)) * 2, s = k => { const yy = y + dy * k, xl = W.le(y) + dy * k * tan(sweep), c = W.chord(y) + (ct - W.chord(y)) * k; return { le: [xl, yy, W.z(y) + zs * dy * k * (1 + .3 * k)], te: [xl + c + dy * k * .35, yy, W.z(y) + zs * dy * k * (1 + .3 * k)], t: .1, n: [0, 0, 1] }; };
  return [s(0), s(.5), s(1)];
}
const TIPS = {
  none: () => [], fence: W => [winglet(W, { h: .75, cant: 4, sweep: 62, ct: .2 }), winglet(W, { h: -.6, cant: 4, sweep: 60, ct: .2 })],
  sharklet: W => [winglet(W, { h: 2.4, cant: 12, sweep: 38, ct: .6 })],
  blended: (W, h = 2.5) => [winglet(W, { h, cant: 14, sweep: 36, ct: .55 })],
  scimitar: W => [winglet(W, { h: 2.6, cant: 14, sweep: 36, ct: .5 }), winglet(W, { h: -1.2, cant: 25, sweep: 50, ct: .15, c0: .8 })],
  max: W => [winglet(W, { h: 2.5, cant: 18, sweep: 38, ct: .6 }), winglet(W, { h: -1.4, cant: 30, sweep: 45, ct: .45, c0: 1 })],
  canted: (W, h = 1.7) => [winglet(W, { h, cant: 32, sweep: 52, ct: .55, c0: W.chord(W.b2) * .85 })],
  a350: W => [winglet(W, { h: 2.3, cant: 35, sweep: 58, ct: .5 })],
  raked: (W, dy = 3) => [raked(W, { dy })] };

// A turbofan nacelle hung at y: inlet at x, diameter d, length l. kind 'short' shows the core and plug behind the fan cowl; 'long' is one long cowl.
function nacelle({ y, x, d, l, kind = 'short', flat = false, zc }) {
  const R = d / 2, fb = flat ? .93 : 1, lf = kind === 'short' ? l * .62 : l * .9, S = (dx, tp, bt, hw) => [x + dx, zc + tp * R, zc - bt * R, hw * R];
  const out = [{ st: [S(0, .86, -.6, .86), S(.08 * d, .96, .93 * fb, .96), S(.42 * lf, 1, fb, 1), S(.75 * lf, .97, fb * .97, .97), S(lf, kind === 'short' ? .84 : .6, kind === 'short' ? .82 : .58, kind === 'short' ? .84 : .6)], y, mirror: true }];
  if (kind === 'short') out.push({ st: [S(lf - .1, .52, .52, .52), S(.9 * l, .3, .3, .3)], y, mirror: true }, { st: [S(.9 * l - .05, .17, .17, .17), S(l, .01, .01, .01)], y, mirror: true });
  else out.push({ st: [S(lf - .05, .3, .3, .3), S(l, .02, .02, .02)], y, mirror: true });
  return out;
}
const circle = (cx, y, cz, r, n = 18) => Array.from({ length: n }, (_, i) => [cx + r * Math.cos(i / n * 2 * Math.PI), y, cz + r * Math.sin(i / n * 2 * Math.PI)]);
// Landing gear, drawn only on approach: a nose leg and main legs with their wheels.
function gear({ ng, mg, ground, rw, axles = 1, track = 3.8, top = -1 }) {
  const out = [], leg = (x, y, z1, z0, wd = .14) => out.push({ pts: [[x - wd, y, z1], [x + wd, y, z1], [x + wd, y, z0], [x - wd, y, z0]], mirror: y !== 0, gear: true }), wheel = (x, y, r) => out.push({ pts: circle(x, y, ground + r, r), mirror: y !== 0, gear: true });
  leg(ng, 0, top, ground + rw * .8, .1); wheel(ng, 0, rw * .8);
  for (const [i, m] of [].concat(mg).entries()) { const y = i ? track * .45 : track; leg(m, y, top, ground + rw, .16); if (axles > 1) out.push({ pts: [[m - (axles - 1) * 1.15 * rw, y, ground + rw + .1], [m + (axles - 1) * 1.15 * rw, y, ground + rw + .1], [m + (axles - 1) * 1.15 * rw, y, ground + rw - .1], [m - (axles - 1) * 1.15 * rw, y, ground + rw - .1]], mirror: true, gear: true }); for (let a = 0; a < axles; a++) wheel(m + (a - (axles - 1) / 2) * 2.3 * rw, y, rw); }
  return out;
}
const fin = ({ x, cr, h, sweep, ct, z0, t = .45 }) => ({ secs: [{ le: [x, 0, z0], te: [x + cr, 0, z0], t, n: [0, 1, 0] }, { le: [x + h * tan(sweep), 0, z0 + h], te: [x + h * tan(sweep) + ct, 0, z0 + h], t: t * .45, n: [0, 1, 0] }] });
const stab = ({ x, cr, b2, sweep, ct, z, dih = 0, y0 = .5 }) => ({ secs: [{ le: [x, y0, z], te: [x + cr, y0, z], t: cr * .09, n: [0, 0, 1] }, { le: [x + (b2 - y0) * tan(sweep), b2, z + (b2 - y0) * tan(dih)], te: [x + (b2 - y0) * tan(sweep) + ct, b2, z + (b2 - y0) * tan(dih)], t: ct * .09, n: [0, 0, 1] }], mirror: true });
const pod = (x0, x1, y, z, rz, ry) => ({ st: [[x0, z + .02, z - .02, .02], [x0 + (x1 - x0) * .25, z + rz * .85, z - rz * .85, ry * .85], [x0 + (x1 - x0) * .5, z + rz, z - rz, ry], [x0 + (x1 - x0) * .8, z + rz * .7, z - rz * .7, ry * .7], [x1, z + .02, z - .02, .02]], y, mirror: y !== 0 });

// A jet airliner from its measurements.
function jet(p) {
  const { L, r, w = r } = p, parts = [{ st: fuselage(p) }], W = wing({ y0: w * .85, ...p.wing }), exhaust = [];
  parts.push({ secs: W.secs, mirror: true });
  const [tk, ta] = [].concat(p.tip ?? 'none');
  for (const secs of TIPS[tk](W, ta)) parts.push({ secs, mirror: true });
  for (const e of p.eng ?? []) { const wz = W.z(e.y), zc = wz - (e.drop ?? .1) - e.d / 2, R = e.d / 2, lf = e.kind === 'long' ? e.l * .9 : e.l * .62, xl = W.le(e.y), c = W.chord(e.y);
    parts.push(...nacelle({ ...e, zc }), { pts: [[e.x + .3 * lf, e.y, zc + R * .95], [xl + .1, e.y, wz + .1], [xl + c * .6, e.y, wz - .1], [e.x + e.l * .92, e.y, zc + .25 * R], [e.x + lf, e.y, zc + .8 * R]], mirror: true }); exhaust.push([e.x + e.l, e.y, zc]); }
  for (const e of p.rear ?? []) { parts.push(...nacelle({ ...e, kind: 'long' }), { secs: [{ le: [e.x + .9, w * .5, e.zc - .1], te: [e.x + e.l * .75, w * .5, e.zc - .1], t: .3, n: [0, 0, 1] }, { le: [e.x + .9, e.y, e.zc], te: [e.x + e.l * .75, e.y, e.zc], t: .3, n: [0, 0, 1] }], mirror: true }); exhaust.push([e.x + e.l, e.y, e.zc]); }
  if (p.belly) { const { x0, x1, depth, hw = w * 1.1 } = p.belly, d = x1 - x0; parts.push({ st: [[x0, -r * .7, -r, hw * .7], [x0 + d * .13, -r * .55, -r - depth * .8, hw * .95], [x0 + d * .25, -r * .5, -r - depth, hw], [x0 + d * .72, -r * .5, -r - depth, hw], [x0 + d * .87, -r * .6, -r - depth * .7, hw * .9], [x1, -r * .8, -r + .02, hw * .65]] }); }
  for (const y of p.canoes ?? []) { const c = W.chord(y), xt = W.le(y) + c; parts.push(pod(xt - c * .45, xt + c * .22, y, W.z(y) - c * .07, c * .07, c * .05)); }
  const F = p.fin; parts.push(fin(F)); if (F.dorsal) parts.push({ pts: [[F.dorsal[0], 0, r * .93], [F.x + (F.dorsal[1] - F.z0) * tan(F.sweep), 0, F.dorsal[1]], [F.x + F.cr * .5, 0, F.z0]] });
  const T = p.stab; parts.push(stab(T)); if (T.bullet) parts.push(pod(T.x - .6, T.x + T.cr + .5, 0, T.z, .2, .2));
  if (p.gear) parts.push(...gear({ top: -r * .85, ...p.gear }));
  return { ...p, parts, exhaust };
}

// A high-wing twin turboprop from its measurements.
function turboprop(p) {
  const { L, r } = p, parts = [{ st: fuselage(p) }], w = p.wing, n = p.nac, mid = w.x + w.c0 / 2;
  const zt = w.z + (w.b2 - w.yc) * tan(w.dih ?? 2.5);
  parts.push({ secs: [{ le: [w.x, 0, w.z], te: [w.x + w.c0, 0, w.z], t: w.c0 * .17, n: [0, 0, 1] }, { le: [w.x, w.yc, w.z], te: [w.x + w.c0, w.yc, w.z], t: w.c0 * .17, n: [0, 0, 1] }, { le: [w.x + (w.c0 - w.ct) * .3, w.b2, zt], te: [w.x + (w.c0 - w.ct) * .3 + w.ct, w.b2, zt], t: w.ct * .13, n: [0, 0, 1] }], mirror: true });
  parts.push({ st: [[w.x - 2.3, r * .92, r * .8, .3], [w.x - .6, w.z + .05, r * .7, .9], [w.x + .2, w.z + .27, r * .7, 1.1], [w.x + w.c0, w.z + .25, r * .7, 1.1], [w.x + w.c0 + 1.6, w.z + .02, r * .7, .9], [w.x + w.c0 + 3.8, r * .95, r * .8, .4]] });
  const a = n.zax, tp = n.top, bt = n.bot;
  parts.push({ st: [[n.x0, a + .03, a - .03, .03], [n.x0 + .25, a + .2, a - .2, .2], [n.x0 + .5, a + .3, a - .3, .3]], y: n.y, mirror: true },
    { st: [[n.x0 + .55, tp - .2, bt + .15, .42], [n.x0 + 1.4, tp - .03, bt, .5], [n.xm ?? mid, tp, bt + .03, .5], [n.x1 - 1.7, tp - .05, bt + (tp - bt) * .3, .42], [n.x1 - .7, tp - .15, tp - .75, .3], [n.x1, tp - .3, tp - .5, .1]], y: n.y, mirror: true });
  parts.push({ pts: circle(0, 0, 0, p.prop).flatMap(([c, , s]) => [[n.x0 + .38, n.y + c, a + s], [n.x0 + .58, n.y + c, a + s]]), hull: true, mirror: true, faint: true });
  if (p.sponson) parts.push({ st: [[p.sponson[0], -r * .75, -r * .9, .2], [p.sponson[0] + .9, -r * .55, -r - .28, .6], [(p.sponson[0] + p.sponson[1]) / 2, -r * .5, -r - .34, .7], [p.sponson[1] - 1.2, -r * .55, -r - .28, .6], [p.sponson[1], -r * .75, -r * .93, .2]], y: r * .9, mirror: true });
  const F = p.fin; parts.push(fin(F)); if (F.dorsal) parts.push({ pts: [[F.dorsal[0], 0, r * .93], [F.x + (F.dorsal[1] - F.z0) * tan(F.sweep), 0, F.dorsal[1]], [F.x + F.cr * .5, 0, F.z0]] });
  const T = p.stab; parts.push(stab({ y0: 0, ...T }), pod(T.x - .6, T.x + T.cr + .3, 0, T.z, .2, .2));
  if (p.gear) parts.push(...gear({ top: p.gear.inNacelle ? bt + .2 : -r * .85, ...p.gear }));
  return { ...p, parts, exhaust: [[n.x1, n.y, tp - .4]], contrail: false };
}

// The Airbus single-aisle family shares one wing and tail; dx is how far the wing sits back compared with the A320.
const a32x = (name, L, dx, neo, tip) => jet({ name, cls: 'narrowbody', L, r: 2.07, w: 1.975, nose: 'airbus', tail: { b: L - 13.1, t: L - 7.6, eT: 1.2, eB: .68 },
  wing: { x: 13 + dx, cr: 6.2, sweep: 27, yk: 6.4, ck: 3.75, b2: 16.9, ct: 1.5, z: -1.3, dih: 5.1 }, tip,
  eng: [neo ? { y: 5.75, x: 10.9 + dx, d: 2.65, l: 4.9, drop: -.12 } : { y: 5.75, x: 11.35 + dx, d: 2.3, l: 4.65, drop: .1 }],
  fin: { x: L - 8.2, cr: 6.1, h: 6.3, sweep: 41, ct: 1.75, z0: 1.6 }, stab: { x: L - 5.87, cr: 4, b2: 6.22, sweep: 32, ct: 1.3, z: .75, dih: 6 },
  belly: { x0: 11.2 + dx, x1: 23 + dx, depth: .48, hw: 2.2 }, canoes: [6.6, 10, 13.4], gear: { ng: 5.07, mg: 17.71 + dx, ground: -3.9, rw: .58 } });
const b737 = (name, L, max) => jet({ name, cls: 'narrowbody', L, r: 2, w: 1.88, nose: 'b737', tail: max ? { b: 26, t: 32, eT: .5, eB: .38 } : { b: 26, t: 33, eT: .7, eB: .5 },
  wing: { x: 14, cr: 6.5, sweep: 27.5, yk: 5.6, ck: 4.35, b2: 17.16, ct: 1.25, z: -1.35, dih: 6 }, tip: max ? 'max' : 'scimitar',
  eng: [max ? { y: 4.83, x: 11.7, d: 2.3, l: 4.5, drop: -.3 } : { y: 4.83, x: 12.15, d: 2, l: 4.65, drop: 0, flat: true }],
  fin: { x: 31, cr: 5.6, h: 7.4, sweep: 40, ct: 1.55, z0: 1.7, dorsal: [27, 3.35] }, stab: { x: 33.6, cr: 4.1, b2: 7.17, sweep: 35, ct: 1.4, z: .95, dih: 7 },
  belly: { x0: 13, x1: 23.5, depth: .38, hw: 2 }, canoes: [8, 12.3], gear: { ng: 4, mg: 19.6, ground: max ? -3.6 : -3.45, rw: .56 } });
const b747 = (name, dx, hump, tip, d, b2) => { const L = 70.66 + dx + (dx ? 1.5 : 0), r = 3.25;
  return jet({ name, cls: 'quad', L, r, nose: [[0, -.9, -.9, 0], [.2, -.5, -1.3, .35], [.8, 0, -1.9, .9], [1.8, .7, -2.5, 1.6], [3, 1.6, -2.9, 2.2], [4.2, 2.6, -3.15, 2.7], [5.4, 3.6, -3.25, 3], [6.6, 4.25, -3.25, 3.15], [8, 4.52, -3.25, r], [10, 4.6, -3.25, r], [hump, 4.6, -3.25, r], [hump + 3, 4.4, -3.25, r], [hump + 6.5, 3.75, -3.25, r], [hump + 10, 3.35, -3.25, r], [hump + 13, r, -r, r]],
    tail: { b: L - 24.7, t: L - 11.7, eT: 1.9, eB: 1.1 }, wing: { x: 22.6 + dx, cr: 14, sweep: 41.5, yk: 11, ck: 9, b2, ct: 3.9, z: -2, dih: 7, flex: 1 }, tip,
    eng: [{ y: 11.73, x: 25.4 + dx, d, l: 5.6, drop: .2 }, { y: 20.83, x: 33.5 + dx, d, l: 5.6, drop: .2 }],
    fin: { x: L - 15.2, cr: 11.5, h: 11.2, sweep: 49, ct: 3.6, z0: 2.8 }, stab: { x: L - 11.2, cr: 9, b2: 11.1, sweep: 41, ct: 2.6, z: 1.6, dih: 7 },
    belly: { x0: 21 + dx, x1: 41 + dx, depth: .7 }, canoes: [8, 15, 24], gear: { ng: 8 + dx * .3, mg: [32 + dx, 35.1 + dx], ground: -5.4, rw: .62, axles: 2, track: 5.5 } }); };
const ejet = (name, L, dx) => jet({ name, cls: 'narrowbody', L, r: 1.675, w: 1.505, nose: 'ejet', tail: { b: L - 10.7, t: L - 5.7, eT: 1, eB: .55 },
  wing: { x: 13.2 + dx, cr: 5.6, sweep: 27, yk: 4.9, ck: 3.6, b2: 13.4, ct: 1.2, z: -1.05, dih: 5.5 }, tip: ['canted', 1.7], eng: [{ y: 4.3, x: 11.6 + dx, d: 1.9, l: 3.9, drop: .05 }],
  fin: { x: L - 7.9, cr: 5.6, h: 6, sweep: 40, ct: 2, z0: 1.3, dorsal: [L - 10.4, 2.3] }, stab: { x: L - 5, cr: 3.6, b2: 6, sweep: 32, ct: 1.3, z: .9, dih: 8 },
  belly: { x0: 12 + dx, x1: 21 + dx, depth: .4, hw: 1.8 }, canoes: [7, 10.5], gear: { ng: 3.9, mg: 17.6 + dx, ground: -3.2, rw: .5, track: 3 } });
const widetwin = p => jet({ cls: 'widebody', ...p });

export const MODELS = {
  a320: a32x('Airbus A320ceo', 37.57, 0, false, 'fence'), a20n: a32x('Airbus A320neo', 37.57, 0, true, 'sharklet'),
  a21n: a32x('Airbus A321neo', 44.51, 4.27, true, 'sharklet'), a319: a32x('Airbus A319', 33.84, -1.6, false, 'fence'),
  b738: b737('Boeing 737-800', 39.47, false), b38m: b737('Boeing 737 MAX 8', 39.52, true),
  b752: jet({ name: 'Boeing 757-200', cls: 'narrowbody', L: 47.32, r: 2, w: 1.88, nose: 'b757', tail: { b: 31.5, t: 39.5, eT: .7, eB: .45 },
    wing: { x: 17.6, cr: 7.6, sweep: 28.5, yk: 6.6, ck: 4.9, b2: 19, ct: 1.75, z: -1.3, dih: 5 }, eng: [{ y: 6.5, x: 15.2, d: 2.35, l: 5.6, kind: 'long', drop: .15 }],
    fin: { x: 37.6, cr: 7, h: 7.25, sweep: 42, ct: 2.2, z0: 1.7 }, stab: { x: 40.3, cr: 4.8, b2: 7.6, sweep: 34, ct: 1.6, z: 1, dih: 7 },
    belly: { x0: 16.5, x1: 28, depth: .4, hw: 2 }, canoes: [9.5, 14], gear: { ng: 5, mg: 23.3, ground: -4.6, rw: .6, axles: 2 } }),
  b763: widetwin({ name: 'Boeing 767-300', L: 54.94, r: 2.7, w: 2.515, nose: 'boeing', tail: { b: 37, t: 46, eT: 1.3, eB: .7 },
    wing: { x: 19.8, cr: 9, sweep: 34, yk: 7.6, ck: 5.9, b2: 23.8, ct: 2.3, z: -1.8, dih: 6, flex: .5 }, eng: [{ y: 7.92, x: 17, d: 2.75, l: 5.6, drop: .1 }],
    fin: { x: 43, cr: 8.5, h: 8.7, sweep: 44, ct: 2.6, z0: 2.3 }, stab: { x: 46.8, cr: 6, b2: 9.3, sweep: 36, ct: 1.9, z: 1.4, dih: 7 },
    belly: { x0: 18.5, x1: 32, depth: .45 }, canoes: [11, 17], gear: { ng: 5.8, mg: 28.5, ground: -4.9, rw: .62, axles: 2, track: 4.6 } }),
  a333: widetwin({ name: 'Airbus A330-300', L: 63.66, r: 2.82, nose: 'airbus', tail: { b: 43, t: 53.5, eT: 1.6, eB: .95 },
    wing: { x: 23.6, cr: 10, sweep: 32, yk: 9.4, ck: 7, b2: 29, ct: 2.3, z: -1.9, dih: 5.5, flex: .8 }, tip: ['canted', 1.8], eng: [{ y: 9.37, x: 22.4, d: 3.1, l: 6.6, kind: 'long', drop: .15 }],
    fin: { x: 50.3, cr: 9.2, h: 9.4, sweep: 45, ct: 2.9, z0: 2.3 }, stab: { x: 54.5, cr: 6.6, b2: 9.7, sweep: 34, ct: 2, z: 1.5, dih: 6 },
    belly: { x0: 22, x1: 38, depth: .6 }, canoes: [13, 18, 23], gear: { ng: 6.7, mg: 32, ground: -5.1, rw: .7, axles: 2, track: 5.3 } }),
  a359: widetwin({ name: 'Airbus A350-900', L: 66.8, r: 3.05, w: 2.98, nose: 'a350', tail: { b: 46, t: 56, eT: 1.7, eB: 1.1 },
    wing: { x: 24.6, cr: 12, sweep: 35, yk: 9.5, ck: 7.6, b2: 30.3, ct: 2.2, z: -2, dih: 6, flex: 1.8 }, tip: 'a350', eng: [{ y: 10.5, x: 24.2, d: 3.8, l: 6.6, drop: 0 }],
    fin: { x: 53.5, cr: 9, h: 9.3, sweep: 45, ct: 3, z0: 2.5 }, stab: { x: 57.6, cr: 6.6, b2: 9.4, sweep: 36, ct: 2, z: 1.6, dih: 6 },
    belly: { x0: 23, x1: 40, depth: .6 }, canoes: [14, 20], gear: { ng: 5.9, mg: 34.5, ground: -5.4, rw: .7, axles: 2, track: 5.3 } }),
  b789: widetwin({ name: 'Boeing 787-9', L: 62.81, r: 2.97, w: 2.885, nose: 'b787', tail: { b: 43.5, t: 53, eT: 1.25, eB: .85 },
    wing: { x: 21.8, cr: 11.5, sweep: 35.5, yk: 9, ck: 7.2, b2: 27, ct: 2.4, z: -2, dih: 6, flex: 2.6 }, tip: ['raked', 3.06], eng: [{ y: 9.75, x: 20.7, d: 3.6, l: 6.4, drop: -.05 }],
    fin: { x: 50.6, cr: 8.6, h: 9.5, sweep: 46, ct: 2.6, z0: 2.4 }, stab: { x: 54, cr: 6.6, b2: 9.9, sweep: 38, ct: 1.8, z: 1.4, dih: 6 },
    belly: { x0: 20.5, x1: 37, depth: .6 }, canoes: [13, 19], gear: { ng: 5.7, mg: 31.5, ground: -4.95, rw: .68, axles: 2, track: 4.9 } }),
  b77w: widetwin({ name: 'Boeing 777-300ER', L: 73.86, r: 3.1, nose: 'boeing', tail: { b: 51, t: 62, eT: 1.9, eB: .5 },
    wing: { x: 27.3, cr: 12.5, sweep: 34.5, yk: 9.8, ck: 8.2, b2: 29.6, ct: 2.6, z: -2.1, dih: 6, flex: 1.6 }, tip: ['raked', 2.8], eng: [{ y: 9.6, x: 25.3, d: 4.1, l: 7.3, drop: .05 }],
    fin: { x: 59.5, cr: 9.6, h: 10, sweep: 46, ct: 3, z0: 2.6 }, stab: { x: 63.5, cr: 7.4, b2: 10.8, sweep: 37, ct: 2.2, z: 1.7, dih: 6 },
    belly: { x0: 26, x1: 44, depth: .6 }, canoes: [14, 20], gear: { ng: 6, mg: 37.2, ground: -5.6, rw: .68, axles: 3, track: 5.5 } }),
  b744: b747('Boeing 747-400', 0, 18, ['canted', 1.9], 2.75, 30.6), b748: b747('Boeing 747-8', 4.1, 24, ['raked', 2.7], 3.2, 31.5),
  a388: jet({ name: 'Airbus A380-800', cls: 'quad', L: 72.72, r: 4.2, w: 3.57, nose: [[0, -1.5, -1.5, 0], [.2, -.9, -2.1, .5], [.8, -.2, -2.8, 1.2], [1.8, .6, -3.4, 2], [3, 1.5, -3.8, 2.7], [4.5, 2.5, -4.05, 3.2], [6, 3.3, -4.18, 3.45], [7.5, 3.8, -4.2, 3.55], [9, 4.08, -4.2, 3.57], [10.5, 4.2, -4.2, 3.57]],
    tail: { b: 49, t: 60, eT: 2.2, eB: 1.3 }, wing: { x: 21, cr: 17, sweep: 36, yk: 13, ck: 11, b2: 39, ct: 3.6, z: -2.9, dih: 5.5, flex: 1.5 }, tip: 'fence',
    eng: [{ y: 14.9, x: 23.5, d: 3.6, l: 6.6, drop: .2 }, { y: 25.7, x: 31.8, d: 3.6, l: 6.6, drop: .2 }],
    fin: { x: 56.3, cr: 12.6, h: 13.9, sweep: 45, ct: 4.6, z0: 3.5 }, stab: { x: 61.5, cr: 10.5, b2: 15.2, sweep: 39, ct: 3.2, z: 1.8, dih: 6 },
    belly: { x0: 19, x1: 44, depth: .9, hw: 4.3 }, canoes: [9, 19, 28], gear: { ng: 5.5, mg: [32.5, 35.5], ground: -6.4, rw: .7, axles: 2, track: 6.2 } }),
  e190: ejet('Embraer E190', 36.24, 0), e195: ejet('Embraer E195', 38.65, 1.4),
  crj9: jet({ name: 'Bombardier CRJ900', cls: 'regional', L: 36.24, r: 1.345, nose: 'crj', tail: { b: 26.5, t: 31, eT: 1.15, eB: .75 },
    wing: { x: 16.2, cr: 5.3, sweep: 28, yk: 3.6, ck: 3.4, b2: 11.4, ct: 1.1, z: -.95, dih: 3.5 }, tip: ['canted', 1.3], rear: [{ y: 2.35, x: 24.6, zc: .55, d: 1.55, l: 4.5 }],
    fin: { x: 28.3, cr: 5, h: 4.2, sweep: 45, ct: 3, z0: 1 }, stab: { x: 32.3, cr: 2.9, b2: 4.27, sweep: 33, ct: 1.2, z: 5.25, dih: -2, y0: 0, bullet: true },
    belly: { x0: 15, x1: 22, depth: .35, hw: 1.5 }, gear: { ng: 3.2, mg: 20.6, ground: -1.9, rw: .4, track: 2 } }),
  at76: turboprop({ name: 'ATR 72', cls: 'turboprop', L: 27.17, r: 1.43, nose: 'atr', tail: { b: 17.5, t: 22, eT: 1.1, eB: .92 },
    wing: { x: 10.9, c0: 2.6, yc: 4.9, ct: 1.6, b2: 13.5, z: 1.72 }, nac: { y: 4.05, x0: 8, x1: 14.4, zax: 1.25, top: 1.95, bot: .42 }, prop: 1.965, sponson: [10.3, 15.3],
    fin: { x: 21.2, cr: 4.55, h: 4, sweep: 39, ct: 2.35, z0: 1.4, dorsal: [17.6, 2.42] }, stab: { x: 24.6, cr: 2.35, b2: 3.65, sweep: 10, ct: 1.5, z: 5.45 },
    gear: { ng: 2.2, mg: 12.9, ground: -2.1, rw: .42, track: 2 } }),
  dh8d: turboprop({ name: 'De Havilland Dash 8-400', cls: 'turboprop', L: 32.83, r: 1.345, nose: 'dash8', tail: { b: 21.5, t: 27, eT: 1.15, eB: .85 },
    wing: { x: 13.5, c0: 3.3, yc: 4.4, ct: 1.4, b2: 14.2, z: 1.6 }, nac: { y: 4.4, x0: 10.4, x1: 18.6, xm: 14.5, zax: 1.3, top: 1.9, bot: .1 }, prop: 2.05,
    fin: { x: 24.6, cr: 5.2, h: 4.7, sweep: 37, ct: 3, z0: 1.25, dorsal: [21.3, 2.3] }, stab: { x: 28.7, cr: 2.7, b2: 4.6, sweep: 12, ct: 1.6, z: 5.95 },
    gear: { ng: 3.4, mg: 15.2, ground: -2.35, rw: .45, track: 4.4, inNacelle: true } }),
  // Generic fallbacks: no winglets, no maker's nose, average proportions.
  'generic-narrowbody': jet({ name: 'Narrowbody twinjet', cls: 'narrowbody', L: 38.5, r: 2.03, w: 1.93, nose: 'boeing', tail: { b: 25.5, t: 31.5, eT: .95, eB: .6 },
    wing: { x: 13.5, cr: 6.3, sweep: 27, yk: 6, ck: 4, b2: 17, ct: 1.4, z: -1.3, dih: 5.5 }, eng: [{ y: 5.3, x: 11.7, d: 2.25, l: 4.6, drop: .05 }],
    fin: { x: 30.2, cr: 6.1, h: 6.8, sweep: 41, ct: 1.85, z0: 1.6 }, stab: { x: 32.7, cr: 4, b2: 6.6, sweep: 33, ct: 1.3, z: .85, dih: 6.5 },
    belly: { x0: 12, x1: 23.5, depth: .42, hw: 2.1 }, gear: { ng: 4.6, mg: 18.6, ground: -3.7, rw: .57 } }),
  'generic-widebody': widetwin({ name: 'Widebody twinjet', L: 62, r: 2.9, nose: 'boeing', tail: { b: 42.5, t: 52, eT: 1.5, eB: .9 },
    wing: { x: 22.6, cr: 10.6, sweep: 33.5, yk: 9.3, ck: 7.1, b2: 29, ct: 2.4, z: -1.95, dih: 6, flex: 1.2 }, eng: [{ y: 9.5, x: 21.2, d: 3.3, l: 6.4, drop: .1 }],
    fin: { x: 49.3, cr: 9, h: 9.4, sweep: 45, ct: 2.8, z0: 2.3 }, stab: { x: 53.2, cr: 6.6, b2: 9.7, sweep: 36, ct: 2, z: 1.5, dih: 6 },
    belly: { x0: 21, x1: 37, depth: .6 }, gear: { ng: 6, mg: 31, ground: -5.1, rw: .68, axles: 2, track: 5.2 } }),
  'generic-quad': jet({ name: 'Widebody four-engine jet', cls: 'quad', L: 64, r: 2.9, nose: 'boeing', tail: { b: 43.5, t: 54, eT: 1.6, eB: .95 },
    wing: { x: 23.8, cr: 10.4, sweep: 33, yk: 9.4, ck: 7.1, b2: 29.5, ct: 2.4, z: -1.95, dih: 5.5, flex: 1 }, eng: [{ y: 9.4, x: 24, d: 2.4, l: 5.2, drop: .15 }, { y: 19.2, x: 30.4, d: 2.4, l: 5.2, drop: .15 }],
    fin: { x: 50.8, cr: 9.2, h: 9.4, sweep: 45, ct: 2.9, z0: 2.3 }, stab: { x: 55, cr: 6.6, b2: 9.7, sweep: 35, ct: 2, z: 1.5, dih: 6 },
    belly: { x0: 22, x1: 38, depth: .6 }, gear: { ng: 6.5, mg: 32.2, ground: -5.1, rw: .68, axles: 2, track: 5.3 } }),
  'generic-regional': jet({ name: 'Regional jet', cls: 'regional', L: 32, r: 1.4, nose: 'crj', tail: { b: 22.8, t: 27, eT: 1.15, eB: .75 },
    wing: { x: 13.6, cr: 5, sweep: 27, yk: 3.6, ck: 3.3, b2: 11.2, ct: 1.1, z: -.95, dih: 3.5 }, rear: [{ y: 2.4, x: 20.9, zc: .55, d: 1.55, l: 4.3 }],
    fin: { x: 24.3, cr: 4.9, h: 4.2, sweep: 44, ct: 2.9, z0: 1 }, stab: { x: 28.1, cr: 2.9, b2: 4.2, sweep: 32, ct: 1.2, z: 5.25, dih: -2, y0: 0, bullet: true },
    belly: { x0: 12.5, x1: 19.5, depth: .35, hw: 1.5 }, gear: { ng: 3, mg: 17.6, ground: -1.95, rw: .4, track: 2 } }),
  'generic-turboprop': turboprop({ name: 'Twin turboprop', cls: 'turboprop', L: 26, r: 1.4, nose: 'dash8', tail: { b: 16.8, t: 21, eT: 1.1, eB: .9 },
    wing: { x: 10.4, c0: 2.7, yc: 4.4, ct: 1.5, b2: 13.2, z: 1.68 }, nac: { y: 4.1, x0: 7.6, x1: 14.2, zax: 1.25, top: 1.9, bot: .35 }, prop: 1.95,
    fin: { x: 19.9, cr: 4.5, h: 4, sweep: 37, ct: 2.4, z0: 1.35, dorsal: [16.8, 2.35] }, stab: { x: 23.3, cr: 2.35, b2: 3.7, sweep: 10, ct: 1.5, z: 5.4 },
    gear: { ng: 2.4, mg: 12.4, ground: -2.1, rw: .42, track: 4.1, inNacelle: true } }) };

// ---- projection -------------------------------------------------------------------------------------------------
function hull(pts) { const p = [...pts].sort((a, b) => a[0] - b[0] || a[1] - b[1]), cr = (o, a, b) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]), h = [];
  for (const q of p) { while (h.length >= 2 && cr(h.at(-2), h.at(-1), q) <= 0) h.pop(); h.push(q); } const n = h.length + 1;
  for (const q of p.reverse()) { while (h.length >= n && cr(h.at(-2), h.at(-1), q) <= 0) h.pop(); h.push(q); } h.pop(); return h; }
/** Project a model. below: how many degrees below abeam the eye is (0 = true side view, 90 = planform from below).
 *  Returns path data in units of 0.1 m, nose to +x, origin at mid-length on the fuselage centreline. */
export function project(model, below = 0) {
  const e = below * D, v = [0, Math.cos(e), Math.sin(e)], U = [0, -Math.sin(e), Math.cos(e)], L = model.L;
  const P = ([x, y, z]) => [(L / 2 - x) * 10, -(y * U[1] + z * U[2]) * 10];
  const out = { main: [], faint: [], gear: [] }, add = (part, pts) => { let a = 0; for (let i = 0; i < pts.length; i++) { const p = pts[i], q = pts[(i + 1) % pts.length]; a += p[0] * q[1] - q[0] * p[1]; } if (Math.abs(a) < 1) return; if (a < 0) pts.reverse(); out[part.gear ? 'gear' : part.faint ? 'faint' : 'main'].push('M' + pts.map(p => `${f(p[0])} ${f(p[1])}`).join('L') + 'Z'); };
  for (const part of model.parts) for (const sg of part.mirror ? [1, -1] : [1]) {
    const M = p => [p[0], p[1] * sg, p[2]];
    if (part.st) { const st = part.st, T = curve(st.map(q => [q[0], q[1]])), B = curve(st.map(q => [q[0], q[2]])), Wd = curve(st.map(q => [q[0], q[3]])), xs = [], y0 = (part.y ?? 0) * sg, up = [], dn = [];
      for (let i = 0; i < st.length - 1; i++) { const a = st[i][0], b = st[i + 1][0], k = Math.max(1, Math.min(8, Math.ceil((b - a) / Math.max(.12, model.r / 12)))); for (let j = 0; j < k; j++) xs.push(a + (b - a) * j / k); } xs.push(st.at(-1)[0]);
      for (const x of xs) { const t = T(x), b = B(x), ry = Math.max(Wd(x), 1e-3), rz = Math.max((t - b) / 2, 1e-3), zc = (t + b) / 2, h = Math.hypot(v[2] * ry, v[1] * rz), py = ry * ry * v[2] / h, pz = -rz * rz * v[1] / h; up.push(P([x, y0 + py, zc + pz])); dn.push(P([x, y0 - py, zc - pz])); }
      add(part, [...up, ...dn.reverse()]); }
    else if (part.secs) for (let i = 0; i < part.secs.length - 1; i++) add(part, hull([part.secs[i], part.secs[i + 1]].flatMap(({ le, te, t, n }) => [le, te, ...[[.3, .5], [.3, -.5], [.7, .3], [.7, -.3]].map(([c, k]) => le.map((q, j) => q + (te[j] - q) * c + n[j] * t * k))].map(q => P(M(q))))));
    else add(part, part.hull ? hull(part.pts.map(q => P(M(q)))) : part.pts.map(q => P(M(q))));
  }
  const ex = []; for (const p of model.exhaust) for (const sg of below ? [1, -1] : [1]) ex.push(P([p[0], p[1] * sg, p[2]]).map(f));
  const nums = [...out.main, ...out.faint].join(' ').match(/-?[\d.]+/g).map(Number), bx = [Infinity, Infinity, -Infinity, -Infinity]; for (let i = 0; i < nums.length; i += 2) { bx[0] = Math.min(bx[0], nums[i]); bx[2] = Math.max(bx[2], nums[i]); bx[1] = Math.min(bx[1], nums[i + 1]); bx[3] = Math.max(bx[3], nums[i + 1]); }
  return { main: out.main.join(''), faint: out.faint.join(''), gear: out.gear.join(''), exhaust: ex, box: bx.map(f) };
}
