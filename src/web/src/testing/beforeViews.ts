// The page before a flight as the tests, the check of the maps and the gallery have it: each view is what the core has told, and what the pilot
// typed or chose. All of it is invented. A flight that was cancelled fills the form again, so it stands for one that was filled in.
import type { EventsView } from '../events.ts';
import type { AirlineLists, JumpseatAt, JumpseatView, KeptStart, SetupView, Snapshot } from '../state.ts';
import { document, window, act } from './dom.ts';
import { openLine, tick } from './line.ts';
import { loadSetup } from './snapshots.ts';
import { entry, planned } from './start.ts';

export const NOW = '2026-06-10T09:50:00Z';
/** 190, 240 and 310 nm from the first. */
export const PLACES: Record<string, { icao: string; iata: null; name: string; city: string; country: string; lat: number; lon: number }> = Object.fromEntries((
  [['XEXA', 'Exampleton', 47, 8], ['XEXB', 'Sampleville', 50.165, 8], ['XEXC', 'Łąkowo', 47, 13.866], ['XEXD', 'Demo Bay', 41.835, 8], ['XEXE', 'Mockham', 47, 2]] as const
).map(([icao, city, lat, lon]) => [icao, { icao, iata: null, name: `${city} Airport`, city, country: 'Exampleland', lat, lon }]));

const flight = (to: string, callsign: string, departs: string, duration: string, more = {}) => ({ to, from: 'XEXA', callsign, operator: null, types: ['XTWN'], departs, arrives: null, duration, days: 'Daily', today: true, scheduledAt: `2026-06-10T${departs}:00Z`, ...more });
/** What the core holds of the airline's own events and of the network's. */
export const events = (name = 'Example Focus Week'): EventsView => ({
  now: NOW, places: {}, atc: { XEXA: ['TWR'], XEXB: [] }, networkAt: 'ready', networkReadAt: NOW,
  airline: { at: 'ready', readAt: NOW, events: [{ id: 'e1', name, kind: 'focus', points: 50, start: '2026-06-08T00:00:00Z', end: '2026-06-14T23:59:00Z', airports: ['XEXB'], connected: [], networks: [], flightTime: null, link: 'https://example.test/e1', vatsimRequired: false }] },
  network: [{ id: 7, type: 'Event', name: 'Example Evening', link: 'https://example.test/7', airports: ['XEXC'], routes: [], start: '2026-06-10T09:00:00Z', end: '2026-06-10T12:00:00Z', description: null }],
});
export const flightRow = { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' };
export function airlineLists(more: Partial<AirlineLists> = {}): AirlineLists {
  return {
    version: 'v1', at: 'ready', readAt: '2026-06-10T09:48:00Z', from: 'XEXA', cut: false, airline: { name: 'Example Air', from: 'select', choices: 1 },
    flights: [flight('XEXB', 'XAMPLE1', '10:03', '0:40'), flight('XEXC', 'XAMPLE3', '11:20', '0:48'), flight('XEXD', 'XAMPLE5', '12:05', '0:57'), flight('XEXD', 'XAMPLE7', '18:30', '0:57', { today: false, days: 'Mo Fr' })],
    fleet: {
      flight: flightRow, at: 'ready', readAt: '2026-06-10T09:49:00Z', from: 'XEXA', figures: { passengers: '142', level: '250', alternate: 'XEXC' },
      aircraft: [{ registration: 'XX-AAA', typeName: 'XTWN', bookedByAnother: false }, { registration: 'XX-AAB', typeName: 'XTWN', bookedByAnother: true }, { registration: 'XX-AAC', typeName: 'XTRI', bookedByAnother: false }],
    }, ...more,
  };
}

export interface BeforeView {
  events?: EventsView;
  snapshot: Snapshot; lists?: AirlineLists; setup: SetupView; device?: true;
  /** An airport typed in "where?". */
  where?: string;
  /** The box that is open, by its press. */
  open?: string;
  /** A press that was made. */
  press?: string;
}
type Way = 'vamsysVatsim' | 'vamsysOffline' | 'simbriefVatsim' | 'simbriefOffline' | 'justFly';
const routes = [{ from: 'XEXA', to: 'XEXB', times: 7, last: '2026-06-03', blockMinutes: 40 }, { from: 'XEXA', to: 'XEXC', times: 4, last: '2026-05-20', blockMinutes: 48 }, { from: 'XEXD', to: 'XEXA', times: 1, last: '2025-11-02', blockMinutes: 57 }];

export function before(way: Way, kept: Partial<KeptStart> | null = null, offer: Partial<NonNullable<Snapshot['offer']>> = {}, setup: Partial<Snapshot['setup']> = {}): BeforeView {
  const snapshot = planned({
    aircraft: [entry('XX-AAA', 'XTWN'), entry('XX-AAC', 'XTRI')], types: ['XTWN', 'XTRI', 'XJET'], from: { icao: 'XEXA', source: 'sim' }, callsign: null, departureTime: '2026-06-10T10:30:00Z', flown: routes,
    ...(kept && { kept: { scenario: way, from: 'XEXA', to: null, registration: null, aircraftType: null, callsign: null, departureTime: null, ...kept } }), ...offer,
  });
  snapshot.now = NOW;
  snapshot.setup = { ...snapshot.setup, airline: 'saved', simbrief: 'saved', vatsim: 'saved', bookForMe: true, makePlan: true, fileForMe: true, featured: way, ...setup };
  snapshot.sessions = { vamsys: 'signedIn', simbrief: 'signedIn', vatsim: 'signedIn' } as Snapshot['sessions'];
  Object.assign(snapshot, { recent: [], backup: undefined, update: undefined });
  const view = loadSetup('apps');
  view.callMe = 'Captain';
  return { snapshot, lists: airlineLists(), setup: view };
}
const booked = { to: 'XEXB', row: flightRow }, own = { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' };
const off = (view: BeforeView, ids: string[]): BeforeView => { view.snapshot.needs = Object.fromEntries((['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline'] as const).map((way) => [way, ids.filter((id) => (id === 'vamsys' ? way.startsWith('vamsys') : id === 'vatsim' ? way.endsWith('Vatsim') : true))])); return view; };
export const switchedOff = off;

const flown = { ...booked, registration: 'XX-AAA' };
/** The core's word on something of the view, put into what it told. */
const told = (view: BeforeView, more: Partial<Snapshot>): BeforeView => { Object.assign(view.snapshot, more); return view; };
const inSim = (view: BeforeView): BeforeView => told(view, { sim: { ...view.snapshot.sim, state: 'running', flightLoaded: true, mainMenu: false } });
/** The airline has the pilot at XEXD, and the aircraft stands at XEXA. */
export const away = (lists: Partial<AirlineLists> = {}): BeforeView => ({ ...inSim(before('vamsysVatsim')), lists: airlineLists({ from: 'XEXD', flights: [flight('XEXC', 'XAMPLE4', '10:40', '0:50', { from: 'XEXD' })], fleet: null, ...lists }) });
const signedOut = (view: BeforeView): BeforeView => told(view, { sessions: { ...view.snapshot.sessions, vamsys: 'signedOut' } as Snapshot['sessions'] });
const one = (id: string, status: 'completed' | 'incomplete', from: string | null, to: string | null, startedAt: string) => ({ id, status, from, to, aircraft: 'XTWN', startedAt, onBlocksAt: null, endedAt: null, lastStage: null, ...(from && { scenario: 'vamsysVatsim' }) });
export const recent = [one('r1', 'completed', 'XEXB', 'XEXA', '2026-06-09T18:20:00Z'), one('r2', 'incomplete', 'XEXC', 'XEXB', '2026-06-07T16:05:00Z'), one('r3', 'completed', null, null, '2026-06-02T19:40:00Z'), one('r4', 'completed', 'XEXD', 'XEXC', '2026-05-30T19:40:00Z')] as unknown as NonNullable<Snapshot['recent']>;
export const jumpsTo = (at: JumpseatAt, more: Partial<JumpseatView> = {}, lists?: Partial<AirlineLists>): BeforeView => told(away(lists), { jumpseat: { at, icao: 'XEXA', ...more } });
const wideOpen = { from: 'XEXA', to: 'XEXB', listName: 'Sampleville Airport', listCode: 'XEXB' };

/** The cases before Dispatch: the seven of the mock, and those that follow the nearest of them. */
export const caseViews = {
  signedOut: () => signedOut(before('vamsysVatsim', flown)),
  asks: () => ({ ...before('vamsysVatsim', flown), lists: airlineLists({ at: 'robotCheck' }) }),
  unsent: () => told(before('vamsysVatsim', flown), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9' }),
  otherPlan: () => { const v = before('simbriefVatsim', { ...own, planId: 'p1' }, { plan: { id: 'p2', from: 'XEXA', to: 'XEXC', madeAt: '2026-06-10T09:40:00Z', callsign: 'XAMPLE3', aircraftIcao: 'XTWN', registration: 'XX-AAA', departs: '2026-06-10T11:20:00Z', blockMinutes: 48 }, planLook: { state: 'found', message: null, readAt: '2026-06-10T09:49:00Z' } }); return v; },
  jump: () => away(),
  jumpTo: () => ({ ...away(), press: 'fly.jumpseat.other' }),
  jumping: () => jumpsTo('working'),
  jumpFailed: () => jumpsTo('notPressed'),
  booked: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ open: wideOpen, from: 'XEXB', fleet: null }) }),
  connected: () => told(before('vamsysVatsim', flown), { stillConnected: 'XAMPLE1' }),
  byHand: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'unreadable', readAt: null, flights: [], fleet: null, from: null }) }),
  account: () => before('vamsysVatsim', null, {}, { airline: 'none' as never }),
  unknownWay: () => before('vamsysVatsim', null, {}, { featured: 'sampleWay' }),
  same: () => before('simbriefVatsim', { ...own, from: 'XEXA', to: 'XEXA' }),
  recent: () => told(before('vamsysVatsim', flown), { recent }),
} satisfies Record<string, () => BeforeView>;

export const beforeViews = {
  ...caseViews,
  first: () => before('vamsysVatsim'),
  ready: () => before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }),
  craft: () => ({ ...before('vamsysVatsim', booked), open: 'fly.pick.craft' }),
  flights: () => ({ ...before('vamsysVatsim'), open: 'fly.lists.aircraft' }),
  ways: () => ({ ...before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }), open: 'fly.pick.way' }),
  noFlight: () => ({ ...before('vamsysVatsim'), where: 'XEXE' }),
  own: () => before('simbriefVatsim', own),
  ownCall: () => before('simbriefVatsim', { ...own, callsign: '' }),
  ownFirst: () => before('simbriefOffline'),
  plan: () => before('simbriefVatsim', { to: 'XEXB', planId: 'p1' }, { plan: { id: 'p1', from: 'XEXA', to: 'XEXB', madeAt: '2026-06-10T09:12:00Z', callsign: 'XAMPLE1', aircraftIcao: 'XTWN', registration: 'XX-AAA', departs: '2026-06-10T10:15:00Z', blockMinutes: 41 }, planLook: { state: 'found', message: null, readAt: '2026-06-10T09:49:00Z' } }),
  free: () => before('justFly'),
  off: () => off(before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }), ['vatsim']),
  device: () => ({ ...before('vamsysVatsim'), device: true as const }),
} satisfies Record<string, () => BeforeView>;

/** What the core answers to each read of the page. */
export const beforeGets = (view: BeforeView) => new Proxy({} as Record<string, () => unknown>, { get: (_, url: string) => () => {
  if (url === '/api/airline/lists') return view.lists;
  if (url === '/api/setup') return view.setup;
  if (url.startsWith('/api/airports/names')) return Object.fromEntries(Object.entries(PLACES).filter(([code]) => url.includes(code)));
  if (url.startsWith('/api/airports')) return Object.values(PLACES).filter((p) => p.icao.startsWith(new URL(url, 'http://x.test').searchParams.get('q')!.toUpperCase()));
  if (url.startsWith('/api/simbrief/profiles')) return { state: 'ready', listed: [{ id: 'l1', name: 'Example Twinjet, long range' }], saved: [{ id: 's1', name: 'My twinjet' }], remembered: null, readAt: '2026-06-10T09:49:00Z' };
  return undefined;
} });

export function write(field: HTMLInputElement, text: string) {
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}
const steady = async (times = 6) => { for (let i = 0; i < times; i++) await tick(); };
export async function openBefore(view: BeforeView, more: { lost?: boolean } = {}) {
  const gets = beforeGets(view), opened = await openLine(view.snapshot, { gets, lock: { here: view.device ? 'device' : 'pc' }, setup: () => view.setup, lists: { view: async () => structuredClone(view.lists!), profiles: async () => gets['/api/simbrief/profiles?']() as never, ...(view.events && { events: async () => view.events! }) }, ...more });
  await steady();
  const { page, sent } = opened, of = (press: string) => page.find<HTMLElement>(`[data-press="${press}"]`), boxOf = (press: string) => page.find<HTMLElement>(`.wl-select-box[data-press="${press}"]`);
  if (view.where) { write(of('fly.pick.where') as HTMLInputElement, view.where); await steady(3); }
  if (view.press) { page.click(of(view.press)); await tick(); }
  if (view.open) { page.click(boxOf(view.open)); await tick(); }
  const options = () => [...document.querySelectorAll<HTMLElement>('[role="option"]')];
  return {
    ...opened, of, boxOf, options,
    /** Opens a box, and takes the row that begins so. */
    take: async (press: string, text: string) => { page.click(boxOf(press)); await tick(); const row = options().find((o) => o.querySelector('.wl-select-box__text')!.textContent === text); if (!row) throw new Error(`${text}: ${options().map((o) => o.textContent).join(' | ')}`); page.click(row); await steady(3); },
    /** Opens a box, types and presses Enter. */
    typed: async (press: string, text: string) => { page.click(boxOf(press)); await tick(); const field = document.querySelector<HTMLInputElement>('.wl-select-box__typed')!; write(field, text); await new Promise((ok) => setTimeout(ok, 170)); await steady(3); act(() => { field.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); }); await steady(3); },
    asked: () => sent.map((x) => x.url), starts: () => sent.filter((x) => x.url === '/api/flights').map((x) => x.body as Record<string, unknown>),
    said: () => page.find('.wl-app-shell__stage :is(.wl-greeting, .wl-sentence)').textContent!, value: (press: string) => boxOf(press).querySelector('.wl-select-box__value')!.textContent!.trim(),
  };
}
