// The flights behind a number: the conditions of a set in words and as choices, its middles beside the others, and what is drawn of it. The core
// says which flights a set holds (Insights/FlightSet.cs); here a set is only read, written anew with another condition, and told.
import { dayText, numberText, plural } from '../../insights.ts';
import { TRY_AGAIN } from '../../phrases.ts';
import type { AnswerFigure, FlightSetView, Insights, LogRow, MeasureId } from '../../state.ts';
import { capital, fixed, lower, told, typeName, type Conditions, type SetKey } from './conditions.ts';
import { flownRoute } from '../logbook.ts';
import { drawn as asGoal, NOT_WORKED_OUT } from './focus.ts';
import { TOGETHER } from './landings.ts';
import { lateBy, measures } from './measures.ts';

export { conditionsOf, setOf, withOne } from './conditions.ts';
export type { Conditions, SetKey } from './conditions.ts';

export const words = {
  choose: 'Choose flights', any: 'Any', none: 'No flight like this', all: 'Show all flights', title: 'These flights', one: 'The flight', show: 'Show', open: 'Open this flight',
  cant: "wayPoint can't show these flights", cantWhy: 'The address names flights that wayPoint does not know.', yours: 'Your flights', unread: "These flights were not read.", again: TRY_AGAIN, find: 'Airport',
};
/** What a list of choices says of itself. */
export const list = { close: 'Close', reading: '', none: 'Nothing matches.', most: 'More with another letter.', count: (n: number) => plural(n, 'choice') };

/** The book may have changed between the page that was left and this one: both numbers are said. */
export const pressedSay = (pressed: number, now: number) => (pressed === now ? null : `You pressed ${numberText(pressed)}. Your flights have been read again since then, and now it is ${numberText(now)}.`);

// ---- The six choices

const PICKED = { type: 'Type', to: 'Landing place', app: 'Approach', down: 'Start of descent', word: 'Touchdown', wind: 'Wind across' } as const;
type Picked = keyof typeof PICKED;
interface Option { id: string; text: string }
export interface Picker { key: Picked; label: string; chosen: Option | null; options: Option[] }
/** The id of a choice that is none. A value has a sign before it, so that no type can have this name. */
const NONE = 'any', idOf = (value: string) => `=${value}`;
export const valueOf = (id: string): string | null => (id === NONE ? null : id.slice(1));

export function pickersOf(conditions: Conditions, view: Insights): Picker[] {
  const values: Record<Picked, Option[]> = {
    type: view.types.filter((t) => t.key).map((t) => ({ id: idOf(t.key), text: t.name ?? t.key })),
    to: view.airports.airports.filter((a) => a.visits > 0).map((a) => ({ id: idOf(a.code), text: a.code })),
    ...Object.fromEntries(Object.entries(fixed).map(([key, of]) => [key, Object.entries(of).map(([value, [text]]) => ({ id: idOf(value), text }))])) as Record<keyof typeof fixed, Option[]>,
  };
  return (Object.keys(PICKED) as Picked[]).map((key) => {
    const value = conditions[key], chosen = value === undefined ? null : values[key].find((o) => o.id === idOf(value)) ?? { id: idOf(value), text: value };
    return { key, label: PICKED[key], chosen, options: [{ id: NONE, text: words.any }, ...values[key]] };
  });
}
/** Under so many flights there is nothing to choose from. */
const PICKERS_FROM = 5;
export const hasPickers = ({ logbook }: Insights) => logbook.length >= PICKERS_FROM;
/** A list of more than these has a field to find one by. */
export const SEARCH_FROM = 12;

// ---- The page of a set

export interface SetFact { id: string; label: string; figure?: string; unit?: string; sign?: string; under?: string }
export interface SetHead {
  title: string;
  /** All conditions in one sentence. */
  lead: string;
  /** Those no choice stands for, each to be taken away by itself: all of them while there are no choices. */
  loose: { key: SetKey; text: string; name: string }[];
}
export const headOf = (count: number | null, conditions: Conditions, view: Insights): SetHead => {
  const all = told(conditions, view);
  return {
    title: count === null ? words.yours : count ? plural(count, 'flight') : words.none, lead: all.length ? `${capital(all.map((c) => c.said).join(', '))}.` : '',
    loose: all.filter(({ key }) => !hasPickers(view) || !(key in PICKED)).map(({ key, said }) => ({ key, text: capital(said), name: `Take away: ${said}` })),
  };
};

/** So many flights make a middle (Insights/InsightsRules.cs, GroupFlights). */
const ENOUGH = 8;
const FEW = 'too few to say';
/** Why a middle is not there. */
const without = ({ count, toGo }: AnswerFigure) => (toGo ? NOT_WORKED_OUT : count ? FEW : 'Not recorded');
const figures: { id: string; label: string; of: 'g' | 'stable' | 'descent'; say: (value: number, count: number) => { figure: string; unit?: string } }[] = [
  { id: 'touchdown', label: 'Touchdown', of: 'g', say: (v) => ({ figure: v.toFixed(2), unit: 'G' }) },
  { id: 'stable', label: 'Stable at 1,000 ft', of: 'stable', say: (v, count) => ({ figure: `${v} of ${count}` }) },
  { id: 'descent', label: 'Start of descent', of: 'descent', say: (v) => ({ figure: lateBy(Math.round(v), 'on the plan') }) },
];

/** Which flights the others are: those of the type that the other conditions leave out, or for the last ones alone the older ones. */
function othersSay(conditions: Conditions, type: string): string {
  const more = (Object.keys(conditions) as SetKey[]).some((key) => !['type', 'since', 'before', 'last'].includes(key));
  if (!more) return `The others are your older flights on the ${type}.`;
  return conditions.last ? `The others are the rest of your last ${conditions.last} flights on the ${type}${conditions.since || conditions.before ? ' of that time' : ''}.` : `The others are your other flights on the ${type}${conditions.since || conditions.before ? ' of that time' : ''}.`;
}

/** The middles, or the sentence in their place. Under 8 flights at one of the two sides nothing is set beside the other. */
export function middlesOf({ count, type, these, others }: FlightSetView, rows: readonly LogRow[], conditions: Conditions, view: Insights): { facts: SetFact[]; notes: string[] } | { says: string } | null {
  if (!count) return null;
  if (type === null && rows.some((r) => r.aircraft !== null)) return { says: 'Choose a type to see the middle values. Types are never mixed.' };
  if (count < ENOUGH) return { says: `${plural(count, 'flight')}: too few for a middle.` };
  if (type === null || !these) return { says: 'The type of these flights is not known, so there is no middle.' };
  const beside = others && others.count >= ENOUGH ? others : null;
  return {
    facts: figures.map(({ id, label, of, say }) => {
      const own = these[of], other = beside?.[of], known = own.value !== null, there = other && other.value !== null ? say(other.value, other.count) : null;
      const left = known && own.count < own.of && of !== 'stable' ? `over ${own.count} of ${own.of}` : null, compared = known && other ? `the others ${there ? [there.figure, there.unit].filter(Boolean).join(' ') : lower(without(other))}` : null;
      return { id, label, ...(known ? say(own.value!, own.count) : { sign: capital(without(own)) }), ...((left || compared) && { under: [left, compared].filter(Boolean).join(', ') }) };
    }),
    notes: beside ? [`Middle values. ${othersSay(conditions, typeName(view, type))} ${TOGETHER}`] : ['Middle values.'],
  };
}

/** What is not in the count, though it may belong to it. */
export function leftSay({ cantTell, toCome }: FlightSetView): string[] {
  const later = toCome.length;
  return [
    ...(cantTell ? [`wayPoint doesn't know if ${plural(cantTell, 'more flight')} ${cantTell === 1 ? 'belongs here, so it is' : 'belong here, so they are'} not in it.`] : []),
    ...(later ? [`${plural(later, 'more flight')} ${later === 1 ? 'is' : 'are'} still being worked out and not in it yet.`] : []),
  ];
}

// ---- The drawing

/** So many points at most: more lie over each other. */
const MOST = 120;
interface Scale { label: string; scale: { from: number; to: number }; side: { at: number; text: string }[] }
const around = (label: string, most: number, unit: string, zero: string): Scale => ({ label, scale: { from: -most, to: most }, side: [{ at: 0, text: zero }, { at: most, text: `+${most} ${unit}` }, { at: -most, text: `\u2212${most} ${unit}` }] });
const scales: Record<MeasureId, Scale> = {
  touchdown: asGoal.touchdown, descent: asGoal.descent, point: asGoal.threshold, centreline: asGoal.centreline, pushback: asGoal.pushback,
  speed: around('Speed at 1,000 ft over the touchdown speed', 20, 'kt', '0 kt'), airTime: around('Air time without wind against the plan', 10, 'min', 'plan'),
};
export const FIRST_MEASURE: MeasureId = 'touchdown';
export const measureOptions = (view: Insights): { id: string; text: string }[] => [FIRST_MEASURE, ...view.measures.filter((id) => id !== FIRST_MEASURE)].map((id) => ({ id, text: measures[id].name }));
export const measureOf = (view: Insights, id: string): MeasureId => view.measures.find((m) => m === id) ?? FIRST_MEASURE;

/** Each of the newest 120 as a point, the oldest first. A sentence where fewer than two have this value. */
export function pointsOf(rows: readonly LogRow[], id: MeasureId, view: Insights) {
  const at = view.measures.indexOf(id), newest = rows.slice(0, MOST), { label, scale, side } = scales[id], { name, figure } = measures[id];
  if (newest.filter((r) => (r.measures[at] ?? null) !== null).length < 2) return `Fewer than two of these flights have it: ${lower(name)}.`;
  const points = [...newest].reverse().map((row) => {
    const value = row.measures[at] ?? null, told = value === null ? 'not known' : figure(value, row.exact === true), day = `${dayText(row.date, view.today)}, ${flownRoute(row)}`;
    return { id: row.id, value, inBand: true, name: day, figure: told, said: `${day}: ${told}.`, ...(value !== null && { strong: told }) };
  });
  return {
    chart: { form: 'dots' as const, points, scale, side, lines: true, head: ['Flight', name] as [string, string], signs: { in: 'a flight', none: 'not known', newest: 'the newest' } },
    label: `${label}, ${newest.length < 2 ? 'the flight' : `${newest.length} flights`}`, note: rows.length > MOST ? `The newest ${MOST} of ${numberText(rows.length)}.` : null,
  };
}
