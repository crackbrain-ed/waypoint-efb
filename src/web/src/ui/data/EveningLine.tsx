import { freeRoom, wordWidth, type Box } from '../lib/chart.ts';
import { Chart, Dot, Mark, type Signs, type Table } from './Chart.tsx';

/** wayPoint's own steps, a wait for a tool, the services at the stand, the pilot's own time, or not told apart. */
export type EveningKind = 'waypoint' | 'tool' | 'services' | 'pilot' | 'unknown';
export interface EveningPiece {
  /** "Plan", or the word of its kind. */
  word: string;
  minutes: number;
  /** "3 min". */
  figure: string;
  kind: EveningKind;
}
interface Data {
  /** From Dispatch to off blocks, one after the other. */
  pieces: readonly EveningPiece[];
  /** Where a newer plan was read, in minutes after Start. `figure` is the table's: "after 9 min". */
  marks?: readonly { at: number; word: string; figure: string }[];
  /** The two columns of its table: what it was, and how long. */
  head: readonly [string, string];
}
export interface EveningLineProps extends Data {
  /** The line in one sentence. */
  label: string;
  /** What each look of the line means, and the mark. Only what is drawn is named. */
  signs: Record<EveningKind, string> & { mark: string };
  /** Shown where there was no evening from Dispatch to off blocks. */
  empty: string;
}

/** Two rows of words over the line, two under it. */
const HIGH = 100, LINE = 46;
const ROWS = [[LINE - 30, LINE - 14], [LINE + 26, LINE + 43]] as const;
const KINDS = ['waypoint', 'tool', 'services', 'pilot', 'unknown'] as const;
const edges = () => ({ left: 10, right: 10, top: 0, bottom: 0 });
const table = ({ head, pieces, marks = [] }: Data): Table => ({ head, rows: [...pieces.map((p, i) => ({ id: `${i}`, cells: [p.word, p.figure] })), ...marks.map((m, i) => ({ id: `m${i}`, cells: [m.word, m.figure] }))] });

/** Where each piece lies, and which have room for their word. */
function placedIn({ pieces, marks = [] }: Data, box: Box) {
  // A plan that was read after off blocks makes the scale longer than the line.
  const off = pieces.reduce((n, p) => n + p.minutes, 0), minutes = [0, off, ...marks.map((m) => m.at)], first = Math.min(...minutes), all = Math.max(...minutes) - first || 1, x = (minute: number) => box.left + ((minute - first) / all) * (box.right - box.left);
  let at = 0;
  const placed = pieces.map((p, i) => { const from = x(at); at += p.minutes; return { ...p, i, from, to: x(at) }; });
  // The longest piece asks first, for its own side and then for the other. One without room has its word under the line.
  const free = freeRoom(box.width), words = [...placed].sort((a, b) => b.minutes - a.minutes).flatMap((p) => {
    const long = wordWidth(p.word) > wordWidth(p.figure) ? p.word : p.figure, half = wordWidth(long) / 2, middle = Math.max(half, Math.min(box.width - half, (p.from + p.to) / 2));
    const rows = (p.i % 2 ? [0, 1] : [1, 0]).map((side) => ROWS[side]).find((row) => row.map((y) => free({ x: middle, y, anchor: 'middle' }, long)).every(Boolean));
    // Moved in from the edge, it still stands at its piece.
    return rows ? [{ ...p, middle, rows }] : [];
  });
  return { x, end: x(off), placed, words };
}

function draw(data: Data, box: Box) {
  const { x, end, placed, words } = placedIn(data, box), { marks = [] } = data;
  const small = Math.max(2.5, Math.min(6, ...placed.map((p) => (p.to - p.from) / 2.5)));
  return (
    <>
      {placed.map((p) => <path className="wl-evening-line__piece" data-kind={p.kind} d={`M${p.from} ${LINE}H${p.to}`} key={p.i} />)}
      {placed.map((p) => <circle className="wl-evening-line__start" cx={p.from} cy={LINE} r={small} key={p.i} />)}
      <Dot x={end} y={LINE} kind="in" newest size={7} />
      {marks.map((m, i) => <Mark x={x(m.at)} y={LINE} key={i} />)}
      {words.map((w) => (
        <g key={w.i}>
          <text className="wl-evening-line__word" x={w.middle} y={w.rows[0]} textAnchor="middle">{w.word}</text>
          <text className="wl-chart__word" x={w.middle} y={w.rows[1]} textAnchor="middle">{w.figure}</text>
        </g>
      ))}
    </>
  );
}

/** The pieces without room for their word, in their order. */
function under(data: Data, box: Box) {
  const { placed, words } = placedIn(data, box), rest = placed.filter((p) => !words.some((w) => w.i === p.i));
  return rest.length > 0 && <ul className="wl-evening-line__rest">{rest.map((p) => <li className="wl-evening-line__part" key={p.i}><b className="wl-evening-line__name">{p.word}</b> {p.figure}</li>)}</ul>;
}

const signsOf = (signs: EveningLineProps['signs']) => ({ pieces, marks = [] }: Data): Signs => [
  ...KINDS.filter((kind) => pieces.some((p) => p.kind === kind)).map((kind) => ({ kind: { drawn: <path className="wl-evening-line__piece" data-kind={kind} d="M1 8H23" /> }, text: signs[kind] })),
  ...(marks.length ? [{ kind: { drawn: <Mark x={12} y={8} />, air: 4 }, text: signs.mark }] : []),
];

/** One line from Dispatch to off blocks, in pieces: each with its word and its minutes. */
export function EveningLine({ label, signs, empty, ...data }: EveningLineProps) {
  return <Chart label={label} data={data} draw={draw} under={under} table={table} edges={edges} height={() => HIGH} empty={data.pieces.length ? undefined : empty} signs={signsOf(signs)} />;
}
