import { shareOf, wordWidth, xAt, yAt, type Box } from '../lib/chart.ts';
import { Bar, Chart, Dot, FootWords, Line, sideOf, SideWords, type BarLook, type Signs } from './Chart.tsx';

export interface BarRow {
  id: string;
  label: string;
  /** With its unit. Where there is none it says so: "Not recorded". */
  figure: string;
  /** 0 to 1; null without a figure: the bar stays empty. */
  share: number | null;
}
/** A value and its words for the table. */
export interface Amount { value: number; figure: string }
export interface BarColumn {
  id: string;
  /** In the table: "10 Jan". */
  name: string;
  /** Under the column. Where the names have no room for all, every second or third stands there, and the last one. */
  foot?: string;
  /** Over the column: "3". */
  over?: string;
  figure: string;
  /** Null: not recorded. That is a small point under the columns, never a column of 0. */
  value: number | null;
  /** The pieces of a stack from the bottom up, one for each name of `series`. */
  parts?: readonly Amount[];
  /** The point of the line over this column. */
  line?: Amount | null;
}
interface Rows { rows: readonly BarRow[] }
interface Columns {
  columns: readonly BarColumn[];
  /** The names of the pieces of a stack, at most four. */
  series?: readonly string[];
  /** What the line over the columns is. */
  line?: string;
  /** What a column is, for the key beside the marked one. */
  bar?: string;
  /** The one column to see, the newest or the most, and what the key says of it. */
  marked?: { id: string; text: string };
  /** The numbers at the side, with a line across at each. */
  ticks?: readonly { at: number; text: string }[];
  /** What the table and the key say where nothing was recorded. */
  none?: string;
  /** Shown where there is no column yet. */
  empty?: string;
}
/** `head` names the columns of the table, for who can't see the bars: the name and the figure. */
export type BarsProps = { label: string; head: readonly [string, string] } & (Rows | Columns);

const STACK: readonly BarLook[] = ['bar', 'bar-white', 'bar-hollow', 'bar-ruled'];
type Data = Columns & { head: readonly [string, string] };

const edges = ({ columns, ticks }: Data) => ({ left: ticks ? sideOf(ticks.map((t) => t.text)) : 0, right: 0, top: columns.some((c) => c.over) ? 22 : 8, bottom: 30 });
const table = ({ head, columns, series = [], line, none = '' }: Data) => ({
  head: [...head, ...series, ...(line === undefined ? [] : [line])],
  rows: columns.map((c) => ({ id: c.id, cells: [c.name, c.figure, ...series.map((_, i) => c.parts?.[i]?.figure ?? none), ...(line === undefined ? [] : [c.line?.figure ?? none])] })),
});

/** The names under the columns, evenly: all of them, or every second, third and so on, always with the last one. */
function footed(columns: readonly BarColumn[], box: Box) {
  const n = columns.length, all = columns.map((c, i) => ({ x: xAt(i, n, box), text: c.foot ?? '' }));
  const at = ({ x, text }: { x: number; text: string }) => { const half = wordWidth(text) / 2, middle = Math.max(half, Math.min(box.width - half, x)); return { from: middle - half, to: middle + half }; };
  for (let step = 1; step < n; step++) {
    const some = all.filter((w, i) => w.text && (n - 1 - i) % step === 0);
    if (some.every((w, i) => !i || at(some[i - 1]).to + 6 <= at(w).from)) return some;
  }
  return all.slice(-1).filter((w) => w.text);
}

function draw({ columns, line, marked, ticks = [] }: Data, box: Box) {
  const n = columns.length, heightOf = (c: BarColumn) => c.parts?.reduce((sum, p) => sum + p.value, 0) ?? c.value ?? 0;
  const range = { from: 0, to: Math.max(...columns.flatMap((c) => [heightOf(c), c.line?.value ?? 0]), ...ticks.map((t) => t.at)) || 1 };
  const wide = Math.min(48, ((box.right - box.left) / n) * 0.56), y = (v: number) => yAt(v, range, box);
  return (
    <>
      <SideWords box={box} scale={range} words={ticks} lines />
      {columns.map((c, i) => {
        const x = xAt(i, n, box), left = x - wide / 2, high = y(heightOf(c)), look = c.id === marked?.id ? 'bar-marked' : line === undefined ? 'bar' : 'bar-quiet';
        if (c.value === null) return <Dot x={x} y={box.bottom - 4} kind="none" key={c.id} />;
        let from = 0;
        return (
          <g key={c.id}>
            {heightOf(c) <= 0 ? <Bar x={left} y={box.bottom - 2} width={wide} height={2} look={look} />
              : c.parts ? c.parts.map((p, k) => {
                if (p.value <= 0) return null;
                // A small gap keeps two pieces apart, unless one is too small for it.
                const top = y(from + p.value), high = y(from) - top, gap = from > 0 && high > 4 ? 2 : 0;
                from += p.value;
                return <Bar x={left} y={top} width={wide} height={high - gap} look={STACK[k % STACK.length]} key={k} />;
              }) : <Bar x={left} y={high} width={wide} height={box.bottom - high} look={look} />}
            {c.over && <text className="wl-chart__word" x={x} y={Math.min(high, box.bottom - 2) - 7} textAnchor="middle">{c.over}</text>}
          </g>
        );
      })}
      {line !== undefined && <Line points={columns.map((c, i) => (c.line ? { x: xAt(i, n, box), y: y(c.line.value) } : null))} />}
      <FootWords box={box} words={footed(columns, box).reverse()} />
    </>
  );
}

const signs = ({ columns, series = [], line, bar, marked, none }: Data): Signs => {
  const there = marked && columns.some((c) => c.id === marked.id && c.value !== null);
  return [
    ...series.slice(0, STACK.length).map((text, i) => ({ kind: STACK[i], text })), ...(bar && (there || line !== undefined) ? [{ kind: line === undefined ? 'bar' as const : 'bar-quiet' as const, text: bar }] : []),
    ...(there ? [{ kind: 'bar-marked' as const, text: marked.text }] : []), ...(line !== undefined && columns.some((c) => c.line) ? [{ kind: 'line' as const, text: line }] : []),
    ...(none && columns.some((c) => c.value === null) ? [{ kind: 'none' as const, text: none }] : []),
  ];
};

/** Names with a bar and a figure each, or columns over time: plain, stacked, or with a line over them. */
export function Bars({ label, head, ...given }: BarsProps) {
  if ('columns' in given) {
    const { empty, ...data } = given;
    return <Chart label={label} data={{ head, ...data }} draw={draw} table={table} edges={edges} height={() => 176} signs={signs} empty={given.columns.length ? undefined : empty ?? ''} />;
  }
  return (
    <div className="wl-bars" role="table" aria-label={label}>
      <div className="wl-said" role="row">{head.map((text) => <span role="columnheader" key={text}>{text}</span>)}</div>
      {given.rows.map((r) => (
        <div className="wl-bars__row" role="row" key={r.id}>
          <span className="wl-bars__name" role="rowheader">{r.label}</span>
          <span className="wl-bars__bar" aria-hidden="true">{r.share !== null && <span className="wl-bars__share" style={{ width: `${shareOf(r.share) * 100}%` }} />}</span>
          <span className="wl-bars__figure" role="cell" data-none={r.share === null || undefined}>{r.figure}</span>
        </div>
      ))}
    </div>
  );
}
