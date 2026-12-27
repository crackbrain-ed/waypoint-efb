// "What goes with it" on the pages of the approach and the descent: the two groups as the core counts them, with their numbers. It never says why.
import type { Pair } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';

/** So many flights in each group make two counts worth setting side by side (Insights/InsightsRules.cs, GroupFlights). */
const EACH = 8;
export const words = { title: 'What goes with it', word: 'of', counted: 'Stable at 1,000 ft', note: 'Counted on all your flights with this type. It says what goes together, not why.' };

/** The groups with their counts, or the sentence that says what is still missing. */
export function goesWith({ first, second, waits, enough }: Pair): { groups: { id: string; name: string; count: number; of: number }[] } | { waits: string } {
  if (waits) return { waits: 'Your older flights are still being worked out.' };
  if (!enough || first.met === null || second.met === null) {
    const [one, what] = first.count < EACH ? [first, 'started down more than 2 min late'] : [second, 'did not start down late'];
    return { waits: `After ${EACH} flights that ${what}. ${formatNumber(one.count)} so far.` };
  }
  return { groups: [{ id: first.id, name: 'Started down more than 2 min late', count: first.met, of: first.count }, { id: second.id, name: 'All others', count: second.met, of: second.count }] };
}
