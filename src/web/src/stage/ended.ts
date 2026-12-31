// How a flight ended that did not go as planned. The core judges it; a flight that ended as planned has nothing to say here.
import type { Ended } from '../state.ts';

const WORDS: Record<Ended['kind'], string> = {
  returned: 'Turned back', diverted: 'Diverted', awayFromAirport: 'Landed away from any airport', stoppedInFlight: 'Stopped in flight', stoppedAfterLanding: 'Stopped after landing',
};
/** Where the route beside it names the airport already. */
export const endedWord = ({ kind }: Ended): string => WORDS[kind];
/** "Turned back to XEXA". */
export const endedSay = ({ kind, airport }: Ended): string => (airport ? `${WORDS[kind]} ${kind === 'stoppedAfterLanding' ? 'at' : 'to'} ${airport}` : WORDS[kind]);
export const wasStopped = ({ kind }: Ended): boolean => kind === 'stoppedInFlight' || kind === 'stoppedAfterLanding';
