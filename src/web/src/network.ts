// What the screens draw from VATSIM's data: the runway the ATIS names, the airport card, who is online and the
// briefing. A figure the data doesn't give says so and why.
import type { AlsoRow, Vital } from './flightScreen.ts';
import type { AirportNetwork, Network } from './state.ts';
import { formatAge, formatTime } from './viewModel.ts';

const METHOD = 'The runway is taken from the ATIS text as given.';

/** The runways the ATIS names for this end of the flight; where it names several, the plan's one if among them. */
function runways(airport: AirportNetwork, departing: boolean): { all: string[]; shown: string | null } {
  const all = departing ? airport.atis.departure : airport.atis.landing;
  const planned = airport.plannedRunway;
  return { all, shown: planned && all.includes(planned) ? planned : all[0] ?? null };
}

export const why = (network: Network) => network.why ?? 'wayPoint has no fresh ATIS.';
const atisName = (airport: AirportNetwork) => (airport.atis.letter ? `ATIS ${airport.atis.letter}` : 'ATIS');

/** `told` is how the frame words the ATIS beside the figure. */
export function runwayVital(
  network: Network, airport: AirportNetwork, departing: boolean, label: string, told: 'prepare' | 'taxi' | 'descent' | 'approach', now: string,
): Vital {
  const { atis, plannedRunway: planned } = airport;
  const base = { key: 'runway', label, icon: 'runway' };
  const age = atis.readAt ? `ATIS read ${formatAge(atis.readAt, now)}` : 'no reading';
  const measure = { source: `VATSIM data: ${airport.icao} ${atisName(airport)}`, age, stale: false, method: METHOD };
  if (atis.state === 'cantTell') {
    return { ...base, value: null, state: 'unknown', flag: 'VATSIM not read', plan: why(network), measure: { ...measure, source: 'None' } };
  }
  if (atis.state === 'none') {
    const at = { source: 'SimBrief plan', age: `No ATIS online at ${airport.icao}`, stale: false, method: "The plan's runway: no ATIS says which is in use." };
    return planned
      ? { ...base, label: 'Runway', value: [{ text: planned }], state: 'plan', flag: 'plan', also: 'No ATIS online', plan: "The plan's runway, not a reading.", measure: at }
      : { ...base, label: 'Runway', value: null, state: 'unknown', flag: 'No ATIS online', measure: at };
  }
  const { shown } = runways(airport, departing);
  const name = atisName(airport);
  if (!shown) {
    return { ...base, value: null, state: 'unknown', flag: 'No runway read', also: name, plan: 'The ATIS names no runway wayPoint can read.', measure };
  }
  const differs = planned !== null && shown !== planned;
  const vital: Vital = { ...base, value: [{ text: shown }], state: 'ok', measure };
  const same = planned !== null && !differs;
  if (told === 'prepare') {
    return { ...vital, also: name, plan: differs ? `${planned} is the plan's runway.` : same ? "The plan's runway too." : undefined };
  }
  const words = differs ? `${planned} is the plan's runway.`
    : !same ? '' : told === 'taxi' ? 'Same runway as the plan.' : told === 'descent' ? "The plan's runway." : '';
  return { ...vital, plan: words ? `${name}. ${words}` : `${name}.` };
}

export interface AirportCard { kind: 'Departure' | 'Arrival'; icon: string; code: string; head: string; notes: string[] }

const position = (icao: string, name: string) => (name.startsWith(`${icao} `) ? name.slice(icao.length + 1) : name);

export function airportCard(network: Network, airport: AirportNetwork, departing: boolean): AirportCard {
  const { atis, icao, plannedRunway: planned, online } = airport;
  const { all } = runways(airport, departing);
  const head = atis.state === 'cantTell' ? 'ATIS not read'
    : atis.state === 'none' ? 'No ATIS online'
      : [atisName(airport), all.length ? `${departing ? 'departing' : 'landing'} ${all.join(' and ')}` : ''].filter(Boolean).join(' · ');
  const notes = [
    atis.state === 'cantTell' ? why(network) : '',
    planned ? `${planned} is the plan's runway.` : '',
    !online ? `Online at ${icao}: VATSIM not read.` : online.length === 0 ? `Nobody is online at ${icao}.`
      : `Online at ${icao}: ${online.map((o) => `${position(icao, o.name)} ${o.frequency}`).join(', ')}.`,
  ].filter(Boolean);
  return { kind: departing ? 'Departure' : 'Arrival', icon: departing ? 'takeoff' : 'landing', code: icao, head, notes };
}

const positionIcon = (name: string) => (name.endsWith(' Tower') ? 'tower' : 'headset');

/** One row per controller, with the frequency. */
export const controllerRows = (airport: AirportNetwork, network: Network): AlsoRow[] => (airport.online === null
  ? [{ key: 'online-unknown', icon: 'headset', label: `Online at ${airport.icao}`, value: 'VATSIM not read', note: why(network), state: 'unknown' }]
  : airport.online.map((o) => (
    { key: `online-${o.name}-${o.frequency}`, icon: positionIcon(o.name), label: o.name, value: o.frequency, note: 'online' }
  )));

/** One row for the airport: the positions, with frequencies when the frame draws them. */
export function onlineRow(airport: AirportNetwork, frequencies: boolean, network: Network): AlsoRow | null {
  const { online, icao } = airport;
  // A silent feed is not an empty list.
  if (online === null) return { key: 'online', icon: 'headset', label: `Online at ${icao}`, value: 'VATSIM not read', note: why(network), state: 'unknown' };
  if (!online.length) return null;
  return {
    key: 'online', icon: 'headset', label: `Online at ${icao}`,
    value: online.map((o) => (frequencies ? `${position(icao, o.name)} ${o.frequency}` : position(icao, o.name))).join(', '),
  };
}

export interface Briefing {
  sub: string;
  /** `none` is said where there is no value. */
  runway: { label: string; value: string | null; none: string; badge: string | null; plan: boolean; line: string };
  squawk: { code: string | null; note: string };
  online: { title: string; rows: { name: string; frequency: string }[]; empty: string | null };
}

export function briefing(network: Network): Briefing {
  const airport = network.departure;
  const { atis, icao, plannedRunway: planned, online } = airport;
  const { shown } = runways(airport, true);
  const runway: Briefing['runway'] = atis.state === 'none'
    ? { label: 'Planned runway', value: planned, none: 'Not on the plan', badge: null, plan: planned !== null, line: `No ATIS online at ${icao}, so the runway in use is not known.` }
    : atis.state === 'cantTell'
      ? { label: 'Runway in use', value: null, none: 'VATSIM not read', badge: null, plan: false, line: why(network) }
      : {
        label: 'Runway in use', value: shown, none: 'No runway read', badge: atisName(airport), plan: false,
        line: !shown ? 'The ATIS names no runway wayPoint can read.' : !planned ? ''
          : shown === planned ? "Same as the plan's runway." : `${planned} is the plan's runway.`,
      };
  const code = network.squawk?.assigned ?? null;
  return {
    sub: `${icao}, from public data`,
    runway,
    squawk: {
      code,
      note: code ? 'assigned' : network.state === 'unknown' ? `VATSIM not read. ${why(network)}` : 'Shows once a controller assigns it',
    },
    online: {
      title: `Online at ${icao}`, rows: online ?? [],
      empty: !online ? `VATSIM not read. ${why(network)}` : online.length === 0 ? `Nobody is online at ${icao}.` : null,
    },
  };
}

/** A differing filing: what was filed beside what the plan says, one sentence for each difference. */
export function filingDiffer(network: Network, madeAt: string) {
  const { filing } = network;
  const [first] = filing.differences;
  const title = filing.differences.map((d) => `Filed ${d.filed}. The plan says ${d.planned}.`).join(' · ');
  const at = filing.filedAt ? `, ${formatTime(filing.filedAt)}` : '';
  return {
    title,
    sides: [
      { label: `Filed on VATSIM${at}${filing.callsign ? ` as ${filing.callsign}` : ''}`, icon: 'radio-tower', code: first.filed, plain: true },
      { label: `The plan in SimBrief, made ${formatTime(madeAt)}`, icon: 'route', code: first.planned, plain: true },
    ],
    line: filing.same ? 'Airports, alternate, aircraft and route are the same.' : '',
  };
}
