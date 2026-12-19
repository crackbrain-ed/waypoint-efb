// The geometry of the approach's four lanes on one distance axis: x in percent from 10 nm to the touchdown point,
// y in percent of the drawing. A missing value breaks a line; it is never drawn as zero.
import { noPath, pathWords, REASON_WORDS } from './score.ts';
import type { ApproachPoint, CheckId, Debrief, Gate, Reason } from './state.ts';
import { formatNumber } from './viewModel.ts';

const FROM_NM = 10;
/** A flap segment narrower than this, in percent, has no room for its name. */
const NAMED_FROM = 15;

/** Each lane's lowest and highest y, and where its title stands: the highest scale figure stays clear of the title. */
const PATH = { zero: 35, top: 16, title: 11 };
const SPEED = { zero: 57, top: 48, title: 46 };
const SINK = { zero: 82, top: 71, title: 70 };
const CONFIG = 89;

export interface Text { x: number; y: number; text: string; dy?: number; anchor?: string }
export interface Mark extends Text { dx?: number; num?: string; quiet?: boolean }
export interface ApproachChart {
  label: string;
  axis: number[];
  grid: number[];
  /** Paths in a box 1000 wide and 100 high; empty where there is nothing to draw. */
  area: string;
  height: string;
  speed: string;
  sink: string;
  ticks: Text[];
  lanes: Text[];
  dots: { x: number; y: number; gate: boolean }[];
  notes: Mark[];
  segments: { x: number; width: number; name: string | null }[];
  gear: { x: number; y: number } | null;
  gates: { x: number; label: string }[];
}

const across = (distanceNm: number) => Math.min(100, Math.max(0, ((FROM_NM - distanceNm) / FROM_NM) * 100));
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

const line = (found: [number, number][][]) => found.map((run) => `M${run.map(([x, y]) => `${x} ${y}`).join('L')}`).join('');

export function approachChart(d: Debrief): ApproachChart {
  const approach = d.approach ?? { points: [], touchdownRateFpm: null, reason: 'notRecorded' as Reason };
  const points = approach.points;
  const known = (key: Key) => points.flatMap((p) => (p[key] === null ? [] : [p[key]]));
  const heights = known('heightFt'), speeds = known('speedKt'), sinks = known('sinkFpm');
  const notes: Mark[] = [];
  const ticks: Text[] = [];
  const axis: number[] = [];
  const grid: number[] = [];
  const cantTell = (lane: { title: number }, reason: Reason | null) =>
    notes.push({ x: 11, y: lane.title, dx: 8, dy: 4, text: `Can't tell: ${REASON_WORDS[reason ?? 'notRecorded']}`, quiet: true });

  const highest = up(Math.max(1000, ...heights), 1000);
  const heightY = (ft: number) => PATH.zero - (Math.max(0, ft) / highest) * (PATH.zero - PATH.top);
  if (heights.length > 0) {
    axis.push(PATH.zero);
    for (let ft = 1000; ft <= highest; ft += 1000) {
      grid.push(round(heightY(ft)));
      ticks.push({ x: 0.4, y: round(heightY(ft)), dy: -4, text: `${formatNumber(ft)} ft` });
    }
  } else cantTell(PATH, approach.reason);

  const slowest = Math.floor(Math.min(...speeds, 1000) / 20) * 20;
  const fastest = Math.max(slowest + 20, up(Math.max(...speeds, 0), 20));
  const speedY = (kt: number) => SPEED.zero - ((kt - slowest) / (fastest - slowest)) * (SPEED.zero - SPEED.top);
  if (speeds.length > 0) {
    for (const kt of [slowest, fastest]) {
      grid.push(round(speedY(kt)));
      ticks.push({ x: 0.4, y: round(speedY(kt)), dy: -4, text: `${kt} kt` });
    }
  } else cantTell(SPEED, approach.reason);

  const steepest = up(Math.max(1000, ...sinks), 500);
  const sinkY = (fpm: number) => SINK.zero - (Math.max(0, fpm) / steepest) * (SINK.zero - SINK.top);
  if (sinks.length > 0) {
    axis.push(SINK.zero);
    for (const fpm of [steepest / 2, steepest]) {
      grid.push(round(sinkY(fpm)));
      ticks.push({ x: 0.4, y: round(sinkY(fpm)), dy: -4, text: `${formatNumber(fpm)} ft/min` });
    }
  } else cantTell(SINK, approach.reason);

  // The core sends none for a handle or gear that never moved all flight, with the reason.
  const flaps = points.map((p) => p.flaps);
  const gearDown = points.map((p) => p.gearDown);

  const segments: ApproachChart['segments'] = [];
  for (let i = 0; i < points.length;) {
    const position = flaps[i];
    let next = i + 1;
    while (next < points.length && flaps[next] === position) next++;
    if (position !== null) {
      const x = across(points[i].distanceNm);
      const width = across(points[Math.min(next, points.length - 1)].distanceNm) - x;
      segments.push({ x: round(x), width: round(width), name: width >= NAMED_FROM ? `Flaps position ${position}` : null });
    }
    i = next;
  }
  const down = gearDown.indexOf(true);
  const gear = down < 0 ? null : { x: round(across(points[down].distanceNm)), y: CONFIG };
  if (flaps.every((f) => f === null) && gearDown.every((g) => g === null)) {
    cantTell({ title: CONFIG + 3 }, approach.reason ?? approach.flapsReason ?? approach.gearReason ?? 'notRecorded');
  } else {
    // One of the two is missing: said beside the lane's title, clear of what the other draws.
    const [name, reason] = approach.flapsReason ? ['flaps', approach.flapsReason] : ['gear', approach.gearReason];
    if (reason) notes.push({ x: 11, y: CONFIG, dx: 8, dy: -10, text: `Can't tell the ${name}: ${REASON_WORDS[reason]}`, quiet: true });
  }

  const dots: ApproachChart['dots'] = [];
  const gates: ApproachChart['gates'] = [];
  const marks = d.gates.flatMap((gate) => {
    const at = points.findIndex((p, i) => p.heightFt !== null && p.heightFt <= gate.feet
      && points.slice(0, i).some((before) => before.heightFt !== null && before.heightFt > gate.feet));
    if (at < 0) return [];
    const x = round(across(points[at].distanceNm));
    gates.push({ x, label: `${formatNumber(gate.feet)} ft` });
    return [{ gate, point: points[at], x }];
  });
  // Each note leans away from the next gate's, so the two don't meet.
  const beside = (i: number) => ({ dx: i === 0 ? -8 : 8, anchor: i === 0 ? 'end' : 'start' });

  const judged = (gate: Gate, id: CheckId) => gate.checks.find((c) => c.id === id)!;
  const pathTold = d.gates.some((g) => judged(g, 'path').ok !== null);
  if (heights.length > 0 && !pathTold && d.gates.length > 0) {
    notes.push({ x: 11, y: PATH.title, dx: 8, dy: 4, text: noPath(judged(d.gates[0], 'path').reason), quiet: true });
  }
  marks.forEach(({ gate, x }, i) => {
    const y = round(heightY(gate.feet));
    dots.push({ x, y, gate: true });
    const words = pathWords(d, gate);
    if (words) notes.push({ x, y, dy: -8, ...beside(i), text: words.charAt(0).toLowerCase() + words.slice(1) });
  });
  marks.forEach(({ gate, point, x }, i) => {
    if (point.speedKt === null) return;
    const y = round(speedY(point.speedKt));
    dots.push({ x, y, gate: false });
    const speed = d.metrics[`gate${gate.feet}.speed`]?.value;
    const change = d.metrics[`gate${gate.feet}.speedChange`]?.value ?? 0;
    const ok = judged(gate, 'speed').ok;
    if (speed === null || speed === undefined || ok === null) return;
    const trend = ok ? 'steady' : Math.abs(change) <= d.limits!.speedChangeKt ? 'not steady'
      : change < 0 ? 'still slowing' : 'speeding up';
    notes.push({ x, y, dy: i === 0 ? -8 : 16, ...beside(i), num: `${formatNumber(speed)} kt`, text: `, ${trend}` });
  });
  marks.forEach(({ gate, point, x }, i) => {
    if (point.sinkFpm === null) return;
    const y = round(sinkY(point.sinkFpm));
    dots.push({ x, y, gate: false });
    const sink = d.metrics[`gate${gate.feet}.sink`]?.value;
    if (sink !== null && sink !== undefined) notes.push({ x, y, dy: 16, ...beside(i), num: formatNumber(sink), text: '' });
  });
  const rate = approach.touchdownRateFpm;
  if (rate !== null && sinks.length > 0) {
    notes.push({ x: 100, y: round(sinkY(rate)), dx: -8, dy: 14, anchor: 'end', num: formatNumber(rate), text: ' at touchdown' });
  }

  for (const nm of [10, 8, 6, 4, 2]) {
    ticks.push({ x: round(across(nm)), y: CONFIG + 6, dy: 16, anchor: nm === FROM_NM ? 'start' : 'middle', text: `${nm} nm` });
  }
  ticks.push({ x: 100, y: CONFIG + 6, dy: 16, anchor: 'end', text: 'Touchdown' });

  const flown = runs(points, 'heightFt', heightY);
  return {
    label: 'The approach from 10 nautical miles to the touchdown in four lanes: path, speed, sink rate and configuration, with the gates.',
    axis,
    grid,
    area: flown.map((run) => `M${run[0][0]} ${PATH.zero}${run.map(([x, y]) => `L${x} ${y}`).join('')}V${PATH.zero}Z`).join(''),
    height: line(flown),
    speed: line(runs(points, 'speedKt', speedY)),
    sink: line(runs(points, 'sinkFpm', sinkY)),
    ticks,
    lanes: [
      { x: 0.4, y: PATH.title, dy: -16, text: 'Path' },
      { x: 0.4, y: SPEED.title, dy: -16, text: 'Speed' },
      { x: 0.4, y: SINK.title, dy: -16, text: 'Sink rate' },
      { x: 0.4, y: CONFIG, dy: -10, text: 'Configuration' },
    ],
    dots,
    notes,
    segments,
    gear,
    gates,
  };
}
