// The way from a number in a sentence to the flights behind it. The core gives the set (Insights/FlightSet.cs); a number without one is plain text.
import { numberText, plural } from '../../insights.ts';

/** A number in a sentence, by what stands right before it. */
export interface Way { before: string; text: string; name: string; n: number; set: string }
/** The way from a count, where the core gave one. A 0 has none. */
export function wayTo<Count extends string>(sets: { [Name in Count]?: string } | null | undefined, count: Count, n: number | null | undefined, before = ''): Way[] {
  const set = sets?.[count];
  if (!set || !n) return [];
  const text = numberText(n);
  return [{ before, text, name: `${text}, show ${n === 1 ? 'this flight' : 'these flights'}`, n, set }];
}
/** For what has a way only at times. */
export const having = (ways: Way[]): { ways?: Way[] } => (ways.length ? { ways } : {});
/** A press of its own, for a number in a drawing: "Show 3 flights". */
export interface Shown { text: string; n: number; set: string }
export const showOf = (sets: { flights?: string } | null | undefined, n: number, when = ''): Shown[] => wayTo(sets, 'flights', n).map(({ set }) => ({ text: `Show ${plural(n, 'flight')}${when}`, n, set }));
