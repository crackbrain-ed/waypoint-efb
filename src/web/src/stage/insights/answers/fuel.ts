import type { Insights } from '../../../state.ts';
import { formatNumber } from '../../../wire/format.ts';
import type { QuestionWords } from './words.ts';

const reason = "The sim's fuel reading may not be your aircraft's own, so it is not used.";
/** No figure of the sim's fuel is ever shown: the plan's stands beside the reason. */
function cantTell({ home }: Insights): string {
  const burn = home.latest?.plan?.fuel.burnKg ?? null;
  return burn === null ? reason : `${reason} The plan had ${formatNumber(burn)} kg to burn on the last flight.`;
}

export const fuel: QuestionWords<'fuel'> = { question: 'Do I burn what the plan says?', say: (_, view) => cantTell(view), cantTell, measure: reason };
