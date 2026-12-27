// The flights behind a number: the conditions of a set in words and as choices, its middles beside the others, and what is drawn of it. The core
// says which flights a set holds (Insights/FlightSet.cs); here a set is only read, written anew with another condition, and told.
import { dayText, numberText, plural } from '../../insights.ts';
import type { AnswerFigure, FlightSetView, GoalId, Insights, LogRow, MeasureId } from '../../state.ts';
import { MONTHS as MONTH_NAMES } from './year.ts';
import { flownRoute } from '../logbook.ts';
import { drawn as asGoal, goalName, NOT_WORKED_OUT } from './focus.ts';
import { TOGETHER } from './landings.ts';
import { lateBy, measures } from './measures.ts';

export const words = {
  choose: 'Choose flights', any: 'Any', none: 'No flight like this', all: 'Show all flights', title: 'These flights', one: 'The flight', show: 'Show', open: 'Open this flight',
  cant: "wayPoint can't show these flights", cantWhy: 'The address names flights that wayPoint does not know.', yours: 'Your flights', unread: "These flights can't be read now.", again: 'Try again', find: 'Airport',
};
/** What a list of choices says of itself. */
export const list = { close: 'Close', reading: '', none: 'Nothing matches.', most: 'More with another letter.', count: (n: number) => plural(n, 'choice') };

/** The book may have changed between the page that was left and this one: both numbers are said. */
export const pressedSay = (pressed: number, now: number) => (pressed === now ? null : `You pressed ${numberText(pressed)}. Your flights have been read again since then, and now it is ${numberText(now)}.`);

// ---- The conditions

/** In the order the core writes them in. */
const KEYS = ['type', 'since', 'before', 'last', 'reg', 'from', 'to', 'route', 'rwy', 'year', 'month', 'day', 'wd', 'hour', 'eve', 'len', 'wind', 'down', 'app', 'word', 'missed'] as const;
export type SetKey = typeof KEYS[number];
export type Conditions = Partial<Record<SetKey, string>>;

/** Null: it is none. Whether each value is known is the core's to say. */
export function conditionsOf(set: string): Conditions | null {
  const all: Conditions = {};
  for (const part of set.split(';')) {
    const [name, value, more] = part.split('='), key = KEYS.find((k) => k === name);
    if (!key || !value || more !== undefined || key in all) return null;
    try { all[key] = decodeURIComponent(value); } catch { return null; }
  }
  return all;
}
/** Empty without a condition. */
export const setOf = (conditions: Conditions): string => KEYS.flatMap((key) => (conditions[key] === undefined ? [] : [`${key}=${encodeURIComponent(conditions[key]!)}`])).join(';');
/** With another value for one condition, or without it. A runway is one of its airport, and goes with it. */
export const withOne = (conditions: Conditions, key: SetKey, value: string | null): Conditions => {
  const rest = { ...conditions };
  delete rest[key];
  if (key === 'to') delete rest.rwy;
  return value === null ? rest : { ...rest, [key]: value };
};

const lower = (text: string) => text.charAt(0).toLowerCase() + text.slice(1);
const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
const clock = (hour: number) => `${String(hour % 24).padStart(2, '0')}:00`;
/** The day of a moment, by this device's own clock as the pilot reads it. */
const dayAt = (moment: string, today: string) => { const at = new Date(Number(moment)); return dayText([at.getFullYear(), at.getMonth() + 1, at.getDate()].map((n) => String(n).padStart(2, '0')).join('-'), today); };

/** What can be chosen of the four conditions that have fixed values: in its list, and in a sentence. */
const fixed: Record<'app' | 'down' | 'word' | 'wind', Record<string, readonly [text: string, said: string]>> = {
  app: { stable: ['Stable at 1,000 ft', 'stable at 1,000 ft'], un: ['Not stable at 1,000 ft', 'not stable at 1,000 ft'], un5: ['Not stable at 500 ft', 'not stable at 500 ft'], ga: ['Gone around', 'gone around'] },
  down: {
    on: ['At most 2 min off', 'started down at most 2 min off the plan'], late: ['More than 2 min late', 'started down more than 2 min late'], early: ['More than 2 min early', 'started down more than 2 min early'],
    off: ['More than 2 min off', 'started down more than 2 min off the plan'], notlate: ['Not late', 'not started down late'],
  },
  word: { soft: ['Soft', 'a soft landing'], good: ['Good', 'a good landing'], firm: ['Firm', 'a firm landing'], hard: ['Hard', 'a hard landing'] },
  wind: { 0: ['Under 5 kt', 'under 5 kt across'], 1: ['5 to 9 kt', '5 to 9 kt across'], 2: ['10 kt and more', '10 kt across and more'] },
};
const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
const typeName = ({ types }: Insights, key: string) => types.find((t) => t.key === key)?.name ?? key;

/** One condition in a sentence. A value nobody knows stands as it is: the core has refused it then. */
function saidOf(key: SetKey, value: string, view: Insights): string {
  switch (key) {
    case 'type': return typeName(view, value);
    case 'since': return `since ${dayAt(value, view.today)}`;
    case 'before': return `before ${dayAt(value, view.today)}`;
    case 'last': return `the last ${value}`;
    case 'reg': return value;
    case 'from': return `from ${value}`;
    case 'to': return `to ${value}`;
    case 'route': return `${value.replace('-', ' and ')}, both ways`;
    case 'rwy': return `runway ${value}`;
    case 'year': return value;
    case 'month': return `${MONTH_NAMES[Number(value.slice(5)) - 1]} ${value.slice(0, 4)}`;
    case 'day': return dayText(value, view.today);
    case 'wd': return `started on a ${DAYS[Number(value)]}`;
    case 'hour': return `started from ${clock(Number(value))} to ${clock(Number(value) + 1)}`;
    case 'eve': return value === '1' ? 'started from 18:00 on' : 'started before 18:00';
    case 'len': return value === '1' ? '2 hours in the air and more' : 'under 2 hours in the air';
    case 'missed': return `goal missed: ${lower(goalName({ id: value as GoalId, from: null, to: null }))}`;
    default: return fixed[key][value]?.[1] ?? value;
  }
}
/** The same for a value the core gave: "to XEXA", "under 5 kt across". */
export const conditionSay = (key: string, value: string, view: Insights) => saidOf(key as SetKey, value, view);
const told = (conditions: Conditions, view: Insights) => KEYS.flatMap((key) => (conditions[key] === undefined ? [] : [{ key, said: saidOf(key, conditions[key]!, view) }]));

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
export const PICKERS_FROM = 5;
/** A list of more than these has a field to find one by. */
export const SEARCH_FROM = 12;

// ---- The page of a set

export interface SetFact { id: string; label: string; figure?: string; unit?: string; sign?: string; under?: string }
export interface SetHead {
  title: string;
  /** All conditions in one sentence. */
  lead: string;
  /** Those no choice stands for, each to be taken away by itself. */
  loose: { key: SetKey; text: string; name: string }[];
}
export const headOf = (count: number | null, conditions: Conditions, view: Insights): SetHead => {
  const all = told(conditions, view);
  return {
    title: count === null ? words.yours : count ? plural(count, 'flight') : words.none, lead: all.length ? `${capital(all.map((c) => c.said).join(', '))}.` : '',
    loose: all.filter(({ key }) => !(key in PICKED)).map(({ key, said }) => ({ key, text: capital(said), name: `Take away: ${said}` })),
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
      const own = these[of], other = beside?.[of], known = own.value !== null && own.count >= ENOUGH, there = other && other.value !== null && other.count >= ENOUGH ? say(other.value, other.count) : null;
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
    ...(cantTell ? [`${plural(cantTell, 'more flight')} can't be told and ${cantTell === 1 ? 'is' : 'are'} not in it.`] : []),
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
