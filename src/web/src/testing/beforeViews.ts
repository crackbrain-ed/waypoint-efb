// The page before a flight as the tests, the check of the maps and the gallery have it: each view is what the core has told, and what the pilot
// typed or chose. All of it is invented. A flight that was cancelled fills the form again, so it stands for one that was filled in.
import type { EventFilter, EventsView } from '../events.ts';
import type { AirlineLists, Found, FoundPress, FoundRow, JumpseatAt, ListsAt, JumpseatView, KeptStart, SetupView, Snapshot } from '../state.ts';
import { wholeCatalogue } from './plugins.ts';
import { loadSetup } from './snapshots.ts';
import { appsOut } from './standingViews.ts';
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
/** With an event of the airline beside its focus airport, and one that is over by now. */
export const manyEvents = (): EventsView => {
  const view = events(), [focus] = view.airline.events;
  view.airline.events.push({ ...focus, id: 'e2', name: 'Example Summer Tour', kind: 'tour', points: null, airports: ['XEXD'], end: '2026-07-31T23:59:00Z', vatsimRequired: true }, { ...focus, id: 'e3', name: 'Example Spring Tour', kind: 'tour', airports: ['XEXB', 'XEXC'], start: '2026-05-01T00:00:00Z', end: '2026-06-10T09:30:00Z' });
  return view;
};
/** What the core has most evenings: no event, and who is online. It always answers, so every view has it. */
export const quiet: EventsView = { now: NOW, places: {}, atc: { XEXA: ['TWR', 'APP'], XEXB: ['TWR'] }, networkAt: 'ready', networkReadAt: NOW, network: [], airline: { at: 'ready', readAt: NOW, events: [] } };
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

/** The words over the flights. */
export const FIRST = { focus: 'Focus', events: 'Events', both: 'Event + focus', now: 'Events now' };
export interface BeforeView {
  /** Without it the quiet evening. */
  events?: EventsView;
  snapshot: Snapshot; lists?: AirlineLists; setup: SetupView; device?: true;
  /** An airport typed in "where?". */
  where?: string;
  /** The box that is open, by its press. */
  open?: string;
  /** Which flights come first in that box, by their events. */
  first?: EventFilter;
  /** A press that was made. */
  press?: string;
  /** What a sentence and a press call the airline's plugin, where it is not the usual one. */
  called?: string;
}
/** The catalogue with that name; undefined: the usual one stands. */
export const calledNames = ({ called }: BeforeView) => {
  const all = wholeCatalogue();
  if (!called) return undefined;
  for (const one of all.page!.about) if (one.role === 'airline') one.called = called;
  return all;
};
/** As long as a plugin's name may be (ManifestCheck.LongestName), with a long word in it. */
export const LONGEST = 'Exampletonianairline Crew Booking Centre';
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
/** Newer versions of the pilot's apps. The core tells of them only while no flight is there. */
export const withApps = (view: BeforeView, updates: Partial<Snapshot>): BeforeView => told(view, { ...updates, flight: null });
const inSim = (view: BeforeView): BeforeView => told(view, { sim: { ...view.snapshot.sim, state: 'running', flightLoaded: true, mainMenu: false } });
/** The airline has the pilot at XEXD, and the aircraft stands at XEXA. */
export const away = (lists: Partial<AirlineLists> = {}): BeforeView => ({ ...inSim(before('vamsysVatsim')), lists: airlineLists({ from: 'XEXD', flights: [flight('XEXC', 'XAMPLE4', '10:40', '0:50', { from: 'XEXD' })], fleet: null, ...lists }) });
/** The pilot came from XEXB, and the aircraft stands at XEXA. */
const wayBack = (lists: Partial<AirlineLists> = {}): BeforeView => ({ ...told(inSim(before('vamsysVatsim', null, { lastFlown: 'XX-AAA' })), { suggestion: { kind: 'wayBack', from: 'XEXA', to: 'XEXB', why: null, bookings: 'notOpen', scenario: 'vamsysVatsim', airline: 'XEA', registration: 'XX-AAA', aircraftType: 'XTWN' } }), lists: airlineLists(lists) });
const signedOut = (view: BeforeView): BeforeView => told(view, { sessions: { ...view.snapshot.sessions, vamsys: 'signedOut' } as Snapshot['sessions'] });
const one = (id: string, status: 'completed' | 'incomplete', from: string | null, to: string | null, startedAt: string) => ({ id, status, from, to, aircraft: 'XTWN', startedAt, onBlocksAt: null, endedAt: null, lastStage: null, ...(from && { scenario: 'vamsysVatsim' }) });
export const recent = [one('r1', 'completed', 'XEXB', 'XEXA', '2026-06-09T18:20:00Z'), one('r2', 'incomplete', 'XEXC', 'XEXB', '2026-06-07T16:05:00Z'), one('r3', 'completed', null, null, '2026-06-02T19:40:00Z'), one('r4', 'completed', 'XEXD', 'XEXC', '2026-05-30T19:40:00Z')] as unknown as NonNullable<Snapshot['recent']>;
export const jumpsTo = (at: JumpseatAt, more: Partial<JumpseatView> = {}, lists?: Partial<AirlineLists>): BeforeView => told(away(lists), { jumpseat: { at, icao: 'XEXA', ...more } });
const none: Partial<AirlineLists> = { readAt: null, flights: [], fleet: null, from: null };
/** wayPoint's own limit at the airline's site, as the core says it. */
export const limited: Partial<AirlineLists> = { at: 'limited', limit: 'wayPoint has read your flights often enough for now. Ask again at 10:05Z.', limitSeconds: 600 };
const wideOpen = { from: 'XEXA', to: 'XEXB', listName: 'Sampleville Airport', listCode: 'XEXB' };

const T = { read: '2026-06-10T10:01:00Z', made: '2026-06-10T09:12:00Z' }, route = { from: 'XEXA', to: 'XEXB' }, another = ['anotherFlight'] as FoundPress[];
const PLACES_READ: Found['places'] = [{ place: 'airline', at: 'read', readAt: T.read }, { place: 'tracker', at: 'read', readAt: T.read }, { place: 'planner', at: 'read', readAt: T.read }];
/** A look has ended, or runs, with what it found. */
export const foundView = (rows: FoundRow[], more: Partial<Found> = {}, lists: Partial<AirlineLists> = { open: wideOpen, from: 'XEXB', fleet: null }, way: Way = 'vamsysVatsim'): BeforeView => ({ ...told(before(way), { now: T.read, found: { places: PLACES_READ, rows, starts: true, ...more } }), lists: airlineLists(lists) });
const blind = (why: ListsAt): Partial<Found> => ({ places: [{ place: 'airline', at: 'notRead', why }] }), made = (to = 'XEXB') => ({ id: 'plan-1', from: 'XEXA', to, madeAt: T.made });
/** Every case the core can find, with its presses as the core gives them. */
export const foundViews = {
  looking: () => foundView([], { since: '2026-06-10T10:00:40Z', until: '2026-06-10T10:02:10Z', places: [{ place: 'airline', at: 'reading' }, { place: 'tracker', at: 'read', readAt: T.read }, { place: 'planner', at: 'waiting' }] }, { at: 'reading', fleet: null }),
  signsIn: () => foundView([], { goesOn: true, since: '2026-06-10T10:00:40Z', places: [{ place: 'airline', at: 'reading', why: 'signedOut' }] }, { at: 'signedOut', fleet: null }),
  proven: () => foundView([{ case: 'planProven', main: 'flyBooking', links: another, ...route, plan: made(), readAt: T.read }]),
  asked: () => foundView([{ case: 'planAsked', main: 'itsPlan', links: ['notItsPlan', 'anotherFlight'], ...route, plan: made(), readAt: T.read }]),
  noPlan: () => foundView([{ case: 'planMissing', main: 'flyBooking', links: another, ...route, readAt: T.read }]),
  otherOne: () => foundView([{ case: 'planMissing', main: 'flyBooking', links: another, ...route, plan: made('XEXC'), readAt: T.read }]),
  planUnread: () => foundView([{ case: 'planUnread', main: 'flyBooking', links: another, ...route, readAt: T.read }], { places: [], starts: false }),
  stays: () => foundView([{ case: 'staysBooked', main: 'openBookings', links: ['flyBooking', 'lookAgain'], ...route, readAt: T.read }], { starts: false }),
  routeUnread: () => foundView([{ case: 'routeUnread', main: 'openBookings', links: ['goOn', 'lookAgain', 'anotherFlight'], readAt: T.read }]),
  flownBefore: () => foundView([{ case: 'flown', main: 'openBookings', links: another, ...route, readAt: T.read, flownAt: '2026-06-09T18:20:00Z' }]),
  tracked: () => foundView([{ case: 'tracked', main: 'flyBooking', links: another, ...route, readAt: T.read }, { case: 'planProven', main: 'flyBooking', links: another, ...route, plan: made(), readAt: T.read }]),
  trackedOther: () => foundView([{ case: 'tracked', main: 'lookAgain', links: another, readAt: T.read }], {}, {}),
  endThere: () => foundView([{ case: 'endInTracker', main: 'lookAgain', links: [], readAt: T.read }], { starts: false }, {}),
  out: () => foundView([{ case: 'signedOut', main: 'signIn', links: ['withoutAirline', 'lookAgain'] }], blind('signedOut'), { at: 'signedOut', fleet: null }),
  unread: () => foundView([{ case: 'unread', main: 'lookAgain', links: ['goOn'] }], blind('noAnswer'), { at: 'noAnswer', fleet: null }),
  unreadLimit: () => foundView([{ case: 'unread', main: 'lookAgain', links: ['goOn'], again: '2026-06-10T10:04:00Z' }], blind('limited'), { ...limited, fleet: null }),
  unreadAsks: () => foundView([{ case: 'unread', main: 'lookAgain', links: ['signIn', 'goOn'] }], blind('robotCheck'), { at: 'robotCheck', fleet: null }),
  unreadNotices: () => foundView([{ case: 'unread', main: 'lookAgain', links: ['goOn'] }], blind('noticesFirst'), { at: 'noticesFirst', notices: 3, fleet: null }),
  unreadOff: () => foundView([{ case: 'unread', main: 'goOn', links: ['openBookings'] }], blind('notInUse'), { at: 'notInUse', off: 'Its plugin does not work.', fleet: null }),
  unreadAlone: () => foundView([{ case: 'unread', main: 'lookAgain', links: [] }], { ...blind('noAnswer'), starts: false }, { at: 'noAnswer' }),
  endOpen: () => foundView([{ case: 'endNotOver', main: 'answerEnd', links: ['endAsItIs'], ...route, flight: 'example-9' }], {}, {}),
} satisfies Record<string, () => BeforeView>;

/** Two airlines at the site, and the one it is at; null: not known. */
export const twoAirlines = (now: 'a1' | 'a2' | null): NonNullable<AirlineLists['airline']> => {
  const list = [{ id: 'a1', name: 'Example Air', prefix: 'XEA', current: now === 'a1' }, { id: 'a2', name: 'Sample Air', prefix: 'XSA', current: now === 'a2' }];
  return { name: list.find((a) => a.current)?.name ?? null, from: 'select', choices: 2, list };
};

/** The cases before Dispatch: the seven of the mock, and those that follow the nearest of them. */
export const caseViews = {
  signedOut: () => signedOut(before('vamsysVatsim', flown)),
  asks: () => ({ ...before('vamsysVatsim', flown), lists: airlineLists({ at: 'robotCheck' }) }),
  notices: () => ({ ...before('vamsysVatsim', flown), lists: airlineLists({ at: 'noticesFirst', notices: 3 }) }),
  noticesWays: () => ({ ...before('vamsysVatsim', flown), lists: airlineLists({ at: 'noticesFirst', notices: 3, airline: twoAirlines('a1') }), open: 'fly.pick.way' }),
  switchedUnlooked: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ airline: { ...twoAirlines('a2'), switch: { at: 'done', name: 'Sample Air', bookingNotLooked: true, left: 'Example Air' } } }) }),
  unsent: () => told(before('vamsysVatsim', flown), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' }),
  unsentElsewhere: () => told(before('vamsysVatsim', flown), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus', unsentReportElsewhere: true }),
  unsentSeveral: () => told(before('vamsysVatsim', flown), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus', unsentReportCount: 5, unsentReportAt: '2026-06-09T18:20:00Z' }),
  // Its tracker is unknown, or its plugin is off.
  unsentOff: () => told(before('vamsysVatsim', flown), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9' }),
  unsentOwn: () => told(before('simbriefVatsim', own), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' }),
  unsentAway: () => told(away(), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus', stillConnected: 'XAMPLE1' }),
  unsentByHand: () => ({ ...told(before('vamsysVatsim'), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' }), lists: airlineLists({ at: 'unreadable', readAt: null, flights: [], fleet: null, from: null }) }),
  otherPlan: () => { const v = before('simbriefVatsim', { ...own, planId: 'p1' }, { plan: { id: 'p2', from: 'XEXA', to: 'XEXC', madeAt: '2026-06-10T09:40:00Z', callsign: 'XAMPLE3', aircraftIcao: 'XTWN', registration: 'XX-AAA', departs: '2026-06-10T11:20:00Z', blockMinutes: 48 }, planLook: { state: 'found', message: null, readAt: '2026-06-10T09:49:00Z' } }); return v; },
  back: () => wayBack(),
  backNone: () => wayBack({ flights: airlineLists().flights.slice(1), fleet: null }),
  backReading: () => wayBack({ ...none, at: 'reading' }),
  backUnsent: () => told(wayBack(), { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' }),
  backJump: () => ({ ...wayBack({ flights: airlineLists().flights.slice(1), fleet: null }), press: 'fly.jumpseat.other' }),
  jump: () => away(),
  jumpTo: () => ({ ...away(), press: 'fly.jumpseat.other' }),
  jumping: () => jumpsTo('working'),
  jumpFailed: () => jumpsTo('notPressed'),
  connected: () => told(before('vamsysVatsim', flown), { stillConnected: 'XAMPLE1' }),
  parked: () => told(before('vamsysVatsim', flown), { stillConnected: 'XAMPLE1', parkedDisconnect: { flightId: 'example-9', client: 'vPilot', callsign: 'XAMPLE1', since: '2026-06-10T09:22:00Z', at: '2026-06-10T09:52:00Z' } }),
  byHand: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'unreadable', readAt: null, flights: [], fleet: null, from: null }) }),
  account: () => before('vamsysVatsim', null, {}, { airline: 'none' as never }),
  accountPlan: () => before('simbriefVatsim', null, {}, { simbrief: 'none' as never }),
  jumpSeveral: () => jumpsTo('several'),
  jumpPage: () => jumpsTo('unknownPage'),
  jumpNoWindow: () => jumpsTo('noWindow'),
  jumpLimit: () => jumpsTo('noWindow', {}, limited),
  noFlights: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ flights: [], fleet: null }) }),
  jumpNoFlights: () => away({ flights: [] }),
  signedOutFlights: () => ({ ...signedOut(before('vamsysVatsim')), lists: airlineLists({ ...none, at: 'signedOut' }), open: 'fly.lists.aircraft' }),
  asksFlights: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ ...none, at: 'robotCheck' }), open: 'fly.lists.aircraft' }),
  limitFlights: () => ({ ...before('vamsysVatsim', flown), lists: airlineLists(limited), open: 'fly.lists.aircraft' }),
  signedOutCraft: () => ({ ...signedOut(before('vamsysVatsim', booked)), lists: airlineLists({ fleet: null }), open: 'fly.pick.craft' }),
  limitCraft: () => ({ ...before('vamsysVatsim', booked), lists: airlineLists({ ...limited, fleet: null }), open: 'fly.pick.craft' }),
  reading: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ ...none, at: 'reading' }), open: 'fly.lists.aircraft' }),
  unknownWay: () => before('vamsysVatsim', null, {}, { featured: 'sampleWay' }),
  same: () => before('simbriefVatsim', { ...own, from: 'XEXA', to: 'XEXA' }),
  recent: () => told(before('vamsysVatsim', flown), { recent }),
} satisfies Record<string, () => BeforeView>;

export const beforeViews = {
  ...caseViews, ...foundViews,
  jumpLongName: () => ({ ...jumpsTo('several'), called: LONGEST }),
  first: () => before('vamsysVatsim'),
  ready: () => before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }),
  craft: () => { const lists = airlineLists(); lists.fleet!.aircraft.push({ registration: 'XX-AAE', typeName: 'XTWN', bookedByAnother: false }); return { ...before('vamsysVatsim', booked, { lastFlown: 'XX-AAC' }), lists, open: 'fly.pick.craft' }; },
  flights: () => ({ ...before('vamsysVatsim'), open: 'fly.lists.aircraft', events: manyEvents(), first: 'now' as const }),
  // Three leave within an hour of now, one of them has left.
  hour: () => ({ ...before('vamsysVatsim'), lists: airlineLists({ flights: [flight('XEXC', 'XAMPLE4', '06:15', '0:40'), flight('XEXB', 'XAMPLE2', '09:40', '0:40'), flight('XEXD', 'XAMPLE9', '10:45', '0:57'), ...airlineLists().flights] }), open: 'fly.lists.aircraft' }),
  ways: () => ({ ...before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }), open: 'fly.pick.way' }),
  noFlight: () => ({ ...before('vamsysVatsim'), where: 'XEXE' }),
  own: () => before('simbriefVatsim', own),
  ownCall: () => before('simbriefVatsim', { ...own, callsign: '' }),
  ownFirst: () => before('simbriefOffline'),
  plan: () => before('simbriefVatsim', { to: 'XEXB', planId: 'p1' }, { plan: { id: 'p1', from: 'XEXA', to: 'XEXB', madeAt: '2026-06-10T09:12:00Z', callsign: 'XAMPLE1', aircraftIcao: 'XTWN', registration: 'XX-AAA', departs: '2026-06-10T10:15:00Z', blockMinutes: 41 }, planLook: { state: 'found', message: null, readAt: '2026-06-10T09:49:00Z' } }),
  free: () => before('justFly'),
  events: () => ({ ...before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }), events: events() }),
  // MSFS is off, so the way to a jumpseat stands beside the link to the events.
  eventsJump: () => { const v = before('vamsysVatsim', flown); return { ...told(v, { sim: { ...v.snapshot.sim, state: 'off', flightLoaded: false } }), events: manyEvents() }; },
  offAirline: () => off(before('vamsysVatsim', flown), ['vamsys']),
  off: () => off(before('vamsysVatsim', { ...booked, registration: 'XX-AAA' }), ['vatsim']),
  device: () => ({ ...before('vamsysVatsim'), device: true as const }),
  apps: () => withApps(before('vamsysVatsim', flown), appsOut(2, 'vamsysVatsim')),
  appsOne: () => withApps(before('vamsysVatsim', flown), appsOut(1, 'vamsysVatsim')),
  appsPhone: () => ({ ...withApps(before('vamsysVatsim', flown), appsOut(2, 'vamsysVatsim')), device: true as const }),
  // As long as the line gets.
  appsThree: () => ({ ...withApps(before('vamsysVatsim', flown), appsOut(3, 'vamsysVatsim')), device: true as const }),
} satisfies Record<string, () => BeforeView>;

/** What the core answers to each read of the page. */
export const beforeGets = (view: BeforeView) => new Proxy({} as Record<string, () => unknown>, { get: (_, url: string) => () => {
  if (url === '/api/airline/lists') return view.lists;
  if (url === '/api/events') return view.events ?? quiet;
  if (url === '/api/setup') return view.setup;
  if (url.startsWith('/api/airports/names')) return Object.fromEntries(Object.entries(PLACES).filter(([code]) => url.includes(code)));
  if (url.startsWith('/api/airports')) return Object.values(PLACES).filter((p) => p.icao.startsWith(new URL(url, 'http://x.test').searchParams.get('q')!.toUpperCase()));
  if (url.startsWith('/api/simbrief/profiles')) return { state: 'ready', listed: [{ id: 'l1', name: 'Example Twinjet, long range' }], saved: [{ id: 's1', name: 'My twinjet' }], remembered: null, readAt: '2026-06-10T09:49:00Z' };
  return undefined;
} });
