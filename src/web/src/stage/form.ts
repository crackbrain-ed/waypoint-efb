// The form before a flight: its boxes and their lists, the one thing that is missing, the sentence and what stands under the boxes. What a
// choice does and what Dispatch sends is worked out in useFly.ts; here is only what is shown of it.
import { ordered, withinHour } from '../airlineRows.ts';
import { airlineName, airlineSays, dayWords, FLEET, fleetGroups, hoursWords, listedBy, ownGroups, planElsewhere, planMeta, readWords, rowAirline } from '../flyModel.ts';
import { firstMatching, matchesFilter, passLines, rowBadges, type EventFilter, type EventsView, type RowBadge } from '../events.ts';
import type { PcPage } from '../onThePc.ts';
import { SITE, UNTIL_TOLD } from '../oldNames.ts';
import {
  callsignOk, cleanCallsign, cleanDeparture, cleanRegistration, clock, HOUR, inWords, minutesFrom, nearest, normaliseDeparture, registrationOk, soonest, typeOk,
  type AirlineDraft, type Fields,
} from '../startFields.ts';
import { noticesCount, CHECK_AGAIN, SITE_UNREAD, UNANSWERED } from '../phrases.ts';
import type { AirlineIdentity, AirlineLists, FleetRow, FleetView, FlightRow, FlownRoute, ListsAt, MadePlan, ProfilesView, Snapshot } from '../state.ts';
import { flyLines } from '../tips.ts';
import { withRole, type Role } from '../tools.ts';
import { scenarioFor, switchesOf, type FlightKind, type ScenarioId } from '../viewModel.ts';
import { formatNumber, formatTime } from '../wire/format.ts';
import { calledFor, nameOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { ActivityMap } from './activity.ts';
import { asksOf, atLimit, casesOf, flightsReadable, noticesOf, offers, readable, signedOutOf, jumpseatRow, jumpseatStep, type BeforeCase, type CaseId, type JumpseatPick, type JumpseatStep } from './beforeCases.ts';
import { plainly, siteOf } from './events.ts';
import type { FoundShown } from './found.ts';
import type { StageSentence } from './sentence.ts';

/** A place as the page knows it: its line under a code, its town, and all it is found by. */
export interface PlaceNames { line: string | null; town: string | null; find: string }

/** What useFly.ts has worked out, as far as the form shows it. */
export interface FormFly {
  kind: FlightKind; airline: boolean; online: boolean; scenario: ScenarioId; lacks: 'airline' | 'planner' | 'network' | null;
  accounts: { airline: boolean; planner: boolean; inBrowser: boolean; generates: boolean };
  offer: Snapshot['offer']; identity: AirlineIdentity | null; lists: { view: AirlineLists | null };
  listed: boolean; /** The list could not be read, so the pilot books. */ cantList: boolean; at: ListsAt; /** Why the airline's plugin does not work. */ off: string | null; silent: boolean; /** What the core holds was not told yet. */ waiting: boolean; openBooking: AirlineLists['open'] | null; airlineOut: boolean; leaves: string | null; airport: { icao: string } | null;
  row: FlightRow | null; /** The flight that stood in the box and is no longer listed. */ gone?: { callsign: string | null } | null; /** The list that came behind the chosen flight is of another airport. */ offList?: boolean; fleet: FleetView | null; fleetReads: boolean; fleetRefused: string | null; fleetEntry: FleetRow | null; lastFlown: string | null;
  madePlan: MadePlan | null; plan: MadePlan | null; otherFlight: { before: { from: string; to: string } | null } | null; byPlan: boolean; airframe: { id: string } | null; fields: Fields; typed: { departure: string | null };
  callsignOf: string | null; otherAirline: string | null; offered: { icao: string; source: 'sim' | 'lastFlight' } | null; simElsewhere: (code: string | null) => string | null;
  from: string; to: string; /** Where each came from: "typed by you". */ fromSays: string | null; toSays: string | null; same: string | null; registration: string; type: string; callsign: string; departureAt: string; /** No time was chosen for the airline's flight. */ soon?: boolean; hhmm: string | null;
  profiles: { view: ProfilesView | null; reading: boolean; rereading: boolean; problem: string | null; again: (() => void) | null }; profileId: string; profileName: string;
  signedOut: string | null; disabled: boolean; busy: boolean; wrong: string | null; waits: { flights: string | null; profiles: string | null; plan: string | null };
  events: EventsView | null; served: Set<string>; badgesOf: (row: FlightRow) => RowBadge[];
  /** Only the airline's flights to and from this airport are listed: it was pressed on the page of the events. */
  eventAirport?: string | null;
  /** The way that would be filled in, while the airline's list has no flight to take for it. Nothing of it is sent. */
  way?: { from: string; to: string } | null;
  /** The way back, or `onward` to the planned airport, as far as wayPoint may speak of it. unbooked: it is known that no booking is open. */
  back?: { onward: boolean; /** route: no flight to fill in yet. */ at: 'filled' | 'notListed' | 'route'; to: string; airline: string | null; unbooked: boolean } | null;
  /** Which of the airline's flights can come first, by their events, and which do. None is hidden by it. */
  chips?: readonly (readonly [EventFilter, string])[]; eventFilter?: EventFilter | null;
}
export interface FormTold {
  s: Snapshot; fly: FormFly; lost: boolean;
  /** The name of the pilot. Only the PC's own window is given one. */
  name: string | null;
  /** The airport that was typed for a flight of the airline. */
  asked: string | null;
  /** What stands in the field for where to. */
  typed: string;
  /** What was typed for where to and is no airport yet: not all letters of it, still being looked up, not known, or not looked up. Nothing starts with it. */
  unknown: { code: string; why: 'short' | 'looking' | 'none' | 'noAnswer' } | null;
  place: (code: string) => PlaceNames;
  far: (from: string, to: string) => number | null;
  /** The airport for a jumpseat, while another one than the aircraft's is chosen. */
  jumpseat: JumpseatPick;
  /** The row of the jumpseat in the map of the activities. */
  act: ActivityMap;
}

export type BoxId = 'way' | 'flight' | 'from' | 'to' | 'craft' | 'type' | 'dep' | 'call' | 'prof' | 'jump';
export interface FormOption { id: string; text: string; second?: string; note?: string; /** The events that count for it. */ marks?: string[]; disabled?: string; group?: string; icon?: string; find?: string; byPress?: true }
export interface FormBox {
  id: BoxId; label: string; press: string; wire: string; notes?: string; icon?: string;
  value?: { id?: string; text: string; second?: string; unit?: string; /** The second word is shown at every width. */ keep?: true }; placeholder: string; explain?: string; options: FormOption[];
  search?: string;
  /** Over the rows: which of them come first, or are listed. */
  first?: { label: string; ways: { id: string; text: string; name?: string; on: boolean; press: string }[] };
  /** The airports are looked for by the core. */
  airports?: true;
  /** One line a row, in a narrow list. */
  short?: true;
  free?: keyof typeof checks; need?: true; loading?: true; disabled?: true; empty?: string;
  failed?: { text: string; again: string; press: string; /** It opens the list of the flights. */ leaves?: true };
  /** When the flights were last read, and whether they are being read now. */
  reading?: { at: string | null; runs: boolean; /** From before, and not read since. */ kept?: true; /** Read now and to its end: it alone says that a flight is gone. */ whole?: true; from?: string | null; airline?: string | null };
  /** What was read stands here, and can be read again. */
  again?: { text?: string; link?: string; press: string; name: string };
}
/** `args`: what goes with the press, where the page does not know it by itself. */
export interface FormLink { press: string; text: string; icon?: string; args?: { airline?: true; icao?: string; notThrough?: true; plugin?: string; flight?: string; plan?: string; from?: string; to?: string; use?: boolean; page?: PcPage }; disabled?: true; /** An address of the web: the browser follows it by itself. */ href?: string; /** What is said of it where the words around it are not heard. */ name?: string }
export interface FormLine { key: string; text: string; wire?: string; act?: 'act.sessions'; work?: true; tone?: 'caution'; /** Who controls there now: it stands under the network where that is beside the boxes. */ atc?: true; links: FormLink[] }
export interface Form {
  /** Nothing is chosen yet: the field stands in the place of where to. */
  first: boolean;
  from: string | null; to: string | null;
  /** The large value, once the field is gone: the route, or the airport the pilot is at. */
  title: string | null;
  /** The case that stands in front, and its button. What is drawn of it is in the sentence and the links. */
  case: { id: CaseId; wire?: string; press: FormLink | null; /** Its links stand with its words. */ found?: FoundShown & { links: FormLink[] } } | null;
  greets: boolean;
  /** What stands in the field for where to, while it is there. */
  typed: string;
  sentence: StageSentence | null;
  /** A link right after the sentence. */
  beside?: FormLink;
  act: 'act.lists' | 'act.switch' | 'act.book' | 'act.jumpseat' | null;
  /** How far a jumpseat is, for the line. */
  steps: JumpseatStep | null;
  boxes: FormBox[];
  nets: { options: { id: 'online' | 'offline'; text: string; icon: string; disabled?: true }[]; value: 'online' | 'offline'; disabled?: true } | null;
  missing: BoxId | null;
  /** `null`: there is no Dispatch yet. `opens`: it is quiet, and leads to the box that is missing. */
  dispatch: { opens: BoxId | null; busy: boolean; disabled: boolean; /** The button of a case is the filled one. */ quiet?: true } | null;
  /** The one way on beside it. */
  way: FormLink | null;
  /** What helps beside them, and is no step of the flight. */
  more: FormLink[];
  set: { by: string; facts: { word?: string; value: string }[] } | null;
  nothingSet: string | null;
  ideas: { label: string; codes: string[]; towns: (string | null)[] } | null;
  lines: FormLine[];
  minutes: number | null;
}

/** Why what was typed can't be taken; null when it can. */
export const checks = {
  registration: (text: string) => (registrationOk(cleanRegistration(text)) && cleanRegistration(text).length === text.trim().length ? null : 'A registration has 2 to 10 letters, digits or hyphens.'),
  time: (text: string) => (normaliseDeparture(cleanDeparture(text)) !== null ? null : 'It needs hours and minutes, like 10:40.'),
  call: (text: string) => (/^[a-z0-9]{2,7}$/i.test(text.trim()) ? null : 'A callsign has 2 to 7 letters or digits.'),
};
export const cleaned = {
  registration: (text: string) => cleanRegistration(text), time: (text: string) => normaliseDeparture(cleanDeparture(text))!, call: (text: string) => cleanCallsign(text),
};

const words = (old: string): string => say(old.replaceAll(UNTIL_TOLD.airline, '{airline}'));
const icons = { airline: 'ticket', planned: 'route-plane', free: 'flight' } as const;
const roles: Record<'airline' | 'planned', Role> = { airline: 'airline', planned: 'planner' };
const isOff = (s: Snapshot, scenario: ScenarioId, role: Role) => !!live.needs(s)?.[scenario]?.includes(withRole(role));
/** Whether the service of a way is switched off. A free flight needs none. */
export const wayOff = (s: Snapshot, kind: FlightKind): boolean => kind !== 'free' && isOff(s, scenarioFor(kind, false), roles[kind]);
const netOff = (s: Snapshot, kind: FlightKind): boolean => kind !== 'free' && isOff(s, scenarioFor(kind, true), 'network');

const airlineOf = (f: FormFly): string => f.identity?.name ?? 'Your airline';
const flightKey = (r: FlightRow) => JSON.stringify([r.to, r.callsign, r.departs]);
export const flightOf = (f: Pick<FormFly, 'lists'>, id: string): FlightRow | null => f.lists.view?.flights.find((r) => flightKey(r) === id) ?? null;
/** The listed flights to an airport: none of the airline's flights comes from anywhere else. */
export const flightsTo = (f: Pick<FormFly, 'lists'>, code: string): FlightRow[] => ordered(f.lists.view?.flights ?? []).filter((r) => r.to === code);
/** The airline's flights that are shown: all, or those with the airport of an event. */
const rowsOf = (f: Pick<FormFly, 'lists' | 'eventAirport' | 'leaves'>): FlightRow[] => ordered(f.lists.view?.flights ?? []).filter((r) => !f.eventAirport || r.to === f.eventAirport || (r.from ?? f.leaves) === f.eventAirport);
const listRead = (f: FormFly): boolean => !!f.lists.view && (f.at === 'ready' || f.lists.view.flights.length > 0);
/** Only a list read since the start can say that a flight is not there. */
const tellsNone = (f: FormFly): boolean => listRead(f) && !f.lists.view!.kept;

const minutesOf = (text: string | null | undefined): number | null => { const m = /^(\d{1,2}):(\d\d)$/.exec(text?.trim() ?? ''); return m ? Number(m[1]) * 60 + Number(m[2]) : null; };
const list = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(', ') || undefined;
/** "Read 09:48Z.", and that it may be old after half a day. */
const reads = (at: string | null | undefined, now: string) => (at ? `Read ${readWords(at, now).words.replace(/^read /, '')}.` : undefined);
/** What only explains a control. "Show tips" in Settings takes it away; what says how things stand is no tip. */
const tip = (s: Snapshot, text: string): string | undefined => (live.showTips(s) === false ? undefined : text);
const flownSays = ({ times: n, last }: FlownRoute) => (n === 1 ? `flown once, ${dayWords(last)}` : `flown ${n} times, last ${dayWords(last)}`);

function wayBox({ s, fly: f }: FormTold, unknown: boolean): FormBox {
  const { list: airlines, working } = airlineSays(f.identity), here = f.leaves, n = f.lists.view?.flights.length ?? 0;
  const leave = f.at === 'noticesFirst' ? `${noticesCount(f.lists.view?.notices)} to read` : f.lists.view?.kept ? undefined : listRead(f) && here && n ? `${f.lists.view!.cut ? 'over ' : ''}${n} ${n === 1 ? 'flight' : 'flights'} from ${here}` : here ? `has you at ${here}` : undefined;
  const none = (role: 'airline' | 'planner') => (f.accounts[role] ? undefined : 'not set up');
  const own: FormOption[] = airlines && !f.busy ? airlines.filter((a) => a.current || !f.openBooking).map((a) => ({ id: a.current ? 'airline' : `airline-${a.id}`, text: a.name, second: say('{airline}'), icon: icons.airline, note: a.current ? leave : undefined }))
    : [{ id: 'airline', text: airlineOf(f), second: say('{airline}'), icon: icons.airline, note: none('airline') ?? leave }];
  const all: FormOption[] = [
    ...(wayOff(s, 'airline') ? [] : own),
    ...(wayOff(s, 'planned') ? [] : [{ id: 'planned', text: 'My own route', second: say('{planner}'), icon: icons.planned, note: none('planner') ?? 'planned, not booked' }]),
    { id: 'free', text: 'Free flight', icon: icons.free, note: 'nothing booked or planned' },
  ];
  const text = { airline: airlineOf(f), planned: 'My own route', free: 'Free flight' }[f.kind], app = say(f.airline ? '{airline}' : '{planner}');
  // The box has room for a short name beside the way. A longer one would be cut, and it stands under its stop on the line.
  const second = f.kind === 'free' || [...app].length > 24 ? undefined : app;
  return {
    id: 'way', label: 'Fly with', press: 'fly.pick.way', wire: 'pre.how', notes: 'pre.how.note', icon: icons[f.kind], value: unknown || (f.kind === 'airline' && !own.some((o) => o.id === 'airline')) ? undefined : { id: f.kind, text, second }, placeholder: 'Choose', options: all,
    explain: airlines ? say('Another airline is changed in every {airline} window you have open.') : tip(s, 'Decides who books and where the plan comes from.'), ...(working && { disabled: true }),
  };
}

/** The events of a row in words, before it is chosen: what it is, its name, its points and its period. */
const marksOf = (badges: RowBadge[]): { marks?: string[] } => (badges.length ? { marks: badges.map((b) => plainly(`${b.words} · ${b.title}`)) } : {});
/** "Exampleton (Old Town, North)" is too long for a row. */
const townAlone = (town: string | null) => town?.replace(/\s*\(.*$/, '') || town;
/** `shown`: the press that reads the flights again stands on the page already. */
function flightBox({ s, fly: f, asked, place, far }: FormTold, shown: boolean): FormBox {
  const chips = f.chips ?? [], lead = chips.find(([id]) => id === f.eventFilter), leads = (r: FlightRow) => !!lead && matchesFilter(f.badgesOf(r), lead[0]);
  const view = f.lists.view, listed = rowsOf(f), soon = withinHour(listed, live.now(s));
  const rows = firstMatching([...soon.keys(), ...listed.filter((r) => !soon.has(r))], f.badgesOf, lead?.[0] ?? null), some = !!rows[0] && leads(rows[0]), first = asked ? [...rows.filter((r) => r.to === asked), ...rows.filter((r) => r.to !== asked)] : rows;
  const at = { from: f.leaves }, goes = asked !== null && rows.some((r) => r.to === asked), none = lead && !some && !goes && !view?.kept;
  const titleOf = (r: FlightRow) => (none ? 'None fits, so all flights' : goes && r.to === asked ? `To ${asked}` : leads(r) ? lead![1] : soon.has(r) ? 'Within an hour' : r.today ? 'Today' : r.today === null ? 'Day not known' : 'Other days');
  const grouped = none || new Set(rows.map(titleOf)).size > 1;
  const options = first.map((r): FormOption => {
    const from = r.from ?? at.from, nm = from ? far(from, r.to) : null, to = place(r.to), until = soon.get(r);
    return {
      id: flightKey(r), text: r.callsign ?? 'No callsign', group: grouped ? titleOf(r) : undefined, find: to.find,
      second: list(from ? `${from} to ${r.to}` : `to ${r.to}`, townAlone(to.town), r.operator !== null && r.operator !== f.identity?.name && rowAirline(r, f.identity), r.types.join(' '), r.today === false && r.days),
      note: list(r.departs ? `${r.departs}Z` : 'any time', until !== undefined && inWords(until), nm !== null && `${formatNumber(nm)} NM`, until === undefined && r.duration && `${r.duration} h`), ...marksOf(f.badgesOf(r)),
    };
  });
  // Why the last reading brought nothing stands under the boxes, with its press.
  const may = flightsReadable(s, f), again = { press: 'fly.lists.read', name: 'Check the flights again', text: [endedOf(f) ? null : f.waits.flights, reads(view?.readAt, live.now(s))].filter(Boolean).join(' ') || undefined, link: may && !shown ? CHECK_AGAIN : undefined }, reading = f.at === 'reading', said = unreadOf(f);
  const ways = [...chips.map(([id, text]) => ({ id, text, on: id === lead?.[0], press: 'fly.events.first' })), ...(f.eventAirport ? [{ id: 'airport', text: `Only ${f.eventAirport}`, name: `To and from ${f.eventAirport}. Show all`, on: true, press: 'fly.lists.all' }] : [])];
  return {
    ...(ways.length > 0 && { first: { label: 'First', ways } }), id: 'flight', label: 'Flight', press: 'fly.lists.aircraft', wire: 'pre.flight', notes: 'pre.flight.dist', placeholder: 'Choose', options, search: 'Airport or callsign',
    value: f.row ? { id: flightKey(f.row), text: f.row.callsign ?? f.row.to } : undefined,
    // From a kept list its time alone says what it is.
    ...(listRead(f) && !view?.kept && { explain: `The flights ${airlineOf(f)} lists${f.leaves ? ` from ${f.leaves}` : ''}.${view?.cut ? ' The list is longer than wayPoint keeps.' : ''}` }),
    empty: tellsNone(f) ? noFlightWith(f) ?? `${airlineOf(f)} lists no flight from here.` : said, again, reading: { at: view?.readAt ?? null, runs: reading, ...(view?.kept && { kept: true as const }), ...(f.at === 'ready' && !view?.kept && !view?.cut && { whole: true as const }), from: f.leaves, airline: listedBy(view, f.identity) ?? undefined },
    // That it reads is said under the boxes, with the way to its window.
    ...(!listRead(f) && !reading && may && !shown && { failed: { text: said, again: CHECK_AGAIN, press: 'fly.lists.read' } }),
  };
}
/** That none of the flights has the airport of an event; null while one has, or no airport was pressed. */
const noFlightWith = (f: FormFly): string | null => (!f.eventAirport || !tellsNone(f) || rowsOf(f).length ? null
  : f.leaves && f.leaves !== f.eventAirport ? `${airlineOf(f)} has no flight between ${f.leaves} and ${f.eventAirport}.` : `${airlineOf(f)} has no flight to or from ${f.eventAirport}.`);
/** Which flights are listed, once an airport was pressed on the page of the events, and the ways on. */
function withLine(s: Snapshot, f: FormFly): FormLine[] {
  if (!f.airline || !f.eventAirport) return [];
  const none = noFlightWith(f), own = none && f.leaves !== f.eventAirport && !wayOff(s, 'planned') && f.accounts.planner;
  return [{ key: 'with', wire: 'pre.with', text: none ?? `Only flights to and from ${f.eventAirport} are listed.`, links: [
    ...(own ? [{ press: 'fly.ownRoute', text: say('Fly it with {planner}'), args: { icao: f.eventAirport } }] : []), { press: 'fly.lists.all', text: 'Show all flights' }] }];
}
/** Where a reading of the airline's site stands, where it is not at work. */
const stateOf = (at: ListsAt): string => say(SITE_UNREAD[at] ?? 'Not read yet.');

/** Why the last reading brought nothing, where older flights are still shown; null while they are the newest. */
function endedOf(f: FormFly): string | null {
  if (f.silent) return UNANSWERED;
  return f.at === 'notInUse' ? f.off : ['noAnswer', 'noWindow', 'unreadable'].includes(f.at) ? stateOf(f.at) : f.at === 'limited' ? f.waits.flights ?? say('No newer list: {airline} was not read again.') : null;
}

/** What the pilot does first, before the airline can be read. The page asks for it, so a box only says that it comes after that. */
const comesAfter = (f: FormFly): string | null => (signedOutOf(f) ? 'They come once you are signed in.' : asksOf(f) ? say('They come after your answer in {airline}.') : noticesOf(f) ? 'They come once the NOTAMs are read.' : null);
/** Why no flight is listed, while the list was not read. */
const unreadOf = (f: FormFly): string => f.waits.flights ?? comesAfter(f) ?? (f.silent || f.at === 'notInUse' ? endedOf(f) : null) ?? stateOf(f.at);
/** Why the aircraft of the chosen flight are not there. What stands under the boxes of the flights is not said again. */
const noFleetOf = (f: FormFly): string => f.fleetRefused ?? comesAfter(f) ?? (atLimit(f) && !endedOf(f) ? f.waits.flights : null) ?? stateOf(f.fleet?.at === 'reading' ? 'none' : f.fleet?.at ?? 'none');

/** Why the aircraft are not sorted by what is in the sim. */
const simUnread = { looking: 'wayPoint is still looking for the aircraft in your sim.', notFound: 'No aircraft was found in your sim.', cantTell: "wayPoint doesn't know which aircraft your sim has." } as const;
/** The aircraft of a flight that the list there does not have: when they come, and what brings them. */
function offListOf(s: Snapshot, f: FormFly): { text: string; again?: string; press: string; leaves?: true } {
  const text = comesAfter(f) ?? (f.row?.from ? `They come once the flights from ${f.row.from} are read.` : 'They come with the flight.');
  // After the pilot's own jumpseat the airline lists the flights from there, however often it is read.
  const moved = ['done', 'alreadyThere'].includes(live.jumpseatAt(s) ?? '') && live.jumpseat(s)!.icao === f.leaves;
  return flightsReadable(s, f) && !moved ? { text, again: CHECK_AGAIN, press: 'fly.lists.read' } : { text, ...(f.lists.view?.flights.length && { again: 'Choose another flight', leaves: true as const }), press: 'fly.lists.aircraft' };
}
function craftBox({ s, fly: f }: FormTold): FormBox {
  const base = { id: 'craft', label: 'Aircraft', wire: 'pre.craft', notes: 'pre.craft.note', placeholder: 'Choose', search: 'Registration or type' } as const, type = f.airline ? f.fleetEntry?.typeName : f.type;
  const value = f.registration ? { id: f.airframe && !f.byPlan ? `frame-${f.airframe.id}` : f.registration, text: f.registration, second: type || 'type not known' } : undefined;
  const sim = live.offerAircraft(s) ?? [], scan = live.offerScan(s);
  if (f.airline) {
    const groups = fleetGroups(f.fleet?.aircraft ?? [], sim, f.lastFlown), unread = scan === 'read' ? null : simUnread[scan ?? 'cantTell'];
    const options = groups.flatMap((g) => g.choices.map((c): FormOption => ({
      id: c.registration, text: c.registration, second: c.type ?? 'type not known', note: c.note ?? undefined, ...(c.held && { disabled: 'booked by another pilot' }), find: c.registration.replaceAll('-', ''),
      group: !unread && (groups.length > 1 || g.title === FLEET.booked) ? g.title : undefined,
    })));
    if (unread) options.sort((a, b) => Number(!!a.disabled) - Number(!!b.disabled) || Number(!!b.note) - Number(!!a.note) || a.text.localeCompare(b.text));
    const why = !options.length ? null : unread ?? (!groups.some((g) => g.title === FLEET.unknown) ? null : groups.length > 1 ? 'wayPoint could not match some types with your sim.' : 'Not known: wayPoint could not match the type with your sim.');
    const read = f.fleet?.at === 'ready', off = f.offList ? offListOf(s, f) : null, refused = off ? off.text : f.fleetRefused || (!read && f.row) ? noFleetOf(f) : null;
    return {
      ...base, press: 'fly.pick.craft', value, options, explain: f.row ? [`The aircraft ${rowAirline(f.row, f.identity)} allows on ${f.row.callsign ?? 'this flight'}.`, why].filter(Boolean).join(' ') : 'They come with the flight.', empty: refused ?? (f.row ? 'The list holds no aircraft.' : 'Choose the flight first.'),
      ...(f.fleetReads ? { loading: true as const } : off ? off.again && { failed: { ...off, again: off.again } } : refused !== null && readable(s, f) && { failed: { text: refused, again: CHECK_AGAIN, press: 'fly.lists.aircraft' } }),
    };
  }
  if (f.byPlan) return { ...base, press: 'fly.pick.craft', value, options: [], disabled: true };
  const options = ownGroups(live.offer(s), f.callsignOf).flatMap((g) => g.choices.map((c): FormOption => ({
    id: c.airframe ? `frame-${c.airframe}` : c.registration, text: c.registration, second: c.type ?? 'type not known', note: c.note ?? undefined, find: c.registration.replaceAll('-', ''),
    group: c.airframe ? say('Saved in {planner}') : /^(Fits [A-Z]{3}|Other aircraft)$/.test(g.title) ? g.title : 'In your sim',
  })));
  return {
    ...base, press: 'fly.pick.craft', value, options, free: 'registration', empty: 'Type the registration.',
    explain: !scan || scan === 'read' ? 'One choice gives the registration and the type. Any other registration can be typed.' : scan === 'looking' ? simUnread.looking : `${simUnread[scan]} Type the registration.`,
  };
}

const waysOn = (box: FormBox) => box.first?.ways.filter((w) => w.on).map((w) => w.id).join() ?? '';
/**
 * The airline's flights and aircraft while their list is open: the rows, their order and their words stay as they were when it opened, so that
 * none moves under the hand. One that went or was booked since can't be chosen; a new one comes when the list is opened again, or after the
 * pilot's own press that reads it again. A list read from another airport, or of another airline, is shown at once: none of the rows is in it.
 */
export function keptOpen(before: FormBox | null, now: FormBox): FormBox {
  const airlines = now.id === 'flight' || (now.id === 'craft' && !now.free);
  if (!airlines || !before?.options.length || before.loading || before.failed || now.loading || now.failed || waysOn(before) !== waysOn(now)) return now;
  const rows = new Map(now.options.map((o) => [o.id, o])), { reading: was, again } = before, is = now.reading, other = (key: 'from' | 'airline') => !!was?.[key] && !!is?.[key] && was[key] !== is[key];
  if (other('airline') || (other('from') && !is?.kept)) return now;
  // A kept list, or one that was not read to its end, says of no flight that it is not there.
  if (is?.kept) return { ...now, explain: before.explain, first: before.first, options: before.options, again, reading: was };
  const gone = now.id === 'flight' && !is?.whole ? undefined : 'no longer listed';
  return { ...now, explain: before.explain, first: before.first, options: before.options.map((o) => ({ ...o, disabled: o.disabled ?? (rows.has(o.id) ? rows.get(o.id)!.disabled : gone) })) };
}

/** The types of the planner, where the aircraft does not tell its own. */
function typeBox({ s, fly: f }: FormTold): FormBox | null {
  if (f.kind !== 'planned' || f.byPlan || f.airframe || !f.fields.needsType) return null;
  const types = [...new Set([...(f.type ? [f.type] : []), ...(f.offer?.types ?? [])])];
  return {
    id: 'type', label: 'Type', press: 'fly.pick.type', wire: 'pre.type', placeholder: 'Choose', search: 'Type', value: f.type ? { id: f.type, text: f.type } : undefined, options: types.map((id) => ({ id, text: id })),
    explain: tip(s, say(`What {planner} plans ${f.registration} as. Remembered for this aircraft.`)), empty: say('{planner} gave no types.'),
  };
}

const SOON = 10, HALF = 30, MORE = 40;
/** So many minutes from now, up to the next five. */
const later = (now: string, minutes: number) => clock(soonest(new Date(Date.parse(now) + (minutes - SOON) * 60_000).toISOString()));
/** Half an hour from now, to the nearest minute: the box then says "in 30 min" too, whatever the seconds. */
const halfHour = (now: string) => clock(new Date(Math.ceil(Date.parse(now) / 60_000 + HALF - 0.5) * 60_000).toISOString());
/** The time that is preset for a flight of one's own. */
export const presetTime = (f: Pick<FormFly, 'offer'>): string | null => (f.offer ? clock(f.offer.departureTime) : null);
/** The preset of a flight of the airline. It is no time of day: the same one typed is a time the pilot chose. */
export const SOONEST = 'soonest';
const aheadOf = (row: FlightRow | null, now: string) => (row?.scheduledAt && Date.parse(row.scheduledAt) > Date.parse(now) ? new Date(row.scheduledAt).toISOString() : null);
/** What a row or a typed time means for a flight of the airline, with its day. */
export function airlineTime(row: FlightRow | null, now: string, id: string): AirlineDraft['departure'] {
  const listed = aheadOf(row, now);
  if (id === SOONEST) return null;
  if (listed && clock(listed) === id) return { at: listed, listed: true };
  // One that is over an hour gone is the next day's.
  const at = Date.parse(nearest(now, id)), next = Date.parse(now) - at > HOUR;
  return { at: new Date(next ? at + 24 * HOUR : at).toISOString(), listed: false };
}
function depBox({ s, fly: f }: FormTold): FormBox {
  const now = live.now(s), base = { id: 'dep', label: 'Off blocks', press: 'fly.pick.time', wire: 'pre.dep', placeholder: 'Choose' } as const, own = presetTime(f), listed = aheadOf(f.row, now);
  if (f.plan?.departs) return { ...base, value: { id: f.hhmm!, text: f.hhmm!, unit: 'Z', second: 'plan', keep: true }, options: [], disabled: true };
  // The scheduled time has its day: a clock alone would call tomorrow's 10:15 "in 25 min".
  const until = (hhmm: string, at?: string | null) => inWords(at ? Math.round((Date.parse(at) - Date.parse(now)) / 60_000) : minutesFrom(now, hhmm));
  // A time nobody chose moves on with the clock: minutes to it would count down and begin again.
  const moves = f.airline ? f.soon : f.typed.departure === null, soon = later(now, SOON), value = f.hhmm ? { id: f.soon ? SOONEST : f.hhmm, text: f.hhmm, unit: 'Z', second: moves ? undefined : until(f.hhmm, f.airline ? f.departureAt : null), keep: true as const } : undefined;
  const row = (hhmm: string, second: string): FormOption => ({ id: hhmm, text: `${hhmm} Z`, second, find: hhmm.replace(':', '') }), box = { ...base, value, search: 'Your own time, UTC', free: 'time', short: true } as const;
  if (f.airline) {
    const half = halfHour(now), scheduled = listed && clock(listed);
    return { ...box, options: [{ ...row(soon, 'company time'), id: SOONEST, byPress: true }, ...(half === scheduled ? [] : [row(half, inWords(HALF))]), ...(scheduled ? [row(scheduled, 'scheduled')] : [])] };
  }
  const all: [string | null, string][] = [[own, 'time to prepare'], [soon, 'as soon as possible'], [later(now, MORE), 'more time to prepare']], seen = new Set<string>();
  const options = all.flatMap(([hhmm, second]) => { if (!hhmm || seen.has(hhmm)) return []; seen.add(hhmm); return [row(hhmm, second)]; });
  return { ...box, options };
}

function fromBox({ s, fly: f, place }: FormTold): FormBox {
  const base = { id: 'from', label: 'From', press: 'fly.pick.from', wire: 'pre.from', placeholder: 'Choose' } as const, value = f.from ? { id: f.from, text: f.from } : undefined;
  if (f.plan) return { ...base, value, options: [], disabled: true };
  const seen = new Set<string>(), one = (id: string, note?: string): FormOption[] => { if (seen.has(id)) return []; seen.add(id); const { line, find } = place(id); return [{ id, text: id, second: line ?? undefined, note, find }]; };
  return {
    ...base, value, search: 'Airport', airports: true, empty: 'Type the airport.', explain: f.offered ? tip(s, 'Where you start. The first is where your aircraft is.') : "wayPoint doesn't know where your aircraft stands. Type the airport.",
    options: [
      ...(f.offered ? one(f.offered.icao, f.offered.source === 'sim' ? 'your aircraft stands here' : 'you landed here last') : []), ...(live.offerNear(s) ?? []).flatMap((c) => one(c, 'near your aircraft')),
      ...(live.offerFlown(s) ?? []).flatMap((r) => one(r.from, 'flown from before')),
    ],
  };
}
function toBox({ s, fly: f, place, far }: FormTold): FormBox {
  const free = f.kind === 'free', base = { id: 'to', label: free ? 'To, may stay empty' : 'To', press: 'fly.pick.to', wire: 'pre.to', placeholder: free ? 'Anywhere' : 'Choose' } as const, value = f.to ? { id: f.to, text: f.to } : undefined;
  if (f.plan) return { ...base, value, options: [], disabled: true };
  const here = (live.offerFlown(s) ?? []).filter((r) => r.from === f.from);
  const marks = (r: FlownRoute) => marksOf(rowBadges(r.from, r.to, live.now(s), f.events, f.online, f.served));
  const how = ({ from, to, blockMinutes }: FlownRoute) => { const d = far(from, to); return list(d !== null && `${formatNumber(d)} NM`, hoursWords(blockMinutes)); };
  return {
    ...base, value, search: 'Airport', airports: true, empty: '',
    // With nothing listed this is the reason, so it is no tip, and the list does not say it again.
    explain: here.length ? tip(s, `Where you flew before from ${f.from}, or any airport you type.`) : 'Type the airport, by its code, name or city.',
    options: [
      ...(free && f.to ? [{ id: '', text: 'Anywhere', second: 'no airport is set' }] : []),
      ...here.map((r): FormOption => ({ id: r.to, text: r.to, second: list(place(r.to).line, flownSays(r)), note: how(r), ...marks(r), find: place(r.to).find })),
    ],
  };
}

function callBox({ s, fly: f }: FormTold): FormBox {
  const base = { id: 'call', label: 'Callsign', press: 'fly.pick.call', wire: 'pre.call', placeholder: f.online ? 'Choose' : 'Not needed' } as const, value = f.callsign ? { id: f.callsign, text: f.callsign } : undefined;
  if (f.plan) return { ...base, placeholder: 'Not on the plan', value, options: [], disabled: true };
  const last = live.offerCallsign(s), own = cleanCallsign(f.registration), options: FormOption[] = [
    ...(last && callsignOk(last) ? [{ id: last, text: last, second: 'used last time' }] : []),
    ...(own.length > 1 && own !== last ? [{ id: own, text: own, second: 'your registration' }] : []),
    ...(!f.online && f.callsign ? [{ id: '', text: 'None', second: 'not needed offline' }] : []),
  ];
  return { ...base, value, options, search: '2 to 7 letters or digits', free: 'call', empty: 'Type the callsign.', explain: tip(s, say(f.online ? 'Filled into {planner} and handed over for {client}. Remembered.' : 'Optional. Filled into {planner}. Remembered.')) };
}

/** Why the profiles can't be read. Then the planner's own default is sent. */
const noProfiles = ({ profiles: { view, problem } }: FormFly): string | undefined => problem ?? (view?.state === 'cantRead' ? view.limit || say("{planner}'s profiles were not read.") : undefined);

function profBox({ s, fly: f }: FormTold): FormBox {
  const { view, reading, rereading, again } = f.profiles, label = say('{planner} profile'), wait = f.waits.profiles, said = f.profiles.problem ?? wait ?? noProfiles(f);
  return {
    id: 'prof', label, press: 'fly.pick.profile', wire: 'pre.prof', value: { id: f.profileId, text: f.profileName }, placeholder: 'Default',
    options: [
      { id: 'default', text: 'Default', second: f.type ? `for ${f.type}` : undefined }, ...(view?.listed ?? []).map((p) => ({ id: p.id, text: p.name, group: say('From {planner}') })), ...(view?.saved ?? []).map((p) => ({ id: p.id, text: p.name, group: 'Saved by you' })),
    ],
    ...((view?.listed.length ?? 0) + (view?.saved.length ?? 0) > 7 && { search: 'Profile' }), explain: tip(s, 'Weights and fuel figures of one add-on aircraft. Remembered for this aircraft.'), ...((reading || rereading) && { loading: true as const }),
    ...(view && (again || said || view.readAt) && { again: { text: said ?? reads(view.readAt, live.now(s)), link: again && !wait ? CHECK_AGAIN : undefined, press: 'fly.profiles.read', name: `Check again: ${label}` } }),
  };
}

/** What is missing, the first in the order of the boxes. */
function missingOf(f: FormFly): BoxId | null {
  if (f.airline) return !f.row ? 'flight' : f.from.length < 4 ? null : !f.registration ? 'craft' : f.hhmm === null ? 'dep' : null;
  if (f.from.length < 4) return 'from';
  if (f.kind === 'free') return null;
  if (f.to.length < 4 || f.same) return 'to';
  if (!registrationOk(f.registration)) return 'craft';
  if (!f.airframe && !typeOk(f.type)) return f.fields.needsType ? 'type' : 'craft';
  if (f.hhmm === null) return 'dep';
  return !callsignOk(f.callsign) || (f.online && !f.plan && !f.callsign) ? 'call' : null;
}
const asks = (f: FormFly): Record<BoxId, string> => ({
  way: '', prof: '', jump: '', flight: 'Which flight?', from: 'Where from?', to: 'Where to?', craft: 'Which aircraft?', type: say(`Which type is ${f.registration} for {planner}?`), dep: 'When do you leave the stand?',
  call: say(f.online && !f.callsign ? '{network} needs a callsign.' : 'A callsign has 2 to 7 letters or digits.'),
});

const level = (text: string | null | undefined) => (text && /^\d{2,3}$/.test(text) ? `FL${text.padStart(3, '0')}` : text);
function setOf(f: FormFly): Form['set'] {
  if (f.kind === 'free') return null;
  if (!f.airline) return f.plan ? null : { by: say('Set by {planner}:'), facts: ['route', 'level', 'alternate', 'passengers', 'fuel'].map((value) => ({ value })) };
  const figures = f.fleetEntry && f.fleet?.figures, { passengers, level: up, alternate } = figures || { passengers: null, level: null, alternate: null };
  const facts = [...(passengers ? [{ value: `${passengers} passengers` }] : []), ...(up ? [{ value: level(up)! }] : []), ...(alternate ? [{ word: 'alternate', value: alternate }] : [])];
  return facts.length ? { by: `Set by ${f.row ? rowAirline(f.row, f.identity) : airlineOf(f)}:`, facts } : null;
}

/** The line that says why the last reading brought nothing has the press that reads again. */
const readsUnder = (s: Snapshot, f: FormFly, read: boolean): boolean => !read && f.airline && listRead(f) && endedOf(f) !== null && flightsReadable(s, f) && f.at !== 'noWindow';

const LONGEST = 20;
const greeting = (name: string | null) => (name?.trim() ? `Hi ${[...name.trim()].slice(0, LONGEST).join('')}, where do you want to go today?` : 'Hi, where do you want to go today?');

/** `lead`: the case in front. `listed`: the boxes with the flights stand there. `read`: a case has the press that reads them again. */
function linesOf({ s, fly: f }: FormTold, lead: BeforeCase | null, listed: boolean, read: boolean): FormLine[] {
  // Then the sentence has the route of the plan already.
  const said = lead?.id === 'otherPlan';
  const lines: FormLine[] = [], look = f.offer?.planLook, plan = f.madePlan, ended = f.airline && listRead(f) ? endedOf(f) : null;
  if (f.signedOut && f.signedOut !== SITE.airline) lines.push({ key: 'signedOut', text: say(f.signedOut === SITE.network ? "You're signed out of {network}." : "You're signed out of {planner}."), tone: 'caution', links: [{ press: 'fly.signIn', text: 'Sign in' }] });
  if (f.airline && f.at === 'reading' && !f.silent) lines.push({ key: 'reading', text: say('Reading your flights in {airline}'), work: true, links: [{ press: 'fly.lists.show', text: 'Show the window' }] });
  if (ended) lines.push({ key: 'ended', text: listed ? `${ended} These are the flights from before.` : ended, tone: 'caution', links: !readsUnder(s, f, read) ? [] : [{ press: 'fly.lists.read', text: CHECK_AGAIN }] });
  if (f.kind === 'planned') {
    const again = f.waits.plan || look?.state === 'checking' || f.lacks === 'planner' ? [] : [{ press: 'fly.checkPlan', text: 'Look for my plan' }];
    if (look?.state === 'checking') lines.push({ key: 'plan', text: say('Reading your plan from {planner}'), work: true, links: [] });
    else if (plan) {
      const away = planElsewhere(plan, f.offered, live.offerNear(s)), made = list(planMeta(plan, live.now(s)).replace(/^Made/, 'made').replace(' · ', ', '), look?.readAt && readWords(look.readAt, live.now(s)).words);
      lines.push({ key: 'plan', text: said && made ? `${made[0].toUpperCase()}${made.slice(1)}.` : `Your plan ${plan.from} to ${plan.to}, ${made}.`, links: [...(f.otherFlight ? [] : [{ press: 'fly.plan.use', text: f.plan ? "Don't use it" : 'Use this plan', args: { use: !f.plan } }]), ...again] });
      if (away) lines.push({ key: 'plan-away', text: away, tone: 'caution', links: [] });
    } else if (again.length || look?.state === 'failed') lines.push({ key: 'plan', text: look?.state === 'failed' ? look.message ?? say('{planner} gave no plan.') : '', links: again });
    if (f.waits.plan) lines.push({ key: 'plan-wait', text: f.waits.plan, links: [] });
    const none = f.plan || f.waits.profiles ? undefined : noProfiles(f);
    if (none) lines.push({ key: 'profiles', text: none, links: [] });
    if (f.otherAirline) lines.push({ key: 'livery', text: f.otherAirline.replaceAll('’', "'"), tone: 'caution', links: [] });
  }
  // From and To the same is said in the sentence, and swapping them changes nothing.
  if (!f.airline && !f.plan && !f.same) {
    const from = f.from && f.to && f.fromSays && f.fromSays === f.toSays ? `${f.from} and ${f.to} are ${f.fromSays}` : [[f.from, f.fromSays], [f.to, f.toSays]].flatMap(([code, says]) => (code && says ? [`${code} is ${says}`] : [])).join(', ');
    if (from || (f.from && f.to)) lines.push({ key: 'ends', text: from && `${from}.`, links: f.from && f.to ? [{ press: 'fly.swap', text: 'Swap From and To' }] : [] });
  }
  return lines;
}

/** What an event or a controller means for the flight that is chosen, in today's words. */
function eventLines({ s, fly: f }: FormTold): FormLine[] {
  if (!(f.airline ? f.row : f.to)) return [];
  return passLines(f.from, f.to, f.airline ? f.departureAt : live.now(s), f.events, f.online, f.served).map((l, i) => ({
    key: `event-${i}`, ...(l.kind === 'atc' && { atc: true as const }), wire: 'pre.events', links: siteOf(l), text: plainly(l.kind === 'atc' ? l.words.replace(UNTIL_TOLD.network, () => calledFor('network')) : l.words),
  }));
}

/** The airport of a jumpseat, where the pilot chooses another one than that of the aircraft. */
function jumpBox({ s, fly: f, jumpseat, place }: FormTold): FormBox | null {
  const row = jumpseatRow(s, f, jumpseat.opened), to = jumpseat.to || row.offer?.icao;
  if (!row.field) return null;
  const one = (id: string | null | undefined, note: string): FormOption[] => (id ? [{ id, text: id, second: place(id).line ?? undefined, note, find: place(id).find }] : []);
  return {
    id: 'jump', label: 'Jumpseat to', press: 'fly.pick.jumpseat', wire: 'pre.case.jump', placeholder: 'Choose', search: 'Airport', airports: true, empty: 'Type the airport.', value: to ? { id: to, text: to } : undefined,
    options: [...one(row.offer?.icao, 'your aircraft stands here'), ...one(row.landed, 'you landed here last')], explain: say('{airline} moves you there. Your aircraft stays where it is.'), ...(!to && { need: true as const }),
  };
}

/** That an app is off which does a part of this flight. */
const partOf = (id: string): string => `${nameOf(id)} is off.`;

/** How a switch of the airline ended, in today's words. One that did not come about is a failure, or waits for the pilot. */
function switchOf(f: FormFly): { text: string; tone: 'plain' | 'working' | 'failed' | 'caution'; window: boolean; /** Too long to stand under another sentence. */ alone: boolean } | null {
  const { words: said, window, working } = airlineSays(f.identity), at = f.identity?.switch?.at;
  if (!said) return null;
  const failed = at && ['notPressed', 'noAnswer', 'unreadable', 'notConfirmed', 'notListed'].includes(at), asks = at ? ['signedOut', 'chooseInWindow', 'bookingOpen', 'bookingUnknown'].includes(at) : window;
  return { text: words(said), tone: working ? 'working' : failed ? 'failed' : asks ? 'caution' : 'plain', window, alone: at === 'done' && !!f.identity?.switch?.bookingNotLooked };
}

const JUMPSEAT: FormLink = { press: 'fly.jumpseat.other', text: 'Jumpseat to another airport' };
/** Who chose the flight that is filled in, for the pilot did not; or that the airline has none for it. */
function backOf(f: FormFly): StageSentence | null {
  if (!f.back || f.busy) return null;
  const { onward, at, to, airline } = f.back, whose = airline ?? airlineName(null), name = airline ?? 'Your airline';
  // Whose flight it will be is not known yet.
  if (at === 'route') return { tone: 'plain', icon: icons.planned, text: onward ? `On to ${to}.` : 'The way back.' };
  if (at === 'notListed') return { tone: 'plain', icon: null, text: onward ? `${name} lists no flight to ${to}.` : `${name} lists no flight back to ${to}.` };
  const text = onward ? (f.airline ? `On to ${to}, from ${whose}'s flights.` : `On to ${to}.`) : f.airline ? `The way back, from ${whose}'s flights.` : 'The way back.';
  return { tone: 'plain', icon: icons.planned, text };
}
/** The aircraft of that flight still come by themselves: asked for only now, the sentence would be read aloud twice. */
const craftComes = (s: Snapshot, f: FormFly): boolean => f.fleetReads || (!f.fleet && !f.fleetRefused && f.at === 'ready' && readable(s, f));

/** A case that is not in front: under the boxes, with all its presses. */
const lineOf = (c: BeforeCase): FormLine => ({ key: c.id, text: [c.sentence.text, c.sentence.second].filter(Boolean).join(' '), ...(c.wire && { wire: c.wire }), ...(c.sentence.tone === 'working' ? { work: true as const } : c.sentence.tone !== 'plain' && { tone: 'caution' as const }), links: [...(c.press ? [c.press] : []), ...c.links] });

/** Four letters that are no airport wayPoint knows, or that nobody looked up. */
export const notFound = (code: string, none: boolean): StageSentence => ({ tone: 'caution', icon: 'needs-you', text: none ? `wayPoint knows no airport ${code}.` : `wayPoint could not look up ${code}.`, second: 'Type its four letters again, or choose it from a list.' });
/** The pilot answers the airline first, and its flights come after that. */
const UNREAD: readonly CaseId[] = ['signedOut', 'asks', 'notices'];
export function formOf(told: FormTold): Form {
  const { s, fly: f, lost, asked, unknown, name } = told, off = wayOff(s, f.kind), net = f.online && netOff(s, f.kind), turn = switchOf(f), bad = turn?.tone === 'failed' || turn?.tone === 'caution';
  const needs = off ? { text: say(f.airline ? 'This flight needs {airline}, which is off.' : 'This flight needs {planner}, which is off.'), plugin: withRole(f.airline ? 'airline' : 'planner') }
    : net ? { text: say('This flight needs {network}, which is off.'), plugin: withRole('network') } : null;
  const other = needs ? [] : (live.needs(s)?.[f.scenario] ?? []), noneTo = !!asked && asked !== f.way?.to && f.airline && !f.row && tellsNone(f) && flightsTo(f, asked).length === 0;
  // The list was read and is empty: there is nothing to pick, wherever to.
  const empty = f.airline && f.listed && !f.row && listRead(f) && f.lists.view!.flights.length === 0;
  // Where the pilot picks the flight alone nothing of it is chosen here, also while another case is in front: Dispatch is there.
  // One case is in front. One that comes while a Dispatch runs waits for its end, and what is being typed is answered before one that holds nothing back.
  const cases = casesOf(s, f, told.jumpseat, told.act).filter((c) => !needs || c.id === 'unsent' || c.id === 'stillConnected'), booked = cases.find((c) => c.found && c.holds), read = offers(cases, 'fly.lists.read'), [next] = cases.filter((c) => !c.line);
  const lead = !next || needs || (next.holds ? f.busy : noneTo || unknown || f.same || (empty && next.id === 'stillConnected')) ? null : next, none = noneTo || (empty && !lead), rest = cases.filter((c) => c !== lead && !(c.holds && f.busy)), alone = !!lead && (lead.holds || !!lead.bare || cases.some((c) => c.id === 'byHand'));
  const missing = off || alone ? (lead?.id === 'unknownWay' ? 'way' : null) : empty ? null : missingOf(f), first = !f.to && !alone;
  const goneSaid: StageSentence | null = f.gone && !empty ? { tone: 'caution', icon: 'needs-you', text: `${airlineOf(f)} no longer lists ${f.gone.callsign ?? 'your flight'}.`, second: 'Choose another flight.' } : null;
  // An empty list has its own words for it.
  const back = empty ? null : backOf(f), noneBack = !f.busy && f.back?.at === 'notListed';
  const greets = first && !goneSaid && !back && !lead && !f.busy && !lost && !f.wrong && !needs && !none && !unknown && !bad && !f.same && (missing === null || missing === 'flight' || missing === 'to');
  const own = !wayOff(s, 'planned') && f.accounts.planner, noneFrom = `${airlineOf(f)} has no flight${f.leaves ? ` from ${f.leaves}` : ''}${noneTo ? ` to ${asked}` : ''}.`;
  // An airport of an event that was pressed goes with it.
  const event = !noneTo && f.eventAirport && f.eventAirport !== f.leaves ? f.eventAirport : null, ownRoute: FormLink = { press: 'fly.ownRoute', ...(event ? { text: say(`Fly to ${event} with {planner}`), args: { icao: event } } : { text: noneTo ? say('Fly it with {planner}') : 'Fly my own route' }) };
  const plain = (text: string, second?: string): StageSentence => ({ tone: 'plain', icon: null, text, ...(second && { second }) }), caution = (text: string, second?: string): StageSentence => ({ ...plain(text, second), tone: 'caution', icon: 'needs-you' });
  const more = other.length ? `${other.map((id) => partOf(id)).join(' ')} Switch it on in Settings, or do that part yourself.`
    : f.kind === 'planned' && !f.plan && f.accounts.inBrowser ? say('{planner} opens in your browser.') : f.kind === 'planned' && !f.plan && !f.accounts.generates ? say('{planner} opens on the PC. Press Generate there.') : undefined;
  const ours: StageSentence | null = f.busy ? { tone: 'working', icon: null, text: 'Starting your flight', second: 'You can leave this page.' }
    : f.wrong ? { tone: 'failed', icon: 'failed', text: f.wrong, ...(lead && { second: lead.sentence.text }) }
      : needs ? caution(needs.text)
        : turn?.tone === 'working' ? { tone: 'working', icon: null, text: turn.text, ...(lead && { second: lead.sentence.text }) } : null;
  const all = plain('Ready.', [f.airline && live.found(s)?.noBooking && `No booking open, read ${formatTime(live.found(s)!.noBooking!)}.`, more].filter(Boolean).join(' ') || undefined);
  const step: StageSentence | null = lead ? lead.sentence : none && empty ? caution(noneFrom, own ? say(noneTo ? 'You can fly it with {planner}.' : 'You can fly your own route with {planner}.') : undefined)
    : none ? caution(`${airlineOf(f)} has no flight ${f.leaves ? `from ${f.leaves} ` : ''}to ${asked}.`, [f.lists.view?.cut && 'The list is longer than wayPoint keeps.', own ? say('Take one of these, or fly it with {planner}.') : 'Take one of these.'].filter(Boolean).join(' '))
    : unknown?.why === 'looking' ? { tone: 'working', icon: null, text: `Looking up ${unknown.code}` }
    : unknown?.why === 'short' ? plain('Type all four letters, or leave it empty.')
    : unknown ? notFound(unknown.code, unknown.why === 'none')
      : goneSaid ? goneSaid
      : back ? { ...back, second: f.back!.at !== 'filled' ? undefined : missing ? (missing === 'craft' && craftComes(s, f) ? undefined : asks(f)[missing]) : lost ? undefined : all.second }
      // The line of the place stands under it. What became of a switch takes its room.
      : greets ? plain(greeting(name), turn && !turn.alone ? undefined : tip(s, flyLines[f.kind]))
        : f.same ? caution(say('From and To are the same airport. {planner} needs two.'))
          : missing ? plain(asks(f)[missing])
            : f.airline && f.from.length < 4 ? { tone: 'working', icon: null, text: "Waiting for the flight's departure airport" }
              : lost ? null : all;
  // What became of a switch leads where it went wrong, and stands under a plain sentence else. Where neither is there it has a line of its own.
  const joined = (...parts: (string | false | undefined)[]) => parts.filter(Boolean).join(' ') || undefined, leads = !ours && bad && !lead, under = !turn?.alone && !ours && !bad && !lead && step?.tone === 'plain';
  const sentence: StageSentence | null = ours ?? (leads ? { tone: turn!.tone as 'failed' | 'caution', icon: turn!.tone === 'failed' ? 'failed' : 'needs-you', text: turn!.text, ...(step && { second: joined(step === all ? !f.disabled && 'You can still press Dispatch.' : step.text, step.second) }) }
    : under && turn ? plain(step.text, joined(turn.text, step.second)) : step);
  const outSaid = f.identity?.switch?.at === 'signedOut' && cases.some((c) => c.id === 'signedOut' || (c.id === 'jumpseat' && live.jumpseatAt(s) === 'signedOut') || (c.id === 'found' && (live.found(s)?.rows[0]?.case === 'signedOut' || live.found(s)?.places.some((p) => p.why === 'signedOut'))));
  const window = { press: 'fly.airline.choose', text: 'Open the window' }, apart: FormLine[] = turn && turn.tone !== 'working' && !leads && !under ? [{ key: 'switch', text: outSaid ? 'wayPoint pressed nothing and did not switch your airline.' : turn.text, ...(bad && { tone: 'caution' as const }), links: turn.window ? [window] : [] }] : [];
  // What was found is about its own flight: no other one is picked beside it, also where another case stands in front.
  const boxed = !(off || lead?.bare || (alone && !lead?.holds) || booked), boxes = lead?.found?.looks ? [] : [wayBox(told, lead?.id === 'unknownWay'), jumpBox(told), ...(!boxed ? [] : f.airline ? [flightBox(told, read || readsUnder(s, f, read)), craftBox(told), depBox(told)] : f.kind === 'free' ? [fromBox(told), toBox(told)] : [fromBox(told), toBox(told), craftBox(told), typeBox(told), depBox(told), callBox(told), profBox(told)])]
    .flatMap((b) => (b ? [{ ...b, ...(b.id === missing && !f.busy && { need: true as const }), ...((f.busy || b.disabled) && { disabled: true as const }) }] : []));
  // The large field asks where to: a box that asks the same is not lit beside it, until an airport was typed there that has several flights.
  if ((greets || noneBack) && !asked) for (const b of boxes) delete b.need;
  const network = say('{network}'), ways = f.airline ? [...new Set(ordered(f.lists.view?.flights ?? []).map((r) => r.to))] : [...new Set((live.offerFlown(s) ?? []).filter((r) => r.from === f.from).map((r) => r.to))];
  const waits = unknown?.why === 'looking' || unknown?.why === 'short', ready = !missing && !needs && !none && !unknown && !f.disabled && (!f.airline || !f.listed || f.from.length === 4);
  const route = lead?.route ?? booked?.route ?? { from: f.from || null, to: f.to || (lead && UNREAD.includes(lead.id) && f.way?.to) || null }, far = jumpseatStep(s, f, told.act), steps = far && (lead?.id === 'jumpseat' || (far.look === 'done' && f.at === 'reading')) ? far : null;
  // The way to another airport is there also where wayPoint can't tell where the aircraft stands.
  const row = f.airline && !needs && !lead?.holds ? jumpseatRow(s, f, told.jumpseat.opened) : null, away: FormLine[] = row?.opener && !noneBack && !row.offer && !row.field ? [{ key: 'jumpseat-other', text: [row.landed && !f.lists.view?.kept && f.leaves && f.from !== f.leaves && `${airlineOf(f)} has you at ${f.leaves}.`, row.landed && `You landed last at ${row.landed}.`].filter(Boolean).join(' '), links: [JUMPSEAT] }] : [];
  // With the airport the flight came from, or was going to. Only the press of its box moves the pilot.
  const jump = noneBack && f.back!.unbooked && row?.ready && !row.offer ? { ...JUMPSEAT, args: { icao: f.back!.to } } : null, says = (text: string) => [sentence?.text, sentence?.second].some((t) => t?.includes(text)), backSaid = !!back && (f.back!.at === 'route' || says(back.text)), noneLine = empty && !!lead && !lead.holds;
  const way: Form['way'] = lead?.holds || (lead?.id === 'unsent' && lead.press) || f.busy ? null : needs ? { press: 'plg.toPlugins', text: 'Go to Plugins', args: { plugin: needs.plugin } } : none && own ? ownRoute : other.length ? { press: 'plg.toPlugins', text: 'Go to Plugins', args: { plugin: other[0] } } : null;
  // "Go to Plugins" has the place beside the sentence. Then the link stands under the boxes, as it does with the words that are there.
  const inLine = (!!back && !backSaid) || noneLine, beside = jump && !inLine && way?.press !== 'plg.toPlugins' && (backSaid || says(noneFrom)) ? jump : null, jumps = jump && !beside ? [jump] : [];
  const shows = !!lead?.links.some((l) => l.press === 'fly.lists.show');
  return {
    first, ...route, title: lead?.title ? lead.title : route.from && route.to ? `${route.from} to ${route.to}` : route.to ? `to ${route.to}` : route.from, case: lead && { id: lead.id, ...(lead.wire && { wire: lead.wire }), press: f.busy ? null : lead.press, ...(lead.found && { found: { ...lead.found, links: f.busy ? [] : lead.links } }) }, steps, greets, typed: told.typed, sentence, ...(beside && { beside }), boxes, missing,
    act: f.busy ? 'act.book' : turn?.tone === 'working' ? 'act.switch' : steps ? 'act.jumpseat' : f.airline && !f.silent && (f.at === 'reading' || f.fleetReads) ? 'act.lists' : null,
    nets: f.kind === 'free' || off || (booked && !lead?.found?.booked) || (lead?.bare && !['found', 'byHand', 'account', 'jumpseat'].includes(lead.id)) ? null : {
      options: [{ id: 'online', text: [...network].length > 12 ? 'Online' : network, icon: 'globe', ...(netOff(s, f.kind) && { disabled: true as const }) }, { id: 'offline', text: 'Offline', icon: 'power' }], value: f.online ? 'online' : 'offline', ...(f.busy && { disabled: true as const }),
    },
    dispatch: needs || none || empty || lead?.holds || (unknown && !waits) || (first && missing) ? null : { opens: missing, busy: f.busy, disabled: !missing && !ready, ...(lead?.press && !f.busy && { quiet: true as const }) },
    // Which app is off is said once the reminder is answered. Until then a way to it would stand there with no word about it.
    way,
    more: leads && turn!.window && !f.busy ? [window] : lead && !f.busy && !lead.found ? lead.links : [],
    set: alone || off ? null : setOf(f), nothingSet: f.kind === 'free' && !alone ? 'Nothing is booked, planned or filed.' : null,
    ideas: first && !off && !f.busy && f.from && ways.length && !(f.airline && f.leaves && f.leaves !== f.from) ? { label: f.airline ? `${airlineOf(f)} flies from here to` : 'Flown before', codes: ways.slice(0, 3), towns: ways.slice(0, 3).map((c) => told.place(c).town) } : null,
    // What is said stays while a Dispatch runs, but nothing of it can be pressed: all it sends would come beside the start.
    lines: [...apart, ...(alone || off || empty ? [] : withLine(s, f)), ...(noneLine ? [{ key: 'none', text: noneFrom, links: [...(own ? [ownRoute] : []), ...jumps] }] : []), ...(goneSaid && lead && boxed ? [{ key: 'gone', text: [goneSaid.text, goneSaid.second].join(' '), tone: 'caution' as const, links: [] }] : []), ...rest.map(lineOf), ...(back && !backSaid && boxed ? [{ key: 'back', text: back.text, links: jumps }] : !inLine && jumps.length ? [{ key: 'back', text: '', links: jumps }] : []), ...(off || booked || lead?.id === 'unknownWay' ? [] : linesOf(told, lead, boxed, read).filter((l) => !(shows && l.key === 'reading') && !(lead?.bare && l.key === 'ends'))), ...away, ...(alone || off ? [] : eventLines(told))].map((l) => (f.busy ? { ...l, links: l.links.map((x) => ({ ...x, disabled: true as const })) } : l)), minutes: f.airline ? minutesOf(f.row?.duration) : (f.plan ?? f.offer?.flown?.find((r) => r.from === f.from && r.to === f.to))?.blockMinutes ?? null,
  };
}
