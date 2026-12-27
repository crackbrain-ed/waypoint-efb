// The page of a question, opened for its tests, its scene and the check of the maps. The question has nothing to draw here: the frame is what is looked at.
import { pageFor, type AnswerCase } from './answerViews.ts';
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import { source } from './dom.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load } from './snapshots.ts';

const { answerParts } = await source('/src/pages/logbook/answerPart.ts') as typeof import('../pages/logbook/answerPart.ts');

/** The page of the question, by its row on Insights, until `end`. `content`: what stands under its title; without a word on it nothing. */
export async function openAnswer({ insights, id, page: at }: AnswerCase, options: Parameters<typeof openLogbook>[2] = {}, content: AnyAnswer[] = []) {
  const had = answerParts.splice(0, answerParts.length, ...content);
  const answerPage = at === 'there' ? pageFor(insights) : at === 'reading' ? () => new Promise<never>(() => {}) : () => Promise.reject(new Error(at.refused));
  const line = await openLogbook({ told: load('start-recent'), insights, history: historyAt() }, 'Insights', { answerPage, seen: async () => ({ id, type: null, at: insights.now }), ...options }), { page } = line;
  const nth = insights.answers.answers.filter((a) => a.state === 'answered').findIndex((a) => a.id === id), by = page.all('[data-press="ins.answers.open"]')[nth] as HTMLElement;
  by.focus();
  page.click(by);
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#answer').length;) await settle();
  // The code of what stands under the title comes when it is first shown.
  if (content.some((e) => e.id === id)) for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#logbook-part :is([data-v="ans.goes"], .wl-page-insights__landings)').length;) await settle();
  await settle();
  return { ...line, end: () => { line.end(); answerParts.splice(0, answerParts.length, ...had); } };
}
