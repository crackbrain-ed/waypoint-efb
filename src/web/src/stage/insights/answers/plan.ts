import { onFlight, typeName } from './words.ts';
import type { QuestionWords } from './words.ts';

export const plan: QuestionWords<'plan'> = {
  question: 'How good is the plan?',
  say: (answer, view) => {
    const { values: { minutes, within }, count, type } = answer, withType = type === null ? '' : ` with the ${typeName(view, type)}`;
    if (within !== null) return `Air time within 5 min of the plan on ${within} of ${count} flights${withType}.`;
    return minutes ? `Air time ${Math.abs(minutes)} min ${minutes > 0 ? 'over' : 'under'} the plan ${onFlight(answer, view)}.` : `Air time as planned ${onFlight(answer, view)}.`;
  },
  measure: "Air time is take-off to touchdown. The wind part is the wind met against the plan's, over the same way. One type at a time: types are never mixed. "
    + "The wind you met is the sim's. With live weather off or a preset, the plan was made for other weather. wayPoint doesn't know which was set, so those flights count too. Fuel is left out: the sim's fuel may not be your aircraft's own.",
};
