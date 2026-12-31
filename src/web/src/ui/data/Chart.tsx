import { Fragment, useId, useMemo, useRef, useState, type DOMAttributes, type MouseEvent, type PointerEvent, type ReactNode } from 'react';
import { curve, freeRoom, linePath, NARROW, outward, runs, slotAt, usual, wordWidth, yAt, type Box, type Point, type Scale } from '../lib/chart.ts';
import { alongAt, spotAt, wayOf, isOnePlace, nearestOf, onPlaceOf, underneath, type Spot } from '../lib/pick.ts';
import { useSame } from '../lib/same.ts';
import { useWidth } from '../lib/width.ts';
import { Button } from '../base/Button.tsx';
import { isStill } from '../line/lineClock.ts';

/** What a point says: in the band, not in it, not recorded, or where it stood before. */
export type PointSign = 'in' | 'out' | 'none' | 'before';
/** How a bar is filled. The four of a stack differ by more than their colour; `quiet` stands under a line, `marked` is the one to see. */
export type BarLook = 'bar' | 'bar-white' | 'bar-hollow' | 'bar-ruled' | 'bar-quiet' | 'bar-marked';
/** What a key can explain: the points, the newest one, the lines, the band, the mark over a point, and the bars. */
export type Sign = PointSign | 'newest' | 'line' | 'quiet' | 'dash' | 'band' | 'best' | BarLook;
/** What a key says of a sign. One that only a single chart has comes with its own small drawing, 24 by 16. */
export type Signs = readonly { kind: Sign | { drawn: ReactNode; /** As in AIR. */ air?: number }; text: string }[];
export interface Table { head: readonly string[]; rows: readonly { id: string; cells: readonly string[] }[] }
/** Room the drawing keeps for its words beside the plot. */
export interface Edges { left?: number; right?: number; top?: number; bottom?: number }
interface Choice {
  value: string;
  press: string;
  onPick: (id: string) => void;
  /** Another way on from the chosen one, for a day, an hour or a month: the flights behind it. */
  way?: (id: string) => ReactNode;
  /** The one that is open already: nothing leads on from it. */
  stays?: string;
  /** The one whose way on stands in words at another drawing of the page: here it opens by its point alone. */
  elsewhere?: string;
}
/** The words of the way on, and the id of that press: "Open this flight". */
interface Way { text: string; press: string }
/** Enter on the chosen one opens it, or a second press. Where several lie on one place a second press goes on to the next, so there a finger needs the way on too: neither is given without the other. */
type Opens = { onOpen: (id: string) => void; open: Way } | { onOpen?: undefined; open?: undefined };
/** What a page gives a drawing that can be picked from. */
export type Picked = Choice & Opens;
/** The words around the count of those that lie on one place: "One of", 2, "landings on this place.", and "landings drawn on this spot." where their values are not equal. Then what a press does, and what Enter does where the chosen one can be opened. */
export interface Together { of: string; place: string; spot: string; next: string; enter: string }
interface Reading<D> extends Choice {
  /** What can be chosen, from left to right: a name, and what is said of it in a sentence; null where it stands elsewhere on the page. */
  of: (data: D) => readonly { id: string; name: string; said: ReactNode }[];
  /** Where each of them stands, for a drawing in which they don't stand side by side: the nearest is taken. */
  spots?: (data: D, box: Box) => readonly Spot[];
  /** Which one is nearest to a place along the drawing, where they stand by a scale and may be many. */
  nearest?: (data: D, box: Box, x: number) => number;
  /** The name of the control, where it is something else than the drawing. */
  name?: string;
  /** Something is dragged along: a finger that only touches, or moves up or down, chooses nothing. The page scrolls under it. */
  drag?: true;
  /** Only a press chooses, the mouse on its way does not. What is said stands right under the drawing with the way on, and all four arrows go. */
  pressed?: boolean;
}
/** `together` is what is said where several lie on the place of the chosen one. Only without it something may open with no way on in words. */
export type Picking<D> = Reading<D> & (({ together: Together } & Opens) | { together?: undefined; onOpen?: (id: string) => void; open?: Way });
/** A drawing that is turned and not read along, as the globe: one stop of the focus with its own keys, and what lies in its corner. */
export interface Turning {
  press: string;
  /** Which keys there are, in a sentence. */
  keys: string;
  /** What is said of the chosen thing. */
  said: string;
  on: Pick<DOMAttributes<HTMLElement>, 'onPointerDown' | 'onPointerMove' | 'onPointerUp' | 'onPointerCancel' | 'onClick' | 'onKeyDown'>;
  corner: ReactNode;
}
export interface ChartProps<D> {
  /** The chart in one sentence. One that counts is made from the data that is shown. */
  label: string | ((shown: D) => string);
  /** Plain data, no functions: a snapshot that brings the same values again draws nothing. */
  data: D;
  /** The drawing: a function of its data and its room alone, written outside of the component. */
  draw: (data: D, box: Box) => ReactNode;
  /** What moves over the drawing, by itself: the drawing under it is not made again. */
  over?: (data: D, box: Box) => ReactNode;
  /** The same data in words, for who can't see the drawing. The first cell names the row. */
  table: (data: D) => Table;
  /** What is left of the data under 560 px: the drawing, the table and the keys all have it. */
  short?: (data: D) => D;
  /** What stands under the drawing and follows from its room, as the words that have none in it. */
  under?: (data: D, box: Box) => ReactNode;
  /** The words of the drawing are read before what stands under it: for one with more than words there. */
  tableFirst?: boolean;
  edges?: (data: D, width: number, height: number) => Edges;
  height?: (width: number) => number;
  /** Stands in place of the drawing where there is nothing to draw. */
  empty?: string;
  /** The key. As a function it names only what is shown. */
  signs?: Signs | ((shown: D) => Signs);
  pick?: Picking<D>;
  turn?: Turning;
}

/** A press that moves further than this is a drag: it chooses, and opens nothing. */
export const DRAG = 8;
/** A second press opens a point only this close to it, in pixels: half of what a finger needs. */
const REACH = 22;
/** Before it has a width it is drawn as on a tablet. */
const USUAL = 700;

/** The frame of every chart: it measures, draws once for each change of its data or its width, and gives the drawing its name, its table, its key and its keys. */
export function Chart<D>({ label: named, data: given, draw, over, table, short, under: below, tableFirst = false, edges, height: high = usual, empty, signs: told = [], pick, turn }: ChartProps<D>) {
  const [place, measured] = useWidth<HTMLDivElement>(), [entered, setEntered] = useState(isStill), all = useSame(given), keysAt = useId();
  // What a finger or a key has chosen. The flight that is chosen from the start is not in it: the first tap never leaves the chart.
  const settled = useRef<string | undefined>(undefined), second = useRef<{ id: string; x: number } | null>(null), finger = useRef<{ x: number; y: number; along: boolean } | null>(null);
  const width = measured || USUAL, height = Math.max(pick?.pressed ? 2 * REACH : 0, high(width)), narrow = width < NARROW, known = measured !== null;
  const data = useMemo(() => (short && narrow ? short(all) : all), [all, short, narrow]);
  const box = useMemo((): Box => {
    const { left = 0, right = 0, top = 8, bottom = 8 } = edges?.(data, width, height) ?? {};
    return { width, height, left, right: width - right, top, bottom: height - bottom };
  }, [data, edges, width, height]);
  const drawing = useMemo(() => (known && empty === undefined ? draw(data, box) : null), [draw, data, box, known, empty]);
  const rest = useMemo(() => (known && empty === undefined && below ? below(data, box) : null), [below, data, box, known, empty]);
  const words = useMemo(() => table(data), [table, data]), label = empty !== undefined ? '' : typeof named === 'string' ? named : named(data);
  // It stays as it is while a drawing is turned.
  const inWords = useMemo(() => (
    <div className="wl-said"><table>
      <caption>{label}</caption>
      <thead><tr>{words.head.map((text) => <th scope="col" key={text}>{text}</th>)}</tr></thead>
      <tbody>{words.rows.map((r) => <tr key={r.id}>{r.cells.map((text, i) => (i ? <td key={i}>{text}</td> : <th scope="row" key={i}>{text}</th>))}</tr>)}</tbody>
    </table></div>
  ), [label, words]);
  if (empty !== undefined) return <p className="wl-chart__empty">{empty}</p>;

  const signs = typeof told === 'function' ? told(data) : told;
  const points = pick?.of(data) ?? [], n = points.length, at = pick?.pressed ? chosenAt(points, pick.value) : points.findIndex((p) => p.id === pick?.value), point = points[at], onward = point && [pick?.stays, pick?.elsewhere].includes(point.id) ? undefined : pick?.open;
  const spots = pick?.spots?.(data, box), here = spots ? onPlaceOf(spots, point?.id) : [];
  const go = (i: number) => { const to = points[Math.max(0, Math.min(n - 1, i))]; if (to && to.id !== pick!.value) pick!.onPick(to.id); return to?.id; };
  /** Chooses what is under the pointer, and says whether that lies on it and not only next to it. */
  const under = (e: MouseEvent<HTMLElement> | PointerEvent<HTMLElement>) => {
    const along = alongAt(e);
    if (along === null) return null;
    if (pick!.nearest) return { id: go(pick!.nearest(data, box, (along / 100) * width)), on: true };
    if (spots) { const near = nearestOf(spots, spotAt(e), point?.id); return near ? { id: go(points.findIndex((p) => p.id === near.id)), on: near.far <= REACH } : null; }
    const x = (along / 100) * width;
    return { id: go(slotAt(x, n, box)), on: x >= box.left && x <= box.right };
  };
  const title = pick?.name ?? label;
  const picture = (
    <svg className="wl-chart" data-enter={!entered || undefined} style={{ height }} aria-hidden="true" onAnimationEnd={() => setEntered(true)}>{over ? <>{drawing}{known && over(data, box)}</> : drawing}</svg>
  );
  return (
    <div>
      {pick && n > 0 ? (
        <div className="wl-chart__place" ref={place} role="slider" tabIndex={0} aria-label={title} aria-valuemin={1} aria-valuemax={n} aria-valuenow={at + 1 || n} aria-valuetext={point?.name}
          data-press={pick.press}
          onPointerDown={(e) => {
            finger.current = null;
            if (pick.drag && e.pointerType !== 'mouse') { finger.current = { x: e.clientX, y: e.clientY, along: false }; return; }
            const found = under(e), id = found?.id;
            // A mouse has shown the flight before it presses, a finger has not.
            const seen = (e.pointerType === 'mouse' && !pick.pressed) || id === settled.current;
            // Of several on one place a press on the chosen one goes on to the next, as the words under the drawing say, also when nothing was pressed yet.
            second.current = id !== undefined && id === point?.id && (seen || here.length > 1) && found!.on ? { id, x: e.clientX } : null;
            settled.current = id ?? settled.current;
          }}
          onPointerMove={(e) => {
            // A mouse or a pen that is not down is only on its way.
            if (pick.pressed && !e.buttons) return;
            const down = finger.current;
            if (pick.drag && e.pointerType !== 'mouse' && !down) return;
            if (down && !down.along) {
              const far = Math.abs(e.clientX - down.x);
              if (far <= DRAG || far <= Math.abs(e.clientY - down.y)) return;
              down.along = true;
            }
            under(e); if (second.current && Math.abs(e.clientX - second.current.x) > DRAG) second.current = null;
          }}
          onPointerCancel={() => { second.current = null; finger.current = null; }}
          onClick={(e) => {
            const id = under(e)?.id, twice = id !== undefined && id === second.current?.id; second.current = null;
            if (!twice) return;
            if (here.length > 1) { const to = underneath(spots!, id); settled.current = to; pick.onPick(to); } else if (id !== pick.stays) pick.onOpen?.(id);
          }}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && point && point.id !== pick.stays && pick.onOpen) { e.preventDefault(); return pick.onOpen(point.id); }
            const way = wayOf(e, pick.pressed);
            if (way !== null) settled.current = go((at < 0 ? n - 1 : at) + way) ?? settled.current;
          }}>{picture}</div>
      ) : turn ? (
        <div className="wl-chart__turned">
          <div className="wl-chart__place" ref={place} role="application" tabIndex={0} aria-label={label} aria-describedby={keysAt} data-press={turn.press} {...turn.on}>{picture}</div>
          {turn.corner}
          <p className="wl-said" id={keysAt}>{turn.keys}</p>
        </div>
      ) : <div className="wl-chart__place" ref={place} role="img" aria-label={label}>{picture}</div>}
      {pick?.pressed && point && point.said !== null && (
        <div className="wl-chart__on">
          <p className="wl-chart__say" role="status">{point.said}{pick.together && here.length > 1 && ` ${pick.together.of} ${here.length} ${isOnePlace(here) ? pick.together.place : pick.together.spot} ${pick.together.next}${pick.onOpen ? ` ${pick.together.enter}` : ''}`}</p>
          {onward && pick.onOpen && <Button kind="link" beside press={onward.press} onPress={() => pick.onOpen!(point.id)}>{onward.text}</Button>}
          {pick.way?.(point.id)}
        </div>
      )}
      {signs.length > 0 && <ChartKey signs={signs} />}
      {!tableFirst && rest}
      {((pick && !pick.pressed) || turn) && <p className="wl-chart__said" role="status">{pick ? point?.said : turn!.said}</p>}
      {inWords}
      {tableFirst && rest}
    </div>
  );
}

/** Which one is chosen. One that is not among those shown, as on a phone with its last ten, gives way to the newest. */
export const chosenAt = (all: readonly { id: string }[], id: string | undefined) => { const at = all.findIndex((one) => one.id === id); return at < 0 ? all.length - 1 : at; };

const isBar = (kind: Sign): kind is BarLook => kind.startsWith('bar');
function swatch(kind: Sign) {
  if (kind === 'line' || kind === 'quiet' || kind === 'dash') return <Line points={[{ x: 1, y: 8 }, { x: 23, y: 8 }]} quiet={kind === 'quiet'} dash={kind === 'dash'} />;
  if (kind === 'band') return <rect className="wl-chart__band" x="1" y="2" width="22" height="12" />;
  if (kind === 'best') return <BestMark x={12} y={20} />;
  if (isBar(kind)) return <Bar x={5} y={1} width={14} height={14} look={kind} />;
  return kind === 'newest' ? <Dot x={12} y={8} kind="in" newest /> : <Dot x={12} y={8} kind={kind} />;
}
/** What is empty before a sign in its place of 24, in pixels: that much further left it stands, so that a row of signs begins on the edge with what is drawn. */
const AIR: Partial<Record<Sign, number>> = { in: 6, out: 6, before: 6, newest: 6, none: 9, best: 6 };
const airOf = (kind: Signs[number]['kind']) => (typeof kind !== 'string' ? kind.air ?? 0 : AIR[kind] ?? (isBar(kind) ? 4 : 0));
/** What each sign of a chart means. A chart shows it by `signs`; alone it stands over several tapes. */
export function ChartKey({ signs }: { signs: Signs }) {
  return (
    <ul className="wl-chart__key">
      {signs.map(({ kind, text }) => (
        <li className="wl-chart__sign" key={text}>
          <svg className="wl-chart__swatch" viewBox="0 0 24 16" aria-hidden="true" style={{ marginLeft: -airOf(kind) }}>
            {typeof kind === 'string' ? swatch(kind) : kind.drawn}
          </svg>{text}
        </li>
      ))}
    </ul>
  );
}

/** Under a drawing: what lies beyond it, with its true values. */
export const Beyond = ({ text }: { text: string }) => <div data-beyond=""><ChartKey signs={[{ kind: { drawn: <path className="wl-chart__dot" data-sign="in" d={outward(9, 8, { x: 1, y: 0 })} />, air: 4 }, text }]} /></div>;

/** So many of them are named there. */
const NAMED = 3;
/** The words for `Beyond`: the first of `far` with their true values, and how many more there are, between the two words of `more`. */
export const beyondSay = (before: string, far: readonly string[], [and, more]: readonly [string, string]) => `${before} ${far.slice(0, NAMED).join('; ')}${far.length > NAMED ? `; ${and} ${far.length - NAMED} ${more}` : ''}.`;

// ---- What a drawing is made of. Each stands where the box of the drawing says, in pixels.

/** The good range, the same tone in every chart. Both ends stand at their value: the scale has to hold them. */
export function Band({ box, scale, from, to }: { box: Box; scale: Pick<Scale, 'from' | 'to'>; from: number; to: number }) {
  const on = (v: number) => yAt(v, scale, box);
  return <rect className="wl-chart__band" x={box.left} width={box.right - box.left} y={on(to)} height={on(from) - on(to)} />;
}

/** Behind the chosen one of `n` that stand side by side: its whole column, with the word under it. */
export function PickedSlot({ box, i, n }: { box: Box; i: number; n: number }) {
  const wide = (box.right - box.left) / n;
  return <rect className="wl-chart__picked" x={box.left + i * wide + 1} y="1" width={Math.max(2, wide - 2)} height={box.height - 2} rx="4" />;
}

/** The words at the side of the plot, each at its value; with `lines` a line across at each. */
export function SideWords({ box, scale, words, lines }: { box: Box; scale: Pick<Scale, 'from' | 'to'>; words: readonly { at: number; text: string }[]; lines?: boolean }) {
  return words.map(({ at, text }) => {
    const y = yAt(at, scale, box);
    return (
      <Fragment key={at}>
        {lines && <line className="wl-chart__grid" x1={box.left} x2={box.right} y1={y} y2={y} />}
        <text className="wl-chart__word" x={box.left - 8} y={y + 5} textAnchor="end">{text}</text>
      </Fragment>
    );
  });
}
/** The room at the left that the longest of these words needs. */
export const sideOf = (words: readonly string[]) => Math.ceil(Math.max(0, ...words.map((text) => wordWidth(text)))) + 16;

/** Nearer to an end than this a word stands on it. */
const NEAR = 24;
/** The words under the plot, each in the middle under its place and never over the edge. The first one asks first; one without room is left out, as the table has it. */
export function FootWords({ box, words, ends = false }: { box: Box; /** A word this close to an end of the drawing stands on it. */ ends?: boolean; words: readonly { x: number; text: string; strong?: boolean }[] }) {
  const free = freeRoom(box.width), y = box.height - 9;
  return words.map(({ x: wanted, text, strong }, i) => {
    const half = wordWidth(text, strong) / 2, x = Math.max(half, Math.min(box.width - half, wanted)), end = !ends ? null : box.width - half - x < NEAR ? 'end' : x - half < NEAR ? 'start' : null, at = end === 'end' ? box.width : end ? 0 : x;
    return free({ x: at, y, strong, anchor: end ?? 'middle' }, text) && <text className={strong ? 'wl-chart__word wl-chart__word--strong' : 'wl-chart__word'} x={at} y={y} textAnchor={end ?? 'middle'} key={i}>{text}</text>;
  });
}

/** One line. Null is a gap: nothing is drawn over it. `newest` for the one of several that is the last flight, `straight` for many points close together, `quiet` for what is only there to compare, `dash` for a second measure or an aim: that one stands there at once. */
export function Line({ points, newest, straight, quiet, dash }: { points: readonly (Point | null)[]; newest?: boolean; straight?: boolean; quiet?: boolean; dash?: boolean }) {
  return runs(points).map((run, i) => {
    const d = straight ? linePath(run, 1) : curve(run);
    return d && <path className="wl-chart__line" data-newest={newest || undefined} data-quiet={quiet || undefined} data-dash={dash || undefined} d={d} pathLength={dash ? undefined : 1} key={i} />;
  });
}

/** One flight: filled in the band, hollow outside of it, small and muted where it was not recorded: that one stands under the plot, never where a value of 0 would. The newest one is white. */
export function Dot({ x, y, kind, newest, chosen, size = 4 }: Point & { kind: PointSign; newest?: boolean; chosen?: boolean; size?: number }) {
  return <circle className="wl-chart__dot" data-sign={kind} data-newest={newest || chosen || undefined} data-chosen={chosen || undefined} cx={x} cy={y} r={kind === 'none' ? 2 : chosen ? size * 2 : size} />;
}

/** Over a point: the best there was. */
export function BestMark({ x, y }: Point) {
  return <path className="wl-chart__best" d={`M${x - 5} ${y - 16}h10l-5 7z`} />;
}

/** On a line, at a place that is no flight: what is usual, or a new plan. */
export function Mark({ x, y }: Point) {
  return <path className="wl-chart__mark" d={`M${x} ${y - 7}l7 7-7 7-7-7z`} />;
}

/** One bar, or one piece of a stack, standing at `y` with its height below. */
export function Bar({ x, y, width, height, look }: Point & { width: number; height: number; look: BarLook }) {
  const edge = look === 'bar-hollow' || look === 'bar-ruled' ? 1 : 0, rules = look === 'bar-ruled' ? Math.floor((height - 2) / 4) : 0;
  return (
    <>
      <rect className="wl-chart__bar" data-look={look} x={x + edge} y={y + edge} width={Math.max(0, width - 2 * edge)} height={Math.max(0, height - 2 * edge)} rx="2" />
      {rules > 0 && <path className="wl-chart__rules" d={Array.from({ length: rules }, (_, i) => `M${x + 1} ${+(y + 4 * (i + 1)).toFixed(1)}h${+(width - 2).toFixed(1)}`).join('')} />}
    </>
  );
}
