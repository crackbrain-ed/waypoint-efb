import type { ReactNode } from 'react';
import { freeRoom, linePath, NARROW, runs, wordWidth, type Box, type Point } from '../lib/chart.ts';
import { Chart, ChartKey, Dot, sideOf, type Signs, type Table } from './Chart.tsx';
import { Cities, type HeightAt, type ProfileChartProps } from './ProfileChart.tsx';

/** The parts of an evening, each between two of its moments: Dispatch to off blocks, taxi out, air time, taxi in. */
export const SLIP_PARTS = ['before', 'out', 'air', 'in'] as const;
export type SlipPart = (typeof SLIP_PARTS)[number];
/** Dispatch, off blocks, take-off, landing or on stand, in minutes after Dispatch; before it they are below 0. Null: it can't be told. */
export interface SlipMoment {
  name: string;
  plan: number | null;
  flown: number | null;
  /** The two times in words, also where one can't be told. */
  planTime: string;
  time: string;
}
/** What one press says: "Taxi out", "14 min", "+2", and the sentence under the parts. */
export interface SlipWords { name: string; figure: string; difference?: string; say: string }
/** What stood out: a stretch of the way with its minutes over it, a point of the way, or a part of the evening. `said` is its sentence for who can't see it. */
export type SlipMark =
  | { kind: 'stretch'; plan: number; flown: number; height: number; text: string; said: string }
  | { kind: 'point'; at: number; height: number; said: string }
  | { kind: 'part'; part: SlipPart };
interface Data {
  moments: readonly [SlipMoment, SlipMoment, SlipMoment, SlipMoment, SlipMoment];
  /** The heights over the minutes after Dispatch; null is a gap. */
  flown: readonly HeightAt[];
  plan: readonly HeightAt[];
  mark?: SlipMark;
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
  /** What each press says. `stand` is the sum; null: a part can't be told, so there is none. */
  parts: Record<SlipPart, SlipWords> & { stand: SlipWords | null };
  /** The name of the presses together. */
  partsLabel: string;
  /** The part farthest from the plan: it is filled where nothing else stood out. Null: no part can be told. */
  farthest: SlipPart | null;
  /** What was pressed; null: nothing yet. */
  value: SlipPart | 'stand' | null;
  press: string;
  onPick: (part: SlipPart | 'stand') => void;
  signs: { flown: string; plan: string; mark: string };
  /** Shown where nothing of the evening is known. */
  empty: string;
}
type Drawn = Data & { filled: SlipPart | 'stand' | null };

/** Where all stands from top to bottom: the highest flight, the ground, the two rails, and all of it. */
const WIDE = { top: 66, ground: 216, plan: 246, you: 282, all: 314 }, SMALL = { top: 52, ground: 156, plan: 186, you: 222, all: 254 };
/** Heights up to this one are drawn to one scale, so a low flight looks low. */
const CEILING = 38000;
/** A city drawing is so wide at most, and as wide as this share of the way at most. */
const CITY = 253, SHARE = 0.48;

const known = (n: number | null): n is number => n !== null;
const edges = ({ rails }: Drawn) => ({ left: sideOf([rails.plan, rails.flown]), right: 6, top: 0, bottom: 0 });
const table = ({ head, moments }: Drawn): Table => ({ head, rows: moments.map((m) => ({ id: m.name, cells: [m.name, m.planTime, m.time] })) });

/** Where a minute and a height stand. Everything in the drawing asks here. */
function placesIn({ moments, flown, plan, mark }: Drawn, box: Box) {
  const at = box.width < NARROW ? SMALL : WIDE;
  const minutes = [0, ...moments.flatMap((m) => [m.plan, m.flown]).filter(known), ...[...flown, ...plan].map((p) => p.at), ...(mark?.kind === 'stretch' ? [mark.plan, mark.flown] : [])];
  const [from, to] = minutes.reduce(([least, most], m) => [Math.min(least, m), Math.max(most, m)], [0, 1]), high = [...flown, ...plan].reduce((most, p) => Math.max(most, p.height ?? 0), CEILING);
  return { at, x: (minute: number) => box.left + ((minute - from) / (to - from)) * (box.right - box.left), y: (height: number) => at.ground - (Math.max(0, height) / high) * (at.ground - at.top) };
}

/** Off blocks was planned before Dispatch was pressed. */
const isEarly = ({ moments: [dispatch, off] }: Data) => known(dispatch.plan) && known(off.plan) && off.plan < dispatch.plan;
const under = (data: Drawn) => isEarly(data) && <p className="wl-chart__said">{data.early}</p>;

/** The times under your rail. Where two would touch take-off goes first, then off blocks. The landing has its time in the table alone. */
function timesOf({ moments }: Drawn, x: (minute: number) => number, box: Box) {
  const anchors = ['start', 'middle', 'start', null, 'end'] as const;
  const all = moments.flatMap((m, i) => (known(m.flown) && anchors[i] ? [{ i, x: x(m.flown), anchor: anchors[i], name: box.width < NARROW ? '' : `${m.name} `, time: m.time }] : []));
  const touch = (some: typeof all) => { const free = freeRoom(box.width); return !some.every((t) => free({ x: t.x, y: 0, anchor: t.anchor, strong: true }, t.name + t.time)); };
  return [2, 1].reduce((left, out) => (touch(left) ? left.filter((t) => t.i !== out) : left), all);
}

/** The mark on the line of the flight: a stretch with its two ends, or a circle around a point. */
function markOf(mark: SlipMark | undefined, x: (minute: number) => number, y: (height: number) => number, box: Box): ReactNode {
  if (!mark || mark.kind === 'part') return null;
  const high = y(mark.height);
  if (mark.kind === 'point' || mark.plan === mark.flown) return <circle className="wl-evening-slip__mark" cx={x(mark.kind === 'point' ? mark.at : mark.flown)} cy={high} r="8" />;
  const [a, b] = [x(mark.plan), x(mark.flown)], half = wordWidth(mark.text, true) / 2;
  return (
    <>
      <path className="wl-evening-slip__mark" data-kind="stretch" d={`M${a} ${high}H${b}`} />
      <path className="wl-evening-slip__mark" d={`M${a} ${high - 9}v18M${b} ${high - 9}v18`} />
      <text className="wl-chart__word wl-chart__word--strong" x={Math.max(half, Math.min(box.width - half, (a + b) / 2))} y={high - 14} textAnchor="middle">{mark.text}</text>
    </>
  );
}

function draw(data: Drawn, box: Box) {
  const { flown, plan, rails, cities, mark, filled } = data, { at, x, y } = placesIn(data, box);
  // Off blocks may be planned before Dispatch was pressed: the plan begins there then, and Dispatch has no place on it.
  const moments = isEarly(data) ? data.moments.map((m, i) => (i ? m : { ...m, plan: null })) : data.moments;
  const way = (points: readonly HeightAt[]) => runs(points.map((p): Point | null => (p.height === null ? null : { x: x(p.at), y: y(p.height) }))).map((run) => linePath(run, 1)).filter(Boolean).join('');
  // A rail is broken where one of its moments can't be told.
  const rail = (minutes: (number | null)[], high: number) => runs(minutes).filter((run) => run.length > 1).map((run) => `M${x(run[0])} ${high}H${x(run.at(-1)!)}`).join('');
  const part = filled && filled !== 'stand' ? data.moments.slice(SLIP_PARTS.indexOf(filled), SLIP_PARTS.indexOf(filled) + 2) : [], [a, b] = part;
  return (
    <>
      <Cities cities={cities} left={box.left} right={box.width} floor={at.ground} width={Math.min(CITY, (box.right - box.left) * SHARE)} />
      {part.length > 0 && known(a.plan) && known(b.plan) && known(a.flown) && known(b.flown) && <path className="wl-evening-slip__chosen" data-part={filled} d={`M${x(Math.min(a.plan, b.plan))} ${at.plan}H${x(b.plan)}L${x(b.flown)} ${at.you}H${x(a.flown)}Z`} />}
      <path className="wl-evening-slip__thin" d={`M${box.left} ${at.ground}H${box.width}`} />
      <path className="wl-evening-slip__plan" d={way(plan)} />
      <path className="wl-evening-slip__flown" d={way(flown)} />
      <path className="wl-evening-slip__plan" data-rail="" d={rail(moments.map((m) => m.plan), at.plan)} />
      <path className="wl-evening-slip__flown" data-rail="" d={rail(moments.map((m) => m.flown), at.you)} />
      {markOf(mark, x, y, box)}
      {moments.map((m, i) => i > 0 && known(m.plan) && known(m.flown) && <path className="wl-evening-slip__thin" data-slip="" d={`M${x(m.plan)} ${at.plan}L${x(m.flown)} ${at.you}`} key={m.name} />)}
      {moments.map((m) => known(m.plan) && <circle className="wl-evening-slip__at" cx={x(m.plan)} cy={at.plan} r="3.5" key={m.name} />)}
      {moments.map((m, i) => known(m.flown) && <Dot x={x(m.flown)} y={at.you} kind="in" newest={i === moments.length - 1} key={m.name} />)}
      <text className="wl-chart__word" x="0" y={at.plan + 5}>{rails.plan}</text>
      <text className="wl-chart__word wl-chart__word--strong" x="0" y={at.you + 5}>{rails.flown}</text>
      {timesOf(data, x, box).map((t) => <text className="wl-chart__word" data-moment={t.i} x={t.x} y={at.you + 24} textAnchor={t.anchor} key={t.i}>{t.name}<tspan className="wl-chart__word--strong">{t.time}</tspan></text>)}
    </>
  );
}

const signsOf = (words: EveningSlipProps['signs'], { plan, moments, mark }: Data): Signs => [
  { kind: { drawn: <path className="wl-evening-slip__flown" d="M1 8H23" /> }, text: words.flown },
  ...(plan.length > 0 || moments.some((m) => known(m.plan)) ? [{ kind: { drawn: <path className="wl-evening-slip__plan" d="M1 8H23" /> }, text: words.plan }] : []),
  ...(mark && mark.kind !== 'part' ? [{ kind: { drawn: mark.kind === 'stretch' && mark.plan !== mark.flown ? <path className="wl-evening-slip__mark" data-kind="stretch" d="M1 8H23" /> : <circle className="wl-evening-slip__mark" cx="12" cy="8" r="6" />, air: mark.kind === 'stretch' && mark.plan !== mark.flown ? 0 : 4 }, text: words.mark }] : []),
];

/** One evening from Dispatch to on stand: the flight over its plan, the plan's times over yours with the slip between them, and its parts to press. */
export function EveningSlip({ label, parts, partsLabel, farthest, value, press, onPick, signs, empty, ...data }: EveningSlipProps) {
  const { mark, moments } = data, stood = mark?.kind === 'part' ? mark.part : farthest;
  // With a mark on the way no part is filled before a press; the sentence is there all the same.
  const filled = value ?? (mark && mark.kind !== 'part' ? null : stood), said = value ?? stood;
  const nothing = moments.every((m) => m.plan === null && m.flown === null);
  return (
    <div>
      <Chart label={mark && mark.kind !== 'part' ? `${label} ${mark.said}` : label} data={{ ...data, filled }} draw={draw} table={table} edges={edges} under={under} height={(width) => (width < NARROW ? SMALL : WIDE).all} empty={nothing ? empty : undefined} />
      <div className="wl-evening-slip__parts" role="group" aria-label={partsLabel}>
        {([...SLIP_PARTS, 'stand'] as const).map((id) => parts[id] && (
          <button type="button" className="wl-evening-slip__part" aria-pressed={filled === id} data-press={press} value={id} onClick={() => onPick(id)} key={id}>
            <span className="wl-evening-slip__name">{parts[id].name}</span>{' '}
            <span className="wl-evening-slip__figure">{parts[id].figure}{parts[id].difference && <> <span className="wl-evening-slip__name">{parts[id].difference}</span></>}</span>
          </button>
        ))}
      </div>
      <p className="wl-evening-slip__say" role="status">{said && parts[said]?.say}</p>
      {!nothing && <ChartKey signs={signsOf(signs, data)} />}
    </div>
  );
}
