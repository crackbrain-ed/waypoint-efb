// The seven values of a flight beside what is usual for the pilot, in words. The core says which are usual and which one stood out
// (Insights/Usual.cs); here each has its name, its figure, the words beside it when it leads, and the count under it.
import type { LandingWord, LogRow, Measure, MeasureId, UsualOfFlight } from '../../state.ts';
import { REASON_WORDS } from '../../score.ts';
import { formatNumber } from '../../wire/format.ts';

/** So many flights before a flight make its usual (Insights/InsightsRules.cs). */
const USUAL_FROM = 10;
/** "+22", "−4", "0". */
export const signed = (n: number) => `${n > 0 ? '+' : n < 0 ? '\u2212' : ''}${Math.abs(n)}`;
/** "6 min late", "4 min early"; on the plan has words of its own. */
export const lateBy = (n: number, none: string) => (n ? `${Math.abs(n)} min ${n > 0 ? 'late' : 'early'}` : none);

/** "between 4 min early and 5 min late", "between 1 and 5 min late", "6 min late". */
function between(from: number, to: number, unit: string, less: string, more: string): string {
  const size = (n: number) => formatNumber(n), whole = (n: number) => `${size(n)} ${unit} ${n < 0 ? less : more}`;
  if (from === to) return whole(from);
  return from < 0 && to > 0 ? `between ${whole(from)} and ${whole(to)}` : `between ${size(from)} and ${size(to)} ${unit} ${from < 0 ? less : more}`;
}

/** The minutes on stand against the plan where they lead: the figure, and the words beside it. */
export const standSay = (minutes: number): [string, string] => [`${Math.abs(minutes)}`, minutes ? `min ${minutes > 0 ? 'after' : 'before'} the plan on stand` : 'min off the plan on stand'];

interface MeasureWords {
  name: string;
  /** Compared inside one type alone. */
  oneType: boolean;
  /** Under its usual it does not stand out, and is not inside it either: what it is then, and the word for it. */
  under?: { name: string; word: string };
  /** At the end of its row. `exact`: the sim gave the place; without it a place is "about". */
  figure: (value: number, exact: boolean) => string;
  /** The large figure and the words beside it. */
  lead: (value: number, at: { exact: boolean; word: LandingWord | null }) => { figure: string; unit: string };
  /** What most of the flights before did: "18 of your last 20 ...". */
  usual: (from: number, to: number) => string;
}
const about = (exact: boolean) => (exact ? '' : 'about ');
/** None of it praises or blames: a value is said, and where most of the others lie. */
export const measures: Record<MeasureId, MeasureWords> = {
  descent: {
    name: 'Start of descent', oneType: true, figure: (v) => lateBy(v, 'on the plan'),
    lead: (v) => ({ figure: `${Math.abs(v)}`, unit: v ? `min ${v > 0 ? 'late' : 'early'} into the descent` : 'min off the plan at the start of descent' }),
    usual: (a, b) => `started down ${a === 0 && b === 0 ? 'on the plan' : between(a, b, 'min', 'early', 'late')}`,
  },
  speed: {
    name: 'Speed at 1,000 ft', oneType: true, figure: (v) => `${signed(v)} kt`,
    lead: (v) => ({ figure: `${Math.abs(v)}`, unit: `kt ${v > 0 ? 'above' : v < 0 ? 'below' : 'off'} your touchdown speed at 1,000 ft` }),
    usual: (a, b) => `were ${between(a, b, 'kt', 'under', 'over')} the touchdown speed there`,
  },
  touchdown: {
    name: 'Touchdown', oneType: true, figure: (v) => `${v.toFixed(2)} G`,
    lead: (v, { word }) => ({ figure: v.toFixed(2), unit: word ? `G, a ${word} landing` : 'G at touchdown' }),
    usual: (a, b) => (a === b ? `had ${a.toFixed(2)} G` : `were between ${a.toFixed(2)} and ${b.toFixed(2)} G`),
  },
  point: {
    name: 'Past the threshold', oneType: true, figure: (v, exact) => `${about(exact)}${formatNumber(v)} ft${v < 0 ? ' before' : ''}`,
    lead: (v, { exact }) => ({ figure: formatNumber(v), unit: `ft ${v < 0 ? 'before' : 'past'} the threshold${exact ? '' : ' (about)'}` }),
    usual: (a, b) => `came down about ${between(a, b, 'ft', 'before', 'past').replace('between ', '').replace(' and ', ' to ')} the threshold`,
  },
  centreline: {
    name: 'Off the centreline', oneType: true, under: { name: 'the centreline', word: 'closer than usual' }, figure: (v, exact) => (v ? `${about(exact)}${formatNumber(v)} ft` : 'under 5 ft'),
    lead: (v, { exact }) => ({ figure: formatNumber(v), unit: `ft off the centreline${exact ? '' : ' (about)'}` }),
    usual: (a, b) => `were ${b === 0 ? 'under 5' : `about ${a === b ? formatNumber(a) : `${formatNumber(a)} to ${formatNumber(b)}`}`} ft off it`,
  },
  airTime: {
    name: 'Air time without wind', oneType: false, figure: (v) => (v ? `${signed(v)} min` : 'as planned'),
    lead: (v) => ({ figure: `${Math.abs(v)}`, unit: `min ${v > 0 ? 'over' : v < 0 ? 'under' : 'off'} the planned air time, wind taken out` }),
    usual: (a, b) => (a === 0 && b === 0 ? 'were as planned' : `were ${between(a, b, 'min', 'under', 'over')} the planned air time`),
  },
  pushback: {
    name: 'Dispatch to off blocks', oneType: false, figure: (v) => `${v} min`,
    lead: (v) => ({ figure: `${v}`, unit: 'min from Dispatch to off blocks' }),
    usual: (a, b) => `took ${a === b ? a : `${a} to ${b}`} min`,
  },
};

/** The most minutes from Dispatch to off blocks inside the aim, for who has set it (Insights/InsightsRules.cs). */
export const EVENING_AIM = 45;

/** What is usual, on every page that says it. */
export const USUAL_RULE = 'Your usual is where most of the last 20 values before this flight lie, without the two highest and the two lowest; of 10 to 19 values without the highest and the lowest. '
  + 'Air time without wind and Dispatch to off blocks count all your flights, the other values those on the same type. The value of the flying farthest outside its usual leads; the minutes before off blocks lead only when the flying was as usual.';

/** "18 of your last 20 started down between 4 min early and 5 min late." With more than one type flown it says of which flights the 20 are. */
export function countSay({ id, usual }: Measure, types: number, noun = ''): string | null {
  return usual && `${usual.inside} of your last ${usual.all}${noun}${measures[id].oneType && types > 1 ? ' on this type' : ''} ${measures[id].usual(usual.from, usual.to)}.`;
}

/** Under its usual, on the side that does not stand out: the words for it. */
export const underUsual = ({ id, value, usual, outside }: Measure) => (value !== null && usual && !outside && value < usual.from ? measures[id].under ?? { name: measures[id].name, word: 'less than usual' } : null);

export interface MeasureRow { id: MeasureId; name: string; figure: string; value: number | null; before: number[]; usual: { from: number; to: number } | null; outside: boolean; said: string; why?: string; say: (value: number) => string }
export interface Strip { rows: MeasureRow[]; note?: string }
/** The short sign of a value that can't be told. */
const unknown = 'not known';

/** Where a value lies beside the ones before it. */
export function rowSaid(m: Measure, types: number): string {
  const count = countSay(m, types);
  if (!count) return m.before.length ? `${m.before.length === 1 ? '1 flight' : `${m.before.length} flights`} before it.` : '';
  const under = underUsual(m);
  return m.value === null ? count : m.outside ? `Outside your usual: ${count}` : under ? `${under.word.replace(/^./, (c) => c.toUpperCase())}: ${count}` : `Inside your usual: ${count}`;
}

function noteOf({ onType, ready, waits, measures: all }: UsualOfFlight, { aircraft }: LogRow, waiting: number): string | undefined {
  const toGo = `${waiting === 1 ? '1 flight' : `${formatNumber(waiting)} flights`} to go`;
  const there = all.filter((m) => m.usual).length, typed = all.filter((m) => measures[m.id].oneType).length;
  if (waits && waiting && there < all.length) {
    // On a new type the older flights are not all that is missing.
    const also = aircraft === null ? ` The type of this flight is not known, so ${typed} values are compared with no other flight.` : onType < USUAL_FROM ? ` For ${typed} values it also takes ${USUAL_FROM} flights on this type.` : '';
    return `${there ? `Your usual is there for ${there} of ${all.length} values. The rest` : 'Your usual'} comes when your older flights are worked out: ${toGo}.${also}`;
  }
  if (ready) return undefined;
  // Two of the values count the flights of all types, and may have their usual before the type has one.
  const rest = there + typed === all.length ? `the other ${typed}` : `${typed} of the other`;
  if (aircraft === null) return there ? `The type of this flight is not known, so ${rest} values are compared with no other flight.` : 'The type of this flight is not known, so it is compared with no other.';
  return `${there ? `For ${rest} values your` : 'Your'} usual shows after ${USUAL_FROM} flights on this type. ${onType + 1} so far${onType + 1 === USUAL_FROM ? ', so it is there with the next one' : ''}.`;
}

/** The rows beside the last flight: the flying first, the ground last, always in the core's order. */
export const stripOf = (usual: UsualOfFlight, row: LogRow, view: { waiting: number; types: number }): Strip => ({
  rows: usual.measures.map((m) => ({
    id: m.id, name: measures[m.id].name, figure: m.value === null ? unknown : measures[m.id].figure(m.value, row.exact === true), value: m.value, before: m.before,
    usual: m.usual && { from: m.usual.from, to: m.usual.to }, outside: m.outside === true, said: rowSaid(m, view.types), ...(m.reason && { why: REASON_WORDS[m.reason] }), say: (v) => measures[m.id].figure(v, false),
  })),
  note: noteOf(usual, row, view.waiting),
});
