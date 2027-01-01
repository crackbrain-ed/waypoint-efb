// The flight as the page is given it in each stage, by the scenes of the gallery and their views: what the core says, and whether the core is lost.
import type { EventsView } from '../events.ts';
import type { AirportPlace, AltimeterSetting, AtcRow, AtcSpan, EndQuestion, GroundPart, Snapshot, Value } from '../state.ts';
import { airportViews } from './airportViews.ts';
import { awayViews } from './awayViews.ts';
import { quiet } from './beforeViews.ts';
import { calling, emergencyViews } from './emergencyViews.ts';
import { parked } from './debriefViews.ts';
import { dispatchViews } from './dispatchViews.ts';
import { carriedViews } from './carriedViews.ts';
import { flightEvents } from './eventsViews.ts';
import { footViews, type Modes } from './footViews.ts';
import { missingViews } from './missingViews.ts';
import { goingViews } from './goingViews.ts';
import { load } from './snapshots.ts';
import { startingViews } from './startingViews.ts';
export { calling };

function pause(s: Snapshot): Snapshot {
  s.sim.state = 'paused';
  // Read 2 minutes and a half ago.
  s.sim.since = s.sim.lastSampleAt = new Date(Date.parse(s.now) - 150000).toISOString();
  for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') Object.assign(v, { state: 'stale', at: s.sim.lastSampleAt });
  return s;
}
function offRoute(s: Snapshot): Snapshot {
  s.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' };
  return s;
}
/** Landed with a G, which the example flight does not have. */
function landed(s: Snapshot): Snapshot {
  Object.assign(s.flight!.figures.touchdown!, { g: 1.24, word: 'good', gReason: null, limit: { g: 1.75, source: 'Example', quality: 'general', general: true } });
  return s;
}
/** The aircraft has just reached the turbulence. */
function rough(s: Snapshot): Snapshot {
  s.flight!.warning = { kind: 'turbulence', near: 'XAAAE', fromNm: -4, toNm: 16, text: 'Severe turbulence' };
  return s;
}
/** What the altimeter is set to, as the core tells it. */
export function setting(s: Snapshot, a: Partial<AltimeterSetting>): Snapshot {
  s.flight!.altimeter = { hpa: 1013, kind: 'qnh', wrong: null, qnhHpa: 1013, qnhInHg: null, ...a };
  return s;
}
/** Back in the climb from the approach: the core moves the climb to the end of its stages. */
export function around(s: Snapshot): Snapshot {
  s.stage.id = 'climb';
  s.flight!.stages = [...s.flight!.stages.filter((e) => e.id !== 'climb'), { id: 'climb', at: s.now, repeat: true }];
  s.flight!.goArounds = [s.now];
  Object.assign(s.values!.verticalSpeed!, { value: 2100 });
  return s;
}
const station = (callsign: string, name: string, frequency: string, distanceNm: number | null = null, minutes: number | null = null): AtcRow => ({ callsign, name, frequency, distanceNm, minutes, atArrival: callsign.startsWith('XEXB') });
const span = (kind: AtcSpan['kind'], fromNm: number, toNm: number, of?: AtcRow): AtcSpan => ({ kind, fromNm, toNm, here: fromNm === 0, callsign: of?.callsign ?? null, name: of?.name ?? null, frequency: of?.frequency ?? null });
export const control = station('XEXC_CTR', 'Example Control', '126.700');
/** Invented stations on the route: Control where the aircraft is, then nobody, then the arrival's Approach and Tower. `far`: so many miles of Control. */
export function stations(s: Snapshot, far = 0.42): Snapshot {
  const toGo = (s.flight!.place as { toGoNm: number }).toGoNm, at = (share: number) => Math.round(toGo * share * 10) / 10;
  const approach = station('XEXB_APP', 'XEXB Approach', '124.200', at(0.65), 9), tower = station('XEXB_TWR', 'XEXB Tower', '122.100', at(0.93), 14);
  s.flight!.atc = { state: 'ok', why: null, hereKnown: true, here: [control], next: [approach, tower], nearUnplaced: [], spans: [
    span('station', 0, at(far), control), span('noneSeen', at(far), at(0.65)), span('station', at(0.65), toGo, approach), span('station', at(0.93), toGo, tower),
  ] };
  return s;
}
/** Every station of the pinned answers has an invented name. */
const only = (s: Snapshot): Snapshot => {
  const toGo = (s.flight!.place as { toGoNm?: number } | null)?.toGoNm ?? 0;
  s.flight!.atc = { state: 'ok', why: null, hereKnown: true, here: [control], next: [], nearUnplaced: [], spans: toGo > 0 ? [span('station', 0, toGo, control)] : [] };
  return s;
};
const online = () => stations(load('vatsim-cruise'));
export function droppedOut(s: Snapshot): Snapshot {
  const since = new Date(Date.parse(s.now) - 60000).toISOString();
  Object.assign(s.flight!, { offSince: since, canStepAway: undefined, away: { ...load('vatsim-away' as Parameters<typeof load>[0]).flight!.away!, since, callsign: 'XAMPLE1', type: 'XTWN', unasked: true, ifGone: 'files', fileByHand: false } });
  Object.assign(s.flight!.network!, { state: 'notConnected', canTrack: undefined });
  return s;
}
/** Out of Control's sector, and before the next one. */
function between(s: Snapshot): Snapshot {
  const { spans, next } = s.flight!.atc!, rest = spans.slice(2);
  Object.assign(s.flight!.atc!, { here: [], next, spans: [span('noneSeen', 0, rest[0].fromNm), ...rest] });
  return s;
}
/** The network's data can't be read. */
function unseen(s: Snapshot): Snapshot {
  Object.assign(s.flight!.network!, { state: 'unknown', why: 'No connection to VATSIM.', canTrack: undefined });
  s.flight!.atc = { state: 'cantTell', why: 'No connection to VATSIM.', hereKnown: false, here: [], next: [], nearUnplaced: [], spans: [] };
  return s;
}
/** One is online near the aircraft, and where its sector lies is not on the map. */
function unplaced(s: Snapshot): Snapshot {
  Object.assign(s.flight!.atc!, { state: 'none', here: [], next: [], nearUnplaced: ['XEXD_CTR'], spans: [{ ...s.flight!.atc!.spans[1], fromNm: 0, here: true, kind: 'unknown' }] });
  return s;
}
function astray(s: Snapshot): Snapshot {
  Object.assign(s.flight!.atc!, { state: 'cantTell', why: 'You are more than 50 NM from the planned route.', here: [], next: [], spans: [] });
  return offRoute(s);
}
/** The departure has a Ground and a Tower. */
function grounded(s: Snapshot): Snapshot {
  s.flight!.network!.departure.online = [{ name: 'XEXA Tower', frequency: '120.500' }, { name: 'XEXA Ground', frequency: '121.900' }];
  return s;
}
/** Just off blocks, with the handling at work. */
function pushed(s: Snapshot): Snapshot {
  s.now = s.flight!.figures.offBlocksAt!;
  s.flight!.ground = { part: 'pushback', since: s.now, from: 'handling' };
  return s;
}
/** Off blocks from Parking 25, and on that place now. */
function left(s: Snapshot, kind: AirportPlace['kind'], name: string | null, part: GroundPart['part'], airport = 'XEXA'): Snapshot {
  s.flight!.keptPlaces = [{ stage: 'taxiOut', at: s.flight!.figures.offBlocksAt, name: 'Parking 25', airport: 'XEXA', rollBegan: null }];
  s.flight!.airportPlace = { kind, name, airport };
  s.flight!.ground = { ...(s.flight!.ground ?? { since: null, from: 'movement' }), part };
  return s;
}
/** Parked at another airport than planned, with the question of its end. */
export function elsewhere(more: Partial<EndQuestion> = {}): Snapshot {
  const s = landed(only(load('vatsim-taxi-in'))), f = s.flight!, at = f.figures.onBlocksAt = new Date(Date.parse(f.figures.landedAt!) + 5 * 60000).toISOString();
  s.now = new Date(Date.parse(at) + 60000).toISOString();
  s.stage.id = 'onStand';
  f.stages = [...f.stages, { id: 'onStand', at, repeat: false }];
  Object.assign(f, { staysOpen: 'Parked at XEXC, not XEXB.', keptPlaces: [{ stage: 'onStand', at, name: null, airport: 'XEXC', rollBegan: null }], endQuestion: { why: 'diverted', asksReport: true, later: false, landed: 'XEXC', planned: 'XEXB', tracker: 'Pegasus', client: 'vPilot', connected: true, canDisconnect: true, ...more } satisfies EndQuestion });
  return s;
}
/** A flight that began by itself, so nobody said where to, and is still at the stand, while the report of the one before was not seen as sent. */
function besideLast(s: Snapshot): Snapshot {
  s.flight!.start = null;
  s.flight!.values!.destination = { value: null, source: null, reason: null };
  s.flight!.weather!.arrival = null;
  s.stage.id = 'prepare';
  return Object.assign(s, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' });
}
const onStand = (s: Snapshot): Snapshot => { s.flight!.airportPlace = { kind: 'stand', name: 'Parking 25', airport: 'XEXA' }; return s; };
/** Its take-offs were rejected so many minutes ago, the last one a moment ago where nothing is said. */
export const rejected = (s: Snapshot, ...ago: number[]): Snapshot => { const at = (ago.length ? ago : [0]).map((m) => new Date(Date.parse(s.now) - m * 60000).toISOString()); Object.assign(s.flight!, { rejected: { began: null, ended: at.at(-1) }, rejections: at, ...(ago.at(-1) ? {} : { quiet: true, afterRejected: true }) }); return s; };
/** Off blocks from Parking 25, a rejected take-off, and at a stand again. */
export function returned(s: Snapshot): Snapshot {
  const ago = (m: number) => new Date(Date.parse(s.now) - m * 60000).toISOString(), stand = (stage: 'taxiOut' | 'prepare', m: number, name: string) => ({ stage, at: ago(m), name, airport: 'XEXA', rollBegan: null });
  s.flight!.figures.offBlocksAt = ago(24);
  s.flight!.keptPlaces = [stand('taxiOut', 24, 'Parking 25'), stand('prepare', 1, 'Parking 12')];
  s.flight!.airportPlace = { kind: 'stand', name: 'Parking 12', airport: 'XEXA' };
  return rejected(s, 9);
}
/** The same flight with its plan made in pounds, in whole figures there; the core's own sentence is in them too. */
export function inPounds(s: Snapshot): Snapshot {
  const kg = (lb: number) => lb * 0.45359237, { plan, loading, place, brief } = s.flight!;
  if (plan) Object.assign(plan, { converted: true, blockFuelKg: kg(14320), takeoffFuelKg: kg(13890), landingFuelKg: kg(7490), tripFuelKg: kg(6400) });
  if (loading) Object.assign(loading, { fuelPlanKg: kg(14320), ...(loading.fuelNowKg != null && { fuelNowKg: kg(11796.4) }) });
  if (place && 'planFuelHereKg' in place) Object.assign(place, { planFuelHereKg: kg(11900) });
  if (brief) s.flight!.brief = JSON.parse(JSON.stringify(brief).replace(/[\d,]+ kg/g, '7,490 lb'));
  return s;
}
/** Fuelled and still boarding, eight minutes after the plan's off blocks. */
function late(s: Snapshot): Snapshot {
  s.now = new Date(Date.parse(s.flight!.plan!.times.offBlocks!) + 8 * 60000).toISOString();
  // So late the core asks the forecast for a later landing.
  const told = s.flight!.weather!.arrival!.atLanding!;
  told.for = new Date(Date.parse(told.for) + 8 * 60000).toISOString();
  Object.assign(s.flight!.loading!, { refuel: { state: 'done', words: 'Done' }, fuelNowKg: s.flight!.loading!.fuelPlanKg });
  return s;
}
/** Nothing called yet, while the loading app gets the aircraft ready. */
function waiting(s: Snapshot): Snapshot {
  const item = { state: 'notYet', words: 'Not yet' } as const;
  Object.assign(s.flight!.loading!, { boarding: item, refuel: item, boarded: null, fuelNowKg: null, cargoPercent: null, any2Gsx: { answering: true, phase: 'Preparation' }, preparing: true });
  return s;
}
const called = (s: Snapshot): Snapshot => { s.flight!.loading!.pushback = 'called'; return s; };
const unloaded = (s: Snapshot): Snapshot => { Object.assign(s.flight!.loading!, { boarded: null, fuelNowKg: null, cargoPercent: null }); return s; };
/** At the stand: the departure's Tower first, and Control soon after the take-off, so that the next sector is in the picture. */
function leaving(s: Snapshot): Snapshot {
  const toGo = (s.flight!.place as { toGoNm: number }).toGoNm, at = Math.round(toGo * 0.2 * 10) / 10, tower = station('XEXA_TWR', 'XEXA Tower', '120.500');
  s.flight!.atc = { state: 'ok', why: null, hereKnown: true, here: [], next: [{ ...control, distanceNm: at, minutes: null }], nearUnplaced: [], spans: [span('station', 0, at, tower), span('station', at, toGo, control)] };
  return grounded(s);
}
const out = () => setting(grounded(stations(load('vatsim-taxi-out'))), {});
/** What the core says, whether it is lost, and how the pilot has the weather of each airport told. */
type Views = Record<string, () => [Snapshot, boolean, Modes?]>;
export const stageViews = {
  cruise: {
    flying: () => [online(), false], paused: () => [pause(online()), false], lost: () => [online(), true],
    offroute: () => [offRoute(only(load('vatsim-cruise'))), false], free: () => [load('cruise'), false], pounds: () => [inPounds(online()), false],
  },
  stages: {
    stand: () => [onStand(load('plan-loading')), false], late: () => [late(load('plan-loading')), false],
    // All loaded: with its values, and with nothing read of them.
    loaded: () => [load('plan-ready'), false], unread: () => [unloaded(load('plan-ready')), false],
    preparing: () => [waiting(load('plan-loading')), false], called: () => [called(load('plan-ready')), false],
    taxiOut: () => [left(out(), 'taxiway', 'Taxiway J', 'taxiOut'), false], along: () => { const s = left(out(), 'taxiway', 'Taxiway B', 'taxiOut'); Object.assign(s.flight!.ground!, { way: 0.62, runway: 'Runway 34' }); return [s, false]; },
    climb: () => [stations(load('vatsim-climb')), false],
    pushback: () => [pushed(out()), false], tug: () => [left(out(), 'none', null, 'pushback'), false],
    linedUp: () => { const s = left(out(), 'runway', 'Runway 16', 'linedUp'); s.flight!.ground!.runway = 'Runway 16'; s.values.groundSpeed!.value = 0; return [s, false]; }, rejected: () => [rejected(left(out(), 'runway', 'Runway 16', 'taxiOut')), false],
    again: () => { const s = rejected(left(out(), 'runway', 'Runway 16', 'linedUp'), 14, 6); s.flight!.ground!.runway = 'Runway 16'; s.flight!.figures.offBlocksAt = s.flight!.keptPlaces![0].at = new Date(Date.parse(s.now) - 25 * 60000).toISOString(); s.values.groundSpeed!.value = 0; return [s, false]; },
    returned: () => [returned(load('plan-ready')), false],
    descent: () => [stations(load('vatsim-descent')), false], approach: () => [only(load('vatsim-approach')), false], taxiIn: () => [left(landed(only(load('vatsim-taxi-in'))), 'taxiway', 'Taxiway H', 'taxiIn', 'XEXB'), false],
    warned: () => [rough(stations(load('vatsim-descent'))), false],
    altimeter: () => [setting(stations(load('vatsim-climb')), { wrong: 'setStandard' }), false],
    // The longest words beside a small level.
    inches: () => [setting(stations(load('vatsim-cruise')), { hpa: 1010.8, wrong: 'setStandard', qnhHpa: 1011, qnhInHg: 29.85 }), false],
    around: () => [around(setting(only(load('vatsim-approach')), {})), false],
    pounds: () => [inPounds(load('plan-loading')), false],
  },
  dispatch: dispatchViews, starting: startingViews, carried: carriedViews(online),
  // Who is online, and what comes from there.
  atc: {
    call: () => [calling(online()), false], dropped: () => [droppedOut(online()), false], offline: () => [load('plan-cruise'), false], between: () => [between(online()), false],
    unseen: () => [unseen(online()), false], stand: () => [leaving(load('vatsim-ready')), false],
    unplaced: () => [unplaced(online()), false], offroute: () => [astray(online()), false],
  },
  missing: missingViews(online),
  away: awayViews, emergency: emergencyViews, going: goingViews,
  ending: { asked: () => [elsewhere(), false], noReport: () => [elsewhere({ asksReport: false, tracker: undefined }), false], folded: () => [elsewhere({ later: true }), false], unsaved: () => { const s = elsewhere(); s.recorder = { ...s.recorder, state: 'failed' }; return [s, false]; }, parked: () => [parked(elsewhere()), false], lastReport: () => [besideLast(load('taxi-out')), false] },
  light: Object.fromEntries((['sunset', 'sunrise', 'night', 'snow', 'fog', 'storms', 'old'] as const).map((name) => [name, () => [airportViews[name](), false]])),
  // The airports, with the invented stations on the way.
  foot: Object.fromEntries((Object.keys(footViews) as (keyof typeof footViews)[]).map((name) => [name, () => { const [s, ...more] = (footViews as Views)[name](); return [s.flight!.atc && s.flight!.network ? stations(s) : s, ...more]; }])),
} satisfies Record<string, Views>;

/** The scenes with an event at each airport. The others have none, so that both are kept. */
const WITH_EVENTS = ['cruise', 'stages', 'dispatch'];
/** What the core holds of the events in a scene, by the clock of its flight. */
export const eventsOf = (scene: string, s: Snapshot): EventsView => ({ ...(WITH_EVENTS.includes(scene) ? flightEvents() : quiet), now: s.now });
