// Events for Fly: the airline's own events and focus airports from vAMSYS, and VATSIM's events that count now. Pure.
// An event matters when one of its airports is served by the airline the pilot flies for; what can't be read says nothing.
import type { PcPage } from './onThePc.ts';
import { noticesFirst } from './phrases.ts';
import { readingWords } from './reading.ts';
import type { FlightRow, FlownRoute, MadePlan } from './state.ts';
import { clock } from './startFields.ts';
import { toolOf, withRole } from './tools.ts';
import { shortDate } from './wire/format.ts';

/** The network the events are on. */
export const networkName = () => toolOf(withRole('network')).name;

/** Where a reading stands (WayPoint.Core/Events/NetworkEvents.cs). */
export type EventsAt = 'none' | 'reading' | 'ready' | 'signedOut' | 'unreadable' | 'noAnswer' | 'noWindow' | 'limited' | 'chooseAirline' | 'robotCheck' | 'notInUse' | 'noticesFirst';
export type AirlineEventKind = 'event' | 'focus' | 'tour';

/** One of the airline's events (WayPoint.Core/Events/AirlineEvents.cs). */
export interface AirlineEvent {
  id: string; name: string; kind: AirlineEventKind | null; points: number | null; start: string | null; end: string | null;
  airports: string[]; connected: string[]; networks: string[]; flightTime: string | null; link: string | null; vatsimRequired: boolean;
}
/** It counts only for who flies it on the network. */
export const asksNetwork = (e: AirlineEvent): boolean => e.vatsimRequired;
/** What the PC opens by its name: the event's own page. */
export const airlinePage = (e: AirlineEvent): PcPage => ['airline-event', e.id];
export const networkPage = (e: NetworkEvent): PcPage => ['vatsim-event', `${e.id}`];
export interface NetworkEvent {
  id: number; type: string | null; name: string; link: string | null; airports: string[]; routes: { from: string; to: string }[];
  start: string; end: string; description: string | null;
}
/** What /api/events says (WayPoint.Core/Events/EventsView.cs). `atc` null: ATC can't be told. */
export interface EventsView {
  now: string;
  /** `at` is how the latest reading ended; a failed one keeps the events read before. `limit`: what wayPoint's own limit held back. */
  airline: { at: EventsAt; readAt: string | null; events: AirlineEvent[]; limit?: string | null; limitSeconds?: number; off?: string | null };
  networkAt: EventsAt; networkReadAt: string | null; network: NetworkEvent[];
  atc: Record<string, string[]> | null;
  places: Record<string, [number, number]>;
}

/** The flight an event is held against. */
export interface EventsFlight {
  from: string | null; to: string | null;
  /** When it leaves and lands by the plan, in real time. Null: not known. */
  departs: string | null; lands: string | null;
  online: boolean;
  /** It has left the ground: what is on where it began is no longer on its way. */
  left: boolean;
  /** It has landed: no event counts for it any more. */
  landed: boolean;
}

export type EventFilter = 'focus' | 'events' | 'both' | 'now';

const at = (iso: string | null) => (iso ? Date.parse(iso) : NaN);
const AHEAD_MS = 2 * 60 * 60 * 1000;

/** A VATSIM event counts when it is on now or starts within 2 hours. */
export const relevant = (e: NetworkEvent, now: string) => at(e.start) <= at(now) + AHEAD_MS && at(e.end) >= at(now);

/** "on now" or "starts in 40 min". */
export function startsWords(e: { start: string | null; end: string | null }, now: string): string | null {
  const [start, end, n] = [at(e.start), at(e.end), at(now)];
  if (Number.isNaN(start) || Number.isNaN(n)) return null;
  if (start <= n) return !Number.isNaN(end) && end < n ? 'over' : 'on now';
  const minutes = Math.round((start - n) / 60000);
  return minutes < 60 ? `starts in ${minutes} min` : `starts in ${Math.floor(minutes / 60)} h ${String(minutes % 60).padStart(2, '0')}`;
}

/** "17:00–21:00Z"; a period over days by its dates. */
export function periodWords(e: { start: string | null; end: string | null }): string | null {
  if (!e.start || !e.end) return null;
  const sameDay = e.start.slice(0, 10) === e.end.slice(0, 10);
  if (sameDay) return `${clock(e.start)}–${clock(e.end)}Z`;
  return `${dayWords(e.start)} – ${dayWords(e.end)}`;
}

const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const dayWords = (iso: string) => {
  const d = new Date(iso);
  return `${d.getUTCDate()} ${months[d.getUTCMonth()]}`;
};

/**
 * The airports the airline serves: its routes' departures and arrivals. Without an airline, the logbook's and the
 * SimBrief plan's airports.
 */
export function servedAirports(flights: FlightRow[], listFrom: string | null, flown: FlownRoute[], plan: MadePlan | null): Set<string> {
  const served = new Set<string>();
  for (const f of flights) {
    served.add(f.to);
    const from = f.from ?? listFrom;
    if (from) served.add(from);
  }
  if (served.size === 0) {
    for (const r of flown) { served.add(r.from); served.add(r.to); }
    if (plan) { served.add(plan.from); served.add(plan.to); }
  }
  return served;
}

/** The VATSIM events that matter to the airline: one of its airports is served. With `all`, every one that counts now. */
export function networkFor(view: EventsView | null, served: Set<string>, all: boolean): NetworkEvent[] {
  if (!view) return [];
  return view.network.filter((e) => relevant(e, view.now) && (all || e.airports.some((a) => served.has(a))));
}

/** Whether the airline's event covers the moment; one without a period can't be told, so it doesn't. */
const covers = (e: AirlineEvent, moment: string) => !Number.isNaN(at(e.start)) && !Number.isNaN(at(e.end)) && at(e.start) <= at(moment) && at(moment) <= at(e.end);

export interface RowBadge { kind: 'focus' | 'event' | 'tour' | 'vatsim'; words: string; title: string; link: string | null }

/** The badges of one flight: the airline's own first, then VATSIM's. */
export function rowBadges(from: string | null, to: string, departure: string, view: EventsView | null, online: boolean, served: Set<string>): RowBadge[] {
  if (!view) return [];
  const here = (list: string[]) => list.includes(to) || (!!from && list.includes(from));
  const badges: RowBadge[] = [];
  for (const e of view.airline.events) {
    if (!e.kind || !covers(e, departure)) continue;
    const period = periodWords(e) ?? '';
    if (e.kind === 'focus' && here(e.airports)) {
      badges.push({ kind: 'focus', words: e.points !== null ? `Focus +${e.points}` : 'Focus', title: [e.name, period].filter(Boolean).join(' · '), link: e.link });
    } else if (e.kind !== 'focus' && here([...e.airports, ...e.connected])) {
      badges.push({ kind: e.kind, words: e.kind === 'tour' ? 'Tour' : 'Event', title: [e.name, e.points !== null ? `+${e.points}` : null, period].filter(Boolean).join(' · '), link: e.link });
    }
  }
  if (online) {
    for (const e of networkFor(view, served, false)) {
      if (here(e.airports)) badges.push({ kind: 'vatsim', words: `${networkName()} event`, title: `${e.name} · ${periodWords(e)}`, link: e.link });
    }
  }
  return badges;
}

/** The chips: the flights that match come first, the rest keep their order. */
export function matchesFilter(badges: RowBadge[], filter: EventFilter | null): boolean {
  if (!filter) return true;
  const has = (k: RowBadge['kind']) => badges.some((b) => b.kind === k);
  const event = has('event') || has('tour');
  if (filter === 'focus') return has('focus');
  if (filter === 'events') return event;
  if (filter === 'both') return has('focus') && event;
  return has('vatsim');
}

export function firstMatching<T>(rows: T[], badges: (row: T) => RowBadge[], filter: EventFilter | null): T[] {
  if (!filter) return rows;
  return [...rows.filter((r) => matchesFilter(badges(r), filter)), ...rows.filter((r) => !matchesFilter(badges(r), filter))];
}

/** `page`: what the tablet asks the program to open instead of the link. */
export interface PassLine { kind: 'airline' | 'restriction' | 'network' | 'atc'; words: string; link: string | null; page?: PcPage }

/**
 * What the pass says of events: the airline's event with its points, restriction and period; a VATSIM event at the
 * departure or arrival; ATC online at both. Nothing when nothing can be read.
 */
export function passLines(from: string, to: string, departure: string, view: EventsView | null, online: boolean, served: Set<string>): PassLine[] {
  if (!view || (from.length !== 4 && to.length !== 4)) return [];
  const lines: PassLine[] = [];
  const here = (list: string[]) => list.includes(to) || list.includes(from);
  for (const e of view.airline.events) {
    if (!e.kind || !covers(e, departure)) continue;
    if (!here(e.kind === 'focus' ? e.airports : [...e.airports, ...e.connected])) continue;
    const kind = e.kind === 'focus' ? 'Focus airport' : e.kind === 'tour' ? 'Tour' : 'Event';
    lines.push({
      kind: 'airline',
      words: [`${kind} · ${e.name}`, e.points !== null ? `+${e.points} points` : null, asksNetwork(e) ? `${networkName()} required` : null, periodWords(e)].filter(Boolean).join(' · '),
      link: e.link,
    });
    if (__TABLET__) lines[lines.length - 1].page = airlinePage(e);
    if (asksNetwork(e) && !online) lines.push({ kind: 'restriction', words: `Counts for ${e.name} only on ${networkName()}`, link: null });
  }
  if (online) {
    for (const e of networkFor(view, served, true)) {
      const where = [from, to].find((a) => e.airports.includes(a));
      if (where) lines.push({ kind: 'network', words: `Event at ${where} · ${e.name} · ${periodWords(e)}`, link: e.link });
      if (__TABLET__ && where) lines[lines.length - 1].page = networkPage(e);
    }
    lines.push({ kind: 'atc', words: atcWords([from, to].filter((a) => a.length === 4), view.atc), link: null });
  }
  return lines;
}

/** "ATC online: EHAM TWR, APP · EGLL none". */
export function atcWords(airports: string[], atc: Record<string, string[]> | null): string {
  if (!atc) return `No connection to ${networkName()}.`;
  const parts = [...new Set(airports)].map((a) => (atc[a]?.length ? `${a} ${atc[a].join(', ')}` : `${a} none`));
  return `ATC online: ${parts.join(' · ')}`;
}

/** "10:02Z", and "19 Dec 22:10Z" for another day than today, both in UTC. */
export const readTime = (iso: string, now: string) => `${iso.slice(0, 10) === now.slice(0, 10) ? '' : `${shortDate(iso)} `}${clock(iso)}Z`;

/** The airline's events that are on, or not over yet. */
export const current = (events: AirlineEvent[], now: string) => events.filter((e) => !e.end || at(e.end) >= at(now));

/** How many events are on now: the airline's, and VATSIM's at its airports. */
export const onNow = (view: EventsView | null, served: Set<string>) =>
  (view ? [...view.airline.events, ...networkFor(view, served, false)].filter((e) => startsWords(e, view.now) === 'on now').length : 0);

/** What the pilot can press where the airline's events are not read. */
export type EventsPress = 'connect' | 'flows' | 'read' | 'again' | 'signIn' | 'open' | 'window' | 'notices';
/** `reads`: the reading is under way. */
export interface EventsState { words: string; reads?: boolean; presses: EventsPress[] }

/** Each state's sentence, for the airline's name where it is known, and its presses. */
export const eventsStates: Record<EventsAt, (name: string | null, notices?: number | null) => EventsState> = {
  none: () => ({ words: 'Not read yet.', presses: ['read'] }),
  reading: (name) => ({ words: readingWords('airlineEvents', name), reads: true, presses: [] }),
  ready: (name) => ({ words: `${name ?? 'Your airline'} has no events on now.`, presses: [] }),
  signedOut: () => ({ words: "You're signed out of vAMSYS.", presses: ['signIn'] }),
  unreadable: () => ({ words: "vAMSYS's events were not read.", presses: ['again', 'open'] }),
  // Once the flights can be read again, the events are read with them.
  noticesFirst: (_, notices) => ({ words: noticesFirst(notices, toolOf(withRole('airline')).name), presses: ['notices'] }),
  noAnswer: () => ({ words: "vAMSYS didn't answer.", presses: ['again'] }),
  noWindow: () => ({ words: "wayPoint can't open its own window on this PC. Your airline's events are not read.", presses: ['open'] }),
  // Once the time has come: until then the core's sentence stands here.
  limited: () => ({ words: 'Not read yet.', presses: ['read'] }),
  // The flights wait for it, and the events with them.
  chooseAirline: () => ({ words: 'vAMSYS asks which airline.', presses: ['window'] }),
  robotCheck: () => ({ words: 'vAMSYS asks whether you are a person.', presses: ['window'] }),
  // The core's sentence of the plugin stands here.
  notInUse: () => ({ words: "Your airline's plugin is not working.", presses: ['open'] }),
};

export const AFTER_FLIGHT = 'vAMSYS is read again after this flight.';

/** Why there is no newer list, over what was read before. When that was stands in the head. */
const OLDER: Partial<Record<EventsAt, string>> = {
  signedOut: "No newer list: you're signed out of {airline}.", unreadable: "No newer list: wayPoint doesn't know this page of {airline}.", noAnswer: "No newer list: {airline} didn't answer.",
  noWindow: "No newer list: wayPoint can't open its own window on this PC.", chooseAirline: 'No newer list: {airline} asks which airline.', robotCheck: 'No newer list: {airline} asks whether you are a person.',
  notInUse: "No newer list: your airline's plugin is not working.",
};

/** The words of a page for where the airline's events stand. */
export interface EventsWords {
  states: Record<EventsAt, (name: string | null, notices?: number | null) => EventsState>;
  connect: string; flows: string; after: string;
}
const today: EventsWords = {
  states: eventsStates, after: AFTER_FLIGHT, connect: "Connect vAMSYS to see your airline's events.", flows: "wayPoint reads your airline's events once Book for me in vAMSYS is on.",
};

/**
 * What is said over, or in place of, the airline's events; null while the list says it all. Only a reading that worked can say
 * that there are none. What was read before has its read line in the head: there stand the reading sign and the wait.
 */
export function airlineState({ view, name, connected, reads, flightOpen, signedIn, refused, waits = null, notices }: {
  view: EventsView; name: string | null;
  /** The airline's site is saved, and wayPoint may open it by itself. */
  connected: boolean; reads: boolean;
  flightOpen: boolean;
  /** The pilot signed in after the reading that found them signed out. */
  signedIn: boolean;
  /** Why the last press read nothing. */
  refused: string | null;
  /** Why vAMSYS may not be read now: then no press reads. */
  waits?: string | null;
  /** At noticesFirst: how many; absent when not known. */
  notices?: number | null;
}, words: EventsWords = today): EventsState | null {
  const { readAt } = view.airline;
  if (!connected) return { words: words.connect, presses: ['connect'] };
  if (!reads) return { words: words.flows, presses: ['flows'] };
  if (flightOpen && !readAt) return { words: words.after, presses: [] };
  const at: EventsAt = view.airline.at === 'signedOut' && signedIn ? (readAt ? 'ready' : 'none') : view.airline.at;
  const none = current(view.airline.events, view.now).length > 0 ? null : words.states.ready(name);
  if (readAt && (flightOpen || ['reading', 'limited'].includes(at))) return none;
  const state = at === 'notInUse' && view.airline.off ? { ...words.states[at](name), words: view.airline.off } : words.states[at](name, notices);
  if (waits && !readAt) return { words: ['none', 'limited'].includes(at) ? waits : `${state.words} ${waits}`, presses: state.presses.filter((p) => p !== 'read' && p !== 'again') };
  if (refused) return { words: refused, presses: state.presses.length > 0 ? state.presses : ['again'] };
  if (readAt && !['none', 'reading', 'ready'].includes(at)) {
    return {
      words: (at === 'notInUse' && view.airline.off) || (at === 'noticesFirst' ? `No newer list: ${state.words}` : OLDER[at] === undefined ? state.words : OLDER[at].replace('{airline}', toolOf(withRole('airline')).name)),
      // Signed out nothing can be read: the sign-in is the way on, and wayPoint reads after it.
      presses: waits || ['notInUse', 'signedOut', 'noticesFirst'].includes(at) ? state.presses.filter((p) => p !== 'again') : [...new Set<EventsPress>([...state.presses, 'again'])],
    };
  }
  return at === 'ready' ? none : state;
}
