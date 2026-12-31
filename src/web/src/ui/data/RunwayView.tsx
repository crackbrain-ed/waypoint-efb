import type { ReactNode } from 'react';
import { NARROW, outward, type Box } from '../lib/chart.ts';
import { Air, blowsTo, LEAST, OVER, scattered, strength, WindSign, type Wind } from '../weather/WindStream.tsx';
import { Beyond, beyondSay, Chart, chosenAt, Dot, FootWords, type Picked, type PointSign, type Signs, type Together } from './Chart.tsx';

export interface RunwayLanding {
  id: string;
  /** "22 Dec, XEXB to XEXA". */
  name: string;
  /** Feet past the threshold; below 0 is before it. Null: it can't be told, and the landing is not drawn. */
  past: number | null;
  /** Feet off the centreline: plus is right of it, seen in the landing direction. Null: it can't be told, and the landing is a line across the runway at its distance. */
  side: number | null;
  /** Soft or good, firm or hard, or not told. */
  touch: 'soft' | 'firm' | null;
  /** The place and the touchdown in words, for the table: "about 2,100 ft past the threshold, 10 ft right", "1.24 G". The place is written under the drawing too where the landing lies beyond it. */
  place: string;
  figure: string;
  /** The wind at its touchdown, over the runway while it is the chosen one, and its words: "the wind at touchdown: 8 kt ahead". Wind null: nothing blows, and the words say why. */
  air?: { wind: Wind | null; text: string };
}
interface Data {
  /** From the oldest to the newest. */
  landings: readonly RunwayLanding[];
  words: {
    /** Under the threshold: "threshold", and "0" on a phone. */
    threshold: string;
    short: string;
    unit: string;
    /** Around the true number, which is worked out from the drawing: "Landing from the left. Sideways is drawn", 8, "times larger." */
    larger: readonly [string, string];
    /** Before the landings that lie beyond the drawing, each with its name and its true place: "Beyond the drawing:". */
    beyond: string;
    /** Around the count of those that are not named there: "and", 4, "more". */
    more: readonly [string, string];
    /** Where one of several on one place is picked. */
    together: Together;
  };
  /** The columns of its table: the flight, the place, the touchdown. */
  head: readonly [string, string, string];
  /** The chosen landing, where one can be chosen. */
  chosen?: string;
}
export interface RunwayViewProps extends Omit<Data, 'chosen'> {
  /** The drawing in one sentence. */
  label: string;
  signs: { newest: string; soft: string; firm: string; none: string; /** A line across. */ along: string };
  /** Shown where no landing has a place. */
  empty: string;
  /** From two landings with a place on one can be chosen; one that is not among them gives way to the newest. */
  pick?: Picked;
}
type Placed = RunwayLanding & { past: number };

/** The air of the chosen landing, or of the newest. */
const airOf = (data: Data) => { const all = placed(data); return (all.find((l) => l.id === data.chosen) ?? all.at(-1))?.air; };
const blows = (air: RunwayLanding['air']) => (air?.wind && strength(air.wind) >= LEAST ? air.wind : null);

/** How high the runway is drawn, half of it. */
const HALF = 56, SMALL = 44, FOOT = 34, TOP = 10;
/** So many feet of the runway are shown, and so many to each side of the centreline. The scale is the same for every pilot: a landing beyond it stands at the edge with a sign of its own, and its true place in words. */
const LONG = 6000, ASIDE = 40, AIMING = 1000;
/** How far from its left and right end a landing beyond the drawing stands. One beyond a side stands on the edge there, half of its sign outside: farther off than any point. */
const EDGE = 10;
const SIGN: Record<string, PointSign> = { soft: 'in', firm: 'out' };
const signOf = (l: RunwayLanding) => SIGN[l.touch ?? ''] ?? 'none';
const onIt = (l: RunwayLanding): l is Placed => l.past !== null, placed = ({ landings }: Data) => landings.filter(onIt);
/** The one the drawing has chosen. Null where nothing can be picked: with one landing on it, or none. */
export const chosenOn = (landings: readonly RunwayLanding[], value: string) => { const all = landings.filter(onIt); return all.length > 1 ? all[chosenAt(all, value)].id : null; };
const heightOf = (width: number) => 2 * (width < NARROW ? SMALL : HALF) + TOP + FOOT;
const edges = () => ({ left: 0, right: 0, top: TOP, bottom: FOOT });
const table = ({ landings, head }: Data) => ({ head, rows: landings.map((l) => ({ id: l.id, cells: [l.name, l.place, l.figure] })) });

/** Where feet along and aside stand, and how much more is drawn for a foot aside than for one along. Everything in the drawing asks here. */
function placesIn(box: Box) {
  // The marks of the threshold stand before it, and a point at the end or at the side is drawn whole.
  const left = box.left + 40, along = (box.right - 14 - left) / LONG, middle = (box.top + box.bottom) / 2, across = (box.bottom - middle - 6) / ASIDE;
  const x = (past: number) => left + past * along, y = (side: number) => middle + side * across;
  /** Where a landing stands, and which way it lies beyond the drawing: -1, 0 or 1 along and aside. */
  const spot = ({ past, side }: Placed) => {
    const way = { x: past > LONG ? 1 : x(past) < box.left + EDGE ? -1 : 0, y: side !== null && Math.abs(side) > ASIDE ? Math.sign(side) : 0 };
    return { way, beyond: way.x !== 0 || way.y !== 0, x: way.x ? (way.x > 0 ? box.right - EDGE : box.left + EDGE) : x(past), y: way.y ? (way.y > 0 ? box.bottom : box.top) : y(side ?? 0) };
  };
  return { middle, x, y, spot, larger: across / along };
}

/** A sign that is no round point: a triangle that points out of the drawing, or a diamond where the touchdown was not told. */
const Shape = ({ d, kind, newest }: { d: string; kind: PointSign; newest?: boolean }) => <path className="wl-chart__dot" data-sign={kind} data-newest={newest || undefined} d={d} />;
const diamond = (x: number, y: number) => `M${x} ${y - 6}l6 6-6 6-6-6z`;
/** A landing without its centreline: from edge to edge, so that it stands at no place beside the line. */
const Across = ({ x, top, bottom, newest }: { x: number; top: number; bottom: number; newest?: boolean }) => <path className="wl-runway-view__across" data-newest={newest || undefined} d={`M${x} ${top}V${bottom}`} />;
const isAcross = (l: Placed) => l.side === null && l.past <= LONG;
/** The line around the chosen landing. Where none can be chosen it is around the newest, which is larger in both. */
const around = (x: number, y: number, r: number): ReactNode => <circle className="wl-runway-view__newest" cx={x} cy={y} r={r} />;

function draw(data: Data, box: Box) {
  const { middle, x, spot } = placesIn(box), { words } = data, narrow = box.width < NARROW, half = middle - box.top, bar = (2 * half - 16) / 6, all = placed(data), newest = data.landings.at(-1), ringed = data.chosen ?? newest?.id, step = narrow ? 2000 : 1000;
  const ticks = Array.from({ length: LONG / step }, (_, i) => i * step), wind = blows(airOf(data)), wide = box.right - box.left;
  return (
    <>
      <rect className="wl-runway-view__ground" x={box.left} y={box.top} width={box.right - box.left} height={2 * half} />
      {Array.from({ length: 6 }, (_, i) => <rect className="wl-runway-view__paint" x={x(0) - 32} y={box.top + 8 + i * bar} width="22" height={bar - 5} key={i} />)}
      <path className="wl-runway-view__centre" d={`M${x(300)} ${middle}H${box.right}`} />
      {[-1, 1].map((way) => <rect className="wl-runway-view__paint" data-aiming="" x={x(AIMING)} y={middle + way * half * 0.45 - 4} width={narrow ? 16 : 32} height="8" key={way} />)}
      {ticks.map((at) => <path className="wl-runway-view__tick" d={`M${x(at)} ${box.bottom}v6`} key={at} />)}
      {/* In its true direction, landing from the left: the drawing is wider aside only for feet. */}
      {wind && <Air at={scattered(Math.min(OVER, Math.round(wide / 24))).map((p) => ({ x: box.left + p.x * wide, y: box.top + p.y * 2 * half }))} turn={blowsTo(wind) + 90} kt={strength(wind)} shape={<rect x={box.left} y={box.top} width={wide} height={2 * half} />} />}
      <FootWords box={box} words={ticks.map((at) => ({ x: x(at), text: at ? `${at / 1000},000 ${words.unit}` : narrow ? words.short : words.threshold }))} />
      {/* The ground around each point keeps those apart that lie close together. The one with the line comes last, so that none lies over it. */}
      {[...all.filter((l) => l.id !== ringed), ...all.filter((l) => l.id === ringed)].map((l) => {
        const at = spot(l), last = l === newest, kind = signOf(l);
        if (l.side === null && !at.beyond) return (
          <g key={l.id}>
            {l.id === ringed && <rect className="wl-runway-view__newest" x={at.x - 5} y={box.top} width="10" height={2 * half} />}
            <Across x={at.x} top={box.top} bottom={box.bottom} newest={last} />
          </g>
        );
        return (
          <g data-beyond={at.beyond || undefined} key={l.id}>
            {!at.beyond && <circle className="wl-runway-view__ground" cx={at.x} cy={at.y} r="6.5" />}
            {at.beyond ? <Shape d={outward(at.x, at.y, at.way)} kind={kind} newest={last} /> : kind === 'none' ? <Shape d={diamond(at.x, at.y)} kind={kind} newest={last} /> : <Dot x={at.x} y={at.y} kind={kind} size={last ? 5 : 4} newest={last} />}
            {l.id === ringed && around(at.x, at.y, 10)}
          </g>
        );
      })}
    </>
  );
}

const sentence = (text: string) => `${text[0].toUpperCase()}${text.slice(1)}${text.endsWith('.') ? '' : '.'}`;
/** How much larger sideways is drawn. It follows from the width, so it is said here and not by the page, and always. So is the true place of those that lie beyond the drawing, the newest first: of three at most, then their count. The table has them all. */
function under(data: Data, box: Box) {
  const { larger, spot } = placesIn(box), { larger: [before, after], beyond, more } = data.words, far = placed(data).filter((l) => spot(l).beyond).reverse(), air = airOf(data);
  return (
    <>
      {air && !blows(air) && <p className="wl-runway-view__larger">{sentence(air.text)}</p>}
      <p className="wl-runway-view__larger">{before} {Math.round(larger)} {after}</p>
      {far.length > 0 && <Beyond text={beyondSay(beyond, far.map((l) => `${l.name}, ${l.place}`), more)} />}
    </>
  );
}

/** The key names what is drawn. The sign of one beyond the drawing stands beside its sentence. */
const signsOf = (signs: RunwayViewProps['signs']) => (data: Data): Signs => {
  const all = placed(data), newest = data.landings.at(-1), older = all.filter((l) => l !== newest), points = all.filter((l) => !isAcross(l)), air = airOf(data), across = (last: boolean) => ({ drawn: <Across x={12} top={1} bottom={15} newest={last} />, air: 10 });
  return [
    ...(air && blows(air) ? [{ kind: { drawn: <WindSign /> }, text: air.text }] : []),
    ...(all.some((l) => l === newest) && older.length ? [{ kind: isAcross(newest as Placed) ? across(true) : { drawn: <><Dot x={12} y={8} kind="in" size={data.chosen === undefined ? 3.5 : 5} newest />{data.chosen === undefined && around(12, 8, 7)}</>, air: data.chosen === undefined ? 4 : 6 }, text: signs.newest }] : []),
    ...(points.some((l) => l !== newest && l.touch === 'soft') ? [{ kind: 'in' as const, text: signs.soft }] : []),
    ...(points.some((l) => l.touch === 'firm') ? [{ kind: 'out' as const, text: signs.firm }] : []),
    ...(points.some((l) => l.touch === null) ? [{ kind: { drawn: <Shape d={diamond(12, 8)} kind="none" />, air: 6 }, text: signs.none }] : []),
    ...(points.length < all.length ? [{ kind: across(false), text: signs.along }] : []),
  ];
};

const pointsOf = (data: Data) => placed(data).map((l) => ({ id: l.id, name: l.name, said: <>{l.name}: <b>{l.place}</b>, {l.figure}.</> }));
const spotsOf = (data: Data, box: Box) => { const { spot } = placesIn(box); return placed(data).map((l) => ({ id: l.id, x: spot(l).x, y: spot(l).y, place: `${l.past} ${l.side}` })); };

/** The runway from above with the place of each touchdown, landing from the left. */
export function RunwayView({ label, signs, empty, pick, ...given }: RunwayViewProps) {
  const all = placed(given), chosen = pick && (chosenOn(given.landings, pick.value) ?? undefined), data: Data = { ...given, chosen };
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={heightOf} under={under} empty={all.length ? undefined : empty} signs={signsOf(signs)}
    pick={pick && chosen !== undefined ? { ...pick, value: chosen, of: pointsOf, spots: spotsOf, together: data.words.together, pressed: true } : undefined} />;
}
