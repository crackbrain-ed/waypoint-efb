// The page of the events as its tests, its scene, the check of the maps and the run against the program have it: what the core holds of the
// events, and from where the page was opened. All of it is invented.
import type { AirlineEvent, EventsFlight, EventsView, NetworkEvent } from '../events.ts';
import type { Snapshot } from '../state.ts';
import { directory } from './airportsViews.ts';
import { airlineLists, before, beforeGets, flightRow, NOW, switchedOff, type BeforeView } from './beforeViews.ts';
import { load } from './snapshots.ts';

export const own = (id: string, name: string, more: Partial<AirlineEvent> = {}): AirlineEvent => ({
  id, name, kind: 'event', points: null, start: '2026-06-01T00:00:00Z', end: '2026-06-30T23:59:00Z', airports: ['XEXC'], connected: [], networks: [], flightTime: null, link: `https://example.test/${id}`, vatsimRequired: false, ...more,
});
export const net = (id: number, name: string, more: Partial<NetworkEvent> = {}): NetworkEvent => ({
  id, type: 'Event', name, link: `https://example.test/${id}`, airports: ['XEXB'], routes: [], start: '2026-06-10T10:00:00Z', end: '2026-06-10T13:00:00Z', description: null, ...more,
});
const PLACES = Object.fromEntries(directory.filter((a) => a.lat !== undefined).map((a): [string, [number, number]] => [a.icao, [a.lat!, a.lon!]]));
/** Four events, as in the drawing, and one at an airport without a place. */
export const eventsView = (more: Partial<Omit<EventsView, 'airline'>> & { airline?: Partial<EventsView['airline']> } = {}): EventsView => ({
  now: NOW, places: PLACES, atc: { XEXA: ['TWR'], XEXB: [] }, networkAt: 'ready', networkReadAt: '2026-06-10T09:48:00Z',
  network: [
    net(7, 'Example Morning', { airports: ['XEXB', 'XEXC'] }),
    net(8, 'Example Crossing', { airports: ['XEXE'], routes: [{ from: 'XEXE', to: 'XTWB' }], start: '2026-06-10T11:00:00Z', end: '2026-06-10T15:00:00Z' }),
  ],
  ...more,
  airline: {
    at: 'ready', readAt: '2026-06-10T09:46:00Z',
    events: [
      own('e1', 'Example Bonus Field', { kind: 'focus', points: 50, connected: ['XEXA', 'XEXB'], end: '2026-06-24T23:59:00Z' }),
      own('e2', 'Example Summer Tour', { kind: 'tour', airports: ['XEXA', 'XEXF', 'XEXD'], end: '2026-07-31T23:59:00Z', vatsimRequired: true }),
    ], ...more.airline,
  },
});
const LONG = 'An event with a name that is much longer than most of the others and goes on for a while';

export interface EventsCase {
  /** The page before the flight, from which its link leads here. */
  before: BeforeView;
  /** In place of it a flight that is open. Then the address leads here. */
  flight?: Snapshot;
  /** The airport in that address. */
  picked?: string;
  events: EventsView | 'reading' | 'gone';
  /** Pressed on the page: its press, and among several its words. */
  press?: [press: string, text?: string][];
}
/** The flight of `ready` as the page is told it by its link. */
export const CHOSEN: EventsFlight = { from: 'XEXA', to: 'XEXB', departs: '2026-06-10T10:03:00Z', lands: '2026-06-10T10:43:00.000Z', online: true, left: false, landed: false };
const ready = () => before('vamsysVatsim', { to: 'XEXB', row: flightRow, registration: 'XX-AAA' });
const at = (events: EventsCase['events'], more: Partial<EventsCase> = {}): EventsCase => ({ before: ready(), events, ...more });
/** On a flight in cruise, by the time of its own. */
export function flying(): Snapshot { const s = load('vatsim-cruise'); s.setup = { ...s.setup, airline: 'saved', bookForMe: true, vatsim: 'saved' }; return s; }
const onTheWay = { start: '2026-01-10T10:00:00Z', end: '2026-01-10T13:00:00Z' };
export const flightEvents = (): EventsView => {
  const view = eventsView({ now: '2026-01-10T10:24:10Z', networkReadAt: '2026-01-10T10:20:00Z', network: [net(7, 'Example Morning', { airports: ['XEXB', 'XEXC'], ...onTheWay })], airline: { readAt: '2026-01-10T09:46:00Z' } });
  for (const e of view.airline.events) Object.assign(e, { start: '2026-01-01T00:00:00Z', end: '2026-01-31T23:59:00Z' });
  return view;
};
export const eventsViews = {
  full: () => at(eventsView()),
  all: () => at(eventsView(), { press: [['evt.all']] }),
  none: () => at(eventsView({ network: [], airline: { events: [] } })),
  unread: () => at(eventsView({ networkAt: 'none', networkReadAt: null, network: [], airline: { at: 'none', readAt: null, events: [] } })),
  // Both failed: over what was read before, and over nothing.
  failed: () => { const view = ready(); view.snapshot.sessions = { ...view.snapshot.sessions!, vamsys: 'signedOut' } as Snapshot['sessions']; return at(eventsView({ networkAt: 'noAnswer', networkReadAt: null, network: [], airline: { at: 'signedOut' } }), { before: view }); },
  waits: () => at(eventsView({ airline: { at: 'limited', limit: 'wayPoint reads this page again at 09:58Z.', limitSeconds: 86_000 } })),
  off: () => { const view = ready(); view.snapshot.plugins = view.snapshot.plugins!.map((p) => (['vamsys', 'vatsim'].includes(p.id) ? { ...p, on: false } : p)); switchedOff(view, ['vamsys', 'vatsim']); return at(eventsView({ networkAt: 'notInUse', networkReadAt: null, network: [], airline: { at: 'notInUse', off: 'Switched off in Settings.', readAt: null, events: [] } }), { before: view }); },
  long: () => at(eventsView({ network: [net(7, LONG, { airports: ['XEXB', 'XEXC', 'XEXD', 'XEXE', 'XTWA', 'XTWB', 'XTWC', 'XEXF'] })], airline: { events: [own('e1', 'UnbrokenUnbrokenUnbrokenUnbrokenUnbroken', { points: 1500, vatsimRequired: true, link: null })] } })),
  flight: () => at(flightEvents(), { flight: flying(), picked: 'XEXC' }),
  reading: () => at('reading'),
  gone: () => at('gone'),
} satisfies Record<string, () => EventsCase>;

export const lists = (one: EventsCase) => (one.flight ? { ...airlineLists(), version: 'v1' } : one.before.lists!);
/** What the core answers to each read of the page, and of the page it is opened from. */
export function eventsGets(one: EventsCase): Record<string, () => unknown> {
  const rest = beforeGets(one.before);
  return new Proxy({}, { get: (_, url: string) => () => (url.startsWith('/api/airports/names') ? Object.fromEntries(directory.filter((a) => url.includes(a.icao)).map((a) => [a.icao, a])) : rest[url]?.()) });
}
