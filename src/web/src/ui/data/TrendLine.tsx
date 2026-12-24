import { alongAt, wayOf } from '../lib/pick.ts';
import { curve, runs, xAt, yAt, type Point } from '../lib/insightsCharts.ts';
import { useWidth } from '../lib/width.ts';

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
export interface TrendLineProps {
  /** The chart in one sentence. */
  label: string;
  /** From the oldest to the newest. */
  points: readonly TrendPoint[];
  band?: { from: number; to: number; text: string };
  /** What the height of the chart holds. A value beyond it makes it larger. */
  scale: { from: number; to: number };
  /** The chosen point. */
  value: string;
  press: string;
  onPick: (id: string) => void;
  /** Enter on the chosen point. */
  onOpen?: (id: string) => void;
  /** The two columns of its table, for who can't see the line. */
  head: readonly [string, string];
}

/** Under this width there is room for the last ten only. */
const NARROW = 560, FEW = 10;
const pc = (n: number) => `${+n.toFixed(2)}%`;

/** One measure over many flights as one line, with its band. A finger, the mouse or the arrow keys choose a point. Fewer than two points are no line. */
export function TrendLine({ label, points: all, band, scale, value, press, onPick, onOpen, head }: TrendLineProps) {
  const [place, width] = useWidth<HTMLDivElement>();
  const points = width > 0 && width < NARROW ? all.slice(-FEW) : all, n = points.length;
  const values = points.flatMap((p) => (p.value === null ? [] : [p.value]));
  if (values.length < 2) return null;
  const range = { from: Math.min(scale.from, ...values), to: Math.max(scale.to, ...values), ticks: [] };
  const spots = points.map((p, i): (Point & { p: TrendPoint }) | null => (p.value === null ? null : { x: xAt(i, n), y: yAt(p.value, range), p }));
  const at = points.findIndex((p) => p.id === value), point = points[at], spot = spots[at];
  const pick = (i: number) => { const to = points[Math.max(0, Math.min(n - 1, i))]; if (to.id !== value) onPick(to.id); };
  const under = (x: number | null) => { if (x !== null) pick(Math.floor(((x - xAt(-0.5, n)) / (xAt(n - 0.5, n) - xAt(-0.5, n))) * n)); };
  return (
    <div>
      <div className="wl-trend-line" ref={place} role="slider" tabIndex={0} aria-label={label} aria-valuemin={1} aria-valuemax={n} aria-valuenow={at + 1 || n} aria-valuetext={point?.name}
        data-press={press} onPointerDown={(e) => under(alongAt(e))} onPointerMove={(e) => under(alongAt(e))} onClick={(e) => under(alongAt(e))}
        onKeyDown={(e) => {
          if (e.key === 'Enter' && point && onOpen) { e.preventDefault(); return onOpen(point.id); }
          const way = wayOf(e);
          if (way !== null) pick((at < 0 ? n - 1 : at) + way);
        }}>
        <svg className="wl-chart" aria-hidden="true">
          {band && <rect className="wl-trend-line__band" x="0" width="100%" y={pc(yAt(band.to, range))} height={pc(yAt(band.from, range) - yAt(band.to, range))} />}
          {band && <text className="wl-chart__word" x="4" y={pc(yAt(band.from, range))} dy="17">{band.text}</text>}
          <svg width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
            {runs(spots).map((run) => { const d = curve(run); return d && <path className="wl-trend-line__path" d={d} vectorEffect="non-scaling-stroke" key={run[0].x} />; })}
          </svg>
          {spots.map((s, i) => s && <circle className="wl-trend-line__point" data-in={s.p.inBand} data-newest={i === n - 1} cx={pc(s.x)} cy={pc(s.y)} r="4" key={s.p.id} />)}
          {spot && <circle className="wl-trend-line__point wl-trend-line__point--chosen" data-in={point.inBand} cx={pc(spot.x)} cy={pc(spot.y)} r="8" />}
          {point && <text className="wl-chart__word wl-chart__word--strong" x={pc(xAt(at, n))} y="96%" textAnchor="middle">{point.name}</text>}
        </svg>
      </div>
      <p className="wl-trend-line__said" role="status">{point?.said}</p>
      <div className="wl-said"><table>
        <caption>{label}</caption>
        <thead><tr>{head.map((text) => <th scope="col" key={text}>{text}</th>)}</tr></thead>
        <tbody>{points.map((p) => <tr key={p.id}><th scope="row">{p.name}</th><td>{p.figure}</td></tr>)}</tbody>
      </table></div>
    </div>
  );
}
