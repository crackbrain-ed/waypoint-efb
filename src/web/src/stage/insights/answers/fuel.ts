import type { QuestionWords } from './words.ts';

const cantTell = "The sim's fuel reading is not proven for your aircraft yet.";

export const fuel: QuestionWords<'fuel'> = { question: 'Do I burn what the plan says?', say: () => cantTell, cantTell, measure: cantTell };
