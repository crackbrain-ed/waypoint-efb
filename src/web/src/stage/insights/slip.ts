// The last evening from Dispatch to on stand, for its drawing: the plan's times over the flown ones, the heights over both, the four parts
// and their sum. The minutes against the plan are the core's (Insights/EveningAccount.cs); here they become places and sentences.
import { PIECE_WORDS } from '../../insights.ts';
import { REASON_WORDS } from '../../score.ts';
import type { Account, AccountPart, Debrief, Measure, MeasureId, Reason } from '../../state.ts';
import { formatTime } from '../../wire/format.ts';
import { lower } from './conditions.ts';
import { flownOver, planOver, type Field, type Height } from './heights.ts';
import { countSay, lateBy, measures, signed } from './measures.ts';

export type PartId = 'before' | 'out' | 'air' | 'in';
/** A part, or the stand after them. */
export type Part = PartId | 'stand';
/** Where the aircraft is sent: to a minute after Dispatch, or into a part. */
export type Stop = number | Part;
export interface Moment { name: string; plan: number | null; flown: number | null; planTime: string; time: string }
/** Where what stood out is on the drawing. */
export type Mark =
  | { kind: 'stretch'; plan: number; flown: number; height: number; text: string; said: string }
  | { kind: 'point'; at: number; height: number; said: string }
  | { kind: 'part'; part: PartId };
interface PartWords { name: string; figure?: string; difference?: string; say: string }
export interface Slip {
  label: string;
  /** Minutes after Dispatch; without its time, after the first moment that is known. */
  moments: [Moment, Moment, Moment, Moment, Moment];
  /** The time that is minute 0, in milliseconds. */
  base: number;
  /** The last minute that was recorded. */
  end: number | null;
  /** Over the fields, of which `fields` holds each that is known: that of the take-off first, that of the landing last. */
  flown: Height[]; plan: Height[]; fields: Field[]; mark?: Mark;
  parts: Record<PartId, PartWords> & { stand: PartWords | null };
  /** What the mark is, where a value was pressed. */
  signs?: { flown: string; plan: string; mark: string };
  /** The part farthest from the plan. */
  farthest: PartId | null;
  /** The stretches without a recording, and that no altitude was recorded. */
  notes: string[];
}

export const slipWords = {
  rails: { plan: 'Plan', flown: 'You' }, head: ['Moment', 'Plan', 'You'] as [string, string, string], signs: { flown: 'you', plan: 'plan', mark: 'what was different' },
  partsLabel: 'Parts of the evening', early: 'Off blocks was planned before you pressed Dispatch, so the plan begins there.', empty: 'The times of this flight were not recorded.',
  noHeight: 'The altitude of this flight was not recorded.',
};
export const NAMES: Record<PartId, string> = { before: 'Dispatch to off blocks', out: 'Taxi out', air: 'Air time', in: 'Taxi in' };
/** The five moments of an evening, in order. */
export const MOMENT_NAMES = ['Dispatch', 'Off blocks', 'Take-off', 'Landing', 'On stand'] as const;
const ORDER = ['before', 'out', 'air', 'in'] as const, PARTS = [...ORDER, 'stand'] as const, unknown = 'not known';
const two = (n: number) => `${n}`.padStart(2, '0');
/** "64 min", "1:41 h". Air time is always in hours. */
const long = (minutes: number, hours: boolean) => (hours || minutes >= 100 ? `${Math.floor(minutes / 60)}:${two(minutes % 60)} h` : `${minutes} min`);

const MORE: Record<Exclude<NonNullable<AccountPart['reason']>, Reason>, string> = {
  noEnd: 'The end was not seen.', planReadLate: 'The plan was read after off blocks.', planOfAnotherDay: "The plan's off blocks is of another day.", endedElsewhere: "The flight didn't end where it was going.", noAirport: 'Where the flight was going is not known.',
};
export const whyNot = (reason: NonNullable<AccountPart['reason']>): string => (reason in MORE ? MORE[reason as keyof typeof MORE] : REASON_WORDS[reason as Reason]);

/** The four parts by the names of the drawing. */
export const partsOf = ({ parts }: Account) => Object.fromEntries(ORDER.map((id, i) => [id, parts[i]])) as Record<PartId, AccountPart>;
/** The part farthest from the plan, the first of two as far. Null: none can be told. */
export function farthestOf(account: Account): PartId | null {
  const parts = partsOf(account);
  return ORDER.filter((id) => parts[id].shown !== null).reduce<PartId | null>((far, id) => (far && Math.abs(parts[far].shown!) >= Math.abs(parts[id].shown!) ? far : id), null);
}
const since = (why: string | null | undefined, said?: string | null) => (why && !said?.includes(why) ? ` ${why}` : '');
/** On stand without the minutes against the plan, and the first reason there is. */
function standUnknown({ parts }: Account, said?: string | null): string {
  const reason = parts.find((p) => p.reason)?.reason;
  return `wayPoint doesn't know how late you were on stand.${since(reason && whyNot(reason), said)}`;
}
/** "Off blocks was 15 min late.", "Taxi out took 2 min more than planned." `said`: a line on the same page, whose reason is not said again. */
export function againstPlan(account: Account, id: PartId, said?: string | null): string {
  const { shown, reason } = partsOf(account)[id], why = reason && whyNot(reason);
  if (shown === null) return `wayPoint doesn't know how ${id === 'before' ? 'off blocks' : lower(NAMES[id])} compares with the plan.${since(why, said)}`;
  if (id === 'before') return `Off blocks was ${lateBy(shown, 'on time')}.`;
  return shown ? `${NAMES[id]} ${id === 'air' ? 'was' : 'took'} ${Math.abs(shown)} min ${shown > 0 ? 'more' : 'less'} than planned.` : `${NAMES[id]} was as planned.`;
}

/** The steps before off blocks that have a name; what is not told apart has none. */
export const STEPS: Record<string, string> = { waypoint: "wayPoint's own steps", tool: PIECE_WORDS.tool, services: PIECE_WORDS.services, pilot: PIECE_WORDS.pilot };
function largestSay({ evening, steps, largest }: Account): string | null {
  const step = steps.find((s) => s.id === largest);
  if (!step?.shown || evening === null) return null;
  return step.id in STEPS ? `${STEPS[step.id]} took ${step.shown} of the ${evening} min.` : `${step.shown} of the ${evening} min are not told apart.`;
}
const INSIDE: Record<string, string> = { wind: 'wind', rest: 'the rest', paused: 'paused' };
const airSay = ({ inside }: AccountPart) => (inside.length ? `${inside.map((p) => `${INSIDE[p.id]} ${signed(p.shown ?? 0)}`).join(', ').replace(/^wind/, 'Wind')}.` : null);

const GATE = 1000;
/** What stood out, where it is on the way. Undefined where its place was not recorded: nothing is marked then. */
function markOf(id: MeasureId | null, value: number | null, said: string, d: Debrief, minute: (at: string) => number, known: { at: number; height: number }[]): Mark | undefined {
  const { landedAt } = d.figures;
  if (id === null || value === null) return undefined;
  if (id === 'airTime') return { kind: 'part', part: 'air' };
  if (id === 'pushback') return { kind: 'part', part: 'before' };
  if (id === 'descent') {
    const from = d.metrics['flight.topOfDescent']?.value ?? null, planned = d.metrics['flight.topOfDescentPlan']?.value ?? null;
    if (d.topOfDescentAt === null || from === null || planned === null) return undefined;
    const flown = minute(d.topOfDescentAt), height = known.filter((p) => p.at <= flown).at(-1)?.height;
    if (height === undefined || flown > known.at(-1)!.at) return undefined;
    // On the plan there is no stretch, only its point.
    return value === 0 ? { kind: 'point', at: flown, height, said } : { kind: 'stretch', plan: flown - (from - planned), flown, height, text: measures.descent.figure(value, true), said };
  }
  if (!landedAt || !known.length) return undefined;
  if (id !== 'speed') return { kind: 'point', at: minute(landedAt), height: 0, said };
  // The last time it came down through 1,000 ft, between the two readings around it.
  const under = known.reduce((last, p, i) => (i > 0 && p.height <= GATE && known[i - 1].height > GATE ? i : last), 0);
  if (!under) return undefined;
  const [a, b] = [known[under - 1], known[under]];
  return { kind: 'point', at: a.at + ((a.height - GATE) / (a.height - b.height)) * (b.at - a.at), height: GATE, said };
}

/** Where the aircraft stands first: at what is marked on the way, at the landing where that leads, else in a part. Null: that is not known, or with `only` nothing is marked. */
export function standsFirst({ moments, mark, farthest }: Slip, landing: boolean, only = false): Stop | null {
  if (mark && mark.kind !== 'part') return mark.kind === 'stretch' ? mark.flown : mark.at;
  if (!mark && landing) return moments[3].flown;
  if (!mark && only) return null;
  const part = mark?.part ?? farthest ?? 'stand';
  return spanOf(moments, part) ? part : null;
}

/** From where to where a part goes. Null: its beginning or its end is not known. The stand is one moment. */
export function spanOf(moments: Slip['moments'], part: Part): { from: number; end: number } | null {
  const i = PARTS.indexOf(part), from = moments[i].flown, end = moments[Math.min(i + 1, 4)].flown;
  return from === null || end === null ? null : { from, end };
}
/** One moment of the flight, in minutes after Dispatch. `part`: the last one that has begun, null where no beginning is known. `ground`: null where it is not known. */
export interface Place { at: number; part: Part | null; ground: boolean | null }
/** What is so of the aircraft at a minute; every reader asks here. `read`: whether the sim said it was on the ground. Without that the times of the evening say it. */
export function placeAt(moments: Slip['moments'], at: number, read: boolean | null = null): Place {
  const begun = (i: number) => moments[i].flown !== null && at >= moments[i].flown!, part = PARTS.reduce<Part | null>((last, id, i) => (begun(i) ? id : last), null);
  const before = [1, 2].some((i) => moments[i].flown !== null && !begun(i)), down = part === 'in' || part === 'stand' || before;
  return { at, part, ground: read ?? (down || (part === 'air' && moments[3].flown !== null ? false : null)) };
}

/** `led`: the measure that leads the page, its value and its words, and the line under them. A part does not say that line again. */
export function slipOf(d: Debrief, account: Account, pushback: Measure | undefined, led: { id: MeasureId | null; value: number | null; said: string; under?: string | null }): Slip {
  const { offBlocksAt, takeOffAt, landedAt, onBlocksAt } = d.figures, at = [d.start?.at ?? null, offBlocksAt, takeOffAt, landedAt, onBlocksAt];
  const base = Date.parse(at.find((t) => t !== null) ?? d.startedAt), minute = (t: string) => (Date.parse(t) - base) / 60_000;
  const all = partsOf(account), away = all.air.reason === 'endedElsewhere' || all.air.reason === 'noAirport' || all.air.reason === 'notAsPlanned';
  // A plan that is not the one the flight left with has no place beside it, and one to another airport none after take-off.
  const other = ['planReadLate', 'planOfAnotherDay', 'planUnread'].includes(all.before.reason ?? ''), times = other ? null : d.plan?.times ?? null;
  const planned = times ? [at[0], times.offBlocks, times.takeOff, ...(away ? [null, null] : [times.landing, times.onBlocks])] : at.map(() => null);
  const moments = MOMENT_NAMES.map((name, i): Moment => ({
    name, plan: planned[i] ? minute(planned[i]!) : null, flown: at[i] ? minute(at[i]!) : null, planTime: !planned[i] ? unknown : i ? formatTime(planned[i]!) : 'as yours', time: at[i] ? formatTime(at[i]!) : unknown,
  })) as Slip['moments'];

  const [up, down] = [moments[2].flown, moments[3].flown], { points } = d.profile, { flown, fields, gaps, recorded } = flownOver(d, up, down, minute);
  const known = flown.flatMap((p) => (p.height === null ? [] : [{ at: p.at, height: p.height }])), field = (at: number | null) => fields.find((f) => f.at === at)?.feet ?? null;
  const plan = times?.takeOff ? planOver(d, minute(times.takeOff), field(up), away ? null : field(down)) : [];

  const difference = (id: PartId) => (all[id].shown === null ? undefined : all[id].shown === 0 ? 'as planned' : signed(all[id].shown!));
  const words = (id: PartId, took: number | null, ...more: (string | null | undefined | false)[]): PartWords => ({
    name: NAMES[id], figure: took === null ? unknown : long(took, id === 'air'), ...(took !== null && difference(id) && { difference: difference(id) }), say: [againstPlan(account, id, led.under), ...more].filter((s) => s && s !== led.under).join(' '),
  });
  const { atStand } = account;
  return {
    label: `The evening from Dispatch to on stand, yours under the plan.${atStand === null ? '' : ` ${lateBy(atStand, 'On time').replace(/^./, (c) => c.toUpperCase())} on stand.`}`,
    base, end: moments[4].flown ?? (points.length ? minute(points.at(-1)!.at) : null), moments, flown, plan, fields, mark: markOf(led.id, led.value, led.said, d, minute, known), farthest: farthestOf(account),
    parts: {
      before: words('before', account.evening, largestSay(account), led.id !== 'pushback' && pushback && countSay(pushback, 1, ' evenings')),
      out: words('out', all.out.took), air: words('air', all.air.took, airSay(all.air)), in: words('in', all.in.took),
      stand: moments[4].flown === null ? null : atStand === null ? { name: MOMENT_NAMES[4], say: standUnknown(account, led.under) } : { name: 'On stand', figure: lateBy(atStand, 'on time'), say: `${ORDER.map((id, i) => `${i ? NAMES[id].toLowerCase() : NAMES[id]} ${signed(all[id].shown!)}`).join(', ')}: ${lateBy(atStand, 'on time')} on stand.` },
    },
    notes: [...(recorded ? [] : [slipWords.noHeight]), ...gaps.map((g) => `Not recorded ${formatTime(g.from)} to ${formatTime(g.to)}.`)],
  };
}
