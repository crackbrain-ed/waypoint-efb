// The page of a question, opened for its tests, its scene and the check of the maps. The question has nothing to draw here: the frame is what is looked at.
import { pageFor, type AnswerCase } from './answerViews.ts';
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import { source } from './dom.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load } from './snapshots.ts';

const { answerParts } = await source('/src/pages/logbook/answerPart.ts') as typeof import('../pages/logbook/answerPart.ts'), { partFor } = await source('/src/pages/logbook/tab.ts') as typeof import('../pages/logbook/tab.ts');

/** The question has a page of its own in place of the frame. */
export const ownPage = (id: AnswerCase['id']) => partFor({ tab: 'home', q: id })?.id !== 'answer';
/** The page of the question, by its row on Insights, until `end`. `content`: what stands under its title; without a word on it nothing. */
export async function openAnswer({ insights, id, page: at }: AnswerCase, options: Parameters<typeof openLogbook>[2] = {}, content: AnyAnswer[] = []) {
  const had = answerParts.splice(0, answerParts.length, ...content);
  const answerPage = at === 'there' ? pageFor(insights) : at === 'reading' ? () => new Promise<never>(() => {}) : () => Promise.reject(new Error(at.refused));
  const line = await openLogbook({ told: load('start-recent'), insights, history: historyAt() }, 'Insights', { answerPage, seen: async () => ({ id, type: null, at: insights.now }), ...options }), { page } = line;
  const nth = insights.answers.answers.filter((a) => a.state === 'answered').findIndex((a) => a.id === id), by = page.all('[data-press="ins.answers.open"]')[nth] as HTMLElement;
  by.focus();
  page.click(by);
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all(ownPage(id) ? '#logbook-part h2[tabindex]' : '#answer').length;) await settle();
  await settle();
  return { ...line, end: () => { line.end(); answerParts.splice(0, answerParts.length, ...had); } };
}
