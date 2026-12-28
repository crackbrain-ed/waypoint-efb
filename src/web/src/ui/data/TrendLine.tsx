import { Fragment } from 'react';
import { freeRoom, pieces, runs, wordWidth, xAt, yAt, type Box, type Point } from '../lib/chart.ts';
import { fewOf, recorded } from '../lib/shown.ts';
import { Band, BestMark, Chart, chosenAt, Dot, FootWords, Line, PickedSlot, sideOf, SideWords, type Picked, type PointSign, type Sign, type Signs } from './Chart.tsx';
import { GATE_ROW, GateMarks, type Gate } from './GateDots.tsx';

/** A second value of a flight: where it stands on the same scale, and its words for the table. */
export interface Told { value: number; figure: string }
export interface TrendPoint {
  id: string;
  /** Null: it has no value on this scale, and the line has a gap there. */
  value: number | null;
  /** In the band, or better: a filled point. Else a hollow one, in the same colour. */
  inBand: boolean;
  /** Another sign than `inBand` gives: `before`, where what the points tell apart was not recorded. */
  sign?: PointSign;
  /** Under the chosen point: its day. */
  name: string;
  /** "1.24 G", or "Not recorded". */
  figure: string;
  /** What is said of it when it is chosen, in a sentence. */
  said: string;
  /** The part of `said` that stands out. */
  strong?: string;
  /** It was recorded, but not in the measure of the scale: it stands in the row `other`, never on the scale. `figure` says what there is. */
  other?: boolean;
  /** The same landing in the other measure, for the table: "150 ft/min". */
  also?: string | null;
  /** One for each row of `gates`. */
  gates?: readonly Gate[];
  /** For the row `score`: "92". Without one its place stays empty. */
  score?: string | null;
  /** The usual value up to here, for the quiet line. */
  usual?: Told | null;
  /** Another measure on the same scale, for the dashed line. */
  second?: Told | null;
  best?: boolean;
  /** Under the plot in "dots": a month, at its first landing. */
  month?: string;
}
/** What the key says of each sign. Only a sign that is drawn is named. */
export type TrendKey = Partial<Record<'in' | 'out' | 'before' | 'none' | 'newest' | 'line' | 'band' | 'usual' | 'second' | 'goal' | 'best', string>>;
interface Name { name: string; short?: string }
interface Data {
  /** "line": the last flights with a point each. "dots": every landing, without a line. "scores": a line, with points only where one is needed. */
  form?: 'line' | 'dots' | 'scores';
  /** From the oldest to the newest. */
  points: readonly TrendPoint[];
  /** `text` stands under the band where there are no words at the side. */
  band?: { from: number; to: number; text?: string };
  /** What the height of the chart holds. A value, a goal or an end of the band beyond it makes it larger. */
  scale: { from: number; to: number };
  /** The words at the side, the most important first; one beyond the scale is left out. With `lines` a line across at each. */
  side?: readonly { at: number; text: string }[];
  lines?: boolean;
  /** What the pilot aims for, on the same scale: a dashed line at each end. */
  goal?: { from: number; to: number };
  /** The rows under the scale: recorded in another measure, the gates, the score. */
  other?: Name;
  gates?: readonly (Name & { id: string })[];
  score?: Name;
  /** What a gate says in the table. */
  gateWords?: Record<Gate, string>;
  /** The table's column for `also`, and what stands there or under the measure of the scale for a landing without it. */
  also?: { name: string; none: string };
  /** In the table: a missing score, usual or second value, and what is added to the best one. */
  none?: string;
  bestWord?: string;
  /** The names of the two lines beside the first, for the table. */
  usual?: string;
  second?: string;
  /** The chosen point. */
  value: string;
  /** One that is not among the points gives way to the newest. */
  gives?: boolean;
  /** The two columns of its table, for who can't see the line. */
  head: readonly [string, string];
}
export interface TrendLineProps extends Omit<Data, 'gives'> {
  /** The chart in one sentence, for as many landings as are shown: a phone has the last ten. */
  label: (shown: number) => string;
  signs?: TrendKey;
  press: string;
  onPick: (id: string) => void;
  /** Enter on the chosen point, or a second press on it. */
  onOpen?: (id: string) => void;
  /** The way on as a press of its own. With it only a press chooses, as in the other drawings of the answers. */
  open?: Picked['open'];
  stays?: Picked['stays'];
}

/** The rows under the scale. The one for another measure is there only where a flight needs it. */
const rowsOf = ({ points, other, gates = [], score }: Data) => ({ other: other && points.some((p) => p.other) ? other : undefined, gates, score });
const rowsIn = (data: Data) => { const { other, gates, score } = rowsOf(data); return (other ? 1 : 0) + gates.length + (score ? 1 : 0); };
/** Points to press: the chosen one has its whole column, and its day stands in the sentence alone. */
const inSlot = ({ form, gives }: Data) => form === 'dots' && gives === true;
/** With gates or scores the days stand in the sentence alone, and the chosen flight is a column through all rows. */
const isTall = ({ gates = [], score }: Data) => gates.length > 0 || Boolean(score);
/** Above the plot of a chart with rows: the figure of the chosen flight. */
const FIGURE = 30;
function edges(data: Data, width: number, height: number) {
  const { side, other, gates = [], score } = data, rows = rowsIn(data), words = [...(side ?? []).map((s) => s.text), ...[other, ...gates, score].flatMap((r) => (r ? [r.name] : []))];
  const left = words.length ? sideOf(words) : width * 0.06;
  return rows ? { left, right: 4, top: isTall(data) ? FIGURE : 16, bottom: rows * GATE_ROW + (isTall(data) ? 14 : 34) } : { left, right: words.length ? 4 : width * 0.04, top: inSlot(data) ? 12 : height * 0.08, bottom: inSlot(data) ? 14 : 38 };
}
function table({ head, points, also, gates = [], gateWords, score, usual, second, none = '', bestWord }: Data) {
  const figure = (p: TrendPoint) => (p.other && also ? also.none : p.figure);
  return {
    head: [...head, ...(also ? [also.name] : []), ...gates.map((g) => g.name), ...[score?.name, second, usual].flatMap((name) => (name === undefined ? [] : [name]))],
    rows: points.map((p) => ({
      id: p.id,
      cells: [p.name, p.best && bestWord ? `${figure(p)}, ${bestWord}` : figure(p), ...(also ? [p.also ?? also.none] : []), ...gates.map((_, i) => gateWords?.[p.gates?.[i] ?? 'none'] ?? none),
        ...(score ? [p.score ?? none] : []), ...(second === undefined ? [] : [p.second?.figure ?? none]), ...(usual === undefined ? [] : [p.usual?.figure ?? none])],
    })),
  };
}
const briefly = <T extends Name>(row: T): T => ({ ...row, name: row.short ?? row.name });
/** The last flights that a phone has, with the short names of the rows. */
function lately(data: Data): Data {
  const { other, gates, score } = data;
  return { ...data, points: fewOf(data.points), other: other && briefly(other), gates: gates?.map(briefly), score: score && briefly(score) };
}
const pointsOf = (data: Data) => data.points.map(({ id, name, said, strong }) => {
  const at = strong ? said.indexOf(strong) : -1;
  return { id, name, said: at < 0 ? said : <>{said.slice(0, at)}<b>{strong}</b>{said.slice(at + strong!.length)}</> };
});

const kindOf = (p: TrendPoint): PointSign => p.sign ?? (p.value === null && !p.other ? 'none' : p.inBand ? 'in' : 'out');
/** The key: each sign that is in the drawing, in one order. */
const signsOf = (key: TrendKey) => ({ points, gates = [], band, goal, form }: Data): Signs => {
  const kinds = new Set<string>([...points.map(kindOf), ...points.flatMap((p) => gates.map((_, i) => ({ yes: 'in', not: 'out', none: 'none' })[p.gates?.[i] ?? 'none']))]);
  const last = points.at(-1), scores = form === 'scores', used: [keyof TrendKey, Sign, unknown][] = [
    ['line', 'line', form !== 'dots' && runs(points.map((p) => p.value)).some((run) => run.length > 1)], ['in', 'in', kinds.has('in') && !scores], ['out', 'out', kinds.has('out')], ['before', 'before', kinds.has('before')], ['none', 'none', kinds.has('none')], ['newest', 'newest', last && kindOf(last) !== 'none'],
    ['second', 'dash', points.some((p) => p.second)], ['usual', 'quiet', points.some((p) => p.usual)], ['band', 'band', band], ['goal', 'dash', goal], ['best', 'best', points.some((p) => p.best && kindOf(p) !== 'none')],
  ];
  return used.flatMap(([name, kind, is]) => { const text = key[name]; return is && text ? [{ kind, text }] : []; });
};

/** The months under the plot, from the left; one too close to the last is left out. */
function monthsOf(points: readonly TrendPoint[], x: (i: number) => number) {
  const some: { x: number; text: string }[] = [];
  points.forEach((p, i) => { if (p.month && (!some.length || x(i) - some.at(-1)!.x >= wordWidth(p.month) + 8)) some.push({ x: x(i), text: p.month }); });
  return some;
}

function draw(data: Data, box: Box) {
  const { form = 'line', points, band, scale, side = [], lines, goal, value } = data, n = points.length, rows = rowsOf(data), dots = form === 'dots', tall = isTall(data), slot = inSlot(data);
  const held = [...points.flatMap((p) => [p.value, p.usual?.value, p.second?.value]), goal?.from, goal?.to, band?.from, band?.to].filter((v) => v !== null && v !== undefined);
  const range = { from: Math.min(scale.from, ...held), to: Math.max(scale.to, ...held) };
  const x = (i: number) => xAt(i, n, box), on = (v: number | null | undefined, i: number): Point | null => (v === null || v === undefined ? null : { x: x(i), y: yAt(v, range, box) });
  const spots = points.map((p, i) => on(p.value, i)), at = data.gives ? chosenAt(points, value) : points.findIndex((p) => p.id === value), chosen = points[at], spot = spots[at], size = dots ? 3.5 : 4;
  const free = freeRoom(box.width), words = side.filter((w) => w.at >= range.from && w.at <= range.to && free({ x: box.left - 8, y: yAt(w.at, range, box) + 5, anchor: 'end' }, w.text));
  const row = (i: number) => box.bottom + 8 + (i + 0.5) * GATE_ROW, first = rows.other ? 1 : 0, under = rows.other ? row(0) : box.bottom + 6;
  const half = chosen ? wordWidth(chosen.figure, true) / 2 : 0;
  return (
    <>
      {slot && chosen && <PickedSlot box={box} i={at} n={n} />}
      {tall && chosen && <rect className="wl-trend-line__chosen" x={x(at) - 13} y={box.top - 8} width="26" height={box.height - box.top + 8} rx="4" />}
      {band && <Band box={side.length ? box : { ...box, left: 0, right: box.width }} scale={range} from={band.from} to={band.to} />}
      {band?.text && <text className="wl-trend-line__band" x="0" y={yAt(band.from, range, box) + 17}>{band.text}</text>}
      <SideWords box={box} scale={range} words={words} lines={lines} />
      {goal && [goal.from, goal.to].map((v) => <Line points={[{ x: box.left, y: yAt(v, range, box) }, { x: box.right, y: yAt(v, range, box) }]} straight dash key={v} />)}
      {/* Through other flights it is another line. */}
      <Fragment key={`${points[0]?.id} ${points[n - 1]?.id} ${n}`}>
        <Line points={pieces(points.map((p, i) => on(p.usual?.value, i)))} quiet />
        <Line points={pieces(points.map((p, i) => on(p.second?.value, i)))} dash />
        {!dots && <Line points={spots} />}
      </Fragment>
      {spots.map((s, i) => {
        const p = points[i], newest = i === n - 1;
        // What has no value on this scale never stands on it.
        if (!s) return <Dot x={x(i)} y={under} kind={kindOf(p)} newest={newest} key={p.id} />;
        // In a line of scores a point is needed only where there is no line to either side.
        if (form === 'scores' && !newest && (spots[i - 1] || spots[i + 1])) return null;
        return <Dot {...s} kind={kindOf(p)} newest={newest} size={size} key={p.id} />;
      })}
      {points.map((p, i) => p.best && kindOf(p) !== 'none' && <BestMark {...(spots[i] ?? { x: x(i), y: under })} key={p.id} />)}
      {spot && !slot && <Dot {...spot} kind={kindOf(chosen)} chosen size={size} />}
      {!spot && chosen?.other && <Dot x={x(at)} y={under} kind={kindOf(chosen)} chosen size={3} />}
      {rows.other && <text className="wl-chart__word" x="0" y={under + 5} data-row="">{rows.other.name}</text>}
      {rows.gates.map((g, r) => <GateMarks box={box} y={row(first + r)} name={g.name} values={points.map((p) => p.gates?.[r] ?? 'none')} ids={points.map((p) => p.id)} key={g.id} />)}
      {rows.score && <text className="wl-chart__word" x="0" y={row(first + rows.gates.length) + 5} data-row="">{rows.score.name}</text>}
      {rows.score && points.map((p, i) => p.score && <text className={i === at ? 'wl-chart__word wl-chart__word--strong' : 'wl-chart__word'} x={x(i)} y={row(first + rows.gates.length) + 5} textAnchor="middle" key={p.id}>{p.score}</text>)}
      {tall && chosen && <text className="wl-chart__word wl-chart__word--strong" x={Math.max(half, Math.min(box.width - half, x(at)))} y="14" textAnchor="middle">{chosen.figure}</text>}
      {!tall && !slot && <FootWords box={box} ends words={[...(chosen ? [{ x: x(at), text: chosen.name, strong: true }] : []), ...monthsOf(points, x).filter((m) => !(chosen?.name.endsWith(` ${m.text}`) && Math.abs(x(at) - m.x) < wordWidth(chosen.name) + 24))]} />}
    </>
  );
}

/** One measure over many flights, with its band. A finger, the mouse or the keys choose a flight. Fewer than two that were recorded are not drawn. */
export function TrendLine({ label, signs, press, onPick, onOpen, open, stays, ...given }: TrendLineProps) {
  const pressed = open !== undefined, data: Data = pressed ? { ...given, gives: true } : given;
  if (recorded(data.points) < 2) return null;
  const rows = rowsIn(data);
  return <Chart label={(shown) => label(shown.points.length)} data={data} draw={draw} table={table} short={data.form && data.form !== 'line' ? undefined : lately} edges={edges} height={rows ? () => 200 + rows * GATE_ROW : inSlot(data) ? () => 170 : undefined}
    signs={signs && signsOf(signs)} pick={{ of: pointsOf, value: data.value, press, onPick, onOpen, open, stays, pressed }} />;
}
