// The real flight on this route, as a row of what is one press away around the flight. The words are those of the page of today (twin.ts).
import type { Snapshot } from '../state.ts';
import { twinLine } from '../twin.ts';
import { calledFor, plain, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { ListRow } from './dialogs.ts';

/** The look-ups that failed and that the pilot can repair, each with its words for a service nobody names. */
const failed: Record<string, [named: string, unnamed: string]> = {
  badKey: ['{realFlights} did not accept your key.', 'your key was not accepted.'],
  noCredits: ['your {realFlights} account has no credits left.', 'your account has no credits left.'],
  ceiling: ['your monthly {realFlights} limit is reached.', 'your monthly limit is reached.'],
};

/** `newKey`: the key was refused, and a new one repairs it. */
export interface RealRow { row: ListRow; newKey: boolean }

/** Null where nothing is said today either. The credit is part of the text, so that the data never stands without it. */
export function realRow(s: Snapshot): RealRow | null {
  const real = live.realFlight(s), line = twinLine(real);
  if (!real || !line) return null;
  const why = real.outcome === 'cantTell' ? failed[real.why!] : null;
  // The label says "Real flight" already.
  const words = why ? `Not looked up: ${say(why[calledFor('realFlights') === plain.realFlights ? 1 : 0])}`
    : line.words.replace(/^Real flight (.)/, (_, first: string) => first.toUpperCase()).replaceAll(' · ', ', ');
  return { row: { wire: 'more.real', label: 'Real flight', text: line.attribution ? `${words.replace(/\.$/, '')}. ${line.attribution}` : words }, newKey: line.repair !== undefined };
}
