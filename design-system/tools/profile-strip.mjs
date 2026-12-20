// Draws the profile strip (.wp-profile) for the example evening, as static
// markup to paste into a screen or the gallery. Not a build step: the
// screens stay hand-editable HTML; this only saves drawing the geometry by
// hand and keeps every frame on the same numbers.
//
//   node tools/profile-strip.mjs <state> [now] [id] [--compact] [--debrief]
//   states: empty | plan | flight | silent | gap | open-gap | go-around |
//           diversion | no-plan
//   now:    HH:MM (Zulu), needed for flight, silent, gap, open-gap
//   noPlan: true, state empty only: Free flight before off blocks (no plan will come; the arrival cap stays empty)
//   late:   minutes lost (a crash gap): top of descent, landing and on blocks estimates move by it
//   gapEnd: minutes (m("HH:MM")), state gap only: where the gap ends (default 20:49Z)
//
// Geometry: everything inside the chart is placed in percent of the chart
// box, so one drawing serves 148 px (desktop), 96 px (tablet), the larger
// debrief form and any width. Ground line at 81 % of the height, FL380 at
// 26 % (screens.js holds the same numbers for the probe): the plot is
// about 81 px tall on the desktop, so climb and descent read as slopes.
// Height is drawn in two parts: the lowest 5,000 ft take a fifth of the
// plot, the rest is linear above it. That keeps an approach, a level-off
// and a go-around readable beside the aircraft; both the plan and the
// flown line use the same scale. The two label lines of a marker sit at
// 13 px and 26 px from the top at every size. The horizontal axis is
// time, linear from planned off blocks (3 %) to on blocks (97 %).
// Example data only: DNV418, LBSF to EDDF, alternate EDDK.

const m = (hhmm) => { const [h, mm] = hhmm.split(":").map(Number); return (h - 19) * 60 + mm; };
const z = (min) => { const r = Math.round(min); const h = 19 + Math.floor(r / 60); return String(h).padStart(2, "0") + ":" + String(((r % 60) + 60) % 60).padStart(2, "0") + "Z"; };
const f2 = (n) => (Math.round(n * 100) / 100).toString();

export const PLAN = { off: m("19:40"), to: m("19:52"), toc: m("20:14"), tod: m("21:35"), ld: m("22:01"), on: m("22:05") };
export const ACT = { off: m("19:42"), to: m("19:55"), toc: m("20:16"), tod: m("21:36"), app: 174.2, ld: 184.33, on: m("22:13") };

// [minute, altitude in ft above the field]
const PLAN_PTS = [[40, 0], [52, 0], [54, 5000], [57, 12000], [63, 24000], [69, 32000], [74, 36000], [119, 36000], [122, 38000], [155, 38000], [164, 21000], [170, 9000], [175, 3000], [181, 0], [185, 0]];
const FLOWN_PTS = [[42, 0], [55, 0], [57, 5000], [60, 12000], [65, 22500], [71, 31500], [76, 36000], [121, 36000], [124, 38000], [156, 38000], [164, 24600], [169, 13000], [171, 8500], [174.2, 3000], [175.5, 2640], [180.8, 2640], [184.33, 0], [193, 0]];
// alternative branch: a go-around at 21:58Z, then either a second approach or a diversion to EDDK
const GA_PTS = [[42, 0], [55, 0], [57, 5000], [60, 12000], [65, 22500], [71, 31500], [76, 36000], [121, 36000], [124, 38000], [156, 38000], [163, 22000], [168, 9500], [171, 3600], [172.5, 2640], [174.6, 2640], [178, 150], [180, 4000], [187.5, 4000], [189, 2640], [192.6, 0], [201, 0]];
const DIV_PTS = [[42, 0], [55, 0], [57, 5000], [60, 12000], [65, 22500], [71, 31500], [76, 36000], [121, 36000], [124, 38000], [156, 38000], [163, 22000], [168, 9500], [171, 3600], [172.5, 2640], [174.6, 2640], [178, 150], [180, 4000], [183, 4000], [188, 13000], [197, 13000], [204, 3000], [211, 0], [217, 0]];
// planned fuel on board, kg (SimBrief plan; the Fenix's own fuel is not readable)
const FUEL = [[40, 8400], [52, 8200], [74, 6600], [155, 3400], [181, 3000], [185, 2950]];

const GROUND = 81, TOP = 26, CEIL = 38000, LOW = 5000, LOW_SHARE = 0.2;
const yOf = (alt) => GROUND - (alt <= LOW ? (alt / LOW) * LOW_SHARE : LOW_SHARE + ((alt - LOW) / (CEIL - LOW)) * (1 - LOW_SHARE)) * (GROUND - TOP);
// a straight leg that crosses 5,000 ft bends there: give the path that point
function bent(pts) {
  const out = [];
  pts.forEach((p, i) => {
    if (i) { const a = pts[i - 1]; if ((a[1] - LOW) * (p[1] - LOW) < 0) out.push([a[0] + ((LOW - a[1]) / (p[1] - a[1])) * (p[0] - a[0]), LOW]); }
    out.push(p);
  });
  return out;
}
function at(pts, t) {
  if (t <= pts[0][0]) return pts[0][1];
  for (let i = 1; i < pts.length; i++) if (t <= pts[i][0]) { const [a, b] = [pts[i - 1], pts[i]]; return a[1] + (b[1] - a[1]) * (t - a[0]) / (b[0] - a[0]); }
  return pts[pts.length - 1][1];
}
function upTo(pts, t) { const out = pts.filter((p) => p[0] < t); out.push([t, at(pts, t)]); return out; }
function from(pts, t) { return [[t, at(pts, t)], ...pts.filter((p) => p[0] > t)]; }
const late = (act, plan) => { const d = Math.round(act - plan); return d === 0 ? "on time" : Math.abs(d) + " min " + (d > 0 ? "late" : "early"); };
const dur = (min) => { const r = Math.round(min); return r >= 60 ? Math.floor(r / 60) + " h " + String(r % 60).padStart(2, "0") + " min" : r + " min"; };

const STAGES = [
  { key: "taxi-out", name: "Taxi out", w: 46, tight: true },
  { key: "climb", name: "Climb", w: 34 },
  { key: "cruise", name: "Cruise", w: 39 },
  { key: "descent", name: "Descent", w: 48 },
  { key: "approach", name: "Approach", w: 56, tight: true },
  { key: "taxi-in", name: "Taxi in", w: 38, tight: true },
];
const ORDER = ["prepare", "taxi-out", "climb", "cruise", "descent", "approach", "taxi-in", "on-stand"];

// the six markers' estimates, as the frame at each stage would show them
const EST = {
  prepare: { to: 52, toc: 74, tod: 155, ld: 181, on: 185, word: "plan" },
  "taxi-out": { to: 54, toc: 75, tod: 155, ld: 181, on: 185, word: "plan" },
  climb: { toc: 76, tod: 156, ld: 182, on: 186, word: "estimate" },
  cruise: { tod: 156, ld: 182, on: 186, word: "estimate" },
  descent: { ld: 183, on: 188, word: "estimate" },
  approach: { ld: 184.33, on: 190, word: "estimate" },
  "taxi-in": { on: 191, word: "estimate" },
  "on-stand": {},
};
const NEXT = {
  "taxi-out": ["take-off", "runway 27"],
  climb: null, cruise: null, descent: null,
  approach: ["runway 25L", null],
};
// the plan's waypoints: [name, minute over it on this flight]
const WPTS = [["NISVA", 66], ["VAGEN", 79.5], ["BEO", 88], ["KEROP", 97], ["ARSIN", 121], ["SUBEN", 138], ["EMPAX", 158.3], ["SPESA", 169], ["REDGO", 178]];
const GS = (t) => (t < 76 ? 6.2 : t < 156 ? 7 : t < 170 ? 6.4 : 3.6); // nm per minute, roughly

const AIRCRAFT =
  '<path d="M-15.5 -0.9 6.5 -2.6C11 -2.7 14.6 -1.4 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-9.5C-12.5 2.9-14.6 1.6-15.5-0.9Z"/>' +
  '<path d="M-15.2-1-18.2-8.6H-14.6L-8.6-1.6Z"/>' +
  '<path d="M-9.5 0.4-16.4 -0.9-17 0.3-12 1.7Z"/>' +
  '<path d="M1.5 1.6-6.2 7.2H-3.4L6.4 1.6Z"/>' +
  '<path d="M-2.2 4.1H1.9A1.25 1.25 0 0 1 1.9 6.6H-2.2Z"/>';
const GEAR = '<path class="wp-profile__gear" d="M-2.5 3V6.4M9.5 2.6V6.4"/><circle cx="-2.5" cy="7.2" r="1.5"/><circle cx="9.5" cy="7.2" r="1.3"/>';

/**
 * @param {object} o
 *   id       unique prefix for ids in the page ("f3")
 *   state    empty | plan | flight | silent | gap | open-gap | go-around | diversion | no-plan
 *   now      minute since 19:00Z (use m("20:31"))
 *   compact  true: the tablet form regardless of width (gallery)
 *   debrief  true: the larger form in the debrief (spec 7.3, last line): level lines with their names, no Flight record button
 *   record   id of the Flight record sheet the button opens (default id + "-record"); false: no button
 *   cls      extra class on the root ("wp-app__line")
 */
/** The words without their tags; again until nothing is left to take out. */
function plain(html) { let was; do { was = html; html = html.replace(/<[^>]*>/g, ""); } while (html !== was); return html; }

export function strip(o) {
  const id = o.id || "p";
  const state = o.state || "flight";
  let now = o.now ?? m("20:31");
  const hasPlan = state !== "empty" && state !== "no-plan";
  const branch = state === "go-around" ? GA_PTS : state === "diversion" ? DIV_PTS : FLOWN_PTS;
  if (state === "go-around") now = o.now ?? m("22:06"); // level at 4,000 ft after the go-around: the whole bump shows behind the aircraft
  if (state === "diversion") now = o.now ?? m("22:10");
  if (state === "plan" || state === "empty") now = Math.min(o.now ?? m("19:31"), ACT.off - 0.1);
  if (state === "no-plan") now = o.now ?? m("20:31");
  const silentAt = state === "silent" ? (o.since ?? m("20:46")) : state === "open-gap" ? m("20:47") : null;
  const gap = state === "gap" ? [m("20:47"), o.gapEnd ?? m("20:49")] : state === "open-gap" ? [m("20:47"), now] : null;
  const flownEnd = silentAt != null ? silentAt : now;

  // stage
  let stage;
  if (state === "go-around") stage = "approach";
  else if (state === "diversion") stage = "cruise";
  else if (now < ACT.off) stage = "prepare";
  else if (now < ACT.to) stage = "taxi-out";
  else if (now < ACT.toc) stage = "climb";
  else if (now < ACT.tod) stage = "cruise";
  else if (now < ACT.app) stage = "descent";
  else if (now < ACT.ld) stage = "approach";
  else if (now < ACT.on) stage = "taxi-in";
  else stage = "on-stand";
  const si = ORDER.indexOf(stage);

  // marker times: actual where passed, else the estimate
  const est = EST[stage];
  const T = {};
  for (const k of ["off", "to", "toc", "tod", "ld", "on"]) {
    const passed = now >= ACT[k] && state !== "plan" && state !== "empty";
    T[k] = { passed, t: passed ? ACT[k] : (est[k] ?? PLAN[k]), plan: PLAN[k] };
  }
  if (o.late) for (const k of ["tod", "ld", "on"]) if (!T[k].passed) T[k].t += o.late; // minutes lost to a gap: the estimates move, the plan stays
  if (state === "go-around") { T.ld = { passed: false, t: 192.6, plan: PLAN.ld }; T.on = { passed: false, t: 201, plan: PLAN.on }; }
  if (state === "diversion") { T.ld = { passed: false, t: 211, plan: PLAN.ld }; T.on = { passed: false, t: 217, plan: PLAN.on }; }
  const t0 = PLAN.off, t1 = Math.max(PLAN.on, T.on.t);
  const xOf = (t) => 3 + ((t - t0) / (t1 - t0)) * 94;
  const X = (t) => f2(xOf(t)) + "%";
  const Y = (alt) => f2(yOf(alt)) + "%";
  const pathOf = (pts) => bent(pts).map((p, i) => (i ? "L" : "M") + f2(xOf(p[0]) * 10) + " " + f2(yOf(p[1]))).join("");

  const acAlt = at(branch, flownEnd), acX = state === "plan" || state === "empty" || flownEnd < ACT.off ? 1.3 : xOf(flownEnd);
  let pitch = 0, gear = false;
  if (stage === "prepare" || stage === "taxi-out" || stage === "taxi-in" || stage === "on-stand") gear = true;
  else if (stage === "climb") pitch = -11;
  else if (stage === "descent") pitch = 7;
  else if (stage === "approach") { pitch = state === "go-around" ? 0 : 3; gear = state !== "go-around"; }
  if (state === "diversion") pitch = 0;
  if (state === "no-plan") { pitch = 0; }

  let s = "";
  const sum = []; // the text alternative

  // --- time axis: a tick every 10 min, longer on the hour; words at the half hours under the plateau
  for (let t = Math.ceil(t0 / 10) * 10; t <= t1; t += 10) {
    const hour = t % 60 === 0, half = t % 30 === 0;
    s += `<line class="wp-profile__tick" x1="${X(t)}" x2="${X(t)}" y1="${GROUND}%" y2="${hour ? GROUND + 4.5 : half ? GROUND + 3.2 : GROUND + 2}%"/>`;
  }
  if (hasPlan || state === "no-plan") {
    const lo = hasPlan ? PLAN.toc + 6 : t0 + 30, hi = hasPlan ? (state === "diversion" ? 150 : Math.min(T.tod.t, PLAN.tod) - 6) : t1 - 10;
    for (let t = Math.ceil(lo / 30) * 30; t <= hi; t += 30) s += `<text class="wp-profile__hour" x="${X(t)}" y="${GROUND - 2.6}%" text-anchor="middle">${z(t)}</text>`;
  }

  // --- the debrief form names the levels (the strip itself stays bare)
  if (o.debrief) for (const [alt, name] of [[5000, "5,000 ft"], [10000, "FL100"], [20000, "FL200"], [30000, "FL300"], [38000, "FL380"]]) {
    s += `<line class="wp-profile__level" x1="0" x2="100%" y1="${Y(alt)}" y2="${Y(alt)}"/><text class="wp-profile__level-name" x="0.4%" y="${f2(yOf(alt) - 1.2)}%">${name}</text>`;
  }

  // --- the lines, in a box that stretches (1000 x 100 units = 100 % x 100 %)
  let g = "";
  if (state === "no-plan") {
    g += `<path class="wp-profile__plan wp-profile__plan--none" d="M${f2(xOf(now) * 10)} ${f2(yOf(acAlt))}H970"/>`;
  } else if (state === "empty") {
    g += `<path class="wp-profile__plan wp-profile__plan--none" d="M30 ${GROUND}H970"/>`;
  } else {
    g += `<path class="wp-profile__plan" d="${pathOf(PLAN_PTS)}"/>`;
  }
  if (state === "diversion") g += `<path class="wp-profile__plan wp-profile__plan--divert" d="${pathOf(from(DIV_PTS, now))}"/>`;
  if (now > ACT.off && state !== "plan" && state !== "empty") {
    const segs = gap ? [upTo(branch, gap[0]), state === "gap" ? from(upTo(branch, now), gap[1]) : null].filter(Boolean) : [upTo(branch, flownEnd)];
    for (const seg of segs) {
      if (seg.length < 2) continue;
      g += `<path class="wp-profile__flown-fill" d="${pathOf(seg)}V${GROUND}H${f2(xOf(seg[0][0]) * 10)}Z"/>`;
      g += `<path class="wp-profile__flown" d="${pathOf(seg)}"/>`;
    }
    if (gap) {
      const a = xOf(gap[0]) * 10, b = xOf(gap[1]) * 10, ya = yOf(at(branch, gap[0]));
      g += `<path class="wp-profile__gap" fill="url(#${id}-hatch)" d="M${f2(a)} ${f2(ya)}H${f2(b)}V${GROUND}H${f2(a)}Z"/>`;
    }
  }
  s += `<svg class="wp-profile__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">${g}</svg>`;
  s += `<line class="wp-profile__ground" x1="0" x2="100%" y1="${GROUND}%" y2="${GROUND}%"/>`;

  // --- a diversion keeps the planned destination on the horizon, greyed
  if (state === "diversion") {
    s += `<svg class="wp-profile__ghost" x="${X(PLAN.ld)}" y="${GROUND}%" width="1" height="1" overflow="visible"><svg x="-56" y="-27" width="112" height="27" viewBox="0 12 400 108" preserveAspectRatio="xMidYMax meet"><use href="#sky-frankfurt"/></svg></svg><text class="wp-profile__ghost-name" x="${X(PLAN.ld)}" y="26" text-anchor="middle"><tspan class="wp-profile__ghost-code">EDDF</tspan> planned</text>`;
    sum.push("Planned destination EDDF Frankfurt am Main, not landed.");
  }

  // --- stage names under their part (HTML could not be placed without style attributes)
  if (hasPlan) {
    let parts = [["taxi-out", T.off.t, T.to.t], ["climb", T.to.t, T.toc.t], ["cruise", T.toc.t, T.tod.t], ["descent", T.tod.t, T.ld.t - 10], ["approach", T.ld.t - 10, T.ld.t], ["taxi-in", T.ld.t, T.on.t]];
    let curIndex = parts.findIndex((p) => p[0] === stage);
    // the side paths keep every part already flown and add the new ones after it
    if (state === "go-around") { parts = [["taxi-out", 42, 55], ["climb", 55, 76], ["cruise", 76, 156], ["descent", 156, 171], ["approach", 171, 192.6], ["taxi-in", 192.6, 201]]; curIndex = 4; }
    if (state === "diversion") { parts = [["taxi-out", 42, 55], ["climb", 55, 76], ["cruise", 76, 156], ["descent", 156, 171], ["approach", 171, 178, true], ["climb", 178, 188, true], ["cruise", 188, 197, true], ["descent", 197, 204, true], ["approach", 204, 211, true], ["taxi-in", 211, 217]]; curIndex = 6; }
    parts.forEach(([key, a, b, forceTight], i) => {
      const st = STAGES.find((x) => x.key === key);
      let c = (xOf(a) + xOf(b)) / 2;
      const stt = i === curIndex ? "current" : i < curIndex || (curIndex < 0 && si > 6) ? "done" : "upcoming";
      const tight = st.tight || forceTight || (key === "descent" && parts[curIndex] && parts[curIndex][0] === "approach" && i === curIndex - 1);
      if (stt === "current" && key === "approach" && state !== "diversion") c -= 2.6; // keep clear of Taxi in
      if (stt === "current" && state === "diversion") c -= 0.9;
      const half = (16 + 4 + st.w) / 2;
      s += `<svg class="wp-profile__stage" data-state="${stt}"${tight ? ' data-fit="tight"' : ""} x="${f2(c)}%" y="${GROUND + 9.5}%" width="1" height="1" overflow="visible"><svg class="wp-icon wp-profile__pict" x="${-half}" y="-8" width="16" height="16"><use href="#i-stage-${st.key}"/></svg><svg class="wp-icon wp-profile__pict wp-profile__pict--alone" x="-8" y="-8" width="16" height="16"><use href="#i-stage-${st.key}"/></svg><text class="wp-profile__stage-name" x="${-half + 20}" y="4.5">${st.name}</text></svg>`;
    });
  }

  // --- markers: hollow = planned, filled = actual; one label each, in the band above the profile
  const MARK = [
    { k: "to", name: "Take-off", anchor: "end", alt: 0 },
    { k: "toc", name: "Top of climb", anchor: "start", alt: 36000 },
    { k: "tod", name: "Top of descent", anchor: "end", alt: 38000 },
    { k: "ld", name: "Landing", anchor: "end", alt: 0 },
  ];
  const nextKey = ["off", "to", "toc", "tod", "ld", "on"].find((k) => !T[k].passed);
  const word = (k) => {
    const e = T[k];
    if (e.passed) return late(e.t, e.plan);
    if (state === "plan" || stage === "prepare") return "plan";
    if (k === nextKey && e.t - now < 100) return "in " + dur(e.t - now);
    const d = Math.round(e.t - e.plan);
    return d === 0 ? (est.word || "estimate") : "estimate, " + late(e.t, e.plan);
  };
  if (hasPlan) {
    for (const k of ["off", "on"]) {
      s += `<circle class="wp-profile__dot wp-profile__dot--plan" cx="${X(PLAN[k])}" cy="${GROUND}%" r="3.5"/>`;
      if (T[k].passed) s += `<circle class="wp-profile__dot wp-profile__dot--actual" cx="${X(T[k].t)}" cy="${GROUND}%" r="3.5"/>`;
    }
    for (const mk of MARK) {
      const e = T[mk.k];
      const lx = xOf(e.t) + (mk.anchor === "end" ? -0.5 : 0.5);
      const isNext = mk.k === nextKey || (nextKey === "off" && mk.k === "to") || (nextKey === "on" && mk.k === "ld");
      const w = word(mk.k);
      const pd = mk.k === "ld" && state === "diversion";
      const label = mk.name;
      const dotY = e.passed || mk.alt === 0 ? Y(mk.alt) : Y(mk.alt);
      s += `<g class="wp-profile__marker" data-passed="${e.passed}"${isNext ? " data-next" : ""} data-probe="${mk.name}: plan ${z(e.plan)}${e.passed ? ", actual " + z(e.t) + ", " + late(e.t, e.plan) : ", now expected " + z(e.t)}">`;
      s += `<line class="wp-profile__leader" x1="${X(e.t)}" x2="${X(e.t)}" y1="30" y2="${mk.alt === 0 ? "38" : dotY}"${pd ? " hidden" : ""}/>`;
      if (!pd) s += `<circle class="wp-profile__dot wp-profile__dot--plan" cx="${X(e.plan)}" cy="${Y(at(PLAN_PTS, e.plan))}" r="3.5"/>`;
      if (e.passed) s += `<circle class="wp-profile__dot wp-profile__dot--actual" cx="${X(e.t)}" cy="${Y(at(branch, e.t))}" r="3.5"/>`;
      else if (Math.round(e.t) !== e.plan) s += `<circle class="wp-profile__dot wp-profile__dot--est" cx="${X(e.t)}" cy="${Y(mk.alt)}" r="2"/>`;
      s += `<text class="wp-profile__label" x="${f2(lx)}%" y="13" text-anchor="${mk.anchor}"><tspan class="wp-profile__event">${label}</tspan> <tspan class="wp-profile__time">${z(e.t)}</tspan></text>`;
      s += `<text class="wp-profile__delta" x="${f2(lx)}%" y="26" text-anchor="${mk.anchor}">${w}</text>`;
      s += `<circle class="wp-profile__hit" cx="${X(e.t)}" cy="${dotY}" r="12"/>`;
      s += `</g>`;
      sum.push(`${label} ${z(e.t)}, ${w}.`);
    }
  }

  // --- side-path marks: an event dot on the line, the words where the sky is free
  if (state === "go-around") {
    s += `<circle class="wp-profile__dot wp-profile__dot--actual" cx="${X(178)}" cy="${Y(150)}" r="3.5"/>`;
    s += `<line class="wp-profile__leader" x1="${X(178)}" x2="${X(178)}" y1="47%" y2="${Y(150)}"/>`;
    s += `<text class="wp-profile__mark" x="${f2(xOf(178) + 0.7)}%" y="45%" text-anchor="start"><tspan class="wp-profile__event">Go-around</tspan> <tspan class="wp-profile__time">21:58Z</tspan></text>`;
    sum.push("Go-around 21:58Z.");
  }
  if (state === "diversion") {
    s += `<circle class="wp-profile__dot wp-profile__dot--actual" cx="${X(178)}" cy="${Y(150)}" r="3.5"/><circle class="wp-profile__dot wp-profile__dot--actual" cx="${X(183)}" cy="${Y(4000)}" r="3.5"/>`;
    s += `<text class="wp-profile__mark" x="${f2(xOf(ACT.tod) - 2)}%" y="49%" text-anchor="end"><tspan class="wp-profile__event">Go-around</tspan> <tspan class="wp-profile__time">21:58Z</tspan></text>`;
    s += `<text class="wp-profile__mark" x="${f2(xOf(ACT.tod) - 2)}%" y="60%" text-anchor="end"><tspan class="wp-profile__event">Diverted</tspan> <tspan class="wp-profile__time">22:03Z</tspan></text>`;
    sum.push("Go-around 21:58Z. Diverted to EDDK Cologne Bonn 22:03Z.");
  }
  if (gap) {
    const txt = state === "gap" ? `Not recorded 20:47Z to ${z(gap[1])}` : "Not recorded since 20:47Z";
    s += `<text class="wp-profile__mark" x="${f2(xOf(gap[0]) - 0.6)}%" y="${GROUND - 24}%" text-anchor="end">${txt}</text>`;
    sum.push(txt + ".");
  }
  if (state === "empty") s += `<text class="wp-profile__mark" x="50%" y="${GROUND - 14}%" text-anchor="middle">${o.noPlan ? "No plan: the line draws itself as you fly" : "The profile draws here when wayPoint picks up the plan"}</text>`;
  if (state === "no-plan") s += `<text class="wp-profile__mark" x="${f2(xOf(now) + 12)}%" y="${f2(yOf(acAlt) - 5)}%" text-anchor="start">No plan: the line draws itself as you fly</text>`;

  // --- the aircraft, and what is next beside it
  const onGround = gear && acAlt < 50;
  s += `<svg class="wp-profile__aircraft"${silentAt != null ? ' data-state="stale"' : ""} x="${f2(acX)}%" y="${Y(acAlt)}" width="1" height="1" overflow="visible"><g transform="${onGround ? "translate(0 -8.9)" : "rotate(" + pitch + ")"}">${AIRCRAFT}${gear ? GEAR : ""}</g></svg>`;
  let next = null;
  if (state === "open-gap") next = null;
  else if (silentAt != null) next = ["end", `<tspan class="wp-profile__next-k">Last seen</tspan> <tspan class="wp-profile__next-v">${z(silentAt)}</tspan>`];
  else if (state === "go-around") next = ["start", `<tspan class="wp-profile__next-k">Next</tspan> <tspan class="wp-profile__next-v">runway 25L</tspan>`, xOf(178) + 0.7, 56];
  else if (state === "diversion") next = ["end", `<tspan class="wp-profile__next-k">Next</tspan> <tspan class="wp-profile__next-v">EDDK</tspan>, 46 nm, 12 min`, 96.5, 37];
  else if (state === "no-plan") next = ["start", `<tspan class="wp-profile__next-v">FL360</tspan>, 36 min in the air`];
  else if (stage === "taxi-out") next = ["end", `<tspan class="wp-profile__next-k">Next</tspan> <tspan class="wp-profile__next-v">runway 27</tspan>`, xOf(T.to.t) - 0.9, 52];
  else if (stage === "approach") next = ["end", `<tspan class="wp-profile__next-k">Next</tspan> <tspan class="wp-profile__next-v">runway 25L</tspan>, ${(Math.max(0.2, (ACT.ld - now) * 2.33)).toFixed(1)} nm`, 96.5, 38];
  else if (stage === "climb" || stage === "cruise" || stage === "descent") {
    const w = WPTS.find((p) => p[1] > now + 0.3);
    if (w) { const dt = w[1] - now; next = [stage === "descent" ? "end" : "start", `<tspan class="wp-profile__next-k">Next</tspan> <tspan class="wp-profile__next-v">${w[0]}</tspan>, ${Math.round(dt * GS(now))} nm, ${Math.max(1, Math.round(dt))} min`]; }
  }
  if (o.next) next = [next ? next[0] : "start", o.next, next && next[2], next && next[3]];
  if (next) {
    const nx = next[2] ?? acX + (next[0] === "end" ? -2.4 : 2.4), ny = next[3] ?? Math.min(yOf(acAlt) + 15, GROUND - 21);
    s += `<text class="wp-profile__next" x="${f2(nx)}%" y="${f2(ny)}%" text-anchor="${next[0]}">${next[1]}</text>`;
    sum.push(plain(next[1]) + ".");
  }

  // --- the probe (hover, tap or arrow keys): screens.js moves it
  s += `<g class="wp-profile__probe" hidden><line class="wp-profile__probe-line" x1="0" x2="0" y1="24%" y2="${GROUND}%"/><circle class="wp-profile__probe-dot" cx="0" cy="0" r="3"/><text class="wp-profile__probe-text" x="0" y="${GROUND - 4}%" text-anchor="start"></text></g>`;

  // data for the probe: minute,altitude,planned fuel
  const shown = state === "empty" ? [] : state === "no-plan" ? upTo(FLOWN_PTS, now) : state === "plan" ? PLAN_PTS : [...upTo(branch, flownEnd), ...from(state === "diversion" ? DIV_PTS : state === "go-around" ? GA_PTS : PLAN_PTS, Math.max(flownEnd, now) + 0.01)];
  const data = shown.map((p) => `${f2(p[0])},${Math.round(p[1])},${hasPlan ? Math.round(at(FUEL, p[0]) / 10) * 10 : ""}`).join(";");

  const hatch = gap ? `<defs><pattern id="${id}-hatch" patternUnits="userSpaceOnUse" width="6" height="6" patternTransform="rotate(45)"><line class="wp-profile__hatch" x1="0" y1="0" x2="0" y2="6"/></pattern></defs>` : "";
  const stars = [[6, 9], [19, 30], [31, 7], [47, 26], [58, 11], [69, 29], [83, 8], [94, 22]].map((p) => `<circle class="wp-profile__star" cx="${p[0]}%" cy="${p[1]}%" r="0.8"/>`).join("");

  // --- caps
  const depBlock = !hasPlan ? (state === "no-plan" ? ["Off blocks", z(ACT.off), "recorded"] : ["Prepare", "", "since 19:06Z"])
    : T.off.passed ? ["Off blocks", z(T.off.t), late(T.off.t, PLAN.off)] : ["Off blocks", z(PLAN.off), stage === "prepare" && state === "flight" || state === "plan" ? "plan, in " + dur(PLAN.off - now) : "plan"];
  const arrCode = state === "diversion" ? ["EDDK", "Cologne Bonn", "cologne"] : ["EDDF", "Frankfurt am Main", "frankfurt"];
  const arrBlock = !hasPlan ? null : T.on.passed ? ["On blocks", z(T.on.t), late(T.on.t, PLAN.on)] : ["On blocks", z(T.on.t), word("on")];
  if (hasPlan) { sum.unshift(`${depBlock[0]} ${depBlock[1]}, ${depBlock[2]}.`); sum.push(`${arrBlock[0]} ${arrBlock[1]}, ${arrBlock[2]}.`); }
  const cap = (side, code, name, sky, block, cur) =>
    `<div class="wp-profile__cap wp-profile__cap--${side}"${cur ? ' data-current' : ""}>` +
    `<div class="wp-profile__art" aria-hidden="true"><svg class="wp-skyline" viewBox="0 0 400 120" preserveAspectRatio="xMaxYMax slice" focusable="false"><use href="#sky-${sky}"/></svg></div>` +
    `<span class="wp-anchor"><button type="button" class="wp-profile__airport" aria-expanded="false" aria-controls="${id}-cap-${side}"><span class="wp-airport"><span class="wp-airport__code">${code}</span><span class="wp-airport__name">${name}</span></span></button>` +
    `<span class="wp-popover" role="dialog" aria-label="${code} ${name}" id="${id}-cap-${side}"${side === "arr" ? ' data-align="end"' : ""} hidden><span class="wp-popover__title">${code} · ${name}</span><span class="wp-popover__body">${CARD[code] || ""}</span></span></span>` +
    (block ? `<p class="wp-profile__block"><span class="wp-profile__block-line"><span class="wp-profile__block-name">${block[0]}</span> <span class="wp-profile__block-time">${block[1]}</span></span><span class="wp-profile__block-delta">${block[2]}</span></p>` : "") +
    `</div>`;
  const CARD = {
    LBSF: "Elevation 1,742 ft. Runway 09 and 27, 3,600 m. Local time is Zulu plus 2 h.",
    EDDF: "Elevation 364 ft. Runways 07L and 25R, 07C and 25C, 07R and 25L, 18. Local time is Zulu plus 1 h.",
    EDDK: "Elevation 302 ft. Runways 14L and 32R, 14R and 32L, 06 and 24. Local time is Zulu plus 1 h.",
  };
  const emptyCap = `<div class="wp-profile__cap wp-profile__cap--arr wp-profile__cap--empty"><p class="wp-profile__cap-empty"><span class="wp-profile__block-name">Arrival</span><span class="wp-profile__block-delta">shown after landing</span></p></div>`;
  const rec = o.record === false || o.debrief ? "" : `<button type="button" class="wp-button wp-button--ghost wp-button--icon wp-button--sm wp-profile__record" data-opens="${o.record || id + "-record"}" aria-haspopup="dialog" aria-label="Flight record"><svg class="wp-icon" aria-hidden="true"><use href="#i-stages"/></svg></button>`;

  const cls = ["wp-profile", o.cls, o.compact ? "wp-profile--compact" : "", o.debrief ? "wp-profile--debrief" : ""].filter(Boolean).join(" ");
  const lead = { empty: "No plan yet.", plan: "Plan picked up. Parked at LBSF.", "no-plan": "No plan. The line draws itself from the flight.", "go-around": "Second approach to EDDF after a go-around.", diversion: "Diverting to EDDK Cologne Bonn." }[state] || ({ prepare: "Parked at LBSF.", "taxi-out": "Taxi out at LBSF.", climb: "Climbing.", cruise: "In cruise.", descent: "Descending.", approach: "On approach to EDDF.", "taxi-in": "Taxi in at EDDF.", "on-stand": "On stand at EDDF." }[stage]);
  return (
    `<section class="${cls}" data-stage="${stage}" data-state="${state}" aria-label="Flight profile">` +
    cap("dep", "LBSF", "Vasil Levski", "sofia", depBlock, stage === "prepare") +
    `<div class="wp-profile__chart">` +
    `<p class="wp-visually-hidden" id="${id}-profile-sum">${o.noPlan ? "No plan. The line draws itself from the flight." : lead} ${sum.join(" ")}</p>` +
    `<svg class="wp-profile__svg" role="img" aria-labelledby="${id}-profile-sum" tabindex="0" focusable="true" width="100%" height="100%" data-t0="${t0}" data-t1="${t1}" data-points="${data}">${hatch}${stars}${s}</svg>` +
    `</div>` +
    (state === "no-plan" || o.noPlan ? emptyCap : cap("arr", arrCode[0], arrCode[1], arrCode[2], arrBlock, stage === "on-stand")) +
    rec +
    `</section>`
  );
}

export { m, z, PLAN_PTS, FLOWN_PTS, GA_PTS, FUEL };
export const GEOMETRY = { GROUND, TOP, CEIL, LOW, LOW_SHARE };

if (process.argv[1] && process.argv[1].endsWith("profile-strip.mjs")) {
  const [state = "flight", now, id] = process.argv.slice(2).filter((a) => !a.startsWith("--"));
  console.log(strip({ state, now: now ? m(now) : undefined, id: id || "p", compact: process.argv.includes("--compact"), debrief: process.argv.includes("--debrief") }));
}
