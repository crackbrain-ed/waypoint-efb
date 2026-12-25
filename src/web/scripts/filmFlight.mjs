// The flight of the film at the top of the website: Sofia to Amsterdam, by an airline and a callsign that do not exist. The pages are those of the
// example flight (src/testing); what they say is changed here, in the copy they are given, so nothing the tests read is touched.
import { pageViews } from '../src/testing/pageViews.ts';
import { load, loadSetup } from '../src/testing/snapshots.ts';
import { alone } from '../src/testing/startingViews.ts';

export const FLIGHT = { from: 'LBSF', to: 'EHAM', alternate: 'EDDL', callsign: 'XKW417', type: 'A320', registration: 'XX-KWA', airline: 'Kitewing Air', offBlocks: '10:03', level: 360, passengers: 142 };
/** The radio beacons and points between the two, with where they stand, and the two airports. Not for real navigation. */
const FIXES = [['LBSF', 42.695, 23.408], ['NIS', 43.347, 21.827], ['BABIT', 46.15, 19.9], ['SNU', 47.875, 16.288], ['LNZ', 48.23, 14.103], ['RDG', 49.04, 12.526], ['WRB', 51.506, 9.111], ['RKN', 52.133, 6.764], ['ARTIP', 52.511, 5.569], ['EHAM', 52.308, 4.764]];
export const ROUTE = FIXES.slice(1, -1).map(([ident]) => ident);

const RAD = Math.PI / 180, DAY = '2026-01-10T';
function miles([, a, b], [, c, d]) { return 3440.065 * Math.acos(Math.min(1, Math.sin(a * RAD) * Math.sin(c * RAD) + Math.cos(a * RAD) * Math.cos(c * RAD) * Math.cos((b - d) * RAD))); }
const flown = FIXES.reduce((all, f, i) => [...all, i ? all[i - 1] + miles(FIXES[i - 1], f) : 0], []), whole = flown.at(-1);
/** Where a mile of the way lies. */
function at(nm) { const i = Math.max(1, flown.findIndex((d) => d >= nm)), k = (nm - flown[i - 1]) / (flown[i] - flown[i - 1]); return [1, 2].map((n) => FIXES[i - 1][n] + (FIXES[i][n] - FIXES[i - 1][n]) * k); }
const time = (clock) => `${DAY}${clock}:00+00:00`, TAKE_OFF = 10 * 60 + 14, TOC = 118, TOD = whole - 121;
/** Minutes from take-off at a mile: slower in the climb and on the way down. */
const minutes = (nm) => (nm <= TOC ? nm / 5.6 : nm <= TOD ? TOC / 5.6 + (nm - TOC) / 7.35 : TOC / 5.6 + (TOD - TOC) / 7.35 + (nm - TOD) / 5.1);
const clock = (m) => `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(Math.round(m % 60)).padStart(2, '0')}`, when = (nm) => time(clock(Math.floor(TAKE_OFF + minutes(nm))));
const height = (nm) => Math.round(Math.min(36000, nm / TOC * 36000, (whole - nm) / 121 * 36000) / 100) * 100;

/** The codes and names of the example, in every word the pages are told. */
const WORDS = [['XEXA', FLIGHT.from], ['XEXB', FLIGHT.to], ['XEXC', FLIGHT.alternate], ['XAMPLE1', FLIGHT.callsign], ['XTWN', FLIGHT.type], ['Example Air', FLIGHT.airline], ['Exampleton Airport', 'Sofia Airport'], ['Exampleton', 'Sofia'], ['Sampleville Airport', 'Schiphol Airport'], ['Sampleville', 'Amsterdam'],
  ['XX-AAA', FLIGHT.registration], ['2026-06-', '2026-01-'], ['Example Control', 'Rhein Radar'], ['LBSF Tower', 'Sofia Tower'], ['LBSF Approach', 'Sofia Approach'], ['EHAM Approach', 'Schiphol Approach'], ['EHAM Tower', 'Schiphol Tower'], ['124.200', '121.200'], ['122.100', '118.100'], ['126.700', '132.330']];
const renamed = (value) => JSON.parse(WORDS.reduce((text, [is, put]) => text.replaceAll(is, put), JSON.stringify(value)));

/** One flight all the way: every page says the same of it. */
function flight(told, now) {
  const s = renamed(told), f = s.flight;
  if (now) s.now = now;
  if (!f) return s;
  // Every page names the flight's invented airline in its head, as the first one does.
  s.source = 'real'; s.lists = { ...s.lists, airline: { ...s.lists?.airline, name: FLIGHT.airline } }; f.start.scenario = 'vamsysVatsim';
  for (const [key, value] of Object.entries({ callsign: FLIGHT.callsign, registration: FLIGHT.registration, departureTime: time(FLIGHT.offBlocks), network: 'vatsim', aircraftType: FLIGHT.type })) if (f.values?.[key]) Object.assign(f.values[key], { value, source: 'pilot', reason: null });
  f.asks = f.asks?.filter((a) => a.state !== 'waiting');
  if (f.plan) Object.assign(f.plan, { registration: FLIGHT.registration, initialAltitudeFt: 36000, paxCount: FLIGHT.passengers, blockFuelKg: 8600, takeoffFuelKg: 8400, landingFuelKg: 2700, originRunway: '27', destinationRunway: '18R',
    times: { offBlocks: time(FLIGHT.offBlocks), takeOff: when(0), topOfClimb: when(TOC), topOfDescent: when(TOD), landing: when(whole), onBlocks: time(clock(TAKE_OFF + minutes(whole) + 7)) },
    fixes: [...FIXES.slice(1, -1).map(([ident, lat, lon], i) => ({ ident, lat, lon, nm: flown[i + 1] })), ...[['TOC', TOC], ['TOD', TOD]].map(([ident, nm]) => ({ ident, lat: at(nm)[0], lon: at(nm)[1], nm }))].sort((a, b) => a.nm - b.nm).map(({ nm, ...fix }) => ({ ...fix, altitudeFt: height(nm), minutesFromTakeOff: minutes(nm) })) });
  for (const [side, runway, zone] of [['departure', '27', 120], ['arrival', '18R', 60]]) {
    const n = f.network?.[side], w = f.weather?.[side];
    if (n) { n.plannedRunway &&= runway; for (const key of ['landing', 'departure']) if (n.atis?.[key]?.length) n.atis[key] = [runway]; }
    if (w) { w.zone = zone; w.at = now ?? s.now; if (w.report) { Object.assign(w.report, { weather: [], clouds: [{ cover: 'SCT', baseFt: 3500, kind: null }], windFromDeg: side === 'arrival' ? 210 : 270, windKt: 9, gustKt: null, qnhHpa: 1019 }); Object.assign(w, { acrossKt: side === 'arrival' ? 4 : 0, acrossGustKt: null }); } delete w.atLanding; }
  }
  return s;
}
/** In cruise over Germany, `toGo` miles before Amsterdam, with nothing to worry about. */
function cruising(toGo) {
  const held = pageViews.cruise.flying(), done = whole - toGo, m = TAKE_OFF + minutes(done), now = time(clock(Math.floor(m))), s = flight(held.told, now), f = s.flight, next = FIXES.map(([ident], i) => ({ ident, distanceNm: flown[i] - done, altitudeFt: height(flown[i]) })).filter((x) => x.distanceNm > 0);
  const all = [...next, { ident: 'TOD', distanceNm: TOD - done, altitudeFt: 36000 }].sort((a, b) => a.distanceNm - b.distanceNm).map((x) => ({ ...x, minutes: x.distanceNm / 7.35 }));
  Object.assign(f.place, { next: all[0], upcoming: all.slice(0, 3), lastIdent: FLIGHT.to, toGoNm: toGo, toGoMinutes: minutes(whole) - minutes(done), landingAbout: when(whole), todNm: TOD - done, todMinutes: (TOD - done) / 7.35, todAbout: when(TOD), plannedLevelFt: 36000, planFuelHereKg: 4900 });
  const v = s.values, put = (key, value) => { v[key].value = value; };
  for (const one of Object.values(v)) one.at &&= now;
  for (const key of ['pressureAltitude', 'altitude']) put(key, 36000);
  put('heightAboveGround', 34800); put('indicatedSpeed', 262); put('mach', null); put('groundSpeed', 438); put('heading', 312); put('windFrom', 268); put('windSpeed', 34); put('fuel', 4880); put('simTime', now);
  s.sim.lastSampleAt = now;
  f.stages = f.stages.map((e) => ({ ...e, at: { taxiOut: time(FLIGHT.offBlocks), climb: when(0), cruise: when(TOC) }[e.id] ?? e.at }));
  Object.assign(f.figures, { offBlocksAt: time(FLIGHT.offBlocks), takeOffAt: when(0), distanceNm: done });
  f.profile.points = Array.from({ length: 60 }, (_, i) => { const nm = done * i / 59; return { at: when(nm), heightFt: height(nm), altitudeFt: height(nm), pressureAltitudeFt: height(nm), onGround: !i }; });
  f.warning = null; Object.assign(f.sector, { warnings: [], winds: all.slice(0, 3).map(({ ident }) => ({ ident, fromDeg: 268, kt: 34 })) });
  // Rhein where it is, then Schiphol's Approach and Tower.
  const { here, spans, next: later } = f.atc; Object.assign(here[0], { callsign: 'EDUU_CTR' });
  const from = [0, toGo - 62, toGo - 11]; f.atc.spans = spans.filter((x) => x.kind === 'station').map((x, i) => ({ ...x, fromNm: from[i], toNm: i ? toGo : from[1] }));
  later.forEach((x, i) => Object.assign(x, { distanceNm: from[i + 1], minutes: Math.round(from[i + 1] / 6.9) }));
  return { ...held, told: s };
}

const network = () => ({ ...structuredClone(pageViews.dispatch.filed().told.flight.network), state: 'notConnected' });
const nothingFiled = (n) => ({ ...n, filing: { ...n.filing, state: 'none', filedAt: null, seenAt: null, callsign: null, differences: [] } });
const seconds = (s, n) => { const a = s.flight.asks.find((x) => x.state === 'current').activity; s.now = new Date(Date.parse(a.since) + n * 1000).toISOString(); return s; };
const page = (told) => ({ told: flight(told), until: '.wl-line', keeps: { 'wl-weather-from': 'brief', 'wl-weather-to': 'brief' } });
const planned = () => { const s = alone(load('starting-tools')); delete s.flight.starting; for (const t of s.tools) t.state = 'notRunning'; s.flight.network = nothingFiled(network()); return s; };

/** `small`: on a phone who is online would push the line of the page down, so there it is not read. */
function ready(small) {
  const held = pageViews.before.ready(), earlier = (value) => JSON.parse(JSON.stringify(renamed(value)).replace(/T09:(50|49|48):00/g, (_, m) => `T09:${m - 10}:00`));
  const answers = earlier(held.answers), lists = answers['airline/'], told = earlier(held.told);
  if (small) answers.events = 'gone';
  Object.assign(lists.flights[0], { duration: '2:36' });
  Object.assign(lists.fleet.figures, { passengers: String(FLIGHT.passengers), level: String(FLIGHT.level), alternate: FLIGHT.alternate });
  const spot = { LBSF: [42.695, 23.408], EHAM: [52.308, 4.764], EDDL: [51.289, 6.767] };
  for (const value of Object.values(answers)) for (const p of Object.values(value ?? {})) if (p && spot[p.icao]) [p.lat, p.lon] = spot[p.icao];
  return { ...held, told, answers };
}
/** The pages of the film, in their order. */
export const PAGES = {
  ready,
  book: () => { const s = load('vamsys-window-setting'); s.flight.network = nothingFiled(network()); return page(seconds(s, 3)); },
  plan: () => { const s = load('vamsys-window-booked'); s.flight.network = nothingFiled(network()); return page(seconds(s, 4)); },
  file: () => { const s = planned(), filing = load('vatsim-file-working').flight.asks.find((a) => a.state === 'current'); s.flight.asks = [...s.flight.asks.filter((a) => a.id !== filing.id), filing]; return page(seconds(s, 3)); },
  start: () => { const s = alone(load('starting-tools')), n = network(); s.flight.network = { ...n, filing: { ...n.filing, state: 'seen', differences: [] } }; return page(s); },
  connect: () => {
    const s = alone(load('starting-tools')), n = network(), sent = load('vatsim-connect-sent').flight.asks.find((a) => a.id === 'connect');
    for (const x of [...s.flight.starting.tools, ...s.tools]) if (['starting', 'waiting'].includes(x.state)) x.state = 'running';
    Object.assign(s.flight.starting, { live: false, up: 4 });
    s.flight.network = { ...n, filing: { ...n.filing, state: 'seen', differences: [] } };
    s.flight.asks = [...s.flight.asks.filter((a) => a.state !== 'waiting'), sent];
    // The aircraft is loaded and stands there; how long until it leaves counts from the same time the forms were done by hand.
    seconds(s, 3); s.now = time('09:50');
    return page(s);
  },
  cruise: () => cruising(372),
};
export const setup = (held) => ({ ...renamed(held.answers?.setup ?? loadSetup('done')), callMe: null });
