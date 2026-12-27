// Insights under jsdom with its last flight, and what is pressed on it.
import type { Insights } from '../state.ts';
import { pageOf } from './flightViews.ts';
import { openLogbook } from './logbook.ts';
import type { LogbookView } from './logbookViews.ts';
import { minutesOf, topCalls } from './momentViews.ts';
import { pressTop } from './topScene.ts';

export async function openHome(view: LogbookView, options: Parameters<typeof openLogbook>[2] = {}) {
  const { insights, minutes, page, pressed } = view, there = typeof insights === 'object' && 'logbook' in insights && insights.logbook.length ? insights : null;
  const line = await openLogbook(view, 'Insights', { ...(there && topCalls(minutes ?? minutesOf(there), page ?? pageOf(there) ?? undefined)), ...options });
  await pressTop(line.page, 'ins.last', pressed);
  return line;
}
