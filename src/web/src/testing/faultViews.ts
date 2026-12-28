// Insights with a part that can't be shown: the core's words for where to fly next lack their list, which no core sends.
import type { FlyNext, Insights } from '../state.ts';
import { homeViews } from './homeViews.ts';
import type { LogbookView } from './logbookViews.ts';

export function faultView(): LogbookView {
  const view = homeViews.last() as LogbookView, insights = view.insights as Insights;
  return { ...view, insights: { ...insights, before: null, flyNext: { stand: insights.flyNext!.stand } as FlyNext } };
}
