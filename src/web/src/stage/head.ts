// The header's line: the callsign, from and to, who flies it with what, and the time. The online state has its own file (net.ts).
import { airlineName } from '../flyModel.ts';
import { callsignOf, endsOf } from '../flightPage.ts';
import type { Snapshot } from '../state.ts';
import { isAirline, navFoot, scenarioName } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { StageList } from './more.ts';

export interface StageHead {
  callsign: string | null; from: string | null; to: string | null; free: string | null;
  /** Airline and type. On the example flight that word stands in the airline's place: nobody may take it for one of theirs. */
  meta: string; clock: string;
  /** What is one press away on the callsign: how it is flown, and the aircraft's registration. */
  more: StageList;
}
const EXAMPLE = 'Example flight';

/** `typed`: the type of the aircraft stands among the values, so the head leaves it out. */
export function headOf(s: Snapshot, typed = false): StageHead {
  const { from, to } = endsOf(s), scenario = live.start(s)?.scenario, airline = isAirline(scenario) ? live.listsAirline(s) : null, example = live.source(s) === 'replay';
  const type = live.planType(s) ?? live.aircraftType(s)?.value ?? live.aircraft(s)?.value, code = live.airline(s)?.value, registration = live.planRegistration(s) ?? live.registration(s)?.value;
  return {
    // Once the pilot goes elsewhere the flight is still the booked one.
    callsign: callsignOf(s), from, to: live.goingTo(s)?.booked ?? to, free: live.flightId(s) && !from && !to ? 'Free flight' : null,
    meta: [example ? EXAMPLE : airline?.name ? airlineName(airline) : null, !typed && type].filter(Boolean).join(', '), clock: formatTime(live.now(s)),
    more: {
      title: callsignOf(s) ?? 'Flight', rows: [
        ...(example ? [{ wire: 'more.example', label: 'Flight', text: EXAMPLE }] : []),
        ...(scenario ? [{ wire: 'more.scenario', label: 'Flown with', text: scenarioName(scenario) }] : []),
        ...(airline?.name || code ? [{ wire: 'more.airline', label: 'Airline', text: airline?.name ? airlineName(airline) : String(code) }] : []),
        ...(registration ? [{ wire: 'more.registration', label: 'Registration', text: String(registration) }] : []),
      ],
    },
  };
}

/** The sim and what it does, in a word: "Paused". */
export const simOf = (s: Snapshot): { name: string; state: string; icon: string | null } => {
  const { name, state, icon } = navFoot(s);
  return { name, state, icon };
};
