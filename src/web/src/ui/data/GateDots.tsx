import { FEW, xAt, type Box } from '../lib/chart.ts';
import { Chart, Dot, sideOf } from './Chart.tsx';

/** Stable, not yet, or not recorded. */
export type Gate = 'yes' | 'not' | 'none';
export interface GateRow {
  id: string;
  /** "1,000 ft", and what is left of it in a narrow drawing: "1,000". */
  name: string;
  short?: string;
  /** One for each flight. */
  values: readonly Gate[];
}
interface Data {
  /** From the oldest to the newest: the day of each. */
  flights: readonly { id: string; name: string }[];
  rows: readonly GateRow[];
  /** The last flight is the newest one there is: it is drawn white, and the key says this of it. */
  newest?: string;
  /** Over the first column of its table: "Flight". */
  head: string;
  /** What each point says in the table and in the key. */
  words: Record<Gate, string>;
}
export interface GateDotsProps extends Data {
  /** The chart in one sentence, with the counts of the flights that are shown: a phone has the last ten. `of` leaves out what was not recorded. */
  label: (rows: readonly { id: string; stable: number; of: number }[]) => string;
  /** Shown where there is no flight yet. */
  empty: string;
  /** Every flight in a narrow drawing too, with the short names: where the words around it count them all. */
  whole?: boolean;
}

const SIGN = { yes: 'in', not: 'out', none: 'none' } as const;
/** From one row to the next. */
export const GATE_ROW = 26;

/** One row of gates in a drawing: its name at the side and a point in each slot of the plot. A chart of landings draws its gates with it too. */
export function GateMarks({ box, y, name, values, newest }: { box: Box; y: number; name: string; values: readonly Gate[]; newest?: boolean }) {
  return (
    <>
      <text className="wl-gate-dots__name" x={box.left - 8} y={y + 5} textAnchor="end">{name}</text>
      {values.map((v, i) => <Dot x={xAt(i, values.length, box)} y={y} kind={SIGN[v]} newest={newest && i === values.length - 1} key={i} />)}
    </>
  );
}

const edges = ({ rows }: Data) => ({ left: sideOf(rows.map((r) => r.name)) });
const briefly = (data: Data): Data => ({ ...data, rows: data.rows.map((r) => ({ ...r, name: r.short ?? r.name })) });
const lately = (data: Data): Data => { const short = briefly(data); return { ...short, flights: short.flights.slice(-FEW), rows: short.rows.map((r) => ({ ...r, values: r.values.slice(-FEW) })) }; };
const table = ({ head, flights, rows, words }: Data) => ({ head: [head, ...rows.map((r) => r.name)], rows: flights.map((f, i) => ({ id: f.id, cells: [f.name, ...rows.map((r) => words[r.values[i] ?? 'none'])] })) });
const draw = ({ rows, newest }: Data, box: Box) => rows.map((r, i) => <GateMarks box={box} y={(i + 0.5) * GATE_ROW} name={r.name} values={r.values} newest={newest !== undefined} key={r.id} />);
const count = (values: readonly Gate[], what: (gate: Gate) => boolean) => values.filter(what).length;

/** Whether each approach was stable at its gates, a point for each flight. The count is said in words, by the label and beside it. */
export function GateDots({ label, empty, flights, rows, newest, head, words, whole }: GateDotsProps) {
  const used = (['yes', 'not', 'none'] as const).filter((gate) => rows.some((r) => r.values.includes(gate)));
  const white = newest !== undefined && rows.some((r) => r.values.length > 0 && r.values.at(-1) !== 'none') ? [{ kind: 'newest' as const, text: newest }] : [];
  return <Chart label={(shown) => label(shown.rows.map((r) => ({ id: r.id, stable: count(r.values, (v) => v === 'yes'), of: count(r.values, (v) => v !== 'none') })))} data={{ flights, rows, newest, head, words }} draw={draw} table={table} short={whole ? briefly : lately} edges={edges} height={() => rows.length * GATE_ROW} empty={flights.length ? undefined : empty}
    signs={[...used.map((gate) => ({ kind: SIGN[gate], text: words[gate] })), ...white]} />;
}
