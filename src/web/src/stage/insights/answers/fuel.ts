import type { QuestionWords } from './words.ts';

const cantTell = "The sim's fuel reading may not be your aircraft's own, so it is not used.";

export const fuel: QuestionWords<'fuel'> = { question: 'Do I burn what the plan says?', say: () => cantTell, cantTell, measure: cantTell };
