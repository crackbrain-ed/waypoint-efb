import { axis, NARROW, outward, type Box } from '../lib/chart.ts';
import { Beyond, beyondSay, Chart, chosenAt, Dot, FootWords, sideOf, SideWords, type Picked, type Signs, type Together } from './Chart.tsx';

export interface FieldPoint {
  id: string;
  /** "22 Dec, XEXB to XEXA". */
  name: string;
  /** Its two values. `up` null: that one can't be told, and the point stands in the row under the drawing. */
  along: number;
  up: number | null;
  /** Both in words, "9 kt across, about 10 ft off", and what stands beside them, "1.24 G". */
  place: string;
  figure: string;
}
/** From 0. It holds `to` and grows by `step` for a value beyond that, up to `most`. */
export interface FieldAxis { unit: string; step: number; to: number; most: number }
interface Data {
  /** From the oldest to the newest. */
  points: readonly FieldPoint[];
  along: FieldAxis;
  up: FieldAxis;
  /** `beyond` stands before the points that lie beyond the drawing, `more` around the count of those that are not named there. */
  words: { beyond: string; more: readonly [string, string]; together: Together };
  /** The columns of its table: the flight, the two values, what stands beside them. */
  head: readonly [string, string, string];
  chosen?: string;
}
export interface PointFieldProps extends Omit<Data, 'chosen'> {
  /** The drawing in one sentence. */
  label: string;
  signs: { newest: string; each: string; none: string };
  empty: string;
  /** From two points on one can be chosen; one that is not among them gives way to the newest. */
  pick?: Picked;
}

/** The row for those without their second value, the line around the chosen one, and how far from the words at the side 0 stands. */
const ROW = 18, EDGE = 10, INSET = 8;
const scaleOf = ({ step, to, most }: FieldAxis, values: readonly number[]) => axis(values.filter((v) => v <= most), step, 0, to);
const scales = ({ points, along, up }: Data) => ({ x: scaleOf(along, points.map((p) => p.along)), y: scaleOf(up, points.flatMap((p) => (p.up === null ? [] : [p.up]))) });
const wordsOf = (ticks: readonly number[], { unit }: FieldAxis) => ticks.map((at) => ({ at, text: `${at} ${unit}` }));
const isBare = ({ points }: Data) => points.some((p) => p.up === null);
const edges = (data: Data) => ({ left: sideOf(wordsOf(scales(data).y.ticks, data.up).map((w) => w.text)), right: 14, top: 12, bottom: isBare(data) ? 34 + ROW : 34 });
const height = (width: number) => (width < NARROW ? 220 : 260);
const table = ({ points, head }: Data) => ({ head, rows: points.map((p) => ({ id: p.id, cells: [p.name, p.place, p.figure] })) });

/** Where two values stand. Everything in the drawing asks here. */
function placesIn(data: Data, box: Box) {
  const { x: across, y: upright } = scales(data), x = (v: number) => box.left + INSET + (v / across.to) * (box.right - box.left - INSET), y = (v: number) => box.bottom - (v / upright.to) * (box.bottom - box.top);
  const spot = ({ along, up }: FieldPoint) => {
    const way = { x: along > across.to ? 1 : 0, y: up !== null && up > upright.to ? -1 : 0 };
    return { way, beyond: way.x !== 0 || way.y !== 0, x: way.x ? box.right : x(along), y: up === null ? box.bottom + ROW / 2 + 4 : way.y ? box.top : y(up) };
  };
  return { across, upright, x, spot };
}

function draw(data: Data, box: Box) {
  const { across, upright, x, spot } = placesIn(data, box), newest = data.points.at(-1)?.id, ringed = data.chosen ?? newest;
  return (
    <>
      <SideWords box={box} scale={upright} words={wordsOf(upright.ticks, data.up)} lines />
      <FootWords box={box} words={across.ticks.map((at) => ({ x: x(at), text: `${at} ${data.along.unit}` }))} />
      {/* The ground around each keeps those apart that lie close together. The one with the line comes last, so that none lies over it. */}
      {[...data.points.filter((p) => p.id !== ringed), ...data.points.filter((p) => p.id === ringed)].map((p) => {
        const at = spot(p), last = p.id === newest;
        return (
          <g data-beyond={at.beyond || undefined} key={p.id}>
            {at.beyond ? <path className="wl-chart__dot" data-sign="in" data-newest={last || undefined} d={outward(at.x, at.y, at.way)} />
              : p.up === null ? <Dot x={at.x} y={at.y} kind="none" newest={last} />
                : <><circle className="wl-point-field__ground" cx={at.x} cy={at.y} r="6" /><Dot x={at.x} y={at.y} kind="in" size={last ? 5 : 4} newest={last} /></>}
            {p.id === ringed && <circle className="wl-runway-view__newest" cx={at.x} cy={at.y} r={EDGE} />}
          </g>
        );
      })}
    </>
  );
}

/** The true values of those that lie beyond the drawing, the newest first. */
function under(data: Data, box: Box) {
  const { spot } = placesIn(data, box), far = data.points.filter((p) => spot(p).beyond).reverse();
  return far.length > 0 && <Beyond text={beyondSay(data.words.beyond, far.map((p) => `${p.name}, ${p.place}`), data.words.more)} />;
}

const signsOf = (signs: PointFieldProps['signs']) => ({ points }: Data): Signs => {
  const newest = points.at(-1), older = points.filter((p) => p !== newest);
  return [
    ...(newest && newest.up !== null && older.length ? [{ kind: { drawn: <Dot x={12} y={8} kind="in" size={5} newest />, air: 6 }, text: signs.newest }] : []),
    ...(older.some((p) => p.up !== null) ? [{ kind: 'in' as const, text: signs.each }] : []),
    ...(points.some((p) => p.up === null) ? [{ kind: 'none' as const, text: signs.none }] : []),
  ];
};
const pointsOf = (data: Data) => data.points.map((p) => ({ id: p.id, name: p.name, said: <>{p.name}: <b>{p.place}</b>, {p.figure}.</> }));
const spotsOf = (data: Data, box: Box) => { const { spot } = placesIn(data, box); return data.points.map((p) => ({ id: p.id, x: spot(p).x, y: spot(p).y, place: `${p.along} ${p.up}` })); };

/** Two values of each flight, one along and one up: a point for each. */
export function PointField({ label, signs, empty, pick, ...given }: PointFieldProps) {
  const { points } = given, chosen = pick && points.length > 1 ? points[chosenAt(points, pick.value)].id : undefined, data: Data = { ...given, chosen };
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={height} under={under} empty={points.length ? undefined : empty} signs={signsOf(signs)}
    pick={pick && chosen !== undefined ? { ...pick, value: chosen, of: pointsOf, spots: spotsOf, together: data.words.together, pressed: true } : undefined} />;
}
