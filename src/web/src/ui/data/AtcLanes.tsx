import { wordWidth, type Box } from '../lib/chart.ts';
import { Chart, type Signs, type Table } from './Chart.tsx';

export type AtcState = 'online' | 'noneSeen' | 'unknown';
export interface AtcLane {
  id: string;
  /** "9 Jan, XEXA to XEXB". */
  name: string;
  /** Where the name has no room: "9 Jan". */
  short: string;
  /** From take-off, 0, to landing, 1, one after the other. */
  spans: readonly { state: AtcState; from: number; to: number }[];
  /** For the table: how long each of the three was. */
  cells: readonly [string, string, string];
}
interface Data {
  /** From the top down. */
  lanes: readonly AtcLane[];
  /** Under the two ends of the lines: "take-off", "landing". */
  ends: readonly [string, string];
  /** The columns of its table: the flight, and the three. */
  head: readonly [string, string, string, string];
}
export interface AtcLanesProps extends Data {
  /** The chart in one sentence. */
  label: string;
  signs: Record<AtcState, string>;
  /** Shown where there is no flight. */
  empty: string;
}

const LANE = 36, FIRST = 14, FOOT = 26, THICK = 8, LEAST = 4, TALL = 20;
/** The names stand whole where the longest takes at most this share of the width. */
const SHARE = 0.36;
const room = (words: readonly string[]) => Math.ceil(Math.max(0, ...words.map((w) => wordWidth(w, true)))) + 16;
const sideOf = ({ lanes }: Data, width: number) => { const whole = room(lanes.map((l) => l.name)); return whole <= width * SHARE ? { left: whole, whole: true } : { left: room(lanes.map((l) => l.short)), whole: false }; };
const edges = (data: Data, width: number) => ({ left: sideOf(data, width).left, right: 0, top: 0, bottom: FOOT });
const table = ({ head, lanes }: Data): Table => ({ head, rows: lanes.map(({ id, name, cells }) => ({ id, cells: [name, ...cells] })) });

/** Online fills the line, none seen is dotted, not known is an empty box: three forms, so the colour is never needed. */
function Span({ state, from, to, y }: { state: AtcState; from: number; to: number; y: number }) {
  const width = Math.max(1, to - from);
  if (state === 'online') return <rect className="wl-atc-lanes__online" x={from} y={y - THICK / 2} width={width} height={THICK} />;
  if (state === 'noneSeen') return <path className="wl-atc-lanes__none" d={`M${from} ${y}H${to}`} />;
  // Narrower it would be no box. Its height shows it then: its start and its end stay where they were.
  if (to - from < LEAST) return <rect className="wl-atc-lanes__unknown" data-short="" x={from} y={y - TALL / 2} width={to - from} height={TALL} />;
  return <rect className="wl-atc-lanes__unknown" x={from + 0.5} y={y - THICK / 2 + 0.5} width={to - from - 1} height={THICK - 1} />;
}

function draw(data: Data, box: Box) {
  const { lanes, ends } = data, { whole } = sideOf(data, box.width), x = (at: number) => box.left + at * (box.right - box.left);
  return (
    <>
      {lanes.map((lane, i) => (
        <g data-lane={lane.id} key={lane.id}>
          <text className={i ? 'wl-chart__word' : 'wl-chart__word wl-chart__word--strong'} x="0" y={FIRST + i * LANE + 5}>{whole ? lane.name : lane.short}</text>
          {lane.spans.map((s) => <Span state={s.state} from={x(s.from)} to={x(s.to)} y={FIRST + i * LANE} key={s.from} />)}
        </g>
      ))}
      <text className="wl-chart__word" x={box.left} y={box.height - 9}>{ends[0]}</text>
      <text className="wl-chart__word" x={box.right} y={box.height - 9} textAnchor="end">{ends[1]}</text>
    </>
  );
}

const STATES = ['online', 'noneSeen', 'unknown'] as const;
const signsOf = (signs: AtcLanesProps['signs']) => ({ lanes }: Data): Signs => STATES.filter((state) => lanes.some((l) => l.spans.some((s) => s.state === state)))
  .map((state) => ({ kind: { drawn: <Span state={state} from={1} to={23} y={8} />, air: 1 }, text: signs[state] }));

/** A line for each flight from take-off to landing, and where along it ATC was online. */
export function AtcLanes({ label, signs, empty, ...data }: AtcLanesProps) {
  return <Chart label={label} data={data} draw={draw} table={table} edges={edges} height={() => data.lanes.length * LANE + FOOT} empty={data.lanes.length ? undefined : empty} signs={signsOf(signs)} />;
}
