import { formatNumber } from '../../../wire/format.ts';
import type { QuestionWords } from './words.ts';

const reason = "The sim's fuel reading may not be your aircraft's own, so it is not used.";

export const fuel: QuestionWords<'fuel'> = {
  question: 'Do I burn what the plan says?', say: () => reason, cantTell: reason, measure: reason,
  allTheSame: (_, { home }) => { const burn = home.latest?.plan?.fuel.burnKg ?? null; return burn === null ? null : `The plan had ${formatNumber(burn)} kg to burn on the last flight.`; },
};
