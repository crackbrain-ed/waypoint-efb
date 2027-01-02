// Filling the form before a flight for the pilot: one wanted route, its flight in the airline's list, and never over what the pilot chose. Pure.
import { ordered, sameRow, type Key } from './airlineRows.ts';
import { emptyDraft, type StartDraft } from './startFields.ts';
import type { AirlineLists, FlightRow, Suggestion } from './state.ts';
import type { FlightKind } from './viewModel.ts';

export interface Wanted { from: string; to: string; aircraftType: string | null }

/** Null: nothing is to be filled in. An open booking is none of it: it is flown by its own press. */
export const wantedOf = (s: Suggestion | undefined): Wanted | null =>
  (s && (s.kind === 'wayBack' || s.kind === 'plannedAirport') && s.from && s.to ? { from: s.from, to: s.to, aircraftType: s.aircraftType } : null);

/** A part of the draft is another object from the first thing that was put into it, or taken out again. */
export const blank = (draft: StartDraft): boolean => (['airline', 'planned', 'free'] as const).every((part) => draft[part] === emptyDraft[part]);

/** unread: nobody knows whether the airline flies it. otherDay: it does, but not today. gone: the flight that was filled in is no longer listed. */
export type Match = { at: 'picked'; row: FlightRow } | { at: 'notListed' | 'otherDay' | 'gone' | 'unread'; row: null };

const isType = (row: FlightRow, type: string | null) => !!type && row.types.some((t) => t.toUpperCase().split(/[^A-Z0-9]+/).includes(type));
const LATER = Number.MAX_SAFE_INTEGER;
const ahead = (row: FlightRow, now: string) => { const at = row.scheduledAt ? Date.parse(row.scheduledAt) : NaN; return at > Date.parse(now) ? at : LATER; };

/** The airline's flight for the route, never one of another day: those known to fly today, with the same type of aircraft first, then the next to leave. `held`: the one filled in before. It stays, and no other takes its place. */
export function matchOf(want: Wanted, view: AirlineLists | null, now: string, held: Key | null): Match {
  if (!view || view.open || view.from !== want.from) return { at: 'unread', row: null };
  const rows = ordered(view.flights).filter((r) => r.to === want.to && (r.from ?? view.from) === want.from);
  if (held) { const row = rows.find((r) => sameRow(r, held)); return row ? { at: 'picked', row } : { at: 'gone', row: null }; }
  if (!view.kept && view.at !== 'ready') return { at: 'unread', row: null };
  const [row] = rows.filter((r) => r.today !== false).sort((a, b) => Number(b.today === true) - Number(a.today === true) || Number(isType(b, want.aircraftType)) - Number(isType(a, want.aircraftType)) || ahead(a, now) - ahead(b, now));
  if (!row && rows.length) return { at: 'otherDay', row: null };
  return row ? { at: 'picked', row } : { at: view.kept || view.cut ? 'unread' : 'notListed', row: null };
}

/** `offered`: where From stands by itself. The same draft comes back where nothing is filled in. */
export function fillIn(draft: StartDraft, kind: FlightKind, want: Wanted, row: FlightRow | null, offered: string | null): StartDraft {
  if (kind === 'airline') return row ? { ...draft, airline: { ...draft.airline, row: { to: row.to, callsign: row.callsign, departs: row.departs } } } : draft;
  if (offered && offered !== want.from) return draft;
  return { ...draft, [kind]: { ...draft[kind], ...(!offered && { from: want.from, fromBy: 'offered' }), to: want.to, toBy: 'suggested' } };
}
