// Events for Fly: the airline's own events and focus airports from vAMSYS, and VATSIM's events that count now. Pure.
// An event matters when one of its airports is served by the airline the pilot flies for; what can't be read says nothing.
import type { FlightRow, FlownRoute, MadePlan } from './state.ts';
import { clock } from './startFields.ts';

export type EventsAt = 'none' | 'reading' | 'ready' | 'signedOut' | 'unreadable' | 'noAnswer' | 'noWindow';
export type AirlineEventKind = 'event' | 'focus' | 'tour';

/** One of the airline's events (WayPoint.Core/Events/AirlineEvents.cs). */
export interface AirlineEvent {
  id: string; name: string; kind: AirlineEventKind | null; points: number | null; start: string | null; end: string | null;
  airports: string[]; connected: string[]; networks: string[]; flightTime: string | null; link: string | null; vatsimRequired: boolean;
}
export interface NetworkEvent {
  id: number; type: string | null; name: string; link: string | null; airports: string[]; routes: { from: string; to: string }[];
  start: string; end: string; description: string | null;
}
/** What /api/events says (WayPoint.Core/Events/EventsView.cs). `atc` null: ATC can't be told. */
export interface EventsView {
  now: string;
  airline: { at: EventsAt; readAt: string | null; events: AirlineEvent[] };
  networkAt: EventsAt; networkReadAt: string | null; network: NetworkEvent[];
  atc: Record<string, string[]> | null;
  places: Record<string, [number, number]>;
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
      if (here(e.airports)) badges.push({ kind: 'vatsim', words: 'VATSIM event', title: `${e.name} · ${periodWords(e)}`, link: e.link });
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

export interface PassLine { kind: 'airline' | 'restriction' | 'vatsim' | 'atc'; words: string; link: string | null }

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
      words: [`${kind} · ${e.name}`, e.points !== null ? `+${e.points} points` : null, e.vatsimRequired ? 'VATSIM required' : null, periodWords(e)].filter(Boolean).join(' · '),
      link: e.link,
    });
    if (e.vatsimRequired && !online) lines.push({ kind: 'restriction', words: `Counts for ${e.name} only on VATSIM`, link: null });
  }
  if (online) {
    for (const e of networkFor(view, served, true)) {
      const where = [from, to].find((a) => e.airports.includes(a));
      if (where) lines.push({ kind: 'vatsim', words: `Event at ${where} · ${e.name} · ${periodWords(e)}`, link: e.link });
    }
    lines.push({ kind: 'atc', words: atcWords([from, to].filter((a) => a.length === 4), view.atc), link: null });
  }
  return lines;
}

/** "ATC online: EHAM TWR, APP · EGLL none"; "can't tell" when the network's data could not be read. */
export function atcWords(airports: string[], atc: Record<string, string[]> | null): string {
  if (!atc) return 'ATC online: can’t tell';
  const parts = [...new Set(airports)].map((a) => (atc[a]?.length ? `${a} ${atc[a].join(', ')}` : `${a} none`));
  return `ATC online: ${parts.join(' · ')}`;
}

/** "Read 14:05Z", the age of what is shown. */
export const readWords = (iso: string | null) => (iso ? `Read ${clock(iso)}Z` : null);
