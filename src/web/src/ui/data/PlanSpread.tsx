import { wordWidth, type Box } from '../lib/chart.ts';
import { Chart, Dot, FootWords, type Signs } from './Chart.tsx';

/** From so many flights on a row has its middle. */
export const MIDDLE_FROM = 5;
/** Minutes against the plan, below 0 is less or earlier, with their words: "4 min less". */
export interface Minutes { at: number; text: string }
export interface SpreadRow {
  id: string;
  /** "Air time". */
  name: string;
  /** One for each flight, from the oldest to the last one. Null: it can't be told. */
  flights: readonly (Minutes | null)[];
  /** The middle of them. */
  middle: Minutes | null;
}
interface Data {
  rows: readonly SpreadRow[];
  /** Which flight each is, in the order of the rows' flights: its point stays its own when others come or go. Without it they are counted from the last one. */
  ids?: readonly string[];
  /** Under the scale: "plan" in the middle, and "min" behind the minutes at its ends. */
  words: { plan: string; unit: string };
  /** The columns of its table: the measure, the last flight, the middle, every flight. */
  head: readonly [string, string, string, string];
  /** What can't be told: "can't tell". */
  none: string;
}
export interface PlanSpreadProps extends Data {
  /** The chart in one sentence. */
  label: string;
  signs: { last: string; each: string; middle: string };
  /** Shown where nothing can be told. */
  empty: string;
}

const ROW = 46, OVER = 58, FOOT = 26;
/** The scale goes this far at least, so that a minute stays small. */
const LEAST = 6;
/** The names stand beside the points where the longest takes at most this share of the width; else over them. */
const SHARE = 0.34;
const side = ({ rows }: Data, width: number) => { const long = Math.ceil(Math.max(0, ...rows.map((r) => wordWidth(r.name, true)))) + 16; return long <= width * SHARE ? long : 0; };
const edges = (data: Data, width: number) => ({ left: side(data, width), right: 0, top: 0, bottom: FOOT });
const told = (row: SpreadRow) => row.flights.filter((f): f is Minutes => f !== null);
const middleOf = (row: SpreadRow) => (told(row).length >= MIDDLE_FROM ? row.middle : null);
const table = ({ rows, head, none }: Data) => ({ head, rows: rows.map((r) => ({ id: r.id, cells: [r.name, r.flights.at(-1)?.text ?? none, middleOf(r)?.text ?? none, r.flights.map((f) => f?.text ?? none).join(', ') || none] })) });

/** Where a row and a minute stand. Everything in the drawing asks here. The plan is in the middle, and both sides go as far as the one farthest from it. */
function placesIn(data: Data, box: Box) {
  const far = data.rows.flatMap((r) => [...told(r), ...(middleOf(r) ? [r.middle!] : [])]).reduce((most, m) => Math.max(most, Math.abs(m.at)), LEAST), over = box.left === 0, step = over ? OVER : ROW;
  return { far, over, step, x: (minutes: number) => box.left + 8 + ((minutes + far) / (2 * far)) * (box.right - box.left - 16), y: (row: number) => row * step + (over ? 38 : step / 2) };
}

function draw(data: Data, box: Box) {
  const flightOf = (n: number, of: number) => data.ids?.[n] ?? of - n;
  const { far, over, step, x, y } = placesIn(data, box), { rows, words, none } = data, ends = +far.toFixed(1);
  return (
    <>
      {/* Where the names stand over the points, the lines of the scale leave them free. */}
      {[-far, 0, far].map((at) => <path className="wl-chart__grid" d={over ? rows.map((_, i) => `M${x(at)} ${y(i) - 14}v28`).join('') : `M${x(at)} 0V${rows.length * step}`} key={at} />)}
      {rows.map((row, i) => {
        const last = row.flights.at(-1), middle = middleOf(row);
        return (
          <g data-row={row.id} key={row.id}>
            <text className="wl-chart__word wl-chart__word--strong" x="0" y={over ? y(i) - 20 : y(i) + 5}>{row.name}</text>
            {told(row).length === 0 && <text className="wl-chart__word" x={box.left + 16} y={y(i) + 5}>{none}</text>}
            {row.flights.slice(0, -1).map((f, n) => f && <g className="wl-plan-spread__each" key={flightOf(n, row.flights.length)}><Dot x={x(f.at)} y={y(i)} kind="in" size={3.5} /></g>)}
            {last && <Dot x={x(last.at)} y={y(i)} kind="in" size={5} newest key={`last ${flightOf(row.flights.length - 1, row.flights.length)}`} />}
            {middle && <path className="wl-plan-spread__middle" d={`M${x(middle.at)} ${y(i) - 12}v24`} />}
          </g>
        );
      })}
      <FootWords box={box} ends words={[{ x: x(0), text: words.plan }, { x: x(-far), text: `\u2212${ends} ${words.unit}` }, { x: x(far), text: `+${ends} ${words.unit}` }]} />
    </>
  );
}

const signsOf = (signs: PlanSpreadProps['signs']) => ({ rows }: Data): Signs => [
  ...(rows.some((r) => r.flights.at(-1)) ? [{ kind: 'newest' as const, text: signs.last }] : []),
  ...(rows.some((r) => r.flights.slice(0, -1).some(Boolean)) ? [{ kind: 'in' as const, text: signs.each }] : []),
  ...(rows.some(middleOf) ? [{ kind: { drawn: <path className="wl-plan-spread__middle" d="M12 0V16" />, air: 10 }, text: signs.middle }] : []),
];

/** Minutes against the plan, a row for each measure and a point for each flight, the last one marked. */
export function PlanSpread({ label, signs, empty, ...data }: PlanSpreadProps) {
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={(width) => data.rows.length * (side(data, width) ? ROW : OVER) + FOOT} empty={data.rows.some((r) => told(r).length) ? undefined : empty} signs={signsOf(signs)} />;
}
