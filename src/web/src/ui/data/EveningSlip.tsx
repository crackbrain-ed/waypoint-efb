import type { ReactNode } from 'react';
import { firstOf, freeRoom, linePath, NARROW, runs, wordWidth, type Box, type Point } from '../lib/chart.ts';
import { Chart, ChartKey, Dot, sideOf, type Signs, type Table } from './Chart.tsx';
import { useGliding } from '../lib/glide.ts';
import { heightLine, type HeightLine } from '../lib/heightLine.ts';
import { FROM_ABOVE } from '../lib/plane.ts';
import { BAND, BARE, CELL, cellsOf, LIST, wordsOf, type Cell } from '../lib/slipBand.ts';
import { halfOf, lay, WindSign, WindStream, type StreamPoint } from '../weather/WindStream.tsx';
import { WindRound, type WindRoundProps } from '../weather/WindRound.tsx';
import { Cities, type HeightAt, type ProfileChartProps } from './ProfileChart.tsx';

/** The parts of an evening, each between two of its moments: Dispatch to off blocks, taxi out, air time, taxi in. */
export const SLIP_PARTS = ['before', 'out', 'air', 'in'] as const;
export type SlipPart = (typeof SLIP_PARTS)[number];
/** A part, or the stand after them. */
type Part = SlipPart | 'stand';
const PARTS: readonly Part[] = [...SLIP_PARTS, 'stand'];
/** Dispatch, off blocks, take-off, landing or on stand, in minutes after Dispatch; before it they are below 0. Null: it can't be told. */
export interface SlipMoment {
  name: string;
  plan: number | null;
  flown: number | null;
  /** The two times in words, also where one can't be told. */
  planTime: string;
  time: string;
}
/** What one press says: "Taxi out", "14 min", "+2", and the sentence under the parts. The stand has no figure without a plan. */
export interface SlipWords { name: string; figure?: string; difference?: string; say: string }
/** What stood out: a stretch of the way with its minutes over it, a point of the way, or a part of the evening. `said` is its sentence for who can't see it. */
export type SlipMark =
  | { kind: 'stretch'; plan: number; flown: number; height: number; text: string; said: string }
  | { kind: 'point'; at: number; height: number; said: string }
  | { kind: 'part'; part: SlipPart };
/** The minutes the aircraft can stand at, and the one it stands at now. */
export interface SlipMoves {
  /** After Dispatch, in order. */
  at: readonly number[];
  now: number;
  /** The control's name, and what is so at that minute. */
  name: string;
  words: string;
  press: string;
  onPick: (at: number) => void;
}
/** What the air was like on the way, in minutes after Dispatch. What was not recorded is not in it. */
export interface SlipStream {
  /** The wind along the way in knots, above 0 from behind; even between two of them. Null: can't tell. */
  wind: readonly { at: number; kt: number | null }[];
  /** The strongest, said once: whole, and as a phone has room for it. */
  most: { at: number; text: string; short: string } | null;
  /** Rough air: where it was told, and each stretch that was met. */
  told: { from: number; to: number; text: string } | null;
  met: readonly { from: number; to: number; text?: string }[];
  /** Where ATC was online. */
  atc: readonly { from: number; to: number }[];
  /** For the key: only what is drawn. */
  signs: { wind?: string; told?: string; met?: string; atc?: string };
  /** For who can't see the drawing. */
  said: string;
}
/** What was so where the aircraft stands. */
export interface SlipNow {
  /** The wind around it. Null: none is known there, or it stands on the ground. */
  wind: WindRoundProps['wind'];
  values: readonly { id: string; name: string; text: string; under?: string }[];
  /** Its id for the wiring. */
  wire: string;
  /** Under the values, or in their place while they are read. */
  children?: ReactNode;
}
interface Data {
  moments: readonly [SlipMoment, SlipMoment, SlipMoment, SlipMoment, SlipMoment];
  /** The heights over the minutes after Dispatch; null is a gap. */
  flown: readonly HeightAt[];
  plan: readonly HeightAt[];
  mark?: SlipMark;
  stream?: SlipStream;
  /** The last minute that is told of the evening, where its end was not seen: the drawing has room for it. */
  end?: number | null;
  /** The names of the two rails. */
  rails: { plan: string; flown: string };
  /** Said under the drawing where off blocks was planned before Dispatch was pressed: the plan's line begins with it then, and Dispatch has no point there. */
  early: string;
  /** Over the three columns of the table: the moment, the plan, and yours. */
  head: readonly [string, string, string];
  cities?: ProfileChartProps['cities'];
}
export interface EveningSlipProps extends Data {
  /** The drawing in one sentence. */
  label: string;
  /** What each press says. `stand` is the sum; null: it was not seen. */
  parts: Record<SlipPart, SlipWords> & { stand: SlipWords | null };
  /** The name of the presses together. */
  partsLabel: string;
  /** The part the aircraft is in: it is marked. Null: that is not known. */
  here: Part | null;
  /** The part that is open; null: none. */
  value: Part | null;
  press: string;
  onPick: (part: Part) => void;
  signs: { flown: string; plan: string; mark: string };
  /** Shown where nothing of the evening is known. */
  empty: string;
  /** Where the aircraft stands, in minutes after Dispatch, while it can't be moved. */
  aircraft?: number | null;
  /** How high it stands: over the field in feet, on the line where there is one at its minute, or 0 on the ground. Null: not known, so it stands on the rail alone. Missing: the line says it. */
  high?: number | null;
  /** With it the aircraft goes along the evening, by a press, a drag or the keys. */
  moves?: SlipMoves;
  now?: SlipNow;
  /** What is inside of the open part. */
  children?: ReactNode;
}
type Drawn = Data & { marked: Part | null };

/** Where all stands from top to bottom: the highest flight, the ground and the two rails. The parts stand so far under the lower one. */
const WIDE = { top: 66, ground: 216, plan: 246, you: 282 }, SMALL = { top: 52, ground: 156, plan: 186, you: 222 }, PARTS_AT = 36;
const placeOf = (width: number) => (width < NARROW ? SMALL : WIDE);
/** Cells without words are in the drawing itself, the others right under it. */
const highOf = (width: number) => placeOf(width).you + PARTS_AT + (width < LIST ? BARE + 2 : 0);
/** Heights up to this one are drawn to one scale, so a low flight looks low. */
const CEILING = 38000;
/** A city drawing is so wide at most, and as wide as this share of the way at most. */
const CITY = 253, SHARE = 0.48;

const known = (n: number | null): n is number => n !== null;
const edges = ({ rails }: Drawn) => ({ left: sideOf([rails.plan, rails.flown]), right: 6, top: 0, bottom: 0 });
const table = ({ head, moments }: Drawn): Table => ({ head, rows: moments.map((m) => ({ id: m.name, cells: [m.name, m.planTime, m.time] })) });

/** Where a minute and a height stand. Everything in the drawing asks here. */
function placesIn({ moments, flown, plan, mark, end = null }: Drawn, box: Box) {
  const at = placeOf(box.width);
  const minutes = [0, ...moments.flatMap((m) => [m.plan, m.flown]).filter(known), ...(known(end) ? [end] : []), ...[...flown, ...plan].map((p) => p.at), ...(mark?.kind === 'stretch' ? [mark.plan, mark.flown] : [])];
  const [from, to] = minutes.reduce(([least, most], m) => [Math.min(least, m), Math.max(most, m)], [0, 1]), high = [...flown, ...plan].reduce((most, p) => Math.max(most, p.height ?? 0), CEILING);
  return { at, x: (minute: number) => box.left + ((minute - from) / (to - from)) * (box.right - box.left), y: (height: number) => at.ground - (Math.max(0, height) / high) * (at.ground - at.top) };
}

/** Off blocks was planned before Dispatch was pressed. */
const isEarly = ({ moments: [dispatch, off] }: Data) => known(dispatch.plan) && known(off.plan) && off.plan < dispatch.plan;

/** The times under your rail. Where two would touch take-off goes. Off blocks and the landing have theirs in the table alone. */
function timesOf({ moments }: Drawn, x: (minute: number) => number, box: Box) {
  const anchors = ['start', null, 'start', null, 'end'] as const, free = freeRoom(box.width);
  const all = moments.flatMap((m, i) => (known(m.flown) && anchors[i] ? [{ i, x: x(m.flown), anchor: anchors[i], name: box.width < NARROW ? '' : `${m.name} `, time: m.time }] : []));
  return [...all].sort((a, b) => Number(a.i === 2) - Number(b.i === 2)).filter((t) => free({ x: t.x, y: 0, anchor: t.anchor, strong: true }, t.name + t.time) || t.i !== 2);
}

/** The parts of the evening, each from its first moment to its last. */
const cellsIn = (data: Drawn, x: (minute: number) => number) => cellsOf(data.moments.map((m) => m.flown), data.end ?? null, x);
const Cells = ({ cells, marked, top, height }: { cells: readonly Cell[]; marked: Part | null; top: number; height: number }) => cells.map(({ part, left, right, open }) => (
  <rect className="wl-evening-slip__cell" data-part={PARTS[part]} data-on={PARTS[part] === marked || undefined} data-open={open || undefined} x={left + 1} y={top} width={Math.max(2, right - left - 2)} height={height} rx="3" key={part} />
));

/** The mark on the line of the flight: a stretch with its two ends, or a circle around a point. `clear`: so far over the line its words stand. */
function markOf(mark: SlipMark | undefined, line: HeightLine, x: (minute: number) => number, y: (height: number) => number, box: Box, clear: number, free: ReturnType<typeof freeRoom>): ReactNode {
  if (!mark || mark.kind === 'part') return null;
  const on = (minute: number) => y(line.at(minute) ?? mark.height);
  if (mark.kind === 'point' || mark.plan === mark.flown) { const at = mark.kind === 'point' ? mark.at : mark.flown; return <circle className="wl-evening-slip__mark" cx={x(at)} cy={on(at)} r="8" />; }
  // As far as it was flown it lies on the line, and level from there on.
  const way = Array.from({ length: 9 }, (_, i) => mark.plan + ((mark.flown - mark.plan) * i) / 8).map((minute) => ({ x: x(minute), y: on(Math.min(minute, mark.flown)) })), high = Math.min(...way.map((p) => p.y));
  const [a, b] = [way[0], way[8]], half = wordWidth(mark.text, true) / 2, at = { x: Math.max(half, Math.min(box.width - half, (a.x + b.x) / 2)), y: high - clear };
  free({ ...at, anchor: 'middle', strong: true }, mark.text);
  return (
    <>
      <path className="wl-evening-slip__mark" data-kind="stretch" d={linePath(way, 1)!} />
      <path className="wl-evening-slip__mark" d={`M${a.x} ${a.y - 9}v18M${b.x} ${b.y - 9}v18`} />
      <text className="wl-chart__word wl-chart__word--strong wl-evening-slip__over" {...at} textAnchor="middle">{mark.text}</text>
    </>
  );
}

/** The way between two minutes with the wind on it, in pieces: one ends where the height is not known, or, with `windy`, the wind. */
function waysOf({ stream }: Drawn, line: HeightLine, x: (minute: number) => number, y: (height: number) => number, from: number, to: number, windy: boolean): StreamPoint[][] {
  const wind = stream?.wind ?? [], stops = [...new Set([from, to, ...[...wind.map((w) => w.at), ...line.stops].filter((at) => at > from && at < to)])].sort((a, b) => a - b);
  return runs(stops.map((at): StreamPoint | null => {
    const height = line.at(at), kt = windAt(wind, at);
    return height !== null && (kt !== null || !windy) ? { x: x(at), y: y(height), kt: kt ?? 0 } : null;
  }));
}
function windAt(wind: SlipStream['wind'], minute: number): number | null {
  const next = firstOf(wind.length, (i) => wind[i].at >= minute), to = wind[next], from = to?.at === minute ? to : wind[next - 1];
  return !to || !from || to.kt === null || from.kt === null ? null : to === from ? to.kt : from.kt + ((minute - from.at) / (to.at - from.at)) * (to.kt - from.kt);
}
/** A line as it is drawn, without the stretches that shake. */
function drawnLine(line: HeightLine, met: SlipStream['met'] = []): HeightAt[] {
  const stops = met.length ? [...new Set([...line.stops, ...met.flatMap(({ from, to }) => [from, (from + to) / 2, to])])].sort((a, b) => a - b) : line.stops;
  return stops.map((at) => ({ at, height: met.some(({ from, to }) => at > from && at < to) ? null : line.at(at) }));
}
/** So far over the line and over the band words and the dotted line stand. */
const OVER = 8, SHAKE = 5, WAVE = 8;
/** Rough air: the line itself shakes where it was met, and a dotted line stands over the band where it was told. */
function roughOf(data: Drawn, line: HeightLine, x: (minute: number) => number, y: (height: number) => number, narrow: boolean) {
  const { told = null, met = [] } = data.stream ?? {}, laid = (from: number, to: number) => waysOf(data, line, x, y, from, to, false), path = (points: readonly Point[]) => linePath(points, 1) ?? '';
  const over = told ? OVER + Math.max(0, ...laid(told.from, told.to).flat().map((p) => halfOf(p.kt, narrow))) : 0;
  const dots = told ? laid(told.from, told.to).map((way) => way.map((p) => ({ x: p.x, y: p.y - over }))) : [];
  const shakes = met.flatMap(({ from, to }) => laid(from, to)).map((points) => {
    const way = lay(points.length > 1 ? points : [points[0], points[0]]), waves = Math.max(3, Math.round(way.long / WAVE));
    return path(Array.from({ length: waves + 1 }, (_, i) => way.beside((way.long * i) / waves, i % waves ? (i % 2 ? -SHAKE : SHAKE) : 0)));
  });
  /** Its words stand in the middle of the stretch, over all that is drawn there. */
  const say = (one: { from: number; to: number; text?: string } | null, clear: number) => { const points = one?.text ? laid(one.from, one.to).flat() : []; return points.length ? [{ text: one!.text!, from: x(one!.from), to: x(one!.to), y: Math.min(...points.map((p) => p.y - Math.max(clear, halfOf(p.kt, narrow)))) - OVER }] : []; };
  /** Whether a word there would stand on the dotted line. */
  const crossed = (p: Point & { anchor: string }, text: string) => { const long = wordWidth(text), left = p.anchor === 'end' ? p.x - long : p.anchor === 'middle' ? p.x - long / 2 : p.x; return dots.some((way) => way.some((b, i) => { const a = way[Math.max(0, i - 1)]; return Math.min(a.x, b.x) < left + long + 2 && left - 2 < Math.max(a.x, b.x) && Math.min(a.y, b.y) < p.y + 5 && p.y - 13 < Math.max(a.y, b.y); })); };
  return { crossed, dots: dots.map(path).join(''), shakes: shakes.join(''), words: [...say(told, over), ...met.flatMap((m) => say(m, SHAKE))] };
}
/** The strongest wind in words: under the band on level flight, else inside of the climb or the descent; over it where there is no room. */
function mostOf(data: Drawn, line: HeightLine, x: (minute: number) => number, y: (height: number) => number, box: Box, free: ReturnType<typeof freeRoom>, crossed: ReturnType<typeof roughOf>['crossed']) {
  const most = data.stream?.most, way = most && line.around(most.at);
  if (!most || !way) return null;
  const [from, to] = way;
  const narrow = box.width < NARROW, text = narrow ? most.short : most.text, wide = wordWidth(text) / 2, at = { x: x(most.at), y: y(line.at(most.at)!) }, half = halfOf(windAt(data.stream!.wind, most.at) ?? 0, narrow), rises = y(from.height!) - y(to.height!), steep = Math.abs(rises) > (x(to.at) - x(from.at)) * 0.4;
  const middle = (high: number) => ({ x: Math.max(wide, Math.min(box.width - wide, at.x)), y: high, anchor: 'middle' as const }), low = Math.min(y(0) - 8, at.y + half + 20), inside = rises > 0 ? { x: at.x + half, y: low, anchor: 'start' as const } : { x: at.x - half, y: low, anchor: 'end' as const };
  const place = [...(steep ? [inside] : []), middle(low), middle(at.y - half - 12), inside, middle(low + 18), middle(low + 36)].find((p) => !crossed(p, text) && free(p, text));
  return place && <text className="wl-chart__word wl-evening-slip__over" data-most="" x={place.x} y={place.y} textAnchor={place.anchor}>{text}</text>;
}
/** The aircraft at its minute: on the ground, or on the flown line where that is known, and on the pilot's rail always. It flies there along the line. */
function Aircraft({ data, box, minute, stands }: { data: Drawn; box: Box; minute: number; stands?: number | null }) {
  const { at, x, y } = placesIn(data, box), here = useGliding(minute), left = x(here), line = heightLine(data.flown), [, , { flown: up }, { flown: down }] = data.moments;
  const flies = !((known(up) && here <= up) || (known(down) && here >= down)), told = here === minute ? stands : undefined, height = told === undefined ? (flies ? line.at(here) : 0) : told && (line.at(here) ?? told), high = height === null ? null : y(height);
  const [a, b] = (height && line.around(here)) || [], turn = a && b && b.at > a.at ? (Math.atan2(y(b.height!) - y(a.height!), x(b.at) - x(a.at)) * 180) / Math.PI : 0;
  return (
    <g data-aircraft={minute}>
      {high !== null && <path className="wl-evening-slip__stem" d={`M${left} ${high}V${at.you}`} />}
      <circle className="wl-evening-slip__now-at" cx={left} cy={at.you} r="6" />
      {high !== null && <path className="wl-evening-slip__aircraft" d={FROM_ABOVE} transform={`translate(${left} ${high}) rotate(${+(turn + 90).toFixed(1)}) scale(${box.width < NARROW ? 0.95 : 1.15})`} />}
    </g>
  );
}
/** Which of the minutes is nearest to a place along the drawing. */
const nearestTo = (all: readonly number[]) => (data: Drawn, box: Box, left: number): number => {
  const { x } = placesIn(data, box);
  return all.reduce((best, minute, i) => (Math.abs(x(minute) - left) < Math.abs(x(all[best]) - left) ? i : best), 0);
};

function draw(data: Drawn, box: Box) {
  const { plan, rails, cities, mark, stream } = data, { at, x, y } = placesIn(data, box), narrow = box.width < NARROW, free = freeRoom(box.width), line = heightLine(data.flown), rough = roughOf(data, line, x, y, narrow);
  const flying = stream ? waysOf(data, line, x, y, stream.wind[0]?.at ?? 0, stream.wind.at(-1)?.at ?? 0, true) : [], held = mark?.kind === 'stretch' ? stream?.wind.filter((w) => w.at >= Math.min(mark.plan, mark.flown) - 5 && w.at <= Math.max(mark.plan, mark.flown) + 5) : [];
  const marked = markOf(mark, line, x, y, box, Math.max(26, ...(held ?? []).map((w) => halfOf(w.kt ?? 0, narrow) + 12)), free), most = mostOf(data, line, x, y, box, free, rough.crossed);
  // All of them have room, or the key alone says it.
  const over = narrow ? [] : rough.words.flatMap((w) => [{ x: (w.from + w.to) / 2, anchor: 'middle' as const }, { x: w.to, anchor: 'end' as const }, { x: w.from, anchor: 'start' as const }].map((at) => ({ ...at, y: w.y, text: w.text })).filter((p) => !rough.crossed(p, w.text)).find((p) => free(p, w.text)) ?? []);
  // Off blocks may be planned before Dispatch was pressed: the plan begins there then, and Dispatch has no place on it.
  const moments = isEarly(data) ? data.moments.map((m, i) => (i ? m : { ...m, plan: null })) : data.moments;
  const way = (points: readonly HeightAt[]) => runs(points.map((p): Point | null => (p.height === null ? null : { x: x(p.at), y: y(p.height) }))).map((run) => linePath(run, 1)).filter(Boolean).join('');
  // A rail is broken where one of its moments can't be told.
  const rail = (minutes: readonly (number | null)[], high: number) => runs(minutes).filter((run) => run.length > 1).map((run) => `M${x(run[0])} ${high}H${x(run.at(-1)!)}`).join('');
  const cells = cellsIn(data, x), parts = at.you + PARTS_AT, flown = moments.map((m) => m.flown), seen = flown.reduce<number>((last, m, i) => (known(m) ? i : last), -1);
  // Without its end it goes on as far as it was recorded.
  const recorded = seen >= 0 && seen < 4 && known(data.end ?? null) && data.end! > flown[seen]! ? [...flown.slice(0, seen + 1), data.end!] : flown;
  return (
    <>
      <Cities cities={cities} left={box.left} right={box.width} floor={at.ground} width={Math.min(CITY, (box.right - box.left) * SHARE)} />
      {box.width < LIST ? <Cells cells={cells} marked={data.marked} top={parts} height={BARE} /> : <path className="wl-evening-slip__stem" d={flown.filter(known).map((minute) => `M${x(minute)} ${at.you}V${parts}`).join('')} />}
      <WindStream ways={flying} ground={at.ground} narrow={narrow} />
      <path className="wl-evening-slip__thin" d={`M${box.left} ${at.ground}H${box.width}`} />
      <path className="wl-evening-slip__plan" d={way(drawnLine(heightLine(plan)))} />
      <path className="wl-evening-slip__flown" d={way(drawnLine(line, stream?.met))} />
      {rough.dots && <path className="wl-evening-slip__plan" data-told="" d={rough.dots} />}
      {rough.shakes && <path className="wl-evening-slip__rough" d={rough.shakes} />}
      {stream && stream.atc.length > 0 && <path className="wl-evening-slip__atc" d={stream.atc.map((a) => `M${x(a.from)} ${at.you}H${x(a.to)}`).join('')} />}
      <path className="wl-evening-slip__plan" data-rail="" d={rail(moments.map((m) => m.plan), at.plan)} />
      <path className="wl-evening-slip__flown" data-rail="" d={rail(recorded, at.you)} />
      {marked}
      {moments.map((m, i) => i > 0 && known(m.plan) && known(m.flown) && <path className="wl-evening-slip__thin" data-slip="" d={`M${x(m.plan)} ${at.plan}L${x(m.flown)} ${at.you}`} key={m.name} />)}
      {moments.map((m) => known(m.plan) && <circle className="wl-evening-slip__at" cx={x(m.plan)} cy={at.plan} r="3.5" key={m.name} />)}
      {moments.map((m, i) => known(m.flown) && <Dot x={x(m.flown)} y={at.you} kind="in" newest={i === moments.length - 1} key={m.name} />)}
      <text className="wl-chart__word" x="0" y={at.plan + 5}>{rails.plan}</text>
      <text className="wl-chart__word wl-chart__word--strong" x="0" y={at.you + 5}>{rails.flown}</text>
      {timesOf(data, x, box).map((t) => <text className="wl-chart__word wl-evening-slip__over" data-moment={t.i} x={t.x} y={at.you + 24} textAnchor={t.anchor} key={t.i}>{t.name}<tspan className="wl-chart__word--strong">{t.time}</tspan></text>)}
      {most}
      {over.length === rough.words.length && over.map((w) => <text className="wl-chart__word wl-evening-slip__over" data-rough="" x={w.x} y={w.y} textAnchor={w.anchor} key={w.x}>{w.text}</text>)}
    </>
  );
}

const signsOf = (words: EveningSlipProps['signs'], { plan, moments, mark, stream }: Data): Signs => [
  ...([['wind', <WindSign />], ['told', <path className="wl-evening-slip__plan" d="M1 8H23" />], ['met', <path className="wl-evening-slip__rough" d="M1 8 5 3 9 13 13 3 17 13 20 5 23 8" />], ['atc', <path className="wl-evening-slip__atc" d="M1 8H23" />]] as const).flatMap(([id, drawn]) => (stream?.signs[id] ? [{ kind: { drawn }, text: stream.signs[id] }] : [])),
  { kind: { drawn: <path className="wl-evening-slip__flown" d="M1 8H23" /> }, text: words.flown },
  ...(plan.length > 0 || moments.some((m) => known(m.plan)) ? [{ kind: { drawn: <path className="wl-evening-slip__plan" d="M1 8H23" /> }, text: words.plan }] : []),
  ...(mark && mark.kind !== 'part' ? [{ kind: { drawn: mark.kind === 'stretch' && mark.plan !== mark.flown ? <path className="wl-evening-slip__mark" data-kind="stretch" d="M1 8H23" /> : <circle className="wl-evening-slip__mark" cx="12" cy="8" r="6" />, air: mark.kind === 'stretch' && mark.plan !== mark.flown ? 0 : 4 }, text: words.mark }] : []),
];

type Pressed = Pick<EveningSlipProps, 'parts' | 'partsLabel' | 'here' | 'value' | 'press' | 'onPick'> & { opens: boolean };
/** One part to press: a row of the list, or words at a place of the band. `cell`: the place of its cell, seen from these words. */
function PartPress({ id, all: { parts, here, value, press, onPick, opens }, look, last, at, cell }: { id: Part; all: Pressed; look?: 'cell' | 'under'; last?: boolean; at?: { left: number; width: number } | { right: number; minWidth: number }; cell?: { left: number; width: number } }) {
  const { name, figure, difference } = parts[id]!;
  return (
    <button type="button" className="wl-evening-slip__part" data-look={look} data-last={last || undefined} style={at} aria-pressed={here === id} aria-expanded={opens ? value === id : undefined} data-press={press} value={id} onClick={() => onPick(id)}>
      {cell && <span className="wl-evening-slip__reach" style={cell} />}
      <span className="wl-evening-slip__name">{name}</span>{figure && <> <span className="wl-evening-slip__figure">{figure}{difference && <> <span className="wl-evening-slip__name">{difference}</span></>}</span></>}
    </button>
  );
}
/** The parts right under their place in the drawing. One too short for its words has them under it, with a line from its cell. */
function Band({ data, box, all }: { data: Drawn; box: Box; all: Pressed }) {
  const { x } = placesIn(data, box), cells = cellsIn(data, x), texts = PARTS.map((id) => { const part = all.parts[id]; return part && [part.name, [part.figure, part.difference].filter(Boolean).join(' ')] as const; });
  const words = wordsOf(cells, data.moments.map((m) => m.flown), texts, x, box.left, box.right);
  return (
    <div className="wl-evening-slip__band" role="group" aria-label={all.partsLabel} style={{ height: words.some((w) => !w.inside) ? BAND : CELL }}>
      <svg className="wl-evening-slip__cells" aria-hidden="true"><Cells cells={cells} marked={data.marked} top={0} height={CELL} /><path className="wl-evening-slip__stem" d={words.map((w) => w.tie).join('')} /></svg>
      {words.map(({ part, left, width, inside, last }) => {
        // The stand at the end of the drawing has its words on the edge.
        const cell = inside ? undefined : cells.find((c) => c.part === part);
        return <PartPress id={PARTS[part]} all={all} look={inside ? 'cell' : 'under'} last={last} at={part === 4 && left + width > box.right - 1 ? { right: 0, minWidth: width } : { left, width }} cell={cell && { left: cell.left - left, width: cell.right - cell.left }} key={part} />;
      })}
    </div>
  );
}

/** One evening from Dispatch to on stand: the flight over its plan, the plan's times over yours with the slip between them, and its parts to press. */
export function EveningSlip({ label, parts, partsLabel, here, value, press, onPick, signs, empty, aircraft = null, high, moves, now, children, ...data }: EveningSlipProps) {
  const { mark, moments, stream } = data, said = value ?? here, all = { parts, partsLabel, here, value, press, onPick, opens: children !== undefined };
  const nothing = moments.every((m) => m.plan === null && m.flown === null), minute = moves ? moves.at[moves.now] : aircraft, named = [label, mark && mark.kind !== 'part' && mark.said, stream?.said].filter(Boolean).join(' ');
  const words = (list: boolean) => (
    <>
      {now && !nothing && (
        <div className="wl-evening-slip__now" data-list={list || undefined} data-v={now.wire}>
          <div className="wl-evening-slip__beside">
            <dl className="wl-evening-slip__values">
              {now.values.map((v) => <div key={v.id}><dt className="wl-evening-slip__name">{v.name}</dt><dd className="wl-evening-slip__value">{v.text}{v.under && <> <span className="wl-evening-slip__under">{v.under}</span></>}</dd></div>)}
            </dl>
            {now.children}
          </div>
          {!list && <WindRound wind={now.wind} />}
        </div>
      )}
      {list && <div className="wl-evening-slip__parts" role="group" aria-label={partsLabel}>{PARTS.map((id) => parts[id] && <PartPress id={id} all={all} key={id} />)}</div>}
      <p className="wl-evening-slip__say" role="status">{said && parts[said]?.say}</p>
      {children}
    </>
  );
  // Whether the parts have room at the drawing follows from its width.
  const under = (drawn: Drawn, box: Box) => <>{box.width >= LIST && <Band data={drawn} box={box} all={all} />}{isEarly(drawn) && <p className="wl-chart__said">{data.early}</p>}{words(box.width < LIST)}</>;
  return (
    <div>
      <Chart label={named} data={{ ...data, marked: here }} draw={draw} over={minute === null ? undefined : (all, box) => <Aircraft data={all} box={box} minute={minute} stands={high} />} table={table} edges={edges} under={under} tableFirst height={highOf} empty={nothing ? empty : undefined}
        pick={moves && { of: () => moves.at.map((at, i) => ({ id: `${at}`, name: i === moves.now ? moves.words : '', said: null })), value: `${minute}`, name: moves.name, nearest: nearestTo(moves.at), press: moves.press, onPick: (id) => moves.onPick(Number(id)), pressed: true, drag: true }} />
      {nothing ? words(true) : <ChartKey signs={signsOf(signs, data)} />}
    </div>
  );
}
