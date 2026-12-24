import { FEW, xAt, yAt, type Box, type Point } from '../lib/chart.ts';
import { Band, Chart, Dot, FootWords, Line } from './Chart.tsx';

export interface TrendPoint {
  id: string;
  /** Null: it was not recorded, and the line has a gap there. */
  value: number | null;
  /** In the band, or better: a filled point. Else a hollow one, in the same colour. */
  inBand: boolean;
  /** Under the chosen point: its day. */
  name: string;
  /** "1.24 G", or "Not recorded". */
  figure: string;
  /** What is said of it when it is chosen, in a sentence. */
  said: string;
}
interface Data {
  /** From the oldest to the newest. */
  points: readonly TrendPoint[];
  band?: { from: number; to: number; text: string };
  /** What the height of the chart holds. A value beyond it makes it larger. */
  scale: { from: number; to: number };
  /** The chosen point. */
  value: string;
  /** The two columns of its table, for who can't see the line. */
  head: readonly [string, string];
}
export interface TrendLineProps extends Data {
  /** The chart in one sentence, for as many landings as are shown: a phone has the last ten. */
  label: (shown: number) => string;
  press: string;
  onPick: (id: string) => void;
  /** Enter on the chosen point. */
  onOpen?: (id: string) => void;
}

const edges = (_: Data, width: number, height: number) => ({ left: width * 0.06, right: width * 0.04, top: height * 0.08, bottom: height * 0.16 });
const table = ({ head, points }: Data) => ({ head, rows: points.map((p) => ({ id: p.id, cells: [p.name, p.figure] })) });
const recorded = (points: readonly TrendPoint[]) => points.filter((p) => p.value !== null).length;
/** The last ten, unless there is no line in them. */
const lately = (data: Data): Data => { const last = data.points.slice(-FEW); return recorded(last) < 2 ? data : { ...data, points: last }; };
const pointsOf = (data: Data) => data.points;

function draw({ points, band, scale, value }: Data, box: Box) {
  const n = points.length, values = points.flatMap((p) => (p.value === null ? [] : [p.value]));
  const range = { from: Math.min(scale.from, ...values), to: Math.max(scale.to, ...values) };
  const spots = points.map((p, i): Point | null => (p.value === null ? null : { x: xAt(i, n, box), y: yAt(p.value, range, box) }));
  const at = points.findIndex((p) => p.id === value), spot = spots[at], kind = (i: number) => (points[i].inBand ? 'in' : 'out');
  return (
    <>
      {band && <Band box={{ ...box, left: 0, right: box.width }} scale={range} from={band.from} to={band.to} />}
      {band && <text className="wl-trend-line__band" x="4" y={yAt(band.from, range, box) + 17}>{band.text}</text>}
      <Line points={spots} />
      {spots.map((s, i) => s && <Dot {...s} kind={kind(i)} newest={i === n - 1} key={points[i].id} />)}
      {spot && <Dot {...spot} kind={kind(at)} chosen />}
      {at >= 0 && <FootWords box={box} words={[{ x: xAt(at, n, box), text: points[at].name, strong: true }]} />}
    </>
  );
}

/** One measure over many flights as one line, with its band. A finger, the mouse or the arrow keys choose a point. Fewer than two points are no line. */
export function TrendLine({ label, press, onPick, onOpen, points, band, scale, value, head }: TrendLineProps) {
  if (recorded(points) < 2) return null;
  return <Chart label={(shown) => label(shown.points.length)} data={{ points, band, scale, value, head }} draw={draw} table={table} short={lately} edges={edges} pick={{ of: pointsOf, value, press, onPick, onOpen }} />;
}
