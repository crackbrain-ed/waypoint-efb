// The page of a question, opened for its tests, its scene and the check of the maps. The question has nothing to draw here: the frame is what is looked at.
import { givenTo, pageFor, unknownChoice, type AnswerCase } from './answerViews.ts';
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import { source, window } from './dom.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load } from './snapshots.ts';

const { answerParts } = await source('/src/pages/logbook/answerPart.ts') as typeof import('../pages/logbook/answerPart.ts');

/** The page of the question, by its row on Insights, until `end`. `content`: what stands under its title; without a word on it nothing. */
export async function openAnswer(one: AnswerCase, options: Parameters<typeof openLogbook>[2] = {}, content: AnyAnswer[] = []) {
  const had = answerParts.splice(0, answerParts.length, ...content);
  const { insights, id, page: at, sub } = one;
  const answerPage = sub ? async () => { if (at === 'unknown') throw unknownChoice(); return structuredClone(givenTo(one)) as never; } : at === 'there' ? pageFor(insights) : at === 'reading' ? () => new Promise<never>(() => {}) : () => Promise.reject(new Error((at as { refused: string }).refused));
  // What is asked for beside the question stands in the address.
  if (sub) window.history.replaceState(null, '', `/?p=logbook&tab=Insights&q=${id}${Object.entries(sub).map(([name, value]) => `&${name}=${value}`).join('')}`);
  const line = await openLogbook({ told: load('start-recent'), insights, history: historyAt() }, sub ? null : 'Insights', { answerPage, seen: async () => ({ id, type: null, at: insights.now }), ...options }, !!sub), { page } = line;
  if (!sub) {
    const nth = insights.answers.answers.filter((a) => a.state === 'answered').findIndex((a) => a.id === id), by = page.all('[data-press="ins.answers.open"]')[nth] as HTMLElement;
    by.focus();
    page.click(by);
  }
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#answer').length;) await settle();
  await settle();
  return { ...line, end: () => { line.end(); answerParts.splice(0, answerParts.length, ...had); } };
}
