// The conditions of a set of flights: how an address holds them, and each in words. Which flights meet them is the core's to say (Insights/FlightSet.cs).
import { dayText } from '../../insights.ts';
import type { GoalId, Insights, SplitBy } from '../../state.ts';

export const MONTH_NAMES = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
export const goalNames: Record<GoalId, string> = {
  descent: "Start down on the plan's point", stable: 'Stable at 1,000 ft', touchdown: 'Touchdown', rate: 'Landing rate', threshold: 'Past the threshold', centreline: 'Off the centreline', pushback: 'Dispatch to off blocks',
};
const isGoal = (id: string) => Object.keys(goalNames).includes(id);

/** In the order the core writes them in. */
const KEYS = ['type', 'since', 'before', 'last', 'reg', 'from', 'to', 'route', 'rwy', 'year', 'month', 'day', 'wd', 'hour', 'eve', 'len', 'wind', 'down', 'app', 'word', 'missed'] as const;
export type SetKey = typeof KEYS[number];
export type Conditions = Partial<Record<SetKey, string>>;

const isDay = (text: string) => { const at = new Date(`${text}T00:00:00Z`); return /^\d{4}-\d\d-\d\d$/.test(text) && !Number.isNaN(at.getTime()) && at.toISOString().startsWith(text); };
/** The day of a moment, by this device's own clock as the pilot reads it. Null where that is no day of a year with four digits. */
const dayAt = (moment: string) => {
  const at = new Date(/^\d+$/.test(moment) ? Number(moment) : NaN), day = [at.getFullYear(), at.getMonth() + 1, at.getDate()].map((n) => String(n).padStart(2, '0')).join('-');
  return isDay(day) ? day : null;
};
const isMoment = (text: string) => dayAt(text) !== null;
const under = (most: number) => (text: string) => /^\d{1,2}$/.test(text) && Number(text) < most;
const isFixed = (key: keyof typeof fixed) => (text: string) => Object.keys(fixed[key]).includes(text);
/** What can be said in words. Whether there is such a flight, type or place is the core's to say. */
const sayable: Partial<Record<SetKey, (value: string) => boolean>> = {
  since: isMoment, before: isMoment, last: (v) => /^\d{1,4}$/.test(v), route: (v) => /^\w+-\w+$/.test(v), year: (v) => isDay(`${v}-01-01`), month: (v) => isDay(`${v}-01`), day: isDay,
  wd: under(7), hour: under(24), eve: under(2), len: under(2), wind: isFixed('wind'), down: isFixed('down'), app: isFixed('app'), word: isFixed('word'), missed: isGoal,
};

/** Null: it is none. */
export function conditionsOf(set: string): Conditions | null {
  const all: Conditions = {};
  for (const part of set.split(';')) {
    const [name, value, more] = part.split('='), key = KEYS.find((k) => k === name);
    if (!key || !value || more !== undefined || key in all) return null;
    try { all[key] = decodeURIComponent(value); } catch { return null; }
    if (sayable[key]?.(all[key]!) === false) return null;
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

export const lower = (text: string) => text.charAt(0).toLowerCase() + text.slice(1);
export const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
const clock = (hour: number) => `${String(hour % 24).padStart(2, '0')}:00`;

/** What can be chosen of the four conditions that have fixed values: in its list, and in a sentence. */
export const fixed: Record<'app' | 'down' | 'word' | 'wind', Record<string, readonly [text: string, said: string]>> = {
  app: { stable: ['Stable at 1,000 ft', 'stable at 1,000 ft'], un: ['Not stable at 1,000 ft', 'not stable at 1,000 ft'], un5: ['Not stable at 500 ft', 'not stable at 500 ft'], ga: ['Gone around', 'gone around'] },
  down: {
    on: ['At most 2 min off', 'started down at most 2 min off the plan'], late: ['More than 2 min late', 'started down more than 2 min late'], early: ['More than 2 min early', 'started down more than 2 min early'],
    off: ['More than 2 min off', 'started down more than 2 min off the plan'], notlate: ['Not late', 'not started down late'],
  },
  word: { soft: ['Soft', 'a soft landing'], good: ['Good', 'a good landing'], firm: ['Firm', 'a firm landing'], hard: ['Hard', 'a hard landing'] },
  wind: { 0: ['Under 5 kt', 'under 5 kt across'], 1: ['5 to 9 kt', '5 to 9 kt across'], 2: ['10 kt and more', '10 kt across and more'] },
};
const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
export const typeName = ({ types }: Pick<Insights, 'types'>, key: string) => types.find((t) => t.key === key)?.name ?? key;

/** One condition in a sentence. */
function saidOf(key: SetKey, value: string, view: Pick<Insights, 'types' | 'today'>): string {
  switch (key) {
    case 'type': return typeName(view, value);
    case 'since': return `since ${dayText(dayAt(value)!, view.today)}`;
    case 'before': return `before ${dayText(dayAt(value)!, view.today)}`;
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
    case 'missed': return `goal missed: ${lower(goalNames[value as GoalId])}`;
    default: return fixed[key][value][1];
  }
}
/** The same for one that the core gave: "to XEXA", "under 5 kt across". */
export const conditionSay = (key: SplitBy, value: string, view: Insights) => (sayable[key]?.(value) === false ? value : saidOf(key, value, view));
export const told = (conditions: Conditions, view: Insights) => KEYS.flatMap((key) => (conditions[key] === undefined ? [] : [{ key, said: saidOf(key, conditions[key]!, view) }]));

/** A set in the name of its number. A moment is no day here: the page says which one it is, and a day would go by the clock of this device. */
export const setSaid = (set: string): string => {
  const conditions = conditionsOf(set) ?? {};
  return KEYS.flatMap((key) => { const value = conditions[key]; return value === undefined ? [] : [key === 'since' ? 'the later ones' : key === 'before' ? 'the earlier ones' : saidOf(key, value, { types: [], today: '' })]; }).join(', ');
};
