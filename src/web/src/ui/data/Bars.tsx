import { freeRoom, pieces, shareOf, wordWidth, xAt, yAt, type Box } from '../lib/chart.ts';
import { Bar, Chart, chosenAt, Dot, FootWords, Line, PickedSlot, sideOf, SideWords, type Picked, type BarLook, type Signs } from './Chart.tsx';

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
  /** Over the column: "3". Where they have no room for all, fewer, always with the marked one. */
  over?: string;
  figure: string;
  /** Null: not recorded. That is a small point under the columns, never a column of 0. */
  value: number | null;
  /** Its time is still to come: only its name stands there, with nothing over it. */
  coming?: true;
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
  /** The one column to see, the newest or the most, and what the key says of it. Without the words the name under the column says it. */
  marked?: { id: string; text?: string };
  /** The numbers at the side, with a line across at each. */
  ticks?: readonly { at: number; text: string }[];
  /** Its key stands at the chart beside it, which has the same pieces. */
  keyless?: boolean;
  /** What the table and the key say where nothing was recorded. */
  none?: string;
  /** Shown where there is no column yet. */
  empty?: string;
  /** A column can be chosen: its whole height, and none is too low for a finger. */
  pick?: Picked;
}
/** `head` names the columns of the table, for who can't see the bars: the name and the figure. */
export type BarsProps = { label: string; head: readonly [string, string] } & (Rows | Columns);

const STACK: readonly BarLook[] = ['bar', 'bar-white', 'bar-hollow', 'bar-ruled'];
type Data = Omit<Columns, 'pick'> & { head: readonly [string, string]; chosen?: string };

const edges = ({ columns, ticks }: Data) => ({ left: ticks ? sideOf(ticks.map((t) => t.text)) : 0, right: 0, top: columns.some((c) => c.over) ? 22 : 8, bottom: 30 });
const table = ({ head, columns, series = [], line, none = '' }: Data) => ({
  head: [...head, ...series, ...(line === undefined ? [] : [line])],
  rows: columns.map((c) => ({ id: c.id, cells: [c.name, c.figure, ...series.map((_, i) => c.parts?.[i]?.figure ?? none), ...(line === undefined ? [] : [c.line?.figure ?? none])] })),
});

/** The names under the columns, evenly: all of them, or every second, third and so on, always with the last one. */
function footed(columns: readonly BarColumn[], box: Box) {
  const n = columns.length, all = columns.map((c, i) => {
    const text = c.foot ?? '', half = wordWidth(text) / 2;
    return { text, half, x: Math.max(half + 2, Math.min(box.width - half - 2, xAt(i, n, box))) };
  });
  for (let step = 1; step < n; step++) {
    const some = all.filter((w, i) => w.text && (n - 1 - i) % step === 0);
    if (some.every((w, i) => !i || some[i - 1].x + some[i - 1].half + 6 <= w.x - w.half)) return some;
  }
  return all.slice(-1).filter((w) => w.text);
}

/** The numbers over the columns. Where there is no room for all, the marked one and then the highest come first; none stands on another one or on a higher column beside it. */
function numbered(columns: readonly BarColumn[], tops: readonly number[], wide: number, box: Box, marked?: string) {
  const free = freeRoom(box.width), n = columns.length, first = (i: number) => (columns[i].id === marked ? -1 : tops[i]);
  return columns.map((_, i) => i).filter((i) => columns[i].over && columns[i].value !== null).sort((a, b) => first(a) - first(b)).flatMap((i) => {
    const text = columns[i].over!, half = wordWidth(text, true) / 2, x = Math.max(half, Math.min(box.width - half, xAt(i, n, box)));
    const beside = tops.filter((_, k) => k !== i && Math.abs(xAt(k, n, box) - x) < half + wide / 2 + 4), over = Math.min(tops[i], ...beside);
    // The marked one keeps its number, higher up if it has to.
    const y = (columns[i].id === marked ? over : tops[i]) - 7;
    return (over < tops[i] && columns[i].id !== marked) || !free({ x, y, anchor: 'middle', strong: true }, text) ? [] : [{ x, y, text }];
  });
}

const pointsOf = ({ columns }: Data) => columns.map((c) => ({ id: c.id, name: c.name, said: <>{c.name}: <b>{c.figure}</b>.</> }));

function draw({ columns, line, marked, ticks = [], chosen }: Data, box: Box) {
  const n = columns.length, heightOf = (c: BarColumn) => c.parts?.reduce((sum, p) => sum + p.value, 0) ?? c.value ?? 0;
  const range = { from: 0, to: Math.max(...columns.flatMap((c) => [heightOf(c), c.line?.value ?? 0]), ...ticks.map((t) => t.at)) || 1 };
  const wide = Math.min(48, ((box.right - box.left) / n) * 0.56), y = (v: number) => yAt(v, range, box);
  return (
    <>
      {chosen !== undefined && <PickedSlot box={box} i={chosenAt(columns, chosen)} n={n} />}
      <SideWords box={box} scale={range} words={ticks} lines />
      {columns.map((c, i) => {
        const x = xAt(i, n, box), left = x - wide / 2, high = y(heightOf(c)), look = c.id === marked?.id ? 'bar-marked' : line === undefined ? 'bar' : 'bar-quiet';
        if (c.coming) return null;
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
          </g>
        );
      })}
      {numbered(columns, columns.map((c) => Math.min(y(heightOf(c)), box.bottom - 2)), wide, box, marked?.id).map((w) => <text className="wl-chart__word" x={w.x} y={w.y} textAnchor="middle" key={w.x}>{w.text}</text>)}
      {line !== undefined && <Line points={pieces(columns.map((c, i) => (c.line ? { x: xAt(i, n, box), y: y(c.line.value) } : null)))} />}
      <FootWords box={box} words={footed(columns, box).reverse()} />
    </>
  );
}

const signs = ({ columns, series = [], line, bar, marked, none }: Data): Signs => {
  const there = marked && columns.some((c) => c.id === marked.id && c.value !== null);
  return [
    ...series.slice(0, STACK.length).map((text, i) => ({ kind: STACK[i], text })), ...(bar && (there || line !== undefined) ? [{ kind: line === undefined ? 'bar' as const : 'bar-quiet' as const, text: bar }] : []),
    ...(there && marked.text ? [{ kind: 'bar-marked' as const, text: marked.text }] : []), ...(line !== undefined && columns.some((c) => c.line) ? [{ kind: 'line' as const, text: line }] : []),
    ...(none && columns.some((c) => c.value === null && !c.coming) ? [{ kind: 'none' as const, text: none }] : []),
  ];
};

/** Names with a bar and a figure each, or columns over time: plain, stacked, or with a line over them. */
export function Bars({ label, head, ...given }: BarsProps) {
  if ('columns' in given) {
    const { empty, keyless, pick, ...data } = given;
    return <Chart label={label} data={{ head, ...data, chosen: pick?.value }} draw={draw} table={table} edges={edges} height={() => 176} signs={keyless ? () => [] : signs} empty={given.columns.length ? undefined : empty ?? ''} pick={pick && { ...pick, of: pointsOf, pressed: true }} />;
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
