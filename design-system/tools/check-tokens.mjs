// Contrast and structure check for design-system/tokens.css
// usage: node check-tokens.mjs /path/to/tokens.css
import { readFileSync } from "node:fs";

const file = process.argv[2];
const css = readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, "");

// --- brace balance
let depth = 0;
for (const ch of css) { if (ch === "{") depth++; if (ch === "}") depth--; if (depth < 0) throw new Error("unbalanced }"); }
if (depth !== 0) throw new Error("unbalanced braces: " + depth);

// --- extract blocks by selector header
function blockAfter(header) {
  const i = css.indexOf(header);
  if (i < 0) throw new Error("missing block " + header);
  const start = css.indexOf("{", i + header.length - 1);
  let d = 0;
  for (let j = start; j < css.length; j++) {
    if (css[j] === "{") d++;
    if (css[j] === "}") { d--; if (d === 0) return css.slice(start + 1, j); }
  }
}
function decls(body) {
  const m = {};
  for (const [, k, v] of body.matchAll(/(--[\w-]+)\s*:\s*([^;]+);/g)) m[k] = v.trim();
  return m;
}
const prim = decls(blockAfter("@layer tokens {\n  \n  :root"));
// The theme-free semantic tokens (durations, motion, layers) sit in the first block after the primitives.
const root = {};
for (const [, k, v] of css.matchAll(/(--(?:motion|duration|delay|ease)[\w-]*)\s*:\s*([^;]+);/g)) root[k] ??= v.trim(); // the first: later ones are reduced motion
const dark = decls(blockAfter(':root,\n  [data-theme="dark"]'));
const lightA = decls(blockAfter(":root:not([data-theme])"));
const lightB = decls(blockAfter('[data-theme="light"] {'));

// light copies identical, same keys as dark
const ka = JSON.stringify(lightA), kb = JSON.stringify(lightB);
if (ka !== kb) { console.error("FAIL light copies differ"); process.exitCode = 1; } else console.log("ok   light copy A == copy B");
const dk = Object.keys(dark).sort().join(), lk = Object.keys(lightA).sort().join();
if (dk !== lk) { console.error("FAIL dark and light define different token sets"); console.error(Object.keys(dark).filter(k => !(k in lightA)), Object.keys(lightA).filter(k => !(k in dark))); process.exitCode = 1; } else console.log(`ok   dark and light define the same ${Object.keys(dark).length} colour tokens`);

// semantic blocks reference primitives; two kinds of exception (round 15): an alias of another colour
// token of the same theme, and the card mixed to --panel-opacity from its base (checked at its base: the
// 70 % clamp and the tint under the panels keep it at least that readable).
const panelMix = /^color-mix\(in srgb, var\((--color-[\w-]+)\) var\(--panel-opacity\), transparent\)$/;
for (const [name, set] of [["dark", dark], ["light", lightA]])
  for (const [k, v] of Object.entries(set)) {
    const alias = v.match(/^var\((--color-[\w-]+)\)$/)?.[1] ?? v.match(panelMix)?.[1];
    if (/^var\(--p-[\w-]+\)$/.test(v) || (alias && alias in set)) continue;
    console.error(`FAIL ${name} ${k} is not a primitive reference: ${v}`); process.exitCode = 1;
  }

function hex(theme, tok) {
  let v = theme[tok];
  if (!v) throw new Error("no token " + tok);
  for (let alias; (alias = v.match(/^var\((--color-[\w-]+)\)$/)?.[1] ?? v.match(panelMix)?.[1]);) v = theme[alias];
  const p = v.match(/var\((--p-[\w-]+)\)/)[1];
  const h = prim[p];
  if (!/^#[0-9A-Fa-f]{6}$/.test(h)) throw new Error(`${tok} -> ${p} is not opaque hex: ${h}`);
  return h;
}
function lum(h) {
  const c = [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16) / 255).map(x => x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4);
  return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
}
function ratio(a, b) { const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); }

const T = (n) => "--color-" + n;
const checks = []; // [fg, bg, min, kind]
const add = (fgs, bgs, min, kind) => { for (const f of fgs) for (const b of bgs) checks.push([T(f), T(b), min, kind]); };

const grounds = ["bg-app", "bg-sunken", "surface-card", "surface-raised", "surface-hover", "surface-overlay", "highlight-bg"];
add(["text", "text-muted", "text-faint"], grounds, 4.5, "text");
add(["accent-text"], ["bg-app", "surface-card", "surface-overlay", "surface-hover", "accent-subtle"], 4.5, "text");
add(["text"], ["accent-subtle"], 4.5, "text");
add(["text-on-accent"], ["accent", "accent-hover", "accent-pressed"], 4.5, "text");
add(["text-on-danger"], ["danger-solid", "danger-solid-hover"], 4.5, "text");
add(["text-inverse"], ["surface-inverse"], 4.5, "text");
for (const s of ["ok", "needs-you", "mismatch", "not-connected", "running", "info"]) {
  add([`status-${s}-fg`], [`status-${s}-bg`, "surface-card", "bg-app", "surface-overlay"], 4.5, "text");
  add(["text", "text-muted"], [`status-${s}-bg`], 4.5, "text");
  add([`status-${s}-fg`], ["color-track".slice(6)], 3, "ui");
}
add(["danger-fg"], ["danger-bg", "surface-card", "bg-app", "surface-overlay"], 4.5, "text");
add(["text", "text-muted"], ["danger-bg"], 4.5, "text");
add(["border-control", "border-strong", "focus-ring", "accent", "danger-solid"], ["surface-card", "bg-app", "surface-overlay"], 3, "ui");
add(["border-control"], ["bg-sunken"], 3, "ui");
add(["focus-ring"], ["accent-subtle", "surface-hover"], 3, "ui");
add(["text-muted"], ["track"], 3, "ui"); // switch thumb (off) on track
// Field problem the pilot can fix: amber text under the field and an amber
// edge on the control (input and checkbox sit on bg-sunken, select on raised).
add(["status-mismatch-fg"], ["bg-sunken", "surface-raised"], 3, "ui");
add(["status-mismatch-fg"], ["bg-sunken", "surface-raised"], 4.5, "text");
// Term explained once: dotted underline turns accent on hover / open.
add(["accent"], ["surface-hover", "accent-subtle"], 3, "ui");
add(["text-on-accent"], ["accent"], 3, "ui"); // switch thumb (on), checkbox tick
add(["tip-trigger"], ["surface-card", "bg-app", "surface-raised"], 3, "ui"); // a tip's "i" (round 14)
// Tool icon tiles: the glyph on its own tint (held to the text minimum,
// so a letter or count could sit on a tile too).
for (const t of ["slate", "azure", "cyan", "teal", "olive", "sand", "copper", "rose", "plum", "indigo"])
  add([`tint-${t}-fg`], [`tint-${t}-bg`], 4.5, "text");

// Charts: axis and the four series are graphics on a card (3:1); a heat
// cell carries its number in the text colour (4.5:1 on every step); the
// main series and the median (text colour) stay readable on the band.
add(["chart-axis", "chart-series-1", "chart-series-2", "chart-series-3", "chart-series-4"], ["surface-card", "bg-app", "surface-raised"], 3, "ui");
add(["text"], ["chart-heat-1", "chart-heat-2", "chart-heat-3", "chart-heat-4", "chart-band-bg", "chart-land"], 4.5, "text");
add(["chart-series-1", "chart-axis"], ["chart-band-bg"], 3, "ui");
add(["text-muted"], ["chart-land", "chart-band-bg"], 4.5, "text");

// Off blocks in a gentle colour (1.0.12): the countdown is text on the open leg's panel, the five-minute ticks
// are graphics. Colour is never the only sign (round 15): the words carry each tone, see flightScreen.test.ts.
const offBlockTones = ["offblock-calm", "offblock-near", "offblock-now", "offblock-late"];
add(offBlockTones, ["surface-card", "bg-app", "surface-overlay", "surface-raised"], 4.5, "text");
add(offBlockTones, ["bg-sunken"], 3, "ui");

const results = {};
for (const [name, set] of [["dark", dark], ["light", lightA]]) {
  let fails = 0;
  const rows = [];
  for (const [f, b, min, kind] of checks) {
    const r = ratio(hex(set, f), hex(set, b));
    const ok = r >= min;
    if (!ok) fails++;
    rows.push({ fg: f.slice(8), bg: b.slice(8), ratio: +r.toFixed(2), min, kind, ok });
  }
  results[name] = rows;
  console.log(`\n== ${name}: ${rows.length} pairs, ${fails} failures`);
  for (const r of rows) if (!r.ok || process.argv.includes("-v")) console.log(`${r.ok ? "ok  " : "FAIL"} ${r.ratio.toFixed(2).padStart(5)} (min ${r.min})  ${r.fg}  on  ${r.bg}`);
  if (fails) process.exitCode = 1;
}
// The four off-block tones are four colours in each theme: two that look the same would say one tone twice.
for (const [name, set] of [["dark", dark], ["light", lightA]]) {
  const seen = new Set(offBlockTones.map((t) => hex(set, T(t)).toUpperCase()));
  if (seen.size !== offBlockTones.length) { console.error(`FAIL ${name}: the off-block tones share a colour`); process.exitCode = 1; }
  else console.log(`ok   ${name}: ${offBlockTones.length} off-block tones, each its own colour`);
}
// Motion (round 16): one-shots 150 to 400 ms; a loop (breathe, arc, shimmer, working turn) never faster than 1.2 s.
const ms = (tok) => { const v = (dark[tok] ?? prim[tok] ?? root[tok])?.match(/^var\((--[\w-]+)\)$/)?.[1]; return v ? ms(v) : parseFloat((prim[tok] ?? root[tok]) ?? "NaN"); };
const loops = ["--motion-breathe", "--motion-arc-turn", "--motion-shimmer", "--motion-working-turn"];
const oneShots = ["--motion-tick-draw", "--motion-line-fill", "--motion-shake", "--motion-print", "--motion-tear", "--motion-tick-in", "--motion-bar-slide", "--motion-flip"];
let motionFails = 0;
for (const t of loops) if (!(ms(t) >= 1200)) { motionFails++; console.error(`FAIL ${t} is a loop of ${ms(t)} ms, faster than 1200 ms`); }
for (const t of oneShots) if (!(ms(t) >= 150 && ms(t) <= 400)) { motionFails++; console.error(`FAIL ${t} is a one-shot of ${ms(t)} ms, outside 150 to 400 ms`); }
if (motionFails) process.exitCode = 1; else console.log(`ok   motion: ${loops.length} loops at 1.2 s or slower, ${oneShots.length} one-shots in 150 to 400 ms`);

if (process.argv.includes("--summary")) {
  for (const name of ["dark", "light"]) {
    const rows = results[name];
    const min = (pred) => Math.min(...rows.filter(pred).map(r => r.ratio)).toFixed(2);
    console.log(`\n${name} lowest text pair: ${min(r => r.kind === "text")}, lowest ui pair: ${min(r => r.kind === "ui")}`);
  }
}
