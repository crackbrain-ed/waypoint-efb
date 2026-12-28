// What the core says changed (Insights/Changed.cs), with its rule and its day. No word of better or worse.
import { dayText } from '../../insights.ts';
import type { Insights, MeasureId } from '../../state.ts';
import type { Question } from '../../book.ts';
import { answerIn } from './answers.ts';

export const CHANGED = 'Changed.';
const LANDINGS = 'landings';
const SAID: Partial<Record<MeasureId, [what: string, over: string, under: string]>> = {
  touchdown: [LANDINGS, 'higher in G than', 'lower in G than'], point: [LANDINGS, 'farther past the threshold than', 'nearer to the threshold than'],
  centreline: [LANDINGS, 'farther off the centreline than', 'nearer to the centreline than'], pushback: ['times from Dispatch to off blocks', 'longer than', 'shorter than'],
};
/** A sentence for each measure of the question that changed. */
export const changedOf = (view: Insights, id: Question): string[] => (answerIn(view, id)?.changes ?? []).flatMap(({ measure, over, count, gaps, sinceOn }) => {
  const said = SAID[measure as MeasureId];
  return said ? [`${count} of your last 20 ${said[0]}${gaps ? ' wayPoint knows enough about' : ''} were ${said[over ? 1 : 2]} 30 of the 40 before them, since ${dayText(sinceOn, view.today)}.`] : [];
});
