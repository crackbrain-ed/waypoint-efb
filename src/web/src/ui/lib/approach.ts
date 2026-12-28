// The geometry of the approach's four lanes on one distance axis: x in percent from 10 nm to the touchdown point,
// y in percent of the drawing. A missing value breaks a line; it is never drawn as zero.
// It has no words of its own: they come with the approach.

export interface ApproachPoint {
  distanceNm: number;
  heightFt: number | null;
  speedKt: number | null;
  sinkFpm: number | null;
  flaps: number | null;
  gearDown: boolean | null;
}
export interface ApproachGate<R extends string = string> { feet: number; checks: { id: string; ok: boolean | null; reason: R | null }[] }
/** What a recorded approach is drawn from; `R` are the reasons why something can't be told. */
export interface FlownApproach<R extends string = string> {
  approach?: { points: ApproachPoint[]; touchdownRateFpm: number | null; reason: R | null; flapsReason?: R | null; gearReason?: R | null } | null;
  gates: ApproachGate<R>[];
  metrics: Record<string, { value: number | null }>;
  limits?: { speedChangeKt: number } | null;
}
export interface ApproachWords<R extends string = string, D extends FlownApproach<R> = FlownApproach<R>> {
  label: string;
  lanes: { path: string; speed: string; sink: string; configuration: string };
  /** A number as it is written, and with its unit. */
  number: (value: number) => string;
  ft: (number: string) => string;
  kt: (number: string) => string;
  fpm: (number: string) => string;
  nm: (number: string) => string;
  touchdown: string;
  /** Behind the rate at the touchdown. */
  atTouchdown: string;
  flaps: (position: number) => string;
  /** How the speed goes at a gate, by the check and the change. */
  trend: { steady: string; notSteady: string; slowing: string; speeding: string };
  /** Against the glide path at a gate; null where it was not judged. */
  path: (d: D, gate: D['gates'][number]) => string | null;
  noPath: (reason: R | null) => string;
  cantTell: (reason: R | null) => string;
  cantTellOf: (what: 'flaps' | 'gear', reason: R) => string;
}

export const FROM_NM = 10;
/** A flap segment narrower than this, in percent, has no room for its name. */
const NAMED_FROM = 15;

/** Each lane's lowest and highest y, and where its title stands: the highest scale figure stays clear of the title. */
const PATH = { zero: 35, top: 16, title: 11 };
const SPEED = { zero: 57, top: 48, title: 46 };
const SINK = { zero: 82, top: 71, title: 70 };
const CONFIG = 89;

export interface Text { x: number; y: number; text: string; dy?: number; anchor?: string }
/** `lane` and `gate` say what it is about, for where it can't stand beside its place. */
export interface Mark extends Text { dx?: number; num?: string; quiet?: boolean; lane: string; gate?: string }
export interface ApproachDrawing {
  label: string;
  axis: number[];
  grid: number[];
  /** Paths in a box 1000 wide and 100 high; empty where there is nothing to draw. */
  area: string;
  height: string;
  speed: string;
  sink: string;
  /** The same three lines in percent, null where one breaks. */
  lines: Record<'height' | 'speed' | 'sink', ({ x: number; y: number } | null)[]>;
  ticks: Text[];
  lanes: Text[];
  dots: { x: number; y: number; gate: boolean }[];
  notes: Mark[];
  segments: { x: number; width: number; name: string | null }[];
  gear: { x: number; y: number } | null;
  gates: { x: number; label: string }[];
}

/** How far along the axis a distance stands, in percent from 10 nm to the runway. */
export const across = (distanceNm: number) => Math.min(100, Math.max(0, ((FROM_NM - distanceNm) / FROM_NM) * 100));
const round = (n: number) => Math.round(n * 100) / 100;
const up = (value: number, step: number) => Math.ceil(value / step) * step;

type Key = 'heightFt' | 'speedKt' | 'sinkFpm';

/** The runs of points that have a value, broken wherever one hasn't. */
function runs(points: ApproachPoint[], key: Key, y: (value: number) => number): [number, number][][] {
  const found: [number, number][][] = [[]];
  for (const point of points) {
    const value = point[key];
    if (value === null) found.push([]);
    else found.at(-1)!.push([round(across(point.distanceNm) * 10), round(y(value))]);
  }
  return found.filter((run) => run.length > 0);
}

const spots = (found: [number, number][][]) => found.flatMap((run) => [null, ...run.map(([x, y]) => ({ x: round(x / 10), y }))]);
const line = (found: [number, number][][]) => found.map((run) => `M${run.map(([x, y]) => `${x} ${y}`).join('L')}`).join('');

export function drawApproach<R extends string, D extends FlownApproach<R>>(d: D, words: ApproachWords<R, D>): ApproachDrawing {
  const approach: NonNullable<FlownApproach<R>['approach']> = d.approach ?? { points: [], touchdownRateFpm: null, reason: null };
  const points = approach.points;
  const known = (key: Key) => points.flatMap((p) => (p[key] === null ? [] : [p[key]]));
  const heights = known('heightFt'), speeds = known('speedKt'), sinks = known('sinkFpm');
  const notes: Mark[] = [];
  const ticks: Text[] = [];
  const axis: number[] = [];
  const grid: number[] = [];
  const cantTell = (lane: { title: number }, name: string, reason: R | null) =>
    notes.push({ x: 11, y: lane.title, dx: 8, dy: 4, text: words.cantTell(reason), quiet: true, lane: name });

  const highest = up(Math.max(1000, ...heights), 1000);
  const heightY = (ft: number) => PATH.zero - (Math.max(0, ft) / highest) * (PATH.zero - PATH.top);
  if (heights.length > 0) {
    axis.push(PATH.zero);
    for (let ft = 1000; ft <= highest; ft += 1000) {
      grid.push(round(heightY(ft)));
      ticks.push({ x: 0.4, y: round(heightY(ft)), dy: -4, text: words.ft(words.number(ft)) });
    }
  } else cantTell(PATH, words.lanes.path, approach.reason);

  const slowest = Math.floor(Math.min(...speeds, 1000) / 20) * 20;
  const fastest = Math.max(slowest + 20, up(Math.max(...speeds, 0), 20));
  const speedY = (kt: number) => SPEED.zero - ((kt - slowest) / (fastest - slowest)) * (SPEED.zero - SPEED.top);
  if (speeds.length > 0) {
    for (const kt of [slowest, fastest]) {
      grid.push(round(speedY(kt)));
      ticks.push({ x: 0.4, y: round(speedY(kt)), dy: -4, text: words.kt(`${kt}`) });
    }
  } else cantTell(SPEED, words.lanes.speed, approach.reason);

  const steepest = up(Math.max(1000, ...sinks), 500);
  const sinkY = (fpm: number) => SINK.zero - (Math.max(0, fpm) / steepest) * (SINK.zero - SINK.top);
  if (sinks.length > 0) {
    axis.push(SINK.zero);
    for (const fpm of [steepest / 2, steepest]) {
      grid.push(round(sinkY(fpm)));
      ticks.push({ x: 0.4, y: round(sinkY(fpm)), dy: -4, text: words.fpm(words.number(fpm)) });
    }
  } else cantTell(SINK, words.lanes.sink, approach.reason);

  // The core sends none for a handle or gear that never moved all flight, with the reason.
  const flaps = points.map((p) => p.flaps);
  const gearDown = points.map((p) => p.gearDown);

  const segments: ApproachDrawing['segments'] = [];
  for (let i = 0; i < points.length;) {
    const position = flaps[i];
    let next = i + 1;
    while (next < points.length && flaps[next] === position) next++;
    if (position !== null) {
      const x = across(points[i].distanceNm);
      const width = across(points[Math.min(next, points.length - 1)].distanceNm) - x;
      segments.push({ x: round(x), width: round(width), name: width >= NAMED_FROM ? words.flaps(position) : null });
    }
    i = next;
  }
  const down = gearDown.indexOf(true);
  const gear = down < 0 ? null : { x: round(across(points[down].distanceNm)), y: CONFIG };
  if (flaps.every((f) => f === null) && gearDown.every((g) => g === null)) {
    cantTell({ title: CONFIG + 3 }, words.lanes.configuration, approach.reason ?? approach.flapsReason ?? approach.gearReason ?? null);
  } else {
    // One of the two is missing: said beside the lane's title, clear of what the other draws.
    const [name, reason] = approach.flapsReason ? ['flaps' as const, approach.flapsReason] : ['gear' as const, approach.gearReason];
    if (reason) notes.push({ x: 11, y: CONFIG, dx: 8, dy: -10, text: words.cantTellOf(name, reason), quiet: true, lane: words.lanes.configuration });
  }

  const dots: ApproachDrawing['dots'] = [];
  const gates: ApproachDrawing['gates'] = [];
  const label = (gate: D['gates'][number]) => words.ft(words.number(gate.feet));
  const marks = d.gates.flatMap((gate: D['gates'][number]) => {
    const at = points.findIndex((p, i) => p.heightFt !== null && p.heightFt <= gate.feet
      && points.slice(0, i).some((before) => before.heightFt !== null && before.heightFt > gate.feet));
    if (at < 0) return [];
    const x = round(across(points[at].distanceNm));
    gates.push({ x, label: label(gate) });
    return [{ gate, point: points[at], x }];
  });
  // Each note leans away from the next gate's, so the two don't meet.
  const beside = (i: number) => ({ dx: i === 0 ? -8 : 8, anchor: i === 0 ? 'end' : 'start' });

  const judged = (gate: ApproachGate<R>, id: string) => gate.checks.find((c) => c.id === id)!;
  const pathTold = d.gates.some((g) => judged(g, 'path').ok !== null);
  if (heights.length > 0 && !pathTold && d.gates.length > 0) {
    notes.push({ x: 11, y: PATH.title, dx: 8, dy: 4, text: words.noPath(judged(d.gates[0], 'path').reason), quiet: true, lane: words.lanes.path });
  }
  marks.forEach(({ gate, x }, i) => {
    const y = round(heightY(gate.feet));
    dots.push({ x, y, gate: true });
    const said = words.path(d, gate);
    // At the first gate the path still comes down from the left: under it there is room.
    if (said) notes.push({ x, y, dy: i === 0 ? 16 : -8, ...beside(i), text: said.charAt(0).toLowerCase() + said.slice(1), lane: words.lanes.path, gate: label(gate) });
  });
  marks.forEach(({ gate, point, x }, i) => {
    if (point.speedKt === null) return;
    const y = round(speedY(point.speedKt));
    dots.push({ x, y, gate: false });
    const speed = d.metrics[`gate${gate.feet}.speed`]?.value;
    const change = d.metrics[`gate${gate.feet}.speedChange`]?.value ?? 0;
    const ok = judged(gate, 'speed').ok;
    if (speed === null || speed === undefined || ok === null) return;
    const trend = ok ? words.trend.steady : Math.abs(change) <= d.limits!.speedChangeKt ? words.trend.notSteady
      : change < 0 ? words.trend.slowing : words.trend.speeding;
    notes.push({ x, y, dy: i === 0 ? -8 : 16, ...beside(i), num: words.kt(words.number(speed)), text: `, ${trend}`, lane: words.lanes.speed, gate: label(gate) });
  });
  marks.forEach(({ gate, point, x }, i) => {
    if (point.sinkFpm === null) return;
    const y = round(sinkY(point.sinkFpm));
    dots.push({ x, y, gate: false });
    const sink = d.metrics[`gate${gate.feet}.sink`]?.value;
    if (sink !== null && sink !== undefined) notes.push({ x, y, dy: 16, ...beside(i), num: words.number(sink), text: '', lane: words.lanes.sink, gate: label(gate) });
  });
  const rate = approach.touchdownRateFpm;
  if (rate !== null && sinks.length > 0) {
    notes.push({ x: 100, y: round(sinkY(rate)), dx: -8, dy: 14, anchor: 'end', num: words.number(rate), text: ` ${words.atTouchdown}`, lane: words.lanes.sink });
  }

  for (const nm of [10, 8, 6, 4, 2]) {
    ticks.push({ x: round(across(nm)), y: CONFIG + 6, dy: 16, anchor: nm === FROM_NM ? 'start' : 'middle', text: words.nm(`${nm}`) });
  }
  ticks.push({ x: 100, y: CONFIG + 6, dy: 16, anchor: 'end', text: words.touchdown });

  const flown = runs(points, 'heightFt', heightY), speed = runs(points, 'speedKt', speedY), sink = runs(points, 'sinkFpm', sinkY);
  return {
    label: words.label,
    axis,
    grid,
    area: flown.map((run) => `M${run[0][0]} ${PATH.zero}${run.map(([x, y]) => `L${x} ${y}`).join('')}V${PATH.zero}Z`).join(''),
    height: line(flown),
    speed: line(speed),
    sink: line(sink),
    lines: { height: spots(flown), speed: spots(speed), sink: spots(sink) },
    ticks,
    lanes: [
      { x: 0.4, y: PATH.title, dy: -16, text: words.lanes.path },
      { x: 0.4, y: SPEED.title, dy: -16, text: words.lanes.speed },
      { x: 0.4, y: SINK.title, dy: -16, text: words.lanes.sink },
      { x: 0.4, y: CONFIG, dy: -10, text: words.lanes.configuration },
    ],
    dots,
    notes,
    segments,
    gear,
    gates,
  };
}

// ---- Several approaches on one axis: how far off a 3 degree path and how much faster than at the touchdown each was, and
// where the flaps and the gear went. What was not recorded stays null.

/** An approach as the core gives it. */
export interface Flown { touchdownSpeedKt: number | null; points: readonly ApproachPoint[] }
/** One value of a lane. */
export interface LanePoint { nm: number; value: number | null }

/** Feet a 3 degree path climbs in a nautical mile. */
export const FT_PER_NM = Math.tan((3 * Math.PI) / 180) * 6076.12;
/** Where a gate at this height stands on that path. */
export const gateNm = (feet: number) => feet / FT_PER_NM;

/** Feet over the path, to the touchdown point; below it is negative. */
export const offPath = (p: ApproachPoint) => (p.heightFt === null ? null : p.heightFt - p.distanceNm * FT_PER_NM);
export const pathOf = (a: Pick<Flown, 'points'>): LanePoint[] => a.points.map((p) => ({ nm: p.distanceNm, value: offPath(p) }));

/** Knots over the pilot's own touchdown speed, which is 0 at the runway by its meaning. Without that speed there is nothing to hold the others against: no points. */
export function speedOf({ touchdownSpeedKt: own, points }: Flown): LanePoint[] {
  if (own === null || !points.some((p) => p.speedKt !== null)) return [];
  return [...points.filter((p) => p.distanceNm > 0).map((p) => ({ nm: p.distanceNm, value: p.speedKt === null ? null : p.speedKt - own })), { nm: 0, value: 0 }];
}

/** How far off the path it was at a gate: where it goes below that height for good, not where it was level at it. Null when no point is near enough to tell. */
export function atGate({ points }: Pick<Flown, 'points'>, feet: number): { nm: number; off: number } | null {
  const last = points.filter((p) => p.heightFt !== null && p.heightFt >= feet).at(-1);
  return last && Math.abs(last.heightFt! - feet) <= feet / 10 ? { nm: last.distanceNm, off: offPath(last)! } : null;
}

/** From so many approaches on, what is usual of them is told. Of fewer each is drawn by itself. */
export const USUAL_FROM = 10;
/** So many approaches make the usual; of as many two values fall away at each end, of fewer one. */
const USUAL_WINDOW = 20;
/** Where the approaches usually are at a distance; null where too few of them have a value. */
export interface UsualPoint { nm: number; usual: { from: number; to: number } | null }
/** The usual of several lines at each of their points. Null where they are too few for one that can be drawn. */
export function usualOf(lines: readonly (readonly LanePoint[])[]): UsualPoint[] | null {
  if (lines.length < USUAL_FROM) return null;
  const at = new Map<number, number[]>();
  for (const line of lines) for (const { nm, value } of line) { const values = at.get(nm) ?? []; at.set(nm, values); if (value !== null) values.push(value); }
  const found = [...at].sort(([a], [b]) => b - a).map(([nm, values]): UsualPoint => {
    if (values.length < USUAL_FROM) return { nm, usual: null };
    const sorted = [...values].sort((a, b) => a - b), drop = values.length < USUAL_WINDOW ? 1 : 2;
    return { nm, usual: { from: sorted[drop], to: sorted.at(-1 - drop)! } };
  });
  return found.some((p, i) => p.usual && found[i + 1]?.usual) ? found : null;
}

/** `x` and `width` in percent of the axis. */
export interface Segment { x: number; width: number; position: number }

/** Where the flap handle stood, from the first point that tells it. */
export function flapSegments(points: readonly ApproachPoint[]): Segment[] {
  const found: Segment[] = [];
  points.forEach((p, i) => {
    if (p.flaps === null) return;
    const x = across(p.distanceNm), end = across(points[Math.min(i + 1, points.length - 1)].distanceNm);
    const last = found.at(-1);
    if (last && last.position === p.flaps && Math.abs(last.x + last.width - x) < 0.01) last.width = end - last.x;
    else found.push({ x, width: end - x, position: p.flaps });
  });
  return found.filter((s) => s.width > 0).map((s) => ({ ...s, x: round(s.x), width: round(s.width) }));
}

/** The distance at which `told` turned true and stayed so; null when it never did, or was true from the first point. */
function since(points: readonly ApproachPoint[], value: (p: ApproachPoint) => boolean | null): number | null {
  let from: number | null = null, before: boolean | null = null;
  for (const p of points) {
    const now = value(p);
    // A change inside a gap was not seen: its distance is not told.
    if (now === null) { before = null; continue; }
    if (now && before === false) from = p.distanceNm;
    if (!now || before === null) from = null;
    before = now;
  }
  return from;
}

export const gearAt = (a: Pick<Flown, 'points'>) => since(a.points, (p) => p.gearDown);
/** Where the flaps reached the position of the landing. */
export function flapsAt(a: Pick<Flown, 'points'>): number | null {
  const last = a.points.filter((p) => p.flaps !== null).at(-1)?.flaps;
  return last === undefined ? null : since(a.points, (p) => (p.flaps === null ? null : p.flaps === last));
}
