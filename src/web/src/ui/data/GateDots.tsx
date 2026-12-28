import { FEW, xAt, type Box } from '../lib/chart.ts';
import { Chart, chosenAt, Dot, PickedSlot, sideOf, type Picked } from './Chart.tsx';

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
  flights: readonly { id: string; name: string; /** What is said of it when it is chosen: "stable at both gates". Without it the words of its points. */ said?: string }[];
  rows: readonly GateRow[];
  /** The last flight is the newest one there is: it is drawn white, and the key says this of it. */
  newest?: string;
  /** Over the first column of its table: "Flight". */
  head: string;
  /** What each point says in the table and in the key. */
  words: Record<Gate, string>;
  /** The chosen flight, where one can be chosen. */
  chosen?: string;
}
export interface GateDotsProps extends Omit<Data, 'chosen'> {
  /** The chart in one sentence, with the counts of the flights that are shown: a phone has the last ten. `of` leaves out what was not recorded. */
  label: (rows: readonly { id: string; stable: number; of: number }[]) => string;
  /** Shown where there is no flight yet. */
  empty: string;
  /** Every flight in a narrow drawing too, with the short names: where the words around it count them all. */
  whole?: boolean;
  /** From two flights on one can be chosen. */
  pick?: Picked;
}

const SIGN = { yes: 'in', not: 'out', none: 'none' } as const;
/** From one row to the next. */
export const GATE_ROW = 26;

/** One row of gates in a drawing: its name at the side and a point in each slot of the plot. A chart of landings draws its gates with it too. */
export function GateMarks({ box, y, name, values, ids, newest }: { box: Box; y: number; name: string; values: readonly Gate[]; /** The flight of each. */ ids: readonly string[]; newest?: boolean }) {
  // Fifty in a phone's width are smaller, so that none lies on the next.
  const size = Math.max(2, Math.min(4, (box.right - box.left) / values.length / 2 - 1));
  return (
    <>
      <text className="wl-gate-dots__name" x="0" y={y + 5} data-row="">{name}</text>
      {values.map((v, i) => <Dot x={xAt(i, values.length, box)} y={y} kind={SIGN[v]} size={size} newest={newest && i === values.length - 1} key={ids[i]} />)}
    </>
  );
}

const edges = ({ rows }: Data) => ({ left: sideOf(rows.map((r) => r.name)) });
const briefly = (data: Data): Data => ({ ...data, rows: data.rows.map((r) => ({ ...r, name: r.short ?? r.name })) });
const lately = (data: Data): Data => { const short = briefly(data); return { ...short, flights: short.flights.slice(-FEW), rows: short.rows.map((r) => ({ ...r, values: r.values.slice(-FEW) })) }; };
const table = ({ head, flights, rows, words }: Data) => ({ head: [head, ...rows.map((r) => r.name)], rows: flights.map((f, i) => ({ id: f.id, cells: [f.name, ...rows.map((r) => words[r.values[i] ?? 'none'])] })) });
const draw = ({ flights, rows, newest, chosen }: Data, box: Box) => (
  <>
    {chosen !== undefined && <PickedSlot box={box} i={chosenAt(flights, chosen)} n={flights.length} />}
    {rows.map((r, i) => <GateMarks box={box} y={(i + 0.5) * GATE_ROW} name={r.name} values={r.values} ids={flights.map((f) => f.id)} newest={newest !== undefined} key={r.id} />)}
  </>
);
const pointsOf = ({ flights, rows, words }: Data) => flights.map((f, i) => ({ id: f.id, name: f.name, said: <>{f.name}: <b>{f.said ?? rows.map((r) => `${r.name} ${words[r.values[i] ?? 'none']}`).join(', ')}</b>.</> }));
const count = (values: readonly Gate[], what: (gate: Gate) => boolean) => values.filter(what).length;

/** Whether each approach was stable at its gates, a point for each flight. The count is said in words, by the label and beside it. */
export function GateDots({ label, empty, flights, rows, newest, head, words, whole, pick }: GateDotsProps) {
  const picks = pick && flights.length > 1 ? pick : undefined;
  const used = (['yes', 'not', 'none'] as const).filter((gate) => rows.some((r) => r.values.includes(gate)));
  const white = newest !== undefined && rows.some((r) => r.values.length > 0 && r.values.at(-1) !== 'none') ? [{ kind: 'newest' as const, text: newest }] : [];
  return <Chart label={(shown) => label(shown.rows.map((r) => ({ id: r.id, stable: count(r.values, (v) => v === 'yes'), of: count(r.values, (v) => v !== 'none') })))} data={{ flights, rows, newest, head, words, chosen: picks?.value }} draw={draw} table={table} short={whole ? briefly : lately} edges={edges} height={() => rows.length * GATE_ROW} empty={flights.length ? undefined : empty}
    signs={[...used.map((gate) => ({ kind: SIGN[gate], text: words[gate] })), ...white]} pick={picks && { ...picks, of: pointsOf, pressed: true }} />;
}
