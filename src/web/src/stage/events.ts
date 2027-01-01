// Events: what counts for the flight at its two airports, the words of the link to the page, and the page itself: the airline's list, the
// network's list and the globe. The rules are today's (events.ts); here are the words and what is drawn. Every time is real UTC, and an event
// is held against real times only: now, when it leaves and when it lands. The sim's own clock is never asked.
import {
  airlinePage, airlineState, asksNetwork, current, networkFor, networkPage, passLines, periodWords, readTime, startsWords,
  type AirlineEvent, type EventsAt, type EventsFlight, type EventsPress, type EventsState, type EventsView, type EventsWords, type NetworkEvent, type PassLine,
} from '../events.ts';
import type { PcPage } from '../onThePc.ts';
import type { ScreenStage } from '../flightScreen.ts';
import { SITE } from '../oldNames.ts';
import { noticesFirst, OPEN_NOTICES, CHECK_AGAIN } from '../phrases.ts';
import type { AirlineLists, Snapshot } from '../state.ts';
import { ticketShown } from '../ticket.ts';
import { withRole } from '../tools.ts';
import { isOnline, knowsWay, switchesOf, type ScenarioId } from '../viewModel.ts';
import { formatTime, shortDate } from '../wire/format.ts';
import { calledFor, say } from '../wire/names.ts';
import { events as read, live } from '../wire/select.ts';
import type { FormLine, FormLink } from './form.ts';
import { endsOf } from '../flightPage.ts';
import type { InfoOf } from './insights/airports.ts';
import { landsAt, leavesAt } from './linePlace.ts';
import { isSpot } from './sun.ts';

const ms = (at: string | null | undefined): number | null => { const t = at ? Date.parse(at) : NaN; return Number.isNaN(t) ? null : t; };
const list = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(', ');
const plural = (n: number, one: string) => (n === 1 ? `1 ${one}` : `${n} ${one}s`);

// ---- The flight an event is held against

/** The flight that is open. It leaves and lands when the line and the foot have it; `departs` null is now. */
export function flightNow(s: Snapshot, stage: ScreenStage): EventsFlight | null {
  if (!live.flightId(s)) return null;
  const { from, to } = endsOf(s), ground = stage === 'prepare' || stage === 'taxiOut', on = live.flownOn(s)?.value;
  return { from, to, departs: leavesAt(s), lands: landsAt(s)?.at ?? null, online: !!on && on !== 'offline', left: !ground, landed: stage === 'taxiIn' || stage === 'onStand' };
}

/** `connected`: the airline's site is saved. `listed`: the core can read its lists. What of the snapshot decides whether the airline's events may be read, and which airports are the pilot's. */
export function readerOf(s: Snapshot, connected: boolean, listed: boolean) {
  const offer = live.offer(s), flightOpen = !offer;
  return { offer, flightOpen, may: connected && !!live.books(s) && (listed || flightOpen), signedIn: live.sessions(s)?.[SITE.airline] === 'signedIn', airline: airlineName(s) };
}
/** The airline by its name, where the core says it. */
export const airlineName = (s: Snapshot): string | null => live.listsAirline(s)?.name ?? null;

/** What "Flights to" an airport does on Fly: the airline's flights with it, or where the pilot's own route goes. Null: nothing can be chosen with it there, or a flight is open. */
export function goesTo(s: Snapshot, has: Record<'airline' | 'planner' | 'network', boolean>, way: string | null | undefined, held: AirlineLists | null): 'flights' | 'to' | null {
  if (!live.offer(s) || (way && !knowsWay(way))) return null;
  const { kind, online } = way ? switchesOf(way as ScenarioId) : { kind: has.airline ? 'airline' : has.planner ? 'planned' : 'free', online: false };
  if (online && !has.network) return null;
  if (kind !== 'airline') return kind === 'free' || has.planner ? 'to' : null;
  return held?.flights.length && live.sessions(s)?.[SITE.airline] !== 'signedOut' && held.at !== 'signedOut' ? 'flights' : null;
}

// ---- One event, whoever's it is

interface One {
  id: string; name: string; of: 'airline' | 'network'; kind: AirlineEvent['kind'] | 'network'; start: string | null; end: string | null;
  /** Where it is, and the airports it goes to. */
  at: string[]; connected: string[]; ways: { from: string; to: string }[];
  link: string | null; page: PcPage; points: number | null; needs: boolean;
}
/** Only an address of the web leads out of wayPoint. Any other is no link. */
export const linkOf = (link: string | null): string | null => (link && /^https?:\/\//i.test(link) ? link : null);
const ofAirline = (e: AirlineEvent): One => ({
  id: `a${e.id}`, name: e.name, of: 'airline', kind: e.kind, start: e.start, end: e.end, at: e.airports, connected: e.connected, ways: [], link: linkOf(e.link), page: airlinePage(e), points: e.points, needs: asksNetwork(e),
});
const ofNetwork = (e: NetworkEvent): One => ({
  id: `n${e.id}`, name: e.name, of: 'network', kind: 'network', start: e.start, end: e.end, at: e.airports, connected: [], ways: e.routes, link: linkOf(e.link), page: networkPage(e), points: null, needs: false,
});
const airportsOf = (e: One) => [...new Set([...e.at, ...e.connected, ...e.ways.flatMap((w) => [w.from, w.to])])];
/** Where it counts: a focus airport only at itself, any other also at the airports it goes to. */
const countsAt = (e: One, code: string) => (e.kind === 'focus' ? e.at : airportsOf(e)).includes(code);
/** Its period holds the moment. One without a period can't be told, so it doesn't. */
const holds = (e: One, moment: string | null) => { const [start, end, at] = [ms(e.start), ms(e.end), ms(moment)]; return start !== null && end !== null && at !== null && start <= at && at <= end; };
/** The network's first, as it is on for hours and the airline's for weeks; of those an event before a focus airport. */
const rank = (e: One) => (e.of === 'network' ? 0 : e.kind === 'focus' ? 2 : 1);

/** What counts for the flight at one of its ends. */
function countsFor(view: EventsView, end: 'from' | 'to', f: EventsFlight): One[] {
  const code = f[end], moment = end === 'from' ? f.departs ?? view.now : f.lands;
  if (!code || f.landed) return [];
  const all = [...read.airline(view).filter((e) => e.kind).map(ofAirline), ...(f.online ? read.network(view).map(ofNetwork) : [])];
  // One that is over by now never counts, whatever the plan says.
  return all.filter((e) => countsAt(e, code) && holds(e, moment) && ms(e.end)! >= ms(view.now)!).sort((a, b) => rank(a) - rank(b));
}

// ---- Times

const DAY = 86_400_000;
/** "today, 10:00Z to 13:00Z", "until 31 Jan", "1 Jul to 31 Jul". A part that is not given is left out. */
export function whenOf(e: { start: string | null; end: string | null }, now: string): string {
  const start = ms(e.start), end = ms(e.end), day = (iso: string) => (iso.slice(0, 10) === now.slice(0, 10) ? 'today' : shortDate(iso)), at = (iso: string) => `${day(iso)}, ${formatTime(iso)}`;
  if (start === null && end === null) return '';
  if (start === null) return `until ${day(e.end!)}`;
  if (end === null) return `from ${day(e.start!)}`;
  if (end - start < DAY) return e.start!.slice(0, 10) === e.end!.slice(0, 10) ? `${at(e.start!)} to ${formatTime(e.end!)}` : `${at(e.start!)} to ${at(e.end!)}`;
  return start <= ms(now)! ? `until ${day(e.end!)}` : `${shortDate(e.start!)} to ${shortDate(e.end!)}`;
}

// ---- The line in the foot, and the link

/** `who` it is of goes first where there is no room. */
export interface FootEvent { name: string; when: string; who?: string }
/** The event above an airport's name; null while none counts there for this flight. `airline`: its name, where it is known. */
export function footEvents(view: EventsView | null, f: EventsFlight | null, airline: string | null): { from: FootEvent | null; to: FootEvent | null } {
  const one = (end: 'from' | 'to'): FootEvent | null => {
    const e = view && f ? countsFor(view, end, f)[0] : undefined;
    const who = e && (e.of === 'network' ? calledFor('network') : airline);
    return e ? { name: e.name, when: whenOf(e, view!.now).replace(/^today, /, ''), ...(who && { who }) } : null;
  };
  return { from: one('from'), to: one('to') };
}

/** The event's own page. Only an address of the web leads out. */
export const siteOf = ({ link, page, words: said }: PassLine): FormLink[] => {
  const href = linkOf(link);
  return href ? [{ press: 'evt.site', text: 'Open its page', name: `Open its page: ${said.split(' · ')[1] ?? ''}`, href, ...(page && { args: { page } }) }] : [];
};
/** The words of an event as the pages write them: with commas, and "to" in a period. */
export const plainly = (text: string): string => text.replaceAll(' · ', ', ').replace(/( [A-Z][a-z]{2}|:\d\d) ?\u2013 ?(\d\d?(?: [A-Z][a-z]{2}|:\d\dZ))$/, (_, from: string, to: string) => `${from} to ${to}`);

/** `when`: its period, which the foot says too in a wide window. `against`: this flight does not count for it. */
export interface EventNote { text: string; when?: string; against?: true; links: FormLink[] }
/** While Dispatch runs: what each event means for the flight, as today's pass says it. The name of one that stands in the foot is not said twice; a phone has no such line there. */
export function eventNotes(s: Snapshot, view: EventsView | null, stage: ScreenStage, phone: boolean): EventNote[] {
  const way = live.start(s)?.scenario, f = flightNow(s, stage);
  if (!view || !way || !f || stage !== 'prepare' || !ticketShown(s)) return [];
  const planned = live.departureTime(s)?.value, departs = typeof planned === 'string' && /^\d{4}-\d\d-\d\dT/.test(planned) && ms(planned)! > ms(view.now)! ? planned : view.now;
  const inFoot = new Map(phone ? [] : (['to', 'from'] as const).flatMap((end) => countsFor(view, end, f).slice(0, 1).map((e) => [e.id, f[end]!] as const)));
  const notes = (id: string, e: AirlineEvent | NetworkEvent, only: Pick<EventsView, 'network'> & { events: AirlineEvent[] }) => {
    const one = { ...view, network: only.network, airline: { ...view.airline, events: only.events } }, at = inFoot.get(id), period = ` · ${periodWords(e)}`;
    return passLines(f.from ?? '', f.to ?? '', departs, one, isOnline(way), new Set()).filter((l) => l.kind !== 'atc').map((l): EventNote => {
      if (!at || l.kind === 'restriction') return { text: plainly(l.words), ...(l.kind === 'restriction' && { against: true }), links: siteOf(l) };
      const dated = l.words.endsWith(period), said = (dated ? l.words.slice(0, -period.length) : l.words).replace(` · ${e.name}`, () => (l.kind === 'airline' ? ` at ${at}` : ''));
      return { text: plainly(said), ...(dated && { when: plainly(period.slice(' · '.length)) }), links: siteOf(l) };
    });
  };
  // One that is over by now is not told, whatever the plan says.
  return [...current(read.airline(view), view.now).flatMap((e) => notes(`a${e.id}`, e, { events: [e], network: [] })), ...read.network(view).flatMap((e) => notes(`n${e.id}`, e, { events: [], network: [e] }))];
}

/** The airports that are the pilot's: those the airline serves, and those of this flight. */
const mine = (served: ReadonlySet<string>, f: EventsFlight | null): Set<string> => new Set([...served, ...[f?.from, f?.to].filter((c): c is string => !!c)]);
const isOn = (e: { start: string | null; end: string | null }, now: string) => startsWords(e, now) === 'on now';

/** The lines of a form that say an event, without who controls. */
export const eventTexts = (lines: readonly FormLine[]): string[] => lines.filter((l) => l.key.startsWith('event-') && !l.atc).map((l) => l.text);

/** "Event at XEXB, 2 more", "3 events", and "Events" where no flight is chosen or none is on. `lines`: what stands of the events beside it already, and then it says only how many more there are. */
export function linkWords(view: EventsView | null, served: ReadonlySet<string>, f: EventsFlight | null, lines: readonly string[] = []): string {
  if (!view || !f) return 'Events';
  const to = countsFor(view, 'to', f), from = countsFor(view, 'from', f), at = to.length ? f.to : from.length ? f.from : null;
  const on = [...read.airline(view).map(ofAirline), ...networkFor(view, mine(served, f), false).map(ofNetwork)].filter((e) => isOn(e, view.now));
  const every = new Map([...to, ...from, ...on].map((e) => [e.id, plainly(e.name)])), all = every.size, more = [...every.values()].filter((name) => !lines.some((l) => `${l},`.includes(`, ${name},`))).length;
  if (more < all) return more ? `Events, ${more} more` : 'Events';
  if (at) return all > 1 ? `Event at ${at}, ${all - 1} more` : `Event at ${at}`;
  return all ? plural(all, 'event') : 'Events';
}

// ---- The page

export const words = {
  title: 'Events', back: 'Fly', way: 'On your way:', all: 'All events', mine: 'Only my airports', globe: 'On the globe', own: 'Your airline',
  again: CHECK_AGAIN, lands: 'on when you land', leaves: 'on when you leave',
};
/** What the globe always says. */
export const globe = {
  label: 'A globe with the airports of the events', keys: 'The arrow keys turn it, plus and minus make it larger and smaller. The lists of events say the same in words.', larger: 'Closer', smaller: 'Further away',
  head: ['Airport', 'Event'] as [string, string], empty: 'No event has an airport that wayPoint can place.', press: { turn: 'evt.turn', larger: 'evt.larger', smaller: 'evt.smaller' },
};

/** What a press beside a list does. */
export type EventsDo = EventsPress | 'plugin' | 'network' | 'load';
export interface EventsLink { does: EventsDo; text: string; press: string; plugin?: string }
export interface EventsSay { text: string; reads: boolean; links: EventsLink[] }

const links: Record<EventsPress, { text: string; press: string }> = {
  connect: { text: 'Connect {airline}', press: 'plg.toAccount' }, flows: { text: 'Open Flows', press: 'plg.toFlows' }, read: { text: 'Read now', press: 'fly.events.read.airline' }, again: { text: CHECK_AGAIN, press: 'fly.events.read.airline' },
  signIn: { text: 'Sign in', press: 'fly.signIn' }, open: { text: 'Open {airline}', press: 'fly.airline.open' }, window: { text: 'Open the window', press: 'fly.lists.show' }, notices: { text: OPEN_NOTICES, press: 'fly.notices' },
};
const linkFor = (does: EventsPress): EventsLink => ({ does, ...links[does], text: say(links[does].text), ...(does === 'connect' && { plugin: withRole('airline') }) });
const says = (text: string, more: Partial<EventsState> = {}) => (): EventsState => ({ words: say(text), presses: [], ...more });
/** Today's sentences and presses, with the names of the catalogue. */
const airlineWords = (): EventsWords => ({
  states: {
    none: says('Not read yet.', { presses: ['read'] }),
    reading: (name) => ({ words: say(`Reading ${name ?? 'your airline'}'s events in {airline}`), reads: true, presses: [] }),
    ready: (name) => ({ words: `${name ?? 'Your airline'} has no events on now.`, presses: [] }),
    signedOut: says("You're signed out of {airline}.", { presses: ['signIn'] }),
    unreadable: says("{airline}'s events were not read.", { presses: ['again', 'open'] }),
    noticesFirst: (_, notices) => ({ words: say(noticesFirst(notices)), presses: ['notices'] }),
    noAnswer: says("{airline} didn't answer.", { presses: ['again'] }),
    noWindow: says("wayPoint can't open its own window on this PC. Your airline's events are not read.", { presses: ['open'] }),
    limited: says('Not read yet.', { presses: ['read'] }),
    chooseAirline: says('{airline} asks which airline.', { presses: ['window'] }),
    robotCheck: says('{airline} asks whether you are a person.', { presses: ['window'] }),
    notInUse: says("Your airline's plugin is not working.", { presses: ['open'] }),
  } satisfies Record<EventsAt, (name: string | null, notices?: number | null) => EventsState>,
  connect: say("Connect {airline} to see your airline's events."), flows: say("wayPoint reads your airline's events once Book for me in {airline} is on."), after: say('{airline} is read again after this flight.'),
});

/** Its plugin is switched off: nothing is read for it, and it is switched on in Settings. */
const isOff = (s: Snapshot, role: 'airline' | 'network'): boolean => { const id = withRole(role); return !!live.offPlugins(s)?.includes(id) || Object.values(live.needs(s) ?? {}).some((ids) => ids.includes(id)); };
const off = (role: 'airline' | 'network'): EventsSay => ({ text: 'Plugin off.', reads: false, links: [{ does: 'plugin', text: 'Go to Plugins', press: 'plg.toPlugins', plugin: withRole(role) }] });

export interface EventsRow {
  id: string; icon: string; name: string; when: string; note?: string; airports: { code: string; name?: string; label: string }[];
  /** Its own page: an address of the web, and what the PC opens by its name. */
  link: string | null; page: PcPage;
}
/** A list: who, when it was read with what stands beside that, how it stands, and its events. */
export interface EventsPart {
  title: string; read: string | null;
  /** It can be read again now. */
  again: EventsLink | null;
  /** It is read just now, or why it is not read again now. Beside the time it was read. */
  beside: { text: string; reads: boolean } | null;
  state: EventsSay | null; rows: EventsRow[]; none: string | null; more: string | null;
}
export interface EventsTold {
  s: Snapshot; view: EventsView; flight: EventsFlight | null; served: ReadonlySet<string>;
  /** The airline's name, where it is known. */
  airline: string | null;
  /** The airline's site is saved, and wayPoint may read it by itself. */
  connected: boolean; reads: boolean;
  /** A flight is open: nothing is read from the airline. */
  flightOpen: boolean; signedIn: boolean; refused: { airline: string | null; network: string | null }; waits: { airline: string | null; network: string | null }; networkReading: boolean;
  /** How many notices the airline wants read first; absent when not known. */
  notices?: number | null;
  /** Every event of the network, not only those at the pilot's airports. */
  all: boolean;
  /** The airport that was pressed. */
  picked: string | null;
  infoOf: InfoOf;
  /** wayPoint does not answer, or is asked again: what it said last about a reading that runs is old. */
  silent: boolean;
}

const kinds: Record<NonNullable<AirlineEvent['kind']>, { text: string; icon: string }> = { focus: { text: 'Focus airport', icon: 'pin' }, event: { text: 'Event', icon: 'calendar' }, tour: { text: 'Tour', icon: 'route-plane' } };

/** "on now", "starts in 40 min", "on when you land". */
function stands(e: One, { view, flight: f }: EventsTold): string | null {
  const counts = f ? [!f.left && countsFor(view, 'from', f).some((x) => x.id === e.id) && words.leaves, countsFor(view, 'to', f).some((x) => x.id === e.id) && words.lands].filter(Boolean) : [];
  // The airline's own begin and end by the day: when is said by its dates, and the hours only once they are few.
  const starts = startsWords(e, view.now), soon = (ms(e.start) ?? 0) - (ms(view.now) ?? 0) < DAY;
  return list((e.of === 'network' || (soon && starts?.startsWith('starts'))) && starts, ...counts) || null;
}
function rowOf(e: One, told: EventsTold): EventsRow {
  const kind = e.kind === null || e.kind === 'network' ? null : kinds[e.kind];
  const note = list(kind?.text, e.points !== null && `${e.points} points more`, e.needs && say('{network} needed'), stands(e, told));
  return {
    id: e.id, icon: kind?.icon ?? 'calendar', name: e.name, when: whenOf(e, told.view.now), ...(note && { note }), link: e.link, page: e.page,
    airports: airportsOf(e).map((code) => { const name = told.infoOf(code)?.name; return { code, ...(name && { name }), label: `${name ? `${code}, ${name}` : code}, show it on the globe` }; }),
  };
}
const networkOff = ({ s, view }: EventsTold) => read.networkAt(view) === 'notInUse' || isOff(s, 'network');
const own = (told: EventsTold): One[] => current(read.airline(told.view), told.view.now).map(ofAirline);
/** The network's events that are listed: by its airports, and always those that count for the flight, also by a route alone: the foot and the link name them. */
function theirs(told: EventsTold): One[] {
  const { view, flight: f, served, all } = told;
  if (networkOff(told)) return [];
  const near = new Set(networkFor(view, mine(served, f), all)), counts = new Set(f ? [...countsFor(view, 'from', f), ...countsFor(view, 'to', f)].map((e) => e.id) : []);
  return read.network(view).map((e) => ({ e, one: ofNetwork(e) })).filter(({ e, one }) => near.has(e) || counts.has(one.id)).map(({ one }) => one);
}
const readAt = (at: string | null, now: string) => (at ? `read ${readTime(at, now)}` : null);

function airlinePart(told: EventsTold): EventsPart {
  const { s, view, airline, reads, flightOpen, waits } = told, at = read.airlineReadAt(view), w = airlineWords(), rows = own(told).map((e) => rowOf(e, told)), part = { title: airline ?? words.own, rows, none: null, more: null };
  if (isOff(s, 'airline')) return { ...part, read: readAt(at, view.now), again: null, beside: null, state: off('airline') };
  const failed = read.airlineAt(view) === 'notInUse';
  const said = airlineState({ view, name: airline, connected: told.connected, reads, flightOpen, signedIn: told.signedIn, refused: told.refused.airline, waits: waits.airline, notices: told.notices }, w);
  const state: EventsSay | null = !said || (said.reads && told.silent) ? null : { text: said.words, reads: !!said.reads, links: said.presses.filter((p) => !waits.airline || (p !== 'read' && p !== 'again')).map(linkFor) };
  const working = !!at && read.airlineAt(view) === 'reading' && !told.silent, wait = at ? (flightOpen ? w.after : waits.airline) : null;
  // One press reads again: where the state has it already, it does not stand twice, and signed out nothing can be read.
  const again = !at || !told.connected || !reads || flightOpen || failed || working || wait || state?.links.some((l) => ['again', 'read', 'signIn', 'notices'].includes(l.does)) ? null : linkFor('again');
  return { ...part, read: readAt(at, view.now), again, beside: working && !flightOpen ? { text: w.states.reading(airline).words, reads: true } : wait && told.connected && reads ? { text: wait, reads: false } : null, state };
}

function networkPart(told: EventsTold): EventsPart {
  const { view, waits, networkReading, all } = told, at = read.networkReadAt(view), stand = read.networkAt(view), title = say('{network}');
  const base = { title, more: null, none: null };
  if (networkOff(told)) return { ...base, rows: [], read: null, again: null, beside: null, state: off('network') };
  const listed = theirs(told), shown = new Set(listed.map((e) => e.id)), rows = listed.map((e) => rowOf(e, told)), hidden = networkFor(view, new Set(), true).filter((e) => !shown.has(ofNetwork(e).id)).length;
  const reading = say("Reading {network}'s events"), press = (text: string): EventsLink => ({ does: 'network', text, press: 'fly.events.read.network' });
  const text = at && (networkReading || waits.network) ? null : networkReading ? reading : waits.network ?? told.refused.network ?? (stand === 'noAnswer' ? say(at ? "No newer list: {network} didn't answer." : "{network}'s events were not read.") : stand === 'none' ? 'Not read yet.' : null);
  const state: EventsSay | null = text === null ? null : { text, reads: networkReading, links: networkReading || waits.network ? [] : [press(stand === 'none' && !told.refused.network ? 'Read now' : words.again)] };
  return {
    ...base, rows, read: readAt(at, view.now), again: at && !networkReading && !waits.network && !state ? press(words.again) : null,
    beside: !at ? null : networkReading ? { text: reading, reads: true } : waits.network ? { text: waits.network, reads: false } : null, state,
    none: rows.length || stand !== 'ready' ? null : all ? 'None on now or within 2 hours.' : "None at your airline's airports, on now or within 2 hours.",
    more: all || !hidden ? null : hidden === 1 ? 'One more elsewhere.' : `${hidden} more elsewhere.`,
  };
}

export interface EventsGlobe {
  places: { code: string; lat: number | null; lon: number | null; visits: number; name?: string; figure: string }[];
  kinds: { code: string; kind: 'focus' | 'event' | 'tour' | 'network' }[];
  lines: { a: string; b: string; dash?: boolean; figure: string }[];
  /** The airport that is said, and what is. */
  value: string; said: string;
  signs: Record<'focus' | 'event' | 'tour' | 'network' | 'airport' | 'dash', string>;
  /** "Not on the map: XEXD." */
  missing: string | null;
}
function globeOf(told: EventsTold): EventsGlobe | null {
  const { view, infoOf, flight: f, airline, picked } = told, all = [...theirs(told), ...own(told)];
  if (!all.some((e) => airportsOf(e).length)) return null;
  // The airline's own mark lies over the network's.
  const kind = new Map(all.flatMap((e) => e.at.map((code) => [code, e.kind ?? 'event'] as const))), codes = [...new Set(all.flatMap(airportsOf))];
  const at = (code: string): Spotted => { const own = read.places(view)[code], info = infoOf(code), spot = own ? { lat: own[0], lon: own[1] } : info; return spot && isSpot(spot as never) ? { lat: spot.lat, lon: spot.lon } : { lat: null, lon: null }; };
  const there = (code: string) => all.filter((e) => airportsOf(e).includes(code)), first = f ? [f.to, f.from].find((c) => c && there(c).length) : null;
  const value = picked && codes.includes(picked) ? picked : first ?? all.find((e) => airportsOf(e).length && e.at.length)?.at[0] ?? codes[0];
  const places = codes.map((code) => { const name = infoOf(code)?.name; return { code, ...at(code), visits: 0, ...(name && { name }), figure: list(...there(code).map((e) => e.name)) }; });
  const unplaced = places.filter((p) => p.lat === null).map((p) => p.code);
  return {
    places, kinds: [...kind].map(([code, k]) => ({ code, kind: k })), value,
    lines: all.flatMap((e) => [...e.at.flatMap((a) => e.connected.filter((b) => b !== a).map((b) => ({ a, b, dash: true, figure: e.name }))), ...e.ways.map((w) => ({ a: w.from, b: w.to, figure: e.name }))]),
    said: `${value}: ${there(value).map((e) => `${list(e.name, whenOf(e, view.now))}.`).join(' ')}`,
    signs: { focus: 'Focus airport', event: airline ? `${airline} event` : "Your airline's event", tour: 'Tour', network: say('Event on {network}'), airport: 'Goes there', dash: 'Connected airport' },
    missing: unplaced.length ? `Not on the map: ${unplaced.join(', ')}.` : null,
  };
}
type Spotted = { lat: number | null; lon: number | null };

export interface EventsPage {
  /** What counts for the flight: the name, and where and when. */
  way: { id: string; name: string; where: string }[];
  airline: EventsPart; network: EventsPart; globe: EventsGlobe | null;
  /** All the network's events, or those at the pilot's airports. Null: its plugin is off, or nothing was read yet. */
  whose: { all: boolean } | null;
}
export function eventsPage(told: EventsTold): EventsPage {
  const { view, flight: f } = told, network = networkPart(told);
  const way = f ? (f.left ? ['to'] as const : ['to', 'from'] as const).flatMap((end) => countsFor(view, end, f).slice(0, 1).map((e) => ({ id: end, name: e.name, where: `at ${f[end]}, ${end === 'to' ? words.lands : words.leaves}` }))) : [];
  return { way, airline: airlinePart(told), network, globe: globeOf(told), whose: network.state?.links[0]?.does === 'plugin' || !read.networkReadAt(view) ? null : { all: told.all } };
}

/** What wayPoint itself says of the events before any are there. */
export const loading = (failed: boolean): EventsSay => (failed ? { text: "The events were not read.", reads: false, links: [{ does: 'load', text: words.again, press: 'evt.again' }] } : { text: 'Reading events', reads: true, links: [] });
/** The airline's plugin is off or does not work: nothing is asked of it. */
export const airlineOff = (s: Snapshot, view: EventsView): boolean => isOff(s, 'airline') || read.airlineAt(view) === 'notInUse';
