import { onFlight, typeName } from './words.ts';
import type { QuestionWords } from './words.ts';

export const plan: QuestionWords<'plan'> = {
  question: 'How good is the plan?',
  say: (answer, view) => {
    const { values: { minutes, within }, count, type } = answer, withType = type === null ? '' : ` with the ${typeName(view, type)}`;
    if (within !== null) return `Air time within 5 min of the plan on ${within} of ${count} flights${withType}.`;
    return minutes ? `Air time ${Math.abs(minutes)} min ${minutes > 0 ? 'over' : 'under'} the plan ${onFlight(answer, view)}.` : `Air time as planned ${onFlight(answer, view)}.`;
  },
  measure: 'Air time is take-off to touchdown. The wind part is the wind met against the wind in the plan, over the same way. One type at a time: types are never mixed in a middle. '
    + "The wind you met is the sim's: with live weather off, or a preset, it is not the weather the plan was made for. wayPoint can't tell which was set, so those flights count too. Fuel is left out: the sim's reading may not be your aircraft's own.",
};
