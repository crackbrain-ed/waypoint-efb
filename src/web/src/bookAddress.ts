// Where in the Logbook the pilot is, in this window's address: ?p=logbook&tab=Aircraft&key=XTWN, and the page of the events with the airport it
// says: ?p=events&key=XEXB. A reload stays there. It holds a tab with the code of a type or an airport, a question (&tab=Insights&q=stable), a flight
// (&tab=Flights&flight=<id>) or a set of flights (&tab=Flights&set=<set>), on Insights the type of its answers and on a question what is chosen there
// (&type=XTWN&range=50&split=wind), and nothing else. A tab is written over the address that is there: Back is not
// a way through the tabs. A step down to a page has a step of the browser's history (bookSteps.ts), whose state holds the place here too.
import { useEffect } from 'react';
import { questions, type Kept, type Question, type Sub, type Tab } from './book.ts';

const names: [Tab, string][] = [['home', 'Insights'], ['logbook', 'Flights'], ['you', 'You'], ['aircraft', 'Aircraft'], ['airports', 'Airports'], ['evenings', 'Evenings']];
/** A list, and the page of one of its codes. */
const ones: Partial<Record<Tab, Tab>> = { aircraft: 'type', airports: 'airport' };
const CODE = /^[A-Z0-9]{2,8}$/, AIRPORT = /^[A-Z0-9]{4}$/, FLIGHT = /^[A-Za-z0-9-]{1,64}$/;
/** What an address says of a place, beside the page. */
const PARTS = ['p', 'tab', 'key', 'q', 'flight', 'set', 'type', 'range', 'split'];
const LONGEST_SET = 400, LONGEST_CHOICE = 64;
const CHOICES = ['type', 'range', 'split'] as const;
type Choices = Pick<Sub, typeof CHOICES[number]>;

const listOf = (tab: Tab): Tab => (Object.keys(ones) as Tab[]).find((list) => ones[list] === tab) ?? tab;
/** The tab a place is under. */
export const tabOf = ({ tab }: Sub): Sub => ({ tab: listOf(tab) });

/** As they stand there. */
const allOf = (search: string, name: string): string[] => search.replace(/^\?/, '').split('&').filter((part) => part.split('=')[0] === name).map((part) => part.slice(name.length + 1));
const said = (search: string, name: string): string | null => { const all = allOf(search, name); return all.length === 1 ? all[0] : null; };
const isQuestion = (q: unknown): q is Question => questions.includes(q as Question);
const isFlight = (id: unknown): id is string => typeof id === 'string' && FLIGHT.test(id);
/** What a set says is for the core to judge. Half a sign can't be written into an address. */
const isSet = (set: unknown): set is string => {
  if (typeof set !== 'string' || !set || set.length > LONGEST_SET) return false;
  try { return !!encodeURIComponent(set); } catch { return false; }
};
const setFrom = (text: string | null): string | null => {
  try { return text && decodeURIComponent(text); } catch { return null; }
};

/** Those of a place on Insights: a tab has the type alone. */
const choicesFor = (q: unknown) => (q ? CHOICES : CHOICES.slice(0, 1));
/** What is there and is no value stays as '': its page says so, and does not show something else in its place. */
const choicesFrom = (search: string, q: unknown): Choices => Object.fromEntries(choicesFor(q).flatMap((name) => {
  const all = allOf(search, name), value = all.length === 1 ? setFrom(all[0]) : null;
  return all.length ? [[name, value && value.length <= LONGEST_CHOICE ? value : '']] : [];
}));
const isChoiceOf = (value: unknown): value is string => {
  if (typeof value !== 'string' || value.length > LONGEST_CHOICE) return false;
  try { encodeURIComponent(value); return true; } catch { return false; }
};

/** The page of the events, and the airport that is chosen on it. */
export interface EventsAddress { events: string | null }
/** Null: the address is not of the events. */
export function eventsFrom(search: string): EventsAddress | null {
  const key = said(search, 'key');
  return said(search, 'p') === 'events' ? { events: key && AIRPORT.test(key) ? key : null } : null;
}

/** Null: the address is not of the Logbook. A tab nobody knows is the Logbook's first, and what is no code, question, flight or set is left out. */
export function bookFrom(search: string): Sub | null {
  if (said(search, 'p') !== 'logbook') return null;
  const name = said(search, 'tab');
  // The address "Approach in depth" had until 1.0.15.
  if (name === 'Approach') return { tab: 'home', q: 'stable' };
  const tab = names.find(([, n]) => n === name)?.[0] ?? 'logbook', one = ones[tab], key = said(search, 'key');
  if (one && key && CODE.test(key)) return { tab: one, key };
  const q = said(search, 'q'), flight = said(search, 'flight'), set = setFrom(said(search, 'set'));
  if (tab === 'home') { const asked = isQuestion(q) ? q : undefined; return { tab, ...(asked && { q: asked }), ...choicesFrom(search, asked) }; }
  // One of the two, never both.
  if (tab === 'logbook' && isFlight(flight) !== isSet(set)) return isFlight(flight) ? { tab, flight } : { tab, set: set! };
  return { tab };
}

/** The address with this place in it, or with none. What else it holds stays as it is. The goal and the year are not said: a reload opens their tab. */
export function bookInto(search: string, sub: Sub | EventsAddress | null): string {
  const parts = search.replace(/^\?/, '').split('&').filter((part) => part && !PARTS.includes(part.split('=')[0]));
  if (sub && 'events' in sub) parts.push('p=events', ...(sub.events && AIRPORT.test(sub.events) ? [`key=${sub.events}`] : []));
  else if (sub) {
    const { tab, key, q, flight, set } = sub, list = listOf(tab);
    parts.push('p=logbook', `tab=${names.find(([id]) => id === list)![1]}`);
    if (list !== tab && key && CODE.test(key)) parts.push(`key=${key}`);
    else if (isQuestion(q)) parts.push(`q=${q}`);
    else if (isFlight(flight)) parts.push(`flight=${flight}`);
    else if (isSet(set)) parts.push(`set=${encodeURIComponent(set)}`);
    if (tab === 'home') for (const name of choicesFor(q)) if (isChoiceOf(sub[name])) parts.push(`${name}=${encodeURIComponent(sub[name]!)}`);
  }
  return parts.length ? `?${parts.join('&')}` : '';
}

/** One text for each place, to tell two of them apart: a type that was not told has a page too, which no address says. */
export const keyOf = ({ type, range, split, ...page }: Sub): string => JSON.stringify([pageKeyOf(page), type, range, split]);
export const same = (a: Sub, b: Sub): boolean => keyOf(a) === keyOf(b);
/** One text for each page: another type, range or split on Insights or on a question is the same page. */
export const pageKeyOf = ({ tab, key, q, flight, set, page }: Sub): string => JSON.stringify([tab, key, q, flight, set, page]);

/** A place that was kept, read again: null for anything that is none. */
export function placeFrom(kept: unknown): Sub | null {
  if (!kept || typeof kept !== 'object') return null;
  const { tab: name, key, q, flight, set, page, ...choices } = kept as Record<string, unknown>, tab = [...names.map(([id]) => id), ...Object.values(ones)].find((id) => id === name);
  if (!tab) return null;
  const more = Object.entries({ key, q, flight, set, page }).filter(([, value]) => value !== undefined);
  const chosen: Choices = tab === 'home' && !page ? Object.fromEntries(choicesFor(q).flatMap((one) => (isChoiceOf(choices[one]) ? [[one, choices[one]]] : []))) : {};
  if (!more.length) return { tab, ...chosen };
  // The goal has no name, a year has its own.
  if (tab === 'you' && page === 'year' && more.length === 2 && typeof key === 'string' && /^\d{4}$/.test(key)) return { tab, key, page };
  if (more.length > 1) return null;
  // Any type the book has: whether it is there is for the page to see.
  if (typeof key === 'string' && key.length <= 64 && listOf(tab) !== tab) return { tab, key };
  if (tab === 'home' && isQuestion(q)) return { tab, q, ...chosen };
  if (tab === 'logbook' && isFlight(flight)) return { tab, flight };
  if (tab === 'logbook' && isSet(set)) return { tab, set };
  return (tab === 'home' && page === 'goal') || (tab === 'you' && page === 'year') ? { tab, page } : null;
}

/** How a page was left, in a state of the browser's history. */
export interface LeftSo { choices: [string, string | boolean][]; left: NonNullable<Kept['left']> }
/** A place, how many steps down it is, and the place the last of them began at. `kept`: a step has led away from it. */
export interface Here { sub: Sub; depth: number; from?: Sub; kept?: LeftSo | null }
const NAME = /^[A-Za-z0-9.-]{1,40}$/, MOST = 20;
const isCount = (n: unknown, most: number): n is number => Number.isInteger(n) && (n as number) >= 0 && (n as number) <= most;
const isChoice = (one: unknown): one is [string, string | boolean] => Array.isArray(one) && one.length === 2 && NAME.test(one[0]) && (typeof one[1] === 'boolean' || (typeof one[1] === 'string' && one[1].length <= 100));
/** What of it a state can hold: where the page stood, the press that led away, and the simple choices. */
export const leftFrom = (kept: Kept | undefined): LeftSo | null => leftIn(kept?.left && { choices: [...kept.choices].filter(isChoice).slice(0, MOST), left: { ...kept.left, scroll: Math.round(kept.left.scroll) } });
/** The same read again: null for anything that is not whole. */
function leftIn(kept: unknown): LeftSo | null {
  if (!isObject(kept) || !isObject(kept.left) || !Array.isArray(kept.choices) || kept.choices.length > MOST || !kept.choices.every(isChoice)) return null;
  const { scroll, press, nth } = kept.left;
  return isCount(scroll, 1e6) && isCount(nth, 1e4) && (press === null || (typeof press === 'string' && NAME.test(press))) ? { choices: kept.choices, left: { scroll, press, nth } } : null;
}
const MARK = 'waypointPlace';
const isObject = (state: unknown): state is Record<string, unknown> => !!state && typeof state === 'object' && !Array.isArray(state);

/** The place in the state of a step of the browser's history; `length` is how many steps there are. Null for a state that is not wayPoint's, or not whole. */
export function stepIn(state: unknown, length: number): Here | null {
  const mark = isObject(state) ? state[MARK] : null;
  if (!isObject(mark)) return null;
  const sub = placeFrom(mark.at), from = placeFrom(mark.from), depth = mark.depth as number, kept = leftIn(mark.kept);
  return sub && Number.isInteger(depth) && depth >= 0 && depth < length ? { sub, depth, ...(from && { from }), ...(kept && { kept }) } : null;
}
/** The state with this place in it, or with none. What else it holds stays, and a state that needs no change is the same one. */
export function stateWith(state: unknown, here: Here | null, always = false): unknown {
  const has = isObject(state) && MARK in state;
  if (!here) {
    if (!has) return state;
    const { [MARK]: _, ...rest } = state;
    return Object.keys(rest).length ? rest : null;
  }
  // A tab has a place in its state only once a step has led away from it.
  if (!has && !here.depth && !always) return state;
  const mark = { at: here.sub, depth: here.depth, ...(here.from && { from: here.from }), ...(here.kept && { kept: here.kept }) };
  return has && JSON.stringify(state[MARK]) === JSON.stringify(mark) ? state : { ...(isObject(state) ? state : {}), [MARK]: mark };
}

/** Keeps the address, and the state of the step it belongs to, at `place`; null is any other page. Not `on`: both are left alone. `landed` counts the steps
 *  the browser has made; while one is on its way (`moving`) the address there is still that of the page that is left. */
export function useBookAddress(on: boolean, place: Here | EventsAddress | null, landed: number, moving: () => boolean): void {
  useEffect(() => {
    if (!on || moving()) return;
    const { pathname, search, hash } = window.location, here = place && 'events' in place ? null : place;
    const next = bookInto(search, here ? here.sub : place as EventsAddress | null), state = stateWith(window.history.state, here);
    if (next !== search || state !== window.history.state) window.history.replaceState(state, '', pathname + next + hash);
  }, [on, place, landed, moving]);
}
