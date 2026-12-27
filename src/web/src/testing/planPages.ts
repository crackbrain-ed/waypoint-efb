// The pages of the plan, the briefing and the route, opened from their row on Insights, and the data their scene of the gallery holds.
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import type { PlanPage, RoutePage, ToldPage, AnswerOf } from '../state.ts';
import { openAnswer } from './answerPages.ts';
import { source, window } from './dom.ts';
import { settle } from './logbook.ts';
import { planCases, type PlanCase } from './planViews.ts';

const entries = (await Promise.all(['plan', 'told', 'route'].map((id) => source(`/src/pages/logbook/answers/${id}.ts`)))).map((m) => (m as { default: AnyAnswer }).default);
const { pageOf, words } = await source('/src/stage/insights/answers.ts') as typeof import('../stage/insights/answers.ts');
const { planDrawn, planWords } = await source('/src/stage/insights/plan.ts') as typeof import('../stage/insights/plan.ts');
const { toldWords, weatherDrawn, windDrawn, windTitle } = await source('/src/stage/insights/told.ts') as typeof import('../stage/insights/told.ts');
const { routeDrawn } = await source('/src/stage/insights/route.ts') as typeof import('../stage/insights/route.ts');
const { FIRST } = await source('/src/pages/logbook/Shown.tsx') as typeof import('../pages/logbook/Shown.tsx');
const { readingWords } = await source('/src/reading.ts') as typeof import('../reading.ts');

export const FIRST_SHOWN: Record<PlanCase['id'], string> = { plan: '[data-v="ins.plan.spread"]', told: '#told-weather', route: '[data-v="ins.route.flights"]' };
export async function openPlan({ insights, id, given, flight = 'reading' }: PlanCase, options: Parameters<typeof openAnswer>[1] = {}) {
  // The page before it can have been that of another question.
  window.history.replaceState(null, '', '/');
  const flightPage = () => (flight === 'reading' ? new Promise<never>(() => {}) : 'refused' in flight ? Promise.reject(new Error(flight.refused)) : Promise.resolve(structuredClone(flight)));
  const line = await openAnswer({ insights, id, page: 'there' }, { answerPage: (async () => structuredClone(given)) as never, flightPage, ...options }, entries);
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !line.page.all(FIRST_SHOWN[id]).length;) await settle();
  await settle();
  return line;
}

function drawnOf({ insights, id, given, flight }: PlanCase) {
  const { question, title, how } = pageOf(id, insights), base = { question, answer: title, how };
  if (id === 'plan') return { ...base, plan: planDrawn(given.page as PlanPage, insights) };
  if (id === 'route') return { ...base, route: routeDrawn(given.page as RoutePage, insights) };
  return {
    ...base, told: {
      title: windTitle((given.page as ToldPage).newest, insights), weather: weatherDrawn(given.page as ToldPage, given.answer as unknown as AnswerOf<'told'>, insights),
      ...(flight === 'reading' ? { reading: readingWords('logbook') } : flight && 'refused' in flight ? { unread: flight.refused } : { wind: windDrawn(flight!, insights) }),
    },
  };
}
export const drawnPlans = () => ({ words: { first: FIRST, all: 'Show all', air: planWords.air, unread: toldWords.unread, again: toldWords.again, back: 'Insights', how: words.how }, drawn: Object.fromEntries(Object.entries(planCases).map(([name, make]) => [name, drawnOf(make())])) });
