// The pages of the two questions about the evening, opened from their row on Insights, and the data their scene of the gallery holds.
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import type { AnswerPageOf, Insights } from '../state.ts';
import { openAnswer } from './answerPages.ts';
import { atcCases } from './atcViews.ts';
import { source, window } from './dom.ts';
import { eveningCases } from './eveningsViews.ts';
import { settle } from './logbook.ts';

const entries = (await Promise.all(['evening', 'atc'].map((id) => source(`/src/pages/logbook/answers/${id}.ts`)))).map((m) => (m as { default: AnyAnswer }).default);
const { pageOf, words } = await source('/src/stage/insights/answers.ts') as typeof import('../stage/insights/answers.ts');
const evenings = await source('/src/stage/insights/evenings.ts') as typeof import('../stage/insights/evenings.ts');
const { CHANGED } = await source('/src/stage/insights/changed.ts') as typeof import('../stage/insights/changed.ts');
const { atcDrawn, lanes, positions } = await source('/src/stage/insights/atc.ts') as typeof import('../stage/insights/atc.ts');

type Two = 'evening' | 'atc';
export interface TwoCase { insights: Insights; given: AnswerPageOf<Two> }
export const twoCases: Record<string, () => TwoCase> = { ...eveningCases, ...atcCases };
export const FIRST_SHOWN: Record<Two, string> = { evening: '[data-v="ev.steps"]', atc: '[data-v="ins.atc.flights"]' };

export async function openTwo({ insights, given }: TwoCase, options: Parameters<typeof openAnswer>[1] = {}) {
  // The page before it can have been that of the other question.
  window.history.replaceState(null, '', '/');
  const { id } = given.answer, line = await openAnswer({ insights, id, page: 'there' }, { answerPage: (async () => structuredClone(given)) as never, ...options }, entries);
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !line.page.all(FIRST_SHOWN[id]).length;) await settle();
  await settle();
  return line;
}

function drawnOf({ insights, given: { answer: { id }, page } }: TwoCase) {
  const { question, title, how } = pageOf(id, insights), base = { question, answer: title, how };
  if ('positions' in page!) return { ...base, atc: atcDrawn(page, insights) };
  const { account, steps, evenings: all } = page!, { title: dots, ...chart } = evenings.dotsOf(all, insights.today);
  return { ...base, evening: { habit: evenings.habitOf(insights), steps: evenings.stepsOf(account, steps), title: dots, ...(all.length > 1 && { chart: { ...chart, label: evenings.dotsLabel(all.length) } }) } };
}
export const drawnTwo = () => ({ words: { back: 'Insights', how: words.how, last: evenings.words.last, changed: CHANGED, fact: evenings.words.fact, open: evenings.words.open, steps: evenings.stepWords, dots: evenings.dotWords, lanes, positions }, drawn: Object.fromEntries(Object.entries(twoCases).map(([name, make]) => [name, drawnOf(make())])) });
