import { NARROW, runs, type Box, type Point } from '../lib/chart.ts';
import { Chart, FootWords, sideOf, SideWords, type Signs } from './Chart.tsx';

/** `minute`: to the landing, 0 there and minus before it. `feet` null: not known. `gap`: nothing joins it to the point before. */
export interface HeightPoint { minute: number; feet: number | null; gap: boolean }
export interface HeightRun {
  name: string;
  points: readonly HeightPoint[];
  /** What the table says of it, one for each column after the first. */
  cells: readonly string[];
}
interface Data {
  own: HeightRun;
  other: HeightRun;
  /** The one scale of both: minutes from `from` to 0, feet from `low` to `high`. */
  scale: { from: number; low: number; high: number };
  heights: readonly { at: number; text: string }[];
  /** The first word asks for its room first. */
  times: readonly { at: number; text: string }[];
  head: readonly string[];
}
export interface TwoHeightsProps extends Data {
  /** The drawing in one sentence. */
  label: string;
  /** Neither flight has a height to draw. */
  empty?: string;
}

const edges = ({ heights }: Data) => ({ left: sideOf(heights.map((h) => h.text)), right: 6, top: 12, bottom: 30 });
const height = (width: number) => (width < NARROW ? 150 : 180);
const table = ({ own, other, head }: Data) => ({ head, rows: [own, other].map((run, i) => ({ id: `${i}`, cells: [run.name, ...run.cells] })) });
const n = (v: number) => +v.toFixed(1);

/** A line for each run of points that follow each other, and a point where one stands alone. */
const Run = ({ points, look }: { points: readonly (Point | null)[]; look: 'own' | 'other' }) => runs(points).map((run) => (run.length > 1
  ? <path className="wl-two-heights__line" data-look={look} d={run.map((p, i) => `${i ? 'L' : 'M'}${n(p.x)} ${n(p.y)}`).join('')} key={run[0].x} />
  : <circle className="wl-two-heights__alone" data-look={look} cx={n(run[0].x)} cy={n(run[0].y)} r="2" key={run[0].x} />));

function draw({ own, other, scale: { from, low, high }, heights, times }: Data, box: Box) {
  const x = (minute: number) => box.right + (minute / -from) * (box.right - box.left), y = (feet: number) => box.bottom - ((feet - low) / (high - low)) * (box.bottom - box.top);
  const placed = ({ points }: HeightRun) => points.flatMap(({ minute, feet, gap }) => [...(gap ? [null] : []), feet === null ? null : { x: x(minute), y: y(feet) }]);
  return (
    <>
      <SideWords box={box} scale={{ from: low, to: high }} words={heights} lines />
      <FootWords box={box} ends words={times.map(({ at, text }) => ({ x: x(at), text }))} />
      <Run points={placed(other)} look="other" />
      <Run points={placed(own)} look="own" />
    </>
  );
}

const sign = (look: 'own' | 'other') => ({ drawn: <path className="wl-two-heights__line" data-look={look} d="M2 8H22" />, air: 2 });
const signs = ({ own, other }: Data): Signs => ([['own', own], ['other', other]] as const).filter(([, run]) => run.points.some((p) => p.feet !== null)).map(([look, { name }]) => ({ kind: sign(look), text: name }));

/** The heights of two flights over one ground, their landings at one place. */
export function TwoHeights({ label, empty, ...data }: TwoHeightsProps) {
  return <Chart<Data> label={label} data={data} draw={draw} table={table} edges={edges} height={height} empty={empty} signs={signs} />;
}
