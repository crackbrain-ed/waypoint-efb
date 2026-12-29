import { lateBy } from '../measures.ts';
import { onFlight } from './words.ts';
import type { QuestionWords } from './words.ts';

export const descent: QuestionWords<'descent'> = {
  question: 'Where do I start down?',
  say: (answer, view) => {
    const { values: { minutes, within, late }, count } = answer;
    if (within !== null) return `Within 2 min of the plan on ${within} of ${count} flights, ${late ? `late on ${late}` : 'never late'}.`;
    return minutes ? `${lateBy(minutes, '')} against the plan ${onFlight(answer, view)}.` : `On the plan ${onFlight(answer, view)}.`;
  },
  measure: "The start of descent is where you left the level for good. It is set against the plan's point, in minutes. ATC can hold you up or send you down early. wayPoint doesn't know which it was.",
};
