import { pieces, wordWidth, yAt, type Box, type Point } from '../lib/chart.ts';
import { Chart, FootWords, Line, SideWords, sideOf, type Signs } from './Chart.tsx';

/** One place of the way. */
export interface WayPoint {
  /** "XAAAB". */
  name: string;
  /** Miles from the start of the way, the first one the smallest. */
  nm: number;
  /** Plus lies in the upper half. Null: it can't be told, and no line is drawn over it. */
  told: number | null; met: number | null;
  /** Both in words for the table: "18 kt ahead", "can't tell". */
  toldText: string; metText: string;
}
interface Data {
  points: readonly WayPoint[];
  /** What lies over and under the middle line, and the unit of the scale. Under the drawing where the way starts and how long it is. */
  words: { over: string; under: string; unit: string; from: string; to: string };
  /** The columns of its table: the place, told, met. */
  head: readonly [string, string, string];
}
export interface WayLinesProps extends Data {
  /** The chart in one sentence. */
  label: string;
  signs: { told: string; met: string };
  /** Shown where nothing can be told. */
  empty: string;
}

const FOOT = 26;
/** The scale goes this far at least to both sides, so that a light wind stays small, and in whole tens. */
const LEAST = 30, STEP = 10;
const farOf = ({ points }: Data) => Math.ceil(Math.max(LEAST, ...points.flatMap(({ told, met }) => [Math.abs(told ?? 0), Math.abs(met ?? 0)])) / STEP) * STEP;
const ticks = (data: Data) => { const far = farOf(data), { unit, over, under } = data.words; return [{ at: far, text: `${far} ${unit}` }, { at: far / 2, text: over }, { at: 0, text: '0' }, { at: -far / 2, text: under }, { at: -far, text: `${far} ${unit}` }]; };
const edges = (data: Data) => ({ left: sideOf(ticks(data).map((t) => t.text)), right: 8, top: 10, bottom: FOOT + 10 });
const table = ({ points, head }: Data) => ({ head, rows: points.map((p, i) => ({ id: `${i}`, cells: [p.name, p.toldText, p.metText] })) });

function draw(data: Data, box: Box) {
  const { points, words } = data, far = farOf(data), scale = { from: -far, to: far }, end = Math.max(1, ...points.map((p) => p.nm)), marks = ticks(data);
  const spots = (value: (p: WayPoint) => number | null) => pieces(points.map((p): Point | null => { const v = value(p); return v === null ? null : { x: box.left + (p.nm / end) * (box.right - box.left), y: yAt(v, scale, box) }; }));
  return (
    <>
      <SideWords box={box} scale={scale} words={marks.filter((_, i) => i % 2 === 0)} lines />
      <SideWords box={box} scale={scale} words={marks.filter((_, i) => i % 2 === 1)} />
      <g className="wl-way-lines__line" data-way="told"><Line points={spots((p) => p.told)} straight dash /></g>
      <g className="wl-way-lines__line" data-way="met"><Line points={spots((p) => p.met)} straight /></g>
      <FootWords box={box} ends words={[{ x: box.left + wordWidth(words.from) / 2, text: words.from }, { x: box.right, text: words.to }]} />
    </>
  );
}

const signsOf = (signs: WayLinesProps['signs']) => ({ points }: Data): Signs => [
  ...(points.some((p) => p.told !== null) ? [{ kind: 'dash' as const, text: signs.told }] : []), ...(points.some((p) => p.met !== null) ? [{ kind: 'line' as const, text: signs.met }] : []),
];

/** The same measure along one way, as it was told and as it was met. */
export function WayLines({ label, signs, empty, ...data }: WayLinesProps) {
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} empty={data.points.some((p) => p.told !== null || p.met !== null) ? undefined : empty} signs={signsOf(signs)} />;
}
