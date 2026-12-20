// While wayPoint isn't answering nobody knows whether a read still runs: the page then shows none (reading.ts).
import type { Snapshot } from './state.ts';

/** Said where a read was under way. */
export const SILENT = "Can't tell: wayPoint isn't answering.";

/** The last snapshot without the reads it told of. */
export function withoutReads(s: Snapshot): Snapshot {
  const { flight, offer, sessions } = s;
  return {
    ...s,
    flight: flight?.planRead?.state === 'checking' ? {
      ...flight, planRead: { ...flight.planRead, state: 'idle' },
      // The core's own words for this ask are those of the read.
      asks: flight.asks?.map((a) => (a.id === 'makePlan' && !a.window ? { ...a, title: 'Your plan', line: SILENT } : a)),
    } : flight,
    offer: offer?.planLook?.state === 'checking' ? { ...offer, planLook: undefined } : offer,
    sessions: sessions && Object.fromEntries(Object.entries(sessions).map(([site, at]) => [site, at === 'checking' ? 'cantTell' : at])),
  };
}
