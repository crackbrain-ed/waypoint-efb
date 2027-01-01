// Where everything of the line stands, in pixels, for a picture it is given and the room it has. Pure: nothing here knows the time,
// asks for a frame or reads the page. The picture is the page's; what is not in it is not drawn.
import { widthOf } from '../lib/letters.ts';
import { BACK, GLIDE, MOVE, STEADY, WIDE, type Pace } from './move.ts';

export type StretchKind = 'flown' | 'flownOffline' | 'aheadAtc' | 'aheadNoAtc' | 'aheadUnknown' | 'turbulence' | 'storms' | 'untold';
export interface LineStretch { from: number; to: number; kind: StretchKind; label?: string | null }
export type NodeState = 'ahead' | 'at' | 'done' | 'working' | 'turn' | 'failed' | 'skipped';
export interface LineStop {
  id: string; at: number; icon: string; label: string; state: NodeState;
  /** Its time as words, "10:39Z". */
  time?: string | null;
  /** Its last line, or the end of it after the time: a program, "filed". */
  note?: string | null;
  /** Its words stand above the line. */
  above?: boolean;
  /** The step is the pilot's own: its mark is dotted. */
  yours?: boolean;
  /**
   * Makes it a button. It is given itself, so that what it opens can stand beside it; `open`: whether that is there now. `crowd`: where stops are closer
   * than a finger is wide, all of them, from left to right, with itself: what it opens has to lead to the others, as a finger can't tell them apart.
   */
  press?: { id: string; open?: boolean; run: (from: HTMLElement, crowd: readonly string[]) => void };
}
/** The looks that share their shape with another, or warn: they always have a word. */
export type ToldStretch = 'flownOffline' | 'aheadNoAtc' | 'turbulence' | 'storms';
/** The words of the looks. The line has none of its own. */
export interface LineWords {
  /** Read out for every stop; drawn as the last line of one that failed, waits for the pilot or was skipped and has no other. */
  states: Record<NodeState, string>;
  stretches: Record<ToldStretch, string>;
  likely: string;
}
export type StationKind = 'delivery' | 'ground' | 'tower' | 'approach' | 'control';
/** The line draws where a sector begins, and a point of the plan's route, with its words where there is room. The wind and the light are the weather's to draw, through `children`. */
export interface LineMark {
  at: number; kind: 'sector' | 'point' | 'wind' | 'light'; label: string;
  frequency?: string | null; station?: StationKind; likely?: boolean;
}
export interface LinePicture {
  words: LineWords;
  nodes: readonly LineStop[];
  start: number;
  /** Place and height, 0 on the ground and 1 at the highest. Empty: a flat line. */
  heights: readonly (readonly [number, number])[];
  stretches: readonly LineStretch[];
  marks: readonly LineMark[];
  /** The stop the aircraft is at or near just now: it always has its words, and in a narrow window the picture takes in less for them. */
  own?: string | null;
  aircraft: { at: number; placed: boolean; pitch: number; gear: boolean; dim: boolean };
  /** `part`: the leg from one stop to the next, which gets its room beside it here, or all of a flight that is over. */
  /** `few`: on a phone only the stop at work, the take-off and the landing have their names. */
  camera: { from: number; to: number; rise: number; part?: 'leg' | 'whole'; few?: true; /** A look at the whole flight: the part it is looked at from. */ phase?: { from: number; to: number; rise: number } };
  /** Where the flight left the line in the air: from there it goes on with these heights, and begins with the height and the slope the line has there. */
  branches?: readonly { at: number; heights: LinePicture['heights'] }[];
  /** Beside the branch the flight is on: what stays of the plan from there, faint, with its own heights and stops. `fades`: it goes nowhere, so it fades out, and is there only with a stop that has its name. */
  left?: { from: number; to: number; fades?: true; heights: LinePicture['heights']; nodes: readonly LineStop[] } | null;
  /** Where the pilot has to be back, while away. */
  away?: { at: number; label: string; soon?: boolean } | null;
}

/** `free` is the height there is without the room the small steps ask for, where that is less. `edge`: from the side of the room to the page's edge, where the ends of the line stand. `views`: the choice of the view stands over its left end. */
export interface Size { width: number; height: number; free?: number; edge?: number; views?: boolean }
/** The room of that choice, from the page's edge and from the top. */
export const VIEWS = { width: 112, small: 38, wide: 42 };
/** As far down and to the right a finger has the choice, from the top and the edge: there a stop is not pressed. */
const VIEWS_REACH = { width: 104, height: 56 };
export interface Box { left: number; right: number; top: number; bottom: number; /** It stands on what stays of the plan. */ faint?: true }

/** Under this width the line is drawn for a phone. */
const SMALL = 600;
/** From one line of words to the next. */
const LINE = 17;
/** Around what a line does not touch. */
const AIR = 3;
const MARK = 15, DOT = 5, TEXT = 7.1, PITCH_DOWN = -5, PITCH_UP = 12;
/**
 * The aircraft's length on the line: the same share of every width, so that the line beside it is seen on a phone too, and never too
 * small to be told. Longer and shorter types differ from it by the root of their length, as on the wallpapers.
 */
const PLANE = 128, PLANE_LEAST = 46, SHARE = 0.092, USUAL = 376;
const usual = (width: number) => clamp(width * SHARE, PLANE_LEAST, PLANE);
/** Above the highest point and under the lowest there is room for a stop's name and time. */
const OVER = 56, UNDER = 66;

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));
/** How far `at` is on the way from one place to another, 0 to 1. */
const share = (from: number, to: number, at: number) => clamp((at - from) / (to - from), 0, 1);
/** Wide enough for the words in the small style; a little too wide rather than too narrow. */
export const wide = (text: string) => text.length * TEXT;
export const meet = (a: Box, b: Box) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;

/** Never outside of what an airliner does on this line, whatever is given. */
export const heldPitch = (degrees: number) => (Number.isFinite(degrees) ? clamp(degrees, PITCH_DOWN, PITCH_UP) : 0);

/** A long straight slope with soft ends, never an S. */
function soft(x: number): number {
  const r = 0.3, k = 1 / (1 - r);
  return x < r ? ((x * x) / (2 * r)) * k : x > 1 - r ? 1 - (((1 - x) * (1 - x)) / (2 * r)) * k : (x - r / 2) * k;
}

/** The height at each place: straight between the points, round where two slopes of one climb or descent meet, and each of them as a whole with soft ends. */
export function heightOf(points: LinePicture['heights']): (at: number) => number {
  if (!points.length) return () => 0;
  const straight = (at: number) => {
    const i = points.findIndex(([x]) => x >= at);
    if (i < 0) return points[points.length - 1][1];
    if (i === 0 || points[i][0] === at) return points[i][1];
    const [x0, y0] = points[i - 1], [x1, y1] = points[i];
    return y0 + (y1 - y0) * share(x0, x1, at);
  };
  /** So far to each side of a joint the two slopes go over into each other, as a share of the shorter one. */
  const ROUND = 0.5;
  const round = (at: number) => {
    for (let i = 1; i < points.length - 1; i++) {
      const [x0, y0] = points[i - 1], [x, y] = points[i], [x1, y1] = points[i + 1];
      const r = Math.min(x - x0, x1 - x) * ROUND, before = (y - y0) / (x - x0), after = (y1 - y) / (x1 - x);
      if (r > 0 && before * after > 0 && Math.abs(at - x) < r) return y + before * (at - x) + ((after - before) * (at - x + r) ** 2) / (4 * r);
    }
    return straight(at);
  };
  const slopes: { from: number; to: number; way: number }[] = [];
  for (let i = 1; i < points.length; i++) {
    const [x0, y0] = points[i - 1], [x1, y1] = points[i], way = Math.sign(y1 - y0), last = slopes[slopes.length - 1];
    if (!way || x1 <= x0) continue;
    if (last?.way === way && last.to === x0) last.to = x1; else slopes.push({ from: x0, to: x1, way });
  }
  return (at) => {
    const s = slopes.find(({ from, to }) => at > from && at < to);
    return round(s ? s.from + (s.to - s.from) * soft((at - s.from) / (s.to - s.from)) : at);
  };
}

/** From a height with a slope over the points, level at each of them. */
const curve = (points: LinePicture['heights'], slope: number) => (at: number): number => {
  const i = points.findIndex(([x]) => x >= at);
  if (i < 1) return points[i < 0 ? points.length - 1 : 0][1];
  const [[x0, y0], [x1, y1]] = [points[i - 1], points[i]], t = (at - x0) / (x1 - x0), m = i === 1 ? slope * (x1 - x0) : 0;
  return Math.max(0, y0 * (2 * t ** 3 - 3 * t * t + 1) + m * (t ** 3 - 2 * t * t + t) + y1 * (3 * t * t - 2 * t ** 3));
};
/** The height of the line the flight is on, over each of its branches. */
export const flownHeight = ({ heights, branches = [] }: Pick<LinePicture, 'heights' | 'branches'>): ((at: number) => number) => branches.reduce((line, { at, heights: on }) => {
  const from = line(at), goes = curve([[at, from], ...on], (from - line(at - 0.01)) / 0.01);
  return (x) => (x <= at ? line(x) : goes(x));
}, heightOf(heights));
/** So far it takes what stays of the plan to come from the height the flight left it at to its own. */
const MEETS = 1.5;
function leftHeight({ left }: LinePicture, line: (at: number) => number): (at: number) => number {
  if (!left) return line;
  const plan = heightOf(left.heights), by = line(left.from) - plan(left.from);
  return (at) => Math.max(0, plan(at) + by * Math.max(0, 1 - (at - left.from) / MEETS) ** 2);
}

/** The plan stays so high over the stops of the flight, in pixels, until the last of them is behind it: a line through a stop looks as if it ended there. */
function clears({ left, nodes }: LinePicture, plan: (at: number) => number, high: number): (at: number) => number {
  const last = nodes.at(-1)?.at ?? 0, lands = left?.nodes.find((n) => n.at > last)?.at ?? last + 1;
  const ease = (x: number) => x * x * (3 - 2 * x);
  return (at) => (!left || left.fades || plan(lands) > 0.01 ? 0 : high * ease(share(left.from, left.from + MEETS, at)) * ease(1 - share(last, lands, at)));
}
/** The higher of the two, without a corner. */
const higher = (a: number, b: number) => (a + b + Math.hypot(a - b, b * 0.3)) / 2;

/** What moves from one reading to the next: the aircraft, its pitch, and the part of the line in the picture. */
export interface Drawn { at: number; pitch: number; from: number; to: number; rise: number; part?: 'leg' | 'whole' }
export const drawnOf = ({ aircraft, camera }: LinePicture): Drawn => ({ at: aircraft.at, pitch: heldPitch(aircraft.pitch), from: camera.from, to: camera.to, rise: camera.rise, part: camera.part });
/** Another part of the line than before is in the picture. */
export const moves = (was: Drawn, now: Drawn): boolean => was.from !== now.from || was.to !== now.to;
/** All of a flight that goes on, for a look at it; null where nothing of it is out of the picture. Where nobody knows its end the line leaves the picture. */
export function wholeOf({ start, nodes, stretches, left, camera }: LinePicture): LinePicture['camera'] | null {
  const last = nodes.at(-1)?.at ?? start, goes = Math.max(...stretches.map((s) => s.to)), booked = left && !left.fades ? left.nodes.at(-1)?.at ?? 0 : 0, to = goes > last ? goes - 0.5 : Math.max(last + 0.4, booked + 2.1);
  return camera.part === 'leg' && (camera.from > start || camera.to < last) ? { from: start - 0.3, to, rise: 1.05, part: 'whole', few: true, phase: { from: camera.from, to: camera.to, rise: camera.rise } } : null;
}

const mix = (a: number, b: number, along: number) => (along >= 1 ? b : a + (b - a) * Math.max(0, along));
/** On the way from one reading to the next, 0 to 1. It ends on the newest and never goes past it. */
export const between = (was: Drawn, now: Drawn, along: number): Drawn => ({ at: mix(was.at, now.at, along), pitch: mix(was.pitch, now.pitch, along), from: mix(was.from, now.from, along), to: mix(was.to, now.to, along), rise: mix(was.rise, now.rise, along), part: now.part });

/** One reading alone does not take the aircraft so far, in pixels: that is a step of the flight, or what was missed. */
const FAR = 32;
/**
 * How the aircraft goes to a new reading; null: at once. That is where it can't be placed, as it stands where it is held, and for less than a pixel,
 * on a leg less than two for the larger aircraft, which nobody sees. `turned`: the flight is at another stage. Without that the way back is a correction, and short. `looks`: only another part of the line is looked at.
 */
export function paceOf(was: Drawn, now: Drawn, { placed, width, turned = false, looks = false }: { placed: boolean; width: number; turned?: boolean; looks?: boolean }): Pace | null {
  if (!placed || width <= 0) return null;
  if (turned) return { ms: now.part === 'whole' && !looks && moves(was, now) ? WIDE : MOVE, soft: true };
  const px = width / (now.to - now.from), far = (now.at - was.at) * px, least = now.part === 'leg' ? 2 : 1;
  if (Math.abs(far) < least && Math.abs(now.from - was.from) * px < 1 && Math.abs(now.to - was.to) * px < 1 && Math.abs(now.pitch - was.pitch) < 0.5 && now.rise === was.rise) return null;
  if (far >= FAR) return { ms: MOVE };
  return far < 0 ? { ms: BACK } : far >= least ? { ms: STEADY, even: true } : { ms: GLIDE };
}

/** The small steps hang under a stop, by its id, or under the aircraft. */
export interface Hanging { under: string; height: number; width: number }

/** The part of the line that is really in the picture, where its ground lies, how tall it is and how much of the aircraft is there. */
export interface Frame { from: number; to: number; ground: number; tall: number; plane: number }
export interface View extends Size {
  frame: Frame;
  /** The same picture with another part of the line in it. */
  framed: (frame: Frame) => View;
  small: boolean;
  x: (at: number) => number;
  y: (at: number) => number;
  /** The height of what stays of the plan beside a branch. */
  over: (at: number) => number;
  /** The part that is not faded: no stop, no word and no list stands outside of it. */
  inn: number;
  end: number;
  /** The line leaves the picture there and fades. */
  fadesIn: boolean;
  fadesOut: boolean;
  ground: number;
  /** The aircraft: 0 while the flight has not begun, 1 at its full size. */
  plane: number;
  /** Null where the ends stand as they come: without an edge, or where something the pilot reads would go away for it. */
  ends: Ends | null;
}

/** The picture on the way from what was drawn to where it goes. */
export function viewBetween(was: Frame, { frame: to, framed }: View, along: number): View {
  // Each moment it is nearer or wider by the same share, or a wide view would come near in one jump.
  const [a, b] = [was.to - was.from, to.to - to.from], way = Math.abs(a / b - 1) < 0.01 ? along : (a * (b / a) ** along - a) / (b - a);
  return framed({ from: mix(was.from, to.from, way), to: mix(was.to, to.to, way), ground: mix(was.ground, to.ground, along), tall: mix(was.tall, to.tall, along), plane: mix(was.plane, to.plane, along) });
}

const FADE = 64, FADE_SMALL = 32;
/** Between what stands on the line and the edge of its room. */
export const EDGE = 6;
/** From a stop's name to the far side of its sign, which stands beside it where the aircraft covers the mark. */
const BESIDE = 21;
/** The stand before the flight. It has a name and no time. */
const isGate = (n: LineStop) => n.id === 'gateOut';
/** On the ground the picture stays in the ground part when it takes in less. */
const GROUND = ['gateOut', 'off', 'taxiOut', 'to', 'ld', 'taxiIn'], held = (from: number, to: number, at: number, most: number): [number, number] => { const low = clamp(at - most / 2, from, to - most); return [low, low + most]; };
/** So far from the gate the first sector is still brought into the picture. */
const FIRST = 7.4;
/** How far a stop's words reach to each side. */
const half = (n: LineStop, words: LineWords) => Math.max(MARK, Math.max(wide(n.label), wide(lastLine(n, words))) / 2);
/** The gates of the flight have a time, or may get one. The picture has room for the longest, "about 10:39Z", so it stands still when a time changes its words. */
const TIMED = ['off', 'to', 'toc', 'tod', 'ld', 'on'], LONGEST = 12;
const roomOf = (n: LineStop, words: LineWords) => Math.max(half(n.time ? { ...n, note: null } : n, words), TIMED.includes(n.id) ? (LONGEST * TEXT) / 2 : 0);
/** The mark of the stop that starts the apps is red, and what failed is said by their own rows. */
const saysState = (n: LineStop) => n.state === 'turn' || (n.state === 'failed' && n.id !== 'start');
export const lastLine = (n: LineStop, { states }: LineWords) => (n.state === 'skipped' ? states.skipped : (n.time && n.note ? `${n.time}, ${n.note}` : n.time ?? n.note) ?? (saysState(n) ? states[n.state] : ''));
/** The stops without the note that a row under the line has as its name. */
export const besideRows = <N extends { note?: string | null }>(nodes: readonly N[], rows: readonly { name: string }[] = []): N[] => nodes.map((n) => (rows.some((r) => r.name === n.note) ? { ...n, note: null } : n));
/** The stops of a flight that is over, and the one its small steps hang from. A phone has no room for both beside the aircraft at the end: there the landing has its words over the line, and the steps their place under On blocks. */
export const endOfLine = <N extends { id: string; above?: boolean }>(nodes: readonly N[], phone: boolean): { nodes: readonly N[]; hangs: string } =>
  (phone && nodes.some((n) => n.id === 'on') ? { nodes: nodes.map((n) => (n.id === 'ld' ? { ...n, above: true } : n)), hangs: 'on' } : { nodes, hangs: 'ld' });
/** The place the steps hang from, and how far under it they begin: clear of the stop's words, or of the aircraft. */
const hangsAt = (p: LinePicture, now: Drawn, h: Hanging, more: number) => { const stop = p.nodes.find((n) => n.id === h.under); return { at: stop ? stop.at : now.at, below: (stop && (!stop.above || now.part === 'leg') ? 72 : 36) + more }; };

/** The smallest side of a mark: the ring at the end of the line, or a stop whose words have no room. */
const RING = DOT + 1;
/** Which ends of the line stand on the page's edges, each with its words or with its ring: the first at the left one, the last at the right one. */
export interface Ends { left: 'words' | 'ring' | null; right: 'words' | 'ring' | null }
/** The better before the worse. */
const WAYS: Ends[] = (['words', 'ring', null] as const).flatMap((left) => (['words', 'ring', null] as const).map((right) => ({ left, right }))).filter(({ left, right }) => left || right).sort((a, b) => Number(!a.left) + Number(!a.right) * 2 - Number(!b.left) - Number(!b.right) * 2);

/** Nothing the pilot reads goes away for an edge. A stop that is passed may give its words to another. */
function keeps(was: Layout, now: Layout, width: number): boolean {
  const said = (l: Layout) => l.stops.filter((s) => s.look !== 'dot'), has = said(now), lost = said(was).filter((s) => !has.some((n) => n.stop.id === s.stop.id));
  if (lost.some((s) => s.stop.state !== 'done') || has.length < said(was).length) return false;
  // Words that found no free place lie on something: never on more than before.
  const covers = ({ taken }: Layout) => taken.reduce((n, a, i) => n + taken.slice(i + 1).filter((b) => meet(a, b)).length, 0);
  if (covers(now) > covers(was)) return false;
  // A point can be pressed too.
  if (was.stops.some((s) => s.stop.state !== 'done' && !now.stops.some((n) => n.stop.id === s.stop.id))) return false;
  const words = (l: Layout) => [...l.sectors.map((s) => `${s.mark.at} ${s.mark.label} ${s.frequency} ${s.likely}`), ...[...l.stretches.keys()].map(String), ...l.points.map((p) => `${p.mark.at} ${p.words !== null}`), `away:${l.away !== null}`], all = words(now);
  return words(was).every((w) => all.includes(w)) && (now.steps?.width ?? 0) >= Math.min(was.steps?.width ?? 0, width);
}

/** The room that small steps take: one to four, with short words and long ones. */
const STEPS = [[210, 56], [210, 84], [210, 112], [320, 28], [320, 112]];
const chosen = new WeakMap<readonly LineStop[], { of: LinePicture; at: string; ends: Ends | null }[]>();
/** The ends of the picture as it is when nothing glides, with small steps and without: they do not change on the way, nor as the steps come and go. */
function endsOf(p: LinePicture, { free, ...room }: Size): Ends | null {
  // What the steps ask for is no room for the line, on no window but a phone's.
  const size = free === undefined || room.width < SMALL ? room : { ...room, height: Math.min(room.height, free) };
  const known = chosen.get(p.nodes) ?? [], at = [size.width, size.height, size.edge, size.views].join(), found = known.find((k) => k.at === at && k.of.stretches === p.stretches && k.of.marks === p.marks && k.of.camera === p.camera && k.of.aircraft === p.aircraft && k.of.away === p.away && k.of.own === p.own);
  if (found) return found.ends;
  const now = drawnOf(p), end = lastOf(p), before = placed(p, now, size, null, null), middle = size.width / 2, places = [null, ...STEPS].map((steps) => { const hanging = steps && { width: steps[0], height: steps[1], under: p.nodes.find((n) => rank(n) >= 9)?.id ?? '' }; return { hanging, was: layoutOf(p, now, placed(p, now, size, hanging, null), hanging) }; });
  // An end far from its edge stays: a flight without a plan has nothing ahead, and its aircraft does not go to the other side.
  const far = { left: before.x(p.start) > middle, right: before.x(end) < middle };
  const ends = WAYS.find((way) => {
    if ((way.left && far.left) || (way.right && far.right)) return false;
    return places.every(({ hanging, was }) => {
      const all = layoutOf(p, now, placed(p, now, size, hanging, way), hanging), at = (place: number, as: Ends['left']) => { const stop = all.stops.find((s) => s.stop.at === place); return !as || stop?.look === 'words' || (stop?.look === 'full') === (as === 'words'); };
      return (!!hanging || (at(p.start, way.left) && at(end, way.right))) && keeps(was, all, hanging?.width ?? 0);
    });
  }) ?? null;
  chosen.set(p.nodes, [{ of: p, at, ends }, ...known].slice(0, 6));
  return ends;
}
const lastOf = (p: LinePicture) => Math.max(p.start, p.left?.to ?? p.start, ...p.stretches.map((s) => s.to), ...p.nodes.map((n) => n.at));

/**
 * The picture with its ends on the edges of the page, where they are in it. The aircraft stands there whole all the same. The outer
 * stop at a side that fades stays where it is, clear of the fade.
 */
function onEdges(p: LinePicture, ends: Ends, was: { from: number; to: number; first: number; last: number; width: number; edge: number }, plane: { at: number; side: number } | null): [number, number] {
  const { first, last, width, edge } = was, xOf = (at: number) => ((at - was.from) / (was.to - was.from)) * width, seen = p.nodes.filter((n) => n.at >= was.from && n.at <= was.to);
  const side = (at: number, ring: boolean) => { const n = p.nodes.find((one) => one.at === at); return n && !ring ? Math.max((MARK + 1) * 2, widthOf(n.label, 13), widthOf(lastLine(n, p.words), 13)) / 2 : RING; };
  const [low, high] = [seen[0]?.at ?? was.from, seen.at(-1)?.at ?? was.to];
  let { from, to } = was, left = ends.left && first >= from ? { at: first, x: edge + side(first, ends.left === 'ring') } : { at: low, x: xOf(low) }, right = ends.right && last <= to ? { at: last, x: width - edge - side(last, ends.right === 'ring') } : { at: high, x: xOf(high) };
  const draw = () => {
    const px = right.at > left.at && right.x > left.x ? (right.x - left.x) / (right.at - left.at) : width / (was.to - was.from), hold = first < was.from && last <= was.to ? right : left;
    from = hold.at - hold.x / px;
    to = from + width / px;
  };
  draw();
  if (plane) {
    const x = ((plane.at - from) / (to - from)) * width;
    if (x < plane.side) { if (plane.at < right.at) left = { at: plane.at, x: plane.side }; draw(); } else if (x > width - plane.side) { if (plane.at > left.at) right = { at: plane.at, x: width - plane.side }; draw(); }
  }
  return [from, to];
}

/** The aircraft in flight: so much for the root of a place's pixels, held between the two lengths, so it is smaller on the whole line than on a leg. Then the room beside the leg where the line goes on, as a share of the leg. */
const GROWS = 7.4, LEG = { wide: [60, 150, 0.3], small: [PLANE_LEAST, 66, 0.15] } as const;
const WHOLE_GROWS = 9.5, grownTo = (px: number, width: number, by = GROWS) => { const [low, high] = LEG[width < SMALL ? 'small' : 'wide']; return clamp(by * Math.sqrt(px), low, high); };
/** A leg in the room there is. Nothing that changes with a reading goes into it, so it stands still from one stop to the next. */
function legIn(p: LinePicture, { from, to }: Drawn, width: number, edge: number, last: number) {
  const small = width < SMALL, fade = (small ? FADE_SMALL : FADE) + EDGE, beside = LEG[small ? 'small' : 'wide'][2], ends = [from <= p.start, to >= last];
  // At the least what the name of the stop needs, with the longest time.
  const least = [from, to].map((at, i) => { const n = p.nodes.find((x) => x.at === at); return (ends[i] ? edge : fade) + (n ? roomOf({ ...n, time: null }, p.words) + wide(n.note ? `${n.note}, ` : '') / 2 + 3 : MARK); });
  // The leg has what the two sides leave, and the aircraft at a stop is clear of the fade.
  const long = least.reduce((left, l, i) => left - (ends[i] ? l : 0), width) / ends.reduce((all, end) => all + (end ? 0 : beside), 1), [a, b] = least.map((l, i) => (ends[i] ? l : Math.max(l, beside * long, fade + 0.55 * grownTo(long / (to - from), width)))), px = (width - a - b) / (to - from);
  return { from: from - a / px, to: to + b / px, plane: grownTo(px, width) / usual(width), ends: { left: ends[0] ? 'words' : null, right: ends[1] ? 'words' : null } satisfies Ends };
}
/** A large aircraft reaches further under the line than the room that stops and steps leave there. */
const DEEP = 0.16, TAIL = 0.28, WHEELS = 0.115, deeper = (long: number) => Math.max(0, Math.ceil(long * DEEP) - 26);

/** The size and the places of the picture, for the room it has. */
export function viewOf(p: LinePicture, now: Drawn, size: Size, hanging: Hanging | null = null): View {
  return placed(p, now, size, hanging, size.edge && now.part !== 'leg' && !(p.camera.few && size.width < SMALL) ? endsOf(p, size) : null);
}

function placed(p: LinePicture, now: Drawn, { width, height, free = height, edge = 0, views }: Size, hanging: Hanging | null, ends: Ends | null): View {
  const small = width < SMALL, fade = small ? FADE_SMALL : FADE, first = p.start, last = lastOf(p), leg = now.part === 'leg' ? legIn(p, now, width, edge, last) : null;
  let { from, to } = leg ?? now;
  const own = leg || now.part === 'whole' ? undefined : p.nodes.find((n) => n.id === p.own);
  if (own) {
    const beside = [p.nodes.filter((n) => n.at < own.at).at(-1), p.nodes.find((n) => n.at > own.at)].filter((n) => n !== undefined);
    // So many places fit, where its words stand clear of those of both neighbours. One that stands alone is in nobody's way.
    const most = !beside.length ? Infinity : width / Math.max(...beside.map((n) => (roomOf(own, p.words) + roomOf(n, p.words) + 6) / Math.abs(n.at - own.at)));
    // At the gate the next frequency is one to set: the stop then goes to the side, as far as the sector needs to be in the picture.
    const sector = isGate(own) ? p.marks.filter((m) => m.kind === 'sector' && m.at > own.at && m.at <= Math.max(to, own.at + FIRST)).sort((a, b) => a.at - b.at)[0] : undefined, end = sector && own.at + (sector.at - own.at) * (1 + (fade + EDGE * 3) / (width - fade * 2 - half(own, p.words) - BESIDE - EDGE * 5));
    if (most < to - from) [from, to] = end && end > own.at + most / 2 ? [Math.max(from, end - Math.max(most, end - own.at)), end] : GROUND.includes(own.id) ? held(from, to, own.at, most) : [own.at - most / 2, own.at + most / 2];
    else if (end) to = Math.max(to, end);
  }
  const flying = share(-1.9, -1, now.at);
  let plane = leg?.plane ?? share(-1.7, -0.5, now.at);
  // The aircraft, the stop with the steps, and the outer stops of the picture stand beside the fade: the picture takes in a little more.
  const seen = p.nodes.filter((n) => n.at >= from && n.at <= to), hung = p.nodes.filter((n) => n.id === hanging?.under);
  const beside = (sideOf: (n: LineStop) => number): [number, number] => {
    let [a, b] = [from, to];
    const kept = [...new Set([...hung, ...seen.slice(0, 1), ...seen.slice(-1)])].map((n) => ({ at: n.at, side: sideOf(n), always: false }));
    kept.push({ at: now.at, side: plane > 0 ? usual(width) * 0.63 : MARK, always: true });
    for (let pass = 0; pass < 4; pass++) for (const { at, side, always } of kept) {
      const low = (first < a ? fade : 0) + side + EDGE + 3, high = width - (last > b ? fade : 0) - side - EDGE - 3, x = ((at - a) / (b - a)) * width;
      if (x < low && at < b && (always || first < a)) a = b - ((b - at) * width) / (width - low);
      else if (x > high && at > a && (always || last > b)) b = a + ((at - a) * width) / high;
    }
    return [a, b];
  };
  // The room for a time brings no further stop into the picture: the next one stays where the line fades.
  if (!leg) {
  const named = beside((n) => (TIMED.includes(n.id) ? Math.max(MARK, wide(n.label) / 2) : half(n, p.words))), gone = fade + EDGE + DOT - 1;
  const ahead = p.nodes.find((n) => n.at > (seen.at(-1)?.at ?? to) && ((n.at - named[0]) / (named[1] - named[0])) * width > width - gone - 1);
  [from, to] = beside((n) => roomOf(n, p.words));
  // Nor does the end of the line, for with it the fade would go.
  const most = Math.min(ahead ? from + ((ahead.at - from) * width) / (width - gone) : Infinity, named[1] < last ? last - 0.02 : Infinity);
  to = Math.max(Math.min(to, named[1]), Math.min(to, most));
  if (ends) [from, to] = onEdges(p, ends, { from, to, first, last, width, edge }, plane > 0 ? { at: now.at, side: usual(width) * 0.63 } : null);
  // Its first and last mark stand clear of the screen's edge.
  if (small && p.camera.few) { const ends = last < now.to, side = edge + MARK, scale = (width - side * (ends ? 2 : 1)) / ((ends ? last : now.to) - first); from = first - side / scale; to = from + width / scale; }
  }
  const px = width / (to - from);
  if (now.part === 'whole') plane *= grownTo(px, width, WHOLE_GROWS) / usual(width);
  // The phase it is looked at from never has the smaller aircraft, also where a low room makes that one smaller.
  if (p.camera.phase) {
    const phase = { ...now, ...p.camera.phase, part: 'leg' as const }, there = placed({ ...p, camera: { ...p.camera, few: undefined, phase: undefined, part: 'leg' } }, phase, { width, height, free, edge, views }, hanging, null).plane;
    plane = Math.min(plane, there * (there < legIn(p, phase, width, edge, last).plane ? 0.9 : 1));
  }

  // The room that is there only for the small steps lies under the line: it is drawn as without them, so it stands still when they come and go.
  const height01 = flownHeight(p), left01 = leftHeight(p, height01), deep = small ? height : Math.min(height, free), room = Math.max(0, deep - OVER - UNDER), climb = !p.heights.length ? 0 : Math.min(room, px * now.rise * (small ? 1.35 : 1));
  const inFlight = OVER + climb + (room - climb) / 2;
  let ground = (small ? 44 : 58) * (1 - flying) + inFlight * flying, tall = climb;
  // The aircraft does not come under the choice of the view: in a low room the line stands lower for it, as far as its words have their place, and then it is smaller.
  const chosen = VIEWS[small ? 'small' : 'wide'], high = plane * usual(width) * 1.25 * (TAIL + WHEELS), under = views && now.part ? chosen + high : 0, pressed = VIEWS_REACH.height + HIT / 2;
  ground = Math.max(ground, Math.min(under && Math.max(under, pressed), deep - UNDER + EDGE));
  if (ground < under) plane *= Math.max(0.5, (ground - chosen) / high);
  if (under) for (let x = edge; x < edge + VIEWS.width + high * 2; x += 8) tall = Math.min(tall, Math.max(0, ground - under) / Math.max(height01(from + x / px), 0.01));
  // A stop under it keeps the room of its press.
  if (under) for (const n of p.nodes) if (n.at >= from && (n.at - from) * px - HIT / 2 < edge + VIEWS_REACH.width) tall = Math.min(tall, Math.max(0, ground - pressed) / Math.max(height01(n.at), 0.01));
  // Before the flight the steps hang from the line's band into the space under it, so the line stays where it is.
  if (hanging && flying > 0) {
    const { at, below } = hangsAt(p, now, hanging, leg ? deeper(leg.plane * usual(width) * 1.25) : 0), over = ground - height01(at) * tall + below + hanging.height + EDGE - height;
    if (over > 0) {
      const highest = ground - tall - over;
      ground = Math.max(!views ? MARK + EDGE : small ? VIEWS_REACH.height + EDGE : MARK + VIEWS.small, ground - over);
      if (flying > 0 && highest < OVER) tall = Math.max(0, ground - OVER);
    }
  }
  // The largest aircraft is whole also at the top of a short leg.
  if (leg) tall = clamp((ground - leg.plane * usual(width) * 1.25 * TAIL) / Math.max(height01(now.from), height01(now.to), 0.01), 0, tall);
  const framed = (frame: Frame): View => {
    const px = width / (frame.to - frame.from), long = usual(width) * 1.25 * frame.plane, clear = clears(p, left01, Math.min(frame.tall, Math.max(MARK + EDGE, long * 0.34) + AIR + 1)), fadesIn = first < frame.from, fadesOut = last > frame.to;
    return {
      width, height, edge, views, small, ground: frame.ground, plane: frame.plane, fadesIn, fadesOut, ends: leg ? leg.ends : ends, frame, framed,
      x: (at) => (at - frame.from) * px, y: (at) => frame.ground - height01(at) * frame.tall, over: (at) => { const high = clear(at); return frame.ground - (high ? higher(left01(at) * frame.tall, high) : left01(at) * frame.tall); },
      inn: (fadesIn ? fade : 0) + EDGE, end: width - (fadesOut ? fade : 0) - EDGE,
    };
  };
  return framed({ from, to, ground, tall, plane });
}

/** The line from one place to another, as far as it is in the picture; a warning's as a wave, which ends on the line. `off`: it is not drawn there. */
export function track(v: View, from: number, to: number, wave = false, off: readonly Box[] = []): string {
  const back = (x: number) => (x - v.x(0)) / (v.x(1) - v.x(0));
  const a = Math.max(from, back(-20)), b = Math.min(to, back(v.width + 20));
  if (!(b > a)) return '';
  const long = v.x(b) - v.x(a), n = Math.max(2, Math.ceil(long / (wave ? 2 : off.length ? 3 : 6))), waves = Math.max(1, Math.round((v.x(to) - v.x(from)) / 21));
  let d = '', pen = 'M';
  for (let i = 0; i <= n; i++) {
    const x = a + ((b - a) * i) / n, whole = share(from, to, x), up = wave ? Math.sin(whole * waves * 2 * Math.PI) * 5 * Math.min(1, Math.sin(whole * Math.PI) * 3) : 0;
    const px = v.x(x), py = v.y(x) + up;
    if (off.some((b) => px > b.left - AIR && px < b.right + AIR && py > b.top - AIR && py < b.bottom + AIR)) pen = 'M';
    else { d += `${pen}${px.toFixed(1)} ${py.toFixed(1)}`; pen = 'L'; }
  }
  return d;
}
/** The dash of what stays of the plan with its space, in pixels (line.css). What fades does so over so many places, in so many steps. */
const DASH = 18, FADES = 1.6, STEPPED = 6;
/** What stays of the plan as paths, each with how much of it is there. It stands clear of all that has its place. */
export function planPaths(v: View, { from, to, fades }: NonNullable<LinePicture['left']>, off: readonly Box[]): { d: string; share?: number }[] {
  const over = { ...v, y: v.over }, px = v.x(1) - v.x(0), step = (DASH * Math.max(1, Math.round((FADES * px) / DASH / STEPPED))) / px, body = fades ? to - step * STEPPED : to;
  // A short piece between two gaps says nothing; the one at the fork says where the plan leaves the line.
  const whole = track(over, from, body, false, off).split(/(?=M)/).filter((piece, i) => piece.split('L').length > (i ? 10 : 1)).join('');
  return [{ d: whole }, ...Array.from({ length: fades ? STEPPED : 0 }, (_, i) => ({ d: track(over, body + step * i, body + step * (i + 1), false, off), share: 1 - (i + 0.5) / STEPPED }))].filter(({ d }) => d);
}

/** A stretch as it is drawn: what ends or begins at the aircraft goes along with it. */
export function stretchNow(s: LineStretch, reading: number, at: number): LineStretch {
  const move = (x: number) => (x === reading ? at : x);
  return { ...s, from: move(s.from), to: move(s.to) };
}

/** So much of a warning, and of a part flown offline, is seen beside the aircraft, in pixels. */
const SEEN = 16;
/**
 * A warning is never drawn over the aircraft: one it has reached begins at the nose. A stretch the aircraft would hide reaches a little past it:
 * a warning past the nose, time offline past the tail. It ends before the next stop, and not for a warning that is behind. Its word stays at its
 * real place.
 */
export function besideAircraft(s: LineStretch, at: number, v: View, aircraft: Box | null, stops: readonly PlacedStop[]): LineStretch {
  const warning = isWarning(s.kind);
  if (!aircraft || (!warning && s.kind !== 'flownOffline') || (warning && s.to <= at) || !(s.to > s.from)) return s;
  const from = v.x(s.from), to = v.x(s.to), ahead = Math.max(0, to - Math.max(from, aircraft.right)), behind = Math.max(0, Math.min(to, aircraft.left) - from);
  if (from > aircraft.right || (!warning && (ahead + behind >= SEEN || to < aircraft.left))) return s;
  const place = (x: number) => (x - v.x(0)) / (v.x(1) - v.x(0)), reach = (n: PlacedStop) => (n.look === 'dot' ? DOT : MARK);
  if (warning && ahead >= SEEN) return { ...s, from: place(aircraft.right) };
  if (warning) return { ...s, from: place(aircraft.right), to: Math.max(s.to, place(Math.max(aircraft.right + 7, Math.min(aircraft.right + SEEN, ...stops.filter((n) => n.look !== 'words' && n.x > aircraft.right).map((n) => n.x - reach(n) - 3))))) };
  return { ...s, from: place(Math.min(from, Math.max(aircraft.left - SEEN, ...stops.filter((n) => n.look !== 'words' && n.x < aircraft.left).map((n) => n.x + reach(n))))) };
}

/** Words that stand somewhere: the middle of them, or where they begin or end. */
export interface Words { x: number; y: number; text: string; anchor: 'start' | 'middle' | 'end' }
export interface PlacedStop { stop: LineStop; last: string; x: number; y: number; look: 'full' | 'words' | 'dot'; wordsX: number; wordY: number; timeY: number; /** It stands on what stays of the plan. */ faint?: true; /** Where its sign stands beside its name. */ signX?: number }
export interface PlacedPoint { mark: LineMark; x: number; y: number; words: Words | null }
export interface PlacedSector { mark: LineMark; x: number; y: number; words: Words; sign: { x: number; y: number } | null; frequency: string | null; likely: string | null; /** Its frequency stands in a line of its own under the name. */ two?: boolean }
export interface Layout {
  aircraft: Box | null;
  steps: { left: number; top: number; width: number; flip: boolean } | null;
  stops: PlacedStop[];
  sectors: PlacedSector[];
  points: PlacedPoint[];
  /** The word of each stretch that has one, by its place in the picture's list. */
  stretches: Map<number, Words>;
  away: { x: number; top: number; bottom: number; words: Words } | null;
  /** What stays of the plan is drawn. */
  plan: boolean;
  /** Where the signs of the apps stand, under their stop; null where there is no room. */
  apps: { left: number; top: number } | null;
  /** Every place that is taken: by words, marks, the steps and the aircraft. */
  taken: Box[];
}

/** Which stop keeps its name where two don't fit, and may change the side of the line for it: a stop at work, then the landing, before the flight Connect, and the taxis last. The stand has no time to tell, so it gives way also with the aircraft on it. */
const RANK: Record<string, number> = { rejected: 7.5, around: 7.5, turn: 7.5, ld: 7, connect: 6.5, on: 6, off: 6, to: 5, tod: 5, toc: 4, taxiOut: 1, taxiIn: 1, gateOut: 4 };
const rank = (n: LineStop) => (n.state === 'failed' || n.state === 'turn' ? 11 : n.state === 'working' ? 10 : n.state === 'at' && !isGate(n) ? 9 : (RANK[n.id.replace(/\d+$/, '')] ?? 3) + (n.press ? 0.5 : 0));

const boxOf = ({ x, y, text, anchor }: Words, more = 0): Box => {
  const w = wide(text) + more, left = anchor === 'start' ? x : anchor === 'end' ? x - w : x - w / 2;
  return { left, right: left + w, top: y - 12, bottom: y + 5 };
};

export const stretchWord = (s: LineStretch, { stretches }: LineWords) => s.label || (stretches as Partial<Record<StretchKind, string>>)[s.kind] || null;
export const isWarning = (kind: StretchKind) => kind === 'turbulence' || kind === 'storms';

/** A warning's word stands over its wave, as near as there is room, a little further each time. Under it only then: there the stop beside it has its name. */
const NEAREST = [-18, -22, -26, -30, -34, -38, -42, -46, -50, 28, 32, 36, 40, 44, 48, -54, 52, -58, 56, -62, 60, 64];

/** With this much room beside its stop a list stays there, and a long name is cut. */
const ENOUGH = 260;
/** Where the list of steps stands: under its stop, to the left of it near the right edge, and pushed in where neither side has room. */
export function hang(v: View, x: number, top: number, width: number): { left: number; top: number; width: number; flip: boolean } {
  const left = x - 8, most = v.end - v.inn;
  const right = v.end - left, before = x + 8 - v.inn;
  if (left >= v.inn && (width <= right || (right >= ENOUGH && right >= before))) return { left, top, width: right, flip: false };
  if (width <= before || before >= ENOUGH) return { left: v.inn, top, width: before, flip: true };
  const from = clamp(left, v.inn, Math.max(v.inn, v.end - Math.min(width, most)));
  return { left: from, top, width: v.end - from, flip: false };
}

/** Where the aircraft is drawn: on the ground its wheels are on the line, in the air its middle. */
export function aircraftBox(p: LinePicture, v: View, at: number, length = USUAL): Box {
  const x = v.x(at), y = v.y(at), long = planeLength(v, length) * v.plane, up = p.camera.part === 'leg' ? groundedAt(p, v, at) * long * WHEELS : 0;
  return { left: x - long / 2, right: x + long / 2, top: y - long * TAIL - up, bottom: y + long * DEEP - up };
}
/** 1 with its wheels on the line, 0 with its middle on it. */
export const groundedAt = (p: LinePicture, v: View, at: number): number => (p.heights.length ? Math.max(0, 1 - (v.ground - v.y(at)) / 24) : Number(p.aircraft.gear));
const ACROSS = /^(x|left|right|wordsX|signX)$/, UP = /^(y|top|bottom|wordY|timeY)$/;
/** What was laid out, further by so much, with its words and its sign. */
const shifted = <T,>(o: T, by: { x: number; y: number }): T => o && Object.fromEntries(Object.entries(o as Record<string, number>).map(([k, v]) => [k, /^(words|sign)$/.test(k) ? shifted(v, by) : ACROSS.test(k) ? v + by.x : UP.test(k) ? v + by.y : v])) as T;
const carries = (was: View, v: View) => (x: number, over = false) => { const at = was.frame.from + (x / was.width) * (was.frame.to - was.frame.from); return { x: v.x(at) - x, y: over ? v.over(at) - was.over(at) : v.y(at) - was.y(at) }; };
/** Where what stays of the plan is not drawn: at the aircraft where it is now, and at all that was laid out, which goes along. */
export function cutsOf({ aircraft, taken }: Layout, was: View, v: View, plane: Box | null): Box[] {
  const by = carries(was, v), laid = taken.filter((b) => b !== aircraft);
  // Only the fin of the aircraft reaches as high as its box.
  const body = plane && [{ ...plane, right: plane.left + (plane.right - plane.left) * 0.35 }, { ...plane, top: plane.top + (plane.right - plane.left) * (TAIL - 0.15) }];
  return [...(body ?? []), ...(was === v ? laid : laid.map((b) => shifted(b, by((b.left + b.right) / 2, b.faint))))];
}
/** The words and marks of a picture where another part of the line is in it: each goes with its place on the line. */
export function carried(l: Layout, was: View, v: View): Layout {
  if (was === v) return l;
  const by = carries(was, v);
  const each = <T extends { x: number; faint?: boolean }>(all: readonly T[]) => all.map((o) => shifted(o, by(o.x, o.faint))), box = (b: Layout['apps'], x = (b?.left ?? 0) + 8) => shifted(b, by(x));
  return {
    ...l, steps: box(l.steps, l.steps?.flip ? l.steps.left + l.steps.width - 8 : undefined) as Layout['steps'], apps: box(l.apps), stops: each(l.stops), sectors: each(l.sectors), points: each(l.points),
    stretches: new Map([...l.stretches].map(([i, w]) => [i, shifted(w, by(w.x))])), away: l.away && shifted(l.away, by(l.away.x)),
  };
}

/** Finds a place for everything, the most important first. What finds none gives way: a stop becomes a point, a sector mark is left out. */
export function layoutOf(p: LinePicture, now: Drawn, v: View, hanging: Hanging | null = null, length = USUAL, signs: Hanging | null = null): Layout {
  const taken: Box[] = [], free = (b: Box) => b.left >= v.inn && b.right <= v.end && b.top >= 0 && b.bottom <= v.height && !taken.some((t) => meet(t, b));
  const placeOf = (x: number) => (x - v.x(0)) / (v.x(1) - v.x(0));
  /** Whether the line runs through the box. */
  const crossed = (b: Box, flown = false) => { for (let i = 0; i <= 12; i++) { const at = placeOf(b.left + ((b.right - b.left) * i) / 12), on = (y: number) => y > b.top - 2 && y < b.bottom + 2; if (at >= p.start && (on(v.y(at)) || (!flown && p.left && at >= p.left.from && on(v.over(at))))) return true; } return false; };
  const ax = v.x(now.at), ay = v.y(now.at), long = planeLength(v, length) * v.plane;
  const leg = now.part === 'leg', aircraft = v.plane > 0 ? aircraftBox(p, v, now.at, length) : null;
  /** What no word may touch, with a little air around it. */
  const solid: Box[] = [], air = (b: Box): Box => ({ left: b.left - 4, right: b.right + 4, top: b.top - 4, bottom: b.bottom + 4 });
  /** Where the aircraft will be on this leg: a name stands clear of all of it, so it stays where it is. */
  const way = leg ? Array.from({ length: 33 }, (_, i) => air(aircraftBox(p, v, p.camera.from + ((p.camera.to - p.camera.from) * i) / 32, length))) : [];
  if (aircraft) { taken.push(aircraft); solid.push(air(aircraft)); }
  const views: Box[] = v.views ? [{ left: 0, right: (v.edge ?? 0) + VIEWS.width, top: 0, bottom: VIEWS[v.small ? 'small' : 'wide'] }] : [];
  taken.push(...views);
  solid.push(...views);

  let steps: Layout['steps'] = null;
  if (hanging) {
    const { at, below } = hangsAt(p, now, hanging, leg ? deeper(planeLength(v, USUAL) * v.plane * 1.25) : 0);
    steps = hang(v, v.x(at), v.y(at) + below, hanging.width);
    const right = steps.flip ? steps.left + steps.width : steps.left + Math.min(steps.width, hanging.width);
    const list = { left: right - Math.min(steps.width, hanging.width), right, top: steps.top, bottom: steps.top + hanging.height };
    taken.push(list);
    solid.push(air(list));
  }

  const gone = Math.max(...p.stretches.map((s) => s.to)), stops: PlacedStop[] = [], said: Box[] = [...views], busy = p.nodes.find((n) => n.id === hanging?.under) ?? p.nodes.find((n) => rank(n) >= 9);
  const byRank = p.nodes.map((n) => ({ n, r: n.id === hanging?.under ? 12 : // Where the flight left its line the aircraft is right behind: those words take the side that is free.
    n.id === p.own ? Math.max(['turn', 'around'].includes(n.id.replace(/\d+$/, '')) ? 8.9 : 9, rank(n)) : rank(n) })).sort((a, b) => b.r - a.r || Math.abs(a.n.at - now.at) - Math.abs(b.n.at - now.at));
  const place = ({ n, r, faint }: { n: LineStop; r: number; faint?: true }) => {
    const x = v.x(n.at), y = faint ? v.over(n.at) : v.y(n.at);
    if (x < v.inn + DOT || x > v.end - DOT) return;
    // The flight has not left the plan far enough there for a stop beside its line.
    if (faint && n.at < gone && [-2, -1, 0, 1, 2].some((i) => Math.hypot((i * MARK) / 2, v.y(placeOf(x + (i * MARK) / 2)) - y) < MARK + AIR)) return;
    const under = aircraft && !faint && ax - long / 2 - MARK - 1 < x && x < ax + long / 2 + MARK + 1 && Math.abs(y - ay) < MARK * 2;
    // On the ground a taxi may stand on either side of the line, by the true width of its name: on a phone a pixel counts.
    const taxi = r < 4 && GROUND.includes(p.own ?? ''), k = taxi ? widthOf(n.label, 13) / 2 : half(n, p.words), last = lastLine(n, p.words), sign = under && (isGate(n) || n.state === 'at') ? wide(n.label) / 2 + BESIDE : 0, before = Math.max(k, sign);
    // Beside an end of the line the words move in from the page's edge: over their mark, or as far as they need where the aircraft stands on it. None are cut.
    const side = Math.max(v.edge ?? 0, EDGE), reach = sign ? Infinity : MARK, real = Math.max(widthOf(n.label, 13), widthOf(last, 13)) / 2;
    // Before the fade only a time that is longer than the name moves them in.
    const over = x + k + 2 - v.end, moves = TIMED.includes(n.id) && over > 0 && over <= MARK && x + wide(n.label) / 2 + 2 <= v.end;
    const low = v.fadesIn ? x : Math.max(EDGE + real, Math.min(x + reach, side + Math.max(real, sign))), high = v.fadesOut ? x - (moves ? over : 0) : Math.min(v.width - EDGE - real, Math.max(x - reach, v.width - side - real));
    // The end of a leg keeps the room of the longest time, and its words stand on the edge whatever they are.
    const onEdge = leg && v.edge && (v.ends?.right && n.at === lastOf(p) ? v.width - v.edge - real : v.ends?.left && n.at === p.start ? v.edge + Math.max(real, sign) : null);
    const inside = onEdge || (x < low ? low : x > high ? high : x), dot = { stop: n, last, x, y, look: 'dot' as const, wordsX: inside, wordY: 0, timeY: 0, faint };
    // On a phone the neighbours of the stop at work give way.
    const few = v.small && p.camera.few && r < 9 && !/^(to|ld)$/.test(n.id), gives = few || (v.small && !!busy && busy !== n && now.at < -1 && Math.abs(x - v.x(busy.at)) < 96)
      // While a stop is at work Connect is the one named after File: Start, right before it, is a point there.
      || (v.small && !!busy && r < 9 && n.id === 'start' && stops.some((s) => s.stop.id === 'connect' && s.look === 'full'));
    const mark: Box = { left: x - MARK - 1, right: x + MARK + 1, top: y - MARK - 1, bottom: y + MARK + 1, faint };
    // Where its neighbours have their words on both sides of the line, the name of the stand stands further out.
    // A large aircraft has its tail higher than the words of a small one.
    const tail = Math.min(-40, -long * 0.34 - 8);
    // On a leg the names stand under the line, the lower the more of the aircraft is there.
    const rows = leg && !faint && !isGate(n) ? [...[38, 46, 54, 62].map((d) => [d, d + 18]), [-40, -23]] : isGate(n) ? [[38, 38], sign ? [tail, tail] : [-23, -23], ...(sign ? [[-58, -58], [-92, -92], [74, 74]] : [])] : [[38, 56], [-40, -23]], sides = n.above && !leg ? [rows[1], rows[0]] : rows;
    const spots = (gives ? [] : r < 4 && !taxi ? sides.slice(0, 1) : sides).map(([a, b]) => [a, b, inside]);
    // An estimate is a word longer: between two others the words of a top stand a little beside its mark, or a line higher, before they go. While away that line is for who is online.
    if (!few && (n.id === 'toc' || n.id === 'tod')) spots.push(...spots.flatMap(([a, b, m]) => [[a, b, m - 8], [a, b, m + 8]]), ...(p.away ? [] : [[-40 - LINE - 5, -23 - LINE - 5, inside]]));
    const boxAt = ([name, time, m]: number[]): Box => ({ left: m - before - 2, right: m + k + 2, top: y + name - 12, bottom: y + (last ? time : name) + 5, faint });
    const covers = (spot: number[]) => way.filter((b) => meet(b, boxAt(spot))).length;
    if (leg) spots.sort((a, b) => covers(a) - covers(b));
    // Over the line the words of a landing move away from the descent.
    else if (n.id === 'ld' && n.above) spots.unshift(...[0, 12, 24, 36].map((by) => [-40, -23, inside + by]).filter((spot) => !crossed(boxAt(spot), true)));
    // One that is always named takes the first side where no other has its words already.
    const clear = r < 9 ? 0 : spots.findIndex((spot) => !said.some((b) => meet(b, boxAt(spot))));
    if (clear > 0) spots.unshift(...spots.splice(clear, 1));
    for (const spot of spots) {
      const [name, time, wordsX] = spot, wordY = y + name, timeY = y + time, words = boxAt(spot);
      if (r < 9 && (!free(words) || (faint && covers(spot) > 0) || ((faint || Math.abs(name) > 56) && crossed(words)) || (!under && !free(mark)))) continue;
      taken.push(words);
      said.push(words);
      if (!under) taken.push(mark);
      stops.push({ ...dot, wordsX, look: under ? 'words' : 'full', wordY, timeY, ...(sign > 0 && { signX: wordsX - sign }) });
      return;
    }
    // The landing that was not made keeps its mark where its name has no room.
    const ring = { ...mark, left: mark.left + 2, right: mark.right - 2, top: mark.top + 2, bottom: mark.bottom - 2 };
    if (faint && n.id === 'left-ld' && free(ring)) { taken.push(ring); stops.push({ ...dot, stop: { ...n, label: '' }, last: '', look: 'full' }); }
    else if (!under && !taken.some((t) => meet(t, { left: x - DOT, right: x + DOT, top: y - DOT, bottom: y + DOT }))) stops.push(dot);
  };
  byRank.filter(({ r }) => r >= 9).forEach(place);
  let apps: Layout['apps'] = null;
  /** They stand under the words of their stop, or give way to the steps of its neighbour. */
  const placeSigns = () => {
    const stop = signs && stops.find((s) => s.stop.id === signs.under && s.look !== 'dot');
    if (!stop) return;
    const left = clamp(stop.wordsX - signs.width / 2, v.inn, Math.max(v.inn, v.end - signs.width)), top = stop.timeY + 10, box = { left, right: left + signs.width, top, bottom: top + signs.height };
    if (!free(box)) return;
    taken.push(box);
    apps = { left, top };
  };

  const stretches = new Map<number, Words>();
  /** The words of a stretch: over or under its middle, else beside it. They stand clear of the aircraft and the
   *  steps. Only a warning's gives way, where the steps leave it no room: the sentence over the line says it, and its wave stands. */
  const say = (i: number) => {
    const s = stretchNow(p.stretches[i], p.aircraft.at, now.at), text = stretchWord(p.stretches[i], p.words);
    const from = Math.max(v.inn, v.x(s.from)), to = Math.min(v.end, v.x(s.to));
    if (!text || to <= from) return;
    const k = wide(text) / 2, tries: Words[] = [];
    // Last, words longer than their stretch end or begin with it, or end a little before: on a narrow phone the names of the stops on both sides leave no other room.
    const over = to - from, beside = k * 2 > over ? [(over - k) / over, k / over] : [], short = beside.length ? [1, 2, 3].map((n) => (over - k - EDGE * n) / over) : [];
    for (const parts of [[0.5, 0.3, 0.7, 0.1, 0.9], beside, short]) for (const dy of isWarning(s.kind) ? NEAREST : [-12, 24, -30, 42, -48, 60, -66, 78, ...(v.small && v.height < 130 ? [-44] : [])]) for (const part of parts) {
      const x = clamp(from + (to - from) * part, v.inn + k, Math.max(v.inn + k, v.end - k));
      tries.push({ x, y: v.y(placeOf(x)) + dy, text, anchor: 'middle' });
    }
    const clear = tries.filter((t) => !solid.some((b) => meet(b, boxOf(t))));
    // While away the dotted line alone says that nobody is online, where the word has no room beside the place to be back by or the small steps.
    const at = clear.find((t) => free(boxOf(t)) && !crossed(boxOf(t))) ?? clear.find((t) => free(boxOf(t))) ?? (leg || (hanging && isWarning(s.kind)) || ((hanging || p.away) && s.kind === 'aheadNoAtc') || s.kind === 'untold' ? null : clear[0] ?? tries[0]);
    if (!at) return;
    taken.push(boxOf(at));
    stretches.set(i, at);
  };

  let away: Layout['away'] = null;
  if (p.away) {
    const x = v.x(p.away.at), top = v.y(p.away.at) + MARK + 2, k = wide(p.away.label) / 2, bottom = Math.max(top + 12, Math.min(top + 69, v.height - 24));
    if (x >= v.inn && x <= v.end) {
      const words: Words = { x: clamp(x, v.inn + k, Math.max(v.inn + k, v.end - k)), y: bottom + 18, text: p.away.label, anchor: 'middle' };
      const line = { left: x - 3, right: x + 3, top, bottom };
      // The small steps come first: while they stand there, by when to be back is said by its value alone.
      if (!steps || (free(boxOf(words)) && !solid.some((b) => meet(b, line)))) {
        taken.push(boxOf(words), line);
        away = { x, top, bottom, words };
      }
    }
  }
  const others = byRank.filter(({ r }) => r < 9), next = others.filter(({ n, r }) => leg && r >= 4 && n.at > now.at && n.at <= p.camera.to);
  // On a leg the next stop comes before a warning's word: the sentence over the line says that too.
  next.forEach(place);
  p.stretches.forEach((s, i) => { if (isWarning(s.kind)) say(i); });
  others.filter((x) => !next.includes(x)).forEach(place);
  // What stays of the plan gives way to every stop of the flight.
  p.left?.nodes.forEach((n) => place({ n, r: 0, faint: true }));
  const plan = !!p.left && (!p.left.fades || stops.some((s) => s.faint)) && p.left.nodes.every((n) => n.id !== 'left-ld' || n.at > p.camera.to || stops.some((s) => s.stop.id === n.id));
  placeSigns();
  for (const kind of ['aheadNoAtc', 'aheadAtc', 'aheadUnknown', 'flown', 'flownOffline', 'untold']) p.stretches.forEach((s, i) => { if (s.kind === kind) say(i); });

  const sectors: PlacedSector[] = [];
  for (const mark of p.marks.filter((m) => m.kind === 'sector' && m.at > now.at).sort((a, b) => a.at - b.at)) {
    const x = v.x(mark.at), y = v.y(mark.at), sign = mark.station ? 24 : 0;
    if (x < v.inn || x > v.end) continue;
    const full = [mark.label, mark.frequency].filter(Boolean).join(', ');
    // The frequency goes under the name where one line has no room for both. On a phone the name alone is the last way; before the take-off, where the line is short and has room under it, its words go further from it first.
    const likely = mark.likely ? p.words.likely : null, rest = [mark.frequency, likely].filter(Boolean).join(', '), near = [-16, 26], far = [36, 46, 56, 66, -26, -36, -46, -56];
    const one = { said: [full, likely].filter(Boolean).join(', '), frequency: mark.frequency ?? null, two: false, at: near }, both = { said: mark.label.length > rest.length ? mark.label : rest, frequency: mark.frequency ?? null, two: true, at: near };
    const ways = !mark.frequency ? [one] : !v.small ? [one, both] : [one, both, ...(now.at < 2 ? [{ ...one, at: far }, { ...both, at: far }] : []), { said: [mark.label, likely].filter(Boolean).join(', '), frequency: null, two: false, at: near }];
    for (const { said, frequency, two, at } of ways) {
      const more = two ? LINE : 0, boxAt = (w: Words): Box => { const b = boxOf(w, sign); return { ...b, bottom: b.bottom + more }; };
      const found = at.flatMap((dy) => (at === far ? ['start', 'end', 'middle'] as const : ['start', 'end'] as const).map((anchor): Words => ({ x: x + (anchor === 'start' ? 8 : anchor === 'end' ? -8 : 0), y: y + dy - (dy < 0 ? more : 0), text: said, anchor })))
        .find((w) => free(boxAt(w)) && !crossed(boxAt(w)));
      if (!found) continue;
      const box = boxAt(found);
      taken.push(box);
      sectors.push({ mark, x, y, words: { ...found, text: two || !frequency ? mark.label : full, x: box.left + sign, anchor: 'start' }, sign: sign ? { x: box.left, y: found.y - 14 } : null, frequency, likely, two });
      break;
    }
  }

  // The points come last: one that something else stands on is left out, and one whose words have no room is a point alone.
  const points: PlacedPoint[] = [], marked = p.marks.filter((m) => m.kind === 'point' && m.at > now.at).sort((a, b) => a.at - b.at).flatMap((mark) => {
    const x = v.x(mark.at), y = v.y(mark.at), box = { left: x - DOT, right: x + DOT, top: y - DOT, bottom: y + DOT };
    if (!free(box)) return [];
    taken.push(box);
    return [{ mark, x, y }];
  });
  for (const { mark, x, y } of marked) {
    const words = !mark.label ? undefined : [-14, 24, -30, 40].map((dy): Words => ({ x, y: y + dy, text: mark.label, anchor: 'middle' })).find((w) => free(boxOf(w, 8)) && !crossed(boxOf(w)));
    if (words) taken.push(boxOf(words, 8));
    points.push({ mark, x, y, words: words ?? null });
  }
  return { aircraft, steps, stops: stops.filter((s) => plan || !s.faint).sort((a, b) => a.stop.at - b.stop.at), sectors, points, stretches, away, plan, apps, taken };
}

/** A finger's width: the button over a stop. */
export const HIT = 44;
/** Where the press of each stop is: near the edge of the window all of it is in it, and none reaches over the presses above the line or the choice of the view. */
export function pressesOf(stops: readonly PlacedStop[], { width, edge = 0, views }: Size): { x: number; y: number; up: boolean }[] {
  const up = lifted(stops);
  return stops.map(({ x, y }, i) => ({ x: Math.min(width - HIT / 2, Math.max(HIT / 2, x)), y: Math.max(HIT / 2 + (views && x - HIT / 2 < edge + VIEWS_REACH.width ? VIEWS_REACH.height : 0), up[i] ? y - HIT / 2 : y), up: up[i] }));
}
/** Whether the button of a stop stands over the line, for stops from left to right: where two are closer than a finger is wide, the lower one in rank makes room. */
export function lifted(stops: readonly PlacedStop[]): boolean[] {
  // Connect has the name before Off blocks, and its button makes room for it: Off blocks has the taxi close on its other side.
  const order = (n: LineStop) => (n.id === 'connect' && rank(n) < 9 ? 5.5 : rank(n));
  const up = stops.map(() => false), placed = new Set<number>();
  // By rank: a stop makes room only for a neighbour that stays on the line.
  for (const i of stops.map((_, i) => i).sort((a, b) => order(stops[b].stop) - order(stops[a].stop))) {
    up[i] = [i - 1, i + 1].some((j) => placed.has(j) && !up[j] && Math.abs(stops[j].x - stops[i].x) < HIT);
    placed.add(i);
  }
  return up;
}

/** Which of the buttons, from left to right by their middles, lie over each other: for each its crowd as places in the list, or nothing where it is alone. */
export function crowds(places: readonly { x: number; y: number }[]): readonly (readonly number[])[] {
  const of = places.map((_, i) => i);
  places.forEach((a, i) => places.slice(0, i).forEach((b, j) => { if (Math.abs(a.x - b.x) < HIT && Math.abs(a.y - b.y) < HIT) { const [from, to] = [of[i], of[j]]; of.forEach((one, k) => { if (one === from) of[k] = to; }); } }));
  return of.map((mine) => { const all = of.flatMap((one, i) => (one === mine ? [i] : [])); return all.length > 1 ? all : []; });
}

/** Stops at the same distance from one edge to the other: the first and the last ring stand on it. A share of the width, and how far it is off that in pixels. Their words begin and end there too. */
export const evenly = (i: number, of: number): { share: number; by: number; anchor: Words['anchor'] } => { const share = of > 1 ? i / (of - 1) : 0; return { share, by: (MARK + 1) * (1 - 2 * share), anchor: (['start', 'end', 'middle'] as const)[share === 0 ? 0 : share === 1 ? 1 : 2] }; };
/** The aircraft's length in pixels for a drawing so many units long. */
export const planeLength = (v: { width: number }, units: number) => usual(v.width) * clamp(Math.sqrt(units / USUAL), 0.7, 1.25);
