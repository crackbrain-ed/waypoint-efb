// The way from a number in a sentence to the flights behind it. The core gives the set (Insights/FlightSet.cs); a number without one is plain text.
import { setSaid } from './conditions.ts';
import { numberText, plural } from '../../insights.ts';

/** A number in a sentence, or the word for it, by what stands right before it. */
export interface Way { before: string; text: string; name: string; n: number; set: string }
/** The way from a count, where the core gave one. A 0 has none. `text`: how the sentence says the number. */
export function wayTo<Count extends string>(sets: { [Name in Count]?: string } | null | undefined, count: Count, n: number | null | undefined, before = '', text = n ? numberText(n) : ''): Way[] {
  const set = sets?.[count];
  if (!set || !n) return [];
  return [{ before, text, name: `${text}, show ${n === 1 ? 'this flight' : 'these flights'}: ${setSaid(set)}`, n, set }];
}
/** Where the same flights are counted twice on a page, the second name says for what. */
export const countedFor = (what: string, ways: Way[]): Way[] => ways.map((way) => ({ ...way, name: `${way.name}, for ${what}` }));
/** For what has a way only at times. */
export const having = (ways: Way[]): { ways?: Way[] } => (ways.length ? { ways } : {});
/** A press of its own, for a number in a drawing: "Show 3 flights". */
export interface Shown { text: string; name: string; n: number; set: string }
export const showOf = (sets: { flights?: string } | null | undefined, n: number, when = ''): Shown[] => wayTo(sets, 'flights', n).map(({ set }) => { const text = `Show ${plural(n, 'flight')}${when}`; return { text, name: `${text}: ${setSaid(set)}`, n, set }; });
