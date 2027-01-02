// What the Start screen asks of the pilot for a plan: cleaning of typed text, the shapes the core checks again,
// the reason Start waits, and the times. Pure: the screen holds only what was typed.
import { SITE } from './oldNames.ts';
import { UNANSWERED } from './phrases.ts';
import type { FlightRow, OfferedAircraft, Snapshot, StartOffer } from './state.ts';
import { isOnline, scenarioFor, switchesOf, type FlightKind, type ScenarioId } from './viewModel.ts';

export const cleanRegistration = (text: string) => text.toUpperCase().replace(/[^A-Z0-9-]/g, '').slice(0, 10);
export const cleanCallsign = (text: string) => text.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 7);
export const cleanDeparture = (text: string) => text.replace(/[^0-9:]/g, '').slice(0, 5);

export const registrationOk = (text: string) => /^[A-Z0-9][A-Z0-9-]{1,9}$/.test(text);
export const typeOk = (text: string) => /^[A-Z0-9]{2,4}$/.test(text);
export const callsignOk = (text: string) => text === '' || /^[A-Z0-9]{2,7}$/.test(text);

/** `1040` and `10:40` give `10:40`; anything else gives null. */
export function normaliseDeparture(text: string): string | null {
  const m = /^(\d{2}):?(\d{2})$/.exec(text.trim());
  if (!m || Number(m[1]) > 23 || Number(m[2]) > 59) return null;
  return `${m[1]}:${m[2]}`;
}

const pad = (n: number) => String(n).padStart(2, '0');

/** The UTC hours and minutes of a time. */
export function clock(iso: string): string {
  const at = new Date(iso);
  return `${pad(at.getUTCHours())}:${pad(at.getUTCMinutes())}`;
}

/** Minutes from now to the nearest occurrence of the time of day, within 12 hours either side. */
export function minutesFrom(nowIso: string, hhmm: string): number {
  const [h, m] = hhmm.split(':').map(Number);
  const day = 1440;
  const now = new Date(nowIso);
  const nowMin = now.getUTCHours() * 60 + now.getUTCMinutes() + now.getUTCSeconds() / 60;
  let diff = (h * 60 + m - nowMin) % day;
  if (diff > day / 2) diff -= day;
  if (diff < -day / 2) diff += day;
  return Math.round(diff);
}

export function inWords(minutes: number, about = false): string {
  const n = Math.abs(minutes);
  const words = n >= 120 ? `${Math.floor(n / 60)} h${n % 60 ? ` ${n % 60} min` : ''}` : `${n} min`;
  return minutes < 0 ? `${words} ago` : about ? `in about ${words}` : `in ${words}`;
}

export interface Typed {
  /** The entry picked from the list, as it was shown. */
  pick: OfferedAircraft | null;
  another: boolean;
  registration: string | null;
  type: string | null;
  /** The registration the typed type was chosen for; a type is used only for that registration. */
  typeFor: string | null;
  anotherType: boolean;
  callsign: string | null;
  departure: string | null;
}
export const nothingTyped: Typed = { pick: null, another: false, registration: null, type: null, typeFor: null, anotherType: false, callsign: null, departure: null };

/** From and To. `from` null is untouched (the airport wayPoint suggests), '' is cleared by the pilot. */
/** From or To while it is typed: the text, and its airport once the text is the code of one. */
export interface TypedEnd { text: string; code: string | null }

export interface RouteDraft { from: string | null; to: string; fromBy?: RouteBy; toBy?: RouteBy }
/** Who gave a value of the route: the pilot, a route flown before, an idea of Insights, the flight that was cancelled, or what wayPoint suggests. */
export type RouteBy = 'typed' | 'flown' | 'event' | 'idea' | 'kept' | 'offered' | 'suggested';

/** What was picked for an airline's flight: the row of its list, the aircraft, and the time the pilot chose. */
export interface AirlineDraft {
  row: { to: string; callsign: string | null; departs: string | null } | null;
  /** That flight as its list had it: it stays in the box while a list of another airport is there. */
  seen?: { row: FlightRow; airline: string | null } | null;
  fleet: string | null;
  /** The instant, so that its day stays; `listed`: it is the time of that row. Null: company time. */
  departure: { at: string; listed: boolean } | null;
}

/** What was typed for a flight with a plan and no airline. A plan that is used is only named here: none of its values is copied. */
export interface PlannedDraft extends RouteDraft {
  typed: Typed;
  /** The pilot's saved airframe at the planner. */
  airframe: string | null;
  /** The planner's profile picked here, and the aircraft it was picked for. */
  profile?: { of: string; id: string } | null;
  /** The type picked under "Aircraft type". */
  simType: string | null;
  /** The id of the plan already made that "Use this plan" took. */
  planId: string | null;
  /** Its two airports: a newer plan between them is the same flight, and any other is the pilot's to take. */
  planFor?: { from: string; to: string } | null;
}

/**
 * All that Fly and Flows hold: kept by the page above them, so a lock that covers them does not lose it. Each scenario has
 * its own part, and nothing typed in one shows in another.
 */
export interface StartDraft {
  /** The scenario chosen on Fly; null until the pilot chooses. */
  scenario: ScenarioId | null;
  /** The flow looked at on Flows; null until one is chosen there. */
  picked: ScenarioId | null;
  /** Flows' second switch, held while a free flight hides it. */
  online?: boolean;
  /** Fly: the network of each kind of flight that was chosen here. */
  nets?: { airline?: boolean; planned?: boolean };
  airline: AirlineDraft;
  planned: PlannedDraft;
  free: RouteDraft;
}
export const emptyDraft: StartDraft = {
  scenario: null, picked: null,
  airline: { row: null, fleet: null, departure: null },
  planned: { from: null, to: '', typed: nothingTyped, airframe: null, simType: null, planId: null },
  free: { from: null, to: '' },
};

/** Fly before anything is touched: what a cancelled flight had, in the scenario it belonged to, else nothing. */
export function draftOf(offer?: StartOffer): StartDraft {
  const kept = offer?.kept;
  if (!kept) return emptyDraft;
  const { kind } = switchesOf(kept.scenario);
  const base: StartDraft = { ...emptyDraft, scenario: kept.scenario, ...(kind === 'free' ? {} : { nets: { [kind]: isOnline(kept.scenario) } }) };
  if (kind === 'free') return { ...base, free: { from: kept.from, to: kept.to ?? '', fromBy: 'kept', toBy: 'kept' } };
  // The airline's list gives the rest of the flight again. Its time is chosen anew.
  if (kind === 'airline') return { ...base, airline: { row: kept.row ?? null, fleet: kept.row ? kept.registration : null, departure: null } };
  // The plan's own values are read from the plan again, never typed in.
  if (kept.planId) return { ...base, planned: { ...emptyDraft.planned, planId: kept.planId, planFor: kept.to ? { from: kept.from, to: kept.to } : null } };
  const departure = kept.departureTime;
  let typed: Typed = { ...nothingTyped, departure };
  if (kept.registration !== null) {
    // A type found for a listed aircraft can't be chosen over: one that differs from the kept type is not picked.
    const entry = offer.aircraft.find((a) => a.registration === kept.registration
      && (a.typeFrom !== 'found' || kept.aircraftType === null || a.aircraftType === kept.aircraftType));
    typed = {
      ...typed, pick: entry ?? null, another: !entry, registration: entry ? null : kept.registration,
      type: kept.aircraftType, typeFor: kept.registration,
      // An empty one was the pilot's choice.
      callsign: kept.callsign ?? '',
    };
  }
  return { ...base, planned: { from: kept.from, to: kept.to ?? '', fromBy: 'kept', toBy: 'kept', typed, airframe: kept.airframe ?? null, simType: null, planId: null } };
}

/** Before the first flight nobody has flown on the network, so it is Offline until the pilot chooses it: wayPoint never takes it by itself. After that it is as useFly.ts has it. */
export function neverByItself(draft: StartDraft, featured: string | null | undefined, kinds: { airline: boolean; planned: boolean }): StartDraft {
  if (featured) return draft;
  const mine = draft.scenario ? switchesOf(draft.scenario) : null, on = !!mine?.online || Object.values(draft.nets ?? {}).some(Boolean), nets = { ...draft.nets };
  for (const kind of ['airline', 'planned'] as const) if (nets[kind] === undefined && mine?.kind !== kind) nets[kind] = on;
  return { ...draft, nets, scenario: draft.scenario ?? scenarioFor(kinds.airline ? 'airline' : kinds.planned ? 'planned' : 'free', false) };
}

/** The pilot's choice, else the last flight's scenario, else the first the setup has. */
export const scenarioOf = (draft: StartDraft, setup: Snapshot['setup']): ScenarioId => draft.scenario ?? setup.featured as ScenarioId | null
  ?? scenarioFor(setup.airline === 'saved' ? 'airline' : setup[SITE.planner] === 'saved' ? 'planned' : 'free', setup[SITE.network] === 'saved');
/** The network of each kind of flight, its own choice: the one made here, else the last flight's, else on once it is set up. */
export function networkOn(draft: StartDraft, setup: Snapshot['setup'], of: FlightKind): boolean {
  const now = scenarioOf(draft, setup), last = setup.featured ? switchesOf(setup.featured) : null;
  return of !== 'free' && (draft.nets?.[of] ?? (switchesOf(now).kind === of ? isOnline(now) : last?.kind === of ? last.online : setup[SITE.network] === 'saved'));
}

/**
 * Fly with two airports filled in: as the pilot's own flight with a plan, or as a free one without a planner (`plans`). The airline's flights come only
 * from its list, so none of them is filled in. Null: something else is filled in already, or a booking is open at the airline (`booked`), and it stays as it is; only an idea from before makes room.
 */
export function withRoute(draft: StartDraft, setup: Snapshot['setup'], { from, to }: { from: string; to: string }, plans: boolean, booked = false): StartDraft | null {
  const shown = switchesOf(scenarioOf(draft, setup)).kind, kind = plans && shown !== 'free' ? 'planned' : 'free', { airline, planned } = draft;
  const other = (r: RouteDraft) => (r.from !== null && r.from !== from && r.fromBy !== 'idea') || (r.to !== '' && r.to !== to && r.toBy !== 'idea'), route: RouteDraft = { from, to, fromBy: 'idea', toBy: 'idea' };
  const held = { airline: booked || Object.values(airline).some((v) => v !== null), planned: planned.planId !== null || other(planned), free: other(draft.free) };
  if (held[shown] || held[kind]) return null;
  const next = { ...draft, [kind]: { ...draft[kind], ...route } };
  return shown === kind ? next : { ...next, scenario: scenarioFor(kind, networkOn(draft, setup, kind)), ...(kind === 'planned' && { nets: { ...draft.nets, planned: networkOn(draft, setup, kind) } }) };
}

const NOT = { held: 'Something else is filled in there. It stays as you left it.', unknown: "wayPoint doesn't know both airports.", unanswered: UNANSWERED };
/** Said on Fly where an idea was not taken. */
export const notTaken = (from: string, to: string, why: keyof typeof NOT) => ({ title: `${from} to ${to} is not filled in`, body: NOT[why], lasting: true });

/** What is on screen: typed text, else what the offer says. */
export interface Fields {
  entries: OfferedAircraft[];
  /** The aircraft row's choice: the entry shown as picked, or null. */
  selected: OfferedAircraft | null;
  listed: boolean;
  /** The registration input is drawn (no entries, or "Another aircraft"). */
  typesRegistration: boolean;
  registration: string;
  /** The type row is drawn. */
  needsType: boolean;
  type: string;
  typeRemembered: boolean;
  callsign: string;
  departure: string;
}

/** @param pass The registration that is not chosen for the pilot, even when it is the only one. */
export function fieldsOf(offer: StartOffer | undefined, typed: Typed, pass: string | null = null): Fields {
  const entries = offer?.aircraft ?? [];
  // Typing wins over the list: a typed registration stays when the list gets its first entry.
  // A held pick survives its entry leaving the list.
  const typesRegistration = (entries.length === 0 && !typed.pick) || typed.another || typed.registration !== null;
  // One entry is chosen for the pilot only once the scan has ended; with several none is.
  const alone = offer && offer.scan !== 'looking' && entries.length === 1 && !typed.pick && entries[0].registration !== pass ? entries[0] : null;
  const selected = typesRegistration ? null : typed.pick ?? alone;
  const registration = typesRegistration ? typed.registration ?? '' : selected?.registration ?? '';
  const known = typesRegistration ? offer?.rememberedTypes[registration] ?? null : null;
  const base = typesRegistration ? (known ? { type: known, from: 'remembered' as const } : null)
    : selected ? { type: selected.aircraftType, from: selected.typeFrom } : null;
  const needsType = registration !== '' && base?.from !== 'found' && (typesRegistration ? registrationOk(registration) : !!selected);
  // A chosen type counts only while the type row is drawn and only for the aircraft it was chosen for.
  const typedType = needsType && typed.type !== null && typed.typeFor === registration ? typed.type : null;
  return {
    entries, selected, listed: entries.length > 0 || !!typed.pick, typesRegistration, registration,
    needsType, type: typedType ?? base?.type ?? '', typeRemembered: base?.from === 'remembered' && typedType === null,
    callsign: typed.callsign ?? offer?.callsign ?? '',
    departure: typed.departure ?? (offer ? clock(offer.departureTime) : ''),
  };
}

/** The post, once nothing is missing. */
export function fieldsPost(f: Fields, airline = false) {
  const post = { registration: f.registration, aircraftType: f.type, departureTime: normaliseDeparture(f.departure)! };
  // The airline gives the callsign: none is sent.
  return airline ? post : { ...post, callsign: f.callsign };
}

/** Company time, about what the airline's form fills in, and as soon as possible: ten minutes from now up to the next five. */
export function soonest(now: string): string {
  const five = 5 * 60_000;
  return new Date(Math.ceil((Date.parse(now) + 10 * 60_000) / five) * five).toISOString();
}

export const HOUR = 3_600_000;

/** The nearest moment it is that time of day, up to half a day off either way. */
export function nearest(nowIso: string, hhmm: string): string {
  const now = Date.parse(nowIso), day = 86_400_000, [h, m] = hhmm.split(':').map(Number), at = Math.floor(now / day) * day + (h * 60 + m) * 60_000;
  return new Date([at - day, at, at + day].sort((a, b) => Math.abs(a - now) - Math.abs(b - now))[0]).toISOString();
}

