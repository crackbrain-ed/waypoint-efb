// "How measured" of the Logbook's tabs: today's facts and words, with the name of the network from the catalogue.
import { measure, SOURCE } from '../../insights.ts';
import type { Insights } from '../../state.ts';
import { say } from '../../wire/names.ts';

/** The words around it. */
export const measured = { link: 'How measured', close: 'Close', words: { source: 'Source', age: 'Age', method: 'Method' } };

/** `imported`: the figures count the history that was brought in, and say so. */
export function measuredBy(view: Insights, method: string, { age, footer, imported }: { age?: string; footer?: boolean; imported?: boolean } = {}) {
  const told = measure(view, method, { age, footer });
  return imported && view.imported ? { ...told, source: say(`${SOURCE}, and {network}'s public history, imported`) } : told;
}
