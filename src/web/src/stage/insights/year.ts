// What happened, from the core's counts: month by month, the pilot's marks, and a year as a whole. A figure that rests on fewer flights than
// there are says over how many, one that is still to come says so, and what was not recorded is never a zero.
import { blockText, dayText, firstLandings, hoursText, monthWord, plural, routeText, RUN_RULE, shareText } from '../../insights.ts';
import type { Chapter, ChapterYear, Figure, Insights, Most } from '../../state.ts';
import { yearsToldOf, type NameOf } from '../logbook.ts';
import { NOT_WORKED_OUT } from './focus.ts';
import { measuredBy } from './measured.ts';
import { showOf, wayTo, type Way } from './ways.ts';

export const words = {
  story: 'Month by month', allMonths: 'Show all months', marks: 'Your marks', how: 'How this is measured', back: 'You', byMonth: 'Air time by month',
};
export const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const NONE = 'Not recorded';
const lower = (text: string) => `${text[0].toLowerCase()}${text.slice(1)}`;

/** Under the name of its month or its year the day says no year: "3 Dec". */
const dayOf = (date: string) => `${Number(date.slice(8))} ${monthWord(date.slice(0, 7))}`;
/** "16:26 h". */
const clock = (minutes: number) => { const all = Math.round(minutes); return `${Math.floor(all / 60)}:${String(all % 60).padStart(2, '0')} h`; };
/** "Exampleton (XEXA)", or the code alone until its name is there. */
const placeOf = (code: string, nameOf: NameOf) => { const name = nameOf(code)?.split(' · ')[0]; return name ? `${name} (${code})` : code; };
const overOf = ({ counted, of }: Pick<Figure, 'counted' | 'of'>) => (counted < of ? `over ${counted} of ${plural(of, 'flight')}` : null);
const leftOut = (unreadable: number, of: 'month' | 'year') => unreadable > 0 && `${plural(unreadable, 'flight')} can't be read and ${unreadable === 1 ? 'is' : 'are'} in no ${of}.`;
const some = (notes: (string | false | null)[]): string[] => notes.filter((n): n is string => !!n);

/** A line of the marks and of a year: its name, what it was, and beside that the day. `flight`: the one it was. */
export interface Fact { id: string; name: string; value: string; ways?: Way[]; when?: string; note?: string; flight?: string }

const flownBy = { longest: (route: string, value: number) => `${route}, ${clock(value)}`, across: (_: string, value: number, to: string | null) => `${value} kt${to ? ` at ${to}` : ''}`, ahead: (route: string, value: number) => `${value} kt on average, ${route}` };
type Kind = keyof typeof flownBy;
const mostSay = (kind: Kind, { flight }: Most) => flight && flownBy[kind](routeText(flight.from, flight.to) ?? 'Route not recorded', flight.value, flight.to);

function factOf(id: Kind, name: string, most: Most, today: string | null, withG = false): Fact {
  const { flight: one, asMuch, waits, counted } = most, said = mostSay(id, most);
  if (waits) return { id, name, value: NOT_WORKED_OUT };
  const note = some([asMuch > 0 && `${plural(asMuch, 'later flight')} ${id === 'longest' ? 'as long' : 'with as much'}`, overOf(most)]).join(', ');
  if (!one) return { id, name, value: counted ? 'None' : NONE, ...(counted > 0 && note && { note }) };
  return { id, name, value: `${said}${withG && one.g !== null ? `, ${one.g.toFixed(2)} G` : ''}`, ...(today && { when: dayText(one.date, today) }), ...(note && { note }), flight: one.id };
}

// ---- Month by month

export interface Month { id: string; name: string; lead: string; ways: Way[]; say: string }
/** The newest of them stand there. */
const NEWEST = 4;

/** "Longest: XEXA to XEXB, 2:10 h, 7 Jan." Without a flight that had any it says nothing. */
function inMonth(name: string, kind: Kind, most: Most): string | null {
  if (most.waits) return `${name}: ${lower(NOT_WORKED_OUT)}.`;
  const said = mostSay(kind, most);
  return said && `${name}: ${[said, dayOf(most.flight!.date), overOf(most)].filter(Boolean).join(', ')}.`;
}

function monthOf(m: Chapter, nameOf: NameOf): Month {
  const { value, counted, of } = m.airMinutes, flights = plural(m.flights, 'flight');
  return {
    id: `${m.year}-${m.month}`, name: `${MONTHS[m.month! - 1]} ${m.year}`,
    lead: value === null ? `${flights}, air time ${lower(m.waiting ? NOT_WORKED_OUT : NONE)}.` : `${flights}, ${clock(value)} air time${counted < of ? ` on ${counted} of them` : ''}.`,
    ways: wayTo(m.sets, 'flights', m.flights), say: some([firstsSay(m, 3, nameOf), inMonth('Longest', 'longest', m.longest), inMonth('Most wind across', 'across', m.across)]).join(' '),
  };
}
const firstsSay = ({ firstLandings: firsts }: Chapter, most: number, nameOf: NameOf) => (firsts.length ? `${firstLandings(firsts.map((f) => placeOf(f.code, nameOf)), most)}.` : null);
/** Where an earlier flight landed can't be told: it may have been there. */
const UNSURE = "wayPoint can't tell where an earlier flight landed, so a first landing here may not be the first.";

export function storyOf(view: Insights, nameOf: NameOf) {
  const { months, unreadable } = view.chapters;
  return {
    months: months.map((m) => monthOf(m, nameOf)), few: months.length > NEWEST ? NEWEST : null,
    years: yearsToldOf(view).map((y) => ({ key: `${y.year.year}`, text: `${y.year.year} as a whole` })),
    notes: some([months.some((m) => m.firstLandings.some((f) => f.earlierUnknown)) && UNSURE, leftOut(unreadable, 'month')]),
    how: {
      title: 'Months and marks',
      measure: measuredBy(view, `Counted from the flights wayPoint recorded. A flight belongs to the day it began on, in your own time zone. Air time is take-off to landing. Wind across is the wind at touchdown, turned to the runway. Wind ahead is the average over the flight. A route counts both directions together. ${RUN_RULE}`),
    },
  };
}

// ---- The marks

/** Null under five flights. */
export function marksOf(view: Insights): Fact[] | null {
  const { marks, today } = view;
  if (!marks) return null;
  const { longest, across, ahead, run, next, unreadable } = marks;
  return [
    factOf('longest', 'Longest flight', longest, today), factOf('across', 'Most wind across', across, today, true), factOf('ahead', 'Most wind ahead', ahead, today),
    // It is the longest there ever was. How a run goes now, and that one ended, is not said.
    ...(run !== null || view.withoutValues ? [{ id: 'run', name: 'Longest run', value: run === null ? NOT_WORKED_OUT : `Soft or good ${run} times in a row` }] : []),
    { id: 'next', name: 'Next round number', value: `${plural(next.flights, 'flight')}, ${next.toGo} to go`, ...(unreadable > 0 && { note: `${plural(unreadable, 'flight')} that can't be read ${unreadable === 1 ? 'is' : 'are'} not counted` }) },
  ];
}

// ---- A year

export interface TypeLine { type: string; figure: string; rest: string }

/** Types are never mixed, and under five landings nothing is said of a middle. */
function touchdownsOf({ touchdowns }: ChapterYear, view: Insights): TypeLine[] {
  return touchdowns.map(({ type, g, rate, waits }) => {
    const landings = g.counted < g.of ? `${g.counted} of ${plural(g.of, 'landing')}` : plural(g.of, 'landing'), name = view.types.find((t) => t.key === type)?.name ?? type;
    // Those still to come can make enough of them.
    if (g.value === null) return { type: name, figure: waits ? NOT_WORKED_OUT : g.counted ? 'too few to say' : NONE, rest: landings };
    return { type: name, figure: `${g.value.toFixed(2)} G`, rest: [rate.value === null ? 'landing rate not recorded' : `${rate.value} ft/min${rate.counted < rate.of ? ` over ${rate.counted}` : ''}`, landings].join(', ') };
  });
}

function chartOf({ year, airMinutes }: ChapterYear, today: string) {
  const [now, month] = today.split('-').map(Number);
  const columns = airMinutes.map(({ value, counted, of }, i) => {
    const day = `${year.year}-${String(i + 1).padStart(2, '0')}`, base = { id: day, name: MONTHS[i], foot: monthWord(day) };
    // A month still to come has no column at all, and one that went by without a flight is none.
    if (!of) return year.year === now && i + 1 > month ? { ...base, value: null, coming: true as const, figure: 'still to come' } : { ...base, value: 0, figure: 'no flight' };
    if (value === null) return { ...base, value: null, figure: `${plural(of, 'flight')}, air time ${lower(year.waiting ? NOT_WORKED_OUT : NONE)}` };
    const hours = hoursText(value);
    return { ...base, value: value / 60, figure: `${plural(of, 'flight')}, ${clock(value)} air time${counted < of ? ` on ${counted} of them` : ''}`, ...(hours !== '0' && { over: hours }) };
  });
  const newest = Math.max(0, ...airMinutes.map((m, i) => (m.of ? i : 0)));
  return { chart: { label: `Hours of air time by month, ${year.year}`, head: ['Month', 'Air time'] as [string, string], none: year.waiting ? lower(NOT_WORKED_OUT) : lower(NONE), columns }, first: columns[newest].id };
}

/** Null for a year that has no page. Without a key it is the newest that has one. */
export function yearOf(view: Insights, key?: string) {
  const told = yearsToldOf(view).find((y) => key === undefined || `${y.year.year}` === key);
  if (!told) return null;
  const { year, noType } = told, { today } = view, now = `${year.year}` === today.slice(0, 4), { airMinutes, route, stable, pushbackMinutes: before } = year;
  const waits = (value: number | null) => (value === null ? (year.waiting ? NOT_WORKED_OUT : NONE) : null), over = overOf(before), airOver = overOf(airMinutes);
  const rows: Fact[] = [
    factOf('longest', 'Longest', year.longest, null), factOf('across', 'Most wind across', year.across, null),
    { id: 'route', name: 'Most flown', value: route ? `${route.a === route.b ? `${route.a} and back` : `${route.a} and ${route.b}`}, ${route.flights} times` : year.routed ? 'No route more than once' : NONE, ...(route && { ways: wayTo(year.sets, 'route.flights', route.flights, `${route.a} and ${route.a === route.b ? 'back' : route.b}, `) }), ...(route && route.asOften > 0 && { note: `${plural(route.asOften, 'other route')} as often` }) },
  ];
  if (year.across.flight && !year.across.waits) rows[1].value += `, ${dayOf(year.across.flight.date)}`;
  return {
    when: now ? `${year.year}, to ${dayText(year.through, today)}` : `${year.year}`,
    title: airMinutes.value === null ? plural(year.flights, 'flight') : `${plural(year.flights, 'flight')}, ${plural(Math.round(airMinutes.value / 60), 'hour')} of air time`,
    ways: wayTo(year.sets, 'flights', year.flights),
    say: firstsYear(year, view), notes: some([airMinutes.value === null ? `Air time ${lower(waits(null)!)}.` : airOver && `Air time ${airOver}.`, year.firstLandings.some((f) => f.earlierUnknown) && UNSURE, leftOut(view.chapters.unreadable, 'year')]),
    ...chartOf(told, today), rows,
    /** The flights of each month of the drawing. */
    shown: Object.fromEntries(view.chapters.months.filter((m) => m.year === year.year).map((m) => [`${m.year}-${String(m.month).padStart(2, '0')}`, showOf(m.sets, m.flights)])),
    touchdown: { name: 'Touchdown, middle of the year', types: touchdownsOf(told, view), ...(noType > 0 && { note: `${plural(noType, 'flight')} without a type ${noType === 1 ? 'is' : 'are'} not in it` }) },
    last: [
      { id: 'stable', name: 'Stable at 1,000 ft', ways: [...wayTo(year.sets, 'stable.stable', stable.stable), ...wayTo(year.sets, 'stable.judged', stable.judged, `${stable.stable} of `)], value: stable.judged ? `${stable.stable} of ${stable.judged}` : view.withoutValues ? NOT_WORKED_OUT : shareText(stable), ...(stable.judged > 0 && stable.cantTell > 0 && { note: `${stable.cantTell} not judged` }) },
      { id: 'before', name: 'Before off blocks, all evenings', value: waits(before.value) ?? (before.value! < 60 ? blockText(before.value!) : plural(Math.round(before.value! / 60), 'hour')), ...(before.value !== null && over && { note: over }) },
    ] as Fact[],
    how: {
      title: `${year.year}`,
      measure: measuredBy(view, 'Counted from the flights wayPoint recorded that began in this year, in your own time zone. Air time is take-off to landing. The touchdown is the median G of the landings on a type, with the median landing rate of the same landings; types are never mixed, and under 5 landings nothing is said. Softer is not better. The time before off blocks runs from Dispatch to the aircraft moving.'),
    },
  };
}
/** All of them by their codes, up to a dozen. That there was none is said only when every flight can be read and told where it landed. */
function firstsYear(year: Chapter, { logbook, chapters }: Insights): string | null {
  const firsts = firstsSay(year, 12, () => null);
  if (firsts) return firsts;
  if (logbook.some((r) => r.to === null && r.date.startsWith(`${year.year}-`))) return `wayPoint can't tell where every flight of ${year.year} landed.`;
  return chapters.unreadable ? null : `No first landing in ${year.year}.`;
}
export type YearTold = NonNullable<ReturnType<typeof yearOf>>;
