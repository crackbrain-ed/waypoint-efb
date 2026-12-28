// The four pages of a landing, opened for their tests, their scene and the check of the maps.
import type { AnyAnswer } from '../pages/logbook/answerPart.ts';
import { openAnswer } from './answerPages.ts';
import { source, window } from './dom.ts';
import { until } from './line.ts';
import { settle } from './logbook.ts';
import type { LandingCase } from './landingViews.ts';

const entries = (await Promise.all(['landing', 'runway', 'wind', 'night'].map((id) => source(`/src/pages/logbook/answers/${id}.ts`)))).map((m) => (m as { default: AnyAnswer }).default);
/** Its page from the row on Insights. */
export async function openLanding({ insights, id, given }: LandingCase, options: Parameters<typeof openAnswer>[1] = {}) {
  // The page before it can have been that of another question.
  window.history.replaceState(null, '', '/');
  const line = await openAnswer({ insights, id, page: 'there' }, { answerPage: (async () => structuredClone(given)) as never, ...options }, entries);
  // Its code comes when it is first shown.
  await until(() => line.page.all('.wl-page-insights__landings').length);
  await settle();
  return line;
}
