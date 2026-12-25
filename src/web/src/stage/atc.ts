// ATC beside the numbers: the station to call now and the one after it, who else is online, and a controller's call. Where a station's sector
// lies is worked out from its outline on the map, so such a one is "likely" and never sure. The stations of an airport are its own.
import { screenStage } from '../flightScreen.ts';
import type { AtcMessage, AtcRow, Snapshot } from '../state.ts';
import { formatNumber, formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { from, measured, row, type StageList, type StageRow } from './more.ts';
import { readText } from './old.ts';
import type { StageSentence } from './sentence.ts';
import type { Page, StageValue } from './values.ts';

export type StationKind = 'delivery' | 'ground' | 'tower' | 'approach' | 'control';
const endings = new Map<string, StationKind>([['DEL', 'delivery'], ['GND', 'ground'], ['TWR', 'tower'], ['APP', 'approach'], ['DEP', 'approach'], ['CTR', 'control'], ['FSS', 'control']]);
/** By the end of the callsign, as the core reads it. Any other end has no kind. */
export function stationKind(callsign: string): StationKind | undefined {
  const at = callsign.lastIndexOf('_');
  return at < 0 ? undefined : endings.get(callsign.slice(at + 1));
}
/** The core sends an airport's station under the name it makes of its kind, "XEXA Tower", and any other under its callsign. */
const called = new Map<string, StationKind>([['Delivery', 'delivery'], ['Ground', 'ground'], ['Tower', 'tower'], ['Approach', 'approach'], ['Departure', 'approach']]);
const kindAt = (icao: string | null | undefined, name: string): StationKind | undefined =>
  (icao && name.startsWith(`${icao} `) ? called.get(name.slice(icao.length + 1)) : undefined) ?? stationKind(name);
/** The sign before a station's name. */
export const stationSign: Record<StationKind, string> = { delivery: 'clipboard', ground: 'stage-taxi-out', tower: 'tower', approach: 'atc-approach', control: 'atc-control' };

/** What is told of who is online is of now: the core itself says when its reading is too old. */
export const fresh = (s: Snapshot): boolean => ['online', 'notConnected'].includes(live.online(s)!);
/** Nobody seen is only said where nothing is in doubt: a station near the aircraft that can't be placed may be the one here. */
export const nobodyMissed = (s: Snapshot, page: Page): boolean => !page.lost && fresh(s) && !live.atcUnplaced(s)?.length;
const flownOnline = (s: Snapshot): boolean => { const on = live.flownOn(s)?.value; return !!on && on !== 'offline'; };

interface Station { wire: 'atc.here' | 'atc.next' | 'txi.freq'; name: string; frequency: string; kind?: StationKind; /** Beside its name, and in the list. */ note: string | null }
const minutes = (r: AtcRow) => (r.minutes !== null ? `likely in ${Math.max(1, Math.round(r.minutes))} min` : r.distanceNm !== null ? `likely in ${formatNumber(r.distanceNm)} nm` : 'likely next');
const placed = (wire: 'atc.here' | 'atc.next') => (r: AtcRow): Station => ({ wire, name: r.name ?? r.callsign, frequency: r.frequency, kind: stationKind(r.callsign), note: wire === 'atc.here' ? 'likely' : minutes(r) });

const ends = { prepare: 'from', taxiOut: 'from', cruise: 'to', descent: 'to', approach: 'to', taxiIn: 'to' } as const;
/** There the airport's own stations are the ones to call. */
const AT_AIRPORT = ['prepare', 'taxiOut', 'approach', 'taxiIn'];

function stationsOf(s: Snapshot) {
  const stage = screenStage(s), end = (ends as Partial<Record<string, 'from' | 'to'>>)[stage] ?? null, own = AT_AIRPORT.includes(stage);
  const airport = end === 'from' ? live.networkFrom(s) : end === 'to' ? live.networkTo(s) : null, online = end === 'from' ? live.stationsFrom(s) : end === 'to' ? live.stationsTo(s) : undefined;
  const known = fresh(s), here = known ? (live.atcHere(s) ?? []).map(placed('atc.here')) : [], next = known ? (live.atcNext(s) ?? []).map(placed('atc.next')) : [];
  const there = known ? (online ?? []).map((o): Station => ({ wire: 'txi.freq', name: o.name, frequency: o.frequency, kind: kindAt(airport?.icao, o.name), note: end === 'to' && stage !== 'taxiIn' ? 'at arrival' : null })) : [];
  // On the ground its Ground is the one to call, and Tower comes after it.
  const ground = own && stage !== 'approach' ? there.find((x) => x.kind === 'ground') : undefined, tower = ground && there.find((x) => x.kind === 'tower');
  const first: Station[] = ground ? [ground, ...(tower ? [{ ...tower, note: 'next' }] : [])] : [];
  // One frequency stands once, under what matters most: here, then next, then at the airport.
  const all = [...first, ...here, ...next, ...there].filter((x, i, list) => list.findIndex((y) => y.frequency === x.frequency) === i);
  const main = ground ?? here[0] ?? (own ? there[0] : undefined) ?? null, after = all.find((x) => x !== main && x.frequency !== main?.frequency && (x.wire === 'atc.next' || (own && x.wire === 'txi.freq'))) ?? null;
  return { all, main, after, airport, online, own };
}

/** What the aircraft is in by the route's spans: nobody was seen there, or nothing is known of it. */
const inNobodys = (s: Snapshot): boolean => { const at = live.atcSpans(s)?.find((x) => x.here || x.fromNm <= 0); return !at || at.kind === 'noneSeen'; };
const aheadIsEmpty = (s: Snapshot, page: Page) => nobodyMissed(s, page) && live.atc(s) === 'none' && (live.atcSpans(s) ?? []).every((x) => x.kind === 'noneSeen');

/** What stands in place of a frequency. Nothing is said of ATC that is not known. */
function instead(s: Snapshot, page: Page, { airport, online, own }: ReturnType<typeof stationsOf>): { wire: 'atc.here' | 'atc.none'; sign: string } {
  const unseen = { wire: 'atc.here', sign: "Can't see ATC" } as const, state = live.atc(s);
  if (!fresh(s)) return unseen;
  if (own && online && !online.length && airport?.icao) return { wire: 'atc.none', sign: `Nobody is online at ${airport.icao}.` };
  if (!nobodyMissed(s, page) || !inNobodys(s)) return unseen;
  return state === 'ok' ? { wire: 'atc.here', sign: 'You are between sectors' } : state === 'none' ? { wire: 'atc.none', sign: 'No ATC seen online here' } : unseen;
}

/** Everything that is known of who is online, why something is not, and when it was read. */
function listOf(s: Snapshot, page: Page, { all, airport, online }: ReturnType<typeof stationsOf>): StageRow[] {
  const at = live.onlineReadAt(s) ?? null, unplaced = live.atcUnplaced(s) ?? [], why = live.atcWhy(s);
  if (!fresh(s)) return [
    row('atc.none', 'Who is online', 'not read'), ...(live.networkWhy(s) || why ? [row('more.why', 'Not read now', (live.networkWhy(s) || why)!)] : []),
    ...(at ? [row('atc.none', 'Last read', formatTime(at))] : []), row('atc.none', 'Now', 'wayPoint keeps trying.'),
  ];
  return [
    ...all.slice(0, 6).map((x) => row(x.wire, x.name, [x.frequency, x.wire === 'atc.here' ? 'likely here' : x.note].filter(Boolean).join(', '))),
    ...(airport?.icao && online === null ? [row('atc.none', `Who is online at ${airport.icao}`, 'not read')] : []),
    ...(airport?.icao && online && !online.length ? [row('atc.none', 'At the airport', `Nobody is online at ${airport.icao}.`)] : []),
    ...(live.atc(s) === 'cantTell' ? [row('atc.none', 'Next ATC', ['not known', why].filter(Boolean).join('. '))] : aheadIsEmpty(s, page) ? [row('atc.none', 'Next ATC', 'No ATC seen online ahead.')] : []),
    ...(unplaced.length ? [row('more.why', 'Near you, not placed', `${unplaced.join(', ')}. wayPoint can't tell where it is.`)] : []),
    from(say('{network}'), readText(at, live.now(s), page.lost)),
    ...(all.some((x) => x.wire !== 'txi.freq') ? [measured('Worked out from the sectors on the map, so a station is only likely the one to call.')] : []),
  ];
}

export interface StageAtc { value: StageValue; /** The station after it. */ next: { wire: string; figure: string; icon?: string; text: string } | null }

/** The station to call, large, and the next one under it. Null for a flight that is not flown on the network. */
export function atcOf(s: Snapshot, page: Page): StageAtc | null {
  if (!flownOnline(s)) return null;
  const all = stationsOf(s), { main, after } = all, more: StageList = { title: 'ATC', rows: listOf(s, page, all) };
  const next = after && { wire: 'atc.next', figure: after.frequency, ...(after.kind && { icon: stationSign[after.kind] }), text: after.note === 'next' ? 'Tower, next' : [after.name, after.note].filter(Boolean).join(', ') };
  if (!main) return { value: { ...instead(s, page, all), label: '', figure: null, state: 'sign', more }, next };
  return {
    value: { wire: main.wire, label: main.wire === 'atc.here' ? `${main.name}, likely` : main.name, ...(main.kind && { icon: stationSign[main.kind] }), figure: main.frequency, code: true, ...(page.lost ? { state: 'stale' as const, at: live.onlineReadAt(s) ?? null } : { state: 'ok' as const }), more },
    next,
  };
}

export interface StageCall { sentence: StageSentence; value: StageValue; rows: StageRow[] }
const sent = (m: AtcMessage): StageRow => row('atc.calls', m.kind === 'selcal' ? `SELCAL from ${m.from}` : m.from, `${[m.frequency, formatTime(m.at)].filter(Boolean).join(', ')}${m.text ? `: ${m.text}` : ''}`);

/** A controller wants to talk: the newest message leads, and all of them are in the list, as they were sent. */
export function callOf(s: Snapshot): StageCall | null {
  const all = live.messages(s);
  if (!all?.length) return null;
  const [{ from: who }] = all, station = [...(live.atcHere(s) ?? []), ...(live.atcNext(s) ?? [])].find((r) => r.callsign === who);
  const frequency = all.find((m) => m.from === who && m.frequency)?.frequency ?? station?.frequency, more: StageList = { title: 'ATC', rows: [] };
  return {
    sentence: { tone: 'turn', icon: 'headset', tag: 'Your turn', text: `${station?.name ?? who} wants to talk to you.` }, rows: all.map(sent),
    value: frequency ? { wire: 'atc.calls', label: 'Call on', figure: frequency, code: true, state: 'ok', more } : { wire: 'atc.calls', label: 'ATC message', figure: null, state: 'sign', sign: 'press to read', more },
  };
}
