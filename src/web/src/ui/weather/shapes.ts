// The reported weather as flat shapes in a box of 480 by 320, its foot at the ground and its middle on the airport's axis.
// Soft without a filter and without a gradient: the same long, flat oval many times, each a little smaller and very faint.
// Each one adds the same small share of the tone, so an edge has no step to be seen. Pure: the page's part and the theme sheets draw from the same list.

export type Cover = 'few' | 'scattered' | 'broken' | 'overcast' | 'VV';
/** A layer without a known height has null: it is drawn at the middle height. */
/** VV, a hidden sky, is drawn as an overcast one. A cover nobody knows is not drawn. */
export interface CloudLayer { cover: Cover; baseFt: number | null }
export interface Weather {
  clouds?: readonly CloudLayer[];
  precip?: { kind: 'rain' | 'snow'; strength: 'light' | 'plain' | 'heavy' } | null;
  fog?: 'mist' | 'fog' | null;
  storm?: boolean;
}

export const WIDE = 480, HIGH = 320;
/** How many ovals make one soft shape, the smallest of them, and how much of the tone all of them give together. */
const OVALS = 16, INNER = 0.16, WHOLE = 0.8;
const STEP = WHOLE / OVALS;
/** At most so many layers are drawn, the lowest ones. */
const LAYERS = 3;

/** x and y from the middle of the layer, then half the width and half the height. */
type Oval = readonly [x: number, y: number, rx: number, ry: number];
const COVERS: Record<Exclude<Cover, 'VV'>, readonly Oval[]> = {
  few: [[-34, 0, 92, 13], [30, -7, 66, 11]],
  scattered: [[-128, 3, 86, 13], [-52, -6, 70, 12], [92, 0, 104, 14], [142, -8, 62, 10]],
  broken: [[-116, 2, 112, 18], [-44, -8, 104, 17], [84, 3, 124, 19], [128, -9, 84, 14]],
  overcast: [[-146, 5, 92, 16], [-84, -6, 118, 20], [18, 5, 142, 19], [104, -7, 112, 18], [160, 6, 78, 13], [-34, 16, 116, 11]],
};
const ovalsOf = (cover: Cover): readonly Oval[] | undefined => COVERS[cover === 'VV' ? 'overcast' : cover];
/** A thundercloud stands up where the others lie: that tells it from a rain cloud without its colour. */
const TOWER: readonly Oval[] = [[-30, 6, 150, 19], [62, 3, 118, 17], [-14, -14, 108, 30], [30, -34, 88, 32], [-4, -52, 74, 27], [44, -70, 108, 17]];
const FOG: Record<'mist' | 'fog', readonly Oval[]> = {
  mist: [[-46, 268, 170, 12], [64, 286, 164, 13]],
  fog: [[-70, 238, 160, 17], [72, 252, 166, 22], [-52, 272, 184, 25], [40, 296, 206, 24]],
};

export interface Shape { draw: 'ellipse' | 'line' | 'circle' | 'path'; part: string; at: Record<string, number | string> }
/** What moves together. */
export interface Group { move: 'drift' | 'back' | 'fall' | 'late'; shapes: Shape[] }

const round = (n: number) => Math.round(n * 10) / 10;
const soft = (part: string, ovals: readonly Oval[], x: number, y: number): Shape[] => ovals.flatMap(([dx, dy, rx, ry]) =>
  Array.from({ length: OVALS }, (_, i): Shape => { const s = 1 - (1 - INNER) * (i / (OVALS - 1)); return { draw: 'ellipse', part, at: { cx: x + dx, cy: round(y + dy), rx: round(rx * s), ry: round(ry * s), opacity: Math.round((STEP / (1 - STEP * i)) * 1000) / 1000 } }; }));

/** The lower the base, the lower the layer. */
export const heightOf = (baseFt: number | null) => (baseFt === null || !Number.isFinite(baseFt) ? 74 : round(112 - 82 * Math.sqrt(Math.min(1, Math.max(0, baseFt) / 15000))));

const COUNTS = { light: 14, plain: 24, heavy: 38 };
/** Evenly over the width of the cloud, never in rows, and the same each time. Snow gets fainter on its way down: words stand there on a phone. */
function falls({ kind, strength }: NonNullable<Weather['precip']>, top: number): [Shape[], Shape[]] {
  const n = COUNTS[strength], halves: [Shape[], Shape[]] = [[], []], long = strength === 'heavy' ? 26 : strength === 'light' ? 15 : 20;
  for (let i = 0; i < n; i++) {
    const x = round(76 + ((i + 0.5) / n) * 328), y = round(top + ((i * 0.618) % 1) * 116);
    halves[i % 2].push(kind === 'snow' ? { draw: 'circle', part: 'snow', at: { cx: x, cy: y, r: [3.4, 4.8, 4.1][i % 3], opacity: round(1 - 0.7 * ((i * 0.618) % 1)) } } : { draw: 'line', part: 'rain', at: { x1: x, y1: y, x2: round(x - long * 0.34), y2: y + long } });
  }
  return halves;
}

/** Everything to draw for a report; empty when nothing is reported. */
export function shapesOf({ clouds = [], precip = null, fog = null, storm = false }: Weather): Group[] {
  const layers = clouds.filter((l) => ovalsOf(l.cover)).sort((a, b) => heightOf(b.baseFt) - heightOf(a.baseFt)).slice(0, LAYERS), low = layers.length ? heightOf(layers[0].baseFt) : 74, foot = storm ? Math.max(low, 98) : low;
  const drift = [...layers.slice(storm ? 1 : 0).reverse().flatMap((l) => soft('cloud', ovalsOf(l.cover)!, WIDE / 2, heightOf(l.baseFt))), ...(storm ? soft('storm', TOWER, WIDE / 2, foot) : [])];
  if (storm) drift.push({ draw: 'path', part: 'bolt', at: { d: `M${WIDE / 2 + 7} ${foot + 12}l-14 23h9l-6 20l19 -28h-10l8 -15z` } });
  const [fall, late] = precip ? falls(precip, foot + 26) : [[], []];
  const groups: Group[] = [{ move: 'fall', shapes: fall }, { move: 'late', shapes: late }, { move: 'drift', shapes: drift }, { move: 'back', shapes: fog ? soft('fog', FOG[fog], WIDE / 2, 0) : [] }];
  return groups.filter((g) => g.shapes.length);
}
