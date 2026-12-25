// Checks the colours of every theme and every sky: contrast, also on the drawings behind the words, no purple, a gentle sky.
// usage: node tools/check-tokens.mjs
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { parse } from "./css.mjs";

const line = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");
const read = (f) => fs.readFileSync(path.join(line, f), "utf8");
const rules = JSON.parse(read("theme-rules.json")), sky = JSON.parse(read("sky.json"));
const css = read("tokens.css").replace(/\/\*[\s\S]*?\*\//g, "");
let failed = 0, checked = 0;
const check = (ok, words) => { checked++; if (!ok) { failed++; console.log("FAIL " + words); } };

function block(head) {
  const from = css.indexOf("{", css.indexOf(head)), body = css.slice(from + 1, css.indexOf("}", from)), out = {};
  for (const [, k, v] of body.matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)) out[k] = v.trim();
  return out;
}
const dark = block(":root"), themes = { dark, light: { ...dark, ...block('[data-wl-theme="light"]') } };
function rgb(set, name) {
  let v = set[name];
  for (let i = 0; i < 9 && /^var\(/.test(v); i++) v = set[v.slice(4, -1).trim()];
  const h = /^#([0-9a-f]{6})$/i.exec(v || "");
  if (h) return [0, 2, 4].map((i) => parseInt(h[1].slice(i, i + 2), 16));
  const c = /^rgb\((\d+) (\d+) (\d+)/.exec(v || "");
  return c ? c.slice(1, 4).map(Number) : null;
}
const lin = (c) => { c /= 255; return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4; };
const lum = (c) => 0.2126 * lin(c[0]) + 0.7152 * lin(c[1]) + 0.0722 * lin(c[2]);
const contrast = (a, b) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
function oklch(c) {
  const [r, g, b] = c.map(lin);
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  const A = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, B = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
  return { l: 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, c: Math.hypot(A, B), h: (Math.atan2(B, A) * 180 / Math.PI + 360) % 360 };
}
const purple = (c) => { const o = oklch(c), p = rules.purple; return o.h > p.hueFrom && o.h < p.hueTo && o.c > p.maxChroma; };
// red-weak and green-weak sight, a plain simulation
const weak = {
  red: (c) => { const [r, g, b] = c; return [0.152 * r + 1.053 * g - 0.205 * b, 0.115 * r + 0.786 * g + 0.099 * b, -0.004 * r - 0.048 * g + 1.052 * b]; },
  green: (c) => { const [r, g, b] = c; return [0.367 * r + 0.861 * g - 0.228 * b, 0.28 * r + 0.673 * g + 0.047 * b, -0.012 * r + 0.043 * g + 0.969 * b]; },
};
const apart = (a, b) => { const x = oklch(a.map((v) => Math.min(255, Math.max(0, v)))), y = oklch(b.map((v) => Math.min(255, Math.max(0, v)))), r = Math.PI / 180;
  return Math.hypot(x.l - y.l, x.c * Math.cos(x.h * r) - y.c * Math.cos(y.h * r), x.c * Math.sin(x.h * r) - y.c * Math.sin(y.h * r)); };

function skyAt(theme, sun) {
  const s = sky[theme]; let i = s.findIndex((q) => sun < q.sun);
  if (i < 0) return s.at(-1); if (i === 0) return s[0];
  const a = s[i - 1], b = s[i], q = (sun - a.sun) / (b.sun - a.sun), mix = (k) => a[k].map((v, j) => v + (b[k][j] - v) * q);
  return { sky: mix("sky"), ground: mix("ground") };
}

/* the drawings that words can lie on: [colour, how strong it is drawn], read from the two components, so a stronger drawing is checked too */
const drawn = [];
for (const r of parse(read("components/conditions.css")).rules) {
  if (r.at.some((a) => a.startsWith("@keyframes")) || r.sel.includes("data-")) continue;
  const said = Object.fromEntries(r.decls), name = /--wl-color-([\w-]+)/.exec(said.fill === "none" ? said.stroke : said.fill || said.stroke || "");
  if (name && !drawn.some(([n]) => n === name[1])) drawn.push([name[1], 1]); // soft shapes lie over each other: at most the full tone
}
const strengths = parse(read("components/city-backdrop.css")).rules.filter((r) => /data-strength/.test(r.sel)).map((r) => Number(r.decls.find(([p]) => p === "opacity")[1])).filter(Boolean);
for (const part of ["city-far", "city-mass", "city-landmark"]) for (const s of strengths) drawn.push([part, s]);
for (const need of ["cloud", "storm", "rain", "snow", "fog"]) check(drawn.some(([n]) => n === need), need + " has no colour to check");
const over = (a, b, share) => a.map((v, i) => v * share + b[i] * (1 - share));

const T = rules.contrast.text, M = rules.contrast.mark;
for (const [theme, set] of Object.entries(themes)) {
  const c = (n) => rgb(set, "--wl-color-" + n), grounds = ["ground", "panel", "raised", "picked"];
  for (const g of grounds) for (const f of ["text", "muted", "accent", "caution", "danger", "ok"]) check(contrast(c(f), c(g)) >= T, `${theme}: ${f} on ${g} ${contrast(c(f), c(g)).toFixed(2)}`);
  for (const [f, g] of [["on-accent", "accent"], ["on-accent", "accent-strong"], ["on-inverse", "inverse"], ["qr-mark", "qr-ground"]]) check(contrast(c(f), c(g)) >= T, `${theme}: ${f} on ${g} ${contrast(c(f), c(g)).toFixed(2)}`);
  for (const g of grounds) for (const f of ["edge", "ring"]) check(contrast(c(f), c(g)) >= M, `${theme}: ${f} on ${g} ${contrast(c(f), c(g)).toFixed(2)}`);
  for (const f of ["chart", "chart-newest"]) check(contrast(c(f), c("ground")) >= M, `${theme}: ${f}`);
  const states = ["ok", "caution", "danger", "accent"];
  for (const [who, see] of Object.entries(weak)) for (let i = 0; i < 4; i++) for (let j = i + 1; j < 4; j++) {
    const d = apart(see(c(states[i])), see(c(states[j]))); check(d >= 0.04, `${theme}: ${states[i]} and ${states[j]} look alike to ${who}-weak sight ${d.toFixed(3)}`);
  }
  for (const k of Object.keys(set).filter((k) => k.startsWith("--wl-color-"))) { const v = rgb(set, k); if (v) check(!purple(v), `${theme}: ${k} is purple`); }
  for (let sun = -30; sun <= 60; sun++) {
    const s = skyAt(theme, sun);
    for (const g of ["sky", "ground"]) {
      check(!purple(s[g]) && oklch(s[g]).c <= rules.sky.maxChroma, `${theme}: ${g} at ${sun} degrees, hue ${oklch(s[g]).h.toFixed(0)} chroma ${oklch(s[g]).c.toFixed(3)}`);
      for (const f of ["text", "muted", "accent", "caution", "danger", "ok"]) check(contrast(c(f), s[g]) >= T, `${theme}: ${f} on ${g} at ${sun} degrees ${contrast(c(f), s[g]).toFixed(2)}`);
      for (const f of ["edge", "ring"]) check(contrast(c(f), s[g]) >= M, `${theme}: ${f} on ${g} at ${sun} degrees ${contrast(c(f), s[g]).toFixed(2)}`);
    }
  }
  for (const [part, share] of drawn) for (const f of ["text", "muted"]) {
    let low = 99, at = 0;
    for (let sun = -30; sun <= 60; sun++) { const n = contrast(c(f), over(c(part), skyAt(theme, sun).sky, share)); if (n < low) { low = n; at = sun; } }
    check(low >= rules.contrast.drawn, `${theme}: ${f} on the drawn ${part} at ${share}, ${at} degrees ${low.toFixed(2)}`);
  }
  { let low = 99; for (let sun = -30; sun <= 60; sun++) low = Math.min(low, contrast(c("snow"), skyAt(theme, sun).sky)); check(low >= rules.contrast.snow[theme], `${theme}: snow on the sky ${low.toFixed(2)}`); }
  /* and each is seen: soft shapes at the strength they reach together, against the sky they lie on */
  for (const [part, share] of [["cloud", 0.8], ["storm", 0.8], ["fog", 0.8], ["bolt", 1], ["rain", 1], ["snow", 1]]) {
    let low = 9, at = 0;
    for (let sun = -30; sun <= 60; sun++) { const s = skyAt(theme, sun).sky, d = apart(over(c(part), s, share), s); if (d < low) { low = d; at = sun; } }
    check(low >= rules.contrast.seen, `${theme}: ${part} is lost in the sky at ${at} degrees ${low.toFixed(3)}`);
  }
  const spread = []; for (let a = -30; a <= 60; a++) for (let b = a; b <= Math.min(60, a + 25); b++) spread.push(Math.abs(oklch(skyAt(theme, a).sky).l - oklch(skyAt(theme, b).sky).l));
  check(Math.max(...spread) <= sky.maxLightnessSpan, `${theme}: the sky spans ${Math.max(...spread).toFixed(3)} of lightness`);
}
console.log(`${checked} checks, ${failed} failed`);
process.exit(failed ? 1 : 0);
