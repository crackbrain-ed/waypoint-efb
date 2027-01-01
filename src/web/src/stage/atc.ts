// ATC beside the numbers: the station to call now and the one after it, who else is online, and a controller's call. Where a station's sector
// lies is worked out from its outline on the map, so such a one is "likely" and never sure. The stations of an airport are its own.
import { screenStage } from '../flightScreen.ts';
import type { AtcMessage, AtcRow, Snapshot } from '../state.ts';
import { formatNumber, formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { from, measured, row, type StageList, type StageRow } from './more.ts';
import { readText } from './old.ts';
import { silent, type StageSentence } from './sentence.ts';
import type { Page, StageValue } from './values.ts';

export type StationKind = 'delivery' | 'ground' | 'tower' | 'approach' | 'control';
const endings = new Map<string, StationKind>(Object.entries({ DEL: 'delivery', GND: 'ground', TWR: 'tower', APP: 'approach', DEP: 'approach', CTR: 'control', FSS: 'control' }));
/** By the end of the callsign, as the core reads it. Any other end has no kind. */
export function stationKind(callsign: string): StationKind | undefined {
  const at = callsign.lastIndexOf('_');
  return at < 0 ? undefined : endings.get(callsign.slice(at + 1));
}
/** What it is at its airport: "Tower" of "XEXA Tower". */
const wordOf = (icao: string | null | undefined, name: string) => (icao && name.startsWith(`${icao} `) ? name.slice(icao.length + 1) : name);
/** The core sends an airport's station under the name it makes of its kind, "XEXA Tower", and any other under its callsign. */
const called = new Map<string, StationKind>(Object.entries({ Delivery: 'delivery', Ground: 'ground', Tower: 'tower', Approach: 'approach', Departure: 'approach' }));
const kindAt = (icao: string | null | undefined, name: string): StationKind | undefined =>
  called.get(wordOf(icao, name)) ?? stationKind(name);
/** The sign before a station's name. */
export const stationSign: Record<StationKind, string> = { delivery: 'clipboard', ground: 'stage-taxi-out', tower: 'tower', approach: 'atc-approach', control: 'atc-control' };

/** What is told of who is online is of now: the core itself says when its reading is too old. */
export const fresh = (s: Snapshot): boolean => ['online', 'notConnected'].includes(live.online(s)!);
/** A station by its name where the core has one. */
export const stationNamed = (s: Snapshot, callsign: string): string => live.atcHere(s)?.find((x) => x.callsign === callsign)?.name ?? callsign;
/** In a time away: who is online where the aircraft is. */
export const stationHere = (s: Snapshot): string | null => { const here = live.away(s)?.here; return here ? stationNamed(s, here.callsign) : null; };
/** Nobody seen is only said where nothing is in doubt: a station near the aircraft that can't be placed may be the one here. */
export const nobodyMissed = (s: Snapshot, page: Page): boolean => !page.lost && fresh(s) && !live.atcUnplaced(s)?.length;
const flownOnline = (s: Snapshot): boolean => { const on = live.flownOn(s)?.value; return !!on && on !== 'offline'; };

type Role = 'delivery' | 'ground' | 'tower' | 'departure' | 'approach' | 'control';
interface Station { wire: 'atc.here' | 'atc.next' | 'txi.freq'; name: string; frequency: string; kind?: StationKind; role?: Role; /** Beside its name, and in the list. */ note: string | null }
/** Its signs are the same, but a Departure is not called on the way in. */
const roleOf = (kind: StationKind | undefined, name: string): Role | undefined => (kind === 'approach' && /(_DEP| Departure)$/.test(name) ? 'departure' : kind);
const minutes = (r: AtcRow) => (r.minutes !== null ? `likely in ${Math.max(1, Math.round(r.minutes))} min` : r.distanceNm !== null ? `likely in ${formatNumber(r.distanceNm)} NM` : 'likely next');
const placed = (wire: 'atc.here' | 'atc.next') => (r: AtcRow): Station => { const kind = stationKind(r.callsign); return { wire, name: r.name ?? r.callsign, frequency: r.frequency, kind, role: roleOf(kind, r.callsign), note: wire === 'atc.here' ? 'likely' : minutes(r) }; };

const ends = { prepare: 'from', taxiOut: 'from', cruise: 'to', descent: 'to', approach: 'to', taxiIn: 'to' } as const;

/** So near the landing the Tower is the one to call. A start value. */
const TOWER_NM = 8;
/** Which approach this is: after a go-around it is another one. */
const approachNo = (s: Snapshot) => live.stages(s)?.filter((e) => e.id === 'approach').length ?? 0;
/** The approach that has come so near: it stays so when the miles go up again. Null on any other. */
export function nearLanding(s: Snapshot, last: Page['last']): number | null {
  const no = approachNo(s), toGo = live.toGo(s);
  return screenStage(s) === 'approach' && ((last?.flight === live.flightId(s) && last?.near === no) || (toGo != null && toGo < TOWER_NM)) ? no : null;
}
/**
 * Who leads at an airport, by what the stage needs: the first that is online. `next` comes after it where it is online, else the next of the
 * row. The network's list has no order that means anything, and which station the pilot is tuned to is not read.
 */
const chains: Record<string, { calls: Role[]; next?: Role; /** Nobody else is next. */ only?: true }> = {
  prepare: { calls: ['delivery', 'ground', 'tower', 'departure', 'approach', 'control'] },
  taxiOut: { calls: ['ground', 'tower', 'departure', 'approach', 'control'] },
  approach: { calls: ['approach', 'control', 'tower'], next: 'tower' },
  near: { calls: ['tower', 'approach', 'control'], next: 'ground', only: true },
  taxiIn: { calls: ['ground', 'tower', 'approach', 'control'] },
};
const ROLES: readonly Role[] = ['delivery', 'ground', 'tower', 'departure', 'approach', 'control'];
const SURFACE: readonly (Role | undefined)[] = ['delivery', 'ground', 'tower'];

function stationsOf(s: Snapshot, page: Page) {
  const stage = screenStage(s), end = (ends as Partial<Record<string, 'from' | 'to'>>)[stage] ?? null, chain = chains[nearLanding(s, page.last) !== null ? 'near' : stage];
  const airport = end === 'from' ? live.networkFrom(s) : end === 'to' ? live.networkTo(s) : null, online = end === 'from' ? live.stationsFrom(s) : end === 'to' ? live.stationsTo(s) : undefined;
  // Where nobody can tell the stage, nothing is counted down.
  const known = fresh(s), here = known ? (live.atcHere(s) ?? []).map(placed('atc.here')) : [], next = known ? (live.atcNext(s) ?? []).map(placed('atc.next')).map((x) => (stage === 'unknown' ? { ...x, note: 'likely next' } : x)) : [];
  const order = (x: Station) => ROLES.indexOf(x.role!), by = (a: Station, b: Station) => order(a) - order(b) || (a.name < b.name ? -1 : a.name > b.name ? 1 : a.frequency < b.frequency ? -1 : 1);
  const there = known ? (online ?? []).map((o): Station => { const kind = kindAt(airport?.icao, o.name); return { wire: 'txi.freq', name: o.name, frequency: o.frequency, kind, role: roleOf(kind, o.name), note: end === 'to' && stage !== 'taxiIn' ? 'at destination' : null }; }).sort(by) : [];
  // A Control or an Approach with an outline is told by that, and stays likely. Tower, Ground and Delivery are the airport's own.
  const can = [...here.filter((x) => !SURFACE.includes(x.role)), ...there.map((x) => (SURFACE.includes(x.role) ? undefined : next.find((n) => n.frequency === x.frequency)) ?? x)];
  const calls = (chain?.calls ?? []).flatMap((role) => can.filter((x) => x.role === role)), main = calls[0] ?? here[0] ?? null, other = (x: Station) => x.frequency !== main?.frequency;
  const after = (main && chain?.next && can.find((x) => x.role === chain.next && other(x))) || (!chain?.only && (calls.find((x) => other(x) && x.role !== main?.role) || next.find(other))) || null;
  // One frequency stands once, under what matters most: who leads, then here, next, at the airport.
  const all = [main, after, ...here, ...next, ...there].filter((x, i, list): x is Station => !!x && list.findIndex((y) => y?.frequency === x.frequency) === i);
  return { all, main, after, airport, online, own: !!chain };
}

/** What the aircraft is in by the route's spans: nobody was seen there, or nothing is known of it. */
const inNobodys = (s: Snapshot): boolean => { const at = live.atcSpans(s)?.find((x) => x.here || x.fromNm <= 0); return !at || at.kind === 'noneSeen'; };
const aheadIsEmpty = (s: Snapshot, page: Page) => nobodyMissed(s, page) && live.atc(s) === 'none' && (live.atcSpans(s) ?? []).every((x) => x.kind === 'noneSeen');

const NO_CONNECTION = 'No connection to {network}';
/** The core tells why in words alone (Network/AtcAhead.cs). */
const OFF_ROUTE = /from the planned route/;
/** Only a hold or a limit of a service ends with the time it may be asked again (Outside/OutsideCalls.cs). */
const HOLD = /\d\d:\d\dZ\.$/;
/** What stands in place of a frequency. Nothing is said of ATC that is not known. */
function instead(s: Snapshot, page: Page, { all, airport, online, own }: ReturnType<typeof stationsOf>): { wire: 'atc.here' | 'atc.none'; sign: string } {
  const state = live.atc(s), here = (sign: string) => ({ wire: 'atc.here', sign }) as const;
  if (!fresh(s)) return here(say(NO_CONNECTION));
  if (own && online && !online.length && airport?.icao) return { wire: 'atc.none', sign: `No ATC online at ${airport.icao}` };
  // Those who are online there are not called now, such as Delivery on the way in.
  const others = own && airport?.icao ? [...new Set(all.filter((x) => x.wire === 'txi.freq').map((x) => wordOf(airport.icao, x.name)))] : [];
  if (others.length) return { wire: 'atc.none', sign: `Only ${others.join(' and ')} online at ${airport!.icao}` };
  if (!nobodyMissed(s, page)) return here('ATC online near you, sector not known');
  if (state === 'cantTell' && OFF_ROUTE.test(live.atcWhy(s) ?? '')) return here('ATC not known: off the planned route');
  if ((state !== 'ok' && state !== 'none') || !inNobodys(s)) return here('ATC not known');
  return state === 'ok' ? here('No ATC online here') : { wire: 'atc.none', sign: 'No ATC online' };
}

/** Everything that is known of who is online, why something is not, and when it was read. `shown`: the sign stands on the page. */
function listOf(s: Snapshot, page: Page, shown: boolean, { all, main, airport, online, own }: ReturnType<typeof stationsOf>): StageRow[] {
  const at = live.onlineReadAt(s) ?? null, unplaced = live.atcUnplaced(s) ?? [], why = live.atcWhy(s), hold = live.networkWhy(s);
  if (!fresh(s)) return [row('atc.none', 'Who is online', hold && HOLD.test(hold) ? `${hold} ${say('No connection to {network}. wayPoint keeps trying.')}` : say('no connection to {network}. wayPoint keeps trying.')), ...(at ? [row('atc.none', 'Last read', formatTime(at))] : [])];
  return [
    ...all.map((x) => row(x.wire, x.name, [x.frequency, x.wire === 'atc.here' && x === main ? 'likely here' : x.note].filter(Boolean).join(', '))),
    ...(airport?.icao && online === null ? [row('atc.none', `Who is online at ${airport.icao}`, 'not read')] : []),
    // Without a station to call the sign has said it already.
    ...(airport?.icao && online && !online.length && (main || !own || !shown) ? [row('atc.none', 'At the airport', `No ATC online at ${airport.icao}.`)] : []),
    ...(live.atc(s) === 'cantTell' ? [row('atc.none', 'Next ATC', ['not known', why].filter(Boolean).join('. '))] : aheadIsEmpty(s, page) ? [row('atc.none', 'Next ATC', 'No ATC online ahead.')] : []),
    ...(unplaced.length ? [row('more.why', 'Near you, not placed', `${unplaced.join(', ')}.`)] : []),
    from(say('{network}'), readText(at, live.now(s), false)),
    ...(all.some((x) => x.wire !== 'txi.freq') ? [measured('Worked out from the sectors on the map. The station to call is only likely.')] : []),
  ];
}

export interface StageAtc { value: StageValue; /** The station after it. */ next: { figure: string; icon?: string; text: string } | null }

/** The station to call, large, and the next one under it. Null for a flight that is not flown on the network, and without the core, which alone knows who is there. */
export function atcOf(s: Snapshot, page: Page, shown: boolean): StageAtc | null {
  if (!flownOnline(s) || page.lost) return null;
  const all = stationsOf(s, page), { main, after } = all, more: StageList = { title: 'ATC', rows: listOf(s, page, shown, all) };
  const text = after && (after.wire === 'txi.freq' ? `${wordOf(all.airport?.icao, after.name)}, next` : `${after.name}, ${after.wire === 'atc.here' ? 'likely next' : after.note}`);
  const next = after && !silent(s) ? { figure: after.frequency, ...(after.kind && { icon: stationSign[after.kind] }), text: text! } : null;
  if (!main) return { value: { ...instead(s, page, all), label: '', figure: null, state: 'sign', more }, next };
  return {
    value: { wire: main.wire === 'atc.next' ? 'atc.here' : main.wire, label: main.wire !== 'txi.freq' ? `${main.name}, likely` : main.name, ...(main.kind && { icon: stationSign[main.kind] }), figure: main.frequency, code: true, ...(silent(s) ? { state: 'stale' as const, at: live.simReadAt(s) ?? null } : { state: 'ok' as const }), more },
    next,
  };
}

/** `value`: null where no frequency is told. */
export interface StageCall { sentence: StageSentence; value: StageValue | null; rows: StageRow[] }
const sent = (m: AtcMessage): StageRow => row('atc.calls', m.kind === 'selcal' ? `SELCAL from ${m.from}` : m.from, `${[m.frequency, formatTime(m.at)].filter(Boolean).join(', ')}${m.text ? `: ${m.text}` : ''}`);

/** A controller wants to talk: the newest message stands under the sentence, and all of them are in the list, as they were sent. */
export function callOf(s: Snapshot): StageCall | null {
  const all = live.messages(s);
  if (!all?.length) return null;
  const [{ from: who, text }] = all, others = all.length - 1, second = [text, others > 0 && (others === 1 ? '1 more message' : `${others} more messages`)].filter(Boolean).join(' · '), station = [...(live.atcHere(s) ?? []), ...(live.atcNext(s) ?? [])].find((r) => r.callsign === who);
  const frequency = all.find((m) => m.from === who && m.frequency)?.frequency ?? station?.frequency, more: StageList = { title: 'ATC', rows: [] };
  return {
    sentence: { tone: 'turn', icon: 'headset', tag: 'Your turn', text: `${station?.name ?? who} wants to talk to you.`, ...(second && { second }) }, rows: all.map(sent),
    value: frequency ? { wire: 'atc.calls', label: 'Contact on', figure: frequency, code: true, state: 'ok', more } : null,
  };
}
