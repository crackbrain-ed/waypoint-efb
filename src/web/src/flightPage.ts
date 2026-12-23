// What stands around the open leg: the boxes under it with what each leaves out, and the header's one line. Pure.
import type { AheadItem } from './flightScreen.ts';
import { fixItems } from './planScreen.ts';
import { flightBand, type Band } from './flightBand.ts';
import { flownType } from './wallpaperAircraft.ts';
import { openLeg, runwayOf, type OpenLeg } from './openLeg.ts';
import { airlineName } from './flyModel.ts';
import type { AirportWeather, Snapshot } from './state.ts';
import { formatTime, hasPlan, isAirline, isOnline, networkOf, scenarioName } from './viewModel.ts';
import { sectorCard, type SectorCardView } from './sectorWeather.ts';
import { weatherCard, type Told, type WeatherCardView } from './weatherWords.ts';

const MOST_AHEAD = 3;
const departing = ['prepare', 'taxiOut'], arriving = ['cruise', 'descent', 'approach', 'taxiIn'];

/** The airport whose weather matters now: the departure until take-off, the arrival from cruise on. In the climb the sector's stands alone. */
export function weatherAt(leg: OpenLeg['leg'], s: Snapshot): AirportWeather | null {
  const weather = s.flight?.weather;
  return (departing.includes(leg) ? weather?.departure : arriving.includes(leg) ? weather?.arrival : null) ?? null;
}

/** The weather box beside the open leg: the weather whole; only the runway and the approach are left out where the leg shows them. */
export function legWeather(leg: OpenLeg, s: Snapshot): WeatherCardView | null {
  const w = weatherAt(leg.leg, s);
  if (!w) return null;
  const shown = (key: string) => leg.values.find((v) => v.key === key && v.value && v.measure.source !== 'MSFS');
  const told: Told = [];
  const runway = runwayOf(departing.includes(leg.leg) ? s.flight?.network?.departure : s.flight?.network?.arrival, departing.includes(leg.leg));
  // On approach the picture itself carries the runway and the letter of the ATIS.
  const drawn = leg.leg === 'approach';
  if (shown('runway') || drawn) told.push('runway');
  if (shown('runway')?.plan?.includes('approach')) told.push('approach');
  const card = weatherCard(w, told, runway.from === 'atis' ? runway.runway : null);
  return drawn ? { ...card, letter: null } : card;
}

/** "On this sector", in climb and cruise: what the sim has at the aircraft, then the plan's winds and the warnings up to the next gate. */
export function legSector(leg: OpenLeg, s: Snapshot, lost: boolean): SectorCardView | null {
  const flight = s.flight;
  if (!leg.here || flight?.status !== 'open') return null;
  return sectorCard(leg.here, flight.plan && hasPlan(flight.start?.scenario) ? flight.sector ?? null : 'noPlan', lost);
}

/** Both airports' weather whole, under the ticket. */
export function ticketWeather(s: Snapshot): WeatherCardView[] {
  const weather = s.flight?.weather;
  if (!weather) return [];
  const inUse = (airport: Parameters<typeof runwayOf>[0], leaves: boolean) => {
    const use = runwayOf(airport, leaves);
    return use.from === 'atis' ? use.runway : null;
  };
  return [weatherCard(weather.departure, [], inUse(s.flight?.network?.departure, true)),
    ...(weather.arrival ? [weatherCard(weather.arrival, [], inUse(s.flight?.network?.arrival, false))] : [])];
}

export interface FlightPage {
  band: Band; leg: OpenLeg;
  callsign: string | null; route: string | null;
  /** The booked aircraft's type, from the plan or as typed; null when nobody named it. */
  type: string | null;
  letterAt: string | null;
  /** The two ends, from the plan or as typed: the city drawn at the stand. Null where nobody named one. */
  ends: Ends;
  sector: SectorCardView | null;
  weather: WeatherCardView | null;
  /** The next waypoints, in the climb only. */
  ahead: AheadItem[];
}

export const callsignOf = (s: Snapshot): string | null => s.flight?.plan?.callsign ?? s.flight?.values?.callsign?.value ?? null;

export interface Ends { from: string | null; to: string | null }

export function endsOf(s: Snapshot): Ends {
  const f = s.flight;
  return { from: f?.plan?.from ?? f?.start?.from ?? null, to: f?.plan?.to ?? f?.start?.to ?? null };
}

export function routeOf(s: Snapshot): string | null {
  const { from, to } = endsOf(s);
  return from && to ? `${from} to ${to}` : from ? `From ${from}` : null;
}

export function flightPage(s: Snapshot, lost: boolean): FlightPage {
  const leg = openLeg(s, lost);
  const arrival = s.flight?.weather?.arrival;
  const place = leg.leg === 'climb' && s.flight?.place && !('cantTell' in s.flight.place) ? s.flight.place : null;
  return {
    band: flightBand(s, lost), leg, callsign: callsignOf(s), route: routeOf(s), ends: endsOf(s),
    type: flownType(s.flight),
    letterAt: arrival?.source === 'atis' && arrival.at ? formatTime(arrival.at) : null,
    sector: legSector(leg, s, lost), weather: legWeather(leg, s),
    ahead: place ? fixItems({ ...place, upcoming: place.upcoming.filter((f) => !['TOC', 'TOD'].includes(f.ident)).slice(0, MOST_AHEAD) }).map(({ min, ...item }) => (lost ? item : { ...item, min })) : [],
  };
}

/** The type and the registration as one: "XTWN X-EXMP"; what the sim has loaded where the flight names none. */
export function aircraftOf(s: Snapshot): string | null {
  const { plan, values } = s.flight ?? {};
  const named = [plan?.aircraftIcao ?? values?.aircraftType?.value, plan?.registration ?? values?.registration?.value].filter(Boolean).join(' ');
  const loaded = s.values.aircraft?.value;
  return named || (typeof loaded === 'string' ? loaded : null);
}

/** The header's line after the route: who flies it, on which network, and the aircraft. */
export function headerMeta(s: Snapshot): string {
  const { flight, recorder, source } = s;
  const byItself = recorder.state === 'recording' || (recorder.state === 'waiting' && !!flight && !flight.interruption);
  const scenario = flight?.start?.scenario;
  const airline = isAirline(scenario) ? s.lists?.airline : null;
  return [
    source === 'replay' ? 'Example flight' : null,
    airline?.name ? `${airlineName(airline)}${isOnline(scenario) ? ` on ${networkOf(scenario)}` : ', offline'}` : scenario ? scenarioName(scenario) : byItself ? 'Tracking by itself' : null,
    aircraftOf(s),
  ].filter(Boolean).join(' · ');
}
