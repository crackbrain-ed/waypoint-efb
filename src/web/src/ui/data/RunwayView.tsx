import { NARROW, type Box } from '../lib/chart.ts';
import { Chart, Dot, FootWords, type PointSign, type Signs } from './Chart.tsx';

export interface RunwayLanding {
  id: string;
  /** "22 Dec, XEXB to XEXA". */
  name: string;
  /** Feet past the threshold; below 0 is before it. Null: it can't be told, and the landing is not drawn. */
  past: number | null;
  /** Feet off the centreline: plus is right of it, seen in the landing direction. */
  side: number | null;
  /** Soft or good, firm or hard, or not told. */
  touch: 'soft' | 'firm' | null;
  /** The place and the touchdown in words, for the table: "about 2,100 ft past the threshold, 10 ft right", "1.24 G". */
  place: string;
  figure: string;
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
  };
  /** The columns of its table: the flight, the place, the touchdown. */
  head: readonly [string, string, string];
}
export interface RunwayViewProps extends Data {
  /** The drawing in one sentence. */
  label: string;
  signs: { newest: string; soft: string; firm: string; none: string };
  /** Shown where no landing has a place. */
  empty: string;
}
type Placed = RunwayLanding & { past: number; side: number };

/** How high the runway is drawn, half of it. */
const HALF = 56, SMALL = 44, FOOT = 34;
/** So many feet of the runway are shown, and so many to each side of the centreline; a landing beyond them makes it more, so none stands where it was not. */
const LONG = 6000, ASIDE = 40, AIMING = 1000;
const SIGN: Record<string, PointSign> = { soft: 'in', firm: 'out' };
const signOf = (l: RunwayLanding) => SIGN[l.touch ?? ''] ?? 'none';
const placed = ({ landings }: Data) => landings.filter((l): l is Placed => l.past !== null && l.side !== null);
const heightOf = (width: number) => 2 * (width < NARROW ? SMALL : HALF) + FOOT;
const edges = () => ({ left: 0, right: 0, top: 0, bottom: FOOT });
const table = ({ landings, head }: Data) => ({ head, rows: landings.map((l) => ({ id: l.id, cells: [l.name, l.place, l.figure] })) });

/** Where feet along and aside stand, and how much more is drawn for a foot aside than for one along. Everything in the drawing asks here. */
function placesIn(data: Data, box: Box) {
  const all = placed(data), from = all.reduce((least, l) => Math.min(least, l.past), 0), to = all.reduce((most, l) => Math.max(most, l.past), LONG), aside = all.reduce((most, l) => Math.max(most, Math.abs(l.side)), ASIDE);
  // The marks of the threshold stand before it, and a point at an end or at the side is drawn whole.
  const left = box.left + 40, along = (box.right - 14 - left) / (to - from), middle = (box.top + box.bottom) / 2, across = (box.bottom - middle - 6) / aside;
  return { to, middle, x: (past: number) => left + (past - from) * along, y: (side: number) => middle + side * across, larger: across / along };
}

function draw(data: Data, box: Box) {
  const { to, middle, x, y } = placesIn(data, box), { words } = data, narrow = box.width < NARROW, half = middle - box.top, bar = (2 * half - 16) / 6, all = placed(data), newest = data.landings.at(-1), step = (narrow ? 2 : 1) * (to > 2 * LONG ? 2000 : 1000);
  const ticks = Array.from({ length: Math.floor(to / step) + 1 }, (_, i) => i * step).filter((at) => at === 0 || x(at) < box.right - 30);
  return (
    <>
      <rect className="wl-runway-view__ground" x={box.left} y={box.top} width={box.right - box.left} height={2 * half} />
      {Array.from({ length: 6 }, (_, i) => <rect className="wl-runway-view__paint" x={x(0) - 32} y={box.top + 8 + i * bar} width="22" height={bar - 5} key={i} />)}
      <path className="wl-runway-view__centre" d={`M${x(300)} ${middle}H${box.right}`} />
      {[-1, 1].map((way) => <rect className="wl-runway-view__paint" data-aiming="" x={x(AIMING)} y={middle + way * half * 0.45 - 4} width={narrow ? 16 : 32} height="8" key={way} />)}
      {ticks.map((at) => <path className="wl-runway-view__tick" d={`M${x(at)} ${box.bottom}v6`} key={at} />)}
      <FootWords box={box} words={ticks.map((at) => ({ x: x(at), text: at ? `${at.toLocaleString('en-US')} ${words.unit}` : narrow ? words.short : words.threshold }))} />
      {/* The ground around each point keeps those apart that lie close together. */}
      {all.map((l) => <g key={l.id}><circle className="wl-runway-view__ground" cx={x(l.past)} cy={y(l.side)} r="6.5" /><Dot x={x(l.past)} y={y(l.side)} kind={signOf(l)} newest={l === newest} /></g>)}
    </>
  );
}

/** How much larger sideways is drawn. It follows from the width, so it is said here and not by the page, and always. */
function under(data: Data, box: Box) {
  const { larger } = placesIn(data, box), [before, after] = data.words.larger;
  return <p className="wl-runway-view__larger">{before} {larger < 2 ? larger.toFixed(1) : Math.round(larger)} {after}</p>;
}

const signsOf = (signs: RunwayViewProps['signs']) => (data: Data): Signs => {
  const all = placed(data), newest = data.landings.at(-1), older = all.filter((l) => l !== newest);
  return [
    ...(all.some((l) => l === newest) && older.length ? [{ kind: 'newest' as const, text: signs.newest }] : []),
    ...(older.some((l) => l.touch === 'soft') ? [{ kind: 'in' as const, text: signs.soft }] : []),
    ...(all.some((l) => l.touch === 'firm') ? [{ kind: 'out' as const, text: signs.firm }] : []),
    ...(all.some((l) => l.touch === null) ? [{ kind: 'none' as const, text: signs.none }] : []),
  ];
};

/** The runway from above with the place of each touchdown, landing from the left. */
export function RunwayView({ label, signs, empty, ...data }: RunwayViewProps) {
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={heightOf} under={under} empty={placed(data).length ? undefined : empty} signs={signsOf(signs)} />;
}
